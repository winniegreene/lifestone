using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement;

/// <summary>The server's positions for the player: <see cref="ServerPositionPolicy"/> carried out.</summary>
public sealed partial class PlayerMovementController
{
    /// <summary>
    /// Applies an accepted UpdatePosition as retail's <c>SmartBox::HandleReceivedPosition</c> (11.4186 0x00453FD0, 11.6096
    /// 0x00454070) does for the player, by the reducer's verdict (<see cref="ServerPositionPolicy"/>): a correction blips
    /// the player keeping its heading and sends its position at once; a teleport arrival places it, constrains it and
    /// stops it; an echo constrains it. Positions of other objects are ignored.
    /// </summary>
    /// <param name="selfMove">The session's <see cref="ObjectMoved"/> event.</param>
    /// <param name="now">The frame time in seconds (the controller's clock moves forward to it).</param>
    public ServerPositionOutcome Apply(in ObjectMoved selfMove, double now)
    {
        Advance(now);
        switch (selfMove.Verdict)
        {
            case PositionVerdict.ForceBlip:
                _echoes.Clear();
                BlipPlayer(selfMove.Position);
                SendPositionEvent();
                Stats.Blips++;
                return ServerPositionOutcome.Blipped;
            case PositionVerdict.SelfTeleport:
                _echoes.Clear();
                TeleportPlayer(selfMove.Position);
                ConstrainToServer(selfMove.Position);
                _player.SetVelocity(Vector3.Zero);
                Stats.Teleports++;
                return ServerPositionOutcome.Teleported;
            case PositionVerdict.SelfEcho:
                Stats.Echoes++;
                if (!HoldEcho(selfMove.Position))
                {
                    ConstrainToServer(selfMove.Position);
                }

                return ServerPositionOutcome.Constrained;
            default:
                Stats.IgnoredPositions++;
                return ServerPositionOutcome.Ignored;
        }
    }

    /// <summary>
    /// Retail <c>SmartBox::BlipPlayer</c> (11.4186 0x00453940, 11.6096 0x004539E0) after <c>HandleReceivedPosition</c>
    /// turned the position to the player's heading (<c>CPhysicsObj::get_heading</c>, <c>Frame::set_heading</c>): a sliding
    /// <c>CPhysicsObj::SetPositionSimple</c> (11.4186 0x005162B0, 11.6096 0x00516DB0). The distance is kept for the camera
    /// (<c>SmartBox::PlayerPositionUpdated</c> moves the viewer only beyond the autonomy blip distance).
    /// </summary>
    private void BlipPlayer(in CellFrame position)
    {
        var heading = RetailFrames.GetHeading(_player.Position.Frame);
        var blip = new CellFrame(position.CellId, RetailFrames.SetHeading(position.Frame, heading));
        Stats.LastBlipDistance = _player.Position.Distance(blip);
        _player.SetPositionSimple(blip, sliding: true);
    }

    /// <summary>
    /// Retail <c>SmartBox::TeleportPlayer</c> (11.4186 0x00453910, 11.6096 0x004539B0): a sliding
    /// <c>SetPositionSimple</c>, then <c>SmartBox::PlayerPositionUpdated</c> (0x00453870 / 0x00453910) with teleporting set:
    /// <c>CPhysicsObj::teleport_hook</c> (11.4186 0x00514ED0, 11.6096 0x005159D0) and the command interpreter's teleport
    /// notice, read as <c>CommandInterpreter::PlayerTeleported</c> (0x006B32B0 / 0x006B41F0: autorun off, the held keys
    /// applied, a MoveToState).
    /// </summary>
    private void TeleportPlayer(in CellFrame position)
    {
        _player.SetPositionSimple(position, sliding: true);
        _player.TeleportHook();
        SetAutoRun(false, applyMovement: true);
        SendMovementEvent();
    }

    /// <summary>
    /// Retail <c>CPhysicsObj::ConstrainTo</c> (11.4186 0x00510520, 11.6096 0x00510FF0) with the start and maximum
    /// distances of the cell the player is in (<see cref="ServerPositionPolicy.StartConstraintDistance"/>,
    /// <see cref="ServerPositionPolicy.MaxConstraintDistance"/>). Only an autonomy level other than 2 would also
    /// interpolate towards the position (<c>CommandInterpreter::UsePositionFromServer</c>).
    /// </summary>
    private void ConstrainToServer(in CellFrame position)
    {
        var cellId = _player.Position.CellId;
        _player.ConstrainTo(position, ServerPositionPolicy.StartConstraintDistance(cellId), ServerPositionPolicy.MaxConstraintDistance(cellId));
    }

    /// <summary>A position reported to the server whose echo has not constrained the player yet.</summary>
    private struct PendingEcho
    {
        /// <summary>The physics step it constrains on.</summary>
        public long Due;

        /// <summary>The physics step it was reported after.</summary>
        public long Sent;

        public CellFrame Reported;

        /// <summary>The echo has arrived (a ghost: it is taken to arrive in time).</summary>
        public bool Arrived;
    }

    private const int MaxPendingEchoes = 32;

    /// <summary>
    /// How many holds (<see cref="MovementOptions.EchoDelaySteps"/>) a report waits for its echo before it is forgotten. An echo in time arrives within one
    /// hold; one that comes this much later is not counted as this report's answer (standing in a fight, the server's own position messages name the place
    /// of a report made long before). Lifestone's own, not retail.
    /// </summary>
    private const int EchoExpiryHolds = 6;
    private const float EchoSameMetres = 0.001f;
    private readonly List<PendingEcho> _echoes = [];

    /// <summary>
    /// A ghost's controller: no echo ever arrives, so each report's echo is taken to arrive in time and constrains on its step, as the live player's will
    /// (<see cref="MovementOptions.EchoDelaySteps"/>).
    /// </summary>
    public bool PredictsEchoes { get; init; }

    private bool HoldsEchoes => Options.SteadyStepSeconds > 0.0 && Options.EchoDelaySteps > 0;

    /// <summary>A position just reported to the server (a MoveToState or an AutonomousPosition): its echo is due <see cref="MovementOptions.EchoDelaySteps"/> steps on.</summary>
    private void ExpectEcho(in CellFrame reported)
    {
        if (!HoldsEchoes)
        {
            return;
        }

        if (_echoes.Count >= MaxPendingEchoes)
        {
            _echoes.RemoveAt(0);
        }

        _echoes.Add(new PendingEcho { Due = PhysicsSteps + Options.EchoDelaySteps, Sent = PhysicsSteps, Reported = reported, Arrived = PredictsEchoes });
    }

    /// <summary>
    /// An echo's arrival on a steady step's player: held to its report's step when it is in time (true), else left to constrain at once (false: late, or the
    /// echo of no position reported).
    /// </summary>
    private bool HoldEcho(in CellFrame echoed)
    {
        if (!HoldsEchoes)
        {
            return false;
        }

        // The oldest report at that place no echo has answered yet (two reports from one place, a key pressed and let go standing, are answered in turn).
        for (var i = 0; i < _echoes.Count; i++)
        {
            var pending = _echoes[i];
            if (pending.Arrived || pending.Reported.CellId != echoed.CellId || Vector3.Distance(pending.Reported.Origin, echoed.Origin) > EchoSameMetres)
            {
                continue;
            }

            // The reports before it that no echo answered were passed over by the server (it answers the last one of its tick): no echo of theirs will come.
            for (var j = i - 1; j >= 0; j--)
            {
                if (!_echoes[j].Arrived)
                {
                    _echoes.RemoveAt(j);
                    i--;
                }
            }

            Stats.EchoStepsMax = Math.Max(Stats.EchoStepsMax, PhysicsSteps - pending.Sent);
            if (pending.Due <= PhysicsSteps)
            {
                _echoes.RemoveAt(i);
                Stats.EchoesLate++;
                return false;
            }

            pending.Arrived = true;
            _echoes[i] = pending;
            Stats.EchoesHeld++;
            return true;
        }

        Stats.EchoesUnmatched++;
        return false;
    }

    /// <summary>The echoes whose step this is constrain the player, in the order they were reported (called as a physics step begins).</summary>
    private void ApplyDueEchoes()
    {
        for (var i = 0; i < _echoes.Count;)
        {
            var pending = _echoes[i];
            if (pending.Arrived && pending.Due <= PhysicsSteps)
            {
                ConstrainToServer(pending.Reported);
                _echoes.RemoveAt(i);
            }
            else if (!pending.Arrived && PhysicsSteps - pending.Sent > (long)EchoExpiryHolds * Options.EchoDelaySteps)
            {
                _echoes.RemoveAt(i); // unanswered for too long: forgotten, so a later message from that place counts as unmatched, not as its late echo
            }
            else
            {
                i++;
            }
        }
    }

    private void CopyEchoesFrom(PlayerMovementController source)
    {
        _echoes.Clear();
        foreach (var pending in source._echoes)
        {
            if (PredictsEchoes && !pending.Arrived && pending.Due <= source.PhysicsSteps)
            {
                continue; // its step has passed without its echo: it can no longer arrive in time, and a late one constrains the live player at a step no plan knows
            }

            _echoes.Add(PredictsEchoes ? pending with { Arrived = true } : pending);
        }
    }
}

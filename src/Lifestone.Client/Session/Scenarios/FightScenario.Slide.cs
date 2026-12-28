using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

public sealed partial class FightScenario
{
    // Evaluate the incoming volley together. Moving out of the middle bolt into its
    // neighbour is no improvement. Times and offsets are relative to the mage's feet.
    internal readonly record struct IncomingBolt(uint Guid, Vector3 Offset, Vector3 Velocity, float Radius)
    {
        internal float ClosestTime => -Vector2.Dot(new(Offset.X, Offset.Y), new(Velocity.X, Velocity.Y)) /
            (Velocity.X * Velocity.X + Velocity.Y * Velocity.Y);

        internal bool Intersects(Vector3 slide, float height)
        {
            // Allow a key frame before motion. Sidesteps top out at 3.75 m/s.
            var seconds = slide.Length() / 3.5f;
            var (offset, velocity, radius) = (Offset, Velocity, Radius);
            const float latency = 0.06f;
            return Hits(0, latency, default, default) ||
                (seconds > 0 && Hits(latency, seconds, default, slide / seconds)) ||
                Hits(latency + seconds, 1.6f, slide, default);

            bool Hits(float start, float duration, Vector3 shift, Vector3 speed)
            {
                var p = offset + velocity * start - shift;
                var v = velocity - speed;
                var flat = new Vector2(v.X, v.Y);
                var t = Math.Clamp(-Vector2.Dot(new(p.X, p.Y), flat) / Math.Max(0.001f, flat.LengthSquared()), 0, duration);
                var at = p + v * t;
                return at.Z >= -radius && at.Z <= height + radius && at.X * at.X + at.Y * at.Y <= radius * radius;
            }
        }
    }

    private readonly List<IncomingBolt> _incomingBolts = [];
    private sealed record Slide(uint Key, CellFrame Start, double Since, ActionHandle Press, uint Target);
    private Slide? _slide;
    private double _slideAfter;

    private void WatchBolt(IGameSessionView session, uint guid, CellFrame start, Vector3 velocity, float radius)
    {
        if (_phase != Phase.Cast || _ground.Kind != GroundKind.Dungeon || _options.ArenaHere ||
            _slide is not null || session.Actions.Move.BodyPosition is not { } here ||
            velocity.X * velocity.X + velocity.Y * velocity.Y < 25 || _incomingBolts.Count >= 32)
        {
            return;
        }

        var bolt = new IncomingBolt(guid, here.GetOffset(start), velocity, radius);
        if (bolt.ClosestTime is > 0 and < 1.5f)
        {
            _incomingBolts.Add(bolt);
        }
    }

    private void SlideStep(IGameSessionView session, double clock)
    {
        var move = session.Actions.Move;
        if (_slide is { } slide)
        {
            if (_phase != Phase.Cast || _stopRequest is not null || move.InTheAir ||
                move.BodyPosition is not { } body || body.CellId != slide.Start.CellId ||
                Metres(body, slide.Start) >= 1.1 || clock - slide.Since >= 0.38 ||
                slide.Press.Outcome is { Succeeded: false } || TargetDeadOrGone(slide.Target))
            {
                EndSlide(session, clock);
            }
        }

        if (_incomingBolts.Count == 0)
        {
            return;
        }

        try
        {
            if (_phase != Phase.Cast || _slide is not null || clock < _slideAfter || _stopRequest is not null ||
                _walk is null || _walk.JumpInFlight || !move.IsBound || !move.InContact || move.InTheAir ||
                !move.FreeToSlide || move.BodyPosition is not { } here ||
                here.IsOutdoor || _ground.IsNoGo(here.CellId) || !_ground.IsWalkable(here.CellId) ||
                session.Actions is not ActionApi api || api.CastHandsNow(_buffOptions.AccountName) is not { Seconds: > 0 } hands ||
                hands.Target != _target || _target == 0 || TargetDeadOrGone(_target) ||
                api.Shots is not PhysicsShotCheck shots || shots.ReachWorld(session) is not { } world)
            {
                return;
            }

            var height = world.Player.Height;
            var threat = _incomingBolts.Find(b => b.ClosestTime >= 0.28f && b.Intersects(default, height));
            if (threat.Guid == 0)
            {
                return;
            }

            var right = here.Frame.LocalToGlobalVec(Vector3.UnitX);
            var side = Vector3.Dot(threat.Offset + threat.Velocity * threat.ClosestTime, right) > 0 ? -1 : 1;
            for (var attempt = 0; attempt < 2; attempt++, side = -side)
            {
                var step = right * (side * 1.15f);
                if (_incomingBolts.Exists(b => b.Intersects(step, height)) ||
                    !shots.CanSlide(session, here, right * (side * 1.5f), hands.SpellId, _target))
                {
                    continue;
                }

                var key = side == 1 ? MotionCommands.SideStepRight : MotionCommands.SideStepLeft;
                _slide = new(key, here, clock, move.Command(key, true, ActionSource.Automation), _target);
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture,
                    $"slide: {(side > 0 ? "right" : "left")} during spell {hands.SpellId}, incoming 0x{threat.Guid:X8} in {threat.ClosestTime:0.00}s, {_incomingBolts.Count} paths checked"));
                return;
            }
        }
        finally
        {
            _incomingBolts.Clear();
        }
    }

    private void EndSlide(IGameSessionView session, double clock)
    {
        if (_slide is not { } slide)
        {
            return;
        }

        _slide = null;
        _slideAfter = clock + 0.4;
        var move = session.Actions.Move;
        move.Command(slide.Key, false, ActionSource.Automation);
        var distance = move.BodyPosition is { } here ? Metres(slide.Start, here) : double.NaN;
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture,
            $"slide: released after {clock - slide.Since:0.00}s, moved {distance:0.00} m, key {slide.Press.Outcome?.Kind}"));
    }
}

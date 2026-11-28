using System.Numerics;
using Lifestone.Data.Animation;
using Lifestone.Data.Effects;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics;

namespace Lifestone.Client.Avatars;

/// <summary>
/// The player's own animation sequence kept without a body, so a host with no avatar (the headless runner) still knows
/// when her hands are free. It takes the server's movements for her the way her body does
/// (<see cref="AvatarSet.SetMovement"/>: her autonomous echoes are ignored; a type-0 state goes through retail's
/// <c>unpack_movement</c>, <see cref="MovementManager.UnpackMovement"/>), and steps on the body's clocks
/// (<see cref="AdvanceTo"/>). docs/session.md section 214.
/// </summary>
public sealed class SelfMotionMirror : IMotionInterpHost
{
    // Settle's bound: ObjectClock.MaxQuantum steps of play, far past any chain of links a motion table queues.
    private const int SettleSteps = 600;

    private readonly MotionInterpreter _motion;
    private readonly InterpretedMotionState _scratch = new();
    private readonly ObjectClock _clock;
    private readonly PhysicsClock _world;

    /// <summary>Starts her sequence in the table's default state at <paramref name="now"/>.</summary>
    public SelfMotionMirror(MotionTableData table, IAnimationSource animations, double now)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(animations);
        TableId = table.Id;
        Parts = new MotionPlayer(table, animations);
        _motion = new MotionInterpreter(Parts, this);
        _motion.EnterDefaultState();
        _clock = new ObjectClock(now);
        _world = new PhysicsClock(now);
    }

    /// <summary>The motion table the sequence plays.</summary>
    public uint TableId { get; }

    /// <summary>Her sequence.</summary>
    public MotionPlayer Parts { get; }

    /// <summary>
    /// Seconds of link animation still ahead of her sequence's cyclic part at the last <see cref="AdvanceTo"/>: a
    /// gesture, a return to Ready or a stance change still playing. 0 when she is on her cyclic animation.
    /// </summary>
    public double LinksLeftSeconds => LinksLeft(Parts.Sequence);

    /// <summary>
    /// True while the server's last movement for her left her on a substate other than Ready: a cast's wind-up or gesture whose end has not come.
    /// ACE ends every cast with Ready (<c>FinishCast</c>, <c>Player_Magic.cs</c>), and her own autonomous moves are not in the mirror, so only the
    /// server's view of her counts here.
    /// </summary>
    public bool AwaitsReady => _motion.Interpreted.ForwardCommand != MotionCommands.Ready;

    /// <summary>
    /// Seconds of link animation still ahead of <paramref name="sequence"/>'s cyclic part: what is left of the playing node, then every node before
    /// the first cyclic one. 0 on the cyclic part.
    /// </summary>
    public static double LinksLeft(AnimSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (sequence.CurrentNode is not { } node || sequence.FirstCyclic is not { } cyclic || node == cyclic)
        {
            return 0.0;
        }

        var current = node.Value;
        var left = Math.Abs(current.EndingFrame - sequence.FrameNumber) / Math.Abs(current.Framerate);
        for (var next = node.Next; next is not null && next != cyclic; next = next.Next)
        {
            left += (next.Value.HighFrame + 1 - next.Value.LowFrame) / Math.Abs(next.Value.Framerate);
        }

        return left;
    }

    /// <summary>
    /// Applies a server movement for her to the sequence as it stands; the next <see cref="AdvanceTo"/> steps it, as her
    /// body takes the frame's messages before its update. False for what her body ignores too: her autonomous echoes and
    /// a low word outside the 11.6096 table. A MoveTo or TurnTo is not played either (false): it moves her body and
    /// queues no gesture.
    /// </summary>
    public bool Apply(in WireMovement movement, ReadOnlySpan<WireMotionItem> actions, bool autonomous)
    {
        if (autonomous || movement.Type != WireMovementType.InterpretedMotion
            || !WireMotion.TryCommand(movement.Stance, out var style) || !WireMotion.TryToInterpreted(movement.State, actions, _scratch, out _))
        {
            return false;
        }

        if (_motion.InqStyle() != style)
        {
            _motion.DoMotion(style, new MovementParameters());
        }

        _motion.MoveToInterpretedState(_scratch);
        return true;
    }

    /// <summary>
    /// Steps her sequence to <paramref name="now"/> the way her body's clocks do: only when the world's 30 Hz gate lets
    /// physics run (<see cref="PhysicsClock"/>), then in the object's slices (<see cref="ObjectClock"/>).
    /// </summary>
    public void AdvanceTo(double now)
    {
        if (!_world.UseTime(now, out _))
        {
            return;
        }

        foreach (var (quantum, _) in _clock.Advance(now))
        {
            // A float step, as her body's update takes it (PhysicsObj.UpdateObject, retail CPhysicsObj::update_object).
            Parts.Update((float)quantum);
        }
    }

    /// <summary>
    /// Plays every queued link out at once: a mirror started mid-session from her last known state is at rest in it.
    /// Leaves the clock where it was.
    /// </summary>
    public void Settle()
    {
        for (var i = 0; i < SettleSteps && LinksLeftSeconds > 0.0; i++)
        {
            Parts.Update(ObjectClock.MaxQuantum);
        }
    }

    bool IMotionInterpHost.HasContact => true;

    bool IMotionInterpHost.OnWalkable => true;

    bool IMotionInterpHost.HasGravity => true;

    bool IMotionInterpHost.InCell => true;

    bool IMotionInterpHost.MovementIsAutonomous => false;

    bool IMotionInterpHost.IsFullyConstrained => false;

    Vector3 IMotionInterpHost.Velocity => Vector3.Zero;

    Quaternion IMotionInterpHost.Orientation => Quaternion.Identity;

    IMotionWeenie? IMotionInterpHost.Weenie => SelfWeenie.Instance;

    void IMotionInterpHost.SetLocalVelocity(Vector3 localVelocity)
    {
    }

    void IMotionInterpHost.SetOnWalkable(bool onWalkable)
    {
    }

    void IMotionInterpHost.CancelMoveTo()
    {
    }

    void IMotionInterpHost.UnstickFromObject()
    {
    }

    // The player as the interpreter asks about her: the player's own autonomous actions are not replayed
    // (MotionInterpreter.MoveToInterpretedState). Runs and jumps are hers to start, never the server's, so they fail here.
    private sealed class SelfWeenie : IMotionWeenie
    {
        public static readonly SelfWeenie Instance = new();

        public bool IsCreature => true;

        public bool IsThePlayer => true;

        public bool TryGetRunRate(out float rate)
        {
            rate = 0f;
            return false;
        }

        public bool TryGetJumpVelocity(float extent, out float velocityZ)
        {
            velocityZ = 0f;
            return false;
        }

        public bool CanJump(float extent) => false;

        public bool TryGetJumpStaminaCost(float extent, out int staminaCost)
        {
            staminaCost = 0;
            return false;
        }
    }
}

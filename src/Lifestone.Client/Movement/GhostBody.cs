using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement;

/// <summary>
/// A ghost of the player's body: its physics object and its key-press controller, copied whole from the live ones and
/// then stepped on their own, fast, with no message sent (docs/physics.md section 17). The same keys at the same times
/// move it exactly as they move the live body, so a planner can try a plan of keys before she presses one. Not retail:
/// Lifestone's own.
/// </summary>
/// <remarks>
/// <para><b>Use.</b> Make it over the world it collides with: a <see cref="GhostWorld"/>'s mirror (synced on the game
/// thread, then free to step on another thread), or the live world itself (tests, and hosts with one thread).
/// <see cref="CopyFrom(PlayerMovementController)"/> takes the live state; then <see cref="Controller"/>'s keys through
/// <see cref="Press"/> and <see cref="SetHoldRun"/>, and <see cref="Tick"/> with the host's times.
/// <see cref="CopyFrom(GhostBody)"/> forks one ghost from another in the same world.</para>
/// <para><b>The clock.</b> Each ghost keeps its own copy of the world's clock (<see cref="PhysicsWorld.ClockState"/>) and
/// sets it on the world for each call, so several ghosts at different times share one world. One thread at a time.</para>
/// </remarks>
public sealed class GhostBody
{
    private readonly PhysicsWorld _world;
    private PhysicsClockState _clock;

    /// <summary>Makes a ghost for <paramref name="live"/> in <paramref name="world"/>. It has no state until a copy.</summary>
    /// <param name="world">The world the ghost collides with.</param>
    /// <param name="live">The live controller: its player's Setup, id, scale and motion table, and its options.</param>
    /// <param name="weenie">What the ghost's physics asks of its weenie: the live one where it never changes, else a frozen copy.</param>
    public GhostBody(PhysicsWorld world, PlayerMovementController live, IPhysicsWeenie weenie)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(weenie);
        _world = world;
        var body = live.Player;
        var parts = body.MotionPlayer?.MakeTwin()
            ?? throw new ArgumentException("the live player has no motion table", nameof(live));
        Physics = PhysicsObj.MakeGhost(world, body.Setup, body.Id, weenie, parts, body.Scale, ofPlayer: true);
        Sink = new NullMovementSink();
        Controller = new PlayerMovementController(Physics, Sink, live.Options) { PredictsEchoes = true };
    }

    /// <summary>The ghost's physics object.</summary>
    public PhysicsObj Physics { get; }

    /// <summary>The ghost's key-press controller.</summary>
    public PlayerMovementController Controller { get; }

    /// <summary>Where the ghost's movement messages are counted and dropped.</summary>
    public NullMovementSink Sink { get; }

    /// <summary>The ghost's cell and frame.</summary>
    public CellFrame Position => Physics.Position;

    /// <summary>The ghost's time: the last time it was given.</summary>
    public double Now => _clock.CurrentTime;

    /// <summary>The ghost's own copy of the world's clock.</summary>
    public PhysicsClockState Clock => _clock;

    /// <summary>
    /// Takes the live body's whole state: the physics object, the controller and the world's clock. The ghost's world must
    /// hold the live body's cell (a <see cref="GhostWorld"/> synced since the body last moved cells).
    /// </summary>
    public void CopyFrom(PlayerMovementController live)
    {
        ArgumentNullException.ThrowIfNull(live);
        Physics.CopyStateFrom(live.Player);
        Controller.CopyStateFrom(live);
        _clock = live.Player.World.ClockState;
    }

    /// <summary>Takes another ghost's whole state (a fork: both then answer the same keys the same way).</summary>
    public void CopyFrom(GhostBody other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Physics.CopyStateFrom(other.Physics);
        Controller.CopyStateFrom(other.Controller);
        _clock = other._clock;
    }

    /// <summary>A movement key pressed or released (<see cref="PlayerMovementController.HandleCommand"/>).</summary>
    public void Press(uint command, bool start)
    {
        _world.ClockState = _clock;
        Controller.HandleCommand(command, start);
    }

    /// <summary>The run key (<see cref="PlayerMovementController.SetHoldRun"/>).</summary>
    public void SetHoldRun(bool on)
    {
        _world.ClockState = _clock;
        Controller.SetHoldRun(on);
    }

    /// <summary>The jump key down (<see cref="PlayerMovementController.CommenceJump"/>) at the ghost's time.</summary>
    public void CommenceJump()
    {
        _world.ClockState = _clock;
        Controller.CommenceJump(_clock.CurrentTime);
    }

    /// <summary>The jump key up (<see cref="PlayerMovementController.DoJump"/>) at the ghost's time.</summary>
    public void DoJump()
    {
        _world.ClockState = _clock;
        Controller.DoJump(_clock.CurrentTime);
    }

    /// <summary>One frame at <paramref name="now"/> (<see cref="PlayerMovementController.Tick"/>).</summary>
    /// <returns>True when physics ran.</returns>
    public bool Tick(double now)
    {
        _world.ClockState = _clock;
        var ran = Controller.Tick(now);
        _clock = _world.ClockState;
        return ran;
    }
}

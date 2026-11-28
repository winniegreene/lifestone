using Lifestone.Data.Motion;
using Lifestone.Data.Physics.Objects;

namespace Lifestone.Client.Movement;

/// <summary>
/// What the ghosts of the player's body ask of her weenie, read from the live one on the game thread and held still while a
/// plan is made on another thread (docs/wayfinding.md, "The ghost pilot"): the collision flags and her run rate. The live
/// weenie reads the session's qualities each time it is asked, which the game thread changes; a ghost stepped on the
/// thinking thread must not. Not retail: Lifestone's own.
/// </summary>
/// <remarks>
/// A walk's plan presses forward, the turn keys and the run key only, so a jump's speed and stamina are never asked of it. They
/// answer "not known" and count the ask (<see cref="JumpAsks"/>): a ghost that jumped would be a defect to see, not a guess to make. A leg
/// that jumps is planned on the game thread on ghosts of her live weenie (<c>NavRunner.Legs</c>), never on this copy.
/// </remarks>
public sealed class PilotWeenie : IPhysicsWeenie
{
    private bool _runKnown;
    private float _runRate = 1f;
    private bool _canJump;

    /// <summary>A copy of <paramref name="live"/> as it answers now.</summary>
    public PilotWeenie(IPhysicsWeenie live)
    {
        ArgumentNullException.ThrowIfNull(live);
        Read(live);
    }

    /// <inheritdoc/>
    public bool IsCreature { get; private set; }

    /// <inheritdoc/>
    public bool IsThePlayer { get; private set; }

    /// <inheritdoc/>
    public bool IsPlayer { get; private set; }

    /// <inheritdoc/>
    public bool IsPK { get; private set; }

    /// <inheritdoc/>
    public bool IsPKLite { get; private set; }

    /// <inheritdoc/>
    public bool IsImpenetrable { get; private set; }

    /// <summary>How often a ghost asked a jump question: a walk's plan makes no jump, so 0 in every plan.</summary>
    public int JumpAsks { get; private set; }

    /// <summary>Reads <paramref name="live"/> again (the game thread, while no plan is being made on another).</summary>
    public void Read(IPhysicsWeenie live)
    {
        ArgumentNullException.ThrowIfNull(live);
        IsCreature = live.IsCreature;
        IsThePlayer = live.IsThePlayer;
        IsPlayer = live.IsPlayer;
        IsPK = live.IsPK;
        IsPKLite = live.IsPKLite;
        IsImpenetrable = live.IsImpenetrable;
        _runKnown = live.TryGetRunRate(out _runRate);
        _canJump = live.CanJump(1f); // by her load alone (the interpreter asks it with every motion it queues, for the jump a pending motion would refuse)
    }

    /// <inheritdoc/>
    public bool TryGetRunRate(out float rate)
    {
        rate = _runRate;
        return _runKnown;
    }

    /// <inheritdoc/>
    public bool TryGetJumpVelocity(float extent, out float velocityZ)
    {
        JumpAsks++;
        velocityZ = 0f;
        return false;
    }

    /// <inheritdoc/>
    public bool CanJump(float extent) => _canJump;

    /// <inheritdoc/>
    public bool TryGetJumpStaminaCost(float extent, out int staminaCost)
    {
        JumpAsks++;
        staminaCost = 0;
        return false;
    }
}

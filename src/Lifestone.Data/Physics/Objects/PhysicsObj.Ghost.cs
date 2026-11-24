using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics.World;

namespace Lifestone.Data.Physics.Objects;

/// <summary>
/// The ghost of a <see cref="PhysicsObj"/>: an object that takes another's whole state and is then stepped on its own,
/// so a planner can run the player's real body ahead of time (docs/physics.md section 17). Not retail: Lifestone's own.
/// </summary>
public sealed partial class PhysicsObj
{
    private readonly bool _ghost;
    private bool _ghostOfPlayer;

    /// <summary>
    /// True for an object made by <see cref="MakeGhost"/>: it is not in its world's object table, casts no shadows (no
    /// other object meets it) and never waits in the world's lost cell. It collides with the world as any object does.
    /// </summary>
    public bool IsGhost => _ghost;

    /// <summary>
    /// Makes a ghost in <paramref name="world"/>: an object as the public constructor makes one, outside the world's
    /// object table. It stands nowhere until <see cref="CopyStateFrom"/> gives it a state.
    /// </summary>
    /// <param name="world">The world it collides with (a <see cref="GhostWorld"/>'s, or the source's own).</param>
    /// <param name="setup">The source's Setup (the same instance).</param>
    /// <param name="id">The source's id: the collision table and the weenie's rules read it.</param>
    /// <param name="weenie">Its weenie: the source's own, or a frozen copy of what physics asks of it.</param>
    /// <param name="motionTable">A motion table player of its own over the source's table, or null for a source without one.</param>
    /// <param name="scale">The source's scale.</param>
    /// <param name="ofPlayer">True for the ghost of the client's own player: it answers <see cref="IsThePlayer"/> before its first copy too.</param>
    public static PhysicsObj MakeGhost(PhysicsWorld world, PhysicsSetup? setup, uint id, IPhysicsWeenie? weenie, MotionPlayer? motionTable, float scale = 1f, bool ofPlayer = false) =>
        new(world, setup, id, weenie, motionTable, scale, ghost: true) { _ghostOfPlayer = ofPlayer };

    /// <summary>
    /// Makes this object's state equal to <paramref name="source"/>'s, so that the same commands and the same world step
    /// both to the same place, bit for bit: position and cell, state bits, velocity, contact, the collision table, the
    /// shadows, the posed parts, and with <paramref name="withMotion"/> the motion table's player, the movement manager
    /// (interpreter and MoveTo), the position managers and the target manager.
    /// </summary>
    /// <remarks>
    /// <para>The two objects have the same Setup and scale, and with <paramref name="withMotion"/> both or neither a motion
    /// table. This object's world holds the source's cell (the same world, or a <see cref="GhostWorld"/> synced with it).
    /// The world's own clock is not an object's state: copy <see cref="PhysicsWorld.ClockState"/> as well.</para>
    /// <para>Not copied: <see cref="World"/>, <see cref="Events"/>, <see cref="TargetWorld"/> and <see cref="Weenie"/>,
    /// which are each object's own. <see cref="LastTransitionObstacle"/> keeps its kind and normal and drops the object,
    /// which belongs to the source's world.</para>
    /// <para>Nothing is reported, played or placed: no event, no hook, no transition. Allocates nothing once warm.</para>
    /// </remarks>
    /// <param name="source">The object to copy.</param>
    /// <param name="withMotion">False copies the body only (a frozen copy of an object the planner's world just stands in place).</param>
    /// <exception cref="ArgumentException">A different Setup or scale, or one has a motion table and the other none.</exception>
    /// <exception cref="InvalidOperationException">This object's world does not hold the source's cell.</exception>
    public void CopyStateFrom(PhysicsObj source, bool withMotion = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!ReferenceEquals(Setup, source.Setup) || Scale != source.Scale)
        {
            throw new ArgumentException("a copy needs the source's Setup and scale", nameof(source));
        }

        if (withMotion && ((MotionPlayer is null) != (source.MotionPlayer is null) || (Movement is null) != (source.Movement is null)))
        {
            throw new ArgumentException("a copy with its motion needs a motion table and a movement manager exactly when the source has them", nameof(source));
        }

        PhysCell? cell = null;
        if (source.Cell is { } sourceCell)
        {
            cell = ReferenceEquals(World, source.World) ? sourceCell : World.GetCell(sourceCell.Id);
            if (!ReferenceEquals(cell, sourceCell))
            {
                throw new InvalidOperationException(
                    $"the copy's world does not hold the source's cell 0x{sourceCell.Id:X8} (sync the ghost world before copying)");
            }
        }

        if (!_ghost)
        {
            RemoveShadowsFromCells();
        }

        _ghostOfPlayer = source.IsThePlayer;
        Position = source.Position;
        Cell = cell;
        State = source.State;
        TransientState = source.TransientState;
        Velocity = source.Velocity;
        Acceleration = source.Acceleration;
        Omega = source.Omega;
        CachedVelocity = source.CachedVelocity;
        ContactPlane = source.ContactPlane;
        ContactPlaneCellId = source.ContactPlaneCellId;
        SlidingNormal = source.SlidingNormal;
        Friction = source.Friction;
        Elasticity = source.Elasticity;
        UpdateTime = source.UpdateTime;
        PlayerVector = source.PlayerVector;
        PlayerDistance = source.PlayerDistance;
        JumpedThisFrame = source.JumpedThisFrame;
        LastMoveWasAutonomous = source.LastMoveWasAutonomous;
        CollidingWithEnvironment = source.CollidingWithEnvironment;
        PlacementPending = source.PlacementPending;
        FixedWorldOnly = source.FixedWorldOnly;
        LastTransitionObstacle = source.LastTransitionObstacle with { Object = null };
        OwnTransitions = source.OwnTransitions;
        _stepTime = source._stepTime;
        _placementPassesPlayer = source._placementPassesPlayer;

        if (_parts.Length != source._parts.Length)
        {
            _parts = new PhysPart[source._parts.Length];
        }

        Array.Copy(source._parts, _parts, _parts.Length);

        var shadows = source._shadowCount;
        if (_shadowIds.Length < shadows)
        {
            Array.Resize(ref _shadowIds, shadows);
            Array.Resize(ref _shadowCells, shadows);
        }

        for (var i = 0; i < _shadowCells.Length; i++)
        {
            _shadowCells[i] = null;
        }

        _shadowCount = shadows;
        for (var i = 0; i < shadows; i++)
        {
            _shadowIds[i] = source._shadowIds[i];
            _shadowCells[i] = source._shadowCells[i] is null ? null : World.GetCell(source._shadowIds[i]);
        }

        if (!_ghost)
        {
            for (var i = 0; i < _shadowCount; i++)
            {
                if (_shadowCells[i] is not null)
                {
                    World.AddObjectShadow(_shadowIds[i], this);
                }
            }
        }

        if (source._collisionTable is { Count: > 0 } table)
        {
            _collisionTable ??= new Dictionary<uint, CollisionRecord>(table.Count);
            _collisionTable.Clear();
            foreach (var (id, record) in table)
            {
                _collisionTable[id] = record;
            }
        }
        else
        {
            _collisionTable?.Clear();
        }

        _endedCollisions.Clear();
        if (!withMotion)
        {
            return;
        }

        if (MotionPlayer is { } parts)
        {
            parts.CopyStateFrom(source.MotionPlayer!);
        }

        Movement?.CopyStateFrom(source.Movement!);
        if (source.Positions is { } positions)
        {
            (Positions ??= new PositionManager()).CopyStateFrom(positions, this);
        }
        else
        {
            Positions = null;
        }

        if (source._targets is { } targets)
        {
            Targets.CopyStateFrom(targets);
        }
        else
        {
            _targets = null;
        }
    }
}

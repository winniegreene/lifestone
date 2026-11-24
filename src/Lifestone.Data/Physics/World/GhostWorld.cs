using Lifestone.Data.Motion;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Terrain;

namespace Lifestone.Data.Physics.World;

/// <summary>
/// A second <see cref="PhysicsWorld"/> that mirrors a real one, for running the player's ghost ahead of time on another
/// thread (docs/physics.md section 17). It attaches the real world's own <see cref="LandblockCollision"/> objects, which
/// nothing changes once they are built, and holds a frozen copy of every moving object the real world has in a cell,
/// in the real world's shadow order, so a transition here meets what the same transition meets there. Not retail:
/// Lifestone's own.
/// </summary>
/// <remarks>
/// <para><b>Threads.</b> <see cref="Sync"/> reads the real world and so runs on the real world's thread. Between two
/// syncs one thread at a time may step ghosts here (<see cref="PhysicsObj.MakeGhost"/>) while the real world goes on.</para>
/// <para><b>What moves is frozen.</b> The copies stand where the real objects stood at the last sync. A door that opens
/// or a creature that walks afterwards is not here until the next one.</para>
/// </remarks>
public sealed class GhostWorld
{
    private readonly Dictionary<PhysicsObj, Copy> _copies = new(ReferenceEqualityComparer.Instance);
    private readonly List<PhysicsObj> _gone = [];
    private readonly List<LandblockCoord> _detach = [];
    private int _generation;

    /// <summary>Makes an empty ghost world with the real world's behaviour switches.</summary>
    public GhostWorld(PhysicsCompat compat)
    {
        ArgumentNullException.ThrowIfNull(compat);
        World = new PhysicsWorld(compat);
    }

    /// <summary>The mirror: ghosts are made in it and stepped in it.</summary>
    public PhysicsWorld World { get; }

    /// <summary>The frozen copies held now.</summary>
    public int CopyCount => _copies.Count;

    /// <summary>
    /// Makes the mirror equal to <paramref name="real"/> as it is now: the same landblocks attached, a frozen copy of each
    /// moving object that is in a cell, and each cell's list of them in the same order. <paramref name="self"/> (the object
    /// whose ghost will be stepped here) is left out, as an object's own transition passes its own shadow.
    /// </summary>
    /// <param name="real">The world to mirror; read on the calling thread.</param>
    /// <param name="self">The object to leave out, or null.</param>
    public void Sync(PhysicsWorld real, PhysicsObj? self)
    {
        ArgumentNullException.ThrowIfNull(real);
        SyncBlocks(real);

        _generation++;
        foreach (var list in World.ObjectShadows.Values)
        {
            list.Clear();
        }

        foreach (var (cellId, shadows) in real.ObjectShadows)
        {
            if (shadows.Count == 0)
            {
                continue;
            }

            if (!World.ObjectShadows.TryGetValue(cellId, out var mirror))
            {
                World.ObjectShadows.Add(cellId, mirror = new List<PhysicsObj>(shadows.Count));
            }

            foreach (var obj in shadows)
            {
                if (ReferenceEquals(obj, self) || obj.IsGhost)
                {
                    continue;
                }

                mirror.Add(Mirror(obj));
            }
        }

        _gone.Clear();
        foreach (var (obj, copy) in _copies)
        {
            if (copy.Generation != _generation)
            {
                _gone.Add(obj);
            }
        }

        foreach (var obj in _gone)
        {
            _copies.Remove(obj);
        }

        _gone.Clear();
    }

    /// <summary>The frozen copy of a real object as of the last <see cref="Sync"/>, or null when it was in no cell then.</summary>
    public PhysicsObj? CopyOf(PhysicsObj real) => _copies.TryGetValue(real, out var copy) ? copy.Object : null;

    private void SyncBlocks(PhysicsWorld real)
    {
        _detach.Clear();
        foreach (var (coord, block) in World.Blocks)
        {
            if (!real.Blocks.TryGetValue(coord, out var theirs) || !ReferenceEquals(theirs, block))
            {
                _detach.Add(coord);
            }
        }

        foreach (var coord in _detach)
        {
            World.Detach(coord);
        }

        _detach.Clear();
        foreach (var (coord, block) in real.Blocks)
        {
            if (!World.Blocks.ContainsKey(coord))
            {
                World.Attach(block);
            }
        }
    }

    /// <summary>The copy of <paramref name="real"/> for this sync: made on first sight, brought up to date once a sync.</summary>
    private PhysicsObj Mirror(PhysicsObj real)
    {
        if (!_copies.TryGetValue(real, out var copy))
        {
            copy = new Copy(PhysicsObj.MakeGhost(World, real.Setup, real.Id, FrozenWeenie.Of(real.Weenie, null), motionTable: null, real.Scale));
            _copies.Add(real, copy);
        }

        if (copy.Generation != _generation)
        {
            copy.Generation = _generation;
            copy.Object.SetWeenie(FrozenWeenie.Of(real.Weenie, copy.Object.Weenie as FrozenWeenie));
            copy.Object.CopyStateFrom(real, withMotion: false);
        }

        return copy.Object;
    }

    private sealed class Copy(PhysicsObj obj)
    {
        public PhysicsObj Object { get; } = obj;

        public int Generation { get; set; }
    }
}

/// <summary>
/// What collisions ask of a weenie, read once (<see cref="GhostWorld"/>'s copies): the flags
/// <c>CPhysicsObj::FindObjCollisions</c> and <c>OBJECTINFO::init</c> read. The motion questions answer "not known":
/// a frozen copy does not move.
/// </summary>
public sealed class FrozenWeenie : IPhysicsWeenie
{
    private FrozenWeenie(IPhysicsWeenie source)
    {
        IsCreature = source.IsCreature;
        IsThePlayer = source.IsThePlayer;
        IsPlayer = source.IsPlayer;
        IsPK = source.IsPK;
        IsPKLite = source.IsPKLite;
        IsImpenetrable = source.IsImpenetrable;
    }

    /// <inheritdoc/>
    public bool IsCreature { get; }

    /// <inheritdoc/>
    public bool IsThePlayer { get; }

    /// <inheritdoc/>
    public bool IsPlayer { get; }

    /// <inheritdoc/>
    public bool IsPK { get; }

    /// <inheritdoc/>
    public bool IsPKLite { get; }

    /// <inheritdoc/>
    public bool IsImpenetrable { get; }

    /// <summary>The frozen flags of <paramref name="source"/> (null for none): <paramref name="held"/> when it still says the same.</summary>
    public static FrozenWeenie? Of(IPhysicsWeenie? source, FrozenWeenie? held)
    {
        if (source is null)
        {
            return null;
        }

        return held is not null
            && held.IsCreature == source.IsCreature
            && held.IsThePlayer == source.IsThePlayer
            && held.IsPlayer == source.IsPlayer
            && held.IsPK == source.IsPK
            && held.IsPKLite == source.IsPKLite
            && held.IsImpenetrable == source.IsImpenetrable
            ? held
            : new FrozenWeenie(source);
    }

    /// <inheritdoc/>
    public bool TryGetRunRate(out float rate)
    {
        rate = 0f;
        return false;
    }

    /// <inheritdoc/>
    public bool TryGetJumpVelocity(float extent, out float velocityZ)
    {
        velocityZ = 0f;
        return false;
    }

    /// <inheritdoc/>
    public bool CanJump(float extent) => false;

    /// <inheritdoc/>
    public bool TryGetJumpStaminaCost(float extent, out int staminaCost)
    {
        staminaCost = 0;
        return false;
    }
}

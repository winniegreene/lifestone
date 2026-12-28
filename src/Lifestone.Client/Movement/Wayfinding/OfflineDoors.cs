using Lifestone.Client.Physics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Dat;
using Lifestone.Data.Motion;
using Lifestone.Data.World;
using Lifestone.Data.Physics.Objects;
using DatSetup = DatReaderWriter.DBObjs.Setup;
using PhysicsState = Lifestone.Data.Physics.PhysicsState;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// The doors of an offline walk's world, standing in the server-object host and worked as ACE works them (docs/session.md section 217.4): the server's placed doors
/// (<see cref="OfflineWalkRequest.Placed"/>) or, without them, the door-lever table's doors near the walk (<see cref="OfflineWalkRequest.LeverDoors"/>).
/// </summary>
/// <remarks>
/// <para><b>A Use of a door</b> is <c>Door.ActOnUse</c> (<c>Door.cs:86-117</c> @95ef426d): an unlocked door, or a locked one used from behind it (<see cref="DoorCrossings.Behind"/>), opens when shut and
/// shuts when open; a locked one used from its front stays shut and the walk reads the refusal, as the live feed reads its sound. A Use from beyond the door's use radius is taken too, and counted
/// (<see cref="UsesBeyondReach"/>): live, ACE walks her within it first, and that walk is not in the rig.</para>
/// <para><b>A lever</b> does what ACE does (<see cref="DoorLevers"/>' remarks): it opens a shut door at once and shuts an open one. The server's check of its use radius is made here: a Use from
/// beyond it does nothing (the runner never sends such a Use). The levers have no body here.</para>
/// <para><b>The reset</b> (<c>Door.Reset</c>): its reset interval after the last use, a door shuts again, or opens again when it stands open by default, and its lock is ACE's at start again.</para>
/// <para><b>A key</b> (<see cref="Keys"/>) takes the lock off a shut, locked door and leaves it shut (<c>UnlockerHelper.UseUnlocker</c>, <c>Lock.cs</c> @95ef426d).</para>
/// <para><b>The lock</b> is the walk's to read, as live: unknown until the runner asks (<see cref="ReadLock"/>, the appraisal, <c>AppraiseInfo.cs:135</c>), then ACE's. One thread, the rig's.</para>
/// </remarks>
/// <param name="table">The door-lever table: a door it holds is worked by its levers.</param>
/// <param name="host">The walk's server-object host.</param>
/// <param name="dats">The dats (the doors' and the levers' Setups).</param>
/// <param name="body">The walker's body (its radius and height, for the use radius).</param>
/// <param name="bodyAt">Where the walker stands.</param>
public sealed class OfflineDoors(DoorLevers table, ServerObjectPhysicsHost host, DatSet dats, PhysicsObj body, Func<CellFrame> bodyAt) : INavDoorFeed
{
    private readonly Func<uint, float?> _extent = DoorCrossings.SetupExtents(dats);
    private readonly Dictionary<uint, Door> _doors = [];
    private readonly Dictionary<uint, (Door Door, DoorLever Lever)> _levers = [];
    private readonly Dictionary<uint, double> _resetsAt = [];

    /// <summary>The simulated clock, in seconds; the rig sets it every frame.</summary>
    public double Now { get; set; }

    /// <summary>The doors placed.</summary>
    public int Placed => _doors.Count;

    /// <summary>The doors placed that a lever of the table opens.</summary>
    public int LeverDoorsPlaced { get; private set; }

    /// <summary>The levers Used, in order.</summary>
    public List<uint> Used { get; } = [];

    /// <summary>The doors Used, in order.</summary>
    public List<uint> DoorsUsed { get; } = [];

    /// <summary>The key she carries that fits a door's lock, by the door, or null for none; null: she carries no key.</summary>
    public Func<uint, uint?>? Keys { get; set; }

    /// <summary>The doors a key took the lock off, in order.</summary>
    public List<uint> Unlocked { get; } = [];

    /// <summary>Uses of a door from beyond its use radius: ACE takes such a Use once its own walk has brought her within it, and that walk is not in the rig.</summary>
    public int UsesBeyondReach { get; private set; }

    /// <inheritdoc/>
    public int Version { get; private set; }

    /// <summary>Places the table's doors of <paramref name="landblocks"/> shut: doors a player cannot Use, never locked (door-levers.json's <c>kinds_mean</c>).</summary>
    /// <param name="landblocks">The landblocks whose doors stand in the walk's world.</param>
    public void PlaceLevered(IEnumerable<ushort> landblocks)
    {
        ArgumentNullException.ThrowIfNull(landblocks);
        foreach (var landblock in landblocks.Distinct())
        {
            foreach (var row in table.In(landblock))
            {
                Add(new Door(row.Guid, "Door", row.At, row.SetupId, row.Scale, (uint)PhysicsState.ReportCollisions, false, false, false, row.ResetSeconds, null, row.Levers), new ServerObjectDescription(row.Guid, row.SetupId, row.Scale, (uint)PhysicsState.ReportCollisions, IsCreature: false, IsSelf: false, DescriptionFlags: DoorCrossings.DoorFlag));
            }
        }
    }

    /// <summary>Places one of the server's doors as ACE makes it: shut, or open when it stands open by default; with the table's levers when the table holds it.</summary>
    /// <param name="placed">The door (<see cref="PlacedObject.Door"/> is not null).</param>
    public void Place(PlacedObject placed)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var door = placed.Door ?? throw new ArgumentException($"0x{placed.Guid:X8} ({placed.Name}) is no door", nameof(placed));
        var shut = placed.PhysicsState & ~(uint)PhysicsState.Ethereal;
        Add(new Door(placed.Guid, placed.Name, placed.At, placed.SetupId, placed.Scale, shut, door.Usable, door.Locked, door.DefaultOpen, door.ResetSeconds, door.UseRadius, table.Of(placed.Guid)?.Levers ?? []), placed.Description);
    }

    private void Add(Door door, in ServerObjectDescription description)
    {
        if (_doors.ContainsKey(door.Guid))
        {
            return;
        }

        _doors[door.Guid] = door;
        host.Create(description, door.At);
        foreach (var lever in door.Levers)
        {
            _levers[lever.Guid] = (door, lever);
        }

        LeverDoorsPlaced += door.Levers.Count > 0 ? 1 : 0;
        Version++;
    }

    /// <summary>Resets each door whose reset interval has run out since its last use (ACE <c>Door.Reset</c>).</summary>
    public void Tick()
    {
        if (_resetsAt.Count == 0)
        {
            return;
        }

        foreach (var (guid, at) in _resetsAt.ToArray())
        {
            if (Now >= at && _doors.TryGetValue(guid, out var door))
            {
                _resetsAt.Remove(guid);
                door.Relock();
                host.SetState(guid, door.DefaultOpen ? door.ShutState | (uint)PhysicsState.Ethereal : door.ShutState);
            }
        }
    }

    /// <inheritdoc/>
    public void Fill(List<NavDoor> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        foreach (var guid in _doors.Keys)
        {
            if (TryGet(guid, out var door))
            {
                into.Add(door);
            }
        }
    }

    /// <inheritdoc/>
    public bool TryGet(uint guid, out NavDoor door)
    {
        door = default;
        if (!_doors.TryGetValue(guid, out var row) || !host.TryGetObject(guid, out var obj))
        {
            return false;
        }

        var radius = _extent(row.SetupId) is { } r and > 0f ? r * row.Scale : DoorCrossings.UnknownRadiusMetres;
        bool? locked = row.LockedFrom is not null ? row.Locked : row.Usable ? null : false;
        door = new NavDoor(guid, row.At, radius, (obj.State & PhysicsState.Ethereal) != 0, locked, Unusable: !row.Usable, row.LockedFrom, row.Name, row.UseRadius);
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>The appraisal's answer at once: ACE's own lock.</remarks>
    public void ReadLock(uint guid)
    {
        if (_doors.TryGetValue(guid, out var door))
        {
            door.LockedFrom ??= "appraised";
        }
    }

    /// <inheritdoc/>
    /// <remarks><c>Door.ActOnUse</c> (the class remarks). A door a player cannot Use does nothing, as ACE's player cannot Use one.</remarks>
    public ActionHandle? Use(uint guid)
    {
        DoorsUsed.Add(guid);
        if (!_doors.TryGetValue(guid, out var door) || !door.Usable || !host.TryGetObject(guid, out var obj))
        {
            return null;
        }

        var at = bodyAt();
        if (Gap(at, door.At, door.SetupId, door.Scale) is { } gap && door.UseRadius is { } reach && gap > reach)
        {
            UsesBeyondReach++;
        }

        if (door.Locked && !DoorCrossings.Behind(door.At, NavMap.FromCellFrame(at).Global))
        {
            door.LockedFrom = DoorRefusals.RefusedUse; // "The door is locked!" and the sound 0x94, which the live feed reads
            return null;
        }

        var open = (obj.State & PhysicsState.Ethereal) != 0;
        host.SetState(guid, open ? door.ShutState : door.ShutState | (uint)PhysicsState.Ethereal);
        _resetsAt[guid] = Now + door.ResetSeconds;
        return null;
    }

    /// <inheritdoc/>
    public uint? KeyTo(uint door) => Keys?.Invoke(door);

    /// <inheritdoc/>
    public ActionHandle? Unlock(uint door, uint key)
    {
        if (_doors.TryGetValue(door, out var row) && row.Locked && host.TryGetObject(door, out var obj) && (obj.State & PhysicsState.Ethereal) == 0)
        {
            row.Unlock();
            Unlocked.Add(door);
        }

        return null;
    }

    /// <inheritdoc/>
    public IReadOnlyList<DoorCrossing> Crossings(IReadOnlyList<NavDoor> doors, INavPathSource paths) => DoorCrossings.Map(doors, paths, gates: true);

    /// <inheritdoc/>
    public IReadOnlyList<NavLever> LeversOf(uint door) =>
        _doors.TryGetValue(door, out var row) ? [.. row.Levers.Select(l => new NavLever(l.Guid, l.At, l.UseRadius))] : [];

    /// <inheritdoc/>
    public float? LeverGap(uint lever, in CellFrame body) =>
        _levers.TryGetValue(lever, out var pair) ? Gap(body, pair.Lever.At, pair.Lever.SetupId, pair.Lever.Scale) : null;

    /// <inheritdoc/>
    public ActionHandle? UseLever(uint lever)
    {
        Used.Add(lever);
        if (!_levers.TryGetValue(lever, out var pair) || LeverGap(lever, bodyAt()) is not { } gap || gap > pair.Lever.UseRadius || !host.TryGetObject(pair.Door.Guid, out var obj))
        {
            return null;
        }

        var open = (obj.State & PhysicsState.Ethereal) != 0;
        host.SetState(pair.Door.Guid, open ? pair.Door.ShutState : pair.Door.ShutState | (uint)PhysicsState.Ethereal);
        _resetsAt[pair.Door.Guid] = Now + pair.Door.ResetSeconds;
        return null;
    }

    /// <summary>The gap between her body at <paramref name="at"/> and an object's cylinder as ACE measures a Use (<c>WorldObject.GetCylinderDistance</c>), or null for a Setup not in the dats.</summary>
    private float? Gap(in CellFrame at, in CellFrame of, uint setupId, float scale)
    {
        if (!dats.TryGetPortal<DatSetup>(setupId, out var setup) || setup is null)
        {
            return null;
        }

        return PositionFrames.CylinderDistance((body.Setup?.Radius ?? 0f) * body.Scale, (body.Setup?.Height ?? 0f) * body.Scale, at, setup.Radius * scale, setup.Height * scale, of);
    }

    /// <summary>A door of the walk's world and its state.</summary>
    private sealed class Door(uint guid, string name, CellFrame at, uint setupId, float scale, uint shutState, bool usable, bool defaultLocked, bool defaultOpen, float resetSeconds, float? useRadius, IReadOnlyList<DoorLever> levers)
    {
        private readonly bool _lockedByDefault = defaultLocked;

        public uint Guid => guid;

        public string Name => name;

        public CellFrame At => at;

        public uint SetupId => setupId;

        public float Scale => scale;

        /// <summary>Its physics state while shut: ACE's for it, less Ethereal.</summary>
        public uint ShutState => shutState;

        public bool Usable => usable;

        public bool DefaultOpen => defaultOpen;

        public float ResetSeconds => resetSeconds;

        public float? UseRadius => useRadius;

        public IReadOnlyList<DoorLever> Levers => levers;

        /// <summary>ACE's lock: its default until a key takes it off, and again once the door resets.</summary>
        public bool Locked { get; private set; } = defaultLocked;

        /// <summary>Where the walk read the lock from (<c>appraised</c>, <c>refused-use</c> or the server's word after a key), or null while it has not.</summary>
        public string? LockedFrom { get; set; }

        public void Unlock()
        {
            Locked = false;
            LockedFrom = "property-update";
        }

        public void Relock() => Locked = _lockedByDefault;
    }
}

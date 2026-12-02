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
/// The lever doors of an offline walk's world (<see cref="OfflineWalkRequest.LeverDoors"/>): each door of the table near the walk stands shut in the server-object host, and a Use of a lever
/// does what ACE does (<see cref="DoorLevers"/>' remarks): it opens a shut door at once and shuts an open one, and the door shuts again its reset interval after the last use. The server's check
/// of the use radius is made here too: a Use from beyond it does nothing (live, ACE would walk her towards the lever first; the runner never sends such a Use).
/// </summary>
/// <remarks>
/// The door's physics state is ReportCollisions while shut and gains Ethereal while open, as <c>Door.Open</c> sets it. The levers have no body here. One thread, the rig's.
/// </remarks>
public sealed class OfflineLeverDoors : INavDoorFeed
{
    private readonly DoorLevers _table;
    private readonly ServerObjectPhysicsHost _host;
    private readonly DatSet _dats;
    private readonly Func<uint, float?> _extent;
    private readonly PhysicsObj _body;
    private readonly Func<CellFrame> _bodyAt;
    private readonly Dictionary<uint, LeveredDoor> _doors = [];
    private readonly Dictionary<uint, (LeveredDoor Door, DoorLever Lever)> _levers = [];
    private readonly Dictionary<uint, double> _shutsAt = [];

    /// <summary>Places the table's doors of <paramref name="landblocks"/> shut in <paramref name="host"/>.</summary>
    /// <param name="table">The door-lever table.</param>
    /// <param name="landblocks">The landblocks whose doors stand in the walk's world.</param>
    /// <param name="host">The walk's server-object host.</param>
    /// <param name="dats">The dats (the doors' and the levers' Setups).</param>
    /// <param name="body">The walker's body (its radius and height, for the use radius).</param>
    /// <param name="bodyAt">Where the walker stands.</param>
    public OfflineLeverDoors(DoorLevers table, IEnumerable<ushort> landblocks, ServerObjectPhysicsHost host, DatSet dats, PhysicsObj body, Func<CellFrame> bodyAt)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(landblocks);
        _table = table;
        _host = host ?? throw new ArgumentNullException(nameof(host));
        _dats = dats ?? throw new ArgumentNullException(nameof(dats));
        _extent = DoorCrossings.SetupExtents(dats);
        _body = body ?? throw new ArgumentNullException(nameof(body));
        _bodyAt = bodyAt ?? throw new ArgumentNullException(nameof(bodyAt));
        foreach (var landblock in landblocks.Distinct())
        {
            foreach (var door in table.In(landblock))
            {
                _doors[door.Guid] = door;
                host.Create(new ServerObjectDescription(door.Guid, door.SetupId, door.Scale, (uint)PhysicsState.ReportCollisions, IsCreature: false, IsSelf: false, DescriptionFlags: DoorCrossings.DoorFlag), door.At);
                foreach (var lever in door.Levers)
                {
                    _levers[lever.Guid] = (door, lever);
                }
            }
        }
    }

    /// <summary>The simulated clock, in seconds; the rig sets it every frame.</summary>
    public double Now { get; set; }

    /// <summary>The doors placed.</summary>
    public int Placed => _doors.Count;

    /// <summary>The levers Used, in order.</summary>
    public List<uint> Used { get; } = [];

    /// <summary>Shuts each open door whose reset interval has run out since its last use (ACE <c>Door.Reset</c>).</summary>
    public void Tick()
    {
        if (_shutsAt.Count == 0)
        {
            return;
        }

        foreach (var (guid, at) in _shutsAt.ToArray())
        {
            if (Now >= at)
            {
                _shutsAt.Remove(guid);
                _host.SetState(guid, (uint)PhysicsState.ReportCollisions);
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
        if (!_doors.TryGetValue(guid, out var row) || !_host.TryGetObject(guid, out var obj))
        {
            return false;
        }

        var radius = _extent(row.SetupId) is { } r and > 0f ? r * row.Scale : DoorCrossings.UnknownRadiusMetres;
        door = new NavDoor(guid, row.At, radius, (obj.State & PhysicsState.Ethereal) != 0, Locked: false, Unusable: true, Name: "Door");
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>Never called by the runner for these doors (none can be Used); it does nothing, as ACE's player cannot Use one.</remarks>
    public ActionHandle? Use(uint guid) => null;

    /// <inheritdoc/>
    public IReadOnlyList<DoorCrossing> Crossings(IReadOnlyList<NavDoor> doors, INavPathSource paths) => DoorCrossings.Map(doors, paths, gates: true);

    /// <inheritdoc/>
    public IReadOnlyList<NavLever> LeversOf(uint door) =>
        _doors.TryGetValue(door, out var row) ? [.. row.Levers.Select(l => new NavLever(l.Guid, l.At, l.UseRadius))] : [];

    /// <inheritdoc/>
    public float? LeverGap(uint lever)
    {
        if (!_levers.TryGetValue(lever, out var pair) || !_dats.TryGetPortal<DatSetup>(pair.Lever.SetupId, out var setup) || setup is null)
        {
            return null;
        }

        var at = _bodyAt();
        return PositionFrames.CylinderDistance((_body.Setup?.Radius ?? 0f) * _body.Scale, (_body.Setup?.Height ?? 0f) * _body.Scale, at, setup.Radius * pair.Lever.Scale, setup.Height * pair.Lever.Scale, pair.Lever.At);
    }

    /// <inheritdoc/>
    public ActionHandle? UseLever(uint lever)
    {
        Used.Add(lever);
        if (!_levers.TryGetValue(lever, out var pair) || LeverGap(lever) is not { } gap || gap > pair.Lever.UseRadius || !_host.TryGetObject(pair.Door.Guid, out var obj))
        {
            return null;
        }

        var open = (obj.State & PhysicsState.Ethereal) != 0;
        _host.SetState(pair.Door.Guid, (uint)(open ? PhysicsState.ReportCollisions : PhysicsState.ReportCollisions | PhysicsState.Ethereal));
        _shutsAt[pair.Door.Guid] = Now + pair.Door.ResetSeconds;
        return null;
    }
}

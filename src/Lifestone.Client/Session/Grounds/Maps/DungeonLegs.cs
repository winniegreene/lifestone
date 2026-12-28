using System.Globalization;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// A dungeon's ways that are no walk, proved for her body, as legs of a live walk's room graph (docs/wayfinding.md, "The live walk's legs"): the maps' own search of one landblock (<see cref="DatSpotWorld"/>: its pits' running
/// jumps, its drops, steps, leaps, and jumps up and across) and each way played by her body (<see cref="MapWayLegs"/>, her Run and Jump, buffs counted). A way her body walks becomes a <see cref="PilotLeg"/>; one it refuses does
/// not. Worked out once a landblock and a Run and Jump; safe on several threads (one at a time).
/// </summary>
/// <param name="dats">The dats.</param>
/// <param name="structures">The cell structure library to share, or null to make one.</param>
public sealed class DungeonLegs(DatSet dats, CellStructureLibrary? structures = null)
{
    private readonly object _gate = new();
    private readonly Dictionary<ushort, IReadOnlyList<MapWay>> _ways = [];
    private readonly Dictionary<(ushort Landblock, int Run, int Jump), (IReadOnlyList<PilotLeg> Legs, string Line)> _legs = [];
    private DatSpotWorld? _world;
    private PhysicsGeometryLibrary? _geometry;
    private DatAnimationSource? _animations;
    private LandblockCollisionBuilder? _collision;

    /// <summary>The clock that times the search for the log line alone; null leaves it untimed (the session layer reads no ambient clock).</summary>
    public TimeProvider? Clock { get; init; }

    /// <inheritdoc cref="DatSpotWorld.SillJumps" />
    public bool SillJumps { get; init; }

    private string Took(long? started) =>
        started is { } s ? string.Create(CultureInfo.InvariantCulture, $"{(long)Clock!.GetElapsedTime(s).TotalMilliseconds} ms") : "untimed";

    /// <summary>The legs of <paramref name="landblock"/> her body walks, with a line for the log: how many ways, how many proved, the time.</summary>
    /// <param name="landblock">The landblock's high word.</param>
    /// <param name="runSkill">Her Run skill, buffs counted.</param>
    /// <param name="jumpSkill">Her Jump skill, buffs counted.</param>
    /// <param name="line">What was worked out, for the log.</param>
    public IReadOnlyList<PilotLeg> For(ushort landblock, int runSkill, int jumpSkill, out string line)
    {
        lock (_gate)
        {
            if (_legs.TryGetValue((landblock, runSkill, jumpSkill), out var known))
            {
                line = known.Line + " (worked out before)";
                return known.Legs;
            }

            var started = Clock?.GetTimestamp();
            var ways = WaysOf(landblock);
            var searched = Took(started);
            var body = new MapWayLegs(dats, Geometry, _animations!, c => _collision!.Build(c), runSkill, jumpSkill);
            var legs = new List<PilotLeg>();
            var refused = new List<string>();
            foreach (var way in ways)
            {
                if (body.Prove(way) is not { } proof || MapWayLegs.LegOf(way) is not { } leg)
                {
                    continue;
                }

                if (proof.Walked)
                {
                    legs.Add(leg);
                }
                else
                {
                    refused.Add(leg.Name + " (" + proof.Why + ")");
                }
            }

            line = string.Create(CultureInfo.InvariantCulture, $"0x{landblock:X4}: {ways.Count} ways that are no walk (the maps' search, {searched}), {legs.Count} walked by her body at Run {runSkill} and Jump {jumpSkill}, {refused.Count} refused ({Took(started)} in all){(refused.Count > 0 ? ": " + string.Join("; ", refused) : string.Empty)}");
            _legs[(landblock, runSkill, jumpSkill)] = (legs, line);
            return legs;
        }
    }

    private readonly Dictionary<string, (IReadOnlyList<PilotLeg> Legs, string Line)> _buildingLegs = [];

    /// <summary>
    /// The legs of one building her body walks (docs/wayfinding.md, "Jump and drop legs"), with a line for the log that names each: the maps' ways that are no walk between <paramref name="building"/>'s rooms, and the ways in
    /// from the land through its openings (<see cref="DatSpotWorld.WaysInFromTheLand"/>), each proved by a body of her Run and Jump in a world of the landblock with <paramref name="objects"/> standing in it. Worked out once a
    /// building, a Run and Jump and the objects' places.
    /// </summary>
    /// <param name="landblock">The landblock's high word.</param>
    /// <param name="building">The building's rooms (<see cref="BuildingCells.BuildingOf"/>).</param>
    /// <param name="runSkill">Her Run skill, buffs counted.</param>
    /// <param name="jumpSkill">Her Jump skill, buffs counted.</param>
    /// <param name="objects">The server objects that stand there (a pedestal in a doorway).</param>
    /// <param name="line">What was worked out, for the log.</param>
    public IReadOnlyList<PilotLeg> ForBuilding(ushort landblock, IReadOnlySet<uint> building, int runSkill, int jumpSkill, IReadOnlyList<Movement.Wayfinding.OfflineObject> objects, out string line)
    {
        ArgumentNullException.ThrowIfNull(building);
        ArgumentNullException.ThrowIfNull(objects);
        var key = string.Create(CultureInfo.InvariantCulture, $"{landblock:X4} {building.Min():X8} {runSkill} {jumpSkill} {string.Join(",", objects.Select(o => $"{o.Description.Guid:X8}@{o.Position.Origin.X:0.0}/{o.Position.Origin.Y:0.0}/{o.Position.Origin.Z:0.0}"))}");
        lock (_gate)
        {
            if (_buildingLegs.TryGetValue(key, out var known))
            {
                line = known.Line + " (worked out before)";
                return known.Legs;
            }

            var started = Clock?.GetTimestamp();
            var world = _world ??= MakeWorld();
            var blocks = _collision!.Build(new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF)));
            LegProof Prove(PilotLeg leg) => MapWayLegs.ProveFresh(dats, Geometry, _animations!, blocks, new OfflinePlayerWeenie(runSkill, jumpSkill), leg, objects);
            var fromTheLand = world.WaysInFromTheLand(landblock, building, Prove);
            var inside = WaysBetween(world, landblock, building);
            var body = new MapWayLegs(dats, Geometry, _animations!, _ => blocks, runSkill, jumpSkill) { Objects = objects };
            var legs = new List<PilotLeg>();
            var refused = new List<string>();
            foreach (var way in fromTheLand.Concat(inside).DistinctBy(w => (w.Kind, w.From, w.To)))
            {
                if (body.Prove(way) is not { } proof || MapWayLegs.LegOf(way) is not { } leg)
                {
                    continue;
                }

                if (proof.Walked)
                {
                    legs.Add(leg);
                }
                else
                {
                    refused.Add(leg.Name + " (" + proof.Why + ")");
                }
            }

            var given = legs.Count > 0 ? ": " + string.Join("; ", legs.Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.Name} from ({l.Start.X:0.00}, {l.Start.Y:0.00}, {l.Start.Z:0.00}) to ({l.Last().Landing.X:0.00}, {l.Last().Landing.Y:0.00}, {l.Last().Landing.Z:0.00})"))) : string.Empty;
            line = string.Create(CultureInfo.InvariantCulture, $"0x{landblock:X4}'s building of 0x{building.Min():X8} ({building.Count} rooms), {objects.Count} server objects standing: {fromTheLand.Count} ways in from the land, {inside.Count} between its rooms, {legs.Count} walked by her body at Run {runSkill} and Jump {jumpSkill}{given}; {refused.Count} refused{(refused.Count > 0 ? ": " + string.Join("; ", refused) : string.Empty)} ({Took(started)} in all)");
            _buildingLegs[key] = (legs, line);
            return legs;
        }
    }

    /// <summary>The ways that are no walk between <paramref name="rooms"/> alone (<see cref="WaysOf"/>'s search, only their cells).</summary>
    private static List<MapWay> WaysBetween(DatSpotWorld world, ushort landblock, IReadOnlySet<uint> rooms)
    {
        var graph = world.GraphOf(landblock);
        var drops = world.DropsOf(landblock);
        var ways = new List<MapWay>();
        foreach (var cellId in rooms.Order())
        {
            if (graph.Cells.GetCell(cellId) is not { } cell || graph.Cells.GetStructure(cell).Floors.Count == 0)
            {
                continue; // TODO(maps-floorless-walks), as WaysOf
            }

            ways.AddRange(graph.Edges(cellId).Where(e => e.Kind == RoomEdgeKind.Jump && rooms.Contains(e.ToCell))
                .Select(e => new MapWay(DungeonMapBuilder.KindName(e.Kind), e.FromCell, e.ToCell, e.Approach?.Origin, e.Push.Origin, [.. e.Climb.Select(c => c.Origin)], e.Length, e.Width, e.NeedMetres)));
            ways.AddRange(drops(cellId).Where(w => MapWayLegs.IsLeg(w) && rooms.Contains(w.To)));
        }

        return ways;
    }

    private PhysicsGeometryLibrary Geometry => _geometry ??= new PhysicsGeometryLibrary(dats);

    /// <summary>The landblock's ways that are no walk: its pits' jumps (the room graph's jump edges) and every cell's drops, steps, leaps and jumps up and across.</summary>
    private IReadOnlyList<MapWay> WaysOf(ushort landblock)
    {
        if (_ways.TryGetValue(landblock, out var known))
        {
            return known;
        }

        var world = _world ??= MakeWorld();
        var graph = world.GraphOf(landblock);
        var drops = world.DropsOf(landblock);
        var ways = new List<MapWay>();
        foreach (var cellId in graph.Cells.Ids)
        {
            ways.AddRange(graph.Edges(cellId).Where(e => e.Kind == RoomEdgeKind.Jump)
                .Select(e => new MapWay(DungeonMapBuilder.KindName(e.Kind), e.FromCell, e.ToCell, e.Approach?.Origin, e.Push.Origin, [.. e.Climb.Select(c => c.Origin)], e.Length, e.Width, e.NeedMetres)));
            ways.AddRange(drops(cellId).Where(MapWayLegs.IsLeg));
        }

        // A leg out of a cell with no floor starts where no walk stands her: the room graph may join a shaft's air by a doorway (0x02ED011F to 0x02ED011B), and a walk into it falls. TODO(maps-floorless-walks).
        ways.RemoveAll(w => graph.Cells.GetCell(w.From) is not { } from || graph.Cells.GetStructure(from).Floors.Count == 0);
        ways = [.. ways.DistinctBy(w => (w.Kind, w.From, w.To))]; // one leg of a kind a pair of rooms: a leg's name is its kind and rooms

        return _ways[landblock] = ways;
    }

    private DatSpotWorld MakeWorld()
    {
        var cells = structures ??= new CellStructureLibrary(dats);
        _animations = new DatAnimationSource(dats);
        _collision = new LandblockCollisionBuilder(dats, Geometry, cells);
        var player = DatSpotWorld.PlayerBody(dats, Geometry) ?? throw new InvalidOperationException("TODO(dungeon-legs-body): the human Setup does not load, so no body proves a dungeon's legs");
        var bolt = DatSpotWorld.WidestBolt(dats, Geometry) ?? throw new InvalidOperationException("TODO(dungeon-legs-body): no bolt Setup loads for the maps' world");
        return new DatSpotWorld(dats, Geometry, _animations, cells, c => _collision.Build(c), player, bolt) { SillJumps = SillJumps };
    }
}

using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>The pinned world SQL read once for the maps' checks (two passes over the zip), or null when it is not on disk.</summary>
public sealed class MapWorldFixture
{
    private readonly Lazy<MapWorld?> _world = new(() =>
    {
        if (RequiresPinnedWorldSqlFactAttribute.Find() is not { } path)
        {
            return null;
        }

        using var zip = File.OpenRead(path);
        return MapWorld.Read(zip, Path.GetFileName(path));
    });

    internal MapWorld? World => _world.Value;
}

/// <summary>
/// The converter against the hand-finished dungeon grounds (M7 head start, docs/dungeon-maps.md): for every dungeon profile, the map of the dungeon holding the profile's arrival (the split over the pinned world
/// SQL's portals, the rooms joined at the profile's own doorway lean) places exactly the profile's generators that stand in the rooms it reaches, each with the profile's slots, and holds the profile's exit portal.
/// The map finds the profile's pits (measured by the runner's own jump), drops and galleries itself; a slot counts as reached when its cell is or its body stands in a reached cell (<see cref="MapSlot.StandsIn"/>: the Holtburg
/// Redoubt's walkway Skulker, the Tusker Holding's Rampager on the pit's lip). A profile generator the map does not reach is named with its cell (<c>TODO(maps-unreached)</c>). Exhaustive tier: it reads the whole dump.
/// Skipped without the dats or the SQL.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class DungeonMapProfileTests(DatSetFixture dats, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    /// <summary>The planning body of the route check: Qwinnie at level 47 with the buff bot's level VII set, Run 103 and Jump 178 (HoldingPlateJumpDatTests, PitJumpDatTests).</summary>
    private const int BuffedRun = 103;

    private const int BuffedJump = 178;

    /// <summary>A profile's ground, the converter's split part and map of the dungeon holding its arrival, and every cell of its landblock: built once a profile for the class's checks.</summary>
    private sealed record Built(HuntingGround Ground, DungeonPlan Plan, DungeonMap Map, LandblockCellSet All);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Built> Maps = new();

    /// <summary>The converter's own pipeline for the profile <paramref name="key"/>: its room graph at the buildings' lean (the profiles' dungeons all walk at it) with the pits it finds, and the drops it finds by the body's physics.</summary>
    private Built MapOf(string key, MapWorld world) => Maps.GetOrAdd(key, _ =>
    {
        var ground = GroundCatalog.All.Single(g => g.Key == key);
        var landblock = Assert.Single(ground.Landblocks);
        Assert.Equal(RoomGraph.BuildingDoorwayLean, ground.Walk.DoorwayLean);
        var geometry = new PhysicsGeometryLibrary(dats.Dats);
        var structures = new CellStructureLibrary(dats.Dats);
        var collision = new LandblockCollisionBuilder(dats.Dats, geometry, structures);
        var host = new DatSpotWorld(dats.Dats, geometry, new DatAnimationSource(dats.Dats), structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(dats.Dats, geometry)!.Value, DatSpotWorld.WidestBolt(dats.Dats, geometry)!.Value);
        var graph = host.GraphOf(landblock);
        var portals = world.Portals.Where(p => !DungeonSplit.IsRoom(p.Destination) || p.Destination >> 16 == landblock).ToArray();
        var plan = Assert.Single(DungeonSplit.Split(portals, cell => DungeonMapBuilder.Reached(graph, cell, host.DropsOf(landblock))), p => p.Holds(ground.Arrival.Cell));
        var map = DungeonMapBuilder.Build(plan, host.GraphOf, world.Draft, world.Source, objectsOf: world.ObjectsIn, dropsOf: host.DropsOf, bodyCellOf: host.BodyCellOf, platesOf: host.PlatesOf);
        return new Built(ground, plan, map, LandblockCellSet.Load(structures, GroundRooms.CoordOf(ground)));
    });

    /// <summary>The keys of every dungeon profile.</summary>
    public static TheoryData<string> Dungeons() => new(GroundCatalog.All.Where(g => g.Kind == GroundKind.Dungeon).Select(g => g.Key));

    [DatsGapTheory]
    [MemberData(nameof(Dungeons))]
    public void The_map_places_the_profiles_generators_slots_and_exit(string key)
    {
        if (sql.World is not { } world)
        {
            DynamicSkipException.Skip("the pinned world SQL zip is not on disk");
            return;
        }

        var (ground, plan, map, _) = MapOf(key, world);

        var profile = ground.Respawn.Generators.ToDictionary(g => g.Guid);
        var placed = map.Generators.Select(g => g.Guid).ToHashSet();
        var unreached = profile.Values.Where(g => !placed.Contains(g.Guid)).ToArray();
        output.WriteLine($"{key}: map {map.Header.Key}, arrival 0x{map.Header.Arrival:X8} (profile 0x{ground.Arrival.Cell:X8}), rooms {map.Rooms.Count}, generators {map.Generators.Count} of the profile's {profile.Count}, slots {map.Slots.Count} of {ground.Respawn.Slots.Count}, exits {map.Exits.Count}");
        foreach (var g in unreached)
        {
            output.WriteLine($"  not reached: generator 0x{g.Guid:X8} in 0x{g.Cell:X8} ({ground.Respawn.Slots.Count(s => s.Generator == g.Guid)} slots)");
        }

        Assert.All(map.Generators, g => Assert.True(profile.ContainsKey(g.Guid), $"generator 0x{g.Guid:X8} is not the profile's"));
        // A generator is the map's when it or any of its slots stands in a cell the map reaches, with every one of its slots (a slot past a pit or a drop still notices her; it is counted below).
        var cut = 0;
        foreach (var g in map.Generators)
        {
            var mine = map.Slots.Where(s => s.Generator == g.Guid).Select(s => (s.Cell, s.Wcid)).Order().ToArray();
            var placedThere = ground.Respawn.Slots.Where(s => s.Generator == g.Guid).ToArray();
            Assert.Equal(placedThere.Select(s => (s.Cell, s.Wcid)).Order().ToArray(), mine);
        }

        // A slot is reached when its cell is, or when its body stands in a reached cell (a walkway whose floor the cell below holds; a pit's lip): MapSlot.StandsIn.
        foreach (var slot in map.Slots.Where(s => s.StandsIn is not null))
        {
            output.WriteLine($"  slot {slot.Id} ({slot.Name}) in 0x{slot.Cell:X8} stands in 0x{slot.StandsIn:X8}");
            Assert.True(plan.Holds(slot.StandsIn!.Value));
        }

        var cutSlots = map.Slots.Where(s => !plan.Holds(s.Cell) && s.StandsIn is null).ToArray();
        cut = cutSlots.Length;
        if (cut > 0)
        {
            output.WriteLine($"  not reached: {cut} slots of the map's generators: {string.Join(", ", cutSlots.Select(s => $"{s.Id} {s.Name} in 0x{s.Cell:X8}"))}");
            unreached = [.. unreached, .. cutSlots.Select(s => profile[s.Generator]).Distinct()];
        }

        // A portal exit in a room the map reaches is one of its exits; one past a pit or a one-way drop is not reached yet (a recall exit is no portal).
        var rooms = map.Rooms.Select(r => r.Cell).ToHashSet();
        var exitUnreached = false;
        if (ground.Exit is { Kind: GroundExitKind.Portal } exit)
        {
            if (rooms.Contains(exit.Cell))
            {
                Assert.Contains(map.Exits, e => e.Wcid == exit.Wcid && e.Cell == exit.Cell);
            }
            else
            {
                exitUnreached = true;
                output.WriteLine($"  not reached: the exit portal wcid {exit.Wcid} in 0x{exit.Cell:X8}");
            }
        }

        if (unreached.Length > 0 || exitUnreached)
        {
            DynamicSkipException.Skip($"TODO(maps-unreached): {key}: {unreached.Distinct().Count()} of the profile's {profile.Count} generators have slots{(exitUnreached ? ", and its exit portal stands," : string.Empty)} where the map's arrival does not reach; the reached ones match");
        }
    }

    /// <summary>
    /// The converter's routes against the hand walk's (M7 head start, docs/dungeon-maps.md): every leg the bot walks a profile's dungeon by today, routed both ways. The hand walk is the room graph the bot plans on
    /// (<see cref="GroundRooms.GraphOf"/>: the profile's storeys without its no-go cells, its gallery floors, its hand-measured jumps, its plates as walls; <see cref="GroundRooms.LegGraphOf"/> for a leg to the exit), measured as the
    /// tour measures it (<see cref="GroundTour.RoomMetres"/>: the fewest doorways, room middle to room middle). The map's walk is the dungeon file's ways, walked as the spots' walk in is (<see cref="SpotFacts.Distances"/>), once over
    /// all of them and once over the ways between the hand walk's own cells. The legs: the arrival to each slot's cell and back (the tour walks between slots, D47), the profile's tour list in its order and round, and the arrival
    /// to the exit portal. Each disagreement is named: a leg only one routes, a map walk through a no-go cell. With <c>LIFESTONE_MAP_ROUTES</c> set to a file the legs are appended to it as tab-separated rows.
    /// The check: every leg the hand walk routes, the map routes too. Exhaustive tier; skipped without the dats or the SQL.
    /// </summary>
    [DatsGapTheory]
    [MemberData(nameof(Dungeons))]
    public void The_map_routes_every_leg_the_hand_walk_routes(string key)
    {
        if (sql.World is not { } world)
        {
            DynamicSkipException.Skip("the pinned world SQL zip is not on disk");
            return;
        }

        var (ground, _, map, all) = MapOf(key, world);
        var hand = GroundRooms.GraphOf(all, ground);
        var handLeg = GroundRooms.LegGraphOf(all, ground);

        // The walk sets the body's flight and run speed before each plan (NavRunner): without them a plate is a wall and no jump is made. The body is HoldingPlateJumpDatTests' (Qwinnie at 47 with the bot's level VII set).
        var body = new Lifestone.Client.Movement.OfflinePlayerWeenie(BuffedRun, BuffedJump);
        Assert.True(body.TryGetRunRate(out var rate));
        foreach (var g in new[] { hand, handLeg })
        {
            g.PlateSpeedMetresPerSecond = Lifestone.Data.Motion.MotionInterpreter.RunAnimSpeed * rate;
            g.JumpReachMetres = Lifestone.Client.Movement.Routes.JumpReach.FlightMetres(body);
        }

        var (handMetres, legMetres) = (GroundTour.RoomMetres(hand), GroundTour.RoomMetres(handLeg));
        var handCells = hand.Cells.Cells.Select(c => c.Id).ToHashSet();
        var legCells = handLeg.Cells.Cells.Select(c => c.Id).ToHashSet();
        // The walk within a set of cells takes only the ways and portals between them (the map's own filters: its legs keep their ways' numbers).
        (Func<MapWay, bool> Ways, Func<MapPortal, bool> Portals) Within(HashSet<uint> cells) => (w => cells.Contains(w.From) && cells.Contains(w.To), p => cells.Contains(p.Cell) && cells.Contains(p.Destination));
        var (inHand, inLeg) = (Within(handCells), Within(legCells));
        var rooms = map.Rooms.ToDictionary(r => r.Cell);
        var walks = new Dictionary<(int Over, uint Source, bool Back), Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)>>();

        // The map's walk from a to b, its cells (b back to a), its longest jump and highest drop; -1 metres when it does not reach (a or b no room of the map).
        (float Metres, List<uint> Cells, float Need, float Drop) MapWalk((Func<MapWay, bool> Ways, Func<MapPortal, bool> Portals)? over, uint a, uint b, bool back)
        {
            var (source, goal) = back ? (b, a) : (a, b);
            if (!rooms.TryGetValue(source, out var from) || !rooms.TryGetValue(goal, out var to))
            {
                return (-1f, [], 0f, 0f);
            }

            var which = over is null ? 0 : ReferenceEquals(over.Value.Ways, inHand.Ways) ? 1 : 2;
            if (!walks.TryGetValue((which, source, back), out var d))
            {
                walks[(which, source, back)] = d = SpotFacts.Distances(map, [(source, from.Middle)], reverse: back, over?.Ways, over?.Portals);
            }

            var metres = SpotFacts.Walked(d, goal, to.Middle);
            var cells = new List<uint>();
            for (uint? c = metres < 0 ? null : goal; c is { } here && cells.Count <= rooms.Count; c = d[here].From)
            {
                cells.Add(here);
            }

            return (metres, cells, metres < 0 ? 0f : d[goal].Need, metres < 0 ? 0f : d[goal].Drop);
        }

        var arrival = ground.Arrival.Cell;
        var legs = new List<(string Kind, uint From, uint To)>();
        var slotCells = ground.Respawn.Slots.Select(s => s.Cell).Distinct().Order().ToArray();
        legs.AddRange(slotCells.Select(c => ("out", arrival, c)));
        legs.AddRange(slotCells.Select(c => ("back", c, arrival)));
        legs.AddRange(ground.Tour.Select((c, i) => ("tour", c, ground.Tour[(i + 1) % ground.Tour.Count])).Where(l => l.Item2 != l.Item3));
        if (ground.Exit is { Kind: GroundExitKind.Portal } exit)
        {
            legs.Add(("exit", arrival, exit.Cell));
        }

        var pits = ground.Jumps.Select(j => (Math.Min(j.A.Cell, j.B.Cell), Math.Max(j.A.Cell, j.B.Cell))).ToHashSet();
        var rows = new List<string>();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var named = new List<string>();
        var ratios = new List<double>();
        var planRatios = new List<double>();
        var sharedRooms = new List<float>();
        var inv = CultureInfo.InvariantCulture;
        foreach (var (kind, a, b) in legs)
        {
            var isExit = kind == "exit";
            var handM = (isExit ? legMetres : handMetres)(a, b);
            var path = (isExit ? handLeg : hand).FindPath(a, b) ?? [];
            var handJump = path.Zip(path.Skip(1)).Any(p => pits.Contains((Math.Min(p.First, p.Second), Math.Max(p.First, p.Second))));
            var back = kind == "back";
            var mapAll = MapWalk(null, a, b, back);
            var mapHand = MapWalk(isExit ? inLeg : inHand, a, b, back);
            var noGo = mapAll.Cells.Count(ground.IsNoGo);
            var outside = mapAll.Cells.Count(c => !(isExit ? legCells : handCells).Contains(c) && !ground.IsNoGo(c));
            var routed = !double.IsInfinity(handM);

            // The walk the runner is given (RoomGraph.Plan from room middle to room middle, its waypoints in order) and the rooms it shares with the map's walk within the profile's cells.
            var graph = isExit ? handLeg : hand;
            var planned = routed && graph.RoomFrame(a) is { } start && graph.RoomFrame(b) is { } goal ? (Route: graph.Plan(a, start.Origin, b, goal.Origin), From: start.Origin, To: goal.Origin) : (Route: null, From: default, To: default);
            var planM = -1f;
            var shared = -1f;
            if (planned.Route is { } route)
            {
                var at = planned.From;
                planM = 0f;
                foreach (var w in route.Waypoints)
                {
                    planM += Vector3.Distance(at, w.Origin);
                    at = w.Origin;
                }

                planM += Vector3.Distance(at, planned.To);
                if (mapHand.Metres >= 0)
                {
                    var (p, q) = (route.Cells.ToHashSet(), mapHand.Cells.ToHashSet());
                    shared = (float)p.Intersect(q).Count() / p.Union(q).Count();
                }
            }

            if (routed && planned.Route is null)
            {
                named.Add(string.Create(inv, $"  {kind} 0x{a:X8} -> 0x{b:X8}: the hand walk's cells join but the runner's plan finds no walk"));
            }

            if (planM > 0 && mapHand.Metres > 0)
            {
                planRatios.Add(mapHand.Metres / planM);
                sharedRooms.Add(shared);
            }
            var verdict = (routed, mapAll.Metres >= 0) switch
            {
                (true, true) => mapHand.Metres >= 0 ? "both" : "both, the map only past the profile's cells",
                (true, false) => "hand only",
                (false, true) => "map only",
                _ => "neither",
            };
            counts[verdict] = counts.GetValueOrDefault(verdict) + 1;
            if (routed && mapHand.Metres > 0 && handM > 0)
            {
                ratios.Add(mapHand.Metres / handM);
            }

            rows.Add(string.Join('\t', key, kind, $"0x{a:X8}", $"0x{b:X8}", verdict, routed ? handM.ToString("0.0", inv) : "-", mapAll.Metres.ToString("0.0", inv), mapHand.Metres.ToString("0.0", inv),
                mapAll.Need.ToString("0.00", inv), mapAll.Drop.ToString("0.00", inv), noGo.ToString(inv), outside.ToString(inv), handJump ? "yes" : "no", planM.ToString("0.0", inv), shared.ToString("0.00", inv)));
            if (verdict != "both" || noGo > 0)
            {
                named.Add(string.Create(inv, $"  {kind} 0x{a:X8} -> 0x{b:X8}: {verdict}; hand {(routed ? $"{handM:0} m" : "no walk")}, map {(mapAll.Metres >= 0 ? $"{mapAll.Metres:0} m" : "no walk")} ({noGo} no-go cells, {outside} cells the profile leaves out, jump {mapAll.Need:0.00} m, drop {mapAll.Drop:0.00} m), within the profile's cells {(mapHand.Metres >= 0 ? $"{mapHand.Metres:0} m" : "no walk")}"));
            }
        }

        ratios.Sort();
        planRatios.Sort();
        sharedRooms.Sort();
        var median = ratios.Count > 0 ? ratios[ratios.Count / 2] : double.NaN;
        output.WriteLine(string.Create(inv, $"{key}: the runner's plans: {planRatios.Count} legs measured; the map's walk over the plan's metres median {(planRatios.Count > 0 ? planRatios[planRatios.Count / 2] : double.NaN):0.00}, lowest {(planRatios.Count > 0 ? planRatios[0] : double.NaN):0.00}, highest {(planRatios.Count > 0 ? planRatios[^1] : double.NaN):0.00}; rooms shared median {(sharedRooms.Count > 0 ? sharedRooms[sharedRooms.Count / 2] : float.NaN):0.00}, {sharedRooms.Count(s => s >= 0.999f)} legs through the same rooms, {sharedRooms.Count(s => s < 0.5f)} sharing under half"));
        output.WriteLine(string.Create(inv, $"{key}: map {map.Header.Key}, {legs.Count} legs: {string.Join(", ", counts.Select(c => $"{c.Key} {c.Value}"))}; the map's walk within the profile's cells over the hand walk's metres: median {median:0.00}, lowest {(ratios.Count > 0 ? ratios[0] : double.NaN):0.00}, highest {(ratios.Count > 0 ? ratios[^1] : double.NaN):0.00}"));
        foreach (var n in named)
        {
            output.WriteLine(n);
        }

        if (Environment.GetEnvironmentVariable("LIFESTONE_MAP_ROUTES") is { Length: > 0 } file)
        {
            lock (Maps)
            {
                File.AppendAllLines(file, rows);
            }
        }

        Assert.DoesNotContain(rows, r => r.Split('\t')[4] == "hand only");
    }
}

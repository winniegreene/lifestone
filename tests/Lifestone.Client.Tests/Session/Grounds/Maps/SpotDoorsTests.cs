using System.Numerics;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Tests;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The doors of the spot ranking (docs/dungeon-fit.md, "Doors"), on a made-up dungeon: the arrival's room R and a room B past a door at x 5 whose front faces the arrival. A slot in B and a place in it are behind
/// the door when it is shut to her, and the ranking leaves them out; a lever in R opens a door she may not use, and one in B does not.
/// </summary>
public sealed class SpotDoorsTests
{
    private const uint R = 0x57480210, B = 0x5748013D, Tusker = 236, Generator = 0x70001000, DoorGuid = 0x70001001, LeverGuid = 0x70001002;

    private static readonly SpotHer Her = new("Someone", 40, "a test", 0.005, new Dictionary<uint, SpotKill> { [Tusker] = new(Tusker, "Female Tusker", 2000, 10, 40, null, [0, 0, 0, 0, 0, 0]) })
    {
        RunMetresPerSecond = 5,
        Pace = new SpotPace(0, 2, 1),
    };

    private static readonly IReadOnlySet<string> NoKeys = new HashSet<string>();

    private static MapCandidate Candidate(int id, uint cell, Vector3 at) =>
        new(id, cell, at, [new MapLine(0, 8f, Clear: true)], [], [2f], [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f], 10f, 10f);

    /// <summary>R at the origin, a doorway into B over x 5 and one back; one slot in B at x 10; a place in R and one in B, each with the slot in a clear line.</summary>
    private static DungeonMap Map(IReadOnlyList<MapObject>? objects = null) => new(
        new DungeonMapHeader("test-5748", "Test", DungeonMapJson.Version, 0x5748, R, Vector3.Zero, 0.3f, null, null),
        [], [], [], [],
        [new MapWay("doorway", R, B, new Vector3(4, 0, 0), new Vector3(6, 0, 0), [], 2f, 2f), new MapWay("doorway", B, R, new Vector3(6, 0, 0), new Vector3(4, 0, 0), [], 2f, 2f)],
        [], [], [], [],
        [new MapGenerator(Generator, 1, B, new Vector3(10, 0, 0), 300, 60)],
        [new MapSlot(0, Generator, Tusker, "Female Tusker", 15, B, new Vector3(10, 0, 0), Scattered: false, [])],
        [Candidate(0, R, new Vector3(2, 0, 0)), Candidate(1, B, new Vector3(8, 0, 0))],
        [],
        objects);

    /// <summary>The door at x 5, its front towards R (heading -X: ACE's Quadrant.Back is the B side).</summary>
    private static RouteDoor Door(bool locked, bool usable = true, IReadOnlyList<MapObject>? links = null, int resist = 40) =>
        new(DoorGuid, 4462, "Door", R, new Vector3(5, 0, 0), new Vector3(-1, 0, 0), locked, resist, null, usable, 300, links ?? []);

    private static RouteLockpick Pick(int? skill) => new(skill, 0, 20, 0.01);

    [Fact]
    public void A_locked_door_she_cannot_pick_leaves_the_room_behind_it_out_of_the_spots_and_the_round()
    {
        var map = Map();
        var open = SpotRanking.Rank(map, Her, 10, null, out var openTour);
        Assert.Contains(open.BestSpots, s => s.Cell == B); // every door walked as open: the place in B ranks

        var shut = SpotRanking.ShutDoors(map, [Door(locked: true)], Pick(null), NoKeys);
        Assert.Equal([0], shut.Slots);
        Assert.Equal([1], shut.Candidates);
        Assert.Equal([B], shut.Cells);
        Assert.Equal([0, 1], shut.Ways); // into B through the door, and the way back that only B leads to
        var gate = Assert.Single(shut.Doors);
        Assert.Contains("ResistLockpick 40 needs Lockpick", gate.How, StringComparison.Ordinal);

        var ranked = SpotRanking.Rank(map, Her, 10, null, out var tour, shut);
        Assert.Empty(ranked.BestSpots); // the one slot is behind the door, and the shot from R through it counts nothing
        Assert.Null(tour);
        Assert.Equal(map.Candidates, ranked.Candidates);
        Assert.NotNull(openTour);
    }

    [Theory]
    [InlineData(false, null, 40, true)] // unlocked: opens on use
    [InlineData(true, 0, 40, true)] // a try at Lockpick 0 against 40 opens 23% of the time: 20 tries fail 0.5% of the time
    [InlineData(true, null, 40, false)] // untrained: ACE refuses the try
    [InlineData(true, 10, 200, false)] // 10 against 200 opens 0.3% a try: 20 tries fail 94% of the time
    [InlineData(true, 10, 9999, false)] // not pickable (Lock.IsPickable)
    public void A_door_opens_to_her_unlocked_picked_or_not_at_all(bool locked, int? lockpick, int resist, bool opens)
    {
        var shut = SpotRanking.ShutDoors(Map(), [Door(locked, resist: resist)], Pick(lockpick), NoKeys);
        Assert.Equal(!opens, shut.Cells.Contains(B));
    }

    [Fact]
    public void Her_key_opens_a_locked_door_and_from_behind_it_opens_without_one()
    {
        var keyed = Door(locked: true) with { LockCode = "magmatubes" };
        Assert.DoesNotContain(B, SpotRanking.ShutDoors(Map(), [keyed], Pick(null), new HashSet<string> { "magmatubes" }).Cells);
        Assert.DoesNotContain(B, SpotRanking.ShutDoors(Map(), [keyed], Pick(null), new HashSet<string> { SpotRanking.AnyLockKey }).Cells);
        Assert.Contains(B, SpotRanking.ShutDoors(Map(), [keyed], Pick(null), new HashSet<string> { "another" }).Cells);

        // Turned round, she meets it from behind (ACE Door.ActOnUse), and it stands open by DefaultOpen whatever its lock.
        Assert.Empty(SpotRanking.ShutDoors(Map(), [Door(locked: true) with { Heading = Vector3.UnitX }], Pick(null), NoKeys).Cells);
        Assert.Empty(SpotRanking.ShutDoors(Map(), [Door(locked: true) with { StandsOpen = true }], Pick(null), NoKeys).Cells);
    }

    [Fact]
    public void A_door_she_may_not_use_opens_by_a_lever_her_walk_reaches()
    {
        var inR = new MapObject("lever", LeverGuid, 2609, "Lever", R, new Vector3(1, 1, 0), []);
        var inB = inR with { Cell = B, Point = new Vector3(9, 1, 0) };
        Assert.Empty(SpotRanking.ShutDoors(Map([inR]), [Door(locked: false, usable: false, links: [inR])], Pick(null), NoKeys).Cells);
        var behind = SpotRanking.ShutDoors(Map([inB]), [Door(locked: false, usable: false, links: [inB])], Pick(null), NoKeys);
        Assert.Equal([B], behind.Cells);
        Assert.Contains("which her walk does not reach", Assert.Single(behind.Doors).How, StringComparison.Ordinal);

        // A lever does not unlock: a locked door it opens stays shut to her from the front.
        Assert.Equal([B], SpotRanking.ShutDoors(Map([inR]), [Door(locked: true, usable: false, links: [inR])], Pick(null), NoKeys).Cells);
    }
}

/// <summary>
/// Mount Lethe Magma Tubes (landblock 0x0146) on the dats and the pinned world SQL: its door 0x70146053 (weenie 4462: PropertyBool Locked 3 and DefaultLocked 35, ResistLockpick 38 of 40, no LockCode 12, no row of
/// landblock_instance_link; a read-only SELECT of ace_world on 2026-12-09) shuts the lower tubes to a sheet without Lockpick, Lord Cambarth's and Foreman Brelax's cell 0x0146012E among them; its Door 0x70146024 (weenie
/// 2180, ItemUseable 16 of 1, No) is opened by its levers 0x70146022 and 0x70146029. Skipped without the dats or the SQL.
/// </summary>
public sealed class MagmaTubesDoorsDatTests(DatSetFixture dats, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    private const uint Arrival = 0x0146029B, Lords = 0x0146012E, LockedDoor = 0x70146053, LeverDoor = 0x70146024;

    private static readonly Lazy<SpotDoorFacts?> Facts = new(() =>
    {
        if (RequiresPinnedWorldSqlFactAttribute.Find() is not { } path)
        {
            return null;
        }

        using var zip = File.OpenRead(path);
        return SpotDoorFacts.Read(zip);
    });

    private DungeonMap? Tubes()
    {
        if (sql.World is not { } world || !Lifestone.Data.Dat.DatSet.Exists())
        {
            return null;
        }

        var geometry = new PhysicsGeometryLibrary(dats.Dats);
        var structures = new CellStructureLibrary(dats.Dats);
        var collision = new LandblockCollisionBuilder(dats.Dats, geometry, structures);
        var host = new DatSpotWorld(dats.Dats, geometry, new DatAnimationSource(dats.Dats), structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(dats.Dats, geometry)!.Value, DatSpotWorld.WidestBolt(dats.Dats, geometry)!.Value);
        var graph = host.GraphOf(0x0146);
        var portals = world.Portals.Where(p => !DungeonSplit.IsRoom(p.Destination) || p.Destination >> 16 == 0x0146).ToArray();
        var plan = Assert.Single(DungeonSplit.Split(portals, c => DungeonMapBuilder.Reached(graph, c, host.DropsOf(0x0146))), p => p.Holds(Arrival));
        return DungeonMapBuilder.Build(plan, host.GraphOf, world.Draft, world.Source, objectsOf: world.ObjectsIn, dropsOf: host.DropsOf, bodyCellOf: host.BodyCellOf, platesOf: host.PlatesOf);
    }

    [RequiresPinnedWorldSqlFact]
    public void Its_locked_door_shuts_the_lords_cell_to_a_sheet_without_Lockpick_and_its_levers_open_the_lever_door()
    {
        if (Tubes() is not { } map || Facts.Value is not { } facts)
        {
            return;
        }

        var doors = facts.Doors(map);
        var locked = Assert.Single(doors, d => d.Guid == LockedDoor);
        Assert.Equal((true, 40, (string?)null, true), (locked.Locked, locked.ResistLockpick, locked.LockCode, locked.Usable));

        var none = SpotRanking.ShutDoors(map, doors, new RouteLockpick(null, 0, 20, 0.01), new HashSet<string>());
        var behind = map.Slots.Where(s => none.Slots.Contains(s.Id)).Select(s => s.Name).ToHashSet();
        output.WriteLine($"without Lockpick: {none.Cells.Count} cells behind; doors {string.Join("; ", none.Doors.Select(g => g.How))}; slots behind: {string.Join(", ", behind.Order())}");
        Assert.Contains(Lords, none.Cells);
        Assert.Contains(none.Doors, g => g.Door.Guid == LockedDoor);
        Assert.Contains("Lord Cambarth", behind);
        Assert.Contains("Foreman Brelax", behind);
        Assert.DoesNotContain(map.Candidates, c => c.Cell == Lords && !none.Candidates.Contains(c.Id));

        // Lockpick 200 picks ResistLockpick 40: the lords' cell is open, and the lever door opens by a lever her walk reaches.
        var picked = SpotRanking.ShutDoors(map, doors, new RouteLockpick(200, 0, 20, 0.01), new HashSet<string>());
        Assert.DoesNotContain(Lords, picked.Cells);
        Assert.DoesNotContain(picked.Doors, g => g.Door.Guid == LeverDoor);
        var unlinked = doors.Select(d => d.Guid == LeverDoor ? d with { Links = [] } : d).ToArray();
        var stuck = SpotRanking.ShutDoors(map, unlinked, new RouteLockpick(200, 0, 20, 0.01), new HashSet<string>());
        Assert.Contains("nothing is linked to it", Assert.Single(stuck.Doors, g => g.Door.Guid == LeverDoor).How, StringComparison.Ordinal);
    }
}

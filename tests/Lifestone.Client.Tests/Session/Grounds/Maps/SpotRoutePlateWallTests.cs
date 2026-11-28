using System.Numerics;
using Lifestone.Client.Session.Grounds.Maps;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The route check's plate walls and door openers (docs/dungeon-fit.md, "Routes") on made-up dungeons shaped like Aerfalle Keep's and Tenkarrdun Foundry's: a doorway the map closed for a door plate's wall, a plate whose wall
/// reaches the room before it, the opener of a door whose other lever stands behind it, why her walk stops short of the shortest one, and the spot line of a room only the route's walk reaches.
/// </summary>
public sealed class SpotRoutePlateWallTests
{
    private const uint A = 0x7E000201, P = 0x7E000202, G = 0x7E000203, R = 0x7E000204, T = 0x7E000205, C = 0x7E000206, B = 0x7E000207;

    private static MapWay Way(string kind, uint from, uint to, Vector3 approach, Vector3 push) => new(kind, from, to, approach, push, [], Vector3.Distance(approach, push), 2f, Wakes: []);

    private static MapWay[] Both(uint a, uint b, Vector3 at, Vector3 beyond) => [Way("doorway", a, b, at, beyond), Way("doorway", b, a, beyond, at)];

    private static DungeonMap Map(IReadOnlyList<MapWay> ways, IReadOnlyList<MapObject> objects, IReadOnlyList<MapClosed>? closed = null, IReadOnlyList<MapLeg>? legs = null, IReadOnlyList<MapCandidate>? candidates = null) => new(
        new DungeonMapHeader("test-7e00", "Test", DungeonMapJson.Version, 0x7E00, A, Vector3.Zero, 0.3f, null, null),
        [], [], [], [], ways, closed ?? [], [], [], [], [], [], candidates ?? [], [], objects, Legs: legs);

    private static SpotHer Her() => new("Someone", 80, "a test", 0.01, new Dictionary<uint, SpotKill>()) { JumpFlightMetres = 12f, RunMetresPerSecond = 5, MaxHealth = 264 };

    private static readonly RouteLockpick Untrained = new(null, 0, 20, 0.01);

    /// <summary>Every plate's wall 1.5 m round it, and no lever in reach: the map's walls as the builder kept them.</summary>
    private static RouteReach Walls(float metres = 1.5f) => new(0.35f, 1.8f, _ => null, _ => metres);

    private static RouteDoor PlateDoor(uint guid, uint cell, Vector3 at, params MapObject[] openers) => new(guid, 4145, "Door", cell, at, Vector3.Zero, Locked: false, null, null, Usable: false, 60, openers);

    // The Keep's way in: A, then P past a doorway the map closed for the plate standing just inside P (Door 0x701F5052's plate 0x701F504F in 0x01F5015F); the map keeps only the way back, P to A. The plate also opens a
    // door from P to G, as the plate of Door 0x701F500F opens it from the Weakened Apprentice's side.
    private static readonly MapObject DoorPlate = new("plate", 0x77E00031, 2131, "Pressure Plate", P, new Vector3(6.5f, 0, 0), []);

    private static RouteVerdict Keep(RouteReach? reach, bool trapToo = false)
    {
        MapWay[] ways = [Way("doorway", P, A, new Vector3(6, 0, 0), new Vector3(4, 0, 0)), .. Both(P, G, new Vector3(9, 0, 0), new Vector3(11, 0, 0))];
        MapObject[] objects = trapToo ? [DoorPlate, new MapObject("plate", 0x77E00032, 2131, "Pressure Plate", P, new Vector3(7, 3, 0), [])] : [DoorPlate];
        var map = Map(ways, objects, [new MapClosed(A, P, "wall", new Vector3(5, 0, 0))]);
        return SpotRanking.Route(map, Her(), [PlateDoor(0x77E00030, G, new Vector3(10, 0, 0), DoorPlate)], Untrained, [new RouteGoal("goal", G, null)], reach: reach).Single();
    }

    [Fact]
    public void A_doorway_closed_by_a_door_plates_wall_is_walked_over_the_plate()
    {
        var g = Keep(Walls());
        Assert.Equal(SpotRanking.PassesWithStops, g.Verdict);
        Assert.Equal([A, P, G], g.Rooms);
        Assert.Contains(g.Notes, n => n.Contains("opens by its pressure plate", StringComparison.Ordinal) && n.Contains("0x77E00031", StringComparison.Ordinal));

        // The reopened way is the map's way back walked the other way.
        var way = Assert.Single(SpotRanking.DoorPlateDoorways(Map([Way("doorway", P, A, new Vector3(6, 0, 0), new Vector3(4, 0, 0))], [DoorPlate], [new MapClosed(A, P, "wall", null)]), [PlateDoor(1, G, Vector3.Zero, DoorPlate)], _ => 1.5f));
        Assert.Equal((A, P, new Vector3(4, 0, 0), new Vector3(6, 0, 0)), (way.From, way.To, way.Approach!.Value, way.Push));
    }

    [Fact]
    public void A_closed_doorway_stays_closed_without_the_walls_or_beside_a_trap_plate()
    {
        // No plate walls known (no dats): the map's closure stands, and no way round it.
        var none = Keep(null);
        Assert.Equal(SpotRanking.Blocked, none.Verdict);

        // A trap plate in the same room: its wall may be what closed the doorway, so it stays closed.
        Assert.Equal(SpotRanking.Blocked, Keep(Walls(), trapToo: true).Verdict);

        // The door plate's wall does not reach the crossing: whatever closed it is not that plate.
        Assert.Equal(SpotRanking.Blocked, Keep(Walls(0.2f)).Verdict);
    }

    // The Foundry's trap corridor: A, then R, then T; the flame plate in T stands 1.2 m past the doorway from R (and 1.2 m from where R's leg ends), so its wall meets R's leg from A's way to T's way too (0x0116018A before 0x0116018D). The plate is hers to take.
    private static readonly MapObject Flame = new("plate", 0x77E00041, 2131, "Pressure Plate", T, new Vector3(10.2f, 0, 0), []);

    private static RouteVerdict Corridor(RouteReach? reach, IReadOnlyList<MapCandidate>? candidates = null)
    {
        MapWay[] ways = [.. Both(A, R, new Vector3(4, 0, 0), new Vector3(6, 0, 0)), .. Both(R, T, new Vector3(9, 0, 0), new Vector3(10, 0, 0)), Way("doorway", T, G, new Vector3(14, 0, 0), new Vector3(16, 0, 0))];

        // R's leg from A's way (0) to T's way (2), and T's from R's way (2) to G's way (4): walls with no way round.
        var map = Map(ways, [Flame], legs: [new MapLeg(0, 2, null), new MapLeg(2, 4, null)], candidates: candidates);
        var trap = new TrapFire(0x77E00042, 7443, "Flame Barrier Trap", new TrapSpell(1841, "Slithering Flames", false, true, 10, 70, null, 0, null, 0, 0), 100, null);
        var sheet = new TrapHer(MagicDefense: 235, BaseMagicDefense: 177, MaxHealth: 264, BaseHealth: 244, MaxMana: 412, SelfBuffs: 40, OtherBuffs: 17, ManaPerSecond: 37);
        return SpotRanking.Route(map, Her(), [], Untrained, [new RouteGoal("goal", G, null)], traps: new Dictionary<uint, RouteTrap> { [Flame.Guid] = new(Flame, [trap]) }, me: sheet, reach: reach).Single();
    }

    [Fact]
    public void A_plates_wall_in_the_room_before_it_is_crossed_with_the_plate()
    {
        var g = Corridor(Walls());
        Assert.Equal(SpotRanking.PassesWithStops, g.Verdict);
        Assert.Equal([A, R, T, G], g.Rooms);
        Assert.Contains(g.Notes, n => n.Contains("she steps on a trap plate", StringComparison.Ordinal) && n.Contains("Slithering Flames", StringComparison.Ordinal));
    }

    [Fact]
    public void Where_her_walk_stops_short_of_the_shortest_one_is_named()
    {
        // Without the walls her walk reaches R and no further: the leg across R is named, not "not named".
        var g = Corridor(null);
        Assert.Equal(SpotRanking.Blocked, g.Verdict);
        Assert.Contains(g.Notes, n => n.Contains("her walk reaches 0x7E000204 but not 0x7E000205", StringComparison.Ordinal) && n.Contains("a plate's wall meets every way round inside 0x7E000204", StringComparison.Ordinal));
        Assert.DoesNotContain(g.Notes, n => n.Contains("not named", StringComparison.Ordinal));
    }

    [Fact]
    public void A_spot_only_the_routes_walk_reaches_is_judged_where_she_stands()
    {
        // The ranking's own walk keeps off the plate and never reaches G; the route's walks over it, and the spot line says what she meets there.
        var g = Corridor(Walls(), [new MapCandidate(0, G, new Vector3(18, 0, 0), [], [], [2f], [1, 1, 1, 1, 1, 1, 1, 1], -1, -1)]);
        Assert.Contains(g.Notes, n => n == "there: every shot in line is one she survives");
    }

    [Fact]
    public void A_door_is_opened_by_the_lever_her_walk_pulls_first()
    {
        // Door D between A and B has two levers: one in C, reached from A; one in B, behind the door (Tenkarrdun's Door 0x7011609E, levers 0x701160F4 and 0x701160AD). The one behind is listed first.
        var front = new MapObject("lever", 0x77E00051, 2609, "Lever", C, new Vector3(0, 20, 0), []);
        var behind = new MapObject("lever", 0x77E00052, 2609, "Lever", B, new Vector3(20, 0, 0), []);
        MapWay[] ways = [.. Both(A, B, new Vector3(4, 0, 0), new Vector3(6, 0, 0)), .. Both(A, C, new Vector3(0, 4, 0), new Vector3(0, 6, 0))];
        var door = PlateDoor(0x77E00050, B, new Vector3(5, 0, 0), behind, front);
        var b = SpotRanking.Route(Map(ways, [front, behind]), Her(), [door], Untrained, [new RouteGoal("goal", B, null)]).Single();
        Assert.Equal(SpotRanking.PassesWithStops, b.Verdict);
        Assert.Contains(b.Notes, n => n.Contains("opens by its lever", StringComparison.Ordinal) && n.Contains("0x77E00051", StringComparison.Ordinal));
        Assert.Contains(b.Notes, n => n.Contains("within its 60 s reset", StringComparison.Ordinal));
    }
}

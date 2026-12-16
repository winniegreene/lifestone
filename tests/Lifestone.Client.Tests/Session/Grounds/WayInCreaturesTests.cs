using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using static Lifestone.Client.Tests.Movement.Wayfinding.S2TileKit;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// <see cref="WayInCreatures"/> on made-up rows, a made-up rating and made-up routes: the outdoor spots and their groups, the discs a group she loses to closes, a route against them, and the walk proof's file. No dats, no SQL,
/// and no rating of a real kind: the kinds are weenie classes no table holds.
/// </summary>
public sealed class WayInCreaturesTests
{
    private const uint Encounter = 9_000_100, Camp = 9_000_200, Placed = 9_000_300;
    private const uint Wolf = 9_000_001, Bear = 9_000_002, Guard = 9_000_003, Brute = 9_000_004, Scout = 9_000_005, Linked = 9_000_006, Pup = 9_000_007;
    private const ushort Landblock = 0x154C;

    private static SqlTable Table(string name, string[] columns, params object?[][] rows)
    {
        var table = new SqlTable(name, columns);
        table.Rows.AddRange(rows);
        return table;
    }

    private static object?[] Profile(long id, uint generator, double probability, uint made, long max, long where, double x = 0, double y = 0) => [id, (long)generator, probability, (long)made, max, where, null, x, y];

    /// <summary>
    /// An encounter in 0x154C at cell (2, 5) whose generator keeps 2 at once, scatters them 15 m and picks a Wolf (half the share), a camp (a quarter) or a Bear (a quarter); the camp keeps 3, always a Guard 5 m off it and
    /// two picks of a Brute (40%) or a Scout (60%). The Bear is a creature and a generator too: each keeps a Pup. A placed generator outdoors with two linked creatures, an indoor generator row and an outdoor row that is no
    /// generator's.
    /// </summary>
    private static Dictionary<string, SqlTable> Tables() => new(StringComparer.Ordinal)
    {
        ["encounter"] = Table("encounter", ["landblock", "weenie_Class_Id", "cell_X", "cell_Y"], [(long)Landblock, (long)Encounter, 2L, 5L]),
        ["weenie_properties_generator"] = Table("weenie_properties_generator", ["id", "object_Id", "probability", "weenie_Class_Id", "max_Create", "where_Create", "obj_Cell_Id", "origin_X", "origin_Y"],
            Profile(1, Encounter, 0.5, Wolf, 2, 2),
            Profile(2, Encounter, 0.75, Camp, 1, 2),
            Profile(3, Encounter, 1.0, Bear, 2, 2),
            Profile(4, Camp, -1, Guard, 1, 4, 3, 4),
            Profile(5, Camp, 0.4, Brute, 1, 4),
            Profile(6, Camp, 1.0, Scout, 1, 4),
            Profile(7, Placed, -1, Wolf, 1, 2),
            Profile(8, Bear, -1, Pup, 1, 2)),
        ["weenie"] = Table("weenie", ["class_Id", "type"], [(long)Bear, 10L], [(long)Pup, 10L]),
        ["weenie_properties_int"] = Table("weenie_properties_int", ["object_Id", "type", "value"], [(long)Encounter, 81L, 2L], [(long)Camp, 81L, 3L], [(long)Bear, 81L, 1L]),
        ["weenie_properties_float"] = Table("weenie_properties_float", ["object_Id", "type", "value"], [(long)Encounter, 43L, 15.0]),
        ["landblock_instance_link"] = Table("landblock_instance_link", ["parent_GUID", "child_GUID"], [0x7154C001L, 0x7154C002L], [0x7154C001L, 0x7154C003L]),
    };

    private static readonly object?[][] Instances =
    [
        [0x7154C001L, (long)Placed, 0x154C0000L, 100.0, 100.0],
        [0x7154C002L, (long)Linked, 0x154C0000L, 110.0, 100.0],
        [0x7154C003L, (long)Linked, 0x154C0000L, 100.0, 120.0],
        [0x7154C004L, (long)Placed, 0x154C0105L, 10.0, 10.0], // in a room: no outdoor spot
        [0x7154C005L, 12L, 0x154C0000L, 50.0, 50.0], // no generator and no link's child
    ];

    private static IReadOnlyDictionary<ushort, List<WayInSpot>> Spots()
    {
        var tables = Tables();
        var filter = WayInCreatures.InstanceTables(tables)["landblock_instance"];
        var columns = new[] { "guid", "weenie_Class_Id", "obj_Cell_Id", "origin_X", "origin_Y" };
        var kept = Table("landblock_instance", columns);
        kept.Rows.AddRange(Instances.Where(r => filter(new SqlRow(Table("landblock_instance", columns), r))));
        tables["landblock_instance"] = kept;
        return WayInCreatures.Spots(tables);
    }

    private static Vector2 EncounterAt => new((0x15 * 192f) + 48, (0x4C * 192f) + 120);

    [Fact]
    public void The_spots_are_the_encounter_s_and_the_placed_generator_s_with_each_group_its_chance_count_and_spread()
    {
        var spots = Assert.Single(Spots()).Value;
        Assert.Equal(2, spots.Count); // the room's row and the row that is no generator's were not kept
        var encounter = spots.Single(s => s.Source.StartsWith("the encounter", StringComparison.Ordinal));
        Assert.Equal(EncounterAt, encounter.Global);

        // Each group: its kinds, its chance of standing there when she passes, its spread.
        var groups = encounter.Groups.Select(g => (g.Key, Math.Round(g.Presence, 4), g.SpreadMetres)).ToArray();
        Assert.Equal(
        [
            ($"{Wolf}x2", 0.75, 15.0), // a half share in each of 2 slots: 1 - 0.5^2
            ($"{Bear}x2", 0.4375, 15.0), // a quarter share: 1 - 0.75^2
            ($"{Guard}x1", 0.4375, 20.0), // the camp's Guard, always there when the camp is: 15 m of scatter and 5 m off the camp
            ($"{Guard}x1,{Brute}x1", Math.Round(0.4375 * (1 - (0.6 * 0.6)), 4), 20.0),
            ($"{Guard}x1,{Scout}x1", Math.Round(0.4375 * (1 - (0.4 * 0.4)), 4), 20.0),
            ($"{Bear}x2,{Pup}x2", 0.4375, 15.0), // each Bear with the Pup it keeps
        ], groups);

        // The placed generator keeps its linked creatures, always, each at its own row's point.
        var placed = Assert.Single(spots.Single(s => s.Source.StartsWith("the placed generator", StringComparison.Ordinal)).Groups);
        Assert.Equal(($"{Linked}x2", 1.0, 20.0), (placed.Key, placed.Presence, placed.SpreadMetres));
    }

    /// <summary>The made-up rating: she loses to a Wolf or a Brute for certain, to a Bear 2% of the time, and wins the rest; a Wolf wakes 20 m off, every other kind 18 m.</summary>
    private static WayInRating? Rate(IReadOnlyList<WayInKind> kinds) =>
        kinds.Any(k => k.Wcid is Wolf or Brute) ? new WayInRating(false, 1.0, kinds.Any(k => k.Wcid == Wolf) ? 20 : 18, "lost")
        : kinds.Any(k => k.Wcid == Bear) ? new WayInRating(false, 0.02, 18, "lost now and then")
        : kinds.Any(k => k.Wcid == Linked) ? null
        : new WayInRating(true, 0.001, 18, "won");

    private static WayInDisc[] Discs() => [.. WayInCreatures.Rate(Spots()[Landblock], Rate, 0.01, new Dictionary<string, WayInRating?>())];

    [Fact]
    public void A_group_closes_its_disc_when_its_chance_of_standing_there_times_her_death_is_over_the_bar()
    {
        var closes = Discs().ToDictionary(d => d.Group.Key, d => (d.Closes, Math.Round(d.Risk, 4), Math.Round(d.RadiusMetres, 2)));
        Assert.Equal(10, WayInCreatures.MarginMetres);
        Assert.Equal((true, 0.75, 46.48), closes[$"{Wolf}x2"]); // the wake 20 and the spread 15, both bodies (1 and 0.48) and the margin
        Assert.Equal((false, 0.0088, 44.48), closes[$"{Bear}x2"]); // lost, but 0.4375 x 2% is within the bar
        Assert.False(closes[$"{Guard}x1"].Closes); // won
        Assert.Equal((true, 0.28, 49.48), closes[$"{Guard}x1,{Brute}x1"]); // 0.4375 x 0.64 x 1; the wake 18 and the spread 20
        Assert.Equal((false, 0.0, 0.0), closes[$"{Linked}x2"]); // no numbers: closes nothing, and the walk's line says so
    }

    [Fact]
    public void A_route_that_enters_a_closed_disc_is_refused_by_name_and_one_that_passes_it_is_named_clear()
    {
        var discs = Discs();
        WayInWalk Judge(float off) => WayInCreatures.JudgeWalk("the walk", [EncounterAt + new Vector2(-300, off), EncounterAt + new Vector2(300, off)], "a made-up line", discs);

        var through = Judge(30);
        Assert.StartsWith("TODO(auto-ground-way-in-creatures): the walk: its route (a made-up line) enters the wake of 2 group(s) she loses to: 2 x ? (wcid 9000001), landblock 0x154C, death 100%, stands there 75%, 30 m from the route", through.Refusal, StringComparison.Ordinal);
        Assert.Contains(through.Lines, l => l.StartsWith("ENTERS 2 x ? (wcid 9000001) at the encounter at cell (2, 5)", StringComparison.Ordinal));
        Assert.Contains("TODO(auto-ground-way-in-creatures-unrated): 1 group(s)", through.Lines[0], StringComparison.Ordinal);

        var past = Judge(48); // past the Wolves' 46.48 m, within the camp's 49.48 m
        Assert.Contains("1 group(s) she loses to: 1 x ? (wcid 9000003) and 1 x ? (wcid 9000004)", past.Refusal, StringComparison.Ordinal);
        Assert.Contains(past.Lines, l => l.StartsWith("clear of 2 x ? (wcid 9000001)", StringComparison.Ordinal) && l.EndsWith("the route passes 48 m from it", StringComparison.Ordinal));

        var clear = Judge(120);
        Assert.Null(clear.Refusal);
        Assert.Single(clear.Lines); // the summary alone: no closed disc within its edge and the notes' reach
        Assert.Equal(2, clear.Closed.Count); // the walk proof still judges the body's path against both
    }

    [Fact]
    public void The_distance_to_a_route_is_to_its_nearest_piece_and_the_landblocks_near_it_reach_one_round()
    {
        Vector2[] line = [new(0, 0), new(100, 0), new(100, 100)];
        Assert.Equal(10, WayInCreatures.Distance(new(50, 10), line), 3);
        Assert.Equal(5, WayInCreatures.Distance(new(105, 50), line), 3);
        Assert.Equal(Math.Sqrt(50), WayInCreatures.Distance(new(105, 105), line), 3);
        Assert.Equal(new HashSet<ushort> { 0x0000, 0x0001, 0x0100, 0x0101 }, WayInCreatures.LandblocksNear([new(10, 10)]).ToHashSet());
        Assert.Contains((ushort)0x0302, WayInCreatures.LandblocksNear([new(10, 10), new(500, 300)]));
    }

    [Fact]
    public void The_walk_proof_reads_the_closed_discs_back_and_finds_the_first_point_of_a_path_inside_one()
    {
        var closed = WayInCreatures.ReadClosed(WayInCreatures.ClosedJson(Discs(), 0.01));
        Assert.Equal(2, closed.Count);
        var wolves = closed.Single(c => c.Line.StartsWith("2 x ? (wcid 9000001)", StringComparison.Ordinal));
        Assert.Equal((EncounterAt, 46.48), (wolves.Centre, Math.Round(wolves.RadiusMetres, 2)));

        Assert.Null(WayInCreatures.FirstEntered([EncounterAt + new Vector2(0, 100), EncounterAt + new Vector2(60, 60)], closed));
        var pass = WayInCreatures.FirstEntered([EncounterAt + new Vector2(0, 100), EncounterAt + new Vector2(0, 49), EncounterAt + new Vector2(0, 40)], closed);
        Assert.Equal(49, pass!.Value.Metres, 3); // within the camp's disc first, outside the Wolves' one
        Assert.StartsWith("1 x ? (wcid 9000003) and 1 x ? (wcid 9000004)", pass.Value.Disc.Line, StringComparison.Ordinal);
        Assert.Throws<System.Text.Json.JsonException>(() => WayInCreatures.ReadClosed("{}"));
    }

    /// <summary>
    /// The disc the generator accepts a walk past is the one the walk proof checks the body's path against, and both plan round it by one wall (<see cref="WayInCreatures.Wall"/>). On a flat tile a box from the
    /// south edge to y 110 stands between her start and the portal, and a closed disc of 32 m stands at (91, 140). The straight line, which the generator judges, passes it 44 m off; a body that plans with no wall
    /// goes over the box's top and into the disc, as the brood hive's walk came 57.4 m from the golems' 57.48 m disc. With the wall, the generator's search and the body's own plan both go round outside it.
    /// </summary>
    [Fact]
    public void The_generator_s_search_and_the_body_plan_round_one_wall_and_the_body_keeps_out_of_the_disc_the_line_was_judged_by()
    {
        var map = Map(Flat().Box(90, 0, 92, 110));
        var (from, to, centre) = (P(20, 96), P(170, 96), P(91, 140).Global);
        const double radius = 32;
        var disc = new WayInDisc(new WayInSpot("a made-up spot", (ushort)(Lb >> 16), centre, []), new WayInGroup([new WayInKind(Wolf, 2)], 1, 0, "made up"), new WayInRating(false, 1, 20, "lost"), 1, radius, true);
        var closed = WayInCreatures.ReadClosed(WayInCreatures.ClosedJson([disc], 0.01));
        var goal = NavGoal.ToPoint(to);
        static Vector2[] Line(NavRoute route) => [.. route.Vertices.Select(v => v.Global)];

        // The straight line is clear, so the generator does not search; a body with no wall walks into the disc.
        Assert.Null(WayInCreatures.JudgeWalk("the walk", [from.Global, to.Global], "the straight line", [disc]).Refusal);
        var bare = new PathPlanner(map).Plan(from, goal);
        Assert.Equal(NavStatus.Found, bare.Status);
        Assert.True(WayInCreatures.Distance(centre, Line(bare.Route!)) < radius, "the plan with no wall enters the disc");

        // The generator's search: round the wall.
        var searched = WayInCreatures.Search(map, from, goal, [disc], out var why);
        Assert.NotNull(searched);
        Assert.True(WayInCreatures.Distance(centre, searched) >= radius, why);

        // The body: the walk proof's feed of the same discs, laid on the planner as the runner lays its creature layer. The same wall, and the same keeping out.
        var layer = new NavCreatures();
        layer.Refresh(new WayInWalls(closed), from.Global, NavRunner.CreatureLookMetres, 0);
        var wall = Assert.Single(layer.All);
        Assert.Equal(WayInCreatures.Wall(1, closed[0].Centre, closed[0].RadiusMetres), wall);
        Assert.Equal((float)radius + WalkAwareness.WallMarginMetres, wall.Wall, 3);
        var walled = new PathPlanner(map) { Creatures = layer }.Plan(from, goal);
        Assert.Equal(NavStatus.Found, walled.Status);
        Assert.True(WayInCreatures.Distance(centre, Line(walled.Route!)) >= radius, "the body's plan keeps out of the disc");
        Assert.Null(WayInCreatures.FirstEntered(Samples(walled.Route!).Select(p => p.Global), closed));
    }
}

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Movement;
using Lifestone.Client.Tests.Session.Grounds.Maps;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>The way-in search and the profile diff of <see cref="AutoGround"/> on made-up portals and profiles: no dats, no SQL.</summary>
public sealed class AutoGroundRuleTests
{
    private const uint Home = 0xA9B40019, Arrival = 0x545701C5;

    private static MapPortal Portal(uint guid, uint cell, Vector3 at, uint dest, Vector3 destAt, int? min = null, string? quest = null) =>
        new(guid, guid, $"portal {guid}", cell, at, dest, destAt, min, null, quest);

    private static readonly MapPortal[] World =
    [
        Portal(1, 0xA9B40003, new(14, 55, 78), 0x00070143, new(70, -60, 0)), // home town to the hub, 85 m from the start
        Portal(2, 0x00070180, new(100, -60, 0), 0xBA170039, new(60, 10, 130)), // the hub to a town
        Portal(3, 0xBA170142, new(66, 53, 127), Arrival, new(160, -90, 0)), // a building of that town to the dungeon
        Portal(4, 0xA9B40004, new(20, 80, 78), Arrival, new(160, -90, 0), min: 100), // a direct way she is too low for
        Portal(5, 0xC0C00001, new(10, 10, 0), Arrival, new(160, -90, 0)), // a way in nothing leads to
    ];

    [Fact]
    public void The_way_in_is_the_fewest_portals_she_passes_and_names_the_ones_shut_to_her()
    {
        var route = AutoGround.WayIn(World, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>());
        Assert.Null(route.Refusal);
        Assert.Equal([1u, 2u, 3u], route.Hops.Select(h => h.Portal.Guid));
        Assert.Equal([Home, 0x00070143u, 0xBA170039u], route.Hops.Select(h => h.From));
        Assert.Equal([0u, 1u, 2u], route.Hops.Select(h => h.FromPortal));
        Assert.Equal([false, true, false], route.Hops.Select(h => h.InDungeon)); // the hub's walk is inside its landblock
        Assert.False(route.Long);
        Assert.Single(route.Shut, s => s.Contains("0x00000004", StringComparison.Ordinal));

        var open = AutoGround.WayIn(World, Home, new(84, 7.7f, 94), Arrival, 100, new HashSet<string>());
        Assert.Equal([4u], open.Hops.Select(h => h.Portal.Guid)); // at level 100 the direct portal is one hop
    }

    /// <summary>A world with no chain of short walks: a direct entry 1,536 m north of the start (10), a portal by the start that drops her 576 m short of it (11), and a portal on the start's own point that puts her back there (12).</summary>
    private static readonly MapPortal[] FarWorld =
    [
        Portal(10, 0xA9BC0001, new(84, 7.7f, 94), Arrival, new(160, -90, 0)),
        Portal(11, 0xA9B40003, new(14, 55, 78), 0xA9B90001, new(84, 7.7f, 94)),
        Portal(12, Home, new(84, 7.7f, 94), Home, new(84, 7.7f, 94)),
    ];

    [Fact]
    public void With_no_short_chain_the_way_in_is_the_fewest_metres_then_the_fewest_portals_and_a_refused_walk_gives_the_next_best()
    {
        AutoRoute WayIn(params (uint, uint)[] refused) => AutoGround.WayIn(FarWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), refusedWalks: refused.ToHashSet());

        // 84.5 m and 576 m by two portals, not 1,536 m by one: the metres come first.
        var best = WayIn();
        Assert.True(best.Long);
        Assert.Equal([(0u, 11u, 84.5), (11u, 10u, 576.0)], best.Hops.Select(h => (h.FromPortal, h.Portal.Guid, h.WalkMetres)));

        // The walk proof refuses the 576 m walk: of the two chains left, both 1,536 m, the one portal is taken, not the two.
        Assert.Equal([10u], WayIn((11, 10)).Hops.Select(h => h.Portal.Guid));

        // That walk refused too: the chain through the portal on the start's point, whose walk to the entry is another walk by its name.
        Assert.Equal([12u, 10u], WayIn((11, 10), (0, 10)).Hops.Select(h => h.Portal.Guid));

        // Every walk to the entry refused: no way in, and the refusal counts them.
        var none = WayIn((11, 10), (0, 10), (12, 10));
        Assert.Empty(none.Hops);
        Assert.Contains("outside the 3 walk(s) the walk proof refused", none.Refusal, StringComparison.Ordinal);

        // The land joins no way for the 576 m walk: it is taken out before any proof, the one portal is the way in, and the route says what the land refused.
        var round = AutoGround.WayIn(FarWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), landRefuses: h => (h.FromPortal, h.Portal.Guid) == (11u, 10u) ? "no way on foot" : null);
        Assert.Equal([10u], round.Hops.Select(h => h.Portal.Guid));
        Assert.Equal("TODO(auto-ground-way-in-land): the walk of 576 m (straight) on the surface from 0xA9B90001 to 'portal 10' 0x0000000A: no way on foot", Assert.Single(round.LandRefused));
        Assert.Contains(AutoGround.WayInNotes(round), n => n.EndsWith("no way on foot; the way in goes round it", StringComparison.Ordinal));

        // Every walk to the entry refused by the land: no way in, and the refusal names them.
        var walled = AutoGround.WayIn(FarWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), landRefuses: h => h.Portal.Guid == 10u ? "no way on foot" : null);
        Assert.Empty(walled.Hops);
        Assert.Contains("and the 3 surface walk(s) the land graph joins no way for (TODO(auto-ground-way-in-land)", walled.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_surface_walk_whose_route_enters_a_closed_creature_disc_is_gone_round_and_with_no_way_round_it_is_a_risk_on_the_route()
    {
        // A group she loses to, always there, 20 m off the line of every walk to the entry (they all run north along x = 32,532 m), its disc 46.48 m wide.
        var spot = new WayInSpot("a made-up spot", 0xA9BA, new Vector2(32_552, 35_800), [new WayInGroup([new WayInKind(9_000_001, 2)], 1, 15, "made up")]);
        var discs = WayInCreatures.Rate([spot], _ => new WayInRating(false, 1, 20, "lost"), 0.01, new Dictionary<string, WayInRating?>()).ToArray();
        string? Judge(AutoHop h) => WayInCreatures.JudgeWalk($"walk {h.FromPortal}-{h.Portal.Guid}", [WayInCreatures.Global(h.From, h.FromPoint), WayInCreatures.Global(h.Portal.Cell, h.Portal.Point)], "the straight line", discs).Refusal;

        // Only the 576 m walk judged: it is taken out, and the search takes the next-best chain, as for a walk the land joins no way for.
        var round = AutoGround.WayIn(FarWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), creatures: h => (h.FromPortal, h.Portal.Guid) == (11u, 10u) ? Judge(h) : null);
        Assert.Equal([10u], round.Hops.Select(h => h.Portal.Guid));
        Assert.True(round.CreaturesJudged);
        Assert.StartsWith("TODO(auto-ground-way-in-creatures): walk 11-10: its route (the straight line) enters the wake of 1 group(s) she loses to: 2 x ? (wcid 9000001), landblock 0xA9BA, death 100%, stands there 100%, 20 m from the route", Assert.Single(round.CreaturesRefused), StringComparison.Ordinal);
        var notes = AutoGround.WayInNotes(round);
        Assert.Contains(notes, n => n.StartsWith("TODO(auto-ground-way-in-creatures)", StringComparison.Ordinal) && n.EndsWith("the way in goes round it", StringComparison.Ordinal));
        Assert.Contains(notes, n => n.StartsWith("TODO(auto-ground-approach)", StringComparison.Ordinal) && n.Contains("were judged by the rating", StringComparison.Ordinal));

        // Every walk judged: each walk to the entry enters the disc, so no chain goes round it. That is no refusal: the way in is the first chain, its one walk is a risk on the route, and the notes say she may die there.
        var none = AutoGround.WayIn(FarWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), creatures: Judge);
        Assert.Null(none.Refusal);
        Assert.Equal([11u, 10u], none.Hops.Select(h => h.Portal.Guid));
        var risk = Assert.Single(none.Risks);
        Assert.Equal(("creatures", 11u, 10u), (risk.Kind, risk.FromPortal, risk.ToPortal));
        Assert.StartsWith("TODO(auto-ground-way-in-creatures): walk 11-10:", risk.Text, StringComparison.Ordinal);
        Assert.Contains("2 x ? (wcid 9000001), landblock 0xA9BA, death 100%", risk.Text, StringComparison.Ordinal);
        Assert.Contains(AutoGround.WayInNotes(none), n => n.StartsWith("way in risk: TODO(auto-ground-way-in-creatures)", StringComparison.Ordinal) && n.EndsWith("not a reason to refuse it", StringComparison.Ordinal));

        // A walk the land joins no way for is still no way: with every chain walled by it the ground is refused, whatever the creatures say.
        var walled = AutoGround.WayIn(FarWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), landRefuses: h => h.Portal.Guid == 10u ? "no way on foot" : null, creatures: Judge);
        Assert.Empty(walled.Hops);
        Assert.Empty(walled.Risks);
        Assert.DoesNotContain("wake of a group", walled.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void The_tour_keeps_the_cells_the_packs_cut_when_every_cell_with_a_target_is_cut_and_says_what_she_meets()
    {
        var cut = new Dictionary<uint, string> { [0x100] = "a pack she is not judged to survive" };

        // A free cell is left, so the cut one stays out as before.
        var some = AutoGround.TourCells([0x100, 0x101], cut);
        Assert.Equal([0x101u], some.Hunted);
        Assert.Same(cut, some.Cut);
        Assert.Empty(some.Risks);

        // Every cell cut: all of them stay, none counts as cut, and the note names the pack.
        var all = AutoGround.TourCells([0x100, 0x100], cut);
        Assert.Equal([0x100u, 0x100u], all.Hunted);
        Assert.Empty(all.Cut);
        Assert.Equal("tour risk 0x00000100: a pack she is not judged to survive; every cell with a target is cut for such a pack, so the tour keeps it", Assert.Single(all.Risks));

        // No target slot at all: nothing to keep, and the caller refuses the ground.
        Assert.Empty(AutoGround.TourCells([], new Dictionary<uint, string>()).Hunted);
    }

    /// <summary>
    /// The sheet every rating of the generator reads (<see cref="AutoGroundHost.SheetOf(string, string?)"/>): her own as last saved when one is named, over the run's own, which a level-80 folder may hold at level 73
    /// (dungeon-fit run 19b7a034bf12's manifest: sheet_level 73). Through three of its readers: her book, the line the ground's notes name, and the cache key. Made-up sheets in a temporary folder.
    /// </summary>
    [Fact]
    public void The_generator_rates_her_own_sheet_over_the_run_s_and_names_the_level_it_read()
    {
        var root = Path.Combine(Path.GetTempPath(), "lifestone-auto-ground-sheet-" + Guid.NewGuid().ToString("n"));
        var run = Path.Combine(root, "level-80");
        Directory.CreateDirectory(run);
        try
        {
            File.WriteAllText(Path.Combine(run, "sheet.json"), """{ "character": "Her", "level": 73, "spells": [1] }""");
            File.WriteAllText(Path.Combine(run, "manifest.json"), """{ "character": "Her", "run_key": "k", "maps": "m" }""");
            var saved = Path.Combine(root, "Her.sheet.json");
            File.WriteAllText(saved, """{ "character": "Her", "level": 83, "spells": [2] }""");

            // None named: the run's own, and its line says the level-80 folder holds a level-73 sheet.
            Assert.Equal([1u], AutoGroundHost.SpellsOf(run, null));
            Assert.EndsWith("Her at level 73, the run's own, in its level-80 folder", AutoGroundHost.SheetLine(run, null), StringComparison.Ordinal);
            Assert.False(AutoGroundHost.KeyOf(run, 80, null).Parts.ContainsKey("sheet"));

            // Her save named: every reader takes it, and the ground is keyed by it.
            Assert.Equal(saved, AutoGroundHost.SheetOf(run, saved));
            Assert.Equal([2u], AutoGroundHost.SpellsOf(run, saved));
            Assert.EndsWith("Her at level 83, her save as last saved (fight-sim sheet --her)", AutoGroundHost.SheetLine(run, saved), StringComparison.Ordinal);
            Assert.Equal(GeneratedGrounds.Sha256(File.ReadAllText(saved))[..12], AutoGroundHost.KeyOf(run, 80, saved).Parts["sheet"]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary><see cref="FarWorld"/> with a short cut through a dungeon, landblock 0x0150, that is no place of the travel file: 84.5 m, 10 m inside it and 433.7 m, against the 660.5 m of the surface way.</summary>
    private static readonly MapPortal[] ThroughWorld = [.. FarWorld, Portal(13, 0xA9B40003, new(14, 55, 78), 0x01500101, new(10, -10, 0)), Portal(14, 0x01500102, new(20, -10, 0), 0xA9B90001, new(84, 150, 94))];

    [Fact]
    public void A_way_in_may_walk_through_another_dungeon_and_says_so()
    {
        var travel = TravelRoutes.Parse(TravelRoutes.FileName, TravelRoutes.ResourceText()!);
        Assert.Null(travel.PlaceAt(0x0150));
        var route = AutoGround.WayIn(ThroughWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), known: travel);
        Assert.Equal([13u, 14u, 10u], route.Hops.Select(h => h.Portal.Guid));
        var crossed = Assert.Single(route.Crossings);
        Assert.Equal((0x0150, 10.0, false, (string?)null), (crossed.Landblock, crossed.Metres, crossed.Judged, crossed.Refused));
        Assert.Same(crossed, route.Hops[1].Crossing);

        // With no judge, the walk is allowed and its note names the dungeon, the metres and why it is unjudged.
        var notes = AutoGround.WayInNotes(route);
        Assert.Contains(notes, n => n.StartsWith("TODO(auto-ground-approach-dungeon): way in, walk 2: 10 m (straight) through another dungeon, landblock 0x0150, to 'portal 14' 0x0000000E: not judged: no map and no fight numbers", StringComparison.Ordinal));
        Assert.Contains(notes, n => n.StartsWith("the way in is reached through 1 other dungeon(s) (0x0150)", StringComparison.Ordinal));

        // A judge that finds the walk safe marks it judged, and the note drops the TODO.
        var safe = AutoGround.WayIn(ThroughWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), known: travel, crossing: h => h.Crossing! with { Dungeon = "a-dungeon-0150", Judged = true, Why = "the map's walk is 12 m" });
        Assert.True(Assert.Single(safe.Crossings).Judged);
        Assert.Contains(AutoGround.WayInNotes(safe), n => n.StartsWith("way in, walk 2: 10 m (straight) through another dungeon, landblock 0x0150 (map a-dungeon-0150), to 'portal 14' 0x0000000E: judged", StringComparison.Ordinal));

        // A walk through the dungeon's own rooms, entered by another of its portals, is judged the same and is no other dungeon the ground is reached through.
        Assert.Null(travel.PlaceAt((ushort)(Arrival >> 16)));
        var own = AutoGround.WayIn([Portal(15, 0xA9B40003, new(14, 55, 78), 0x54570200, new(10, -10, 0)), Portal(16, 0x54570201, new(20, -10, 0), Arrival, new(160, -90, 0))], Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), known: travel);
        Assert.Equal((true, true), (own.Hops[1].Crossing!.Own, own.Hops[1].InDungeon));
        Assert.Empty(own.Crossings);
        Assert.Contains(AutoGround.WayInNotes(own), n => n.Contains("through the dungeon's own rooms, entered by another of its portals, landblock 0x5457", StringComparison.Ordinal));
    }

    [Fact]
    public void A_crossing_she_is_not_judged_to_survive_is_gone_round_and_with_no_way_round_it_is_a_risk_on_the_route()
    {
        var travel = TravelRoutes.Parse(TravelRoutes.FileName, TravelRoutes.ResourceText()!);
        AutoCrossing Deadly(AutoHop h) => h.Crossing! with { Dungeon = "a-dungeon-0150", Why = "a Brute", Refused = "the shortest walk meets a Brute" };
        var round = AutoGround.WayIn(ThroughWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), known: travel, crossing: Deadly);
        Assert.Equal([11u, 10u], round.Hops.Select(h => h.Portal.Guid));
        Assert.Empty(round.Crossings);
        Assert.StartsWith("TODO(auto-ground-crossing-pack): the walk of 10 m (straight) through the dungeon 0x0150 (a-dungeon-0150) from 0x01500101 to 'portal 14' 0x0000000E: the shortest walk meets a Brute", Assert.Single(round.CrossingsRefused), StringComparison.Ordinal);
        Assert.Contains(AutoGround.WayInNotes(round), n => n.StartsWith("TODO(auto-ground-crossing-pack)", StringComparison.Ordinal) && n.EndsWith("the way in goes round it", StringComparison.Ordinal));

        // With no way round, the way in goes through the crossing: no refusal, the crossing is a risk on the route and still a walk through another dungeon of it.
        var none = AutoGround.WayIn(ThroughWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), known: travel, refusedWalks: new HashSet<(uint, uint)> { (11, 10), (0, 10), (12, 10) }, crossing: Deadly);
        Assert.Null(none.Refusal);
        Assert.Equal([13u, 14u, 10u], none.Hops.Select(h => h.Portal.Guid));
        var risk = Assert.Single(none.Risks);
        Assert.Equal(("crossing", 13u, 14u), (risk.Kind, risk.FromPortal, risk.ToPortal));
        Assert.StartsWith("TODO(auto-ground-crossing-pack): the walk of 10 m (straight) through the dungeon 0x0150 (a-dungeon-0150) from 0x01500101 to 'portal 14' 0x0000000E: the shortest walk meets a Brute", risk.Text, StringComparison.Ordinal);
        Assert.Equal("the shortest walk meets a Brute", Assert.Single(none.Crossings).Refused);
        Assert.Empty(none.CrossingsRefused);
        Assert.Contains(AutoGround.WayInNotes(none), n => n.StartsWith("way in risk: TODO(auto-ground-crossing-pack)", StringComparison.Ordinal) && n.EndsWith("not a reason to refuse it", StringComparison.Ordinal));
    }

    [Fact]
    public void A_ground_reached_through_another_dungeon_carries_reached_through_and_the_loader_reads_it()
    {
        const string Section = """{"dungeons":[{"landblock":"0x5D49","map":"olthoi-arcade-central-5b44","metres":41.2,"judged":true},{"landblock":"0x574D","metres":12,"judged":false}],"source":"s"}""";
        var hand = JsonNode.Parse(GroundCatalog.ResourceText("tusker-armory.json")!)!.AsObject();
        hand["reached_through"] = JsonNode.Parse(Section);
        var ground = GroundCatalog.Parse("tusker-armory.json", hand.ToJsonString());
        Assert.Equal([new GroundCrossedDungeon(0x5D49, "olthoi-arcade-central-5b44", 41.2, true), new GroundCrossedDungeon(0x574D, null, 12, false)], ground.ReachedThrough!.Dungeons);
        Assert.Null(GroundCatalog.All.Single(g => g.Key == "tusker-armory").ReachedThrough);

        hand["reached_through"] = JsonNode.Parse("""{"dungeons":[],"source":"s"}""");
        Assert.Throws<GroundProfileException>(() => GroundCatalog.Parse("tusker-armory.json", hand.ToJsonString()));
    }

    [Fact]
    public void A_building_s_cell_on_a_landblock_with_no_outdoor_portal_is_surface_only_when_the_dats_say_so()
    {
        // An entry in a building one landblock north, 192 m from the start, on a landblock where nothing stands outdoors.
        MapPortal[] world = [Portal(20, 0xA9B50103, new(84, 7.7f, 94), Arrival, new(160, -90, 0))];
        Assert.NotNull(AutoGround.WayIn(world, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>()).Refusal);
        var found = AutoGround.WayIn(world, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), surface: cell => cell >> 16 == 0xA9B5);
        Assert.Equal((20u, 192.0, false, false), (found.Hops.Single().Portal.Guid, found.Hops[0].WalkMetres, found.Hops[0].InDungeon, found.Long));
    }

    [Fact]
    public void A_dungeon_s_cell_on_a_landblock_with_an_outdoor_portal_is_surface_only_without_the_dats()
    {
        // 0xB5F0's case: a portal stands outdoors on the landblock, and the entry stands in its dungeon, joined to no building's door (BuildingCells).
        MapPortal[] world = [Portal(21, 0xA9B50021, new(10, 10, 94), 0x01230100, new(0, 0, 0)), Portal(20, 0xA9B50103, new(84, 7.7f, 94), Arrival, new(160, -90, 0))];
        Assert.Equal(20u, AutoGround.WayIn(world, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>()).Hops.Single().Portal.Guid);
        Assert.NotNull(AutoGround.WayIn(world, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), surface: _ => false).Refusal);
    }

    [Fact]
    public void A_dungeon_s_own_room_in_a_surface_landblock_is_no_surface_walk()
    {
        // The entry stands in 0xA9B50103 on a landblock with a building, and an outdoor portal there makes it surface. A cell whose rooms reach no portal outside is a dungeon's own: no walk from the land reaches it, so no chain does
        // (the batch's 0x23840100, 'Ancient Lighthouse Portal', four cells and no way out, was walked to on the surface and refused at the walk proof's first plan).
        MapPortal[] world = [Portal(20, 0xA9B50103, new(84, 7.7f, 94), Arrival, new(160, -90, 0)), Portal(21, 0xA9B50020, new(100, 100, 94), 0x01010101, new(1, 1, 1))];
        var building = AutoGround.WayIn(world, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), reachesOutside: _ => true);
        Assert.Equal((20u, false), (building.Hops.Single().Portal.Guid, building.Hops[0].InDungeon));
        var dungeon = AutoGround.WayIn(world, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>(), reachesOutside: cell => cell != 0xA9B50103);
        Assert.NotNull(dungeon.Refusal);
        Assert.Empty(dungeon.Hops);
    }

    [Fact]
    public void The_way_in_s_notes_give_each_walk_s_metres_and_landblocks_the_tie_and_the_unjudged_crossing()
    {
        var notes = AutoGround.WayInNotes(AutoGround.WayIn(FarWorld, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>()));
        Assert.Equal("way in, walk 1: 84.5 m (straight) on the surface to 'portal 11' 0x0000000B, over the landblock(s) 0xA9B4", notes[0]);
        Assert.Equal("way in, walk 2: 576 m (straight) on the surface to 'portal 10' 0x0000000A, over the landblock(s) 0xA9B9, 0xA9BA, 0xA9BB, 0xA9BC", notes[1]);
        Assert.StartsWith("the entry 0x0000000A 'portal 10' can be tied: no PortalBitmask row", notes[2], StringComparison.Ordinal);
        Assert.StartsWith("TODO(auto-ground-approach): the way in runs 660.5 m on the surface over 5 landblock(s) (0xA9B4, 0xA9B9, 0xA9BA, 0xA9BB, 0xA9BC).", notes[3], StringComparison.Ordinal);
        Assert.Equal(4, notes.Count);

        // A NoRecall entry cannot be tied, and a way of short walks carries no crossing note; the same portals from farther off are a long chain, whose note counts the hub's metres too.
        var shortWay = AutoGround.WayInNotes(AutoGround.WayIn([.. World.Select(p => p.Guid == 3 ? p with { Bitmask = 0x21 } : p)], Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>()));
        Assert.Contains(shortWay, n => n.StartsWith("the entry 0x00000003 'portal 3' cannot be tied: PortalBitmask 0x21 (PropertyInt 111), which carries NoRecall (0x20)", StringComparison.Ordinal));
        Assert.Contains(shortWay, n => n.StartsWith("way in, walk 2: 30 m (straight) inside the dungeon landblock 0x0007", StringComparison.Ordinal));
        Assert.DoesNotContain(shortWay, n => n.StartsWith("TODO(auto-ground-approach)", StringComparison.Ordinal));
        var longWay = AutoGround.WayInNotes(AutoGround.WayIn(World, 0xABB60019, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>()));
        Assert.Contains(longWay, n => n.StartsWith("TODO(auto-ground-approach)", StringComparison.Ordinal) && n.Contains("30 m inside the dungeon landblock(s) 0x0007", StringComparison.Ordinal));
    }

    [Fact]
    public void A_quest_gate_and_a_walk_past_the_cap_refuse_by_name()
    {
        var gated = World.Select(p => p.Guid == 3 ? p with { Quest = "SomeFlag" } : p).ToArray();
        var refused = AutoGround.WayIn(gated, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>());
        Assert.StartsWith("TODO(auto-ground-way-in)", refused.Refusal, StringComparison.Ordinal);
        Assert.Empty(refused.Hops);
        Assert.Equal([1u, 2u, 3u], AutoGround.WayIn(gated, Home, new(84, 7.7f, 94), Arrival, 68, new HashSet<string> { "SomeFlag" }).Hops.Select(h => h.Portal.Guid));

        // The start two landblocks from the first portal, farther than the short chain's cap, so the same portals are the long chain. Far from every portal, past the long cap too, there is none.
        var far = AutoGround.WayIn(World, 0xABB60019, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>());
        Assert.True(far.Long && far.Hops[0].WalkMetres > AutoGround.WayInWalkCapMetres);
        Assert.Equal([1u, 2u, 3u], far.Hops.Select(h => h.Portal.Guid));
        Assert.Contains($"at most {AutoGround.WayInRunCapMetres:0} m", AutoGround.WayIn(World, 0x10100019, new(84, 7.7f, 94), Arrival, 68, new HashSet<string>()).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("TODO(auto-ground-way-in): no placed portal", AutoGround.WayIn(World, Home, default, 0x01010101, 68, new HashSet<string>()).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void The_diff_compares_cell_lists_as_sets_and_names_what_differs()
    {
        const string Hand = """{"key":"a","sources":{"x":"1"},"no_go":["0x01050100-0x01050102"],"tour":["0x01050110","0x01050111"],"walk":{"leg_s":90,"source":"h"},"fight":{"a":1}}""";
        const string Made = """{"key":"a","sources":{"x":"2"},"no_go":["0x01050100","0x01050101","0x01050102"],"tour":["0x01050110"],"walk":{"leg_s":60,"source":"g"},"jumps":[]}""";
        var diff = AutoGround.Diff(Hand, Made).ToDictionary(d => d.Section);
        Assert.DoesNotContain("sources", diff.Keys);
        Assert.Equal("same", diff["key"].Verdict);
        Assert.StartsWith("the same 3 cells", diff["no_go"].Detail, StringComparison.Ordinal);
        Assert.Contains("1 hand-only (0x01050111)", diff["tour"].Detail, StringComparison.Ordinal);
        Assert.Equal("leg_s: hand 90 | generated 60", diff["walk"].Detail);
        Assert.Equal("hand-only", diff["fight"].Verdict);
        Assert.Equal("generated-only", diff["jumps"].Verdict);
    }
}

/// <summary>
/// The generated grounds' store and the travel overlay on made-up folders: a ground is taken only with a proof that names no refusal and was made for its text; an embedded key wins; its routes merge into the travel
/// file. No dats, no SQL, no disk: the profile is an embedded one under another key.
/// </summary>
public sealed class GeneratedGroundsTests
{
    [Fact]
    public void Discovery_is_character_scoped_and_the_first_root_wins_for_a_duplicate_key()
    {
        const string key = "auto-first-0001";
        static string[] Directories(string root) => [Path.Combine(root, key)];
        var found = GeneratedGrounds.Discover(null, "Mage", ["local", "ready"], _ => true, Directories, path => path);
        var ground = Assert.Single(found);
        Assert.Equal(key, ground.Key);
        Assert.Equal(Path.Combine("local", "Mage", key, key + ".json"), ground.Profile);
        Assert.Equal(Path.Combine("local", "Mage", key, key + ".proof.json"), ground.Proof);
        Assert.Equal(Path.Combine("local", "Mage", key, key + ".travel.json"), ground.Travel);
        Assert.Empty(GeneratedGrounds.Discover(null, "../Mage", ["local"], _ => true, Directories, path => path));
        Assert.Empty(GeneratedGrounds.Discover(null, "Mage", ["missing"], _ => false, Directories, path => path));
        Assert.Throws<DirectoryNotFoundException>(() => GeneratedGrounds.Discover("missing", "Mage", [], _ => false, Directories, path => path));
    }

    private const string Key = "auto-test";
    private static readonly string Profile = GroundCatalog.ResourceText("tusker-armory.json")!.Replace("\"key\": \"tusker-armory\"", $"\"key\": \"{Key}\"", StringComparison.Ordinal);
    private static readonly IReadOnlyDictionary<string, string> NoKey = new Dictionary<string, string>();
    private readonly Dictionary<string, GeneratedGroundFiles> _files = [];

    private static string Overlay(string key)
    {
        var routes = JsonNode.Parse(TravelRoutes.ResourceText()!)!["grounds"]!["tusker-armory"]!.DeepClone();
        return new JsonObject { ["places"] = new JsonArray(), ["edges"] = new JsonArray(), ["ways_home"] = new JsonArray(), ["grounds"] = new JsonObject { [key] = routes } }.ToJsonString();
    }

    private void Write(string key, string profile, string? proof, bool overlay = true) => _files[key] = new GeneratedGroundFiles(key, profile, proof, overlay ? Overlay(key) : null);

    private GeneratedGrounds.Read Read() => GeneratedGrounds.ReadFiles(_files.Values, GroundCatalog.EmbeddedKeys(), TravelRoutes.ResourceText());
    [Fact]
    public void A_ground_whose_proof_stands_is_taken_with_its_routes()
    {
        Write(Key, Profile, GeneratedGrounds.ProofJson(Key, Profile, [], true, true, NoKey, []));
        var read = Read();
        Assert.Empty(read.Refused);
        Assert.Equal(Key, Assert.Single(read.Grounds).Key);
        Assert.NotEmpty(TravelRoutes.Parse(TravelRoutes.FileName, read.TravelJson!).RoutesFor(Key));
    }

    [Fact]
    public void A_ground_is_refused_by_name_without_a_proof_with_a_refusal_with_a_walk_not_passed_or_with_another_text()
    {
        Write(Key, Profile, null);
        Assert.StartsWith("TODO(auto-ground-body-run)", Read().Refused[Key], StringComparison.Ordinal);

        Write(Key, Profile, GeneratedGrounds.ProofJson(Key, Profile, ["TODO(auto-ground-plates): 3 pressure plates"], true, true, NoKey, []));
        Assert.StartsWith("TODO(auto-ground-plates)", Read().Refused[Key], StringComparison.Ordinal);

        Write(Key, Profile, GeneratedGrounds.ProofJson(Key, Profile, [], true, null, NoKey, []));
        Assert.StartsWith("TODO(auto-ground-way-in-walk)", Read().Refused[Key], StringComparison.Ordinal);

        Write(Key, Profile, GeneratedGrounds.ProofJson(Key, Profile, [], false, true, NoKey, []));
        Assert.StartsWith("TODO(auto-ground-body-run)", Read().Refused[Key], StringComparison.Ordinal);

        Write(Key, Profile.Replace("\"Tusker Armory\"", "\"Another\"", StringComparison.Ordinal), GeneratedGrounds.ProofJson(Key, Profile, [], true, true, NoKey, []));
        Assert.Contains("not the one its proof was made for", Read().Refused[Key], StringComparison.Ordinal);
        Assert.Empty(Read().Grounds);
        Assert.Null(Read().TravelJson);
    }

    [Fact]
    public void A_hunt_order_is_refused_generated_with_the_reasons_and_unknown_for_a_key_nothing_holds()
    {
        // A taken ground is in the catalog's list, so the order's refusal for a ground with no profile is never asked of it.
        Write(Key, Profile, GeneratedGrounds.ProofJson(Key, Profile, [], true, true, NoKey, []));
        var taken = Read();
        Assert.Contains(taken.Grounds, g => g.Key == Key);
        Assert.DoesNotContain(Key, taken.Refused.Keys);

        Write(Key, Profile, GeneratedGrounds.ProofJson(Key, Profile, ["TODO(auto-ground-plates): 3 pressure plates"], true, null, NoKey, []));
        var refused = Read().Refused;
        var answer = Lifestone.Client.Session.Autopilot.RungOwner.NoProfileRefusal(Key, refused);
        Assert.StartsWith($"generated: {Key} is a generated ground that may not be hunted yet: ", answer, StringComparison.Ordinal);
        Assert.Contains("TODO(auto-ground-plates): 3 pressure plates", answer, StringComparison.Ordinal);
        Assert.Contains("TODO(auto-ground-way-in-walk)", answer, StringComparison.Ordinal);
        Assert.Equal("unknown: no-such-ground has no ground profile", Lifestone.Client.Session.Autopilot.RungOwner.NoProfileRefusal("no-such-ground", refused));
    }

    [Fact]
    public void A_first_read_before_the_supply_fails_by_name_when_the_command_line_asks_for_generated_grounds()
    {
        Assert.Null(GeneratedGrounds.LateRead(["game.exe", "--play"], supplied: false));
        Assert.Null(GeneratedGrounds.LateRead(["game.exe", "--autopilot-grounds-dir=cache/auto-ground/x"], supplied: true));
        Assert.StartsWith("--autopilot-grounds-dir was given, and the grounds were read before", GeneratedGrounds.LateRead(["game.exe", "--", "--autopilot-grounds-dir=cache/auto-ground/x"], supplied: false), StringComparison.Ordinal);
        Assert.NotNull(GeneratedGrounds.LateRead(["--autopilot-grounds-dir", "x"], supplied: false));
    }

    [Fact]
    public void The_cuts_file_reads_back_what_was_written_and_a_text_that_is_not_one_throws()
    {
        MapWalkCut[] cuts =
        [
            new(MapWalkKind.Tour, 0x54570102, null, "at (125.5, -39.5, -5.995): unsafe on the walk in"),
            new(MapWalkKind.Hold, 0x5457017C, new Vector3(95.5f, -54.5f, 0.005f), "a bolt at 4 of the 15 creatures in a clear line brings a pack"),
        ];
        var text = GeneratedGrounds.CutsJson(Key, cuts);
        Assert.Equal(cuts, GeneratedGrounds.ReadCuts(text));
        Assert.Equal(Key, JsonNode.Parse(text)!["key"]!.GetValue<string>());
        Assert.Empty(GeneratedGrounds.ReadCuts(GeneratedGrounds.CutsJson(Key, [])));
        Assert.Throws<JsonException>(() => GeneratedGrounds.ReadCuts("""{"key":"a"}"""));
        Assert.Throws<JsonException>(() => GeneratedGrounds.ReadCuts("""{"cuts":[{"kind":"storey","cell":"0x54570102","reason":"x"}]}"""));
    }

    [Fact]
    public void An_embedded_key_wins_and_a_ground_with_no_travel_overlay_is_refused()
    {
        var hand = GroundCatalog.ResourceText("tusker-armory.json")!;
        Write("tusker-armory", hand, GeneratedGrounds.ProofJson("tusker-armory", hand, [], true, true, NoKey, []));
        Write(Key, Profile, GeneratedGrounds.ProofJson(Key, Profile, [], true, true, NoKey, []), overlay: false);
        var read = Read();
        Assert.Empty(read.Grounds);
        Assert.Contains("the hand file wins", read.Refused["tusker-armory"], StringComparison.Ordinal);
        Assert.StartsWith("TODO(auto-ground-way-in)", read.Refused[Key], StringComparison.Ordinal);
    }

    [Fact]
    public void The_travel_overlay_names_known_edges_makes_new_ones_and_refuses_an_exit_with_no_way_home()
    {
        var travel = TravelRoutes.Parse(TravelRoutes.FileName, TravelRoutes.ResourceText()!);
        var first = travel.Edge("holtburg-to-network");
        MapPortal Hop(uint guid, string name, uint cell, uint dest) => new(guid, guid, name, cell, new Vector3(1, 2, 3), dest, new Vector3(4, 5, 6), null, null, null) { Facing = Quaternion.Identity };
        // BA16 must stay outside the known travel places so the overlay creates a new destination.
        var route = new AutoRoute(
        [
            new AutoHop(0xA9B40019, Hop(first.Guid, first.Name, first.Cell, first.DestCell), 80),
            new AutoHop(first.DestCell, Hop(0x70070001, "Portal to Somewhere", 0x00070180, 0xBA160039), 70.3),
            new AutoHop(0xBA160039, Hop(0x7BA16028, "A Dungeon", 0xBA160142, 0x545701C5), 131.8),
        ], null, []);
        var refusals = new List<string>();
        var overlay = AutoGround.TravelOverlay(Key, route, travel, exitDestination: 0x2681001D, level: 68, refusals); // Fort Tethana has a way home in the file
        Assert.Empty(refusals);
        Assert.Equal("auto-ba16", Assert.Single(overlay["places"]!.AsArray())!["key"]!.GetValue<string>());
        var edge = Assert.Single(overlay["edges"]!.AsArray())!;
        Assert.Equal(("town-network", "auto-ba16", 1), (edge["from"]!.GetValue<string>(), edge["to"]!.GetValue<string>(), edge["bitmask"]!.GetValue<int>()));
        Assert.Null(GeneratedGrounds.MergeTravel(TravelRoutes.ResourceText()!, Key, overlay.ToJsonString(), out var merged));
        var made = Assert.Single(TravelRoutes.Parse(TravelRoutes.FileName, merged!).RoutesFor(Key));
        Assert.Equal(["holtburg-to-network", edge["key"]!.GetValue<string>()], made.Steps.Select(s => s.Edge.Key));
        Assert.Equal((0x7BA16028u, 131.8), (made.Run!.EntryGuid, made.Run.Metres));

        AutoGround.TravelOverlay(Key, route, travel, exitDestination: 0x0101001D, level: 68, refusals);
        Assert.StartsWith("TODO(auto-ground-way-home)", Assert.Single(refusals), StringComparison.Ordinal);

        // With Lifestone Recall in her book the same exit is no refusal: the notes say how she goes home, that no portals lead home from there, and what the sheet cannot tell.
        var (none, notes) = (new List<string>(), new List<string>());
        AutoGround.TravelOverlay(Key, route, travel, exitDestination: 0x0101001D, level: 68, none, knowsLifestoneRecall: true, notes);
        Assert.Empty(none);
        Assert.StartsWith("home by Lifestone Recall (spell 1635, in her book); the travel file has no way home by portals", notes[0], StringComparison.Ordinal);
        Assert.StartsWith("TODO(auto-ground-recall-ready)", notes[1], StringComparison.Ordinal);
        notes.Clear();
        AutoGround.TravelOverlay(Key, route, travel, exitDestination: 0x2681001D, level: 68, none, knowsLifestoneRecall: true, notes);
        Assert.Equal("home by Lifestone Recall (spell 1635, in her book)", notes[0]);

        // A portal reached by a walk into another landblock leaves a new place of the two landblocks, her drop's and its own, as an edge of the travel file stands in a landblock of the place it leaves; an edge of the file is
        // named only between its own places. A first portal outside the start place is refused by name.
        var longWay = new AutoRoute(
        [
            new AutoHop(0xA9B40019, Hop(0x70000002, "A Portal", 0xA9B40001, 0xBA160039), 60),
            new AutoHop(0xBA160039, Hop(first.Guid, first.Name, 0xBC170001, 0xC0C00001), 500),
            new AutoHop(0xC0C00001, Hop(0x7BA16028, "A Dungeon", 0xC0C00002, 0x545701C5), 20),
        ], null, []) { Long = true };
        var far = AutoGround.TravelOverlay(Key, longWay, travel, exitDestination: null, level: 68, none);
        Assert.Empty(none);
        Assert.Equal([(travel.StartPlace, "auto-ba16-bc17"), ("auto-ba16-bc17", "auto-c0c0")], far["edges"]!.AsArray().Select(e => (e!["from"]!.GetValue<string>(), e["to"]!.GetValue<string>())));
        var farWhy = GeneratedGrounds.MergeTravel(TravelRoutes.ResourceText()!, Key, far.ToJsonString(), out var farMerged);
        Assert.True(farWhy is null, farWhy);
        Assert.Contains("TODO(auto-ground-approach)", Assert.Single(TravelRoutes.Parse(TravelRoutes.FileName, farMerged!).RoutesFor(Key)).Note, StringComparison.Ordinal);
        AutoGround.TravelOverlay(Key, longWay with { Hops = [longWay.Hops[0] with { Portal = Hop(0x70000002, "A Far Portal", 0x10100001, 0xBA160039) }, .. longWay.Hops.Skip(1)] }, travel, exitDestination: null, level: 68, none);
        Assert.StartsWith("TODO(auto-ground-way-in-start)", Assert.Single(none), StringComparison.Ordinal);
    }

    [Fact]
    public void Of_two_chains_of_one_length_the_way_in_takes_the_one_already_in_the_travel_file()
    {
        MapPortal P(uint guid, uint cell, Vector3 at, uint dest, Vector3 destAt) => new(guid, guid, $"portal {guid}", cell, at, dest, destAt, null, null, null);
        MapPortal[] world =
        [
            P(1, 0xA9B40003, new(14, 55, 78), 0x00070143, new(70, -60, 0)),
            P(2, 0x00070180, new(75, -60, 0), 0xBA170039, new(60, 10, 130)), // 5 m from the hub's arrival
            P(3, 0xBA170142, new(61, 11, 127), 0x545701C5, new(160, -90, 0)), // an entry 1.4 m from that drop
            P(4, 0x0007013D, new(70, -3, 0), 0x2681001D, new(77, 108, 240)), // 57 m from the hub's arrival
            P(5, 0x2581016A, new(71, 83, 215), 0x545701C5, new(160, -90, 0)), // an entry 200 m from that drop, in a building on the next landblock
            P(6, 0x2581002C, new(138, 72, 220), 0x00070143, new(70, -60, 0)), // an outdoor portal there: the landblock is surface
        ];
        var start = new Vector3(84, 7.7f, 94);
        Assert.Equal([1u, 2u, 3u], AutoGround.WayIn(world, 0xA9B40019, start, 0x545701C5, 68, new HashSet<string>()).Hops.Select(h => h.Portal.Guid)); // by the metres alone
        Assert.Equal([1u, 4u, 5u], AutoGround.WayIn(world, 0xA9B40019, start, 0x545701C5, 68, new HashSet<string>(), new HashSet<uint> { 1, 4 }).Hops.Select(h => h.Portal.Guid));
    }

    [Fact]
    public void With_no_chain_the_way_in_is_the_travel_file_s_own_routes_to_the_entry_portal()
    {
        var travel = TravelRoutes.Parse(TravelRoutes.FileName, TravelRoutes.ResourceText()!);
        const uint arrival = 0x545701C5;
        var start = new Vector3(84, 7.7f, 94);

        // The entry portal a route of the file runs to, as the world SQL places it (an outdoor row's own cell, where the file stores the landblock alone), with nothing else in the world: no chain leads to it.
        MapPortal EntryOf(string ground, string route, int? bitmask = null, float off = 0)
        {
            var run = travel.RoutesFor(ground).Single(r => r.Key == route).Run!;
            return new(run.EntryGuid, run.EntryWcid, run.EntryName, run.EntryCell | 7, run.EntryOrigin + new Vector3(off, 0, 0), arrival, new Vector3(160, -90, 0), null, null, null) { Facing = Quaternion.Identity, Bitmask = bitmask };
        }

        AutoRoute WayIn(MapPortal entry, int level) => AutoGround.WayIn([entry], 0xA9B40019, start, arrival, level, new HashSet<string>(), known: travel);

        // Both routes of the hand ground, in the file's order, with the village start and the via point.
        var crater = WayIn(EntryOf("crater-caves", "from-the-village"), 68);
        Assert.Null(crater.Refusal);
        Assert.Empty(crater.Hops);
        Assert.Equal(("crater-caves", travel.RoutesFor("crater-caves")[0].Run!.EntryGuid), (crater.TakenFrom, crater.Entry!.Guid));
        var refusals = new List<string>();
        var overlay = AutoGround.TravelOverlay(Key, crater, travel, exitDestination: null, level: 68, refusals);
        Assert.Empty(refusals);
        Assert.Null(GeneratedGrounds.MergeTravel(TravelRoutes.ResourceText()!, Key, overlay.ToJsonString(), out var merged));
        var (hand, made) = (travel.RoutesFor("crater-caves"), TravelRoutes.Parse(TravelRoutes.FileName, merged!).RoutesFor(Key));
        Assert.Equal(hand.Select(r => (r.Key, r.Start)), made.Select(r => (r.Key, r.Start)));
        Assert.Equal(hand.Select(r => string.Join(",", r.Steps.Select(s => $"{s.Edge.Key} {s.WalkMetres}"))), made.Select(r => string.Join(",", r.Steps.Select(s => $"{s.Edge.Key} {s.WalkMetres}"))));
        Assert.Equal(hand.Select(r => r.Run! with { Source = string.Empty, Via = null }), made.Select(r => r.Run! with { Source = string.Empty, Via = null }));
        Assert.Equal(hand.Select(r => (r.Run!.Via!.BelowLevel, r.Run.Via.Points.Single(), r.Run.Via.Source)), made.Select(r => (r.Run!.Via!.BelowLevel, r.Run.Via.Points.Single(), r.Run.Via.Source)));
        Assert.All(made, r => Assert.StartsWith($"taken from route '{r.Key}' of the ground 'crater-caves' in {TravelRoutes.FileName}", r.Run!.Source, StringComparison.Ordinal));

        // A route with no leg comes with the ground's run only when the entry can be tied (PortalBitmask without NoRecall 0x20).
        Assert.Equal(["recall-or-tie", "den-run"], WayIn(EntryOf("black-spawn-den-sho", "den-run", bitmask: 0x01), 68).Taken.Select(r => r.Key));
        Assert.Equal(["den-run"], WayIn(EntryOf("black-spawn-den-sho", "den-run", bitmask: 0x20), 68).Taken.Select(r => r.Key));

        // A route her level does not pass is left out: the level reads the file's own gates.
        var holding = travel.RoutesFor("tusker-holding");
        var low = holding.Max(r => r.Gate.MinLevel) - 1;
        Assert.Equal(holding.Where(r => r.Admits(low)).Select(r => r.Key), WayIn(EntryOf("tusker-holding", holding[0].Key), low).Taken.Select(r => r.Key));
        Assert.NotEqual(holding.Count, holding.Count(r => r.Admits(low)));

        // The same portal a metre off is another place, and a dungeon no run of the file ends at stays refused: a route with no leg names no portal.
        foreach (var refused in new[] { WayIn(EntryOf("crater-caves", "from-the-village", off: 1), 68), WayIn(new(0x70000001, 1, "a portal no route names", 0x1B90002C, new(1, 2, 3), arrival, default, null, null, null), 68) })
        {
            Assert.Empty(refused.Taken);
            Assert.Null(refused.Entry);
            Assert.StartsWith("TODO(auto-ground-way-in): no chain of portals", refused.Refusal, StringComparison.Ordinal);
            Assert.Contains("TODO(auto-ground-way-in-tie)", refused.Refusal, StringComparison.Ordinal);
            AutoGround.TravelOverlay(Key, refused, travel, exitDestination: null, level: 68, refusals);
        }

        Assert.Equal(2, refusals.Count);
    }
}

/// <summary>What the dats, the pinned world SQL and a dungeon-fit run give <see cref="AutoGround"/> for one dungeon: the converter's own pipeline (the map, the pits) and the draft with its town half.</summary>
internal sealed class AutoGroundHost(DatSetFixture dats, MapWorld world)
{
    private readonly PhysicsGeometryLibrary _geometry = new(dats.Dats);
    private readonly CellStructureLibrary _structures = new(dats.Dats);
    private readonly Func<uint, float?> _doorExtents = DoorCrossings.SetupExtents(dats.Dats);
    private DatSpotWorld? _host;

    private DatSpotWorld Host
    {
        get
        {
            if (_host is null)
            {
                var collision = new LandblockCollisionBuilder(dats.Dats, _geometry, _structures);
                _host = new DatSpotWorld(dats.Dats, _geometry, new DatAnimationSource(dats.Dats), _structures, coord => collision.Build(coord), DatSpotWorld.PlayerBody(dats.Dats, _geometry)!.Value, DatSpotWorld.WidestBolt(dats.Dats, _geometry)!.Value);
            }

            return _host;
        }
    }

    /// <summary>The variable naming the land graph the walk proofs plan by (<c>--autopilot-land-graph</c>'s file; tools/auto-ground.ps1 -LandGraph). Unset: the attached tiles alone, as a run without the option.</summary>
    public const string LandGraphVariable = "LIFESTONE_AUTO_GROUND_LAND_GRAPH";

    private static readonly Lazy<WorldRoutes?> LandFile = new(() => Environment.GetEnvironmentVariable(LandGraphVariable) is { Length: > 0 } path
        ? LoadLand(path)
        : null);

    private static WorldRoutes LoadLand(string path)
    {
        using var file = File.Exists(path) ? File.OpenRead(path) : null;
        return LandGraph.Load(path, file);
    }

    /// <summary>The land graph <see cref="LandGraphVariable"/> names, loaded once, as the host loads it: a missing or stale file throws by name.</summary>
    public static WorldRoutes? Land => LandFile.Value;

    /// <summary>Records in a proof's cache key the land graph its walks were planned by (<see cref="GeneratedGrounds.LandGraphKey"/>), so a run without it refuses the proof; none: the entry is dropped.</summary>
    public static void MarkLand(Dictionary<string, string> parts, List<string> lines)
    {
        if (Land is { } land)
        {
            parts[GeneratedGrounds.LandGraphKey] = land.TileVersion.ToString(CultureInfo.InvariantCulture);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"the walks plan by the land graph '{Environment.GetEnvironmentVariable(LandGraphVariable)}' (tile version {land.TileVersion}, {land.Components} components): a run uses this proof only with {LandGraph.Option}"));
        }
        else
        {
            parts.Remove(GeneratedGrounds.LandGraphKey);
        }
    }

    /// <summary>The variable naming the file of the walks the way-in walk proof refused: the command sets it, the walk proof adds to the file, and the generator's next run takes none of its walks.</summary>
    public const string RefusedWalksVariable = "LIFESTONE_AUTO_GROUND_REFUSED";

    private BuildingCells? _built;

    /// <summary>True when the indoor cell is joined to a building's door (<see cref="BuildingCells"/>): a building's on the surface, not a dungeon's.</summary>
    public bool IsBuildingCell(uint cell) => (_built ??= new BuildingCells(dats.Dats)).Contains(cell);

    private readonly Dictionary<uint, LandblockCellSet> _cellSets = [];

    /// <summary>The cells of <paramref name="cell"/>'s landblock, loaded once.</summary>
    public LandblockCellSet CellsOf(uint cell)
    {
        if (!_cellSets.TryGetValue(cell >> 16, out var cells))
        {
            _cellSets[cell >> 16] = cells = LandblockCellSet.Load(new CellStructureLibrary(dats.Dats), LandblockCoord.FromId(cell));
        }

        return cells;
    }

    private readonly Dictionary<uint, NavTile> _tiles = [];

    /// <summary>The nav tile of a landblock from the dats' collision, built once, with the builder's own options: the tile a walk plans on before its neighbours attach.</summary>
    public NavTile TileOf(uint landblockId)
    {
        if (!_tiles.TryGetValue(landblockId >> 16, out var tile))
        {
            _tiles[landblockId >> 16] = tile = NavTileBuilder.Build(new LandblockCollisionBuilder(dats.Dats, _geometry, _structures).Build(LandblockCoord.FromId(landblockId)));
        }

        return tile;
    }

    private readonly Dictionary<uint, NavMap> _regions = [];
    private WorldRouteSearch? _landSearch;

    /// <summary>
    /// The land graph's component of an outdoor point (<see cref="Land"/>): its node's region on the landblock's own tile, when the tile has the regions the graph's file has, as the planner reads it
    /// (<c>PathPlanner.ComponentOfNode</c>). Null when it cannot be said: no land graph, an indoor cell, a blocked node, or a tile whose regions are not the file's.
    /// </summary>
    public int? LandComponent(uint cell, Vector3 point)
    {
        if (Land is not { } land || DungeonSplit.IsRoom(cell))
        {
            return null;
        }

        var landblock = cell & 0xFFFF0000u;
        if (!_regions.TryGetValue(landblock, out var map))
        {
            _regions[landblock] = map = new NavMap();
            map.Attach(TileOf(landblock));
        }

        var (x, y) = NavTile.NodeAt(new Vector2(point.X, point.Y));
        if (point.X < 0f || point.Y < 0f || !NavTile.InBounds(x, y) || land.RegionCount(landblock) != map.RegionsOf(landblock).Count || map.RegionAt(landblock, x, y) is not (>= 0 and var region))
        {
            return null;
        }

        return land.ComponentOfRegion(landblock, region) is >= 0 and var component ? component : null;
    }

    /// <summary>Why the land joins no way on foot for a surface walk of a chain (<see cref="AutoGround.WayIn"/>'s <c>landRefuses</c>), or null: the land graph joins its two ends' components, or one of them cannot be said.</summary>
    public string? LandRefuses(AutoHop hop)
    {
        if (LandComponent(hop.From, hop.FromPoint) is not { } from || LandComponent(hop.Portal.Cell, hop.Portal.Point) is not { } to || (_landSearch ??= new WorldRouteSearch(Land!)).Route(from, to) is not null)
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture, $"the land graph (tile version {Land!.TileVersion}) joins no way on foot from her start's ground (component {from}) to the portal's (component {to})");
    }

    /// <summary>
    /// The route a surface walk of a chain goes by, in global metres, and how it was made: with the land graph (<see cref="Land"/>), from her start through the middles of the components between to the portal, the line
    /// <see cref="WorldRouteSearch.MetresLeft"/> measures; else the straight line, named. The body's own path inside a component is the walk proof's (<see cref="AutoGroundWalkTests"/>).
    /// </summary>
    public (IReadOnlyList<Vector2> Line, string How) LandLine(AutoHop hop)
    {
        var (a, b) = (WayInCreatures.Global(hop.From, hop.FromPoint), WayInCreatures.Global(hop.Portal.Cell, hop.Portal.Point));
        if (Land is not { } land)
        {
            return ([a, b], "the straight line: no land graph was named");
        }

        if (LandComponent(hop.From, hop.FromPoint) is not { } from || LandComponent(hop.Portal.Cell, hop.Portal.Point) is not { } to || (_landSearch ??= new WorldRouteSearch(land)).Route(from, to) is not { } route)
        {
            return ([a, b], "the straight line: the land graph gives an end no component, or joins none");
        }

        return ([a, .. route.Skip(1).SkipLast(1).Select(land.CentreOf), b], string.Create(CultureInfo.InvariantCulture, $"the land graph's, through the middles of its {route.Count} component(s)"));
    }

    /// <summary>Set to anything: the way-in search judges each surface walk by the outdoor creatures near its route (<see cref="WayInCreatures"/>; <c>tools\auto-ground.ps1 -WayInCreatures</c>). Off by default.</summary>
    public const string WayInCreaturesVariable = "LIFESTONE_AUTO_GROUND_WAY_IN_CREATURES";

    private static readonly Lazy<IReadOnlyDictionary<ushort, List<WayInSpot>>> OutdoorSpotsOnce = new(() =>
    {
        var path = Mage.RequiresPinnedWorldSqlFactAttribute.Find() ?? throw new InvalidOperationException($"the way-in creatures read the pinned world SQL, which is not on disk ({Mage.RequiresPinnedWorldSqlFactAttribute.ZipRelativePath})");
        using var zip = File.OpenRead(path);
        var first = WorldSqlDump.ReadZip(zip, WayInCreatures.FirstTables());
        zip.Position = 0;
        var instances = WorldSqlDump.ReadZip(zip, WayInCreatures.InstanceTables(first));
        var tables = new Dictionary<string, SqlTable>(first, StringComparer.Ordinal) { ["landblock_instance"] = instances["landblock_instance"] };
        return WayInCreatures.Spots(tables);
    });

    /// <summary>
    /// The sheet file every rating of the generator reads (<c>tools\auto-ground.ps1</c> sets it): her own as last saved, the one the simulator reads (<c>fight-sim sheet --her</c>). Unset, the run's <c>sheet.json</c> stands in.
    /// </summary>
    public const string SheetVariable = "LIFESTONE_AUTO_GROUND_SHEET";

    /// <summary>
    /// Her sheet for the generator's ratings: the file <see cref="SheetVariable"/> names, else the run's own <c>sheet.json</c>. A run's <c>level-N</c> folder may hold another level's sheet (its manifest's <c>sheet_level</c>),
    /// so <see cref="SheetLine(string)"/> names the level read.
    /// </summary>
    public static string SheetOf(string fitFolder) => SheetOf(fitFolder, GivenSheet);

    /// <summary><see cref="SheetOf(string)"/> with the given sheet named: <paramref name="given"/>, else the run's own <c>sheet.json</c>.</summary>
    public static string SheetOf(string fitFolder, string? given) => given ?? Path.Combine(fitFolder, "sheet.json");

    /// <summary>The sheet <see cref="SheetVariable"/> names, or null.</summary>
    public static string? GivenSheet => Environment.GetEnvironmentVariable(SheetVariable) is { Length: > 0 } given ? given : null;

    /// <summary>The sheet <see cref="SheetOf(string)"/> reads, its character and its level, and whose it is: the line the ground's notes, the kit and the plates name.</summary>
    public static string SheetLine(string fitFolder) => SheetLine(fitFolder, GivenSheet);

    /// <summary><see cref="SheetLine(string)"/> with the given sheet named (<see cref="SheetOf(string, string?)"/>).</summary>
    public static string SheetLine(string fitFolder, string? given)
    {
        var path = SheetOf(fitFolder, given);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var whose = given is not null ? "her save as last saved (fight-sim sheet --her)" : $"the run's own, in its {Path.GetFileName(fitFolder.TrimEnd('\\', '/'))} folder";
        return string.Create(CultureInfo.InvariantCulture, $"her sheet {path}: {doc.RootElement.GetProperty("character").GetString()} at level {doc.RootElement.GetProperty("level").GetInt32()}, {whose}");
    }

    /// <summary>
    /// Her rating of a group's kinds on her sheet (<see cref="SheetOf(string)"/>), as the ranking rates a pack (<see cref="Lifestone.Client.Session.Rating.RatedSpotHer"/>): each kind's member, the fight at her pull lines with no retreat, and the
    /// death chance the ranking reads at <paramref name="deathBar"/>. Null for a kind the bestiary does not hold or ACE lets nobody attack.
    /// </summary>
    public Func<IReadOnlyList<WayInKind>, WayInRating?> WayInRater(string fitFolder, double deathBar, string? sheetFile = null)
    {
        var json = File.ReadAllText(sheetFile ?? SheetOf(fitFolder));
        var sheet = Lifestone.Client.Session.Rating.HerSheetFile.FromJson(json, Lifestone.Client.Session.Rating.HerTables.FromDats(dats.Dats, string.Empty));
        var times = Lifestone.Client.Session.Vitals.CreatureAttackTimes.For(dats.Dats);
        var paces = Lifestone.Client.Session.Vitals.CreaturePaces.For(dats.Dats);
        var members = new Dictionary<uint, Lifestone.Client.Session.Rating.GroupMember?>();
        return kinds =>
        {
            var pack = new Lifestone.Client.Session.Rating.GroupMember[kinds.Count];
            for (var i = 0; i < kinds.Count; i++)
            {
                if (!members.TryGetValue(kinds[i].Wcid, out var member))
                {
                    members[kinds[i].Wcid] = member = Lifestone.Client.Session.Creatures.Bestiary.Find(kinds[i].Wcid) is { } kind && kind.Defence.Attackable != false
                        ? Lifestone.Client.Session.Rating.GroupMember.Of(sheet, kind, times, paces)
                        : null;
                }

                if (member is not { } m)
                {
                    return null;
                }

                pack[i] = m with { Count = kinds[i].Count };
            }

            var fight = Lifestone.Client.Session.Rating.RatedSpotHer.Unbeatable(sheet, pack, times, paces); // the one measure: the healed death chance
            return new WayInRating(fight.Won, fight.DeathTailHealed, pack.Max(p => p.Incoming.WakeMetres), fight.Reason);
        };
    }

    /// <summary>
    /// The way-in search's judge of a surface walk by its creatures (<see cref="AutoGround.WayIn"/>'s <c>creatures</c>): the spots within a landblock of its route (<see cref="LandLine"/>), rated on her sheet
    /// (<see cref="WayInRater"/>), and <see cref="WayInCreatures.JudgeWalk"/>. Each walk judged goes to <paramref name="judged"/> by its two guids, for the ground's text and its <c>.creatures.json</c>.
    /// </summary>
    public Func<AutoHop, string?> WayInCreaturesJudge(string fitFolder, double deathBar, Dictionary<(uint From, uint To), WayInWalk> judged, string? sheetFile = null)
    {
        var spots = OutdoorSpotsOnce.Value;
        var rate = WayInRater(fitFolder, deathBar, sheetFile);
        var cache = new Dictionary<string, WayInRating?>(StringComparer.Ordinal);
        return hop =>
        {
            var (line, how) = LandLine(hop);
            var near = WayInCreatures.LandblocksNear(line).Where(spots.ContainsKey).SelectMany(l => spots[l]);
            var name = string.Create(CultureInfo.InvariantCulture, $"the walk of {hop.WalkMetres:0.#} m (straight) on the surface from 0x{hop.From:X8} to '{hop.Portal.Name}' 0x{hop.Portal.Guid:X8}");
            var discs = WayInCreatures.Rate(near, rate, deathBar, cache).ToList();
            var walk = WayInCreatures.JudgeWalk(name, line, how, discs);
            if (walk.Refusal is { } refusal)
            {
                // the line enters a closed disc: the walks' own planner searches round every closed disc at once, each a wall, the rest a cost; with no such plan the refusal stands, with the planner's reason
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var map = _searches < WayInSearchMost ? SearchMap(line) : null;
                if (_searches >= WayInSearchMost)
                {
                    walk = walk with { Refusal = refusal + string.Create(CultureInfo.InvariantCulture, $"; not searched round: the run's {WayInSearchMost} searches are spent") };
                }
                else if (map is null)
                {
                    walk = walk with { Refusal = refusal + string.Create(CultureInfo.InvariantCulture, $"; not searched round: its landblocks are more than {WayInSearchMostLandblocks}") };
                }
                else
                {
                    var goal = NavGoal.ToObject(hop.Portal.Guid, new NavPoint(hop.Portal.Cell & 0xFFFF0000u, hop.Portal.Point), (float)DenTravelStation.PortalRangeMetres, needSight: false);
                    var round = WayInCreatures.Search(map, new NavPoint(hop.From & 0xFFFF0000u, hop.FromPoint), goal, discs, out var why);
                    walk = round is not null ? WayInCreatures.JudgeWalk(name, round, why, discs) : walk with { Refusal = refusal + "; " + why };
                    _searches++;
                    SearchLines.Add(string.Create(CultureInfo.InvariantCulture, $"way-in search {_searches} of at most {WayInSearchMost}: {name}: {(walk.Refusal is null ? "a way round" : "no way round")}, {clock.Elapsed.TotalSeconds:0.0} s: {why}"));
                }
            }

            judged[(hop.FromPortal, hop.Portal.Guid)] = walk;
            return walk.Refusal;
        };
    }

    /// <summary>The most walks a run searches round their closed discs, in the order the way-in search judges them (its chains by fewest metres): each search is a lattice plan over up to 36 landblocks. A setting, not a game number.</summary>
    public const int WayInSearchMost = 60;

    private int _searches;

    /// <summary>One line a search: the walk, its answer and its seconds.</summary>
    public List<string> SearchLines { get; } = [];

    /// <summary>The most landblocks a way-in walk's search map holds (its line's landblocks and one round them): a 400 m walk spans at most 4 by 4. A setting, not a game number.</summary>
    public const int WayInSearchMostLandblocks = 36;

    private readonly Dictionary<ushort, LandblockCollision> _searchBlocks = [];
    private readonly Dictionary<ushort, NavTile> _searchTiles = [];

    /// <summary>The tiles round <paramref name="line"/> (global metres), each built with its neighbours as the streamer builds them and kept for the next walk; null when they are more than <see cref="WayInSearchMostLandblocks"/>.</summary>
    private NavMap? SearchMap(IReadOnlyList<Vector2> line)
    {
        var (x0, x1) = ((int)MathF.Floor(line.Min(p => p.X) / 192f) - 1, (int)MathF.Floor(line.Max(p => p.X) / 192f) + 1);
        var (y0, y1) = ((int)MathF.Floor(line.Min(p => p.Y) / 192f) - 1, (int)MathF.Floor(line.Max(p => p.Y) / 192f) + 1);
        (x0, x1, y0, y1) = (Math.Max(x0, 1), Math.Min(x1, 253), Math.Max(y0, 1), Math.Min(y1, 253));
        if ((x1 - x0 + 1) * (y1 - y0 + 1) > WayInSearchMostLandblocks)
        {
            return null;
        }

        LandblockCollision Block(int x, int y)
        {
            var key = (ushort)((x << 8) | y);
            return _searchBlocks.TryGetValue(key, out var block) ? block : _searchBlocks[key] = new LandblockCollisionBuilder(dats.Dats, _geometry).Build(new LandblockCoord((byte)x, (byte)y));
        }

        var map = new NavMap();
        for (var x = x0; x <= x1; x++)
        {
            for (var y = y0; y <= y1; y++)
            {
                var key = (ushort)((x << 8) | y);
                if (!_searchTiles.TryGetValue(key, out var tile))
                {
                    var near = new List<LandblockCollision>();
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        for (var dy = -1; dy <= 1; dy++)
                        {
                            if (dx != 0 || dy != 0)
                            {
                                near.Add(Block(x + dx, y + dy));
                            }
                        }
                    }

                    _searchTiles[key] = tile = NavTileBuilder.Build(Block(x, y), NavBuildOptions.Default with { Neighbours = near });
                }

                map.Attach(tile);
            }
        }

        return map;
    }

    private readonly Dictionary<uint, HashSet<uint>> _outside = [];

    /// <summary>
    /// True when the indoor cell's rooms, joined by their portals (any portal, walkable or not), reach a way out a standing human fits through (<see cref="RoomGraph.ExitsToOutside"/>, at the buildings' lean): a building's or a cave mouth's, not a
    /// dungeon's own: 0x23840100's rooms have a portal that leads outside, but no human fits through it. Not a dungeon's own
    /// (<see cref="AutoGround.WayIn"/>'s <c>reachesOutside</c>). Worked out once a landblock.
    /// </summary>
    public bool ReachesOutside(uint cell)
    {
        if (!_outside.TryGetValue(cell >> 16, out var reach))
        {
            var cells = LandblockCellSet.Load(new CellStructureLibrary(dats.Dats), LandblockCoord.FromId(cell));
            var open = new Queue<uint>(new RoomGraph(cells, RoomGraph.BuildingDoorwayLean).ExitsToOutside.Select(e => e.CellId).Distinct());
            reach = [.. open];
            while (open.Count > 0)
            {
                foreach (var p in cells.GetCell(open.Dequeue())!.Portals.Where(p => !p.LeadsOutside && cells.GetCell(p.OtherCellId) is not null))
                {
                    if (reach.Add(p.OtherCellId))
                    {
                        open.Enqueue(p.OtherCellId);
                    }
                }
            }

            _outside[cell >> 16] = reach;
        }

        return reach.Contains(cell);
    }

    /// <summary>The variable that holds the command that runs the tools (<c>tools\auto-ground.ps1</c> sets it to its own line): a proof keeps it, and a stale proof's refusal says it.</summary>
    public const string MadeByVariable = "LIFESTONE_AUTO_GROUND_COMMAND";

    /// <summary>The command that runs the tools, or null: a tool run by hand.</summary>
    public static string? MadeBy => Environment.GetEnvironmentVariable(MadeByVariable) is { Length: > 0 } command ? command : null;

    /// <summary>The walks the way-in walk proof refused so far, from the file <see cref="RefusedWalksVariable"/> names; none without it.</summary>
    public static IReadOnlyList<(uint From, uint To, string Why)> RefusedWalks() =>
        Environment.GetEnvironmentVariable(RefusedWalksVariable) is { Length: > 0 } path && File.Exists(path)
            ? [.. JsonNode.Parse(File.ReadAllText(path))!.AsArray().Select(w => (Convert.ToUInt32(w!["from"]!.GetValue<string>(), 16), Convert.ToUInt32(w["to"]!.GetValue<string>(), 16), w["why"]!.GetValue<string>()))]
            : [];

    /// <summary>Adds a walk the way-in walk proof refused to the file <see cref="RefusedWalksVariable"/> names. False without the variable.</summary>
    public static bool AddRefusedWalk(uint from, uint to, string why)
    {
        if (Environment.GetEnvironmentVariable(RefusedWalksVariable) is not { Length: > 0 } path)
        {
            return false;
        }

        var all = RefusedWalks().Append((From: from, To: to, Why: why)).DistinctBy(w => (w.From, w.To));
        File.WriteAllText(path, new JsonArray([.. all.Select(w => (JsonNode)new JsonObject { ["from"] = $"0x{w.From:X8}", ["to"] = $"0x{w.To:X8}", ["why"] = w.Why })]).ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        return true;
    }

    /// <summary>The spells of her book, from her sheet (<see cref="SheetOf(string)"/>, <c>spells</c>).</summary>
    public static IReadOnlySet<uint> SpellsOf(string fitFolder) => SpellsOf(fitFolder, GivenSheet);

    /// <summary><see cref="SpellsOf(string)"/> with the given sheet named (<see cref="SheetOf(string, string?)"/>).</summary>
    public static IReadOnlySet<uint> SpellsOf(string fitFolder, string? given)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(SheetOf(fitFolder, given)));
        return doc.RootElement.TryGetProperty("spells", out var spells) && spells.ValueKind == JsonValueKind.Array ? spells.EnumerateArray().Select(e => e.GetUInt32()).ToHashSet() : [];
    }

    /// <summary>The map of the dungeon holding <paramref name="cell"/>.</summary>
    /// <remarks>The dungeon spans the cell's landblock and every landblock a portal placed in its parts leads into, followed until none is new: the parts the converter's split of the whole world gives it (MapRun).</remarks>
    public DungeonMap MapOf(uint cell)
    {
        var landblocks = new HashSet<uint> { cell >> 16 };
        while (true)
        {
            var portals = world.Portals.Where(p => !DungeonSplit.IsRoom(p.Destination) || landblocks.Contains(p.Destination >> 16)).ToArray();
            var plan = DungeonSplit.Split(portals, c => DungeonMapBuilder.Reached(Host.GraphOf((ushort)(c >> 16)), c, Host.DropsOf((ushort)(c >> 16)))).Single(p => p.Holds(cell));
            var inside = plan.Parts.SelectMany(p => p.Cells).ToHashSet();
            if (world.Portals.Where(p => inside.Contains(p.Cell) && DungeonSplit.IsRoom(p.Destination)).Select(p => p.Destination >> 16).Where(landblocks.Add).ToArray().Length == 0)
            {
                return DungeonMapBuilder.Build(plan, Host.GraphOf, world.Draft, world.Source, objectsOf: world.ObjectsIn, dropsOf: Host.DropsOf, bodyCellOf: Host.BodyCellOf, platesOf: Host.PlatesOf);
            }
        }
    }

    /// <summary>The generator's inputs for the dungeon of <paramref name="map"/>, with the character's home landblock for the draft's town half and the placed entry portal her way in ends at (null: the first placed one).</summary>
    public AutoGroundInputs Inputs(string key, DungeonMap map, ushort home, uint? entry = null, uint? arrival = null)
    {
        var (landblock, all, graph, row, at, jumps, cells, past) = Entrance(map, arrival ?? map.Header.Arrival);
        return new AutoGroundInputs(key, all, cells, PinnedWorldSql.Draft(landblock, row, home, entry))
        {
            Map = map,
            Jumps = jumps,
            ArrivalCell = at,
            WalkMetres = Lifestone.Client.Session.Grounds.GroundTour.RoomMetres(graph),
            PastWalkedCrossings = past,
            FootprintOf = Host.FootprintOf,
            Placed = world.Placed(landblock),
            DoorExtentOf = _doorExtents,
            PlateFactsOf = world.PlateFacts,
            ExitPortalCellsByClearance = ExitPortalCells.IsClearance(Environment.GetEnvironmentVariable(ExitPortalCells.Variable)), // toolsuto-ground.ps1 -ExitPortalCells clearance
        };
    }

    /// <summary>
    /// The part of <paramref name="map"/> the ground is drafted on for <paramref name="spots"/> (<see cref="AutoGround.GroundPart"/>, each part's walkable cells drafted from the dats as <see cref="Inputs"/> drafts
    /// them), as the arrival the way in ends at, the ground's key and the draft's line; null for the part of <paramref name="arrival"/>. The key names the part as the converter names a dungeon (DungeonSplit.Split):
    /// the name of the inner portal into it, as a slug, and its landblock.
    /// </summary>
    public (uint Arrival, string Key, string Why)? PartOf(DungeonMap map, IReadOnlyList<AutoSpot> spots, uint arrival)
    {
        if (AutoGround.GroundPart(map, spots, arrival, p => Entrance(map, p.Arrival).Cells.Walkable.ToHashSet()) is not { } chosen)
        {
            return null;
        }

        var (part, by, rank) = chosen;
        var into = map.Inner.Where(p => p.Destination == part.Arrival).OrderBy(p => p.Guid).First();
        return (part.Arrival, $"auto-{DungeonSplit.Slug(into.Name)}-{part.Landblock:x4}", $"the draft is of the map's part in landblock 0x{part.Landblock:X4} with arrival 0x{part.Arrival:X8}, reached through the dungeon's own inner portal 0x{into.Guid:X8} '{into.Name}': it holds the ranking's spot rank {rank} 0x{by.Cell:X8}, which the arrival's part 0x{arrival:X8} does not reach over doorways (AutoGround.GroundPart; the dats, GroundDraft.Cells from each part's arrival)");
    }

    /// <summary>
    /// The draft of the rooms <paramref name="want"/> reaches in its landblock: a portal's destination row can name a stale cell, and ACE lands her in the first cell of the landblock, in id order, that holds the
    /// row's point, and in the row's cell when none does (WorldObject.AdjustDungeonCells, WorldObjects/WorldObject.cs:745-763; AdjustCell.GetCell, Physics/Util/AdjustCell.cs:39-45 @95ef426d). A dungeon with
    /// several entrances takes the one her way in ends at: an entry's, or an inner portal's into another part.
    /// </summary>
    private (ushort Landblock, LandblockCellSet All, RoomGraph Graph, uint Row, uint At, List<Lifestone.Client.Movement.Routes.PitJump> Jumps, DraftCells Cells, uint[] Past) Entrance(DungeonMap map, uint want)
    {
        var landblock = (ushort)(want >> 16);
        var all = LandblockCellSet.Load(_structures, new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF)));
        var graph = Host.GraphOf(landblock);
        uint StandsIn(uint rowCell, Vector3 point) => all.Ids.Where(id => all.Contains(all.GetCell(id)!, point)).Cast<uint?>().FirstOrDefault() ?? rowCell;

        var entrances = map.Entries.Concat(map.Inner).Select(e => (Row: e.Destination, Point: e.DestinationPoint)).Append((Row: map.Header.Arrival, Point: map.Header.ArrivalPoint))
            .Where(e => e.Row >> 16 == landblock).Distinct().Select(e => (e.Row, Stands: StandsIn(e.Row, e.Point))).ToArray();
        var (row, at) = entrances.First(e => e.Row == want || e.Stands == want);

        // The graph's pits: one with a flight it needs is a jump a profile names; one walked across (need 0, the floor belongs to another cell) has no profile field, so the cells only it reaches are left out and named.
        // A jump is kept only when both its sides are walked and the walk reaches cells by it that it reaches no other way.
        var found = graph.Jumps;
        var jumps = found.Where(j => j.NeedMetres > 0).ToList();
        IReadOnlyList<uint> Walkable(IReadOnlyList<Lifestone.Client.Movement.Routes.PitJump> with) => GroundDraft.Cells(all, at, RoomGraph.BuildingDoorwayLean, with).Walkable;
        for (var changed = true; changed;)
        {
            var reach = Walkable(jumps).ToHashSet();
            var drop = jumps.FirstOrDefault(j => !reach.Contains(j.A.Cell) || !reach.Contains(j.B.Cell)) ?? jumps.FirstOrDefault(j => Walkable([.. jumps.Where(o => o != j)]).Count == reach.Count);
            changed = drop is not null && jumps.Remove(drop);
        }

        var cells = GroundDraft.Cells(all, at, RoomGraph.BuildingDoorwayLean, jumps);
        var past = GroundDraft.Cells(all, at, RoomGraph.BuildingDoorwayLean, found).Walkable.Except(Walkable([.. found.Where(j => j.NeedMetres > 0)])).Order().ToArray();
        return (landblock, all, graph, row, at, jumps, cells, past);
    }

    /// <summary>The ranked spots of a dungeon-fit run's <c>level-N</c> folder for the map <paramref name="mapKey"/>, best first, or empty.</summary>
    public static IReadOnlyList<AutoSpot> SpotsOf(string fitFolder, string mapKey)
    {
        var path = Path.Combine(fitFolder, "spots", "best-spots.json");
        if (!File.Exists(path))
        {
            return [];
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var who = $"{doc.RootElement.GetProperty("character").GetString()} at level {doc.RootElement.GetProperty("level").GetInt32()}";
        foreach (var d in doc.RootElement.GetProperty("dungeons").EnumerateArray())
        {
            if (d.GetProperty("id").GetString() != mapKey)
            {
                continue;
            }

            return [.. d.GetProperty("spots").EnumerateArray().Select(s =>
            {
                var p = s.GetProperty("point");
                return new AutoSpot(
                    uint.Parse(s.GetProperty("cell").GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()),
                    s.GetProperty("xp_per_hour").GetDouble(),
                    $"tools/dungeon-fit.ps1 for {who} (its spots/best-spots.json, {mapKey}): {s.GetProperty("reason").GetString()}");
            })];
        }

        return [];
    }

    /// <summary>Her numbers by kind and her quests from a dungeon-fit run's <c>kills.json</c> (the folder above <c>level-N</c>).</summary>
    public static (IReadOnlyDictionary<uint, AutoKind> Kinds, IReadOnlySet<string> Quests, int Level) KillsOf(string fitFolder)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(fitFolder.TrimEnd('\\', '/'))!, "kills.json")));
        var bar = doc.RootElement.GetProperty("death_bar").GetDouble();
        var kinds = new Dictionary<uint, AutoKind>();
        foreach (var c in doc.RootElement.GetProperty("creatures").EnumerateArray())
        {
            var wcid = c.GetProperty("wcid").GetUInt32();
            double? alone = c.TryGetProperty("death", out var death) && death.ValueKind == JsonValueKind.Array && death.GetArrayLength() > 0 ? death[0].GetDouble() : null;
            kinds[wcid] = new AutoKind(wcid, alone, bar, c.TryGetProperty("spell", out var spell) ? spell.GetString() : null)
            {
                SecondsPerKill = c.TryGetProperty("seconds_per_kill", out var seconds) && seconds.ValueKind == JsonValueKind.Number ? seconds.GetDouble() : null,
            };
        }

        var quests = doc.RootElement.TryGetProperty("quests", out var q) && q.ValueKind == JsonValueKind.Array ? q.EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal) : [];
        return (kinds, quests, doc.RootElement.GetProperty("level").GetInt32());
    }

    /// <summary>
    /// Her sheet as the kit builder reads it: her current War Magic and her book from her sheet (<see cref="SheetOf(string)"/>), the SpellTable, and the server's seconds for one cast. Those are ACE's
    /// (<c>SpellFormula.GetCastTime</c> and the return to ready, as the simulator's <c>Strikes.CastSeconds</c> sums them): the windups and the cast gesture of <see cref="CastGesturePlanner"/> on the human motion table,
    /// then the link from the cast gesture back to Ready at speed 1.
    /// </summary>
    public AutoKitHer? KitHerOf(string fitFolder)
    {
        var path = SheetOf(fitFolder);
        if (!File.Exists(path))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var war = doc.RootElement.GetProperty("skills").EnumerateArray().First(s => s.GetProperty("name").GetString() == "WarMagic").GetProperty("current").GetUInt32();
        var book = doc.RootElement.GetProperty("spells").EnumerateArray().Select(s => s.GetUInt32()).ToHashSet();
        uint SkillOf(string name) => doc.RootElement.GetProperty("skills").EnumerateArray().FirstOrDefault(s => s.GetProperty("name").GetString() == name) is { ValueKind: JsonValueKind.Object } skill ? skill.GetProperty("current").GetUInt32() : 0;
        var skills = new Dictionary<DatReaderWriter.Enums.MagicSchool, uint>
        {
            [DatReaderWriter.Enums.MagicSchool.WarMagic] = war,
            [DatReaderWriter.Enums.MagicSchool.LifeMagic] = SkillOf("LifeMagic"),
            [DatReaderWriter.Enums.MagicSchool.CreatureEnchantment] = SkillOf("CreatureEnchantment"),
            [DatReaderWriter.Enums.MagicSchool.ItemEnchantment] = SkillOf("ItemEnchantment"),
        };
        var spells = SpellTableData.Load(dats.Dats).Spells;
        var components = SpellComponentTableData.Load(dats.Dats);
        var animations = new DatAnimationSource(dats.Dats);
        var human = animations.GetMotionTable(OfflineWalker.HumanMotionTableId)!;
        double? CastSeconds(SpellInfo spell)
        {
            var plan = CastGesturePlanner.Plan(spell, components, human, animations);
            var gesture = plan.Steps.First(s => s.Kind == CastStepKind.CastGesture).Motion;
            return plan.EffectTime + CastGesturePlanner.AceAnimationLength(human, animations, MotionCommands.Magic, MotionCommands.Ready, gesture);
        }

        return new AutoKitHer(war, book, spells, CastSeconds, $"{SheetLine(fitFolder)}, War Magic {war}, {book.Count} spells") { Skills = skills };
    }

    /// <summary>
    /// Her numbers by the rating (docs/rating.md, "The ground rating") on her sheet (<see cref="SheetOf(string)"/>), for the kinds <paramref name="map"/> places: the ranking's record, and each kind's row as the kit builder reads
    /// it. No simulator file is read.
    /// </summary>
    public (IReadOnlyDictionary<uint, AutoKind> Kinds, SpotHer Her) RatedOf(string fitFolder, DungeonMap map, int level)
    {
        var json = File.ReadAllText(SheetOf(fitFolder));
        var tables = Lifestone.Client.Session.Rating.HerTables.FromDats(dats.Dats, string.Empty);
        var sheet = Lifestone.Client.Session.Rating.HerSheetFile.FromJson(json, tables);
        var body = Lifestone.Client.Session.Rating.RatedBody.FromSheetJson(json) with { Level = level };
        var bar = Lifestone.Client.Session.Rating.GroundPickRule.DeathBar;
        var her = Lifestone.Client.Session.Rating.RatedSpotHer.Of(sheet, body, map.Slots.Select(s => s.Wcid), Lifestone.Client.Session.Vitals.CreatureAttackTimes.For(dats.Dats), Lifestone.Client.Session.Vitals.CreaturePaces.For(dats.Dats), tables, bar);
        var kinds = new Dictionary<uint, AutoKind>();
        foreach (var (wcid, kill) in her.Kills)
        {
            var best = Lifestone.Client.Session.Creatures.Bestiary.Find(wcid) is { } kind ? Lifestone.Client.Session.Rating.KindRating.Of(sheet, kind).Best : default;
            kinds[wcid] = new AutoKind(wcid, kill.Attackable && kill.Death.Count > 0 ? kill.Death[0] : null, bar, kill.SecondsPerKill is null ? null : best.Bolt.Name) { SecondsPerKill = kill.SecondsPerKill };
        }

        return (kinds, her);
    }

    /// <summary>Her numbers as the ranking reads them: the run's <c>kills.json</c> and <c>packs.json</c> (the folder above <c>level-N</c>), at the level of the folder.</summary>
    public static SpotHer HerOf(string fitFolder, int level)
    {
        var run = Path.GetDirectoryName(fitFolder.TrimEnd('\\', '/'))!;
        var her = SpotHer.FromJson(File.ReadAllText(Path.Combine(run, "kills.json"))) with { Level = level };
        var packs = Path.Combine(run, "packs.json");
        return File.Exists(packs) ? her with { PackDeaths = SpotHer.PacksFromJson(File.ReadAllText(packs)) } : her;
    }

    /// <summary>
    /// What a generated ground is keyed by, as dungeon-fit keys its cache (docs/dungeon-fit.md, "The cache"): the run's key (her sheet, the simulator's code, ACE's build, the world SQL, the death model), the maps' key,
    /// her level, a hash of the generator's own sources, and a hash of her sheet when it is not the run's own (<see cref="SheetVariable"/>).
    /// </summary>
    public static (string Character, IReadOnlyDictionary<string, string> Parts) KeyOf(string fitFolder, int level) => KeyOf(fitFolder, level, GivenSheet);

    /// <summary><see cref="KeyOf(string, int)"/> with the given sheet named (<see cref="SheetOf(string, string?)"/>).</summary>
    public static (string Character, IReadOnlyDictionary<string, string> Parts) KeyOf(string fitFolder, int level, string? given)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(fitFolder, "manifest.json")));
        var grounds = Path.Combine(RepositoryFiles.Root, "src", "Lifestone.Client", "Session", "Grounds");
        var code = GeneratedGrounds.Sha256(string.Concat(new[] { "AutoGround.cs", "AutoKit.cs", "GeneratedGrounds.cs", "GroundDraft.cs", "WayInCreatures.cs" }.Select(f => File.ReadAllText(Path.Combine(grounds, f)))));
        var parts = new Dictionary<string, string>
        {
            ["run_key"] = manifest.RootElement.GetProperty("run_key").GetString()!,
            ["maps"] = Path.GetFileName(manifest.RootElement.GetProperty("maps").GetString()!.TrimEnd('\\', '/')),
            ["level"] = level.ToString(CultureInfo.InvariantCulture),
            ["generator"] = code,
        };
        if (given is not null)
        {
            parts["sheet"] = GeneratedGrounds.Sha256(File.ReadAllText(given))[..12]; // a ground rated on another sheet than the run's is another ground
        }

        return (manifest.RootElement.GetProperty("character").GetString()!, parts);
    }

    /// <summary>The run's own map of the dungeon (the maps folder its <c>manifest.json</c> names): the one the ranking read, with the places a fight could be stood at and their packs. Null when it is not on disk.</summary>
    public static DungeonMap? RankedMapOf(string fitFolder, string mapKey)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(fitFolder, "manifest.json")));
        var path = Path.Combine(manifest.RootElement.GetProperty("maps").GetString()!, mapKey + ".json");
        if (!File.Exists(path))
        {
            return null;
        }

        using var stream = File.OpenRead(path);
        return DungeonMapJson.Read(stream);
    }

    /// <summary>
    /// The judge of a way in's walk through another dungeon (<see cref="AutoGround.WayIn"/>): the run's own map that holds both ends of the walk, read by the ranking's rules with her numbers (<see cref="SpotRanking.Crossing"/>).
    /// With no run, no numbers or no such map, the walk is allowed and said to be unjudged.
    /// </summary>
    /// <param name="fitFolder">The dungeon-fit run's <c>level-N</c> folder, or null.</param>
    /// <param name="her">Her numbers, or null.</param>
    /// <param name="ownMap">The key of the dungeon's own map: a walk judged on it is through the dungeon's own rooms (<see cref="AutoCrossing.Own"/>).</param>
    public static Func<AutoHop, AutoCrossing> CrossingJudge(string? fitFolder, SpotHer? her, string ownMap)
    {
        var maps = new Dictionary<ushort, IReadOnlyList<DungeonMap>>();
        Dictionary<ushort, List<string>>? parted = null;
        string? folder = null;
        if (fitFolder is not null)
        {
            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(fitFolder, "manifest.json")));
            folder = manifest.RootElement.GetProperty("maps").GetString();
        }

        static DungeonMap Read(string path)
        {
            using var stream = File.OpenRead(path);
            return DungeonMapJson.Read(stream);
        }

        // The maps holding a landblock: the ones whose arrival is in it, then the ones of several parts with a part in it (a dungeon reached through another's inner portal).
        IReadOnlyList<DungeonMap> MapsOf(ushort landblock)
        {
            if (maps.TryGetValue(landblock, out var known))
            {
                return known;
            }

            using var index = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder!, "index.json")));
            var keys = index.RootElement.EnumerateArray().Where(e => Convert.ToUInt16(e.GetProperty("landblock").GetString(), 16) == landblock).Select(e => e.GetProperty("id").GetString()!).ToList();
            if (parted is null)
            {
                parted = [];
                foreach (var e in index.RootElement.EnumerateArray().Where(e => e.GetProperty("parts").GetInt32() > 1))
                {
                    var key = e.GetProperty("id").GetString()!;
                    using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder!, key + ".json")));
                    foreach (var part in doc.RootElement.GetProperty("parts").EnumerateArray().Skip(1))
                    {
                        var lb = (ushort)part.GetProperty("landblock").GetInt32();
                        (parted.TryGetValue(lb, out var list) ? list : parted[lb] = []).Add(key);
                    }
                }
            }

            keys.AddRange(parted.TryGetValue(landblock, out var more) ? more : []);
            return maps[landblock] = [.. keys.Distinct().Select(k => Path.Combine(folder!, k + ".json")).Where(File.Exists).Select(Read)];
        }

        return hop =>
        {
            var landblock = (ushort)(hop.From >> 16);
            var plain = hop.Crossing ?? new AutoCrossing(landblock, null, hop.WalkMetres, false, string.Empty);
            if (folder is null || her is null)
            {
                return plain with { Why = "no dungeon-fit run was read, so there is no map and no fight numbers" };
            }

            var map = MapsOf(landblock).FirstOrDefault(m => m.Rooms.Any(r => r.Cell == hop.From) && m.Rooms.Any(r => r.Cell == hop.Portal.Cell));
            if (map is null)
            {
                return plain with { Why = $"no map of the run's maps folder holds both 0x{hop.From:X8} and the portal's room 0x{hop.Portal.Cell:X8}" };
            }

            var c = SpotRanking.Crossing(map, her, hop.From, hop.FromPoint, hop.Portal.Cell, hop.Portal.Point);
            var on = plain with { Dungeon = map.Header.Key, Own = plain.Own || map.Header.Key == ownMap };
            return c.Refused is { } why ? on with { Why = why, Refused = $"{why} (SpotRanking.Crossing on the map {map.Header.Key}, her kills.json and packs.json)" }
                : c.Metres >= 0 ? on with { Judged = c.Unread is null, Why = string.Create(CultureInfo.InvariantCulture, $"the map's walk is {c.Metres:0.#} m, and every pack where a way puts her on it is one she survives{(c.Unread is { } u ? $"; {u}" : string.Empty)}") }
                : on with { Why = c.Unread ?? "the map does not judge it" };
        };
    }

    /// <summary>The file that names the folder of the last ground generated for a landblock, so the walk proof finds it.</summary>
    public static string Pointer(ushort landblock) => Path.Combine(OutDir(), string.Create(CultureInfo.InvariantCulture, $"last-{landblock:x4}.txt"));

    /// <summary>Set to a folder: the generated grounds and the pointer files go there in place of <c>cache/auto-ground/</c> (<c>tools\auto-ground.ps1 -OutDir</c>).</summary>
    public const string OutVariable = "LIFESTONE_AUTO_GROUND_OUT";

    /// <summary>The folder the generated grounds go to: <c>cache/auto-ground/</c> of the main checkout (gitignored: they are derived from the dats), or <see cref="OutVariable"/>'s.</summary>
    public static string OutDir(params string[] parts)
    {
        var root = Environment.GetEnvironmentVariable(OutVariable) is { Length: > 0 } other ? other : Path.Combine(RepositoryFiles.MainCheckout, "cache", "auto-ground");
        var dir = Path.Combine([root, .. parts]);
        Directory.CreateDirectory(dir);
        return dir;
    }
}

/// <summary>
/// The reproduction check of <see cref="AutoGround"/> (docs/session.md section 217): each hand-finished dungeon profile is generated again from the dats and the pinned world SQL alone and compared section by section. A section
/// the formula derives must come out the same, or its difference must be one of <see cref="Explained"/>. The generated profiles and the diffs go to <c>cache/auto-ground/repro/</c> and are never committed. Exhaustive tier: it
/// reads the whole dump once and each landblock's town half; skipped without the dats or the SQL.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class AutoGroundReproductionTests(DatSetFixture dats, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    /// <summary>The sections the formula derives from the dungeon alone: each must match the hand profile or be explained.</summary>
    private static readonly string[] Derived = ["key", "name", "kind", "landblocks", "arrival", "walk", "storeys", "no_go", "targets", "level_band", "portal", "entry", "exit", "respawn", "tour", "outdoor", "jumps", "avoid_regions", "hold_spots", "plates", "galleries"];

    /// <summary>The character's sections, copied from a kit and not derived: reported, never compared.</summary>
    private static readonly string[] KitSections = [.. AutoGround.KitRequired, .. AutoGround.KitOptional];

    /// <summary>The ground-specific hand sections no rule derives yet (the note's list): reported as hand-only.</summary>
    private static readonly string[] NotDerived = ["approach", "hunt", "corpse_fetch"];

    public static TheoryData<string> Dungeons() => new(GroundCatalog.All.Where(g => g.Kind == GroundKind.Dungeon).Select(g => g.Key));

    [DatsGapTheory]
    [MemberData(nameof(Dungeons))]
    public void A_hand_profile_is_generated_again_and_every_difference_is_listed(string key)
    {
        if (sql.World is not { } world)
        {
            DynamicSkipException.Skip("the pinned world SQL zip is not on disk");
            return;
        }

        var ground = GroundCatalog.All.Single(g => g.Key == key);
        var host = new AutoGroundHost(dats, world);
        var map = host.MapOf(ground.Arrival.Cell);
        var inputs = host.Inputs(key, map, (ushort)(ground.Home.LifestoneCell >> 16), arrival: ground.Arrival.Cell); // the hand profile names which entrance its character uses
        if (Environment.GetEnvironmentVariable(AutoGroundRunTests.FitVariable) is { Length: > 0 } fit)
        {
            inputs = inputs with { Spots = AutoGroundHost.SpotsOf(Path.Combine(RepositoryFiles.MainCheckout, fit), map.Header.Key) };
        }

        var made = AutoGround.Generate(inputs);
        var hand = GroundCatalog.ResourceText(key + ".json")!;
        var diff = AutoGround.Diff(hand, made.Json);

        var dir = AutoGroundHost.OutDir("repro");
        File.WriteAllText(Path.Combine(dir, key + ".json"), made.Json);
        var report = new StringBuilder();
        report.Append(CultureInfo.InvariantCulture, $"{key}: map {map.Header.Key}, arrival 0x{map.Header.Arrival:X8}\n");
        foreach (var d in diff)
        {
            var group = Derived.Contains(d.Section) ? "derived" : KitSections.Contains(d.Section) ? "kit" : NotDerived.Contains(d.Section) ? "not-derived" : "other";
            report.Append(CultureInfo.InvariantCulture, $"{group}\t{d.Section}\t{d.Verdict}\t{d.Detail}\n");
        }

        foreach (var r in made.Refusals)
        {
            report.Append(CultureInfo.InvariantCulture, $"refusal\t{r}\n");
        }

        foreach (var n in made.Notes)
        {
            report.Append(CultureInfo.InvariantCulture, $"note\t{n}\n");
        }

        File.WriteAllText(Path.Combine(dir, key + ".diff.txt"), report.ToString());
        output.WriteLine(report.ToString());

        Assert.Contains(made.Refusals, r => r.StartsWith("TODO(auto-ground-kit)", StringComparison.Ordinal)); // no kit was given: the ground is refused by name
        Assert.All(diff.Where(d => Derived.Contains(d.Section) && d.Verdict != "same"), d =>
            Assert.True(Explained.TryGetValue(d.Section, out var e) && (e.Keys.Length == 0 || e.Keys.Contains(key)), $"{key}.{d.Section} differs and no rule of the note explains it: {d.Detail}"));
    }

    private const string DenA = "black-spawn-den-aluvian", DenS = "black-spawn-den-sho", Redoubt = "holtburg-redoubt";

    /// <summary>
    /// The differences docs/session.md section 217.3 explains, by section: the profiles that may differ there (none listed: any) and why. Every other derived section of every dungeon profile comes out the same.
    /// </summary>
    private static readonly Dictionary<string, (string[] Keys, string Why)> Explained = new()
    {
        ["name"] = ([DenA, DenS, "crater-caves", "tusker-temple-20-40", "tusker-temple-fort-tethana"], "the hand name tells two dungeons of one name apart or drops a word; the generated name is the entry portal's own"),
        ["arrival"] = (["crater-caves"], "the hand point is 0.005 m over the row's z"),
        ["hold_spots"] = ([], "a hand profile holds a spot only where the owner's ruling placed one (section 156), ranked by an earlier run; the generated one takes the ranking it is given"),
        ["targets"] = ([], "the hand files list fewer numbers by reference and add d_val, d_var, an opener and the kill-first and avoid roles by hand"),
        ["avoid_regions"] = ([DenA, DenS, "tusker-armory", "tusker-barracks"], "the dens' box is a pocket found live; the Armory's and the Barracks' boxes differ by the hand's rounding, under 5 cm"),
        ["entry"] = ([DenA], "the Aluvian den uses its measured tie point for the entry front"),
        ["exit"] = ([DenA], "the den's file predates the exit section"),
        ["portal"] = ([DenA], "the den's tie point was measured live"),
        ["galleries"] = ([Redoubt], "TODO(auto-ground-galleries)"),
        ["storeys"] = ([Redoubt], "TODO(auto-ground-galleries): the four walkway cells"),
        ["no_go"] = ([DenA, DenS, Redoubt], "the dens' keep-out cells are the hand's, for its character; the Redoubt's cut-off follows from its missing walkway"),
        ["tour"] = ([DenA, DenS, Redoubt, "tusker-food-storage"], "the tour follows the roles and the no-go set"),
        ["level_band"] = ([DenA, DenS, "tusker-food-storage"], "the band follows the hand's avoid roles"),
        ["jumps"] = (["tusker-abode", "tusker-holding"], "the hand need is 10.75 m, the runner's measured one 10.47 m"),
        ["plates"] = (["tusker-holding"], "the hand section also lists the two plates on the lower level's bridge 0x5B4801B0, which no walk reaches; the weenie, Setup and spells are the same"),
    };
}

/// <summary>
/// The generator's command (docs/session.md section 217): generates the ground of any dungeon for a character from the dats, the pinned world SQL and a dungeon-fit run, and writes it under <c>cache/auto-ground/</c> of the main
/// checkout. A tool, not a check: <c>Tier=Tool</c>, skipped without its variables.
/// <code>
/// $env:LIFESTONE_AUTO_GROUND = '0x545701C5,0xA9B4,tusker-armory'   # the arrival cell, the character's home landblock, the ground whose kit she carries
/// $env:LIFESTONE_AUTO_GROUND_FIT = 'cache/dungeon-fit/runs/&lt;name&gt;/&lt;key&gt;/level-&lt;N&gt;'   # a dungeon-fit run, below the main checkout
/// dotnet test tests/Lifestone.Client.Tests --disable-build-servers --filter "FullyQualifiedName~AutoGroundRunTests"
/// </code>
/// </summary>
public sealed class AutoGroundRunTests(DatSetFixture dats, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    public const string Variable = "LIFESTONE_AUTO_GROUND", FitVariable = "LIFESTONE_AUTO_GROUND_FIT";

    /// <summary>Set to anything: her numbers come from the rating on the run's <c>sheet.json</c>, and the run's <c>kills.json</c> and <c>packs.json</c> are not read (<c>tools\auto-ground.ps1 -Rating</c>).</summary>
    public const string RatingVariable = "LIFESTONE_AUTO_GROUND_RATING";

    /// <summary>The cache key's part that marks a ground whose way in was judged by its creatures (<see cref="AutoGroundHost.WayInCreaturesVariable"/>).</summary>
    private const string WayInCreaturesKey = "way_in_creatures";

    /// <summary>Primary Portal Tie, Secondary Portal Tie and Secondary Portal Recall (ACE.Entity/Enum/SpellId.cs PortalTie1 47, PortalTie2 2646, PortalTieRecall2 2647 @95ef426d).</summary>
    private const uint PrimaryPortalTieSpell = 47, SecondaryPortalTieSpell = 2646, SecondaryPortalRecallSpell = 2647;

    [AutoGroundFact]
    [Trait("Tier", "Tool")]
    public void Generate_the_ground_of_the_named_dungeon_into_cache()
    {
        var parts = Environment.GetEnvironmentVariable(Variable)!.Split(',', StringSplitOptions.TrimEntries);
        var arrival = Convert.ToUInt32(parts[0], 16);
        var home = Convert.ToUInt16(parts[1], 16);
        var kitGround = parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null;
        var fit = Environment.GetEnvironmentVariable(FitVariable) is { Length: > 0 } f ? Path.Combine(RepositoryFiles.MainCheckout, f) : null;
        var world = sql.World ?? throw new InvalidOperationException("the pinned world SQL zip is not on disk");

        var host = new AutoGroundHost(dats, world);
        var map = host.MapOf(arrival);
        var (level, quests) = (0, (IReadOnlySet<string>)new HashSet<string>());
        IReadOnlyDictionary<uint, AutoKind>? kinds = null;
        var rating = fit is not null && Environment.GetEnvironmentVariable(RatingVariable) is { Length: > 0 };
        SpotHer? ratedHer = null;
        if (fit is not null)
        {
            level = int.Parse(Path.GetFileName(fit.TrimEnd('\\', '/'))["level-".Length..], CultureInfo.InvariantCulture);
            if (rating)
            {
                (kinds, ratedHer) = host.RatedOf(fit, map, level); // the rating in place of kills.json and packs.json
                quests = ratedHer.Quests ?? quests;
            }
            else
            {
                (kinds, quests, _) = AutoGroundHost.KillsOf(fit);
            }
        }

        // The way in first: its last portal is the entry the draft's town half describes. The start is the home landblock's lifestone, which any draft of the dungeon with that home names.
        var lifestone = PinnedWorldSql.Draft(map.Header.Landblock, map.Header.Arrival, home).Town?.Lifestone?.Place
            ?? throw new InvalidOperationException($"no lifestone in the home landblock 0x{home:X4}, or no placed portal leads to 0x{map.Header.Arrival:X8}");
        var travel = TravelRoutes.Default;
        var refusedWalks = AutoGroundHost.RefusedWalks();
        var her = fit is null ? null : ratedHer ?? AutoGroundHost.HerOf(fit, level);
        // Off by default: the surface walks judged by the outdoor creatures near their routes, on her sheet, at the crossings' bar.
        var creatureWalks = new Dictionary<(uint From, uint To), WayInWalk>();
        var creaturesOn = Environment.GetEnvironmentVariable(AutoGroundHost.WayInCreaturesVariable) is { Length: > 0 };
        var creatures = !creaturesOn ? null
            : fit is null ? throw new InvalidOperationException($"{AutoGroundHost.WayInCreaturesVariable} rates the way in's creatures on her sheet: name a dungeon-fit run ({FitVariable})")
            : host.WayInCreaturesJudge(fit, her?.DeathBar ?? Lifestone.Client.Session.Rating.GroundPickRule.DeathBar, creatureWalks);
        // The ground's part: the one holding her best ranked spot, entered through the dungeon's own inner portal when it is not the arrival's.
        var spots = fit is null ? [] : AutoGroundHost.SpotsOf(fit, map.Header.Key);
        var part = host.PartOf(map, spots, arrival);
        var groundArrival = part?.Arrival ?? arrival;
        var key = part?.Key ?? "auto-" + map.Header.Key;
        var route = AutoGround.WayIn(world.Portals, lifestone.Cell, lifestone.Point, part?.Arrival ?? map.Header.Arrival, level, quests, travel.Edges.Select(e => e.Guid).ToHashSet(), travel, host.IsBuildingCell, refusedWalks.Select(w => (w.From, w.To)).ToHashSet(),
            AutoGroundHost.CrossingJudge(fit, her, map.Header.Key), host.ReachesOutside, host.LandRefuses, creatures);
        var inputs = host.Inputs(key, map, home, route.Entry?.Guid, groundArrival) with
        {
            CellsOf = host.CellsOf,
            TileOf = host.TileOf,
            Kinds = kinds,
            Spots = spots,
            PartWhy = part?.Why,
            Her = her,
            Rated = rating,
            KitHer = fit is null ? null : host.KitHerOf(fit),
            ReachedThrough = route.Crossings,
        };
        if (fit is not null && AutoGroundHost.RankedMapOf(fit, map.Header.Key) is { } ranked)
        {
            inputs = inputs with { Map = ranked }; // the packs are judged on the map the ranking read
        }

        if (kitGround is not null)
        {
            var kitJson = JsonNode.Parse(GroundCatalog.ResourceText(kitGround + ".json")!)!.AsObject();
            var kit = new JsonObject();
            foreach (var section in AutoGround.KitRequired.Concat(AutoGround.KitOptional).Where(kitJson.ContainsKey))
            {
                kit[section] = kitJson[section]!.DeepClone();
            }

            inputs = inputs with { Kit = kit, KitSource = $"the sections of {kitGround}.json, the ground she hunts now" };
        }

        var made = AutoGround.Generate(inputs);

        // The folder: <character>/<cache key>/<ground key> under cache/auto-ground, the middle one being what --autopilot-grounds-dir names. With no dungeon-fit run there is no key, and the ground goes to "unkeyed".
        var (character, keyParts) = fit is null ? ("unkeyed", new Dictionary<string, string>()) : AutoGroundHost.KeyOf(fit, level);
        if (creaturesOn)
        {
            keyParts = new Dictionary<string, string>(keyParts) { [WayInCreaturesKey] = "judged" }; // a ground whose way in was judged by its creatures is another ground
        }

        var cacheKey = fit is null ? "unkeyed" : AutoGround.CacheKey(keyParts);
        var dir = AutoGroundHost.OutDir(character, cacheKey, key);
        var refusals = made.Refusals.ToList();
        var exit = JsonNode.Parse(made.Json)!["exit"];
        var spells = fit is null ? (IReadOnlySet<uint>)new HashSet<uint>() : AutoGroundHost.SpellsOf(fit);
        var notes = made.Notes.ToList();
        if (fit is not null)
        {
            notes.Add($"{AutoGroundHost.SheetLine(fit)}: every rating of this ground read it (her targets under -Rating, the kit, the plates, the way in's creatures)");
        }

        var overlay = AutoGround.TravelOverlay(key, route, travel, exit?["destination"] is { } lands ? Convert.ToUInt32(lands.GetValue<string>(), 16) : null, level, refusals, spells.Contains(RecallHome.LifestoneRecallSpell), notes, host.CellsOf);
        notes.AddRange(AutoGround.WayInNotes(route));
        if (route.Entry is not null)
        {
            // ACE keeps two portal ties, LinkedPortalOneDID and LinkedPortalTwoDID, set by Primary and Secondary Portal Tie (WorldObject_Magic.cs HandleCastSpell_PortalLink @95ef426d); the journeys keep the primary alone (JourneyFacts.SetPrimaryPortalTie).
            string Has(uint spell, string name) => $"{name} ({spell}) {(spells.Contains(spell) ? "in her book" : "not in her book")}";
            notes.Add($"her ties, from her sheet: {Has(PrimaryPortalTieSpell, "Primary Portal Tie")}, {Has(RecallHome.PrimaryPortalRecallSpell, "Primary Portal Recall")}, {Has(SecondaryPortalTieSpell, "Secondary Portal Tie")}, {Has(SecondaryPortalRecallSpell, "Secondary Portal Recall")}. ACE holds two portal ties at once (LinkedPortalOneDID, LinkedPortalTwoDID: HandleCastSpell_PortalLink); the journeys use the primary alone, so one ground is tied at a time");
        }

        File.WriteAllText(Path.Combine(dir, key + ".json"), made.Json);
        File.WriteAllText(Path.Combine(dir, key + ".travel.json"), overlay.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        File.WriteAllText(Path.Combine(dir, key + ".proof.json"), GeneratedGrounds.ProofJson(key, made.Json, refusals, null, null, keyParts, [], AutoGroundHost.MadeBy));
        File.WriteAllText(Path.Combine(dir, key + ".cuts.json"), GeneratedGrounds.CutsJson(key, made.Cuts));
        if (fit is not null)
        {
            // What the way in, the spot and the way out would cost her at levels 60, 80 and 100: a figure to show with the route, never a gate.
            File.WriteAllText(Path.Combine(dir, key + AutoGroundOdds.Extension), AutoGroundOdds.Build(() => new AutoGroundHost(dats, world), character, key, map.Header.Key, route, inputs, JsonNode.Parse(made.Json)!, notes, AutoGroundHost.SheetLine(fit))
                .ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
        var creaturesFile = Path.Combine(dir, key + AutoGroundWalkTests.CreaturesExtension);
        if (creaturesOn)
        {
            // The closed discs of the chosen chain's walks the search kept clear of, which the body plans round and the walk proof reports its path against. A walk the chain takes as a risk has no wall: it goes through.
            var taken = route.Risks.Select(r => (r.FromPortal, r.ToPortal)).ToHashSet();
            File.WriteAllText(creaturesFile, WayInCreatures.ClosedJson(route.Hops.Where(h => !taken.Contains((h.FromPortal, h.Portal.Guid))).SelectMany(h => creatureWalks.TryGetValue((h.FromPortal, h.Portal.Guid), out var w) ? w.Closed : []), her?.DeathBar ?? Lifestone.Client.Session.Rating.GroundPickRule.DeathBar));
            File.WriteAllLines(Path.Combine(dir, key + ".searches.txt"), host.SearchLines);
        }
        else if (File.Exists(creaturesFile))
        {
            File.Delete(creaturesFile);
        }

        File.WriteAllText(AutoGroundHost.Pointer(map.Header.Landblock), dir);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{key}: {map.Header.Name}, arrival 0x{map.Header.Arrival:X8}; for level {level}; quests {string.Join(", ", quests.Order(StringComparer.Ordinal))}\n");
        text.Append(CultureInfo.InvariantCulture, $"storeys {inputs.Cells.Storeys.Count}, walkable cells {inputs.Cells.Walkable.Count}, generators {inputs.World.Generators.Count}, slots {inputs.World.Slots.Count}, jumps {inputs.Jumps.Count}\n");
        text.Append("way in from the home lifestone:\n");
        foreach (var h in route.Hops)
        {
            text.Append(CultureInfo.InvariantCulture, $"  from 0x{h.From:X8} walk {h.WalkMetres:0.#} m (straight) to 0x{h.Portal.Guid:X8} '{h.Portal.Name}' (wcid {h.Portal.Wcid}) in 0x{h.Portal.Cell:X8} at ({h.Portal.Point.X:0.###}, {h.Portal.Point.Y:0.###}, {h.Portal.Point.Z:0.###}); level {h.Portal.MinLevel?.ToString(CultureInfo.InvariantCulture) ?? "-"} to {h.Portal.MaxLevel?.ToString(CultureInfo.InvariantCulture) ?? "-"}, quest {h.Portal.Quest ?? "none"}; it puts her in 0x{h.Portal.Destination:X8} at ({h.Portal.DestinationPoint.X:0.###}, {h.Portal.DestinationPoint.Y:0.###}, {h.Portal.DestinationPoint.Z:0.###}){(h.Crossing is { } c ? $"; the walk crosses {(c.Own ? "the dungeon's own rooms, entered by another of its portals" : "another dungeon")}, landblock 0x{c.Landblock:X4}, {(c.Judged ? "judged" : "not judged")}: {c.Why}" : string.Empty)}\n");
            if (creatureWalks.TryGetValue((h.FromPortal, h.Portal.Guid), out var judged))
            {
                foreach (var line in judged.Lines)
                {
                    text.Append(CultureInfo.InvariantCulture, $"    creatures: {line}\n");
                }
            }
        }

        foreach (var r in route.Taken)
        {
            var legs = r.Run is { } run
                ? $"{string.Concat(r.Steps.Select(s => string.Create(CultureInfo.InvariantCulture, $"walk {s.WalkMetres:0.#} m to '{s.Edge.Key}', ")))}run {run.Metres.ToString("0.#", CultureInfo.InvariantCulture)} m (straight){(run.Via is { } via ? $" by {via.Points.Count} via point(s) under level {via.BelowLevel}" : string.Empty)} to 0x{run.EntryGuid:X8} '{run.EntryName}' (wcid {run.EntryWcid})"
                : "no travel leg: the recall to a tie on the entry portal";
            text.Append(CultureInfo.InvariantCulture, $"  taken from route '{r.Key}' of the ground '{route.TakenFrom}' in {TravelRoutes.FileName}, from {r.Start}: {legs}\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"  {route.Refusal ?? (route.Taken.Count > 0 ? $"no chain within {AutoGround.WayInWalkCapMetres:0} m between portals; the travel file's own route(s) to the entry portal 0x{route.Entry!.Guid:X8} taken" : route.Long ? $"no chain within {AutoGround.WayInWalkCapMetres:0} m between portals; the chain of the fewest metres within {AutoGround.WayInRunCapMetres:0} m between portals found" : "found")}; entries shut to her:{(route.Shut.Count == 0 ? "none" : string.Join("; ", route.Shut))}\n");
        foreach (var w in refusedWalks)
        {
            text.Append(CultureInfo.InvariantCulture, $"  a chain tried before this one was refused by the walk proof: the walk from 0x{w.From:X8} to 0x{w.To:X8} ({w.Why})\n");
        }


        text.Append("way out:\n");
        foreach (var e in map.Exits)
        {
            text.Append(CultureInfo.InvariantCulture, $"  exit 0x{e.Guid:X8} '{e.Name}' (wcid {e.Wcid}) in 0x{e.Cell:X8} to 0x{e.Destination:X8}\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"folder {Path.GetRelativePath(RepositoryFiles.MainCheckout, dir).Replace('\\', '/')} (cache key {cacheKey}: {string.Join(", ", keyParts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key} {(p.Value.Length > 12 ? p.Value[..12] : p.Value)}"))})\n");
        foreach (var r in refusals)
        {
            text.Append(CultureInfo.InvariantCulture, $"refusal\t{r}\n");
        }

        foreach (var n in notes)
        {
            text.Append(CultureInfo.InvariantCulture, $"note\t{n}\n");
        }

        // The catalog's own loader is the check that the file is a profile; a refused ground says why.
        try
        {
            var loaded = GroundCatalog.Parse(key + ".json", made.Json);
            text.Append(CultureInfo.InvariantCulture, $"the catalog loads it: {loaded.Targets.Count(t => t.Role == GroundRole.Target)} target kind(s), {loaded.Tour.Count} tour cells, {loaded.HoldSpots.Count} hold spot(s)\n");
        }
        catch (GroundProfileException e)
        {
            text.Append(CultureInfo.InvariantCulture, $"the catalog refuses it: {e.Message}\n");
        }

        File.WriteAllText(Path.Combine(dir, key + ".txt"), text.ToString());
        output.WriteLine(text.ToString());
    }
}

/// <summary>
/// The walk proof of a generated ground, on the dats alone (docs/session.md section 217.4): a body (the hand profiles' Run 230) runs from the arrival to the hold spot's room and back, then the tour's legs in order, over the
/// profile's own room graph. A leg the collision refuses names the cell where the body stopped: that cell is closed (added to the no-go set, out of the tour) and the whole walk is run again, at most
/// <see cref="RoundsAtMost"/> times. When every leg arrives, the profile with its closed cells replaces the one <see cref="AutoGroundRunTests"/> wrote under <c>cache/auto-ground/</c>, and <c>&lt;key&gt;.walk.txt</c> beside it holds
/// every leg. A tool: <c>Tier=Tool</c>, skipped without the command's variable.
/// </summary>
public sealed class AutoGroundWalkTests(DatSetFixture dats, MapWorldFixture sql, ITestOutputHelper output) : IClassFixture<DatSetFixture>, IClassFixture<MapWorldFixture>
{
    private const int RunSkill = 230, RoundsAtMost = 5;

    private const double Fps = 60.0, LegSecondsAtMost = 240;

    /// <summary>The key <see cref="AutoGround.TravelOverlay"/> gives a searched chain's route.</summary>
    private const string GeneratedRouteKey = "auto-way-in";

    /// <summary>Set to <c>priced</c>: the dungeon's walk prices each plate on her sheet and may walk over a cheap one, as <c>--plate-crossing=priced</c> does live (<c>tools\auto-ground.ps1 -PlateCrossing priced</c>).</summary>
    public const string PlateCrossingVariable = "LIFESTONE_AUTO_GROUND_PLATE_CROSSING";

    /// <summary>The priced plates the dungeon's walk crossed, by name (<see cref="NavRunner.PricedCrossings"/>), for the proof.</summary>
    private readonly HashSet<string> _crossed = new(StringComparer.Ordinal);

    /// <summary>The plates whose wall alone stops the walk back from the hold spot to the arrival, by name, for the proof (<see cref="LeaveByRecall"/>).</summary>
    private readonly HashSet<string> _recallOnly = new(StringComparer.Ordinal);

    /// <summary>Each plate's price on her (<see cref="PricePlates"/>), by name; empty without the crossing.</summary>
    private readonly Dictionary<string, PlateCrossingVerdict> _prices = new(StringComparer.Ordinal);

    private PlateCrossingHer? _crossingHer;

    /// <summary>The file beside a ground that holds the closed discs of its way in's creatures (<see cref="WayInCreatures.ClosedJson"/>); written only with <see cref="AutoGroundHost.WayInCreaturesVariable"/>.</summary>
    public const string CreaturesExtension = ".creatures.json";

    /// <summary>The closed discs the way in's walks keep out of (<see cref="CreaturesExtension"/>); empty when the ground has none.</summary>
    private IReadOnlyList<WayInClosed> _closed = [];

    /// <summary>The closed discs of the ground whose profile is <paramref name="file"/>, or none when no <see cref="CreaturesExtension"/> stands beside it.</summary>
    private static IReadOnlyList<WayInClosed> ClosedOf(string file) => Path.ChangeExtension(file, null) + CreaturesExtension is var path && File.Exists(path) ? WayInCreatures.ReadClosed(File.ReadAllText(path)) : [];

    /// <summary>What a way's walk line says stands in the walk's world.</summary>
    private const string WorldNote = "the server's placed objects stand in the walk's world, its doors worked as ACE works them; no creature does, and nothing a generator spawns (TODO(auto-ground-way-in-spawned))";

    /// <summary>The server's placed objects of a landblock that stand in a way's walks (<see cref="MapWorld.Placed"/>); without the pinned world SQL a walk fails by name.</summary>
    private Func<ushort, IReadOnlyList<PlacedObject>> Placed =>
        (sql.World ?? throw new InvalidOperationException($"the way's walks stand the server's placed objects, read from the pinned world SQL, which is not on disk ({Mage.RequiresPinnedWorldSqlFactAttribute.ZipRelativePath})")).Placed;

    [AutoGroundFact]
    [Trait("Tier", "Tool")]
    public void A_body_runs_the_generated_ground_s_walk_to_its_spot_and_round_its_tour()
    {
        var arrival = Convert.ToUInt32(Environment.GetEnvironmentVariable(AutoGroundRunTests.Variable)!.Split(',')[0].Trim(), 16);
        var pointer = AutoGroundHost.Pointer((ushort)(arrival >> 16));
        var folder = File.Exists(pointer) ? File.ReadAllText(pointer).Trim() : throw new InvalidOperationException($"no generated ground of landblock 0x{arrival >> 16:X4} under cache/auto-ground: run AutoGroundRunTests first");
        var file = Path.Combine(folder, Path.GetFileName(folder) + ".json");
        var profileText = File.ReadAllText(file);
        var profile = JsonNode.Parse(profileText)!.AsObject();
        var closed = new List<string>();
        var lines = new List<string>();
        var failed = 0;
        for (var round = 1; round <= RoundsAtMost; round++)
        {
            (failed, var refusedIn) = Walk(GroundCatalog.Parse(Path.GetFileName(file), profile.ToJsonString()), lines);
            var fresh = refusedIn.Except(closed).Order(StringComparer.Ordinal).ToArray();
            if (failed == 0 || fresh.Length == 0)
            {
                break;
            }

            // The one recovery: the cell where the collision stopped the body is closed, and the walk is proved again from the start.
            lines.Add($"round {round}: {failed} leg(s) not arrived; the collision stopped the body in {string.Join(", ", fresh)}: closed, and the walk is run again");
            closed.AddRange(fresh);
            foreach (var cell in fresh)
            {
                profile["no_go"]!.AsArray().Add(cell);
                foreach (var stop in profile["tour"]!.AsArray().Where(c => c!.GetValue<string>() == cell).ToArray())
                {
                    profile["tour"]!.AsArray().Remove(stop);
                }
            }
        }

        if (closed.Count > 0 && failed == 0)
        {
            profile["sources"]!["no_go"] = profile["sources"]!["no_go"]!.GetValue<string>() + $"; closed by the walk proof (AutoGroundWalkTests: a body on the dats' collision is stopped there on a way the room graph plans, TODO(maps-way-physics)): {string.Join(", ", closed)}";
            profile["sources"]!["tour"] = profile["sources"]!["tour"]!.GetValue<string>().Replace("no leg is walked by a body until the ground's own layout test runs (TODO(auto-ground-body-run))", $"every leg is run by a body on the dats (AutoGroundWalkTests, Run {RunSkill}; the legs in the .walk.txt beside the profile)", StringComparison.Ordinal);
            profileText = profile.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
            File.WriteAllText(file, profileText);
        }

        // The way in, leg by leg, and then the proof: what the generation refused, and whether each walk arrived.
        var key = Path.GetFileNameWithoutExtension(file);
        var proofPath = Path.ChangeExtension(file, ".proof.json");
        var before = JsonNode.Parse(File.ReadAllText(proofPath))!;
        var standing = before["refusals"]!.AsArray().Select(r => r!.GetValue<string>()).Where(r => !r.StartsWith("TODO(auto-ground-body-run)", StringComparison.Ordinal) && !r.StartsWith("TODO(auto-ground-way-in-walk)", StringComparison.Ordinal) && !r.StartsWith(PlateCrossingRefusal, StringComparison.Ordinal))
            .Concat(failed == 0 ? [] : lines.Where(l => l.StartsWith(PlateCrossingRefusal, StringComparison.Ordinal)).Distinct());
        var parts = before["cache_key"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<string>());
        var level = parts.TryGetValue("level", out var keyed) ? int.Parse(keyed, CultureInfo.InvariantCulture) : 0;
        AutoGroundHost.MarkLand(parts, lines);
        _closed = ClosedOf(file);
        if (_closed.Count > 0)
        {
            lines.Add($"way in: the body plans round {_closed.Count} closed disc(s) of the creatures near the way in, each a wall of its radius and {WalkAwareness.WallMarginMetres} m as the generator's search plans (WayInWalls), and its path is judged against the discs themselves ({Path.GetFileName(Path.ChangeExtension(file, null) + CreaturesExtension)}, WayInCreatures)");
        }

        var travel = File.ReadAllText(Path.ChangeExtension(file, ".travel.json"));
        var wayIn = failed == 0 ? WayInWalks(key, GroundCatalog.Parse(key + ".json", profileText), travel, level, lines) : (bool?)null;
        File.WriteAllText(proofPath, GeneratedGrounds.ProofJson(key, profileText, standing, failed == 0, wayIn, parts, lines.Where(l => !l.StartsWith("tour leg", StringComparison.Ordinal) || !l.Contains(" Arrived ", StringComparison.Ordinal)), AutoGroundHost.MadeBy, _crossed, _recallOnly, travelJson: travel));

        File.WriteAllLines(Path.ChangeExtension(file, ".walk.txt"), lines);
        foreach (var line in lines.Where(l => !l.StartsWith("tour leg", StringComparison.Ordinal) || !l.Contains(" Arrived ", StringComparison.Ordinal)))
        {
            output.WriteLine(line.Length <= 700 ? line : line[..700]);
        }

        var usable = GeneratedGrounds.Check(key, File.ReadAllText(file), File.ReadAllText(proofPath), AutoGroundHost.Land?.TileVersion, out _);
        output.WriteLine(usable is null ? $"{key}: the proof stands; a run may hunt it" : $"{key}: refused: {usable}");
        Assert.Equal(0, failed);
    }

    /// <summary>
    /// The way in's walks on the dats, by the journeys' own planner (<see cref="JourneyLegPlanner"/>) on the offline walk rig: from the start's lifestone to each portal of the route in turn, each leg starting where the
    /// portal before it puts her, and the last to the entry portal. Every route of the ground with a run is walked: a route that starts at the file's start from the lifestone, another from where the file's first edge into its start
    /// puts her. An edge's walk in and walk out are legs, and a run's via points are when <paramref name="level"/> is under their level, as the hop and the rung change walk them. A route with no leg (the recall to a tie) has nothing to walk and proves nothing. The server's placed objects stand in
    /// the rig's world (<see cref="OfflineWalkRequest.Placed"/>): a leg that crosses a door Uses it, or works its lever, as the live walk does, or fails by name. No creature stands there, and nothing a
    /// generator spawns (<c>TODO(auto-ground-way-in-spawned)</c>). True when every leg of every route arrived and one route at least was walked.
    /// </summary>
    private bool WayInWalks(string key, HuntingGround ground, string overlayJson, int level, List<string> lines, int skip = 0, ILogSink? log = null)
    {
        if (GeneratedGrounds.MergeTravel(TravelRoutes.ResourceText()!, key, overlayJson, out var merged) is { } why)
        {
            lines.Add($"way in: not walked: {why}");
            return false;
        }

        var travel = TravelRoutes.Parse(TravelRoutes.FileName, merged!);
        var geometry = new PhysicsGeometryLibrary(dats.Dats);
        var rig = new OfflineWalkRig(dats.Dats, geometry, new DatAnimationSource(dats.Dats), new LandblockCollisionBuilder(dats.Dats, geometry).Build, log ?? NullLogSink.Instance);
        var (ok, walked) = (true, 0);
        foreach (var route in travel.RoutesFor(key))
        {
            if (route.Run is not { } run)
            {
                lines.Add($"way in: route '{route.Key}': no leg to walk (the recall to a tie); it proves nothing");
                continue;
            }

            // A leg: its goal, where it puts her (null: where the body stops), and the file's own way for a walk the planner has none for (null: the planner's).
            var goals = new List<WalkGoal>();
            void Points(string what, IReadOnlyList<TravelVia> points) => AddPoints(goals, what, points);
            CellFrame at;
            if (route.Start == travel.StartPlace)
            {
                at = new CellFrame(OutdoorCellOf(travel.StartLifestone.Cell, ground.Home.LifestonePoint), new AcFrame(ground.Home.LifestonePoint, Quaternion.Identity));
            }
            else if (travel.Edges.FirstOrDefault(e => e.To == route.Start) is { } into)
            {
                at = new CellFrame(into.DestCell, new AcFrame(into.DestOrigin, Quaternion.Identity));
                Points($"'{into.Key}' walk-out point", into.WalkOut ?? []);
            }
            else
            {
                lines.Add($"way in: route '{route.Key}': not walked: no edge of the travel file drops in its start '{route.Start}', so the walk has no point to begin at");
                ok = false;
                continue;
            }

            // An edge's walk in and walk out are the hop's own (PortalHopLeg): the door's front by the planner, the rest of the walk in as the file's way, then the hop; after the drop, each point of the walk out in turn.
            foreach (var edge in route.Steps.Select(s => s.Edge))
            {
                AddEdge(goals, edge, travel);
            }

            if (run.Via is { } via && level < via.BelowLevel)
            {
                Points("via point", via.Points);
            }

            // The rung change's last legs (RungRoute.Out): the run to the profile's entry front, then the entry's hop (RungRoute.EntryPortal), which starts within reach of it.
            var entryPortal = new RungPortal("entry:" + key, run.EntryName, run.EntryWcid, run.EntryGuid, run.EntryCell, run.EntryOrigin, 0, null, null, [], run.EntryFacing?.Forward);
            if (ground.Entry is { } entry && entry.Guid == run.EntryGuid)
            {
                goals.Add(new WalkGoal($"'{run.EntryName}' entry front", entry.FrontCell, entry.Front, null, null, 0u) { TakenBy = entryPortal });
            }

            goals.Add(new WalkGoal(run.EntryName, run.EntryCell, run.EntryOrigin, null, null, run.EntryGuid) { Hop = entryPortal });
            if (skip > 0)
            {
                // The legs before are taken as walked: the walk begins where the last of them puts her.
                at = goals[skip - 1].Lands ?? throw new InvalidOperationException($"leg {skip} ('{goals[skip - 1].Name}') puts her nowhere by itself, so no walk can begin after it");
                goals.RemoveRange(0, skip);
            }

            var refuses = route.Key == GeneratedRouteKey && route.Start == travel.StartPlace;
            var (arrivedAll, legs, wallSeconds) = WalkGoals(rig, at, goals, $"route '{route.Key}'", lines, refuses);

            walked++;
            ok &= arrivedAll;
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"way in: route '{route.Key}' from {route.Start}: {legs} of {goals.Count} leg(s) walked in {wallSeconds:0.0} s of the machine's time, {(arrivedAll ? "every leg arrived" : "the last did not arrive and the rest were not walked")}, Run {RunSkill}; {WorldNote}"));
            if (DungeonSplit.IsRoom(run.EntryCell))
            {
                // What the entry portal stands in: the rooms joined to its cell, by the height of their floors.
                var landblock = (ushort)(run.EntryCell >> 16);
                var rooms = GroundDraft.Cells(LandblockCellSet.Load(new CellStructureLibrary(dats.Dats), new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF))), run.EntryCell, RoomGraph.BuildingDoorwayLean);
                lines.Add($"way in: the entry portal stands indoors, in a building of {rooms.Walkable.Count} room(s) joined to 0x{run.EntryCell:X8}: {string.Join(", ", rooms.Storeys.Select(s => $"{s.Cells.Count} at {s.Name}"))}");
            }
        }

        if (walked == 0)
        {
            lines.Add("way in: no route with a leg was walked");
        }

        return ok && walked > 0;
    }

    /// <summary>
    /// One portal as the live hop walks it (<c>TravelLeg.HopThrough</c>, PortalHopLeg.cs). From beyond <c>HopNearMetres</c> (8 m, or another landblock), a walk to the portal's front point (<see cref="TravelLeg.HopFront"/>; an indoor point
    /// moved into the room that holds it, <see cref="TravelLeg.FrontRoomIn"/>) keeping off every portal, this one as its own (<see cref="TravelLeg.FrontWalkKeep"/>), with the hop's one recovery to the other side when that walk fails
    /// (<c>front-wall</c> from the facing side, <c>front-own-portal</c> from the approach side taken for <c>facing-past-portal</c>). Then the seek: the portal as an object goal within its use range (<see cref="DenTravelStation.PortalRangeMetres"/>),
    /// keeping off the others (<see cref="RungPortal.KeepOffTheOthers"/>), and ended by the portal's touch as ACE takes her on it. No leg of the live hop goes to the portal's own origin, so a portal whose node the tile blocks (a building, a static) is reached by its range. The server's walk-to-use
    /// (the hop's hand-over) is not in the rig: her own steering walks to the range.
    /// </summary>
    /// <param name="portal">The hop's portal.</param>
    /// <param name="name">Its name, for the lines.</param>
    /// <param name="here">Where the body stands now.</param>
    /// <param name="leg">Walks one leg: its name, cell, point, goal, authored way, kept portals and the portal whose touch takes her.</param>
    /// <param name="arrived">Whether the last leg arrived.</param>
    private void HopWalks(RungPortal portal, string name, Func<CellFrame> here, Action<string, uint, Vector3, NavGoal, IReadOnlyList<CellFrame>?, PortalKeepOff?, NavPoint?> leg, Func<bool> arrived)
    {
        var portalCell = TravelLeg.CellAt(portal.Cell, portal.Origin);
        var from = here();
        if (!TravelLeg.NearPortal(from, portalCell, portal.Origin))
        {
            var others = portal.KeepOffTheOthers();
            var own = portal.KeepOffForFront();
            void Front(uint c, Vector3 f, string b, string w) =>
                leg($"'{name}' front ({b}{w})", c, f, NavGoal.ToPoint(new NavPoint(c & 0xFFFF0000u, f), LandDefs.IsEnvCell(c) ? c : null), null, TravelLeg.FrontWalkKeep(b, others, own), null);

            var (cell, front, basis, why) = TravelLeg.HopFront(portal, portalCell, from, own, FrontStands);
            (cell, front) = FrontRoom(cell, front, portal.Origin);
            Front(cell, front, basis, why);
            if (!arrived() && (basis == TravelLeg.FrontBasisFacing || (basis == TravelLeg.FrontBasisApproach && why.Length > 0)))
            {
                // The hop's one recovery: the other side of the portal, from where the body stands now.
                var side = basis == TravelLeg.FrontBasisFacing ? portal with { Facing = null } : portal;
                var (c2, f2, b2) = TravelLeg.FrontOf(side, portalCell, here());
                (c2, f2) = FrontRoom(c2, f2, portal.Origin);
                Front(c2, f2, b2, basis == TravelLeg.FrontBasisFacing ? " recovery=front-wall" : " recovery=front-own-portal");
            }

            if (!arrived())
            {
                return;
            }
        }

        leg(string.Create(CultureInfo.InvariantCulture, $"'{name}' seek within {DenTravelStation.PortalRangeMetres:0.#} m"), portalCell, portal.Origin,
            NavGoal.ToObject(portal.Guid, new NavPoint(portalCell & 0xFFFF0000u, portal.Origin), (float)DenTravelStation.PortalRangeMetres, needSight: false, LandDefs.IsEnvCell(portalCell) ? portalCell : null), null, portal.KeepOffTheOthers(), new NavPoint(portalCell & 0xFFFF0000u, portal.Origin));
    }

    /// <summary>The hop's own test of a turned front (<c>TravelLeg.FrontStands</c>): any point outdoors; indoors, a room holds it unmoved.</summary>
    private bool FrontStands(uint cell, Vector3 at) => LandDefs.IsOutdoorCell(cell) || TravelLeg.FrontRoomIn(CellsOf(cell), cell, at) is { Moved: 0f };

    /// <summary>The hop's own move of an indoor front into the room that holds it (<c>TravelLeg.FrontRoom</c>); a point no room holds is kept, as the hop keeps it.</summary>
    private (uint Cell, Vector3 At) FrontRoom(uint cell, Vector3 at, Vector3 portal) =>
        LandDefs.IsOutdoorCell(cell) || TravelLeg.FrontRoomIn(CellsOf(cell), cell, at, portal) is not { } room ? (cell, at) : (room.Cell, room.At);

    private readonly Dictionary<uint, LandblockCellSet> _frontCells = [];

    private LandblockCellSet CellsOf(uint cell)
    {
        if (!_frontCells.TryGetValue(cell >> 16, out var cells))
        {
            _frontCells[cell >> 16] = cells = LandblockCellSet.Load(new CellStructureLibrary(dats.Dats), LandblockCoord.FromId(cell));
        }

        return cells;
    }

    private static uint OutdoorCellOf(uint cell, Vector3 point) => GroundDraft.OutdoorCell(cell, point);

    /// <summary>A leg of a way's walk: its goal, where it puts her (null: where the body stops), the file's own way for a walk the planner has none for (null: the planner's), the portal it ends at (0: none), and whether a walk inside one dungeon goes by its rooms (a place's goal).</summary>
    private sealed record WalkGoal(string Name, uint Cell, Vector3 Point, CellFrame? Lands, IReadOnlyList<CellFrame>? Way, uint Portal, bool Rooms = false)
    {
        /// <summary>The portal the leg walks to and seeks as the live hop does (<see cref="HopWalks"/>); null: a walk to the point.</summary>
        public RungPortal? Hop { get; init; }

        /// <summary>The portal whose touch takes her on the walk to the point, every other portal kept off (the rung change's run to the entry's front, taken=touch); null: none.</summary>
        public RungPortal? TakenBy { get; init; }
    }

    private static void AddPoints(List<WalkGoal> goals, string what, IReadOnlyList<TravelVia> points) => goals.AddRange(points.Select((p, i) => new WalkGoal($"{what} {i + 1}", p.Cell, p.Origin, null, null, 0u)));

    /// <summary>An edge's legs, as the hop walks them (PortalHopLeg): the walk in's front by the planner, the rest of the walk in as the file's way, then the hop; after the drop, each point of the walk out in turn.</summary>
    private static void AddEdge(List<WalkGoal> goals, TravelEdge edge, TravelRoutes travel)
    {
        if (edge.Walk)
        {
            goals.Add(new WalkGoal($"'{edge.Key}' walk to its end", edge.DestCell, edge.DestOrigin, null, null, 0u)); // a walk-only join: the hop walks to its end by the planner (PortalHopLeg.WalkJoin)
            return;
        }

        if (edge.WalkIn is { Count: > 0 } walkIn)
        {
            goals.Add(new WalkGoal($"'{edge.Key}' walk-in front", walkIn[0].Cell, walkIn[0].Origin, null, null, 0u));
            goals.Add(new WalkGoal($"'{edge.Key}' walk-in way", walkIn[^1].Cell, walkIn[^1].Origin, null, [.. walkIn.Skip(1).Select(p => new CellFrame(p.Cell, new AcFrame(p.Origin, Quaternion.Identity)))], 0u));
        }

        goals.Add(new WalkGoal(edge.Name, edge.Cell, edge.Origin, new CellFrame(edge.DestCell, new AcFrame(edge.DestOrigin, Quaternion.Identity)), null, edge.Guid) { Hop = RungPortal.Of(edge, travel) });
        AddPoints(goals, $"'{edge.Key}' walk-out point", edge.WalkOut ?? []);
    }

    /// <summary>
    /// The room graph for a walk between two rooms of one dungeon landblock (no building in its dat record), at the buildings' doorway lean; null for any other walk. The journeys' planner plans a walk only by a lane
    /// outdoors, so a quest place's walk inside a dungeon (the Temple of Forgetfulness's drop to a warden) goes by the rooms, as a ground's walk proof does.
    /// </summary>
    private RoomGraph? InDungeon(uint from, uint to)
    {
        if (from >> 16 != to >> 16 || !DungeonSplit.IsRoom(from) || !DungeonSplit.IsRoom(to))
        {
            return null;
        }

        var coord = new LandblockCoord((byte)(from >> 24), (byte)((from >> 16) & 0xFF));
        return LandblockStatics.Read(dats.Dats, coord) is { Buildings.Count: > 0 } ? null : new RoomGraph(LandblockCellSet.Load(new CellStructureLibrary(dats.Dats), coord), RoomGraph.BuildingDoorwayLean);
    }

    /// <summary>
    /// The legs in turn on the offline walk rig, each from where the one before put her, by the journeys' planner. The legs after one that does not arrive are not walked. With <paramref name="refuses"/>, a walk between two
    /// portals that does not arrive is written to the refused walks' file (<see cref="AutoGroundHost.AddRefusedWalk"/>) for the search's next-best chain.
    /// </summary>
    private (bool Arrived, int Legs, double WallSeconds) WalkGoals(OfflineWalkRig rig, CellFrame at, IReadOnlyList<WalkGoal> goals, string label, List<string> lines, bool refuses)
    {
        var planner = new JourneyLegPlanner(dats.Dats) { Land = AutoGroundHost.Land };
        var lastPortal = 0u; // the portal whose drop the walk starts at; 0: the start
        var (legs, wallSeconds) = (0, 0.0);
        WalkGoal? before = null;
        foreach (var goal in goals)
        {
            legs++;
            var from = at;
            if (goal.Hop is null && before is { Lands: null, Hop: null } walked && walked.Cell == goal.Cell && Vector3.Distance(walked.Point, goal.Point) < 0.01f)
            {
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"way in: {label}: '{goal.Name}' in 0x{goal.Cell:X8} is the end of the leg before ('{walked.Name}'): Arrived by it, walked 0 m"));
                continue;
            }

            before = goal;
            if (goal.Hop is null && lastPortal != 0 && goal.Cell == from.CellId && Vector3.Distance(goal.Point, from.Frame.Origin) < 0.01f)
            {
                // The goal is the drop the last portal put her at: the portal reaches it. A drop in the air (the Aerlinthe Reservoir Portal's 0x02EE03D2 (80, -110, 6), 24 m over its floor) is where the server
                // places her before she falls, and no walk climbs back to it.
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"way in: {label}: '{goal.Name}' in 0x{goal.Cell:X8} ({goal.Point.X:0.#}, {goal.Point.Y:0.#}, {goal.Point.Z:0.#}) is the drop of 0x{lastPortal:X8}: Arrived by the portal, walked 0 m"));
                continue;
            }

            string? failed = null;
            var touchedLast = false;
            void Leg(string name, uint cell, Vector3 point, NavGoal navGoal, IReadOnlyList<CellFrame>? way, PortalKeepOff? keep, NavPoint? touch)
            {
                var start = from;
                var path = _closed.Count == 0 ? null : new List<Vector2>(); // the body's outdoor points, judged against the closed discs
                var walk = rig.Walk(new OfflineWalkRequest("way-in", start, navGoal, 900)
                {
                    Moved = path is null ? null : p =>
                    {
                        if ((p.CellId & 0xFFFF) < 0x100)
                        {
                            path.Add(WayInCreatures.Global(p.CellId, p.Frame.Origin));
                        }
                    },
                    RunSkill = RunSkill,
                    Creatures = _closed.Count == 0 ? null : new WayInWalls(_closed), // the generator's search planned round these walls; the body plans round the same ones
                    PathSource = way is { } w
                        ? _ => new AuthoredWaySource(w)
                        : goal.Rooms && InDungeon(start.CellId, cell) is { } rooms
                            ? _ => new RoomPathSource(rooms)
                            : map =>
                            {
                                var to = JourneyLegPlanner.GoalCellOf(navGoal);
                                var source = planner.SourceFor(start.CellId, to, map);
                                // Match JourneyRunLeg and the skills of the body OfflineWalkRig actually moves.
                                planner.GiveDungeonLegs(source, start.CellId, to, () => (RunSkill, OfflinePlayerWeenie.PlaceholderJumpSkill), NullLogSink.Instance, "way-in");
                                return source;
                            },
                    JourneyKeepOff = true,
                    KeepOff = keep,
                    TouchAt = touch,
                    LeverDoors = DoorLevers.Default,
                    Placed = Placed,
                });
                var arrived = walk.Touched || walk.State == NavRunState.Arrived || (walk.State == NavRunState.ArrivedWithoutSight && !navGoal.NeedSight);
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"way in: {label}: 0x{start.CellId:X8} ({start.Frame.Origin.X:0.#}, {start.Frame.Origin.Y:0.#}, {start.Frame.Origin.Z:0.#}) -> '{name}' in 0x{cell:X8} ({point.X:0.#}, {point.Y:0.#}, {point.Z:0.#}): {(walk.Touched ? "Touched the portal" : arrived ? "Arrived" : walk.State?.ToString() ?? "not started")} in {walk.SimSeconds:0.0} s, walked {walk.WalkedMetres:0.0} m, route {walk.RouteMetres:0.0} m, {walk.LeftMetres:0.0} m left, rungs {walk.Rungs}, refusals {walk.ConfirmFailures}, {walk.ObjectsPlaced} placed object(s){(walk.DoorsUsed.Count > 0 ? $", door(s) used {string.Join(" ", walk.DoorsUsed.Distinct().Select(g => $"0x{g:X8}"))}, {walk.DoorsOpened} opened{(walk.DoorUsesBeyondReach > 0 ? $", {walk.DoorUsesBeyondReach} from beyond the use radius" : string.Empty)}" : string.Empty)}, body in 0x{walk.EndCellId:X8}{(walk.Reason is { } reason ? " -- " + reason : string.Empty)}{(walk.RefusedWhy.Count > 0 ? " -- " + walk.RefusedWhy[0] : string.Empty)}"));
                wallSeconds += walk.WallMilliseconds / 1000;
                failed = arrived ? null : walk.Reason ?? walk.State?.ToString() ?? "not started";
                if (arrived && path is not null && WayInCreatures.FirstEntered(path, _closed) is { } pass)
                {
                    // The body walked into the wake of a group she loses to: a risk of the way in, said in the proof's lines. The leg arrived, so it stands.
                    lines.Add(string.Create(CultureInfo.InvariantCulture, $"way in: {label}: '{name}': way in risk: the body's path came {pass.Metres:0.#} m from {pass.Disc.Line}; the leg arrived, so it stands"));
                }

                touchedLast = walk.Touched && failed is null;
                if (arrived)
                {
                    from = walk.End; // the next leg starts where the body stands, as the journey's next leg does
                }
            }

            if (goal.Hop is { } portal)
            {
                HopWalks(portal, goal.Name, () => from, Leg, () => failed is null);
            }
            else
            {
                // The run to the entry's front keeps off the other portals, and the entry takes her on touch on the way (RungChangeStation's run leg: taken=touch).
                Leg(goal.Name, goal.Cell, goal.Point, NavGoal.ToPoint(new NavPoint(goal.Cell & 0xFFFF0000u, goal.Point), goal.Cell), goal.Way,
                    goal.TakenBy?.KeepOffTheOthers(), goal.TakenBy is { } by ? new NavPoint(by.Cell & 0xFFFF0000u, by.Origin) : null);
            }

            if (goal.TakenBy is not null && touchedLast)
            {
                lines.Add($"way in: {label}: the entry took the body on touch on the run to its front, as the run leg's taken=touch: the entry's hop is not walked");
                return (true, legs, wallSeconds);
            }

            if (failed is not null)
            {
                // The legs after a leg that did not arrive would start where the body never came, so they are not walked. A refused walk to a portal is handed to the generator for its next-best chain.
                var guid = goal.Hop?.Guid ?? goal.TakenBy?.Guid ?? goal.Portal; // the run to the entry's front is the walk to the entry
                if (refuses && guid != 0 && AutoGroundHost.AddRefusedWalk(lastPortal, guid, failed))
                {
                    lines.Add($"way in: the walk from 0x{lastPortal:X8} to 0x{guid:X8} is refused: the generator's next run takes a chain without it");
                }

                return (false, legs, wallSeconds);
            }

            at = goal.Lands ?? from;
            lastPortal = goal.Lands is null ? lastPortal : goal.Hop?.Guid ?? goal.Portal;
        }

        return (true, legs, wallSeconds);
    }

    /// <summary>The name of a leg the plates' walls refuse (<see cref="PlateCrossing"/>): a line of the walk that starts with it is a refusal of the proof.</summary>
    internal const string PlateCrossingRefusal = "TODO(auto-ground-plate-crossing)";

    /// <summary>
    /// Why a leg that did not arrive is the plates' doing, or null when it is not: no plan keeps off every plate's wall, and one does with the walls left out. Names the plates whose wall alone stops it (a plan exists
    /// without that one), or says the walls stop it together, with what a touch does (<c>MapWorld.PlateFacts</c>, <see cref="AutoGround.PlateHarm"/>; the section's spell names without the SQL).
    /// </summary>
    private (string Line, IReadOnlyList<string> Plates)? PlateCrossing(HuntingGround ground, LandblockCellSet all, RoomGraph graph, CellFrame at, uint goalCell, Vector3 goal)
    {
        var plates = graph.PlateList;
        var trial = GroundRooms.GraphOf(all, ground);
        (trial.PlateSpeedMetresPerSecond, trial.JumpReachMetres) = (graph.PlateSpeedMetresPerSecond, graph.JumpReachMetres);
        bool Plans(IReadOnlyList<KeptPlate> with)
        {
            trial.PlateList = with;
            return trial.Plan(at.CellId, at.Origin, goalCell, goal) is not null;
        }

        if (Plans(plates) || !Plans([]))
        {
            return null;
        }

        var alone = plates.Where(p => Plans([.. plates.Where(o => o != p)])).ToArray();
        string Harm(KeptPlate kept)
        {
            var plate = ground.Plates!.Points.First(p => p.Name == kept.Name);
            return sql.World is { } world
                ? AutoGround.PlateHarm(world.PlateFacts(new MapObject("plate", plate.Guid, ground.Plates.Wcid, ground.Plates.Name, plate.Cell, plate.Point, [])).Casts)
                : $"casts {(ground.Plates.Spells.Count == 0 ? "no spell" : string.Join(", ", ground.Plates.Spells.Select(sp => $"{sp.Name} {sp.Id}")))} on her (the plates section; no SQL was read for the casters)";
        }

        var named = alone.Length > 0 ? alone[0] : plates[0];
        var price = _prices.TryGetValue(named.Name, out var verdict) ? $"; priced ({PlateCrossingPrice.Option}={PlateCrossingPrice.Priced}): {verdict.Line}" : string.Empty;
        return alone.Length > 0
            ? ($"no way keeps off the wall of {string.Join(" or ", alone.Select(p => p.Name))} and no jump goes over it (a plan exists with that wall alone left out); a touch: {Harm(alone[0])}{price}", [.. alone.Select(p => p.Name)])
            : ($"no way keeps off the walls of the {plates.Count} plates together, and no plan leaves out one wall alone; a touch: {Harm(plates[0])}{price}", [.. plates.Select(p => p.Name)]);
    }

    /// <summary>
    /// Under <see cref="PlateCrossingVariable"/>: each plate of <paramref name="graph"/> priced on her sheet (<see cref="AutoGroundHost.SheetOf(string)"/>, <see cref="PlateCrossingPrice.Judge"/>), its line added to
    /// <paramref name="lines"/>, and the cheap ones given to the graph as crossings, as the live walk does (<see cref="PlateCrossingPrice.Apply"/>). Without it, or with no run named, every plate stays a wall.
    /// </summary>
    private void PricePlates(HuntingGround ground, RoomGraph graph, List<string> lines)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(PlateCrossingVariable), PlateCrossingPrice.Priced, StringComparison.Ordinal) || ground.Plates is not { } plates || graph.PlateList.Count == 0)
        {
            return;
        }

        if (_crossingHer is null)
        {
            if (Environment.GetEnvironmentVariable(AutoGroundRunTests.FitVariable) is not { Length: > 0 } fit)
            {
                lines.Add($"plate crossing: TODO(plate-crossing-sheet): no dungeon-fit run is named ({AutoGroundRunTests.FitVariable}), so no plate is priced and every plate stays a wall");
                return;
            }

            var folder = Path.Combine(RepositoryFiles.MainCheckout, fit);
            var sheet = Lifestone.Client.Session.Rating.HerSheetFile.FromJson(File.ReadAllText(AutoGroundHost.SheetOf(folder)), Lifestone.Client.Session.Rating.HerTables.FromDats(dats.Dats, string.Empty));
            _crossingHer = PlateCrossingHer.FromSheet(sheet, AutoGroundHost.SheetLine(folder));
        }

        foreach (var verdict in PlateCrossingPrice.Price(graph.PlateList, plates, _crossingHer, Lifestone.Client.Session.Rating.Trivial.DefaultShare))
        {
            if (_prices.TryAdd(verdict.Plate, verdict))
            {
                lines.Add($"plate crossing: {verdict.Line}");
            }
        }

        graph.PlateCrossings = PlateCrossingPrice.Crossings(_prices.Values);
    }

    /// <summary>One run of the whole walk on a fresh body: the legs not arrived, and the cells where the collision stopped the body on a planned way.</summary>
    private (int Failed, IReadOnlyList<string> RefusedIn) Walk(HuntingGround ground, List<string> lines)
    {
        _recallOnly.Clear();
        var landblock = ground.Landblocks[0];
        var all = LandblockCellSet.Load(new CellStructureLibrary(dats.Dats), GroundRooms.CoordOf(ground));
        var graph = GroundRooms.GraphOf(all, ground);
        PricePlates(ground, graph, lines);

        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(dats.Dats, new PhysicsGeometryLibrary(dats.Dats)).Build(new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF))));
        var walker = OfflineWalker.Create(dats.Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(RunSkill));
        world.UseTime(0.0);
        Assert.Equal(Data.Physics.Objects.SetPositionError.OK, walker.Physics.SetPositionSimple(new CellFrame(ground.Arrival.Cell, new AcFrame(ground.Arrival.Origin, Quaternion.Identity)), sliding: true));

        var h = new ActionHarness(offline: true);
        using var audit = new MovementAudit(new RecordingMovementSink(), h.R.Bus, null, "auto-ground-walk");
        h.Api.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        using var confirmer = new RouteConfirmer(world, walker.Physics.Setup!);
        var now = 0.0;
        var (failed, metres) = (0, 0.0);
        var refusedIn = new HashSet<string>(StringComparer.Ordinal);
        void Leg(uint goalCell, string name, bool byRecall = false)
        {
            var from = walker.Position.CellId;
            if (graph.RoomFrame(goalCell) is not { } room)
            {
                // The ground's graph holds its walkable cells outside the no-go set (GroundRooms.GraphOf): a goal outside it is a leg not arrived, named, and the legs after it start where the body stands.
                failed++;
                lines.Add($"{name}: 0x{from:X8} -> 0x{goalCell:X8} not walked: the goal is no room of the ground's walk (no walkable cell outside the no-go set, or no floor), body in 0x{walker.Position.CellId:X8}");
                return;
            }

            using var runner = new NavRunner(h.Api.Move, new ControllerNavBody(walker.Controller), new RoomPathSource(graph), confirmer, audit, new NavRunnerOptions { Name = name });
            var (start, end) = (now, now + LegSecondsAtMost);
            runner.Start(NavGoal.ToPoint(new NavPoint(goalCell & 0xFFFF0000u, room.Origin), goalCell), now);
            while (!runner.IsDone && now < end)
            {
                now += 1.0 / Fps;
                walker.Controller.Tick(now);
                runner.Step(now);
                h.Tick(1.0 / Fps);
            }

            var arrived = runner.State == NavRunState.Arrived && walker.Position.CellId == goalCell;
            failed += arrived ? 0 : 1;
            _crossed.UnionWith(runner.PricedCrossings);
            metres += runner.RouteMetres;
            if (!arrived && runner.FailureReason is { } reason && System.Text.RegularExpressions.Regex.Match(reason, @"ground probe at [\d.]+ m \(segment \d+, cell (0x[0-9A-F]{8}) ") is { Success: true } probe)
            {
                refusedIn.Add(probe.Groups[1].Value);
            }

            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: 0x{from:X8} -> 0x{goalCell:X8} {runner.State} in {now - start:0.0} s, {runner.RouteMetres:0.0} m, body in 0x{walker.Position.CellId:X8}{(runner.FailureReason is { } why ? " -- " + why : string.Empty)}"));
            if (!arrived && graph.PlateList.Count > 0 && PlateCrossing(ground, all, graph, walker.Position, goalCell, room.Origin) is { } crossing)
            {
                if (byRecall)
                {
                    // Every way out of a hunting ground is Lifestone Recall while she can cast it, so a walk back the plate alone stops is never walked; the next leg starts at the arrival, where her way back in puts her.
                    failed--;
                    _recallOnly.UnionWith(crossing.Plates);
                    lines.Add($"{name}: 0x{walker.Position.CellId:X8} -> 0x{goalCell:X8}: she leaves by Lifestone Recall only ({LeaveByRecall.Option}={LeaveByRecall.OnValue}): {crossing.Line}; the body is set at the arrival for the tour");
                    Assert.Equal(Data.Physics.Objects.SetPositionError.OK, walker.Physics.SetPositionSimple(new CellFrame(ground.Arrival.Cell, new AcFrame(ground.Arrival.Origin, Quaternion.Identity)), sliding: true));
                }
                else
                {
                    lines.Add($"{PlateCrossingRefusal}: {name}: 0x{walker.Position.CellId:X8} -> 0x{goalCell:X8}: {crossing.Line}");
                }
            }
        }

        if (ground.HoldSpots.Count > 0)
        {
            Leg(ground.HoldSpots[0].Cell, "to the hold spot");
            var spotMetres = metres;
            Leg(ground.Arrival.Cell, "back to the arrival", byRecall: true);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"the hold spot: {spotMetres:0.0} m in, {metres - spotMetres:0.0} m back"));
            metres = 0;
        }

        for (var i = 0; i < ground.Tour.Count; i++)
        {
            Leg(ground.Tour[i], $"tour leg {i + 1}");
        }

        lines.Add(string.Create(CultureInfo.InvariantCulture, $"{ground.Key}: the tour's {ground.Tour.Count} legs, {metres:0.0} m, {failed} leg(s) not arrived (the hold spot's two legs counted), Run {RunSkill}"));
        return (failed, [.. refusedIn]);
    }
    /// <summary>
    /// The walk proof of a quest place (docs/session.md section 217.8): the trip a run would take to the place's first goal (<see cref="TownNetworkTrip.Judge"/> over the travel file with every place of the places' folder
    /// merged in), each hop's edge walked as the hop walks it, then the walk to each goal in turn, on the offline walk rig from the place's start. The proof is written again with what arrived. A tool: <c>Tier=Tool</c>, skipped
    /// without the place command's variable.
    /// </summary>
    [AutoPlaceFact]
    [Trait("Tier", "Tool")]
    public void A_body_walks_the_generated_place_s_way()
    {
        var folder = Environment.GetEnvironmentVariable(AutoPlaceFiles.Variable)!;
        var key = AutoPlaceFiles.Read(folder).Key;
        var overlayText = File.ReadAllText(Path.Combine(folder, key + ".travel.json"));
        var overlay = JsonNode.Parse(overlayText)!.AsObject();
        var proofPath = Path.Combine(folder, key + ".proof.json");
        var before = JsonNode.Parse(File.ReadAllText(proofPath))!;
        var standing = before["refusals"]!.AsArray().Select(r => r!.GetValue<string>()).Where(r => !r.StartsWith("TODO(auto-ground-way-in-walk)", StringComparison.Ordinal)).ToList();
        var parts = before["cache_key"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<string>());
        var level = int.Parse(parts["level"], CultureInfo.InvariantCulture);
        var lines = new List<string>();
        AutoGroundHost.MarkLand(parts, lines);
        bool? passed = null;
        static Vector3 V(JsonNode n) => new(n["x"]!.GetValue<float>(), n["y"]!.GetValue<float>(), n["z"]!.GetValue<float>());
        if (standing.Count > 0)
        {
            lines.Add("place: not walked: the generation's refusals stand");
        }
        else
        {
            var (_, text, _, _) = AutoPlaceFiles.Known(Path.GetDirectoryName(folder)!, key);
            if (GeneratedGrounds.MergePlace(text, overlay, out var merged) is { } why)
            {
                lines.Add($"place: not walked: {why}");
                passed = false;
            }
            else
            {
                var travel = TravelRoutes.Parse(TravelRoutes.FileName, merged!);
                var goals = overlay["goals"]!.AsArray().Select(g => new WalkGoal(g!["name"]!.GetValue<string>(), Convert.ToUInt32(g["cell"]!.GetValue<string>(), 16), V(g["point"]!), null, null, 0u, Rooms: true)).ToList();
                goals[0] = goals[0] with { Portal = AutoGround.PlaceGoal }; // the search's goal: a walk to it that does not arrive is refused for the next-best chain
                var startCell = Convert.ToUInt32(overlay["start"]!["cell"]!.GetValue<string>(), 16);
                var startPoint = V(overlay["start"]!["point"]!);
                var startPlace = TownNetworkTrip.PlaceKeyOf(startCell >> 16, travel);
                var first = goals[0];
                var trip = TownNetworkTrip.Judge(new TownTripCandidate(overlay["name"]?.GetValue<string>() ?? key, first.Name, 0, new ScrivenerPlace(key, 0, first.Cell, first.Cell, first.Point)),
                    new TownTripInput(startPlace, level, parts.GetValueOrDefault("lifestone_recall") == "yes", true), travel, LeverDoors.Default);
                lines.Add($"place: the trip from {startPlace ?? "no place"} at level {level}: {trip.Why}");
                if (trip.Plan is not { } plan)
                {
                    passed = false;
                }
                else
                {
                    var legs = new List<WalkGoal>();
                    foreach (var hop in plan.Hops)
                    {
                        AddEdge(legs, travel.Edge(hop.Key), travel);
                    }

                    legs.AddRange(goals);
                    var geometry = new PhysicsGeometryLibrary(dats.Dats);
                    var rig = new OfflineWalkRig(dats.Dats, geometry, new DatAnimationSource(dats.Dats), new LandblockCollisionBuilder(dats.Dats, geometry).Build, NullLogSink.Instance);
                    var (arrived, walked, wall) = WalkGoals(rig, new CellFrame(OutdoorCellOf(startCell, startPoint), new AcFrame(startPoint, Quaternion.Identity)), legs, $"place '{key}'", lines, refuses: true);
                    lines.Add(string.Create(CultureInfo.InvariantCulture, $"place '{key}': {walked} of {legs.Count} leg(s) walked in {wall:0.0} s of the machine's time, {(arrived ? "every leg arrived" : "the last did not arrive and the rest were not walked")}, Run {RunSkill}; {WorldNote}"));
                    passed = arrived;
                }
            }
        }

        File.WriteAllText(proofPath, GeneratedGrounds.PlaceProofJson(key, overlayText, standing, passed, parts, lines, AutoGroundHost.MadeBy));
        File.WriteAllLines(Path.Combine(folder, key + ".walk.txt"), lines);
        foreach (var line in lines)
        {
            output.WriteLine(line.Length <= 700 ? line : line[..700]);
        }

        var usable = GeneratedGrounds.CheckPlace(overlayText, File.ReadAllText(proofPath), AutoGroundHost.Land?.TileVersion);
        output.WriteLine(usable is null ? $"{key}: the proof stands; a run may travel to it" : $"{key}: refused: {usable}");
        Assert.True(passed == true, usable);
    }

    /// <summary>
    /// The way in of a ground already made, walked again and printed, for a leg the walk proof refuses: <c>LIFESTONE_AUTO_GROUND_REWALK=folder[,skip[,log]]</c> names the ground's folder, how many of its first legs are taken
    /// as walked (a portal's count as one), and <c>log</c> to print the runner's own log. It writes no file: the proof beside the ground stands as it was.
    /// </summary>
    [Fact]
    [Trait("Tier", "Tool")]
    public void A_body_walks_a_made_ground_s_way_in_again()
    {
        if (Environment.GetEnvironmentVariable("LIFESTONE_AUTO_GROUND_REWALK") is not { Length: > 0 } text || !Lifestone.Data.Dat.DatSet.Exists())
        {
            return;
        }

        var p = text.Split(',', StringSplitOptions.TrimEntries);
        var key = Path.GetFileName(p[0].TrimEnd('/', Path.DirectorySeparatorChar));
        var profile = File.ReadAllText(Path.Combine(p[0], key + ".json"));
        var parts = JsonNode.Parse(File.ReadAllText(Path.Combine(p[0], key + ".proof.json")))!["cache_key"]!.AsObject();
        var level = parts["level"] is { } keyed ? int.Parse(keyed.GetValue<string>(), CultureInfo.InvariantCulture) : 0;
        var lines = new List<string>();
        _closed = ClosedOf(Path.Combine(p[0], key + ".json"));
        var passed = WayInWalks(key, GroundCatalog.Parse(key + ".json", profile), File.ReadAllText(Path.Combine(p[0], key + ".travel.json")), level, lines,
            p.Length > 1 ? int.Parse(p[1], CultureInfo.InvariantCulture) : 0, p.Length > 2 && p[2] == "log" ? new RewalkLog(output) : null);
        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        output.WriteLine($"{key}: the way in {(passed ? "arrived on every leg" : "did not arrive on every leg")}");
    }

    /// <summary>
    /// The re-prove command (<c>tools\auto-ground.ps1 -Reprove</c>, docs/session.md section 217.4, "Re-proving"): the grounds of the folder <see cref="AutoGroundReprove.Variable"/> names are walked again on this build's walk
    /// code, as <see cref="A_body_runs_the_generated_ground_s_walk_to_its_spot_and_round_its_tour"/> walks them, and each proof is written again (<see cref="AutoGroundReprove.One"/>). A dungeon walk that does not
    /// arrive closes no cell, since that would change the profile: the ground is refused, and making it again closes them. One line a ground and a summary go to the output. A tool: <c>Tier=Tool</c>.
    /// </summary>
    [AutoGroundReproveFact]
    [Trait("Tier", "Tool")]
    public void Reprove_the_grounds_of_the_named_folder()
    {
        var root = Environment.GetEnvironmentVariable(AutoGroundReprove.Variable)!;
        var folders = AutoGroundReprove.GroundFolders(root);
        output.WriteLine($"reprove: {folders.Count} ground(s) under {root}; this build's walk code {GeneratedGrounds.WalkCode[..12]}");
        var all = new List<AutoGroundReprove.Outcome>();
        foreach (var folder in folders)
        {
            _closed = ClosedOf(Path.Combine(folder, Path.GetFileName(folder) + ".json"));
            var outcome = AutoGroundReprove.One(folder, ReproveWalks, AutoGroundHost.Land?.TileVersion);
            all.Add(outcome);
            output.WriteLine("reprove: " + AutoGroundReprove.Line(outcome));
        }

        output.WriteLine("reprove: " + AutoGroundReprove.Summary(all));
    }

    [AutoGroundReproveFact]
    [Trait("Tier", "Tool")]
    public void Walk_the_quest_circuits_in_the_named_folder_including_the_return_to_the_first_stop()
    {
        var root = Environment.GetEnvironmentVariable(AutoGroundReprove.Variable)!;
        var kills = Lifestone.Client.Session.Quests.QuestCatalog.All
            .SelectMany(q => q.Steps.Where(s => s.HuntDepth.HasValue).Select(s => (Step: s, Level: q.Level?.Min ?? 1)));
        foreach (var folder in AutoGroundReprove.GroundFolders(root))
        {
            var key = Path.GetFileName(folder);
            foreach (var (step, level) in kills.Where(s => s.Step.Ground == key))
            {
                var file = key + ".json";
                var full = GroundCatalog.Parse(file, File.ReadAllText(Path.Combine(folder, file)));
                var circuit = Assert.IsType<HuntingGround>(full.EntranceCircuit(step.HuntDepth!.Value));
                Assert.True(circuit.Entry?.Admits(level));
                var graph = GroundRooms.GraphOf(LandblockCellSet.Load(new CellStructureLibrary(dats.Dats), GroundRooms.CoordOf(full)), circuit);
                var tour = Assert.IsType<ProfileTour>(GroundTour.For(circuit, graph, NullLogSink.Instance));
                var stops = new List<uint>();
                var from = circuit.Arrival.Cell;
                for (var i = 0; i <= tour.Waypoints; i++)
                {
                    var to = tour.Next(from, i)!.Value;
                    var path = graph.FindPath(from, to);
                    Assert.NotNull(path);
                    Assert.All(path, c => Assert.True(circuit.IsWalkable(c)));
                    stops.Add(to);
                    from = to;
                }

                Assert.Equal(stops[0], stops[^1]);
                var lines = new List<string>();
                var (failed, _) = Walk(circuit with { Tour = stops }, lines);
                var kinds = step.Counts.Prepend(step.Target!).Select(t => t.Wcid).ToHashSet();
                var credits = circuit.Respawn.Slots.Count(s => kinds.Contains(s.Wcid));
                Assert.True(credits > 0);
                output.WriteLine($"circuit: {key}, {tour.Waypoints} stops, {circuit.Walkable.Cells.Count} rooms, {credits}/{circuit.Respawn.Slots.Count} spawns count");
                foreach (var line in lines)
                {
                    output.WriteLine(line);
                }

                Assert.Equal(0, failed);
            }
        }
    }

    /// <summary>The walk proof's walks in its order (<see cref="A_body_runs_the_generated_ground_s_walk_to_its_spot_and_round_its_tour"/>): the dungeon's walk, the land graph's mark, then the way in when the dungeon's walk arrived.</summary>
    private (bool? WalkPassed, bool? WayInPassed) ReproveWalks(string key, string profileJson, string overlayJson, int level, Dictionary<string, string> parts, List<string> lines, ISet<string> crossed, ISet<string> recallOnly)
    {
        HuntingGround ground;
        try
        {
            ground = GroundCatalog.Parse(key + ".json", profileJson);
        }
        catch (GroundProfileException e)
        {
            lines.Add($"not walked: the catalog refuses the profile: {e.Message}");
            AutoGroundHost.MarkLand(parts, lines);
            return (null, null);
        }

        _crossed.Clear();
        _recallOnly.Clear();
        _prices.Clear();
        var (failed, refusedIn) = Walk(ground, lines);
        crossed.UnionWith(_crossed);
        recallOnly.UnionWith(_recallOnly);
        AutoGroundHost.MarkLand(parts, lines);
        if (failed > 0)
        {
            lines.Add($"re-prove: {failed} leg(s) not arrived{(refusedIn.Count > 0 ? $"; the collision stopped the body in {string.Join(", ", refusedIn)}" : string.Empty)}: a re-prove closes no cell, so the ground is made again to close them");
            return (false, null);
        }

        return (true, WayInWalks(key, ground, overlayJson, level, lines));
    }

    /// <summary>
    /// The nav tile round a point, for a goal the planner calls blocked: <c>LIFESTONE_AUTO_GROUND_TILE=landblock,x,y,radius</c> prints each 1 m node of the dats' own tile, north at the top: <c>.</c> open, <c>~</c> water,
    /// <c>/</c> slope, <c>e</c> steep edge, <c>L</c> doorway lane, <c>#</c> blocked land, <c>S</c> a static, <c>B</c> a building; then the heights of the row through the point and what stands near it.
    /// </summary>
    [Fact]
    [Trait("Tier", "Tool")]
    public void A_nav_tile_is_printed_round_the_named_point()
    {
        if (Environment.GetEnvironmentVariable("LIFESTONE_AUTO_GROUND_TILE") is not { Length: > 0 } text || !Lifestone.Data.Dat.DatSet.Exists())
        {
            return;
        }

        var p = text.Split(',', StringSplitOptions.TrimEntries);
        var landblock = Convert.ToUInt16(p[0], 16);
        var (cx, cy, radius) = ((int)float.Parse(p[1], CultureInfo.InvariantCulture), (int)float.Parse(p[2], CultureInfo.InvariantCulture), int.Parse(p[3], CultureInfo.InvariantCulture));
        var tile = NavTileBuilder.Build(new LandblockCollisionBuilder(dats.Dats, new PhysicsGeometryLibrary(dats.Dats)).Build(new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF))));
        static char Mark(NavFlags f) => (f & NavFlags.Building) != 0 ? 'B' : (f & NavFlags.Static) != 0 ? 'S' : (f & NavFlags.Blocked) != 0 ? '#' : (f & NavFlags.DoorwayLane) != 0 ? 'L'
            : (f & NavFlags.Water) != 0 ? '~' : (f & NavFlags.SteepEdge) != 0 ? 'e' : (f & NavFlags.Slope) != 0 ? '/' : '.';
        for (var y = Math.Min(NavTile.Size - 1, cy + radius); y >= Math.Max(0, cy - radius); y--)
        {
            var row = new System.Text.StringBuilder(string.Create(CultureInfo.InvariantCulture, $"{y,3} "));
            for (var x = Math.Max(0, cx - radius); x <= Math.Min(NavTile.Size - 1, cx + radius); x++)
            {
                row.Append(x == cx && y == cy && tile.IsWalkable(x, y) ? '@' : Mark(tile.Flags[NavTile.Index(x, y)]));
            }

            output.WriteLine(row.ToString());
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"x from {Math.Max(0, cx - radius)}; the node ({cx}, {cy}): {tile.Flags[NavTile.Index(cx, cy)]}, z {tile.Z[NavTile.Index(cx, cy)]:0.00}, clearance {tile.Clearance[NavTile.Index(cx, cy)]}"));
        output.WriteLine("z along the row: " + string.Join(' ', Enumerable.Range(Math.Max(0, cx - radius), Math.Min(NavTile.Size - 1, cx + radius) - Math.Max(0, cx - radius) + 1).Select(x => tile.Z[NavTile.Index(x, cy)].ToString("0.0", CultureInfo.InvariantCulture))));
        output.WriteLine("z along the column, south to north: " + string.Join(' ', Enumerable.Range(Math.Max(0, cy - radius), Math.Min(NavTile.Size - 1, cy + radius) - Math.Max(0, cy - radius) + 1).Select(y => tile.Z[NavTile.Index(cx, y)].ToString("0.0", CultureInfo.InvariantCulture))));
        foreach (var o in tile.Obstacles.Where(o => MathF.Abs(o.Origin.X - cx) <= radius + 10 && MathF.Abs(o.Origin.Y - cy) <= radius + 10))
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"obstacle 0x{o.Id:X8} {o.Kind} at ({o.Origin.X:0.0}, {o.Origin.Y:0.0}, {o.Origin.Z:0.0})"));
        }

        foreach (var lane in tile.DoorwayLanes)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"doorway lane: building {lane.BuildingIndex}, entry cell 0x{lane.EntryCellId:X8}, sill ({lane.Sill.X:0.0}, {lane.Sill.Y:0.0}, {lane.Sill.Z:0.0}), outward ({lane.Outward.X:0.00}, {lane.Outward.Y:0.00}), {lane.Nodes.Count} node(s){(lane.Climb is { } climb ? $", a climb of {climb.Count} point(s)" : string.Empty)}"));
        }
    }

    /// <summary>
    /// A landblock's rooms, for a walk the room graph has no way for: <c>LIFESTONE_AUTO_GROUND_ROOMS=landblock,first,last[,lean]</c> prints each room from <c>first</c> to <c>last</c> (cell numbers, hex) with its frame, every
    /// portal (where it leads, whether a body passes it at the lean, and why not) and the graph's ways out of it; then the graph's exits to outside.
    /// </summary>
    [Fact]
    [Trait("Tier", "Tool")]
    public void A_landblock_s_rooms_are_printed()
    {
        if (Environment.GetEnvironmentVariable("LIFESTONE_AUTO_GROUND_ROOMS") is not { Length: > 0 } text || !Lifestone.Data.Dat.DatSet.Exists())
        {
            return;
        }

        var p = text.Split(',', StringSplitOptions.TrimEntries);
        var landblock = Convert.ToUInt16(p[0], 16);
        var (first, last) = (Convert.ToUInt32(p[1], 16), Convert.ToUInt32(p[2], 16));
        var cells = LandblockCellSet.Load(new CellStructureLibrary(dats.Dats), new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF)));
        var graph = new RoomGraph(cells, p.Length > 3 ? float.Parse(p[3], CultureInfo.InvariantCulture) : RoomGraph.BuildingDoorwayLean);
        foreach (var cell in cells.Cells.Where(c => (c.Id & 0xFFFF) >= first && (c.Id & 0xFFFF) <= last).OrderBy(c => c.Id))
        {
            var frame = graph.RoomFrame(cell.Id);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"0x{cell.Id:X8} {(frame is { } f ? $"room frame ({f.Origin.X:0.0}, {f.Origin.Y:0.0}, {f.Origin.Z:0.0})" : "no room frame")}"));
            foreach (var portal in cell.Portals)
            {
                output.WriteLine($"    portal polygon {portal.PolygonId} -> {(portal.LeadsOutside ? "outside" : $"0x{portal.OtherCellId:X8}")}: {(graph.IsPassable(cell, portal) ? "passable" : "closed: " + graph.ClosedCause(cell, portal))}");
            }

            foreach (var edge in graph.Edges(cell.Id))
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    way {edge.Kind} -> 0x{edge.ToCell:X8}, {edge.Length:0.0} m, push ({edge.Push.Origin.X:0.0}, {edge.Push.Origin.Y:0.0}, {edge.Push.Origin.Z:0.0}), climb {edge.Climb.Count}"));
            }
        }

        foreach (var exit in graph.ExitsToOutside)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"exit to outside: 0x{exit.CellId:X8} polygon {exit.PolygonId}, sill ({exit.Sill.X:0.0}, {exit.Sill.Y:0.0}, {exit.Sill.Z:0.0}), outward ({exit.Outward.X:0.00}, {exit.Outward.Y:0.00})"));
        }
    }

    /// <summary>
    /// A surface walk judged by the land graph, as the chain search judges it: <c>LIFESTONE_AUTO_GROUND_LAND_WALK=fromCell,x,y,z,toCell,x,y,z</c> with <see cref="AutoGroundHost.LandGraphVariable"/> prints each end's
    /// component and whether the land joins them on foot.
    /// </summary>
    [Fact]
    [Trait("Tier", "Tool")]
    public void A_surface_walk_is_judged_by_the_land_graph()
    {
        if (Environment.GetEnvironmentVariable("LIFESTONE_AUTO_GROUND_LAND_WALK") is not { Length: > 0 } text || !Lifestone.Data.Dat.DatSet.Exists())
        {
            return;
        }

        var p = text.Split(',', StringSplitOptions.TrimEntries);
        Vector3 V(int i) => new(float.Parse(p[i], CultureInfo.InvariantCulture), float.Parse(p[i + 1], CultureInfo.InvariantCulture), float.Parse(p[i + 2], CultureInfo.InvariantCulture));
        var (fromCell, toCell) = (Convert.ToUInt32(p[0], 16), Convert.ToUInt32(p[4], 16));
        var host = new AutoGroundHost(dats, null!); // the land's components read no world SQL
        output.WriteLine($"from 0x{fromCell:X8}: component {host.LandComponent(fromCell, V(1))?.ToString(CultureInfo.InvariantCulture) ?? "not said"}; to 0x{toCell:X8}: component {host.LandComponent(toCell, V(5))?.ToString(CultureInfo.InvariantCulture) ?? "not said"}");
        var hop = new AutoHop(fromCell, new MapPortal(0, 0, "the goal", toCell, V(5), 0, default, null, null, null), 0) { FromPoint = V(1) };
        output.WriteLine(host.LandRefuses(hop) ?? "not refused: the land joins them, or an end's component is not said");
    }

    private sealed class RewalkLog(ITestOutputHelper o) : ILogSink
    {
        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields)
        {
            var text = new System.Text.StringBuilder($"[{category}] {message}");
            foreach (var f in fields)
            {
                text.Append(' ').Append(f.ToString());
            }

            o.WriteLine(text.ToString());
        }
    }

    /// <summary>
    /// A bare body's run, for a leg the walk proof refuses: <c>LIFESTONE_AUTO_GROUND_PROBE=cell,x,y,z,turn,seconds</c> places a body there, turned <c>turn</c> degrees about z from the frame's own facing, and holds
    /// run forward. It prints where the body is twice a second: no planner, no confirmer, only the collision.
    /// </summary>
    [Fact]
    [Trait("Tier", "Tool")]
    public void A_bare_body_runs_forward_from_the_named_place()
    {
        if (Environment.GetEnvironmentVariable("LIFESTONE_AUTO_GROUND_PROBE") is not { Length: > 0 } text || !Lifestone.Data.Dat.DatSet.Exists())
        {
            return;
        }

        var p = text.Split(',', StringSplitOptions.TrimEntries);
        var cell = Convert.ToUInt32(p[0], 16);
        float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
        var landblock = (ushort)(cell >> 16);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(dats.Dats, new PhysicsGeometryLibrary(dats.Dats)).Build(new LandblockCoord((byte)(landblock >> 8), (byte)(landblock & 0xFF))));
        var walker = OfflineWalker.Create(dats.Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(RunSkill));
        world.UseTime(0.0);
        var placed = walker.Physics.SetPositionSimple(new CellFrame(cell, new AcFrame(new Vector3(F(1), F(2), F(3)), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, F(4) * MathF.PI / 180f))), sliding: true);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"placed {placed} in 0x{walker.Position.CellId:X8} at ({walker.Position.Origin.X:0.00}, {walker.Position.Origin.Y:0.00}, {walker.Position.Origin.Z:0.00})"));
        walker.SetHoldRun(true);
        walker.DoMotion(MotionCommands.WalkForward);
        var now = 0.0;
        for (var i = 1; i <= F(5) * Fps; i++)
        {
            now += 1.0 / Fps;
            walker.Tick(now);
            if (i % (int)(Fps / 2) == 0)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{now:0.0} s: 0x{walker.Position.CellId:X8} ({walker.Position.Origin.X:0.00}, {walker.Position.Origin.Y:0.00}, {walker.Position.Origin.Z:0.00})"));
            }
        }
    }
}

/// <summary>The generator command's switch: skipped without <see cref="AutoGroundRunTests.Variable"/>, the dats or the pinned dump.</summary>
internal sealed class AutoGroundFactAttribute : FactAttribute
{
    public AutoGroundFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(AutoGroundRunTests.Variable)))
        {
            Skip = $"the generator command: set {AutoGroundRunTests.Variable}=arrival,home landblock[,kit ground]";
        }
        else if (!Lifestone.Data.Dat.DatSet.Exists())
        {
            Skip = "the generator command needs the retail dats";
        }
        else if (PinnedWorldSql.Zip() is null)
        {
            Skip = "the generator command needs the pinned world SQL dump under server/runtime/downloads of the main checkout";
        }
    }
}

/// <summary>The re-prove command's switch: skipped without <see cref="AutoGroundReprove.Variable"/> or the dats.</summary>
internal sealed class AutoGroundReproveFactAttribute : FactAttribute
{
    public AutoGroundReproveFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(AutoGroundReprove.Variable)))
        {
            Skip = $"the re-prove command: set {AutoGroundReprove.Variable} to a folder of generated grounds (tools\auto-ground.ps1 -Reprove)";
        }
        else if (!Lifestone.Data.Dat.DatSet.Exists())
        {
            Skip = "the re-prove command needs the retail dats";
        }
        else if (PinnedWorldSql.Zip() is null)
        {
            Skip = "the re-prove command needs the pinned world SQL dump under server/runtime/downloads of the main checkout: the way's walks stand the server's placed objects";
        }
    }
}

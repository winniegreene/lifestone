using System.Numerics;
using Lifestone.Client.Session.Grounds.Maps;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The spot ranking's later rules (M7 head start, docs/dungeon-maps.md), on a made-up dungeon of one generator (tick 60 s, delay 300 s): her rest for mana counts in her hour, the death animation in the respawn, slow kinds give way
/// when her hour is full, a friend that cannot see her room stays home, a jump she cannot clear and a walk in she does not survive keep a spot out, her walk in goes round a pack she does not survive, and a mixed pack's own
/// verdict replaces the share rule.
/// </summary>
public sealed class SpotRankingRulesTests
{
    private const uint Tusker = 236;
    private const uint Brute = 999;
    private const uint Slow = 777;
    private const uint Generator = 0x70001000;
    private const uint Spot = 0x57480142;
    private const uint Far = 0x57480106;
    private const uint Arrival = 0x57480210;

    private static SpotHer Her(SpotKill? tusker = null, float? flight = null, IReadOnlyDictionary<string, double>? packs = null) => new(
        "Someone",
        40,
        "a test",
        0.005,
        new Dictionary<uint, SpotKill>
        {
            [Tusker] = tusker ?? new(Tusker, "Female Tusker", 2000, 10, 40, null, [0, 0, 0.001, 0.2, 1, 1]),
            [Brute] = new(Brute, "Brute", 9000, 30, 40, null, [0.5, 1, 1, 1, 1, 1]),
            [Slow] = new(Slow, "Slow Golem", 2500, 100, 40, null, [0, 0, 0, 0, 0, 0]),
        })
    {
        JumpFlightMetres = flight,
        PackDeaths = packs ?? new Dictionary<string, double>(StringComparer.Ordinal),
    };

    private static MapSlot Slot(int id, uint wcid = Tusker, uint cell = Spot, IReadOnlyList<int>? alerts = null) =>
        new(id, Generator, wcid, wcid.ToString(System.Globalization.CultureInfo.InvariantCulture), 15, cell, new Vector3(id, 0, 0), false, alerts ?? []);

    private static MapCandidate Candidate(IReadOnlyList<int> lines, IReadOnlyList<int>? wakes = null, float? jump = null, IReadOnlyList<IReadOnlyList<int>>? approach = null) =>
        new(0, Spot, Vector3.Zero, [.. lines.Select(s => new MapLine(s, 30f, Clear: true))], wakes ?? [], [2f], [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f], 10f, 10f, jump, approach);

    /// <summary>A way of <paramref name="length"/> metres from one room to another, its points at the origin.</summary>
    private static MapWay Way(uint from, uint to, float length = 10f) => new("doorway", from, to, null, Vector3.Zero, [], length, 2f);

    private static DungeonMap Map(IReadOnlyList<MapSlot> slots, MapCandidate candidate, IReadOnlyList<MapRoom>? rooms = null, IReadOnlyList<MapWay>? ways = null) => new(
        new DungeonMapHeader("test-5748", "Test", DungeonMapJson.Version, 0x5748, Arrival, Vector3.Zero, 0.3f, null, null),
        [], [], [], rooms ?? [], ways ?? [Way(Arrival, Spot)], [], [], [], [],
        [new MapGenerator(Generator, 1, Spot, Vector3.Zero, 300, 60)],
        slots,
        [candidate],
        []);

    private static MapRoom Room(uint cell, params uint[] visible) => new(cell, "z 0", 100, Vector3.Zero, null, [], visible, false);

    private static double XpOf(DungeonMap map, SpotHer her) => SpotRanking.Rank(map, her).BestSpots.SingleOrDefault()?.XpPerHour ?? 0;

    /// <summary>Why the map's one candidate scores what it does for her.</summary>
    private static string Reason(DungeonMap map, SpotHer her) => SpotRanking.Score(map, her, map.Candidates[0]).Reason;

    [Fact]
    public void Her_rest_for_mana_counts_in_her_hour()
    {
        // 10 s a kill and 100 mana a kill at 10 mana a second at rest: 20 s of her time a kill. Thirty slots at ten kills an hour ask 6,000 s: 180 kills fit, 360,000 XP.
        var resting = new SpotKill(Tusker, "Female Tusker", 2000, 10, 40, null, [0, 0, 0.001, 0.2, 1, 1]) { ManaPerKill = 100, ManaPerSecond = 10 };
        var slots = Enumerable.Range(0, 30).Select(i => Slot(i)).ToArray();
        Assert.Equal(180 * 2000.0, XpOf(Map(slots, Candidate([.. slots.Select(s => s.Id)])), Her(resting)), 6);
        Assert.Equal(10.0, resting.RestSeconds());
        Assert.Null((resting with { ManaPerSecond = 0 }).RestSeconds()); // a cost she never gets back
    }

    [Fact]
    public void The_death_animation_counts_before_the_delay()
    {
        // 10 s, a 51 s death animation and the 300 s delay: 361 s, past the 360 s tick: the slot comes back at 420 s.
        var dying = new SpotKill(Tusker, "Female Tusker", 2000, 10, 40, null, [0, 0, 0.001, 0.2, 1, 1]) { DeathAnimSeconds = 51 };
        Assert.Equal(Math.Round(2000.0 * 3600 / 420), XpOf(Map([Slot(0)], Candidate([0])), Her(dying)));
    }

    [Fact]
    public void A_slow_kind_gives_way_when_her_hour_is_full()
    {
        // Thirty tuskers (200 XP a second of her time) fill her hour before a golem (25 XP a second) gets any of it.
        var slots = Enumerable.Range(0, 30).Select(i => Slot(i)).Append(Slot(30, Slow)).ToArray();
        var spot = Assert.Single(SpotRanking.Rank(Map(slots, Candidate([.. slots.Select(s => s.Id)])), Her(new SpotKill(Tusker, "Female Tusker", 2000, 20, 40, null, [0, 0, 0.001, 0.2, 1, 1]))).BestSpots);
        Assert.DoesNotContain(30, spot.Hits);
        Assert.Equal(180 * 2000.0, spot.XpPerHour, 6);
    }

    [Fact]
    public void A_friend_that_cannot_see_her_room_stays_home()
    {
        // Shooting slot 0 alerts three friends; in sight of her room they make four tuskers (a 0.2 death chance: no shot), out of sight they stay home and the shot is safe.
        var slots = new[] { Slot(0, alerts: [1, 2, 3]), Slot(1, cell: Far), Slot(2, cell: Far), Slot(3, cell: Far) };
        Assert.Equal(0, XpOf(Map(slots, Candidate([0]), [Room(Spot, Far), Room(Far, Spot)]), Her()));
        Assert.Equal(20000.0, XpOf(Map(slots, Candidate([0]), [Room(Spot), Room(Far)]), Her()));
    }

    [Fact]
    public void A_jump_she_cannot_clear_and_a_walk_in_she_does_not_survive_keep_a_spot_out()
    {
        MapWay[] jump = [Way(Arrival, Spot) with { Kind = "jump", NeedMetres = 10.75f }];
        Assert.Equal(0, XpOf(Map([Slot(0)], Candidate([0], jump: 10.75f), ways: jump), Her(flight: 10f)));
        Assert.Contains("behind a jump needing 10.75 m", Reason(Map([Slot(0)], Candidate([0], jump: 10.75f), ways: jump), Her(flight: 10f)), StringComparison.Ordinal);
        Assert.Equal(20000.0, XpOf(Map([Slot(0)], Candidate([0], jump: 10.75f), ways: jump), Her(flight: 11.5f)));

        // The only way in puts her where a Brute notices her (one is a 0.5 death chance): no spot; the same spot with a way in that meets nothing pays.
        MapWay[] brute = [Way(Arrival, Spot) with { Wakes = [1] }];
        Assert.Equal(0, XpOf(Map([Slot(0), Slot(1, Brute, Far)], Candidate([0], approach: [[1]]), ways: brute), Her()));
        Assert.Contains("unsafe on the walk in, every way round too", Reason(Map([Slot(0), Slot(1, Brute, Far)], Candidate([0], approach: [[1]]), ways: brute), Her()), StringComparison.Ordinal);
        Assert.Equal(20000.0, XpOf(Map([Slot(0), Slot(1, Brute, Far)], Candidate([0], approach: [])), Her()));
    }

    [Fact]
    public void A_walk_through_the_dungeon_to_one_of_its_portals_is_judged_as_her_walk_in()
    {
        // The only way to the portal's room puts her by a Brute (one is a 0.5 death chance): refused, naming the pack. With a way round that meets nothing, she walks it: 20 m, judged.
        var at = new Vector3(5, 0, 0);
        var brute = Map([Slot(0), Slot(1, Brute, Far)], Candidate([0]), ways: [Way(Arrival, Spot) with { Wakes = [1] }]) with { ArrivalWakes = [] };
        var refused = SpotRanking.Crossing(brute, Her(), Arrival, Vector3.Zero, Spot, at);
        Assert.StartsWith("the shortest walk meets 1 Brute at once are more than she survives entering 0x57480142", refused.Refused, StringComparison.Ordinal);
        Assert.Equal(-1f, refused.Metres);

        var round = brute with { Ways = [.. brute.Ways, Way(Arrival, Far), Way(Far, Spot)] };
        Assert.Equal(new MapCrossing(25f, null, null), SpotRanking.Crossing(round, Her(), Arrival, Vector3.Zero, Spot, at));

        // Where she lands is judged when the map read its pack: a Brute at the arrival refuses the walk at once. A landing the map read nothing at is said, and the ways are still judged.
        Assert.StartsWith("where she lands in 0x57480210: 1 Brute", SpotRanking.Crossing(round with { ArrivalWakes = [1] }, Her(), Arrival, Vector3.Zero, Spot, at).Refused, StringComparison.Ordinal);
        var elsewhere = SpotRanking.Crossing(round, Her(), Far, Vector3.Zero, Spot, at);
        Assert.Equal((15f, (string?)null), (elsewhere.Metres, elsewhere.Refused));
        Assert.Contains("0x57480106 is not its arrival", elsewhere.Unread, StringComparison.Ordinal);

        // Rooms the map's ways do not join: nothing is judged.
        var apart = SpotRanking.Crossing(round, Her(), Arrival, Vector3.Zero, 0x57480300, at);
        Assert.Equal((-1f, (string?)null), (apart.Metres, apart.Refused));
        Assert.Contains("do not join", apart.Unread, StringComparison.Ordinal);
    }

    [Fact]
    public void Her_walk_in_goes_round_a_pack_she_does_not_survive()
    {
        // The owner, 2026-11-20: the walk is routed by the spawns she fights. The short way in (10 m) puts her by a Brute; the long one (10 m to Far, 10 m on) meets nothing: she walks the long one, and the spot says so.
        MapWay[] ways = [Way(Arrival, Spot) with { Wakes = [1] }, Way(Arrival, Far), Way(Far, Spot)];
        var map = Map([Slot(0), Slot(1, Brute, Far)], Candidate([0], approach: [[1]]), ways: ways);
        var spot = Assert.Single(SpotRanking.Rank(map, Her()).BestSpots);
        Assert.Equal(20000.0, spot.XpPerHour);
        Assert.Equal([Arrival, Far, Spot], spot.Route);
        Assert.Equal(20f, spot.WalkMetres);
        Assert.Contains("20 m from the arrival (10 m more than the shortest, round packs she does not survive)", spot.Reason, StringComparison.Ordinal);

        // A pack she survives is walked through: one Tusker on the short way.
        MapWay[] tusker = [Way(Arrival, Spot) with { Wakes = [2] }, Way(Arrival, Far), Way(Far, Spot)];
        var through = Assert.Single(SpotRanking.Rank(Map([Slot(0), Slot(1, Brute, Far), Slot(2, Tusker, Far)], Candidate([0]), ways: tusker), Her()).BestSpots);
        Assert.Equal([Arrival, Spot], through.Route);

        // A pack where the arrival puts her that she does not survive keeps every spot out.
        Assert.Contains("unsafe at the arrival", Reason(map with { ArrivalWakes = [1] }, Her()), StringComparison.Ordinal);
    }

    [Fact]
    public void Packs_are_the_slots_that_reach_her_and_a_tick_brings_back_no_more_than_she_kills_in_it()
    {
        // A Brute in the next room notices her where she stands (one is a 0.5 death chance): no spot. When its straight chase is blocked (ISpotWorld.Chases), the line rule (the default) keeps it home and she stands
        // safe; the rooms rule sends it by the doorway that joins its room to hers, so no spot, but not by a leap (ACE's monsters do not jump).
        MapRoom[] rooms = [Room(Spot, Far), Room(Far, Spot), Room(Arrival)];
        var brute = Map([Slot(0), Slot(1, Brute, Far)], Candidate([0], wakes: [1]), rooms, [Way(Arrival, Spot), Way(Far, Spot), Way(Spot, Far)]);
        Assert.Equal(0, XpOf(brute, Her()));
        var blocked = brute with { Candidates = [brute.Candidates[0] with { Reaches = [0] }] };
        Assert.Equal(20000.0, XpOf(blocked, Her()));
        var byRooms = Her() with { ReachRule = PackReachRule.Rooms };
        Assert.Equal(0, XpOf(blocked, byRooms));
        Assert.Equal(20000.0, XpOf(blocked with { Ways = [Way(Arrival, Spot), Way(Far, Spot) with { Kind = "leap" }] }, byRooms));

        // Ten tuskers that all alert each other: a shot at one brings the ten. At 30 s a kill she kills two within the generator's 60 s tick, so three come back at once while she holds the spot (death 0.001 at three):
        // the spot pays. At 12 s a kill five fit in the tick, so six come back at once (death 1 at six): it does not.
        int[] ten = [.. Enumerable.Range(0, 10)];
        var map = Map([.. ten.Select(i => Slot(i, alerts: [.. ten.Where(j => j != i)]))], Candidate([0]));
        Assert.True(XpOf(map, Her(new SpotKill(Tusker, "Female Tusker", 2000, 30, 40, null, [0, 0, 0.001, 0.2, 1, 1]))) > 0);
        Assert.Equal(0, XpOf(map, Her(new SpotKill(Tusker, "Female Tusker", 2000, 12, 40, null, [0, 0, 0.001, 0.2, 1, 1]))));
    }

    [Fact]
    public void The_Brood_Hives_swarm_is_none_by_the_line_and_twelve_by_the_rooms_and_the_reason_names_both()
    {
        // The Olthoi Brood Hive 0x584B: the 12 Olthoi Swarm Eviscerators (23990) of the link generator 0x7584B14F (wcid 7923, RegenerationInterval 60 s) round cell 0x584B04AD, where Dora died under 11 of them. Their
        // landblock_instance rows (pinned world SQL v0.9.296); 23990's VisualAwarenessRange is 24 m (weenie_properties_float 31), it has no AuralAwarenessRange, so it hears at 24 m too, and its CreatureType is Olthoi (int 2 = 1).
        // Which notice her and which they call are the hive map's (dungeon-fit maps 4d3305a57547, candidate 524): five wake, seven come at the call. That map's straight chase reaches her from none of them.
        const uint Swarm = 23990, Hive = 0x7584B14F, Her04AD = 0x584B04AD;
        (uint Cell, float X, float Y)[] rows =
        [
            (0x584B04AF, 23.905f, -39.546f), (0x584B04B5, 29.169f, -43.865f), (0x584B04C7, 38.315f, -40.133f), (0x584B04C7, 39.865f, -37.291f), (0x584B04C7, 41.849f, -40.925f),
            (0x584B04CC, 39.426f, -54.152f), (0x584B04DA, 54.778f, -31.309f), (0x584B04DA, 51.381f, -29.722f), (0x584B04DC, 53.637f, -50.312f), (0x584B04DE, 45.26f, -50.309f),
            (0x584B04E0, 50f, -60f), (0x584B04E9, 60.274f, -38.648f),
        ];
        int[] woke = [0, 1, 2, 3, 4], called = [5, 6, 7, 8, 9, 10, 11];
        var slots = rows.Select((r, i) => new MapSlot(i, Hive, Swarm, "Olthoi Swarm Eviscerator", 115, r.Cell, new Vector3(r.X, r.Y, 0.005f), false, i < woke.Length ? called : [], -1, 180)).ToArray();
        var cells = rows.Select(r => r.Cell).Distinct().ToArray();

        // Each room joins hers by the map's doorways (here one each, both ways), and she sees them all.
        MapRoom[] rooms = [new(Her04AD, "z 0", 100, Vector3.Zero, null, [], cells, false), .. cells.Select(c => new MapRoom(c, "z 0", 100, Vector3.Zero, null, [], [Her04AD], false))];
        MapWay[] ways = [.. cells.SelectMany(c => new[] { Way(c, Her04AD), Way(Her04AD, c) })];
        var spot = new MapCandidate(0, Her04AD, new Vector3(23.5f, -30.5f, 0.005f), [new MapLine(0, 9.05f, Clear: true)], woke, [2f], [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f], 10f, 10f) { Reaches = [] };
        var map = new DungeonMap(
            new DungeonMapHeader("olthoi-brood-hive-584b", "Olthoi Brood Hive", DungeonMapJson.Version, 0x584B, Her04AD, new Vector3(23.5f, -30.5f, 0.005f), 0.3f, null, null),
            [], [], [], rooms, ways, [], [], [], [],
            [new MapGenerator(Hive, 7923, 0x584B04E5, new Vector3(60, -10, 0.005f), 180, 60)],
            slots,
            [spot],
            []);

        // Qwinnie at level 80 (dungeon-fit run 19b7a034bf12, kills.json): 13.26 s a kill, no death with one to six on her, healed.
        var her = new SpotHer("Qwinnie", 80, "a test", 0.01, new Dictionary<uint, SpotKill> { [Swarm] = new(Swarm, "Olthoi Swarm Eviscerator", 130000, 13.26, 66.8, 15, [0, 0, 0, 0, 0, 0]) });
        // The line rule (the default) judges none of them on her and pays; its reason sets the two packs side by side. The rooms rule judges all 12.
        Assert.Contains("(its pack where she stands 0 by the line, 12 by the rooms (line judged))", SpotRanking.Score(map, her, spot).Reason, StringComparison.Ordinal);
        var byRooms = her with { ReachRule = PackReachRule.Rooms };
        var asked = new List<string>();
        SpotRanking.Rank(map, byRooms, 10, asked);
        Assert.Contains("unsafe where she stands: 12 Olthoi Swarm Eviscerator at once", SpotRanking.Score(map, byRooms, spot).Reason, StringComparison.Ordinal);
        Assert.Contains("23990x12", asked);
    }

    [Fact]
    public void A_leg_in_a_room_across_a_wall_is_walked_as_the_plan_walks_it()
    {
        // The map lists the legs inside a room that a straight step would take through a plate's wall or a portal's clearance, as the runner's plan walks them (RoomGraph.RoomLegMetres). From the arrival to the way into the
        // spot's room: straight, 10 m in all; round the wall, 30 m to the way and its 10 m; with no way round, the walk goes by Far.
        MapWay[] ways = [Way(Arrival, Spot), Way(Arrival, Far), Way(Far, Spot)];
        var map = Map([Slot(0)], Candidate([0]), ways: ways);
        Assert.Equal([Arrival, Spot], Assert.Single(SpotRanking.Rank(map, Her()).BestSpots).Route);
        var round = Assert.Single(SpotRanking.Rank(map with { Legs = [new MapLeg(-1, 0, 30f)] }, Her()).BestSpots);
        Assert.Equal([Arrival, Far, Spot], round.Route); // 40 m straight on is longer than 20 m by Far
        var only = Assert.Single(SpotRanking.Rank(Map([Slot(0)], Candidate([0]), ways: [ways[0]]) with { Legs = [new MapLeg(-1, 0, 30f)] }, Her()).BestSpots);
        Assert.Equal(40f, only.WalkMetres);
        Assert.Equal([Arrival, Far, Spot], Assert.Single(SpotRanking.Rank(map with { Legs = [new MapLeg(-1, 0, null)] }, Her()).BestSpots).Route);
        Assert.Equal(0, XpOf(Map([Slot(0)], Candidate([0]), ways: [ways[0]]) with { Legs = [new MapLeg(-1, 0, null)] }, Her()));
    }

    [Fact]
    public void A_drop_whose_fall_kills_her_keeps_a_spot_out()
    {
        // ACE's falling damage (Player_Move.cs:247-276): a 12 m fall lands at 15.3 m/s, under the 15.75 m/s it starts at; 18 m lands at 18.8 m/s: (18.78 - 15.75) / 11.25 x 87.29 = 23.5; 60 m: 143.8.
        Assert.Equal(0, SpotRanking.FallDamage(12));
        Assert.Equal(23.5, SpotRanking.FallDamage(18), 1);
        Assert.Equal(143.8, SpotRanking.FallDamage(60), 1);

        var her = Her() with { MaxHealth = 100 };
        var behindDrop = new MapCandidate(0, Spot, Vector3.Zero, [new MapLine(0, 30f, Clear: true)], [], [2f], [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f], 10f, 10f, DropMetres: 60f);
        Assert.Equal(0, XpOf(Map([Slot(0)], behindDrop, ways: [Way(Arrival, Spot) with { Kind = "drop", DropMetres = 60f }]), her)); // 144 damage on 100 health
        Assert.Contains("the walk in drops 60 m", Reason(Map([Slot(0)], behindDrop, ways: [Way(Arrival, Spot) with { Kind = "drop", DropMetres = 60f }]), her), StringComparison.Ordinal);
        Assert.Equal(20000.0, XpOf(Map([Slot(0)], behindDrop with { DropMetres = 18f }, ways: [Way(Arrival, Spot) with { Kind = "drop", DropMetres = 18f }]), her)); // 23.5 damage: she lives
    }

    [Fact]
    public void More_of_one_kind_than_her_numbers_reach_waits_for_the_simulators_fight()
    {
        // Her one-kind numbers reach six; seven tuskers are asked of the simulator (fight-sim packs), not safe until it answers, then its verdict holds.
        var seven = Enumerable.Repeat(Tusker, 7).ToArray();
        var asked = new List<string>();
        Assert.Contains("not yet fought as a pack", SpotRanking.Judge(seven, Her(), asked), StringComparison.Ordinal);
        Assert.Equal(["236x7"], asked);
        Assert.True(SpotRanking.Survives(seven, Her(packs: new Dictionary<string, double> { ["236x7"] = 0.001 })));
        Assert.False(SpotRanking.Survives(seven, Her(packs: new Dictionary<string, double> { ["236x7"] = 0.2 })));
    }

    [Fact]
    public void A_kind_she_cannot_attack_fights_only_with_a_targeting_tactic()
    {
        // ACE wakes a creature that cannot be attacked only when it has a TargetingTactic (Creature.AlertMonster, Creature_Combat.cs:1129-1132): without one it stays out of the pack; with one she cannot kill it, so no pack with it is safe.
        const uint Statue = 555, Archer = 556;
        var kills = new Dictionary<uint, SpotKill>(Her().Kills)
        {
            [Statue] = new(Statue, "Statue", 0, null, null, null, [], Attackable: false),
            [Archer] = new(Archer, "Invisible Archer", 0, null, null, null, [], Attackable: false) { FightsUnharmed = true },
        };
        var her = Her() with { Kills = kills };
        Assert.True(SpotRanking.Survives([Tusker, Statue], her));
        Assert.Contains("cannot be attacked but attacks her", SpotRanking.Judge([Tusker, Archer], her), StringComparison.Ordinal);

        var read = SpotHer.FromJson("""{"character":"Someone","level":40,"source":"a test","death_bar":0.005,"creatures":[{"wcid":555,"name":"Statue","attackable":false,"targeting_tactic":0},{"wcid":556,"name":"Invisible Archer","attackable":false,"targeting_tactic":9}]}""");
        Assert.False(read.Kills[555].FightsUnharmed);
        Assert.True(read.Kills[556].FightsUnharmed);
    }

    [Fact]
    public void The_kills_file_quests_are_read_as_ACE_compares_them_and_absent_means_unknown()
    {
        // dungeon-fit: fight-sim kills writes the quests whose portals let her through (World.PortalQuests); ACE's QuestManager compares names ignoring case.
        var held = SpotHer.FromJson("""{"character":"Someone","level":70,"source":"a test","death_bar":0.01,"quests":["BlackSpearTemple_Flag"],"creatures":[]}""");
        Assert.NotNull(held.Quests);
        Assert.Contains("blackspeartemple_flag", held.Quests);
        Assert.DoesNotContain("FalatacotVault_Flag", held.Quests);

        // An older kills file has no quests: not known, so a quest-held way stays closed (SpotRun.ClosedToHer).
        Assert.Null(SpotHer.FromJson("""{"character":"Someone","level":70,"source":"a test","death_bar":0.005,"creatures":[]}""").Quests);
    }

    [Theory]
    [InlineData(0.025)]
    [InlineData(0.0)]
    public void Every_mix_that_can_come_back_at_once_is_judged_whatever_one_kinds_figure(double shadowAtThree)
    {
        // dungeon-fit, 2026-11-22 (docs/session.md section 179): the Colossus Foundry's statues, her figures of 13:26 UTC. A shot at a Shadow brings a Grievver, another Shadow and a Virindi; at 10, 28 and 42 s a kill two fit in the
        // 60 s tick, so three are on her at once: Grievver + Shadow + Virindi, or Shadow + Shadow + Virindi, or Grievver + Shadow + Shadow. The old rule judged the three hardest by each kind's own figure at three, so with the
        // morning's Shadow figure (0.025) it judged Shadow + Shadow + Virindi (1.0%, safe) and with the afternoon's (0) Grievver + Shadow + Virindi (1.5%, not safe). Now every mix is judged, so the figure does not matter.
        const uint Grievver = 19267, Shadow = 19270, Virindi = 19273;
        var her = new SpotHer("Someone", 73, "a test", 0.01, new Dictionary<uint, SpotKill>
        {
            [Grievver] = new(Grievver, "Grievver statue", 125000, 28, 60, null, [0, 0, 0.01, 0.025, 0.075, 0.51]),
            [Shadow] = new(Shadow, "Shadow statue", 500000, 42, 60, null, [0, 0, shadowAtThree, 0.04, 0.235, 0.775]),
            [Virindi] = new(Virindi, "Virindi statue", 125000, 10, 60, null, [0, 0.015, 0.125, 0.35, 0.74, 0.99]),
        });
        var map = Map([Slot(0, Shadow, alerts: [1, 2, 3]), Slot(1, Grievver), Slot(2, Shadow), Slot(3, Virindi)], Candidate([0]));

        // One pass asks the simulator for every mix.
        var asked = new List<string>();
        SpotRanking.Rank(map, her, 10, asked);
        Assert.Equal(["19267x1,19270x1,19273x1", "19267x1,19270x2", "19270x2,19273x1"], asked.Distinct().Order(StringComparer.Ordinal));

        var packs = new Dictionary<string, double>(StringComparer.Ordinal) { ["19267x1,19270x2"] = 0, ["19267x1,19270x1,19273x1"] = 0.015, ["19270x2,19273x1"] = 0.01 };
        Assert.Equal(0, XpOf(map, her with { PackDeaths = packs })); // one mix kills her more than 1 in 100: the slot is not hit
        packs["19267x1,19270x1,19273x1"] = 0.005;
        Assert.True(XpOf(map, her with { PackDeaths = packs }) > 0); // she survives every mix: it is
    }

    [Fact]
    public void A_mixed_packs_own_verdict_replaces_the_share_rule()
    {
        // Two tuskers and a golem: by the share rule 2/3 + 1/6 = 0.83, safe; the simulator's mixed fight says 1%: not safe. Asked once, by key.
        var slots = new[] { Slot(0, alerts: [1, 2]), Slot(1), Slot(2, Slow) };
        var asked = new List<string>();
        Assert.Equal(20000.0, SpotRanking.Rank(Map(slots, Candidate([0])), Her(), 10, asked).BestSpots.Single().XpPerHour);
        Assert.Equal(["236x2,777x1"], asked.Distinct());
        Assert.Equal(0, XpOf(Map(slots, Candidate([0])), Her(packs: new Dictionary<string, double> { ["236x2,777x1"] = 0.01 })));
        Assert.Equal("236x2,777x1", SpotRanking.PackKey([Slow, Tusker, Tusker]));
    }
}

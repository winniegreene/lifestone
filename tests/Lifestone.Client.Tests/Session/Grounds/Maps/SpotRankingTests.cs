using System.Numerics;
using Lifestone.Client.Session.Grounds.Maps;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds.Maps;

/// <summary>
/// The spot ranking's arithmetic (M7 head start, docs/dungeon-maps.md), on a made-up dungeon: one generator of tick 60 s and delay 300 s (the Tusker Burrow's), so a slot she kills in 10 s comes back at the first tick
/// strictly past 310 s, 60 x (floor(310 / 60) + 1) = 360 s, ten times an hour; the pack rule (a kind's count over the most she survives at once, summed, at most one); unsafe spots score nothing; one spot a room; a
/// generator's cap and random rows.
/// </summary>
public sealed class SpotRankingTests
{
    private const uint Tusker = 236;
    private const uint Brute = 999;
    private const uint Generator = 0x70001000;

    private static SpotHer Her(double secondsPerKill = 10, double reach = 40, double? boltSpeed = null, double[]? tuskerDeath = null) => new(
        "Someone",
        40,
        "a test",
        0.005,
        new Dictionary<uint, SpotKill>
        {
            [Tusker] = new(Tusker, "Female Tusker", 2000, secondsPerKill, reach, boltSpeed, tuskerDeath ?? [0, 0, 0.001, 0.2, 1, 1]),
            [Brute] = new(Brute, "Brute", 9000, 30, reach, boltSpeed, [0.5, 1, 1, 1, 1, 1]),
        });

    private static MapSlot Slot(int id, uint wcid = Tusker, IReadOnlyList<int>? alerts = null) => new(id, Generator, wcid, wcid == Tusker ? "Female Tusker" : "Brute", 15, 0x57480106, new Vector3(id, 0, 0), Scattered: false, alerts ?? []);

    private static MapCandidate Candidate(int id, uint cell, IReadOnlyList<int> lines, IReadOnlyList<int>? wakes = null, float metres = 30f) =>
        new(id, cell, new Vector3(0, id, 0), [.. lines.Select(s => new MapLine(s, metres, Clear: true))], wakes ?? [], [2f], [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f], 10f, 10f);

    private static DungeonMap Map(IReadOnlyList<MapSlot> slots, IReadOnlyList<MapCandidate> candidates, double? tick = 60, double? delay = 300, int? maxCreate = null) => new(
        new DungeonMapHeader("test-5748", "Test", DungeonMapJson.Version, 0x5748, 0x57480210, Vector3.Zero, 0.3f, null, null),
        [], [], [], [], [.. candidates.Select(c => c.Cell).Distinct().Select(c => new MapWay("doorway", 0x57480210, c, null, Vector3.Zero, [], 10f, 2f))], [], [], [], [], // best spots, parts, storeys, rooms, ways (one from the arrival into each candidate's room), closed, entries, exits, inner
        [new MapGenerator(Generator, 1, 0x57480106, Vector3.Zero, delay, tick, maxCreate)],
        slots,
        candidates,
        []);

    [Fact]
    public void A_slot_comes_back_on_the_first_tick_past_its_delay()
    {
        var ranked = SpotRanking.Rank(Map([Slot(0), Slot(1)], [Candidate(0, 0x57480142, [0, 1])]), Her());

        var best = Assert.Single(ranked.BestSpots);
        Assert.Equal(1, best.Rank);
        Assert.Equal(2 * 10 * 2000.0, best.XpPerHour); // two slots, ten kills an hour each, 2,000 a kill
        Assert.Equal([0, 1], best.Hits);
        Assert.Equal("Someone", ranked.Header.RankedFor?.Character);
    }

    [Fact]
    public void The_bolts_flight_counts_in_the_kill_and_can_cost_a_tick()
    {
        // 10 s a kill plus 30 m at 15 m/s is 12 s; with a 300 s delay the slot still comes back at 360 s. 57 s plus the 2 s flight is 359 s with the delay: 360; 58 s plus 2 s is exactly 360, which is not past the
        // tick (IsAvailable is strictly later), so the slot waits for the next: 420.
        Assert.Equal(20000.0, SpotRanking.Rank(Map([Slot(0)], [Candidate(0, 0x57480142, [0])]), Her(boltSpeed: 15)).BestSpots[0].XpPerHour);
        Assert.Equal(20000.0, SpotRanking.Rank(Map([Slot(0)], [Candidate(0, 0x57480142, [0])]), Her(secondsPerKill: 57, boltSpeed: 15)).BestSpots[0].XpPerHour);
        Assert.Equal(Math.Round(2000.0 * 3600 / 420), SpotRanking.Rank(Map([Slot(0)], [Candidate(0, 0x57480142, [0])]), Her(secondsPerKill: 58, boltSpeed: 15)).BestSpots[0].XpPerHour);
        Assert.Equal(420.0, SpotRanking.Returns(60, 360));
        Assert.Equal(360.0, SpotRanking.Returns(60, 359.9));
    }

    [Fact]
    public void Her_casting_cannot_pass_the_hour()
    {
        // 30 slots at ten kills an hour and 20 s a kill is 6,000 s of casting: every slot scaled to 3,600 / 6,000.
        var slots = Enumerable.Range(0, 30).Select(i => Slot(i)).ToArray();
        var ranked = SpotRanking.Rank(Map(slots, [Candidate(0, 0x57480142, [.. slots.Select(s => s.Id)])]), Her(secondsPerKill: 20));
        Assert.Equal(Math.Round(3600.0 / 20 * 2000), ranked.BestSpots[0].XpPerHour);
    }

    [Fact]
    public void A_slot_out_of_her_reach_or_with_no_tick_is_no_hit()
    {
        Assert.Empty(SpotRanking.Rank(Map([Slot(0)], [Candidate(0, 0x57480142, [0], metres: 50)]), Her(reach: 40)).BestSpots);
        Assert.Empty(SpotRanking.Rank(Map([Slot(0)], [Candidate(0, 0x57480142, [0])], tick: 0), Her()).BestSpots);
    }

    [Fact]
    public void A_place_with_a_shot_that_brings_a_pack_she_does_not_survive_scores_nothing()
    {
        // Shooting slot 0 wakes its three friends: four tuskers at once, a 0.2 death chance. The fight shoots whatever is in line, so the place with slot 0 in line is out, and the room's other place, with slot 4
        // alone in line, is its spot.
        var slots = new[] { Slot(0, alerts: [1, 2, 3]), Slot(1), Slot(2), Slot(3), Slot(4) };
        var map = Map(slots, [Candidate(0, 0x57480142, [0, 4]), Candidate(1, 0x57480142, [4])]);
        var unsafeShots = new List<int>();
        var both = SpotRanking.Score(map, Her(), map.Candidates[0], unsafeShots);
        Assert.Equal(0, both.XpPerHour);
        Assert.False(both.Survives);
        Assert.Contains("a bolt at 1 of the 2 creatures in a clear line brings a pack she is not judged to survive (1 Female Tusker)", both.Reason, StringComparison.Ordinal);
        Assert.Equal([0], unsafeShots);
        var best = Assert.Single(SpotRanking.Rank(map, Her()).BestSpots);
        Assert.Equal(1, best.Candidate);
        Assert.Equal([4], best.Hits);
    }

    [Fact]
    public void A_kind_she_does_not_win_against_alone_is_no_target_and_costs_the_place_nothing()
    {
        // One Brute is a 0.5 death chance: the fight leaves it be (a ground's avoid role), so a Brute in line that does not notice her does not make the place unsafe.
        var map = Map([Slot(0, Brute), Slot(1)], [Candidate(0, 0x57480142, [0, 1])]);
        Assert.Equal([1], Assert.Single(SpotRanking.Rank(map, Her()).BestSpots).Hits);
        Assert.False(SpotRanking.IsTarget(Her().Kills[Brute], 0.005));
        Assert.True(SpotRanking.IsTarget(Her().Kills[Tusker], 0.005));
    }

    [Fact]
    public void Her_seconds_between_kills_count_in_her_hour()
    {
        // 30 slots at ten kills an hour: 20 s a kill and 5 s between kills is 7,500 s of her time, so her hour holds 3,600 / 25 kills. A place with time to spare pays the same with or without them.
        var slots = Enumerable.Range(0, 30).Select(i => Slot(i)).ToArray();
        var paced = Her(secondsPerKill: 20) with { Pace = new SpotPace(5, 0, 1) };
        Assert.Equal(Math.Round(3600.0 / 25 * 2000), SpotRanking.Rank(Map(slots, [Candidate(0, 0x57480142, [.. slots.Select(s => s.Id)])]), paced).BestSpots[0].XpPerHour);
        Assert.Equal(2 * 10 * 2000.0, SpotRanking.Rank(Map([Slot(0), Slot(1)], [Candidate(0, 0x57480142, [0, 1])]), paced).BestSpots[0].XpPerHour);
    }

    /// <summary>Two rooms 11 m apart by the ways (a doorway each way, 10 m long and 1 m from the place it leaves), each with one place and its own slots: a round is 22 m.</summary>
    private static DungeonMap TwoRooms(int slotsARoom)
    {
        const uint A = 0x57480142, B = 0x5748013D;
        var slots = Enumerable.Range(0, 2 * slotsARoom).Select(i => Slot(i)).ToArray();
        var map = Map(slots, [Candidate(0, A, [.. Enumerable.Range(0, slotsARoom)]), Candidate(1, B, [.. Enumerable.Range(slotsARoom, slotsARoom)])]);
        return map with { Ways = [.. map.Ways, new MapWay("doorway", A, B, null, new Vector3(0, 1, 0), [], 10f, 2f), new MapWay("doorway", B, A, null, new Vector3(0, 0, 0), [], 10f, 2f)] };
    }

    [Fact]
    public void A_round_of_two_rooms_pays_both_when_her_time_at_one_is_to_spare()
    {
        // One slot a room, each back every 360 s: 20,000 an hour at either place, and her time there 10 s in 360. The round takes both: 40,000, the walking done in her idle time.
        var her = Her() with { RunMetresPerSecond = 5, Pace = new SpotPace(0, 2, 1) };
        var ranked = SpotRanking.Rank(TwoRooms(1), her, 10, null, out var tour);
        Assert.Equal(20000.0, ranked.BestSpots[0].XpPerHour);
        Assert.NotNull(tour);
        Assert.Equal(2, tour.Stops.Count);
        Assert.Equal(2, tour.Slots);
        Assert.Equal(40000.0, tour.XpPerHour, 0);
        Assert.Equal(tour.Stops[1].LegMetres + tour.Stops[0].LegMetres, tour.WalkMetres, 1);
    }

    [Fact]
    public void A_round_whose_walking_costs_more_than_it_brings_stays_at_the_best_spot()
    {
        // 30 slots a room at 20 s a kill: her hour at one place is full (180 kills). The round over both rooms kills the same 180 an hour less its walking, so the tour is the spot.
        var her = Her(secondsPerKill: 20) with { RunMetresPerSecond = 5, Pace = new SpotPace(0, 2, 1) };
        var ranked = SpotRanking.Rank(TwoRooms(30), her, 10, null, out var tour);
        Assert.NotNull(tour);
        Assert.Single(tour.Stops);
        Assert.Equal(ranked.BestSpots[0].XpPerHour, tour.XpPerHour);
    }

    [Fact]
    public void A_full_round_kills_every_slot_once_and_its_walking_is_its_metres_at_her_run_and_a_pause_a_leg()
    {
        // 20 slots a room, back every 360 s, 10 s a kill: at one place 200 kills an hour. The round's 40 kills take 400 s of her time, longer than the slots' 360 s, so every slot is back each round: the round is
        // 400 s and its walking, 22 m at 5 m/s and a 2 s pause before each of its two legs.
        var her = Her() with { RunMetresPerSecond = 5, Pace = new SpotPace(0, 2, 1) };
        _ = SpotRanking.Rank(TwoRooms(20), her, 10, null, out var tour);
        Assert.NotNull(tour);
        Assert.Equal(2, tour.Stops.Count);
        var walking = (tour.WalkMetres / 5) + (2 * 2);
        Assert.Equal(400 + walking, tour.RoundSeconds, 0);
        Assert.Equal(40 * 3600 / (400 + walking), tour.KillsPerHour, 0);
        Assert.InRange(tour.XpPerHour, (40 * 2000 * 3600 / (400 + walking)) - 1, (40 * 2000 * 3600 / (400 + walking)) + 1);
        Assert.Equal(22.0, tour.WalkMetres, 1);
    }

    /// <summary>
    /// A session (docs/rating.md, "A session on a ground"). A shot that brings four tuskers is refused at the pull's lines (0.2). One slot in line, back every 360 s at 10 s a kill, leaves her 350 s
    /// idle a kill, and the pack is judged after them. A round leaves her idle only while it walks: 8.4 s of walking over the 0.049 kills of a round, 170 s a kill, so its stops are judged again
    /// after those.
    /// </summary>
    [Theory]
    [InlineData(400.0, 0.0, 0.0)] // needs more idle than standing there gives: no shot
    [InlineData(200.0, 20000.0, 20000.0)] // standing gives it, a round does not: the round is the spot
    [InlineData(100.0, 20000.0, 40000.0)] // both give it
    public void The_idle_a_place_leaves_her_lifts_the_packs_of_her_shots_and_a_round_reads_its_own(double idleNeeded, double spot, double round)
    {
        const uint A = 0x57480142, B = 0x5748013D;
        MapSlot[] slots = [Slot(0, alerts: [2, 3, 4]), Slot(1, alerts: [5, 6, 7]), .. Enumerable.Range(2, 6).Select(i => Slot(i))];
        var map = Map(slots, [Candidate(0, A, [0]), Candidate(1, B, [1])]);
        map = map with { Ways = [.. map.Ways, new MapWay("doorway", A, B, null, new Vector3(0, 1, 0), [], 10f, 2f), new MapWay("doorway", B, A, null, new Vector3(0, 0, 0), [], 10f, 2f)] };
        var asked = new List<(string Key, double Idle)>();
        var her = Her() with
        {
            RunMetresPerSecond = 5,
            Pace = new SpotPace(0, 2, 1),
            PackDeathAfterIdle = (key, idle) =>
            {
                lock (asked)
                {
                    asked.Add((key, idle));
                }

                return idle >= idleNeeded ? 0.001 : 0.2;
            },
        };

        var ranked = SpotRanking.Rank(map, her, 10, null, out var tour);
        Assert.Equal(spot, ranked.BestSpots.Count == 0 ? 0 : ranked.BestSpots[0].XpPerHour);
        Assert.Equal(round, tour?.XpPerHour ?? 0, 0);
        Assert.All(asked, a => Assert.Equal("236x4", a.Key));
        Assert.Equal(idleNeeded > 350 ? [350.0] : [170.0, 350.0], asked.Select(a => Math.Round(a.Idle)).Distinct().Order());

        // numbers with no session (the simulator's files) are judged as before: four at once are 0.2
        Assert.Empty(SpotRanking.Rank(map, Her() with { RunMetresPerSecond = 5 }).BestSpots);
    }

    /// <summary>
    /// The best place, three slots, lies above a drop: there is no way back to it, so no round starts there. The two rooms below it, two slots each, close a round of four. It is found from the second best start on, and the spots stay as ranked.
    /// </summary>
    [Theory]
    [InlineData(1, 60000.0, 1)]
    [InlineData(2, 80000.0, 2)]
    [InlineData(9, 80000.0, 2)]
    public void A_round_is_the_best_of_the_starts_it_is_tried_from(int starts, double xpPerHour, int stops)
    {
        const uint A = 0x57480142, B = 0x5748013D, C = 0x57480150;
        var map = Map([.. Enumerable.Range(0, 7).Select(i => Slot(i))], [Candidate(0, A, [0, 1, 2]), Candidate(1, B, [3, 4]), Candidate(2, C, [5, 6])]);
        MapWay Way(uint from, uint to, int at) => new("doorway", from, to, null, new Vector3(0, at, 0), [], 10f, 2f);
        map = map with { Ways = [.. map.Ways, Way(A, B, 1), Way(B, C, 2), Way(C, B, 1)] };
        var her = Her() with { RunMetresPerSecond = 5, Pace = new SpotPace(0, 2, 1), TourStarts = starts };

        var ranked = SpotRanking.Rank(map, her, 1, null, out var tour);

        Assert.Equal((0, 60000.0), (Assert.Single(ranked.BestSpots).Candidate, ranked.BestSpots[0].XpPerHour));
        Assert.Equal((xpPerHour, stops), (Math.Round(tour!.XpPerHour), tour.Stops.Count));
    }

    [Fact]
    public void No_round_is_worked_out_without_her_run_speed()
    {
        _ = SpotRanking.Rank(TwoRooms(1), Her(), 10, null, out var tour);
        Assert.Null(tour);
    }

    [Fact]
    public void A_spot_whose_standing_pack_she_does_not_survive_scores_nothing()
    {
        var slots = new[] { Slot(0, Brute), Slot(1) };
        Assert.Empty(SpotRanking.Rank(Map(slots, [Candidate(0, 0x57480142, [1], wakes: [0])]), Her()).BestSpots); // the Brute notices her: one Brute is a 0.5 death chance
    }

    [Fact]
    public void Mixed_packs_add_their_shares()
    {
        var her = Her(tuskerDeath: [0, 0, 0, 0.2, 1, 1]); // three tuskers at most
        Assert.True(SpotRanking.Survives([Tusker, Tusker, Tusker], her));
        Assert.False(SpotRanking.Survives([Tusker, Tusker, Tusker, Tusker], her));
        Assert.False(SpotRanking.Survives([Tusker, Brute], her)); // she survives no Brute
        Assert.Equal(3, SpotRanking.MostAtOnce(her.Kills[Tusker], her.DeathBar));
    }

    [Fact]
    public void A_generator_brings_back_no_more_than_its_cap_and_random_rows_one_pick_a_tick()
    {
        // Three slots, ten kills an hour each: thirty. A cap of one standing at once allows ten; random rows on a 60 s tick allow sixty, so the cap rules; random rows on a 600 s tick allow six.
        var slots = new[] { Slot(0), Slot(1), Slot(2) };
        var candidate = Candidate(0, 0x57480142, [0, 1, 2]);
        Assert.Equal(30 * 2000.0, SpotRanking.Rank(Map(slots, [candidate]), Her()).BestSpots[0].XpPerHour);
        Assert.Equal(10 * 2000.0, SpotRanking.Rank(Map(slots, [candidate], maxCreate: 1), Her()).BestSpots[0].XpPerHour);
        var randomRows = slots.Select(s => s with { Probability = 0.33 }).ToArray();
        Assert.Equal(30 * 2000.0, SpotRanking.Rank(Map(randomRows, [candidate]), Her()).BestSpots[0].XpPerHour, 6); // 60 picks an hour on a 60 s tick: no cut
        Assert.Equal(6 * 2000.0, SpotRanking.Rank(Map(randomRows, [candidate], tick: 600, delay: 0), Her()).BestSpots[0].XpPerHour, 6); // one pick a 600 s tick
    }

    [Fact]
    public void A_kind_that_never_fights_is_no_pack_and_an_unknown_kind_is_not_safe()
    {
        var her = Her();
        var calm = new SpotHer(her.Character, her.Level, her.Source, her.DeathBar, new Dictionary<uint, SpotKill>(her.Kills) { [Brute] = new(Brute, "Brute", 0, null, null, null, [], Attackable: false) });
        Assert.True(SpotRanking.Survives([Tusker, Brute, Brute], calm));
        Assert.Contains("no numbers for creature 7", SpotRanking.Judge([Tusker, 7u], her), StringComparison.Ordinal);
    }

    [Fact]
    public void One_spot_a_room_best_first()
    {
        var slots = new[] { Slot(0), Slot(1), Slot(2) };
        var candidates = new[] { Candidate(0, 0x57480142, [0]), Candidate(1, 0x57480142, [0, 1]), Candidate(2, 0x5748013D, [0, 1, 2]) };
        var ranked = SpotRanking.Rank(Map(slots, candidates), Her());
        Assert.Equal([(1, 2), (2, 1)], ranked.BestSpots.Select(s => (s.Rank, s.Candidate)));
    }
}

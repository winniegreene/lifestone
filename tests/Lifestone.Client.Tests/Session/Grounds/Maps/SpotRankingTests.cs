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
    public void The_pack_a_shot_brings_must_be_one_she_survives()
    {
        // Shooting slot 0 wakes its three friends: four tuskers at once, a 0.2 death chance: no hit. Slot 4 has no friends: one tusker, safe.
        var slots = new[] { Slot(0, alerts: [1, 2, 3]), Slot(1), Slot(2), Slot(3), Slot(4) };
        var ranked = SpotRanking.Rank(Map(slots, [Candidate(0, 0x57480142, [0, 4])]), Her());
        Assert.Equal([4], ranked.BestSpots[0].Hits);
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

using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// M6 14 the crowded passage, from live ladder44 (the Crater Pathway 0x01A7, 2026-11-16 22:26:23-22:30:07 UTC): the walk to the Surface portal's front stood 457, 285, 268, 266, 255, 182, 165 m from it at its first seven stops and 95 m at
/// the eighth; the eight fight-backs made 4, 8, 3, 2, 1, 2, 3, 1 casts for as many kills. The old cap of 8 stops recalled her there; the rule fights on while she gains and kills, and retreats when she stalls or kills nothing; a stall while she kills is read over six stops.
/// </summary>
public sealed class WalkStopsTests
{
    private const int Window = AutopilotSettings.DefaultTriesBeforeMovingOn;

    private static readonly WalkStop[] Ladder44 =
    [
        new(457, 4, 4), new(285, 8, 8), new(268, 3, 3), new(266, 2, 2), new(255, 1, 1), new(182, 2, 2), new(165, 3, 3),
    ];

    [Fact]
    public void The_live_walk_that_gained_and_killed_at_every_stop_fights_on_at_its_eighth()
    {
        var v = WalkStops.Judge(Ladder44, 95, Window);
        Assert.False(v.Retreat, v.Why);
        Assert.StartsWith("gaining: 160 m on the goal over the last 3 stops by straight line, no route (255 m then, 95 m now), their fight-backs 6 kill(s) in 6 cast(s)", v.Why, StringComparison.Ordinal);
        Assert.False(WalkStops.Judge(Ladder44.Take(2).ToList(), 268, Window).Retreat); // fewer than three stops: nothing to judge
    }

    /// <summary>
    /// Sprint 18's walk to the Tusker Armory's front (lifestone.log 2026-11-24 02:49:55 to 02:51:59 UTC): she stood 228, 174, 135, 98, 106 and 108 m from it at stops 6 to 11 and 111 m at stop 12. The casts and kills a stop are fitted
    /// to the logged window sums (5 kills in 15 casts, then 6 in 11, then 6 in 11). The three-stop window read -13.3 m and recalled her while every fight-back killed.
    /// </summary>
    private static readonly WalkStop[] Sprint18Armory =
    [
        new(228, 7, 1), new(174, 4, 2), new(135, 4, 2), new(98, 3, 2), new(106, 4, 2), new(108, 4, 2),
    ];

    [Fact]
    public void A_walk_held_back_while_it_kills_fights_on_while_the_longer_window_gains()
    {
        var v = WalkStops.Judge(Sprint18Armory, 111, Window);
        Assert.False(v.Retreat, v.Why);
        Assert.StartsWith("held but winning: -13 m gained over the last 3 stops, 117 m over the last 6 by straight line, no route (228 m then, 111 m now)", v.Why, StringComparison.Ordinal);

        WalkStop[] early = [new(120, 2, 2), new(120.4, 1, 1), new(119.8, 2, 2)];
        Assert.False(WalkStops.Judge(early, 119.5, Window).Retreat); // a stall while killing, under six stops: she fights on
    }

    [Fact]
    public void A_walk_that_stalls_retreats()
    {
        WalkStop[] stuck = [new(120, 2, 2), new(120.4, 1, 1), new(119.8, 2, 2), new(120, 2, 2), new(120.4, 1, 1), new(119.8, 2, 2)];
        var v = WalkStops.Judge(stuck, 119.5, Window);
        Assert.True(v.Retreat);
        Assert.StartsWith("stalled: 0.5 m gained on the goal over the last 6 stops by straight line, no route", v.Why, StringComparison.Ordinal);

        WalkStop[] futile = [new(120, 2, 0), new(120.4, 1, 0), new(119.8, 2, 0)];
        Assert.StartsWith("stalled: 0.5 m gained on the goal over the last 3 stops by straight line, no route", WalkStops.Judge(futile, 119.5, Window).Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// The gain is read in route metres left when the stops know them. The bend-away row's straight line is Dora's walk to Tusker Lacuna's entry at its stall (lifestone.log 2026-12-03 23:16:05 UTC: 2020 m six stops back,
    /// 2172 m now; 2114 m and 2201 m at stop 6), a route the ground's walk proof puts at 4,623.9 m; its route metres are made up, falling 150 m a stop. The straight line alone retreated her there.
    /// </summary>
    public static TheoryData<string, WalkStop[], double, double?, bool, string> Measures => new()
    {
        {
            "a route that bends away: the straight line rises while the route left falls",
            [new(2020, 3, 2, 4100), new(2060, 4, 2, 3950), new(2114, 4, 2, 3800), new(2150, 3, 2, 3650), new(2190, 4, 2, 3500), new(2201, 3, 2, 3350)],
            2172, 3200, false,
            "gaining: 450 m on the goal over the last 3 stops by route metres left (3650 m then, 3200 m now)"
        },
        {
            // the walk to the portal of the Halls of the Lost Light (lifestone.log 2026-12-28 19:24:18 to 19:27:00 UTC); a stop's route metres are the length of the next plan found after it
            "a dungeon's winding way",
            [new(21, 6, 6, 399.7), new(16, 1, 1, 368.6), new(13, 2, 2, 368.6), new(36, 1, 1, 268), new(29, 3, 3, 253.2), new(36, 1, 1, 166.5), new(31, 1, 1, 76.4)],
            33, 70.3, false,
            "gaining: 183 m on the goal over the last 3 stops by route metres left (253 m then, 70 m now), their fight-backs 5 kill(s) in 5 cast(s)"
        },
        {
            "a real stall: the route left stays flat",
            [new(2000, 2, 2, 3000), new(2000.4, 1, 1, 3000.4), new(1999.8, 2, 2, 2999.8), new(2000, 2, 2, 3000), new(2000.4, 1, 1, 3000.4), new(1999.8, 2, 2, 2999.8)],
            1999.5, 2999.5, true,
            "stalled: 0.5 m gained on the goal over the last 6 stops by route metres left (3000 m then, 3000 m now; under 1 m)"
        },
        {
            "no route known: the straight line, which reads the bend as lost ground",
            [new(2020, 3, 2), new(2060, 4, 2), new(2114, 4, 2), new(2150, 3, 2), new(2190, 4, 2), new(2201, 3, 2)],
            2172, null, true,
            "stalled: -152 m gained on the goal over the last 6 stops by straight line, no route (2020 m then, 2172 m now; under 1 m)"
        },
        {
            "a route known now and not at the stop compared: the straight line",
            [new(2020, 3, 2), new(2060, 4, 2, 3950), new(2114, 4, 2, 3800), new(2150, 3, 2, 3650), new(2190, 4, 2, 3500), new(2201, 3, 2, 3350)],
            2172, 3200, true,
            "stalled: -152 m gained on the goal over the last 6 stops by straight line, no route"
        },
    };

    [Theory]
    [MemberData(nameof(Measures))]
    public void The_gain_is_read_in_route_metres_left_when_known(string row, WalkStop[] stops, double metresNow, double? routeNow, bool retreat, string why)
    {
        var v = WalkStops.Judge(stops, metresNow, Window, routeNow);
        Assert.True(v.Retreat == retreat, $"{row}: {v.Why}");
        Assert.StartsWith(why, v.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_walk_whose_fight_backs_kill_nothing_retreats_while_it_still_gains()
    {
        WalkStop[] futile = [new(300, 5, 0), new(250, 4, 0), new(200, 6, 0)];
        var v = WalkStops.Judge(futile, 150, Window);
        Assert.True(v.Retreat);
        Assert.Equal("not winning: the last 3 fight-backs made 15 cast(s) and no kill", v.Why);
    }

    /// <summary>The window is the caller's figure: at 2 two stops are judged and the long window is four, at 5 five and ten, and the default 3 reads as before.</summary>
    [Theory]
    [InlineData(2, 4)]
    [InlineData(3, 6)]
    [InlineData(5, 10)]
    public void The_window_is_the_figure_the_caller_passes_and_the_long_window_is_twice_it(int window, int longWindow)
    {
        Assert.Equal(longWindow, WalkStops.LongWindow(window));

        // a stall with nothing killed, at exactly the window's stops: judged at 2 and at 3, still too few to judge at 5
        WalkStop[] futile = [new(120, 2, 0), new(120.4, 1, 0), new(119.8, 2, 0)];
        var v = WalkStops.Judge(futile, 119.5, window);
        Assert.Equal(window <= futile.Length, v.Retreat);
        Assert.Contains(window <= futile.Length ? $"over the last {window} stops" : $"fewer than {window} stops to judge", v.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_window_under_one_is_refused_by_name()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WalkStops.Judge([], 100, 0));
    }
}

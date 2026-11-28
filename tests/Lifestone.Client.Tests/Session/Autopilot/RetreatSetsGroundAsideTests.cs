using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A trip out that retreated sets its ground aside instead of spending a recovery. Sprint 18 (lifestone.log 2026-11-24 02:52:14 and 02:56:14 UTC) stopped at level 77, 0 deaths,
/// after two retreats by recall from the Tusker Armory's approach spent the cycle's two recoveries.
/// </summary>
public sealed class RetreatSetsGroundAsideTests
{
    [Theory]
    [InlineData("failed:travel:rung-change:retreat:run:recall", true, "tusker-armory")] // sprint 18's stop
    [InlineData("failed:travel:rung-change:retreat:run:walked-back", true, "tusker-armory")]
    [InlineData("failed:travel:rung-change:retreat:run:recall", false, null)] // the last rung change was a way home: no route out
    [InlineData("failed:travel:rung-change:portal-hop:no-portal", true, null)] // not a retreat: the usual recovery
    [InlineData("failed:quest:tusks:retreat:losing-race", true, null)] // a quest's leave has its own road
    public void Only_a_trip_out_that_retreated_names_its_ground(string stop, bool routedOut, string? ground)
    {
        (string, string)? routeOut = routedOut ? ("tusker-armory", "by-facility-hub-barracks") : null;
        Assert.Equal(ground, AutopilotScenario.RetreatedOutGround(stop, routeOut));
    }

    [Fact]
    public void The_first_retreat_in_a_buff_cycle_is_tried_once_more_and_the_count_forgets_a_past_cycle()
    {
        var now = 0.0;
        var facts = new JourneyFacts { Clock = () => now };
        Assert.Equal(1, facts.NoteTripOutRetreat("tusker-armory"));
        Assert.True(1 < JourneyFacts.TripOutRetreatsBeforeSetAside); // the first is tried again
        Assert.Equal(1, facts.NoteTripOutRetreat("tusker-barracks")); // each ground its own count

        now = 600;
        Assert.Equal(2, facts.NoteTripOutRetreat("tusker-armory"));
        Assert.Equal(JourneyFacts.TripOutRetreatsBeforeSetAside, 2); // the second sets it aside

        now = 600 + SetAsides.CycleSeconds;
        Assert.Equal(1, facts.NoteTripOutRetreat("tusker-armory")); // a buff cycle on, the count starts again
    }

    [Fact]
    public void The_set_aside_stands_over_report_only_and_holds_the_ground()
    {
        var facts = new JourneyFacts();
        facts.SetAsideAfterRetreat("tusker-armory", "the trip out retreated", reportOnly: true);
        Assert.NotNull(facts.ApproachAbandonedOf("tusker-armory"));
        Assert.NotNull(facts.AbandonedOverReportOf("tusker-armory"));

        var held = new JourneyFacts();
        held.SetAsideAfterRetreat("tusker-armory", "the trip out retreated", reportOnly: false);
        Assert.NotNull(held.ApproachAbandonedOf("tusker-armory"));
        Assert.Null(held.AbandonedOverReportOf("tusker-armory"));
    }
}

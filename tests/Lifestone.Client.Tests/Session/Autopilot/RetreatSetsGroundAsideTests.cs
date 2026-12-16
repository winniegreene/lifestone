using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A trip out that retreated sets its ground aside at once instead of spending a recovery. Sprint 18 (lifestone.log 2026-11-24 02:52:14 and 02:56:14 UTC) stopped at level 77, 0 deaths,
/// after two retreats by recall from the Tusker Armory's approach spent the cycle's two recoveries. The run's act is <see cref="GroundFailureTests"/>.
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
    public void The_set_aside_stands_over_report_only_and_holds_the_ground()
    {
        var holds = new ApproachHolds();
        holds.GiveUp("tusker-armory", "the trip out retreated", overReport: true, kind: GroundFailure.TripOutRetreat);
        Assert.NotNull(holds.GivenUpOf("tusker-armory"));
        Assert.NotNull(holds.OverReportOf("tusker-armory"));

        var held = new ApproachHolds();
        held.GiveUp("tusker-armory", "the trip out retreated");
        Assert.NotNull(held.GivenUpOf("tusker-armory"));
        Assert.Null(held.OverReportOf("tusker-armory"));
    }
}

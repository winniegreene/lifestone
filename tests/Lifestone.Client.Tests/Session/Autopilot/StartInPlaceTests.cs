using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.LeaseLadderTests;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A run that starts on its hunt order's ground takes the order where she stands (docs/session.md section 54, "A start on the order's ground"): the rule's table, and the scenario over the scripted world, where the
/// run is built on her own rung's ground and she stands at the arrival of another.
/// </summary>
public sealed class StartInPlaceTests(ITestOutputHelper output)
{
    private static uint ArrivalOf(string ground) => GroundCatalog.Get(ground).ArrivalDestination().Location.Position.CellId;

    [Theory]
    // the order that waits names the ground she stands on: taken there, on a first run or a later one, a hostile near or not
    [InlineData(Quarters, Quarters, true, false, 0.0, StartInPlaceKind.TakeOrder, Quarters)]
    [InlineData(Quarters, Quarters, false, true, 99.0, StartInPlaceKind.TakeOrder, Quarters)]
    // the order names another ground: the recall home, as before
    [InlineData(Quarters, "tusker-holding", true, false, 0.0, StartInPlaceKind.RecallHome, null)]
    [InlineData(Quarters, "no-such-ground", true, false, 0.0, StartInPlaceKind.RecallHome, null)]
    // no order yet on a session's first run: the recall home waits, to its bound and no longer
    [InlineData(Quarters, null, true, false, 0.0, StartInPlaceKind.WaitForOrder, Quarters)]
    [InlineData(Quarters, null, true, false, StartInPlaceRule.OrderWaitSeconds - 0.1, StartInPlaceKind.WaitForOrder, Quarters)]
    [InlineData(Quarters, null, true, false, StartInPlaceRule.OrderWaitSeconds, StartInPlaceKind.RecallHome, Quarters)]
    // no order, and a run a rung move started or a hostile in reach: nothing is waited for
    [InlineData(Quarters, null, false, false, 0.0, StartInPlaceKind.RecallHome, Quarters)]
    [InlineData(Quarters, null, true, true, 0.0, StartInPlaceKind.RecallHome, Quarters)]
    public void The_rule_takes_an_order_for_the_ground_she_stands_on_and_waits_for_one_only_at_a_sessions_start(string standsOn, string? orderGround, bool firstRun, bool hostile, double waited, StartInPlaceKind kind, string? ground)
    {
        var verdict = StartInPlaceRule.Decide(ArrivalOf(standsOn), Abode, orderGround, firstRun, hostile, waited, GroundCatalog.All);

        Assert.Equal((kind, ground), (verdict.Kind, verdict.Ground?.Key));
        Assert.False(string.IsNullOrWhiteSpace(verdict.Why));
    }

    [Fact]
    public void A_cell_on_no_ground_an_order_may_name_recalls_home_at_once()
    {
        const uint Road = 0xC6A90012; // a landblock no profile lists
        Assert.DoesNotContain(GroundCatalog.All, g => g.InLandblocks(Road));

        Assert.Equal(StartInPlaceKind.RecallHome, StartInPlaceRule.Decide(Road, Abode, null, firstRun: true, hostile: false, 0, GroundCatalog.All).Kind);
    }

    [Fact]
    public void A_run_that_starts_on_its_hunt_orders_ground_takes_the_order_there_and_never_recalls_home()
    {
        var c = Climb(output);
        var arrival = GroundCatalog.Get(Quarters).ArrivalDestination().Location.Position;
        c.World.Trip.Vendor.StandAt(arrival.CellId, arrival.Local);
        Assert.Equal(AutopilotPlace.Elsewhere, AutopilotScenario.Classify(c.World.Trip.Vendor.State, GroundCatalog.Get(Abode)));
        c.Press();
        var order = Hunt("s1", Quarters, HuntUntilKind.Kills, 100);
        Assert.Null(c.Logic.Scenario!.AskOrder(order));

        c.Run(x => x.FightsOn(Quarters), frames: 4000);
        c.Print();

        Assert.True(c.FightsOn(Quarters), "she fights on the hunt's ground");
        Assert.Equal((ScenarioOrderState.Done, "lease-armed:" + Quarters, "start on its ground"), (order.State, order.Outcome, order.TakenAt));
        Assert.Equal([Abode, Quarters], c.Grounds); // the run built on her own rung, then the order's: one rung move, where she stands
        Assert.Empty(c.Stopped);
        var lines = c.Lines.ToList();
        Assert.Single(lines, l => l.StartsWith("autopilot start in place: check after: the lease of s1 is armed on " + Quarters, StringComparison.Ordinal));
        Assert.Equal([], lines.Where(l => l.Contains("-> travel", StringComparison.Ordinal) || l.Contains("recalls home", StringComparison.Ordinal) || l.Contains("station recall-home", StringComparison.Ordinal)).ToList());
    }

    [Fact]
    public void With_no_order_within_the_bound_she_recalls_home_as_before()
    {
        var c = Climb(output);
        var arrival = GroundCatalog.Get(Quarters).ArrivalDestination().Location.Position;
        c.World.Trip.Vendor.StandAt(arrival.CellId, arrival.Local);
        c.Press();

        c.Run(x => x.Lines.Any(l => l.Contains("known-state -> travel", StringComparison.Ordinal)), frames: 4000);
        c.Print();

        var lines = c.Lines.ToList();
        var waited = lines.FindIndex(l => l.StartsWith("autopilot start in place: check before", StringComparison.Ordinal) && l.Contains("the recall home waits up to", StringComparison.Ordinal));
        var over = lines.FindIndex(l => l.StartsWith("autopilot start in place: check before", StringComparison.Ordinal) && l.Contains("came within", StringComparison.Ordinal));
        var travel = lines.FindIndex(l => l.Contains("known-state -> travel", StringComparison.Ordinal));
        Assert.True(waited >= 0 && waited < over && over < travel, "the wait, its bound, then the recall home");
    }
}

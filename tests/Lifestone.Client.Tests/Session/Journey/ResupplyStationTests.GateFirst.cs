using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// <c>--autopilot-gate-first</c> (<see cref="Lifestone.Client.Session.Autopilot.GateFirstRule"/>): the counters' trip for the next rung's gate scrolls at level 10 on the Redoubt with Item Enchantment trained, the facts of the
/// 2,231 pyreal purse in <see cref="M6_sprint_at_level_10_the_burrow_gates_level_III_scrolls_call_the_learn_trip_from_the_whole_purse"/>: paid now, paid after the sale of what she carries, and not paid at all.
/// </summary>
public sealed partial class ResupplyStationTests
{
    [Fact]
    public void Gate_first_the_gates_scrolls_are_a_learn_trip_when_the_purse_pays_a_sale_trip_when_the_loot_does_and_none_when_neither_does()
    {
        var paid = new Home("holtburg-redoubt", 2_231, notes: false, description: GateClimber(10, 120));
        var now = new LogisticsCounters(paid.Ground, learnHolds: new LearnHolds()).GateScrollTrip(paid.Vendor.State, "burrow");
        Assert.Equal(LogisticsCause.Learn, now!.Value.Cause); // the whole purse pays the gate's own III and III
        Assert.Equal("burrow", now.Value.Learn!.Gate);

        var other = new LogisticsCounters(paid.Ground, learnHolds: new LearnHolds()).GateScrollTrip(paid.Vendor.State, "cave");
        Assert.Null(other); // the scrolls are the burrow gate's, not another rung's

        var poor = new Home("holtburg-redoubt", 1_500, notes: false, description: GateClimber(10, 120));
        Assert.Null(new LogisticsCounters(poor.Ground, learnHolds: new LearnHolds()).GateScrollTrip(poor.Vendor.State, "burrow")); // 1,500 pays neither the gate's III and III (2,000) nor holds the learn line, and she carries nothing to sell

        var carrying = new Home("holtburg-redoubt", 1_500, notes: false, description: GateClimber(10, 120));
        carrying.Own("Loot", 910_001, 0x80, 10_000);
        var counters = new LogisticsCounters(carrying.Ground, learnHolds: new LearnHolds());
        var sale = counters.GateScrollTrip(carrying.Vendor.State, "burrow");
        Assert.True(counters.CarriedSalePayout(carrying.Vendor.State) >= 500, $"payout {counters.CarriedSalePayout(carrying.Vendor.State)}"); // the 500 pyreals the purse lacks
        Assert.Equal(LogisticsCause.Sale, sale!.Value.Cause); // the trip sells first, and then buys the scrolls the purse with the payout pays
        Assert.True(sale.Value.SalePayout >= 500);
    }

    /// <summary>The owner's ruling (2026-12-10): the focus is paid before the gate's scrolls, so the gate-first trip happens only when the purse (after the sale) pays the focus's price and the gate's scrolls; else the gate stays held.</summary>
    [Fact]
    public void Gate_first_counts_the_focus_price_with_the_gates_scrolls()
    {
        Home Climber(int coins)
        {
            var home = new Home("holtburg-redoubt", coins, notes: false, description: GateClimber(10, 120));
            home.Vendor.State.Self.Name = MageTemplate.ClimberName;
            home.Vendor.State.Policy = Policies.Climber();
            return home;
        }

        var focusPrice = Climber(0).Ground.PriceOf(Artifice)!.Value;
        Assert.Equal(25_000, focusPrice);
        var gateScrolls = 2_000; // the gate's own III and III, as in the test above

        var short_ = Climber(2_231);
        Assert.Null(new LogisticsCounters(short_.Ground, learnHolds: new LearnHolds()).GateScrollTrip(short_.Vendor.State, "burrow")); // pays the scrolls, not the focus before them

        var onlyFocus = Climber(focusPrice + gateScrolls - 1);
        Assert.Null(new LogisticsCounters(onlyFocus.Ground, learnHolds: new LearnHolds()).GateScrollTrip(onlyFocus.Vendor.State, "burrow"));

        var both = Climber(focusPrice + gateScrolls);
        Assert.Equal(LogisticsCause.Learn, new LogisticsCounters(both.Ground, learnHolds: new LearnHolds()).GateScrollTrip(both.Vendor.State, "burrow")!.Value.Cause);

        var carrying = Climber(1_500);
        carrying.Own("Loot", 910_001, 0x80, 10_000);
        var counters = new LogisticsCounters(carrying.Ground, learnHolds: new LearnHolds());
        Assert.Null(counters.GateScrollTrip(carrying.Vendor.State, "burrow")); // a sale of this loot (CarriedSalePayout) does not reach the focus and the scrolls
    }
}

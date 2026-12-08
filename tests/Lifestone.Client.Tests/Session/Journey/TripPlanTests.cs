using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The trip's one plan (docs/session.md section 149): one logistics trip decides its ground, its learn plan and its sale once, and every visit it starts reads them. The learn plan's sequence is Qwinnie's of 2026-12-06
/// 19:20:20-19:25:35 UTC (<c>cache/m6/sprint/run-fresh-m6r5/one-window.log</c>: a trip from the Tusker Barracks, the rung moving her to the Tusker Armory, both hunted from Holtburg); the sale's is her trip of 2026-12-07
/// 11:51:43-11:54:42 UTC (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>: the Lodge's visit sold 68 to Renald, then the Burrow's visit walked back to him with 7 more).
/// </summary>
public sealed class TripPlanTests
{
    private const string Barracks = "tusker-barracks";
    private const string Armory = "tusker-armory";

    [Fact]
    public void A_rung_read_before_the_buys_makes_the_one_visit_the_next_grounds_and_it_plans_and_sells_once()
    {
        var plan = new TripPlan(Barracks);
        plan.MoveTo(Armory); // the read before the buys: level 52 moves her to the Armory (gate-open:armory, as the fight's read said at 19:11:04)
        Assert.Equal(Armory, plan.Decided);

        var armory = plan.Ask(Armory); // the trip's one visit is the Armory's
        Assert.True(armory.Plan);
        Assert.Equal(TripLearnKind.First, armory.Kind);
        Assert.Equal("learn: plan: the trip's one plan, for tusker-armory (m6-learn-plan-once)", armory.Line);
        Assert.Equal(Armory, plan.PlannedFor);
        Assert.Null(plan.TownAgain("Stonehold")); // the plan's one trip to Stonehold

        var sale = plan.Sale(Armory);
        Assert.True(sale.Sells);
        Assert.Equal("sale: the trip's one sale, by the keep of tusker-armory (m6-trip-sale-once)", sale.Line);

        // the buy-back after the bot's stop is over the same ground: no plan again and no sale again
        var buyBack = plan.Ask(Armory);
        Assert.False(buyBack.Plan);
        Assert.Equal(TripLearnKind.Made, buyBack.Kind);
        Assert.Equal("learn: plan: none again: the trip's plan was made for tusker-armory; a scroll payable or learnable only now waits for the next trip (m6-learn-plan-once)", buyBack.Line);
        var again = plan.Sale(Armory);
        Assert.False(again.Sells);
        Assert.Equal("sale: none again: the trip's sale was made in the visit over tusker-armory; what it kept waits for the next trip (m6-trip-sale-once)", again.Line);
    }

    [Fact]
    public void A_rung_that_moves_only_after_the_plan_plans_again_names_its_second_town_trip_and_makes_no_second_sale()
    {
        var plan = new TripPlan(Barracks);

        var first = plan.Ask(Barracks); // the read before the buys kept her: this visit plans and sells
        Assert.True(first.Plan);
        Assert.Equal(TripLearnKind.First, first.Kind);
        Assert.True(plan.Sale(Barracks).Sells);
        Assert.Null(plan.TownAgain("Stonehold"));

        plan.MoveTo(Armory); // the read after the buys, or after her pass, moves her: the visit's spells opened the gate
        var again = plan.Ask(Armory);
        Assert.True(again.Plan);
        Assert.Equal(TripLearnKind.RungMoved, again.Kind);
        Assert.Equal("learn: plan: again: the rung moved to tusker-armory after the trip's plan for tusker-barracks, so its scrolls are new to the trip (m6-learn-plan-once)", again.Line);
        Assert.Equal("learn: town trip: a second trip to Stonehold on this trip: the rung moved to tusker-armory after the plan for tusker-barracks, and its scrolls are learnable only now (m6-learn-plan-once)", plan.TownAgain("Stonehold"));
        Assert.Null(plan.TownAgain("Dryreach")); // another town is no second trip
        Assert.False(plan.Sale(Armory).Sells); // the Armory's visit buys; the trip's sale was the first visit's

        Assert.False(plan.Ask(Barracks).Plan); // the buy-back after it: none again
    }

    [Fact]
    public void Without_a_move_the_trips_visit_plans_once_and_a_second_town_trip_with_no_reason_is_loud()
    {
        var plan = new TripPlan(Barracks);

        Assert.Equal(TripLearnKind.First, plan.Ask(Barracks).Kind);
        Assert.Equal(TripLearnKind.Made, plan.Ask(Barracks).Kind);
        Assert.Null(plan.TownAgain("Stonehold"));
        Assert.StartsWith("WARNING: ", plan.TownAgain("Stonehold"), StringComparison.Ordinal);
    }
}

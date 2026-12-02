using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The counters over the buff plan (docs/session.md section 194.1): the keep of a component the full formula burns covers every planned cast; the session's first visit reads the plan's floor, a later one her measured use when it is
/// more. An account-only component (Mandrake) calls no trip at 0 and is never noted, a gate's buff burning it or not (docs/autopilot-rules.md, "Components: Prismatic Tapers and scarabs only"). The ground is the Holtburg Redoubt with the Mandrake line its profile kept at 1 with no trip or stop line before M6 D148 removed it, as in
/// the live fault (cache/m6/sprint/run-fresh/one-window.log, 20:22:23 UTC).
/// </summary>
public sealed partial class LogisticsCountersTests
{
    private static HuntingGround MandrakeRedoubt() => WithAccountLine(Redoubt, BurnPlanTests.MandrakeWcid, "Mandrake", 1, 0, 0);

    /// <summary>The needs of the live fault: the pass skipped Hermetic Link III for want of a Mandrake (one a cast), which is no longer noted, and the plan as stated.</summary>
    private static ComponentNeeds LinkShort(BurnPlan plan)
    {
        var needs = new ComponentNeeds();
        needs.StatePlan(plan);
        Assert.False(needs.Note(BurnPlanTests.MandrakeWcid, "Mandrake", "Hermetic Link", 1)); // a herb: she buys none
        return needs;
    }

    [Fact]
    public void The_keep_of_a_component_a_school_without_its_focus_burns_covers_the_planned_casts_and_the_first_visit_reads_the_floor()
    {
        var ground = MandrakeRedoubt();
        var line = ground.Supplies.Stock.Single(l => l.Wcid == BurnPlanTests.MandrakeWcid);
        Assert.Equal((1, 0, 0), (line.Keep, line.TripUnder, line.StopUnder)); // the line of the live fault

        var plan = BurnPlanTests.PlanOf(BurnPlanTests.LevelThree("Hermetic Link"));
        var needs = new ComponentNeeds();
        needs.StatePlan(plan);
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: needs);
        var index = IndexOf(counters, BurnPlanTests.MandrakeWcid);

        var said = counters.SizeBurns(); // the session's first visit: no measure of her use
        var floor = plan.FloorOf(BurnPlanTests.MandrakeWcid);
        Assert.True(floor > line.Keep);
        Assert.Equal(floor, counters.LineAt(index).Keep); // only skippable buffs burn it: the floor over no trip line
        Assert.Contains(said, s => s.Contains("stock: burn Mandrake (775)", StringComparison.Ordinal) && s.Contains("no measure of her use yet", StringComparison.Ordinal) && s.Contains("(m6-burn-keep)", StringComparison.Ordinal));

        Assert.True(needs.StateMeasured(BurnPlanTests.MandrakeWcid, BurnPlan.MeasuredKeep(use: 2, minutes: 16.9))); // the live log's use: 2 in 16.9 minutes
        counters.SizeBurns();
        Assert.Equal(BurnPlan.MeasuredKeep(2, 16.9), counters.LineAt(index).Keep); // her use over 75 minutes, more than the floor
        Assert.True(counters.LineAt(index).Keep > floor);

        needs.StatePlan(BurnPlan.Empty); // the Foci of Artifice bought: the plan burns no Mandrake
        counters.SizeBurns();
        Assert.Equal(line.Keep, counters.LineAt(index).Keep); // the profile's keep again
    }

    [Fact]
    public void An_account_only_component_a_skippable_buff_burns_calls_no_trip_at_none_held_and_is_no_short_for_the_note()
    {
        var ground = MandrakeRedoubt();
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: LinkShort(BurnPlanTests.PlanOf(BurnPlanTests.LevelThree("Hermetic Link"))));

        var verdict = counters.Check(new Pack(With(ground, BurnPlanTests.MandrakeWcid, 0), burden: 100).State);

        Assert.Equal(LogisticsKind.None, verdict.Kind);
        var index = IndexOf(counters, BurnPlanTests.MandrakeWcid);
        Assert.True(counters.IsSuspended(index)); // never bought: the buff waits on its school's focus, not on a trip
        Assert.Equal(0UL, counters.SkipShortMask);
        Assert.Empty(counters.SkipShort());
        Assert.Null(counters.UnderStop);
    }

    [Fact]
    public void A_gate_buffs_account_only_component_at_none_held_calls_no_trip_and_its_scarab_still_does()
    {
        var ground = MandrakeRedoubt();
        var gate = BurnPlanTests.PlanOf(BurnPlanTests.LevelThree("Hermetic Link"), gates: new HashSet<string> { "Hermetic Link" });
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: LinkShort(gate));

        var verdict = counters.Check(new Pack(With(ground, BurnPlanTests.MandrakeWcid, 0), burden: 100).State);

        Assert.Equal(LogisticsKind.None, verdict.Kind); // a gate's buff does not make a herb bought
        Assert.True(counters.IsSuspended(IndexOf(counters, BurnPlanTests.MandrakeWcid)));
        Assert.Equal(0UL, counters.SkipShortMask);

        var scarab = counters.Check(new Pack(With(ground, 686, 0), burden: 100).State); // the same formula's Copper Scarab, a foci slot: its profile line trips under 1
        Assert.Equal((LogisticsKind.Trip, LogisticsCause.StockLow, "stock:Copper Scarab"), (scarab.Kind, scarab.Cause, scarab.Trigger));
    }
}

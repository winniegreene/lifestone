using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The counters over the buff plan (docs/session.md section 194.1): the keep of a component the full formula burns covers every planned cast; the session's first visit reads the plan's floor, a later one her measured use when it is
/// more; a component only a skippable buff burns calls no trip at 0, and a gate's still does. The ground is the Holtburg Redoubt, whose profile keeps Mandrake at 1 with no trip or stop line (holtburg-redoubt.json), as in the live
/// fault (cache/m6/sprint/run-fresh/one-window.log, 20:22:23 UTC).
/// </summary>
public sealed partial class LogisticsCountersTests
{
    /// <summary>The needs of the live fault: the pass skipped Hermetic Link III for want of a Mandrake (one a cast), and the plan as stated.</summary>
    private static ComponentNeeds LinkShort(BurnPlan plan)
    {
        var needs = new ComponentNeeds();
        needs.StatePlan(plan);
        Assert.True(needs.Note(BurnPlanTests.MandrakeWcid, "Mandrake", "Hermetic Link", 1));
        return needs;
    }

    [Fact]
    public void The_keep_of_a_component_a_school_without_its_focus_burns_covers_the_planned_casts_and_the_first_visit_reads_the_floor()
    {
        var ground = Ground(Redoubt);
        var line = ground.Supplies.Stock.Single(l => l.Wcid == BurnPlanTests.MandrakeWcid);
        Assert.Equal((1, 0, 0), (line.Keep, line.TripUnder, line.StopUnder)); // the profile's line of the live fault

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
    public void A_component_only_a_skippable_buff_burns_calls_no_trip_at_none_held_and_is_named_for_the_note()
    {
        var ground = Ground(Redoubt);
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: LinkShort(BurnPlanTests.PlanOf(BurnPlanTests.LevelThree("Hermetic Link"))));

        var verdict = counters.Check(new Pack(With(ground, BurnPlanTests.MandrakeWcid, 0), burden: 100).State);

        Assert.Equal(LogisticsKind.None, verdict.Kind);
        var index = IndexOf(counters, BurnPlanTests.MandrakeWcid);
        Assert.True(counters.IsSkipOnly(index));
        Assert.Equal(1UL << index, counters.SkipShortMask);
        var (shortLine, held, buffs) = Assert.Single(counters.SkipShort());
        Assert.Equal(("Mandrake", 0, "Hermetic Link"), (shortLine.Name, held, Assert.Single(buffs)));
        Assert.Null(counters.UnderStop);

        counters.Check(new Pack(With(ground, BurnPlanTests.MandrakeWcid, counters.LineAt(index).Keep), burden: 100).State);
        Assert.Equal(0UL, counters.SkipShortMask); // bought to its keep: nothing short
    }

    [Fact]
    public void A_gate_buffs_component_at_none_held_still_calls_its_trip()
    {
        var ground = Ground(Redoubt);
        var gate = BurnPlanTests.PlanOf(BurnPlanTests.LevelThree("Hermetic Link"), gates: new HashSet<string> { "Hermetic Link" });
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: LinkShort(gate));

        var verdict = counters.Check(new Pack(With(ground, BurnPlanTests.MandrakeWcid, 0), burden: 100).State);

        Assert.Equal((LogisticsKind.Trip, LogisticsCause.StockLow, "stock:Mandrake"), (verdict.Kind, verdict.Cause, verdict.Trigger));
        Assert.False(counters.IsSkipOnly(IndexOf(counters, BurnPlanTests.MandrakeWcid)));
        Assert.Equal(0UL, counters.SkipShortMask);
    }
}

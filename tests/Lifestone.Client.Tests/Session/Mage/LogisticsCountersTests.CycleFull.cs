using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The cycle's full-pack trip (<see cref="LogisticsCause.CycleFull"/>), ruled 2026-12-13: the hour load's line rises over the cycle's minutes, then holds at its top, and the trip is called when the pack is full at that top
/// line, not at the hour. Scripted clock, scripted burden; the line's top is the ground's burden trip line (Tusker Temple 20-40: 150%).
/// </summary>
public sealed partial class LogisticsCountersTests
{
    private const string TempleKey = "tusker-temple-20-40";
    private const double CycleMinutes = 60;
    private const double AfterMinutes = (CycleMinutes + 1) * 60;

    private static (LogisticsCounters Counters, Pack Pack, CycleLoad Load) Cycle(int burdenPercent)
    {
        var ground = Ground(TempleKey);
        var counters = new LogisticsCounters(ground);
        Assert.Equal(150, counters.BurdenTripPercent);
        var capacity = new Pack(Stocked(ground)).Capacity;
        var pack = new Pack(Stocked(ground), burden: (uint)((long)capacity * burdenPercent / 100));
        var load = CycleLoad.For(pack.State);
        load.Begin(TempleKey, 0, capacity / 2, capacity, new CycleLoadSettings(true, CycleMinutes, 150), topPercent: 150);
        load.Apply(new ComfortVerdict(ComfortKind.Comfortable, "test"));
        return (counters, pack, load);
    }

    [Fact]
    public void Past_the_cycles_minutes_with_the_burden_under_the_top_line_and_nothing_turned_away_no_trip_is_called()
    {
        var (counters, pack, _) = Cycle(burdenPercent: 140);
        Assert.Equal(LogisticsKind.None, counters.Check(pack.State, cycleClock: AfterMinutes).Kind);
    }

    [Fact]
    public void A_burden_at_the_top_line_calls_the_trip_with_the_cycle_full_cause_and_a_plain_sentence()
    {
        var (counters, pack, _) = Cycle(burdenPercent: 150);
        var verdict = counters.Check(pack.State, cycleClock: AfterMinutes);
        Assert.Equal((LogisticsKind.Trip, LogisticsCause.CycleFull, "cycle-full"), (verdict.Kind, verdict.Cause, verdict.Trigger));
        Assert.True(verdict.IsSale); // a sale trip: the minimum stint and the sale's floor hold it as they hold the others
        Assert.Equal((counters.Burden, counters.Capacity, 150), (verdict.Held, verdict.Threshold, verdict.LinePercent));
        Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Selling to make room for loot ({verdict.BurdenPercent}% load, {verdict.LinePercent}% limit)."), AutopilotPlain.VerdictReason(in verdict));
    }

    [Fact]
    public void The_line_holds_at_the_top_after_the_minutes_and_the_trip_is_not_called_while_the_line_still_rises()
    {
        var (counters, pack, load) = Cycle(burdenPercent: 150);
        Assert.Null(load.TopLine(100, hasJumps: false, 30 * 60)); // half way: still rising
        Assert.Equal(LogisticsKind.None, counters.Check(pack.State, cycleClock: 30 * 60).Kind);
        Assert.Equal(150, load.TopLine(100, hasJumps: false, CycleMinutes * 60));
        Assert.Equal(150, load.TopLine(100, hasJumps: false, 10 * CycleMinutes * 60)); // holds, never past it
        Assert.Equal(LogisticsCause.CycleFull, counters.Check(pack.State, cycleClock: 10 * CycleMinutes * 60).Cause);
    }

    [Fact]
    public void Items_the_loot_turned_away_at_the_top_line_call_the_trip_and_the_same_items_before_it_do_not()
    {
        var (counters, pack, load) = Cycle(burdenPercent: 120);
        load.NoteLoadLeft(2, 100, hasJumps: false, 30 * 60); // while the line still rose
        Assert.Equal(0, load.LeftAtTop);
        Assert.Equal(LogisticsKind.None, counters.Check(pack.State, cycleClock: AfterMinutes).Kind);

        load.NoteLoadLeft(3, 100, hasJumps: false, AfterMinutes); // the fight's loot step, the line at its top
        Assert.Equal(3, load.LeftAtTop);
        Assert.Equal(LogisticsCause.CycleFull, counters.Check(pack.State, cycleClock: AfterMinutes).Cause);
        Assert.Equal(LogisticsKind.None, counters.Check(pack.State, cycleClock: null).Kind); // the old clocked trip asked instead: the counters call none
    }
}

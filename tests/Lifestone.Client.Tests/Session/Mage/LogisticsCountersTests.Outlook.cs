using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The stock lines' outlook (<see cref="LogisticsCounters.OutlookOf"/>): the one judgment the trip trigger acts on, readable line by line. Over the counters' own test states, the verdict's stock trip is the first line whose outlook
/// says it is due, at the count it was judged against; every other mark a check leaves (held back, at its floor, waiting for a trip) is the outlook's call. The session's reading twin judges each line as the deciding set does,
/// once the deciding set is told the kept potion's set-aside or a visit sizes its spares.
/// </summary>
public sealed partial class LogisticsCountersTests
{
    /// <summary>The verdict and every line's outlook agree with each other and with the counters' other reads.</summary>
    private static void OutlookAgrees(string where, LogisticsCounters counters, LogisticsVerdict verdict)
    {
        var due = Enumerable.Range(0, counters.LineCount).Where(i => counters.OutlookOf(i).Call == StockCall.Due).DefaultIfEmpty(-1).First();
        if (verdict.Cause == LogisticsCause.StockLow)
        {
            Assert.True(due >= 0, $"{where}: a stock trip for {verdict.Line?.Name} and no line due");
            var outlook = counters.OutlookOf(due);
            Assert.True(ReferenceEquals(verdict.Line, outlook.Line), $"{where}: the trip names {verdict.Line?.Name}, the first line due is {outlook.Line.Name}");
            Assert.Equal((verdict.Held, verdict.Threshold), (outlook.Held, outlook.Under));
        }
        else
        {
            Assert.True(due < 0, $"{where}: {verdict.Kind} {verdict.Cause}, and {(due < 0 ? string.Empty : counters.OutlookOf(due).Line.Name)} says due");
        }

        if (!counters.OutlookCounted)
        {
            return;
        }

        for (var i = 0; i < counters.LineCount; i++)
        {
            var outlook = counters.OutlookOf(i);
            Assert.Equal((counters.LineAt(i), counters.HeldOf(i), counters.LineAt(i).Keep), (outlook.Line, outlook.Held, outlook.Keep));
            Assert.Equal(counters.IsHeldBack(i), outlook.Call == StockCall.HeldBack);
            Assert.Equal(counters.HeldBackCoin(i), outlook.CoinWanted);
            Assert.Equal(counters.AtFloor(i), outlook.Call == StockCall.AtFloor);
            Assert.Equal((counters.SkipShortMask & (1UL << i)) != 0, outlook.Call == StockCall.WaitsForTrip);
            if (outlook.Rule is StockRule.Normal or StockRule.Fills or StockRule.KeptForRecall)
            {
                Assert.Equal(Math.Max(counters.TripUnderOf(i), counters.StopUnderOf(i)), outlook.Under);
                Assert.Equal(outlook.Held < outlook.Under, outlook.Call is StockCall.Due or StockCall.HeldBack);
            }
            else if (outlook.Rule is StockRule.Carried or StockRule.DrinksCovered or StockRule.AccountOnly)
            {
                Assert.Equal((0, StockCall.None), (outlook.Under, outlook.Call));
            }
        }
    }

    [Theory]
    [MemberData(nameof(Dungeons))]
    public void The_stock_trip_is_the_first_line_whose_outlook_is_due_at_the_count_it_was_judged_against(string key)
    {
        var ground = Ground(key);
        var floorOnly = ComponentFloor.FloorOnly(ground, FloorTable()).Keys.ToList();
        var trips = 0;
        foreach (var judged in States(ground))
        {
            var counters = new LogisticsCounters(ground, floorOnly);
            var verdict = counters.Check(judged.State);
            trips += verdict.Cause == LogisticsCause.StockLow ? 1 : 0;
            OutlookAgrees(judged.Name, counters, verdict);
        }

        Assert.True(trips > 0, "the states hold stock trips");
    }

    [Fact]
    public void The_kept_potions_outlook_is_kept_for_recall_and_judged_against_the_one_kept()
    {
        foreach (var (name, pack) in new[] { ("none held", KeptPotionPack(level: 25)), ("one held", KeptPotionPack(level: 25, manaPotions: 1)), ("the pound rule", KeptPotionPack(level: 32)) })
        {
            var counters = new LogisticsCounters(Ground(Quarters), learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
            OutlookAgrees(name, counters, counters.Check(pack.State));
        }
    }

    [Fact]
    public void The_reading_twin_judges_the_kept_potion_as_the_deciding_set_once_it_is_set_aside()
    {
        var ground = Ground(Quarters);
        var state = KeptPotionPack(level: 25).State;
        var desk = TripDesk.For(state);
        var deciding = desk.On(ground);
        deciding.KeptPotionAside = true; // the autopilot's check after a trip that did not bring it (AutopilotScenario.CountersVerdict)
        var verdict = deciding.Check(state);
        Assert.NotEqual(ManaPotion, verdict.Line?.Wcid ?? 0);
        var twin = desk.Reading(ground);
        twin.Check(state);

        SameOutlook("the kept potion set aside", deciding, twin);
        Assert.Equal(StockRule.DrinksCovered, twin.OutlookOf(IndexOf(twin, ManaPotion)).Rule);
    }

    [Fact]
    public void The_reading_twin_takes_the_spare_keeps_a_visit_sizes_whether_built_before_or_after()
    {
        var quarters = Ground(Quarters);
        var measure = new PackUseMeasure(20, new Dictionary<uint, int> { [CopperScarab] = 1 }, 0, 0, 0, 0, 0);
        foreach (var builtFirst in new[] { true, false })
        {
            var ground = quarters with { Supplies = quarters.Supplies with { Stock = [.. quarters.Supplies.Stock.Select(l => l.Wcid == CopperScarab ? l with { Keep = 2, TripUnder = 2, StopUnder = 2 } : l)] } }; // the spares' shape, as RunSevenWithACopperSpare
            var state = new Pack(With(ground, CopperScarab, 3), burden: 100).State;
            var desk = TripDesk.For(state);
            var deciding = desk.On(ground);
            var index = IndexOf(deciding, CopperScarab);
            Assert.True(deciding.IsSpareAt(index));
            if (builtFirst)
            {
                desk.Reading(ground).Check(state);
            }

            Assert.NotEmpty(desk.SizeSpares(ground, measure));
            Assert.Equal(LogisticsCounters.SpareKeep(deciding.ProfileLineAt(index), 1, 20), deciding.LineAt(index).Keep);
            deciding.Check(state);
            var twin = desk.Reading(ground);
            twin.Check(state);

            SameOutlook(builtFirst ? "the twin built before the sizing" : "the twin built after it", deciding, twin);
        }
    }

    private static void SameOutlook(string where, LogisticsCounters deciding, LogisticsCounters twin)
    {
        for (var i = 0; i < deciding.LineCount; i++)
        {
            Assert.True(deciding.OutlookOf(i) == twin.OutlookOf(i), $"{where}: {deciding.LineAt(i).Name}: the deciding set reads {deciding.OutlookOf(i)}, the twin {twin.OutlookOf(i)}");
        }
    }
}

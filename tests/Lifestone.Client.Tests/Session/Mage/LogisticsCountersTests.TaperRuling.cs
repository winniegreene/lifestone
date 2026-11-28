using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The owner's ruling of 2026-11-27 on the Prismatic Taper line (<see cref="TaperRuling"/>), on the Armory's stock (its own taper line keeps 850, trips under 300 and stops under 5): the ground's line while the
/// rule is the ground's (the option off) or a focus is missing; 750 / 25 with the bot and 1,500 / 25 once she buffs herself, with all four foci held; no trip for tapers over 50; and the keep no visit cuts.
/// </summary>
public sealed partial class LogisticsCountersTests
{
    private const string Armory = "tusker-armory";

    private static Pack ArmoryPack(int tapers, bool allFoci = true) =>
        new(With(Ground(Armory), PrismaticTaper, tapers), burden: 100, foci: allFoci ? GearKit.MageFociWcids : [.. GearKit.MageFociWcids.Take(3)]);

    [Theory]
    [InlineData(TaperRule.Ground, true, 850, 300, 299, true)]
    [InlineData(TaperRule.WithBot, false, 850, 300, 299, true)]
    [InlineData(TaperRule.WithBot, true, 750, 25, 299, false)]
    [InlineData(TaperRule.WithBot, true, 750, 25, 51, false)]
    [InlineData(TaperRule.WithBot, true, 750, 25, 24, true)]
    [InlineData(TaperRule.SelfBuffs, true, 1500, 25, 26, false)]
    [InlineData(TaperRule.SelfBuffs, true, 1500, 25, 24, true)]
    public void The_taper_line_is_the_rulings_with_every_focus_held(TaperRule rule, bool allFoci, int keep, int tripUnder, int held, bool trip)
    {
        var ground = Ground(Armory);
        var line = ground.Supplies.StockOf(PrismaticTaper)!;
        Assert.Equal((850, 300, 5), (line.Keep, line.TripUnder, line.StopUnder)); // the profile's, the ground rows' reference
        var pack = ArmoryPack(held, allFoci);
        BuffBotCover.For(pack.State).SetTapers(rule);
        var counters = new LogisticsCounters(ground);

        var verdict = counters.Check(pack.State);

        var i = counters.TaperIndex;
        Assert.Equal((keep, tripUnder, 5), (counters.LineAt(i).Keep, counters.LineAt(i).TripUnder, counters.LineAt(i).StopUnder));
        Assert.Equal(trip, verdict.Cause == LogisticsCause.StockLow && verdict.Line?.Wcid == PrismaticTaper);
        Assert.Equal(allFoci && rule != TaperRule.Ground ? keep : 0, counters.RuledKeepOf(i));
    }

    [Theory]
    [InlineData(TaperRule.SelfBuffs, true, 300, 1500, true)]
    [InlineData(TaperRule.SelfBuffs, false, 300, 25, false)]
    [InlineData(TaperRule.SelfBuffs, true, 1500, 1500, false)]
    [InlineData(TaperRule.Ground, true, 300, 850, true)]
    [InlineData(TaperRule.Ground, false, 300, 300, false)]
    public void A_hunt_until_tapers_sets_off_with_the_full_keep_past_the_never_trip_line(TaperRule rule, bool fill, int held, int tripUnder, bool trip)
    {
        var ground = Ground(Armory);
        var pack = ArmoryPack(held);
        var cover = BuffBotCover.For(pack.State);
        cover.SetTapers(rule);
        cover.SetFillTapers(fill);
        var counters = new LogisticsCounters(ground);

        var verdict = counters.Check(pack.State);

        var i = counters.TaperIndex;
        var own = rule == TaperRule.Ground ? 300 : 25; // the line's own trip line: the fill is read at the trip line, the line itself is unchanged
        Assert.Equal((fill, tripUnder, own), (counters.FillsTapers, counters.TripUnderOf(i), counters.LineAt(i).TripUnder));
        Assert.Equal(trip, verdict.Cause == LogisticsCause.StockLow && verdict.Line?.Wcid == PrismaticTaper);
        if (trip)
        {
            Assert.Equal(tripUnder, verdict.Threshold);
        }

        cover.SetFillTapers(false); // on its ground: the ruled line again
        counters.Check(pack.State);
        Assert.Equal((false, own), (counters.FillsTapers, counters.TripUnderOf(i)));
    }

    [Fact]
    public void The_ruled_keep_is_never_cut_and_the_purse_reads_it_and_the_ground_line_comes_back()
    {
        var ground = Ground(Armory);
        var pack = ArmoryPack(400);
        var cover = BuffBotCover.For(pack.State);
        cover.SetTapers(TaperRule.SelfBuffs);
        var counters = new LogisticsCounters(ground);
        counters.Check(pack.State);
        var i = counters.TaperIndex;

        Assert.False(counters.CutKeep(i, 200)); // the pack budget's cut: the ruling's 1,500 stands
        Assert.Equal(1500, counters.LineAt(i).Keep);
        Assert.Equal(25 + ((1500 - 25 + 1) / 2), LogisticsCounters.ClearOf(counters.LineAt(i))); // the purse check's clear count reads the ruled keep: 763

        cover.SetTapers(TaperRule.Ground); // the option turned off: the ground's line again
        counters.Check(pack.State);
        Assert.Equal(ground.Supplies.StockOf(PrismaticTaper), counters.LineAt(i));
        Assert.True(counters.CutKeep(i, 400)); // the ground's line is cut as before
    }

    [Fact]
    public void The_pack_budget_never_cuts_the_ruled_taper_keep()
    {
        PackLine Taper(int least) => new(PrismaticTaper, "Prismatic Taper", PackLineKind.Stock, 100, 1500, 25, 6, false, least);
        var measure = new PackUseMeasure(60, new Dictionary<uint, int> { [PrismaticTaper] = 300 }, 8_000, 8_000, 0, 0, 0); // 300 tapers burned and 8,000 burden of loot in an hour
        var bare = PackBudgetRule.Plan(19_650, 100, 12_000, 0, [Taper(0)], measure);
        var ruled = PackBudgetRule.Plan(19_650, 100, 12_000, 0, [Taper(1500)], measure);

        Assert.True(bare.KeepOf(PrismaticTaper) is { } cut && cut < 1500, bare.Summary());
        Assert.Null(ruled.KeepOf(PrismaticTaper)); // not cut
        Assert.Equal(1500, ruled.Cuts.Single().Target);
        Assert.Contains(ruled.HoldLines(), l => l.Contains("the taper ruling", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(1, 1000)]
    [InlineData(2, 1500)]
    public void A_ruled_taper_buy_goes_in_the_stacks_her_free_slots_carry(int freeSlots, int first)
    {
        // ACE makes a new stack of at most 1,000 tapers a bought row (weenie 20631, PropertyInt 11 MaxStackSize 1000, a read-only SELECT of ace_world) and refuses the whole buy when they outnumber her free slots
        var chunk = BuyChunks.Next(1500, n => 30L * n, 1_000_000, [], freeSlots, 1000);
        Assert.Equal(("coin", first), (chunk.Token, chunk.Count));
        Assert.Equal(freeSlots, BuyChunks.WareStacks(chunk.Count, 1000));
        Assert.Equal(("pack-full", 0), (BuyChunks.Next(1500, n => 30L * n, 1_000_000, [], 0, 1000) is var none ? (none.Token, none.Count) : default));
    }
}

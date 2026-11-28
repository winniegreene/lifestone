using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The owner's ruling of 2026-11-24 (docs/autopilot-rules.md, its line Fifty of every scarab; <see cref="ScarabStock"/>): 50 of every scarab her book burns, as the purse allows, topped up at every shop; never a trip of its own, never cut
/// by the pack budget, and a scarab her book does not burn is left as it was.
/// </summary>
public sealed partial class LogisticsCountersTests
{
    private const uint CopperScarab = 686;
    private const uint GoldScarab = 687;
    private const uint PyrealScarabWcid = 690;
    private const uint PlatinumScarab = 8897;
    private const uint Chorizite = 7581;

    /// <summary>What a book of Flame Bolt IV and V burns on the foci formula: the Silver and the Gold Scarab, the Prismatic Taper (component ids 4, 5 and 188, <c>ComponentWeenies</c>); and, as rows of the table, the fee's scarab and chorizite.</summary>
    private static ScarabStock BookOfFourAndFive() => ScarabStock.Of(new Dictionary<uint, int> { [SilverScarab] = 1, [GoldScarab] = 1, [PrismaticTaper] = 2, [PlatinumScarab] = 1, [Chorizite] = 1 });

    [Theory]
    [InlineData(SilverScarab, 20, true, 50)] // a burned scarab's keep 20 (tusker-abode.json) is raised to the stock
    [InlineData(GoldScarab, 100, true, 100)] // a keep over the stock (the Uziz line's 100) stays
    [InlineData(CopperScarab, 20, false, 20)] // a scarab her book does not burn: untouched
    [InlineData(PyrealScarabWcid, 100, false, 100)]
    [InlineData(PrismaticTaper, 850, false, 850)] // a foci slot, burned, but no scarab
    [InlineData(Chorizite, 10, false, 10)] // in the scarab-only formula (component 111), but no scarab
    [InlineData(PlatinumScarab, 100, false, 100)] // burned, but the buff bot's fee keeps its own (BuffBotFee)
    public void The_scarab_stock_covers_each_scarab_her_book_burns_at_fifty_and_never_lowers_a_keep(uint wcid, int keep, bool covered, int stockKeep)
    {
        var stock = BookOfFourAndFive();

        Assert.Equal((covered, stockKeep), (stock.Covers(wcid), stock.KeepOf(wcid, keep)));
        Assert.Equal(50, ScarabStock.Keep); // the owner's number (docs/autopilot-rules.md, its line Fifty of every scarab)
        Assert.False(ScarabStock.None.Covers(wcid));
    }

    [Fact]
    public void An_unread_book_raises_no_keep()
    {
        Assert.Same(ScarabStock.None, ScarabStock.Of(new Lifestone.Client.Session.Contracts.Spellbook(), new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>()));
    }

    /// <summary>The Abode with a trip share of 60%, so the buy list spends inside a budget (its profile names none: 100, no budget).</summary>
    private static HuntingGround AbodeAtShare(int percent)
    {
        var ground = Ground("tusker-abode");
        return ground with { Supplies = ground.Supplies with { Purse = ground.Supplies.Purse with { TripSpendPercent = percent } } };
    }

    /// <summary>The Abode's pack at the counters' keeps (a spare's one burn over its line among them) but for <paramref name="changes"/>, read by fresh counters with no pass's needs.</summary>
    private static (LogisticsCounters Counters, LogisticsVerdict Verdict) AbodeCounters(HuntingGround ground, params (uint Wcid, int Count)[] changes)
    {
        var counters = new LogisticsCounters(ground, componentNeeds: new ComponentNeeds());
        var stacks = Enumerable.Range(0, counters.LineCount).Select(counters.LineAt).Select(l => (l.Wcid, (uint)(changes.FirstOrDefault(c => c.Wcid == l.Wcid) is { Wcid: > 0 } c ? c.Count : l.Keep))).ToList();
        var verdict = counters.Check(new Pack(stacks, burden: 100).State);
        return (counters, verdict);
    }

    /// <summary>The least purse whose share is at least <paramref name="pyreals"/>.</summary>
    private static long PurseFor(long pyreals, int percent) => ((pyreals * 100) + percent - 1) / percent;

    [Theory]
    [InlineData(20, 50L * 338, 30)] // over the trip line 5, under the stock: the whole top-up when the share pays it (Silver Scarab 338, Cindrue's price in tusker-abode.json)
    [InlineData(20, 7L * 338, 7)] // a partial buy: the share pays 7 of the 30
    [InlineData(20, 0L, 0)] // a share that pays none buys none; the list is made all the same
    [InlineData(50, 50L * 338, 0)] // at the stock: nothing to top up
    public void Every_home_shop_tops_a_burned_scarab_up_to_the_stock_as_the_trip_share_allows(int held, long share, int bought)
    {
        var ground = AbodeAtShare(60);
        var (counters, verdict) = AbodeCounters(ground, (SilverScarab, held));
        var silver = counters.LineAt(IndexOf(counters, SilverScarab));
        Assert.Equal((20, 5), (silver.Keep, silver.TripUnder)); // the profile's line: the counters' keep and trip line are not raised
        Assert.NotEqual(LogisticsCause.StockLow, verdict.Cause); // under the stock is no trip of its own

        var list = ResupplyPlanner.BuyList(ground, counters, PurseFor(share, 60), called: null, scarabs: BookOfFourAndFive());

        Assert.Equal(bought, list.Where(b => b.Line.Wcid == SilverScarab).Sum(b => b.Count));
        Assert.All(list.Where(b => b.Line.Wcid == SilverScarab), b => Assert.Equal(ScarabStock.Keep, b.Line.Keep));
        Assert.DoesNotContain(list, b => b.Line.Wcid == CopperScarab); // her book does not burn it: at its keep 20, nothing is bought
        Assert.DoesNotContain(ResupplyPlanner.BuyList(ground, counters, PurseFor(share, 60)), b => b.Line.Wcid == SilverScarab); // with no stock, a line at its keep buys nothing
    }

    [Fact]
    public void The_scarab_top_up_comes_after_the_lines_before_it_in_the_trips_order()
    {
        var ground = AbodeAtShare(60);
        var (counters, _) = AbodeCounters(ground, (SilverScarab, 20), (ManaPotion, 50));
        var potions = 50L * ground.PriceOf(ManaPotion)!.Value; // the Mana Potion to its keep 100 (Thelnoth Cort, 230 each)

        var list = ResupplyPlanner.BuyList(ground, counters, PurseFor(potions + (3L * 338), 60), called: null, scarabs: BookOfFourAndFive());

        Assert.Equal(50, list.Single(b => b.Line.Wcid == ManaPotion).Count); // the drinks to their keep first
        Assert.Equal(3, list.Single(b => b.Line.Wcid == SilverScarab).Count); // then what is left goes to the scarabs
    }

    [Theory]
    [InlineData(10, true)] // the budget would cut the Silver Scarab under its stock keep: it stays, and the log names it
    [InlineData(60, false)] // held over the stock keep: no cut takes it under what she holds
    public void The_pack_budget_never_cuts_a_burned_scarab_under_its_stock_keep(int held, bool named)
    {
        var measure = new PackUseMeasure(30, new Dictionary<uint, int> { [SilverScarab] = 2, [PrismaticTaper] = 30 }, LootWanted: 0, LootKept: 0, LeftItems: 0, LeftBurden: 0, LeftValue: 0);
        PackLine Silver(int least) => new(SilverScarab, "Silver Scarab", PackLineKind.Stock, held, 50, 5, 4, Drink: false, Least: least);
        var taper = new PackLine(PrismaticTaper, "Prismatic Taper", PackLineKind.Stock, 400, 850, 300, 6, Drink: false);
        var gold = new PackLine(GoldScarab, "Gold Scarab", PackLineKind.Town, 60, 100, 40, 4, Drink: false, Least: 100);

        var free = PackBudgetRule.Plan(10_000, 100, burden: 9_000, saleBurden: 0, [Silver(0), taper, gold with { Least = 0 }], measure);
        var held_ = PackBudgetRule.Plan(10_000, 100, burden: 9_000, saleBurden: 0, [Silver(50), taper, gold], measure);

        Assert.True(free.Cuts.Single(c => c.Line.Wcid == SilverScarab).Target < Math.Max(held, 50) == named); // the budget alone would cut it
        Assert.Equal(Math.Max(held, 50), held_.Cuts.Single(c => c.Line.Wcid == SilverScarab).Target);
        Assert.Equal(100, held_.Cuts.Single(c => c.Line.Wcid == GoldScarab).Target); // Gold at 100 stays 100
        Assert.Null(held_.KeepOf(SilverScarab)); // no keep cut for the visit's buy list or the way out's stop
        Assert.Equal(named, held_.HoldLines().Any(l => l.Contains("Silver Scarab (688, Stock) stays at 50", StringComparison.Ordinal) && l.Contains(ScarabStock.Tag, StringComparison.Ordinal)));
        Assert.True(held_.Cuts.Single(c => c.Line.Wcid == PrismaticTaper).Target <= free.Cuts.Single(c => c.Line.Wcid == PrismaticTaper).Target); // the other wares give the burden the scarabs keep
    }

    private static readonly IReadOnlyList<TownStockLine> UzizScarabs = [.. Ground("tusker-cave").TownStock.Where(l => l.Town == "Uziz" && !l.FeeOnly)];

    [Theory]
    [InlineData(GoldScarab, 60, 100_000L, TownStockKind.Due, "top-up", 40)] // over its trip line 40, under its keep 100: the stop tops it up (Gold Scarab 775 at Sammam, TownStockScarabTests)
    [InlineData(GoldScarab, 30, 100_000L, TownStockKind.Due, "due", 70)] // under its trip line, as before
    [InlineData(GoldScarab, 100, 100_000L, TownStockKind.NotDue, "holds", 0)] // Gold at 100 stays 100: nothing to buy
    [InlineData(GoldScarab, 60, 7L * 775, TownStockKind.Due, "top-up", 7)] // a partial buy: the budget pays 7 of the 40
    [InlineData(GoldScarab, 60, 0L, TownStockKind.HeldBack, "purse", 0)] // none paid: no stop for it, said once, the way out goes on
    [InlineData(PyrealScarabWcid, 60, 100_000L, TownStockKind.NotDue, "holds", 0)] // a scarab her book does not burn keeps its trip line alone
    public void The_way_out_tops_up_a_burned_scarab_at_every_stop_as_the_budget_allows(uint wcid, int held, long budget, TownStockKind kind, string token, int count)
    {
        var lines = UzizScarabs.Where(l => l.Wcid == wcid).ToList();
        var verdict = Assert.Single(TownStock.Plan(lines, [held], budget, 0, 0, 0, _ => null, scarabs: BookOfFourAndFive()));

        Assert.Equal((kind, token, count), (verdict.Kind, verdict.Token, verdict.Count));
        Assert.Equal(count > 0 && count < 100 - held, verdict.Why.Contains("a partial buy", StringComparison.Ordinal));
    }

    [Fact]
    public void A_town_line_keeping_under_the_stock_is_raised_to_it_and_its_trip_line_stands()
    {
        var gold = UzizScarabs.Single(l => l.Wcid == GoldScarab) with { Keep = 20, TripUnder = 5 };

        var raised = Assert.Single(TownStock.Plan([gold], [30], 100_000, 0, 0, 0, _ => null, scarabs: BookOfFourAndFive()));
        var plain = Assert.Single(TownStock.Plan([gold], [30], 100_000, 0, 0, 0, _ => null));

        Assert.Equal((TownStockKind.Due, 20, 50, 5), (raised.Kind, raised.Count, raised.Line.Keep, raised.Line.TripUnder));
        Assert.Equal(TownStockKind.NotDue, plain.Kind); // with no stock, 30 over its trip line is no stop
    }
}

using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The hunt's stock through the home walk (<see cref="HuntStockRule"/>, the ruling of 2026-11-26): with the need of the errand that comes next stated (<see cref="HuntStockMemory.Stated"/>), the visit buys the Prismatic
/// Tapers to their trip line plus the need instead of 75 minutes of her use, the counters' keep comes back for the fight, and each cap is named with the chance the stock gives: burden (the load line) and money (the trip's
/// share of the purse). The need is the sprint's live case: 16 Pyreal Motes at 0.04, 439 tapers over 222 corpses (cache/m6/sprint/run-fresh-r2/step3-levelup.log, 2026-11-26 17:10:12 to 18:39:17 UTC).
/// </summary>
public sealed partial class ResupplyStationTests
{
    private static HuntStockNeed MoteNeed()
    {
        var atlan = QuestCatalog.All.First(q => q.Key == "atlan-wand");
        var hunt = atlan.Steps.First(s => s.Kind == QuestStepKind.HuntUntil);
        return HuntStockRule.Need("atlan-wand", hunt, 0, hunt.Carriers!.First(c => c.Wcid == 23082), "test", GearKit.PrismaticTaperWcid, "Prismatic Taper", new HuntBurn(439.0 / 222, true, "the sprint's first hunt"), 100)!;
    }

    /// <summary>A visit 54.5 minutes after the last, 317 tapers burned meanwhile (the live visit of 16:51 UTC), holding 481 tapers and no drink, with <paramref name="strength"/> and <paramref name="burden"/>.</summary>
    private static Home StockHome(int strength, int burden, int coins = 2_000_000, bool notes = true)
    {
        var description = new PlayerDescriptionMsg
        {
            IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, 60),
            Attributes = [new AttributeDesc(1, 0, (uint)strength, 0)],
        };
        var home = new Home(Barracks, coins, held: l => l.Wcid switch { GearKit.PrismaticTaperWcid => 481, FighterKit.PotionWcid or FighterKit.ManaPotionWcid => 0, _ => l.Keep }, notes: notes, description: description);
        home.Vendor.R.PrivateInt(PlayerInventory.EncumbranceProperty, burden);
        var room = PackRoomMemory.For(home.Vendor.State);
        var departed = home.Ground.Supplies.Stock.ToDictionary(l => l.Wcid, l => l.Wcid is FighterKit.PotionWcid or FighterKit.ManaPotionWcid ? 0 : l.Keep);
        departed[GearKit.PrismaticTaperWcid] = 798;
        room.Visited(-54.5 * 60, departed, new Dictionary<uint, int>());
        return home;
    }

    [Fact]
    public void The_visit_before_the_hunt_buys_the_tapers_to_their_trip_line_plus_the_need()
    {
        var home = StockHome(strength: 200, burden: 12_000); // a capacity of 30,000: the need fits
        var state = home.Vendor.State;
        var need = MoteNeed();
        HuntStockMemory.For(state).State(need);
        var run = home.Start(new ResupplyOptions(true, () => []));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1_200));

        var hold = run.PackBudget!.Errand!;
        Assert.Equal((1612, 1612), (hold.Want, hold.Least)); // its line 300 and the hunt's 1312
        Assert.False(hold.LoadCapped);
        var tapers = Assert.Single(run.BuyList, b => b.Line.Wcid == GearKit.PrismaticTaperWcid);
        Assert.Equal((1612, 1131), (tapers.Line.Keep, tapers.Count));
        Assert.Equal(1612, GearInventory.CountOf(state, [], GearKit.PrismaticTaperWcid));
        Assert.True(home.Logged("pack budget: errand stock (m6-hunt-stock): Prismatic Taper (20631) for the errand atlan-wand: its line 300 and the hunt's 1312 = 1612"), string.Join(" | ", home.Lines.Where(l => l.Contains("errand stock", StringComparison.Ordinal))));
        Assert.True(home.Logged("pack budget: Prismatic Taper: this visit buys to 1612 for the errand atlan-wand's hunt, over the keep 850 (held 481; m6-hunt-stock)"));
        var line = Assert.Single(home.Lines, l => l.Contains("resupply: errand stock (m6-hunt-stock): Prismatic Taper for the errand atlan-wand: ", StringComparison.Ordinal));
        Assert.Contains("663 corpses is the fewest with a chance of 0.99 or more of 16", line, StringComparison.Ordinal);
        Assert.Contains("held 481, the list buys 1131 to 1612: 663 corpses before the trip line, a chance of 0.99 of the 16 missing in one hunt", line, StringComparison.Ordinal);
        Assert.DoesNotContain("capped by", line, StringComparison.Ordinal);
        Assert.True(home.Logged("resupply: errand stock (m6-hunt-stock): check after: Prismatic Taper held 1612 for the errand atlan-wand: 663 corpses before its trip line 300, a chance of 0.99 of the 16 missing in one hunt"));

        var counters = Lifestone.Client.Session.Quartermaster.TripDesk.For(state).On(home.Ground);
        var index = Enumerable.Range(0, counters.LineCount).First(i => counters.LineAt(i).Wcid == GearKit.PrismaticTaperWcid);
        Assert.Equal(850, counters.LineAt(index).Keep); // the fight's counters read the profile's keep again
        Assert.Null(run.Failure);
    }

    [Fact]
    public void A_load_line_that_holds_fewer_caps_the_buy_by_name_with_the_chance_it_gives()
    {
        var home = StockHome(strength: 119, burden: 14_000); // a capacity of 17,850
        var state = home.Vendor.State;
        var need = MoteNeed();
        HuntStockMemory.For(state).State(need);
        var run = home.Start(new ResupplyOptions(true, () => []));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1_200));

        var budget = run.PackBudget!;
        var hold = budget.Errand!;
        Assert.True(hold.LoadCapped, string.Join(" | ", home.Lines.Where(l => l.Contains("pack budget", StringComparison.Ordinal))));
        Assert.InRange(hold.Least, 482, 1611);
        Assert.True(budget.Fixed + budget.Planned <= budget.Line);
        var held = GearInventory.CountOf(state, [], GearKit.PrismaticTaperWcid);
        Assert.Equal(hold.Least, held); // she buys what fits
        var lines = home.Lines.Where(l => l.Contains("resupply: errand stock (m6-hunt-stock): ", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, lines.Count); // the plan and the check after
        foreach (var line in lines)
        {
            Assert.Contains(FormattableString.Invariant($"a chance of {need.ChanceWith(held - 300):0.###} of the 16 missing in one hunt; capped by burden (the load line 17850 holds {hold.Fits} of the 1612 needed)"), line, StringComparison.Ordinal);
        }
        Assert.True(need.ChanceWith(held - 300) < 0.99);
        Assert.Null(run.Failure);
    }

    [Fact]
    public void A_purse_that_pays_fewer_caps_the_buy_by_name_too()
    {
        var home = StockHome(strength: 200, burden: 12_000, coins: 9_000, notes: false);
        var state = home.Vendor.State;
        HuntStockMemory.For(state).State(MoteNeed());
        var run = home.Start(new ResupplyOptions(true, () => []));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1_200));

        var need = MoteNeed();
        var held = GearInventory.CountOf(state, [], GearKit.PrismaticTaperWcid);
        Assert.Equal(781, held); // 9,000 pays 300 tapers at the profile's 30 (no Mana Potion is bought at level 60: over the potion rule's max level), 481 held + 300
        var line = Assert.Single(home.Lines, l => l.Contains("resupply: errand stock (m6-hunt-stock): check after: ", StringComparison.Ordinal));
        Assert.Contains(FormattableString.Invariant($"Prismatic Taper held 781 for the errand atlan-wand: {need.CorpsesWith(481)} corpses before its trip line 300, a chance of {need.ChanceWith(481):0.###} of the 16 missing in one hunt; 831 short of the target 1612: capped by money (the purse left, 0 pyreals, does not pay them at 30 each)"), line, StringComparison.Ordinal);
        Assert.True(need.ChanceWith(481) < 0.05);
        Assert.Null(run.Failure);
    }

    [Fact]
    public void With_no_need_stated_the_visit_buys_as_before()
    {
        var home = StockHome(strength: 200, burden: 12_000);
        var run = home.Start(new ResupplyOptions(true, () => []));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1_200));

        Assert.Null(run.PackBudget!.Errand);
        Assert.False(home.Logged("errand stock"));
        Assert.True(GearInventory.CountOf(home.Vendor.State, [], GearKit.PrismaticTaperWcid) <= 850);
    }
}

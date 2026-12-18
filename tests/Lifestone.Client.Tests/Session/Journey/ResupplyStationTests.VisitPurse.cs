using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Tests.Session.Quartermaster;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// A visit that arrives with a purse that cannot pay its buys (docs/autopilot-rules.md, "The town visit's order", the purse rule): the loot the armour math never weighs is sold first and pays the buys, the armour waits for the
/// outfit's answer, each store is walked to once. The Den's home town: Monyra the Jeweler buys gems, Shopkeeper Renald the Elder buys clothing, Archmage Cindrue sells the tapers and scarabs.
/// </summary>
public sealed partial class ResupplyStationTests
{
    /// <summary>The Den with the sprint ground's trip budget (60% of the purse): the profile of the Den itself spends the whole purse.</summary>
    private static Lifestone.Client.Session.Grounds.HuntingGround SprintDen() { var den = Lifestone.Client.Session.Grounds.GroundCatalog.Get(Den); return den with { Supplies = den.Supplies with { Purse = den.Supplies.Purse with { TripSpendPercent = 60 } } }; }

    private static IReadOnlyList<uint> SoldInOrder(Home home) => [.. home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item)];

    [Fact]
    public void A_near_empty_purse_sells_the_loot_the_armour_math_never_weighs_first_and_buys_every_stock_line_to_its_keep_with_the_coin()
    {
        var home = new Home(Den, 495, held: l => l.TripUnder - 1, notes: false, description: ReadBook(), ground: SprintDen());
        var gem = home.Own("Peridot", 9_301, GemType, 400_000);
        var cap = home.OwnPiece("Old Cap", 9_302, 0x1, 0x4000, 100); // armour: the outfit search weighs it, so it is sold after the answer and never before
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [gem, cap], Memory: home.Memory), MixedDenSpells);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 8_000));

        var names = run.WalkedTo.Select(v => v.Name).ToList();
        Assert.True("Monyra the Jeweler" == names[0], string.Join("\n", home.Lines.Where(l => l.Contains("town visit", StringComparison.Ordinal)))); // the buyer of the loot the armour math never weighs is the first stop
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
        Assert.True(home.Logged("does not pay the planned buys: 1 item(s) the armour math never weighs are sold first"));
        Assert.True(home.Logged("town visit: the route: 1. Monyra the Jeweler (free: sell the trade goods and weapons)"));
        var sold = SoldInOrder(home);
        Assert.Equal(gem, sold.First()); // before any armour
        Assert.DoesNotContain(cap, sold.TakeWhile(g => g != gem)); // no armour piece is sold before the gem's sale
        Assert.False(home.Vendor.State.Self.Inventory.Contains(gem));
        foreach (var line in home.Ground.Supplies.Stock.Where(l => home.Ground.VendorSelling(l.Wcid) is not null && l.Wcid != 20630))
        {
            Assert.True(GearInventory.CountOf(home.Vendor.State, [], line.Wcid) >= FromNone(line), $"{line.Name} is held {GearInventory.CountOf(home.Vendor.State, [], line.Wcid)}, keep {line.Keep}");
        }

        Assert.False(home.Logged("WARNING: town visit: check after"), string.Join("\n", home.Lines.Where(l => l.Contains("WARNING", StringComparison.Ordinal))));
    }

    [Fact]
    public void The_sprints_visit_a_purse_of_495_and_loot_worth_41665_brings_every_stock_line_to_its_trip_line_before_any_keep()
    {
        // The trip lines cost 6,000 (200 Prismatic Tapers at 30), 1,150 (5 Mana Potions at 230), 675, 280 and 676 (Copper, Lead and Silver Scarabs at 135, 14 and 338) and the other lines' wares: far under the 37,498 the gem brings (0.9 x 41,665, Monyra's buy price).
        var home = new Home(Den, 495, held: _ => 0, notes: false, description: ReadBook(), ground: SprintDen());
        var gem = home.Own("Peridot", 9_301, 0x800, 41_665);
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [gem], Memory: home.Memory), MixedDenSpells);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 8_000));

        Assert.Equal("Monyra the Jeweler", run.WalkedTo[0].Name);
        foreach (var line in home.Ground.Supplies.Stock.Where(l => home.Ground.VendorSelling(l.Wcid) is not null && l.Wcid != 20630))
        {
            Assert.True(GearInventory.CountOf(home.Vendor.State, [], line.Wcid) >= line.TripUnder, $"{line.Name} is held {GearInventory.CountOf(home.Vendor.State, [], line.Wcid)}, under its trip line {line.TripUnder}");
        }

        Assert.False(home.Logged("WARNING: town visit: check after"), string.Join("\n", home.Lines.Where(l => l.Contains("WARNING", StringComparison.Ordinal))));
        Assert.True(home.Logged("town visit: TODO(town-visit-rest-buys): Copper Scarab"));
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
    }
    [Fact]
    public void A_purse_the_loot_cannot_fill_buys_what_the_coin_pays_and_warns_by_name_what_is_still_under_its_trip_line()
    {
        var home = new Home(Den, 100, held: l => l.TripUnder - 1, notes: false, description: ReadBook(), ground: SprintDen()); // one of each line short: the trip lines cost more than the 280 pyreals of the purse and the gem
        var gem = home.Own("Peridot", 9_301, GemType, 200);
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [gem], Memory: home.Memory), MixedDenSpells);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 8_000));

        Assert.True(home.Logged("WARNING: town visit: check after: "));
        Assert.True(home.Logged("under its trip line"));
        Assert.True(home.Logged("TODO(town-visit-stock-short)"));
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
    }

    [Fact]
    public void The_town_stop_sells_the_same_loot_one_store_at_a_time_and_buys_nothing()
    {
        var home = new Home(Den, 495, held: l => l.TripUnder - 1, notes: false, description: ReadBook(), ground: SprintDen());
        var gem = home.Own("Peridot", 9_301, GemType, 41_665);
        var run = TownStop(home, MixedDenSpells);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 8_000));

        Assert.Equal(0, run.Bought);
        Assert.False(home.Vendor.State.Self.Inventory.Contains(gem));
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
        Assert.Equal(["Monyra the Jeweler"], run.WalkedTo.Select(v => v.Name));
    }

    [Fact]
    public void A_purse_still_short_after_the_trade_goods_waits_for_the_outfits_answer_sells_what_it_rejects_keeps_what_it_picks_and_buys_each_store_once()
    {
        // Holtburg's outskirts (trip budget 60%): Renald buys weapons (not weighed) and no jewellery; Monyra buys jewellery. A sword is the first kind, a plain ring and a necklace the second.
        var f = new FloorHome(coins: 495, notes: false, held: _ => 0);
        var state = f.Home.Vendor.State;
        var desk = OutfitScoreDesk.For(state);
        desk.Arm(GearJudgeMode.On, NullLogSink.Instance, () => 0, search: GearJudgeMode.On);
        desk.SearchTermsFrom = g => new OutfitTerms(GearJudgeMode.On, g.Key, OutfitSearchTests.SheetOf, OutfitSearchTests.Melee);
        f.Ints[f.Robe] = new() { [28] = 50, [107] = 1_000, [108] = 1_000 };
        f.Home.Vendor.R.Raw(AceM3Writers.PublicUpdatePropertyInt(200, f.Robe, 4, 0x17F00));
        var sword = f.Home.Own("Rusty Sword", 9_401, 0x1, 30_000);
        var ring = f.Home.OwnPiece("Plain Ring", 9_402, 0x60000, 0, 5_000); // jewellery with no spell: the answer does not pick it
        var necklace = f.Home.OwnPiece("Gold Necklace", 2367, 0x8000, 0, 100);
        f.Spells[necklace] = [OutfitSearchTests.MajorWar];
        f.Ints[necklace] = new() { [107] = 1_000, [108] = 1_000 };
        var spells = new Dictionary<uint, Lifestone.Data.Magic.SpellInfo> { [OutfitSearchTests.MajorWar] = WorldActionRig.Spell(OutfitSearchTests.MajorWar, DatReaderWriter.Enums.SpellType.Enchantment) with { Name = "Major War Magic Aptitude" } };
        var run = f.Home.Start(new ResupplyOptions(Loot: true, Gear: true, Memory: f.Home.Memory), spells, character: MageTemplate.ClimberName);

        var status = f.Run(run);

        var all = string.Join("\n", f.Home.Lines.Where(l => l.Contains("town visit", StringComparison.Ordinal) || l.Contains("outfit", StringComparison.Ordinal) || l.Contains("sale:", StringComparison.Ordinal)));
        Assert.True(status == ScenarioStatus.Succeeded, all);
        var order = f.Home.Lines.ToList();
        var answer = order.FindIndex(l => l.Contains("town visit: the outfit's answer is in", StringComparison.Ordinal));
        Assert.True(answer > 0, all);
        var sold = f.Home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item).ToList();
        Assert.True(sword == sold.First(), $"sword {sword:X} ring {ring:X} necklace {necklace:X} sold [{string.Join(",", sold.Select(g => g.ToString("X")))}]\n" + all);
        Assert.True(f.Home.Vendor.State.Self.Inventory.Contains(necklace), all); // what the answer picks is kept
        Assert.Contains(ring, sold); // what it rejects is sold, after the answer
        Assert.True(order.FindIndex(l => l.Contains("town visit: stop 1 of", StringComparison.Ordinal)) < answer, all);
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
    }
}

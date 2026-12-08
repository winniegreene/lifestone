using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The sale before an errand order holds the items the order names (<see cref="OrderSaleHolds"/>): a trip's sale never offers a weenie class a live hold names, and says why; a hold whose order ended holds nothing. The shirt and the
/// khanjar are the mixed pack's gear-loot (sold by the table), their weenies the mixed pack's own. A standing keep (<see cref="OrderKeeps"/>, docs/instructions.md section 4, "Pins and keeps") keeps its weenie from the sale, the
/// drink budget's cut and the gear return while it stands; a pin keeps its piece from the gear return.
/// </summary>
public sealed partial class ResupplyStationTests
{
    private const string HoldKey = "order.g9.1";

    private static (List<uint> Offered, Home Home, uint Shirt, uint Khanjar) HeldTrip(bool live)
    {
        var floor = new FloorHome(coins: 3_000);
        var home = floor.Home;
        var shirt = home.Own("Shirt", 130, ClothingType, 100);
        var khanjar = home.Own("Flaming Khanjar", 3828, 0x1, 2_740);
        OrderSaleHolds.For(home.Vendor.State).Hold(HoldKey, new HashSet<uint> { 130 }, () => live);
        var run = home.Start(new ResupplyOptions(true, () => [], Memory: home.Memory), MixedSpells, character: MageTemplate.ClimberName);
        Assert.Equal(ScenarioStatus.Succeeded, floor.Run(run));
        return ([.. home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item)], home, shirt, khanjar);
    }

    [Fact]
    public void The_sale_before_an_errand_order_never_offers_an_item_the_order_names()
    {
        var (offered, home, shirt, khanjar) = HeldTrip(live: true);

        Assert.DoesNotContain(shirt, offered);
        Assert.Contains(khanjar, offered); // no order names it: the table sells it
        Assert.Contains(home.Lines, l => l.Contains($"sale: 'Shirt' 0x{shirt:X8} is kept by an order (order item: the errand {HoldKey} names it", StringComparison.Ordinal));
    }

    [Fact]
    public void A_hold_whose_order_ended_holds_nothing_from_the_sale()
    {
        var (offered, _, shirt, khanjar) = HeldTrip(live: false);

        Assert.Contains(shirt, offered);
        Assert.Contains(khanjar, offered);
    }

    /// <summary>States the session's keeps as the run's read does: each weenie class with its reason, at a revision.</summary>
    private static void Keep(GameState state, long revision, params uint[] wcids) =>
        OrderKeeps.For(state).State(wcids.ToDictionary(w => w, w => string.Create(CultureInfo.InvariantCulture, $"keep {w} (1) by o1")), revision);

    private static (List<uint> Offered, Home Home, uint Shirt, uint Khanjar) KeptTrip(Action<GameState> policy)
    {
        var floor = new FloorHome(coins: 3_000);
        var home = floor.Home;
        var shirt = home.Own("Shirt", 130, ClothingType, 100);
        var khanjar = home.Own("Flaming Khanjar", 3828, 0x1, 2_740);
        policy(home.Vendor.State);
        var run = home.Start(new ResupplyOptions(true, () => [], Memory: home.Memory), MixedSpells, character: MageTemplate.ClimberName);
        Assert.Equal(ScenarioStatus.Succeeded, floor.Run(run));
        return ([.. home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item)], home, shirt, khanjar);
    }

    [Fact]
    public void A_standing_keep_keeps_its_weenie_from_the_trips_sale_says_why_and_notes_nothing_in_the_sale_memory()
    {
        var (offered, home, shirt, khanjar) = KeptTrip(state => Keep(state, 1, 130));

        Assert.DoesNotContain(shirt, offered);
        Assert.Contains(khanjar, offered); // no keep names it: the table sells it
        Assert.Contains(home.Lines, l => l.Contains($"sale: 'Shirt' 0x{shirt:X8} is kept by an order (keep 130 (1) by o1): not offered", StringComparison.Ordinal));
        Assert.DoesNotContain(shirt, home.Memory.KeptAside); // the keep is the policy's: it ends with the keep, not with the session
    }

    [Fact]
    public void A_keep_that_ended_keeps_nothing_from_the_sale()
    {
        var (offered, _, shirt, khanjar) = KeptTrip(state =>
        {
            Keep(state, 1, 130);
            Keep(state, 2); // the next read found it ended
        });

        Assert.Contains(shirt, offered);
        Assert.Contains(khanjar, offered);
    }

    [Fact]
    public void A_kept_drink_over_the_budgets_cut_keeps_every_stack_and_the_other_drinks_are_still_cut()
    {
        // The pack room's live shape (ResupplyStationTests.PackRoom.cs, its first test) with a keep on the Health Tincture: its 21 stay whole; the other drinks are cut as there.
        var description = new PlayerDescriptionMsg
        {
            IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, 66),
            Attributes = [new AttributeDesc(1, 0, 119, 0)],
        };
        var home = new Home(Barracks, 2_000_000, held: l => l.Wcid switch { GearKit.PrismaticTaperWcid => 333, FighterKit.PotionWcid or FighterKit.ManaPotionWcid => 0, _ => l.Keep }, description: description);
        home.Own("Potion of Healing", FighterKit.PotionWcid, MiscType, 33 * 170, stack: 33, maxStack: 100);
        home.Own("Mana Potion", FighterKit.ManaPotionWcid, MiscType, 100 * 170, stack: 100, maxStack: 100);
        var oneTincture = home.Own("Health Tincture", HealthDrinks.TinctureWcid, MiscType, 500, stack: 1, maxStack: 100);
        var tinctures = home.Own("Health Tincture", HealthDrinks.TinctureWcid, MiscType, 20 * 500, stack: 20, maxStack: 100);
        home.Own("Mana Tincture", ManaDrinks.TinctureWcid, MiscType, 29 * 500, stack: 29, maxStack: 100);
        home.Own("Health Elixir", HealthElixirWcid, MiscType, 9 * 300, stack: 9, maxStack: 100);
        home.Own("Gold Scarab", 687, MiscType, 100, stack: 100, maxStack: 100);
        home.Own("Pyreal Scarab", 690, MiscType, 95, stack: 95, maxStack: 100);
        home.Own("Chainmail Sleeves", 99_002, MiscType, 2_000);
        home.Vendor.R.PrivateInt(PlayerInventory.EncumbranceProperty, 17_776);
        var state = home.Vendor.State;
        var room = PackRoomMemory.For(state);
        var departed = home.Ground.Supplies.Stock.ToDictionary(l => l.Wcid, l => l.Keep);
        departed[GearKit.PrismaticTaperWcid] = 850;
        departed[FighterKit.PotionWcid] = 33;
        departed[HealthDrinks.TinctureWcid] = 21;
        departed[ManaDrinks.TinctureWcid] = 29;
        departed[687] = 100;
        departed[690] = 95;
        room.Visited(-57 * 60, departed, new Dictionary<uint, int>());
        room.NoteLoot(leftItems: 338, leftValue: 2_112_938, leftBurden: 132_036, keptBurden: 3_735);
        var spells = new Dictionary<uint, SpellInfo>();
        var surplusBefore = SaleContext.For(state, home.Ground, null, spells).DrinkSurplus(oneTincture);
        Keep(state, 1, HealthDrinks.TinctureWcid);
        var surplusKept = SaleContext.For(state, home.Ground, null, spells).DrinkSurplus(oneTincture);
        var run = home.Start(new ResupplyOptions(true, () => []));

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1_200));

        Assert.Equal((true, false), (surplusBefore, surplusKept)); // outside a trip the same: the budget's surplus leaves a kept drink out
        int Held(uint wcid) => GearInventory.CountOf(state, [], wcid);
        Assert.True(state.Self.Inventory.Contains(oneTincture) && state.Self.Inventory.Contains(tinctures));
        Assert.Equal((21, 11, 7, 11), (Held(HealthDrinks.TinctureWcid), Held(FighterKit.ManaPotionWcid), Held(FighterKit.PotionWcid), Held(ManaDrinks.TinctureWcid))); // the others one over their trip lines, as with no keep
        Assert.Equal(89 + 26 + 18 + 9, run.DrinksOverBudget); // the tincture's 14 over its cut keep are not offered
        Assert.True(home.Logged($"pack budget: Health Tincture: 21 held, the cut keep 7: kept by an order (keep {HealthDrinks.TinctureWcid} (1) by o1): none offered"), string.Join(" | ", home.Lines.Where(l => l.Contains("Health Tincture", StringComparison.Ordinal))));
        Assert.DoesNotContain(home.Vendor.H.Net.Of(FakeSendKind.Sell).SelectMany(s => s.Items ?? []).Select(i => i.item), g => g == oneTincture || g == tinctures);
    }

    [Fact]
    public void A_worn_piece_a_keep_names_stays_in_the_pack_when_taken_off()
    {
        var floor = new FloorHome(coins: 3_000);
        var home = floor.Home;
        var boots = home.Own("Pathwarden Boots", 33607, ClothingType, 0);
        var run = home.Start(new ResupplyOptions(true, () => [], Memory: home.Memory));
        home.Stations.Run(run, 1, pump: home.Shops.Pump);
        var piece = new WornPiece(boots, "Pathwarden Boots", ClothingType, 0x100, 0, null);

        Assert.False(run.StaysInPackWhenOff(home.Ground)(piece)); // no keep: the sale would sell it
        Keep(home.Vendor.State, 1, 33607);
        Assert.True(run.StaysInPackWhenOff(home.Ground)(piece)); // the wear pick's burden term counts it kept
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_kept_weenie_or_a_pinned_piece_is_not_given_back_by_the_return_pass(bool pin)
    {
        var (f, piece) = ReturnWorld(thorolfPresent: true);
        var state = f.Home.Vendor.State;
        if (pin)
        {
            Wardrobe.For(state).StatePins(new HashSet<uint> { piece }, 1);
        }
        else
        {
            Keep(state, 1, Gauntlets);
        }

        var run = f.Home.Start(new ResupplyOptions(true, () => [], Gear: true));

        Assert.Equal(ScenarioStatus.Succeeded, RunGive(f, run, take: true));

        Assert.Empty(f.Home.Vendor.H.Net.Of(FakeSendKind.GiveObject));
        Assert.True(f.Inventory.Contains(piece));
        Assert.Equal(0, run.Returned);
        var why = pin ? "pinned (policy)" : $"kept by an order (keep {Gauntlets} (1) by o1)";
        Assert.True(f.Home.Logged($"return: Pathwarden Gauntlets 0x{piece:X8} is {why}: not given back"), ReturnLines(f));
    }
}

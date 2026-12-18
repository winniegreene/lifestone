using DatReaderWriter.Enums;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// D138: the buff bot's fee as a supply line (<see cref="BuffBotFee"/>): every ground carries the Platinum Scarab from the fee's level, whatever her ground and her book, at the counts the stop's own renew rule gives,
/// bought at the catalog's cheapest seller on a way out; a ground that names the ware keeps its own line (a home stock line as it is, a town line merged).
/// </summary>
public sealed class BuffBotFeeTests
{
    private static string? NoFailure(uint wcid) => null;

    [Fact]
    public void The_lines_counts_are_her_settings_files()
    {
        Assert.Equal((100, 20), (BuffBotFee.Keep, BuffBotFee.TripUnder)); // the defaults of platinum_scarab_keep and scarab_town_stop_under
        Assert.Equal((60, 8897u, "Platinum Scarab"), (BuffBotWire.FeeLevel, BuffBotWire.FeeWcid, BuffBotWire.FeeName));
    }

    [Theory]
    [InlineData("holtburg-outskirts")]
    [InlineData("tusker-cave")]
    [InlineData("tusker-temple-20-40")]
    public void A_ground_that_names_no_Platinum_Scarab_carries_the_fees_line_at_Archmage_Sammam_al_Ashiz_of_Uziz(string key)
    {
        var line = GroundCatalog.Get(key).TownStockOf(BuffBotWire.FeeWcid);
        Assert.NotNull(line);
        Assert.Equal((BuffBotFee.Keep, BuffBotFee.TripUnder, 15_500, BuffBotFee.Burden, "Uziz"), (line.Keep, line.TripUnder, line.Price, line.Burden, line.Town)); // ceil(1.55 x 10,000 - 0.1): the cheapest seller
        Assert.Equal(("Archmage Sammam al-Ashiz", 1824u, 0x7A260006u), (line.Vendor.Name, line.Vendor.Wcid, line.Vendor.Guid));
        Assert.Equal((60, true), (line.FeeFromLevel, line.FeeOnly));
    }

    [Fact]
    public void The_Holdings_own_town_line_is_merged_and_a_dens_home_stock_line_is_kept_as_it_is()
    {
        var holding = GroundCatalog.Get("tusker-holding");
        var merged = holding.TownStockOf(BuffBotWire.FeeWcid)!;
        Assert.Equal((BuffBotFee.Keep, BuffBotFee.TripUnder, 60, false), (merged.Keep, merged.TripUnder, merged.FeeFromLevel, merged.FeeOnly)); // one keep and one trip line, her file's
        Assert.Single(holding.TownStock, l => l.Wcid == BuffBotWire.FeeWcid);

        var den = GroundCatalog.Get("black-spawn-den-aluvian");
        Assert.NotNull(den.Supplies.StockOf(BuffBotWire.FeeWcid)); // the den carries 100 as a stock line
        Assert.Null(den.TownStockOf(BuffBotWire.FeeWcid));
    }

    [Fact]
    public void The_fees_line_is_bought_from_level_60_whatever_her_book_and_never_under_it()
    {
        var line = GroundCatalog.Get("holtburg-outskirts").TownStockOf(BuffBotWire.FeeWcid)!;
        var book = new Spellbook { IsKnown = true }; // no level VII spell: nothing of her book burns the scarab
        var spells = new Dictionary<uint, SpellInfo>();

        Assert.Null(TownStock.NeedOf(line, 64, book, spells));
        Assert.Null(TownStock.NeedOf(line, 60, new Spellbook(), null)); // not even a book read is needed
        var under = TownStock.NeedOf(line, 59, book, spells);
        Assert.Equal("under-fee", under!.Value.Token);
        Assert.Contains("level 59 is under the buff bot's fee level 60: a round is free", under.Value.Why, StringComparison.Ordinal);

        // The trip: two held, under the trip line 20: the buy goes to the keep of 100, at 15,500 each; at level 30 the line is said once and not bought.
        var due = TownStock.Plan([line], [2], 2_000_000, 2_000, 17_400, 110, NoFailure, l => TownStock.NeedOf(l, 64, book, spells));
        Assert.Equal((TownStockKind.Due, 98, 98 * 15_500L, "due"), (due[0].Kind, due[0].Count, due[0].Cost, due[0].Token));
        Assert.Contains("buys 98 of the 98 to the keep 100", due[0].Why, StringComparison.Ordinal);
        var capped = TownStock.Plan([line], [2], 2_000_000, 2_000, 17_400, 110, NoFailure, l => TownStock.NeedOf(l, 64, book, spells), _ => 310_000);
        Assert.Equal((TownStockKind.Due, 20), (capped[0].Kind, capped[0].Count)); // the line's own cap (never into the villa's reserve): 310,000 pays 20
        var held = TownStock.Plan([line], [2], 2_000_000, 2_000, 17_400, 110, NoFailure, l => TownStock.NeedOf(l, 64, book, spells), _ => 15_500);
        Assert.Equal((TownStockKind.HeldBack, "purse"), (held[0].Kind, held[0].Token)); // one under the cap, eighteen to the trip line: held back
        Assert.Contains("(the line's cap 15500)", held[0].Why, StringComparison.Ordinal);
        var free = TownStock.Plan([line], [0], 1_000_000, 2_000, 17_400, 110, NoFailure, l => TownStock.NeedOf(l, 30, book, spells));
        Assert.Equal((TownStockKind.NotNeeded, 0, "under-fee"), (free[0].Kind, free[0].Count, free[0].Token));

        // The Holding's merged line under 60 falls back to her book's rule (no VII spell: unused); from 60 the fee asks for it.
        var holding = GroundCatalog.Get("tusker-holding").TownStockOf(BuffBotWire.FeeWcid)!;
        Assert.Equal("unused", TownStock.NeedOf(holding, 59, book, spells)!.Value.Token);
        Assert.Null(TownStock.NeedOf(holding, 60, book, spells));
    }

    /// <summary>
    /// M6 sprint (<c>m6-fee-own-book</c>, docs/session.md section 149): under the fee's level a round of the bot is free, but her own level VII spells burn the Platinum Scarab (component 112 in their formula). Runs 6 to 9 refused the
    /// line "under-fee" below 60 while the resupply named the town stock its seller, and she cast level VI for VII: run 9 logged 105 "MISS Armor Self: level VII needs Platinum Scarab 8897" lines. Her book decides then, as for the
    /// Holding's merged line; with no VII spell in it the line stays "under-fee".
    /// </summary>
    [Fact]
    public void M6_sprint_under_the_fee_level_her_own_level_VII_spells_still_buy_the_Platinum_Scarab()
    {
        var line = GroundCatalog.Get("tusker-quarters").TownStockOf(BuffBotWire.FeeWcid)!;
        Assert.True(line.FeeOnly); // the Quarters names no Platinum Scarab: the fee's own line
        const uint levelVii = 99_107; // the test's own spell: a level VII formula, the Platinum Scarab (component 112) first, as the scarab of a spell's level is
        var spells = new Dictionary<uint, SpellInfo> { [levelVii] = WorldActionRig.Spell(levelVii, SpellType.Enchantment) with { Name = "A Level VII Spell", Formula = [112, 63, 34, 46, 0, 0, 0, 0], FormulaVersion = 1 } };
        var book = new Spellbook { IsKnown = true };
        book.Learn(levelVii);

        Assert.Null(TownStock.NeedOf(line, 53, book, spells)); // her book burns it: bought (run 9's level 53)
        var due = TownStock.Plan([line], [0], 2_000_000, 2_000, 17_400, 110, NoFailure, l => TownStock.NeedOf(l, 53, book, spells));
        Assert.Equal((TownStockKind.Due, 100), (due[0].Kind, due[0].Count)); // to the line's keep of 100

        var none = new Spellbook { IsKnown = true }; // no level VII spell: a round is free and nothing of hers burns it
        Assert.Equal("under-fee", TownStock.NeedOf(line, 53, none, spells)!.Value.Token);
        Assert.Equal("under-fee", TownStock.NeedOf(line, 53, book, null)!.Value.Token); // no spell table: the book cannot be read, so the fee's word stands
    }

    [Fact]
    public void The_keep_is_her_files_and_a_buy_never_spends_the_villas_reserve()
    {
        var at = BuffBotFee.KeepNow(15_500, purse: 10_000_000, coinFloor: 200_000, reserve: 3_000_000, villa: 2_100_000, keep: 100);

        Assert.Equal((100, 6_800_000L, 7_700_000L), (at.Keep, at.Spare, at.Budget)); // spare: less every reserve; a buy's most: less the villa's alone
        Assert.StartsWith("keep 100 (platinum_scarab_keep) at 15500: her spare money 6800000 (the purse 10000000 less the coin floor 200000 and the reserves 3000000)", at.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_fees_term_in_the_reserve_is_the_stock_she_needs()
    {
        var ground = GroundCatalog.Get("holtburg-outskirts");

        Assert.Equal(20L * 15_500, EverySpellPlan.ReserveOf(ground, 74, botOn: true, villaOn: true, HouseOwnership.None, 0, "none").BuffBot);
        Assert.Equal(10L * 15_500, EverySpellPlan.ReserveOf(ground, 74, true, true, HouseOwnership.None, 0, "none", feeCount: 10).BuffBot);
    }

    [Fact]
    public void A_visit_buys_the_ware_to_her_keep_at_once()
    {
        var line = GroundCatalog.Get("holtburg-outskirts").TownStockOf(BuffBotWire.FeeWcid)!;

        Assert.Equal(100, Visit(line, 0).Count);

        // Over the trip line, at a stop made anyway (riding), the rest.
        var at90 = Visit(line, 90);
        Assert.Equal((TownStockKind.Due, 10, "riding"), (at90.Kind, at90.Count, at90.Token));
    }

    /// <summary>One visit to Sammam: due under the trip line, riding above it (a stop made anyway).</summary>
    private static TownStockVerdict Visit(TownStockLine line, int held) =>
        TownStock.Decide(line, new TownStockInput(held, 100_000_000, 0, 0, 100, null, Riding: held >= line.TripUnder));

    [Fact]
    public void The_coin_float_leaves_the_fees_ware_out_its_buys_are_paid_from_the_notes()
    {
        // The outskirts' town stock is the fee's line alone: with none held, its 100 at 15,500 would be 62 coin stacks of 25,000.
        var ground = GroundCatalog.Get("holtburg-outskirts");
        Assert.Equal(new[] { BuffBotWire.FeeWcid }, ground.TownStock.Select(l => l.Wcid));
        _ = CoinFloat.Spend(ground, _ => 0, allFociHeld: false, out _, out var town, level: 74);
        Assert.Equal(0, town);
    }

    [Fact]
    public void The_line_is_never_at_a_home_vendor_nor_in_the_home_town()
    {
        var catalog = ScrivenerCatalog.Default;
        Assert.Equal("Uziz", BuffBotFee.LineAt(catalog, "Holtburg", [])!.Town);
        var notUziz = BuffBotFee.LineAt(catalog, "Uziz", [])!;
        Assert.NotEqual("Uziz", notUziz.Town);
        Assert.Equal(15_500, notUziz.Price); // Archmage Tawa Matema of Sawato sells at the same 1.55
        var sammam = new GroundVendor("Archmage Sammam al-Ashiz", 1824, 0x7A260006, 0xA2600112, default, 0xA2600112, null, 0, []);
        Assert.NotEqual(1824u, BuffBotFee.LineAt(catalog, "Holtburg", [sammam])!.Vendor.Wcid);
    }
}

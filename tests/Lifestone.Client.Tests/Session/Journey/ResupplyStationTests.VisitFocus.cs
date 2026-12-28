using System.Collections.Immutable;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The sprint's first town visit (live, level 10: purse 4, loot to sell; the focus was decided once from the arrival purse, the sales' 53,630 pyreals went to potions and scrolls, and Primary Portal Recall was learned with no
/// Foci of Artifice, so ACE refused the cast): the focus is a rest buy, paid by the sale's coin after the trip lines and before any keep or scroll, at its vendor's one stop.
/// </summary>
public sealed partial class ResupplyStationTests
{
    private const uint PortalRecallScroll = 48;

    [Fact]
    public void A_purse_of_4_and_loot_to_sell_buys_the_focus_of_the_school_she_holds_from_the_sales_with_every_stock_line_at_its_trip_line_and_each_store_once()
    {
        var recall = WorldActionRig.Spell(PortalRecallScroll, SpellType.Enchantment) with { Name = "Primary Portal Recall", School = MagicSchool.ItemEnchantment, Formula = [6, 63, 7, 63, 25, 37, 63, 49], FormulaVersion = 1 };
        var book = GateClimber(10, 120) with { Spells = ImmutableDictionary<uint, float>.Empty.Add(PortalRecallScroll, 2f) };
        var home = FociHome(4, book, notes: false);
        var gem = home.Own("Peridot", 9_301, GemType, 58_302);
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [gem], Memory: home.Memory), new Dictionary<uint, SpellInfo> { [PortalRecallScroll] = recall }, character: MageTemplate.ClimberName);

        var status = home.Run(run, 8_000);

        var town = string.Join("\n", home.Lines.Where(l => l.Contains("foci", StringComparison.Ordinal) || l.Contains("town visit", StringComparison.Ordinal) || l.Contains("WARNING", StringComparison.Ordinal)));
        Assert.True(status == ScenarioStatus.Succeeded, town);
        Assert.True(home.Logged("foci: Foci of Artifice waits for the sales: the purse 4 does not pay 25000"), town);
        Assert.Equal(1, HeldOf(home, Artifice));
        Assert.True(home.Logged("foci: check after: Foci of Artifice held 0 -> 1, paid 25000"), town);
        foreach (var line in home.Ground.Supplies.Stock.Where(l => home.Ground.VendorSelling(l.Wcid) is not null))
        {
            Assert.True(GearInventory.CountOf(home.Vendor.State, [], line.Wcid) >= line.TripUnder, $"{line.Name} is held {GearInventory.CountOf(home.Vendor.State, [], line.Wcid)}, under its trip line {line.TripUnder}\n" + town);
        }

        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
        Assert.False(home.Logged("WARNING: town visit: check after"), town);
    }

    [Fact]
    public void A_purse_of_4_with_no_spell_of_the_focus_school_holds_the_focus_back_by_name()
    {
        var home = FociHome(4, GateClimber(10, 120), notes: false);
        var gem = home.Own("Peridot", 9_301, GemType, 58_302);
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [gem], Memory: home.Memory), character: MageTemplate.ClimberName);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 8_000));

        Assert.Equal(0, HeldOf(home, Artifice));
        Assert.True(home.Logged("no ItemEnchantment spell is in her book or bought this visit"));
    }

    /// <summary>
    /// A full pack is what most trips come home with (live, level 9: a load of 27,478 over 110% of 23,250 on arrival, and the focus left in the shop with 73,903 pyreals in hand after the sales). The sales take burden as they bring coin, so the
    /// focus waits for them whatever the purse is, and the load is read again at its stop. A Strength of 100 carries 15,000, and the ground's trip line is 125% of it.
    /// </summary>
    [Theory]
    [InlineData(4, true)]
    [InlineData(60_000, true)]
    [InlineData(60_000, false)]
    public void A_visit_that_starts_over_the_load_line_buys_the_focus_once_the_sales_have_made_room(int coins, bool lighter)
    {
        const uint Gem = 9_301;
        var recall = WorldActionRig.Spell(PortalRecallScroll, SpellType.Enchantment) with { Name = "Primary Portal Recall", School = MagicSchool.ItemEnchantment, Formula = [6, 63, 7, 63, 25, 37, 63, 49], FormulaVersion = 1 };
        var home = FociHome(coins, GateClimber(10, 120) with { Spells = ImmutableDictionary<uint, float>.Empty.Add(PortalRecallScroll, 2f) }, notes: false);
        var gem = home.Own("Peridot", Gem, GemType, 58_302);
        home.Vendor.R.PrivateInt(PlayerInventory.EncumbranceProperty, 19_000);
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [gem], Memory: home.Memory), new Dictionary<uint, SpellInfo> { [PortalRecallScroll] = recall }, character: MageTemplate.ClimberName);

        var sold = false;
        var status = home.Stations.Run(run, 8_000, pump: () =>
        {
            home.Shops.Pump();
            if (lighter && !sold && HeldOf(home, Gem) == 0)
            {
                sold = true;
                home.Vendor.R.PrivateInt(PlayerInventory.EncumbranceProperty, 9_000);
            }
        });

        var town = string.Join("\n", home.Lines.Where(l => l.Contains("foci", StringComparison.Ordinal) || l.Contains("town visit", StringComparison.Ordinal) || l.Contains("WARNING", StringComparison.Ordinal)));
        Assert.True(status == ScenarioStatus.Succeeded, town);
        Assert.True(home.Logged("foci: Foci of Artifice waits for the sales: the load 19000 and the focus' "), town);
        Assert.True(HeldOf(home, Artifice) == (lighter ? 1 : 0), town);
        Assert.True(lighter || home.Lines.Any(l => l.Contains("Foci of Artifice (25000) is not bought at ", StringComparison.Ordinal) && l.Contains("the load 19000 and the focus' ", StringComparison.Ordinal)), town);
        Assert.Empty(TownVisitRoute.WalkedTwice(run.WalkedTo));
    }

    /// <summary>
    /// The live lodge visit (level 15): Strength Self I, a Creature Enchantment gate spell, was read with that school untrained and no Foci of Enchantment, and the check after warned that every cast of the school
    /// is refused. An untrained school's cast is refused whatever she holds, and the foci plan rightly bought no focus for it: the check after names only a trained school.
    /// </summary>
    [Theory]
    [InlineData(MagicSchool.CreatureEnchantment, false)]
    [InlineData(MagicSchool.ItemEnchantment, true)]
    public void The_check_after_warns_of_a_missing_focus_only_for_a_trained_school(MagicSchool school, bool warns)
    {
        const uint Spell = 2;
        var info = WorldActionRig.Spell(Spell, SpellType.Enchantment) with { Name = "Strength Self I", School = school, Formula = [6, 63, 7, 63, 25, 37, 63, 49], FormulaVersion = 1 };
        var book = GateClimber(10, 120) with { Spells = ImmutableDictionary<uint, float>.Empty.Add(Spell, 2f) };
        var home = FociHome(4, book, notes: false);
        var gem = home.Own("Peridot", 9_301, GemType, 2_000); // a sale too small to pay any focus, so the visit walks its route and the focus stays missing
        var run = home.Start(new ResupplyOptions(Loot: true, Kept: () => [gem], Memory: home.Memory, AccountName: "test"), new Dictionary<uint, SpellInfo> { [Spell] = info }, character: MageTemplate.ClimberName);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 8_000));

        var warning = $"WARNING: town visit: check after: {school} spells are in her book";
        Assert.True(home.Logged(warning) == warns, string.Join("\n", home.Lines.Where(l => l.Contains("foci", StringComparison.Ordinal) || l.Contains("WARNING", StringComparison.Ordinal))));
    }
}

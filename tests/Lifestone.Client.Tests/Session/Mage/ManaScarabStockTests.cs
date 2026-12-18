using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The owner's ruling of 2026-11-24: Mana Scarabs go on her shopping list (<see cref="ManaScarabRestock"/>). The live log of 2026-11-23 named "Revitalize Self: level VIII needs Mana Scarab 37155, which the pack does not hold;
/// skipped", and the same for Stamina to Mana Self. A sheet that knows a level VIII spell lists them at the catalog's seller off home; a sheet that knows none lists nothing.
/// </summary>
public sealed class ManaScarabStockTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint RevitalizeSelfViii = 4321;
    private const uint StaminaToManaSelfViii = 4981;
    private const uint ManaScarab = 37155;

    /// <summary>The two level VIII spells as the dats hold them (the test below pins the formulas, the power and the component loss).</summary>
    private static Dictionary<uint, SpellInfo> Spells => new()
    {
        [RevitalizeSelfViii] = WorldActionRig.Spell(RevitalizeSelfViii, SpellType.Boost) with { Name = "Incantation of Revitalize Self", Power = 400, ComponentLoss = 0.15f, Formula = [193, 65, 7, 69, 26, 39, 65, 61], FormulaVersion = 1 },
        [StaminaToManaSelfViii] = WorldActionRig.Spell(StaminaToManaSelfViii, SpellType.Transfer) with { Name = "Incantation of Stamina to Mana Self", Power = 400, ComponentLoss = 0.15f, Formula = [193, 73, 9, 67, 26, 43, 71, 61], FormulaVersion = 1 },
        [1182] = WorldActionRig.Spell(1182, SpellType.Boost) with { Name = "Revitalize Self VI", Power = 250, Formula = [6, 65, 7, 69, 26, 39, 65, 61], FormulaVersion = 1 },
    };

    private static Spellbook Book(params uint[] known)
    {
        var book = new Spellbook { IsKnown = true };
        foreach (var id in known)
        {
            book.Learn(id);
        }

        return book;
    }

    private static ManaScarabPlan PlanFor(Spellbook book, int held, int want)
    {
        var ground = GroundCatalog.Get("tusker-armory");
        var trip = new TownTripInput(TownNetworkTrip.PlaceKeyOf(ground.Home.LifestoneCell >> 16, TravelRoutes.Default), 74, true, true);
        return ManaScarabRestock.Plan(book, Spells, held, want, ScrivenerCatalog.Default, ground.Home.Town, ground.Vendors, trip, TravelRoutes.Default, LeverDoors.Default);
    }

    [Fact]
    public void A_sheet_that_knows_a_level_VIII_spell_lists_Mana_Scarabs_at_Gilly_of_Candeth_Keep_and_names_the_missing_route()
    {
        var needs = new ComponentNeeds();
        needs.Note(ManaScarab, "Mana Scarab", "Revitalize Self", 1);
        needs.Note(ManaScarab, "Mana Scarab", "Stamina to Mana Self", 1);
        var plan = PlanFor(Book(RevitalizeSelfViii, StaminaToManaSelfViii, 1182), 0, needs.WantOf(ManaScarab));

        Assert.True(plan.Needed);
        Assert.Equal(4, needs.WantOf(ManaScarab)); // two passes of the two lines that burn it, one a cast (ComponentNeeds.WantOf)
        Assert.Equal((0, Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultScarabKeep, Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultScarabKeep), (plan.Held, plan.Want, plan.Count)); // the scarab stock: never fewer than 50 of a scarab her book burns
        Assert.Equal(("Gilly", 24588u, "Candeth Keep", 0x72B12019u), (plan.Seller!.Name, plan.Seller.Wcid, plan.Place!.Town, plan.Place.Guid));
        Assert.Equal(27_000, plan.Price); // ACE's Vendor.GetSellCost: ceil(SellPrice 1.8 x Value 15,000 - 0.1)
        Assert.Equal((1_350_000L, 200), (plan.Cost, plan.Burden)); // 50 at 27,000; burden 4 each (weenie 37155, PropertyInt 5)
        Assert.Equal("no-route", plan.Token);
        Assert.Contains(ManaScarabRestock.RouteTodo, plan.Why, StringComparison.Ordinal);
        Assert.Equal("off-network", Assert.Single(plan.Route!.Verdicts).Refusal); // Candeth Keep is no place of travel-routes.json
        Assert.Contains("50 at Gilly in Candeth Keep, 1350000 pyreals at 27000 each, burden 200", plan.Why, StringComparison.Ordinal);

        // No need noted yet: the list wants the scarab stock's keep, and a pack that holds it buys none.
        Assert.Equal((Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultScarabKeep, Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultScarabKeep), (PlanFor(Book(RevitalizeSelfViii), 0, 0).Want, PlanFor(Book(RevitalizeSelfViii), 0, 0).Count));
        var holds = PlanFor(Book(RevitalizeSelfViii), Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultScarabKeep, 4);
        Assert.Equal((true, 0, "holds"), (holds.Needed, holds.Count, holds.Token));
    }

    [Fact]
    public void A_sheet_without_a_level_VIII_spell_lists_none()
    {
        var none = PlanFor(Book(1182), 0, 4);
        Assert.Equal((false, 0, "unused", (ScarabSeller?)null), (none.Needed, none.Count, none.Token, none.Seller));

        var unread = PlanFor(new Spellbook(), 0, 4);
        Assert.Equal((false, 0, "book-unread"), (unread.Needed, unread.Count, unread.Token));
    }

    [Fact]
    public void The_catalog_lists_Gilly_as_the_one_seller_of_the_Mana_Scarab()
    {
        var seller = Assert.Single(ScrivenerCatalog.Default.ScarabSellersOf(ManaScarab));
        var sale = seller.SaleOf(ManaScarab)!;
        Assert.Equal((24588u, 1.8, 15_000, 78_373), (seller.Wcid, seller.SellRate, sale.Value, sale.CreateListId)); // weenie_properties_create_list row 78373; float 38; int 19
        Assert.Equal(ManaScarab, ManaScarabRestock.Component.Wcid);
        Assert.Equal(0x2B12u, Assert.Single(seller.Places).Cell >> 16); // Candeth Keep; the row's cell 0x2B120000 is resolved to the outdoor cell under the point
    }

    [RequiresDatsFact]
    public void The_dats_level_VIII_Revitalize_and_Stamina_to_Mana_Self_each_burn_one_Mana_Scarab()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        foreach (var id in new[] { RevitalizeSelfViii, StaminaToManaSelfViii })
        {
            var spell = spells[id];
            Assert.Equal((400u, 0.15f), (spell.Power, spell.ComponentLoss));
            Assert.Equal(Spells[id].Formula, spell.Formula);
        }

        var burners = ManaScarabRestock.Burners(Book(RevitalizeSelfViii, StaminaToManaSelfViii, 1182), spells);
        Assert.Equal([(RevitalizeSelfViii, 1), (StaminaToManaSelfViii, 1)], burners.Select(b => (b.Spell.Id, b.Slots)));
    }
}

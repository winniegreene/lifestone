using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Tests.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.World;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>The town visit's one walk (<see cref="TownVisitRoute"/>) over Holtburg's vendors as the Cave's profile lists them: each vendor once, the stops that need no outfit answer first, the trade note seller last.</summary>
public sealed class TownVisitRouteTests
{
    private static readonly HuntingGround Cave = TestManaPotion.With(GroundCatalog.Get("tusker-cave")); // the Mana Potion line and ware the Cave no longer carries (the owner, 2026-12-14), for the stops' mechanics

    private static GroundVendor Named(string name) => Cave.Vendors.Single(v => v.Name == name);

    private static ResupplyBuy Buy(uint wcid, int count) => new(Cave.Supplies.StockOf(wcid)!, Cave.VendorSelling(wcid)!, 0, count);

    private static System.Numerics.Vector2 Lifestone => ResupplyPlanner.WorldMetres(Cave.Home.LifestoneCell, Cave.Home.LifestonePoint);

    [Fact]
    public void The_note_seller_who_also_buys_gear_is_one_stop_after_the_other_sales_and_does_its_buys_sale_and_notes_there()
    {
        var cindrue = Named("Archmage Cindrue");
        var needs = new List<TownStopNeed>
        {
            new(cindrue, [Buy(20631, 500)]), // the Prismatic Tapers: a buy that needs no answer, at the note seller
            new(Named("Thelnoth Cort the Healer"), [Buy(379, 20)]),
            new(Named("Shopkeeper Renald the Elder"), [], Gear: true),
            new(cindrue, [], Gear: true), // she buys casters: a gear sale
            new(cindrue, [], Notes: true),
        };

        var route = TownVisitRoute.Plan(needs, Lifestone);

        Assert.Equal(["Thelnoth Cort the Healer", "Shopkeeper Renald the Elder", "Archmage Cindrue"], route.Select(s => s.Vendor.Name));
        Assert.Equal([TownStopPhase.Free, TownStopPhase.Answer, TownStopPhase.Notes], route.Select(s => s.Phase));
        var last = route[^1];
        Assert.True(last is { Gear: true, Notes: true });
        Assert.Equal("buy 500 Prismatic Taper, then sell what the outfit's answer sells here, then buy trade notes", last.Tasks);
        Assert.Empty(TownVisitRoute.WalkedTwice(route.Select(s => s.Vendor)));
        Assert.StartsWith("town visit: the route: 1. Thelnoth Cort the Healer (free: buy 20 Mana Potion) -> 2. Shopkeeper Renald the Elder (answer: sell what the outfit's answer sells here) -> 3. Archmage Cindrue (notes:", TownVisitRoute.Line(route), StringComparison.Ordinal);
    }

    [Fact]
    public void A_vendor_of_a_buy_the_sales_pay_for_is_a_stop_after_every_gear_sale_and_before_the_note_seller()
    {
        var needs = new List<TownStopNeed>
        {
            new(Named("Thelnoth Cort the Healer"), [Buy(379, 20) with { Rest = true }]),
            new(Named("Shopkeeper Renald the Elder"), [], Gear: true),
            new(Named("Archmage Cindrue"), [], Notes: true),
        };

        var route = TownVisitRoute.Plan(needs, Lifestone);

        Assert.Equal(["Shopkeeper Renald the Elder", "Thelnoth Cort the Healer", "Archmage Cindrue"], route.Select(s => s.Vendor.Name));
        Assert.Equal([TownStopPhase.Answer, TownStopPhase.Rest, TownStopPhase.Notes], route.Select(s => s.Phase));
    }

    /// <summary>The healer buys loot as the jeweler does, and the walk begins beside him. What he sells a swordsman to heal with waits for the coin of both, so the jeweler comes first. Another ware that waits moves him nowhere.</summary>
    [Theory]
    [InlineData(RemedyKind.Stamina, "Monyra the Jeweler", "Thelnoth Cort the Healer")]
    [InlineData(null, "Thelnoth Cort the Healer", "Monyra the Jeweler")]
    public void A_healer_whose_drinks_wait_for_the_coin_comes_after_the_buyers_of_the_loot(RemedyKind? remedy, string first, string second)
    {
        var healer = Named("Thelnoth Cort the Healer");
        var needs = new List<TownStopNeed>
        {
            new(healer, [Buy(379, 20) with { Rest = true, Remedy = remedy }], Trade: true),
            new(Named("Monyra the Jeweler"), [], Trade: true),
        };

        Assert.Equal([first, second], TownVisitRoute.Plan(needs, ResupplyPlanner.WorldMetres(healer.StopCell, healer.StopPoint ?? healer.Point)).Select(s => s.Vendor.Name));
    }

    [Fact]
    public void The_peas_buyer_comes_first_among_the_stops_that_need_no_answer_and_each_vendor_is_one_stop()
    {
        var needs = new List<TownStopNeed>
        {
            new(Named("Thelnoth Cort the Healer"), [Buy(379, 20)]),
            new(Named("Ecutha the Tailor"), [], Peas: true), // the rule, not Holtburg's masks: whichever vendor buys the peas goes first
            new(Named("Thelnoth Cort the Healer"), [], Return: true),
            new(Named("Monyra the Jeweler"), [], Gear: true),
        };

        var route = TownVisitRoute.Plan(needs, Lifestone);

        Assert.Equal("Ecutha the Tailor", route[0].Vendor.Name);
        Assert.Equal(3, route.Count); // Thelnoth's buy and his return are one stop
        var thelnoth = route.Single(s => s.Vendor.Name == "Thelnoth Cort the Healer");
        Assert.Equal(TownStopPhase.Answer, thelnoth.Phase); // the return needs the answer, so his buy waits for it too: one walk to him
        Assert.Equal(TownStopPhase.Free, route[0].Phase);
        Assert.All(route.Skip(1), s => Assert.Equal(TownStopPhase.Answer, s.Phase));
    }

    [Fact]
    public void A_vendor_walked_to_twice_is_named_by_the_check_after()
    {
        var renald = Named("Shopkeeper Renald the Elder");
        Assert.Equal(["Shopkeeper Renald the Elder (2 walks)"], TownVisitRoute.WalkedTwice([renald, Named("Monyra the Jeweler"), renald]));
        Assert.Equal("town visit: the route: no stop", TownVisitRoute.Line([]));
    }

    [Fact]
    public void A_swap_only_stop_comes_after_the_stop_that_buys_the_last_focus_and_the_swap_vendor_is_walked_once()
    {
        var renald = Named("Shopkeeper Renald the Elder");
        var needs = new List<TownStopNeed>
        {
            new(renald, [], Swap: true),
            new(Named("Thelnoth Cort the Healer"), [Buy(379, 20) with { Rest = true }], Foci: true), // the focus, a rest buy paid by the sales
            new(Named("Archmage Cindrue"), [], Gear: true),
        };

        var route = TownVisitRoute.Plan(needs, Lifestone);

        var swap = route.Single(s => s.Swap);
        Assert.Equal(renald.Name, swap.Vendor.Name);
        Assert.False(swap.SwapDeferred);
        Assert.True(route.ToList().IndexOf(swap) > route.ToList().FindIndex(s => s.Foci));
        Assert.Equal(route.Count, route.Select(s => s.Vendor.Guid).Distinct().Count());
        Assert.Contains("swap the Sack for a Pack", swap.Tasks, StringComparison.Ordinal);
    }

    [Fact]
    public void A_swap_at_a_stop_that_sells_before_the_focus_is_bought_waits_for_the_next_visit_and_the_store_is_walked_once()
    {
        var needs = new List<TownStopNeed>
        {
            new(Named("Shopkeeper Renald the Elder"), [], Gear: true, Swap: true), // the live sprint's case: the third stop sold ten items, the focus was a later rest buy
            new(Named("Thelnoth Cort the Healer"), [Buy(379, 20) with { Rest = true }], Foci: true),
        };

        var route = TownVisitRoute.Plan(needs, Lifestone);

        Assert.Equal(["Shopkeeper Renald the Elder", "Thelnoth Cort the Healer"], route.Select(s => s.Vendor.Name));
        Assert.True(route[0] is { Swap: false, SwapDeferred: true, Gear: true });
        Assert.Empty(TownVisitRoute.WalkedTwice(route.Select(s => s.Vendor)));
    }

    [Fact]
    public void A_swap_with_no_focus_to_buy_is_done_at_its_stop_in_the_first_group()
    {
        var needs = new List<TownStopNeed>
        {
            new(Named("Shopkeeper Renald the Elder"), [], Swap: true),
            new(Named("Archmage Cindrue"), [], Gear: true),
        };

        var route = TownVisitRoute.Plan(needs, Lifestone);

        Assert.Equal(TownStopPhase.Free, route[0].Phase);
        Assert.True(route.Single(s => s.Swap) is { SwapDeferred: false });
        Assert.Empty(TownVisitRoute.WalkedTwice(route.Select(s => s.Vendor)));
    }

    [Fact]
    public void The_stop_that_buys_the_focus_swaps_after_its_own_buys()
    {
        var renald = Named("Shopkeeper Renald the Elder");
        var route = TownVisitRoute.Plan([new(renald, [Buy(379, 1)], Foci: true), new(renald, [], Swap: true)], Lifestone);

        var only = Assert.Single(route);
        Assert.True(only is { Swap: true, Foci: true, SwapDeferred: false });
        Assert.StartsWith("buy 1 ", only.Tasks, StringComparison.Ordinal);
        Assert.EndsWith("swap the Sack for a Pack", only.Tasks, StringComparison.Ordinal);
    }

    [Fact]
    public void Starting_outdoors_the_stops_outdoors_of_a_group_come_before_those_in_buildings()
    {
        var den = GroundCatalog.Get("black-spawn-den-aluvian"); // the Scrivener stands on the street, the shops are in buildings
        Assert.Contains(den.Vendors, v => IsOutdoor(v));
        Assert.Contains(den.Vendors, v => !IsOutdoor(v));
        var needs = den.Vendors.Select(v => new TownStopNeed(v, [])).ToList(); // every stop needs no answer: one group
        var start = ResupplyPlanner.WorldMetres(den.Home.LifestoneCell, den.Home.LifestonePoint);

        var route = TownVisitRoute.Plan(needs, start, den.Home.LifestoneCell);

        var outdoors = route.Select(s => IsOutdoor(s.Vendor)).ToList();
        Assert.Equal(outdoors.OrderByDescending(k => k), outdoors); // all the stops outdoors, then those in buildings
        Assert.Empty(TownVisitRoute.WalkedTwice(route.Select(s => s.Vendor)));
    }

    private static bool IsOutdoor(GroundVendor vendor) => LandDefs.IsOutdoorCell(vendor.StopCell);
}

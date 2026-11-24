using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The vendor window's pure rules (retail-gap S11; docs/retail-ui.md section 23.11.1): the type filter's 18 categories (<c>VendorItemsUI::OpenVendor</c>, 11.6096 0x004C22C0), the shown stack and the quantity overlay, the default
/// split (<c>gmToolbarUI::HandleSelectionChanged</c> 0x004C0010), the plural (<c>ACCWeenieObject::GetObjectName</c> 0x0058F510), the texts, the 5000 line rule and the container a split sale goes into.
/// </summary>
public sealed class VendorRulesTests
{
    private const uint Player = ReducerHarness.PlayerGuid;

    private static VendorStockEntry Row(int stack, uint itemType, uint? maxStack = null, string name = "Thing", string? plural = null, uint guid = 0x80000001) =>
        new(stack, guid, new WeenieDesc { Header = WeenieHeaderFlags.None, Name = name, WeenieClassId = 1, IconId = 0x06000001, ItemType = itemType, ObjectDescriptionFlags = 0, MaxStackSize = (ushort?)maxStack, PluralName = plural });

    private static VendorStock Stock(params VendorStockEntry[] rows) =>
        new(new VendorApproachMsg(0x7A9B4027, 0, 0, 1_000_000, true, 0.9f, 1.35f, 0, 0, string.Empty, [.. rows.Select(static r => new VendorEntry(r.Stack, r.Guid, r.Desc))]), 1, 0);

    private static string[] Labels(IReadOnlyList<VendorTypeFilter> filters) => [.. filters.Select(static f => f.Label)];

    [Fact]
    public void The_filters_are_retails_18_categories_in_order_and_their_union_is_0x2DDCFFBF()
    {
        Assert.Equal(
            ["Armor", "Books, Paper", "Clothing", "Containers", "Food", "Gems", "Jewelry", "Keys, Tools", "Miscellaneous", "Services", "Spell Components", "Trade Notes", "Weapons", "Mana Stones", "Magic Items", "Alchemical Items", "Cooking Items", "Fletching Items"],
            Labels(VendorRules.Filters));
        Assert.Equal(
            [0x2u, 0x2000u, 0x4u, 0x200u, 0x20u, 0x800u, 0x8u, 0x20004000u, 0x490u, 0x100000u, 0x1000u, 0x40000u, 0x101u, 0x80000u, 0x8000u, 0x4800000u, 0x400000u, 0x9000000u],
            VendorRules.Filters.Select(static f => f.Mask).ToArray());
        Assert.Equal(0x2DDCFFBFu, VendorRules.FilterUnion);
        Assert.DoesNotContain(VendorRules.Filters, static f => f.Label == "All");
    }

    [Fact]
    public void The_menu_offers_the_categories_the_stock_holds()
    {
        // Thelnoth's stand-in stock: Misc rows (0x80) and trade notes (0x40000); Renald's: armour, clothing, food and weapons; Ianto's: gems.
        Assert.Equal(["Miscellaneous", "Trade Notes"], Labels(VendorRules.FiltersFor(Stock(Row(-1, 0x80), Row(-1, 0x40000), Row(-1, 0x80)), retail: false)));
        Assert.Equal(["Armor", "Clothing", "Food", "Weapons"], Labels(VendorRules.FiltersFor(Stock(Row(-1, 0x100), Row(-1, 0x2), Row(-1, 0x20), Row(-1, 0x4), Row(-1, 0x1)), retail: false)));
        Assert.Equal(["Gems"], Labels(VendorRules.FiltersFor(Stock(Row(-1, 0x800)), retail: true)));
        Assert.Empty(VendorRules.FiltersFor(Stock(), retail: false));
        Assert.Empty(VendorRules.FiltersFor(null, retail: false));
    }

    [Fact]
    public void A_type_no_category_covers_is_under_Miscellaneous_by_default_and_unlisted_in_retail_G3()
    {
        var money = Stock(Row(-1, 0x40)); // the Festival Vendor's Pyreal row
        Assert.Empty(VendorRules.FiltersFor(money, retail: true));
        var misc = Assert.Single(VendorRules.FiltersFor(money, retail: false));
        Assert.Equal("Miscellaneous", misc.Label);
        Assert.True(VendorRules.Takes(misc, 0x40, retail: false));

        var none = Stock(Row(-1, 0));
        Assert.Empty(VendorRules.FiltersFor(none, retail: true));
        Assert.True(VendorRules.Takes(Assert.Single(VendorRules.FiltersFor(none, retail: false)), 0, retail: false));

        var fletching = VendorRules.Filters[^1];
        Assert.True(VendorRules.Takes(fletching, 0x8000000, retail: true));
        Assert.True(VendorRules.Takes(fletching, 0x1000000, retail: true));
        Assert.False(VendorRules.Takes(fletching, 0x2000000, retail: true)); // CraftFletchingBase is in no category
    }

    [Fact]
    public void The_shown_stack_and_the_listing_follow_the_stock_and_the_buy_list()
    {
        var unlimitedStack = Row(-1, 0x80, maxStack: 100);
        Assert.Equal(100u, VendorRules.ShownStack(unlimitedStack, 0));
        Assert.True(VendorRules.Listed(unlimitedStack, 5_000));
        Assert.Equal(1u, VendorRules.ShownStack(Row(-1, 0x2), 0));

        var limited = Row(175, 0x100, maxStack: 1000);
        Assert.Equal(175u, VendorRules.ShownStack(limited, 0));
        Assert.Equal(75u, VendorRules.ShownStack(limited, 100));
        Assert.True(VendorRules.Listed(limited, 100));
        Assert.False(VendorRules.Listed(limited, 175));
        Assert.Equal(1u, VendorRules.ShownStack(Row(5, 0x2), 0)); // a non-stackable limited row shows its own stack

        var zero = Row(0, 0x80, maxStack: 100);
        Assert.True(VendorRules.Listed(zero, 0)); // retail lists a listed 0 (M4 D16 keeps it unbuyable)
        Assert.Equal(0u, VendorRules.ShownStack(zero, 0));

        Assert.Equal(6u, VendorRules.ShownStack(unlimitedStack, 6, adoptedLine: 6)); // G8: the buy line's amount
        Assert.Equal(1u, VendorRules.ShownStack(Row(-1, 0x2), 3, adoptedLine: 3)); // not for a non-stackable
    }

    [Fact]
    public void The_default_split_is_one_for_the_single_unit_types_and_else_the_whole_stack()
    {
        Assert.Equal(1u, VendorRules.DefaultSplit(Row(-1, 0x80, 100), 100)); // Misc
        Assert.Equal(1000u, VendorRules.DefaultSplit(Row(-1, 0x100, 1000), 1000)); // a missile weapon
        Assert.Equal(1u, VendorRules.DefaultSplit(Row(-1, 0x1000, 100), 100)); // SpellComponents
        Assert.Equal(1u, VendorRules.DefaultSplit(Row(-1, 0x100), 1));
        for (var bit = 0; bit < 32; bit++)
        {
            var type = 1u << bit;
            Assert.Equal((type & VendorRules.SingleUnitTypes) != 0 ? 1u : 50u, VendorRules.DefaultSplit(Row(-1, type, 50), 50));
        }
    }

    [Fact]
    public void The_overlay_shows_a_limited_rows_listed_amount_and_hides_an_unlimited_one_or_a_zero()
    {
        Assert.Equal(-1, VendorRules.QuantityOverlay(Row(-1, 0x80)));
        Assert.Equal(-1, VendorRules.QuantityOverlay(Row(0, 0x80)));
        Assert.Equal(1, VendorRules.QuantityOverlay(Row(1, 0x80)));
        Assert.Equal(175, VendorRules.QuantityOverlay(Row(175, 0x100)));
    }

    [Fact]
    public void The_vendors_plural_is_every_windows_GetObjectName_rule()
    {
        Assert.Equal("Potions of Healing", RetailObjectName.Plural("Potion of Healing", "Potions of Healing", retail: true));
        Assert.Equal("Potions of Healing", RetailObjectName.Plural("Potion of Healing", "Potions of Healing", retail: false));
        Assert.Equal("Potion of Healings", RetailObjectName.Plural("Potion of Healing", null, retail: true));
        Assert.Equal("Glasses", RetailObjectName.Plural("Glass", null, retail: true));
        Assert.Equal("Glasses", RetailObjectName.Plural("Glass", null, retail: false));
        Assert.Equal("Armor Layering Tool (Top)s", RetailObjectName.Plural("Armor Layering Tool (Top)", null, retail: true));
        Assert.Equal("Boxs", RetailObjectName.Plural("Box", null, retail: true));
        Assert.Equal("Boxes", RetailObjectName.Plural("Box", null, retail: false));
        Assert.Equal(string.Empty, RetailObjectName.Plural(string.Empty, null, retail: true)); // GetObjectName returns an empty name's plural empty
        Assert.Equal(string.Empty, RetailObjectName.Plural(string.Empty, null, retail: false));
        Assert.Equal("Boxes", HouseRules.PaymentName(new HousePaymentLine(2, 0, "Box", string.Empty), retailPlural: false)); // the one shared rule
        Assert.Equal("Boxs", HouseRules.PaymentName(new HousePaymentLine(2, 0, "Box", string.Empty), retailPlural: true));
    }

    [Fact]
    public void The_texts_are_retails()
    {
        Assert.Equal("costs 14p (you have 10,000p)", VendorRules.CostLine(14, 1, 10_000));
        Assert.Equal("cost 1,148p (you have 10,000p)", VendorRules.CostLine(1_148, 5, 10_000));
        Assert.Equal("This item costs 1 Trade Notes (250,000). You have 3 Trade Notes (250,000).", VendorRules.AltCostLine(1, "Trade Notes (250,000)", 3));
        Assert.Equal("Buying 2 items worth 2 Trade Notes (250,000).", VendorRules.AltBuyingLine(2, 2, "Trade Notes (250,000)"));
        Assert.Equal("Buying 1 item worth 50 x.", VendorRules.AltBuyingLine(1, 50, "x"));
        Assert.Equal("You have 250000 x.", VendorRules.AltPurseLine(250_000, "x"));
        Assert.Equal("Splitting the Potions of Healing before selling them", VendorRules.SplittingText("Potions of Healing"));
        Assert.Equal("5 Arrows", VendorRules.ItemNameLine(Row(-1, 0x100, 25, "Arrow"), 5, retailPlural: true));
        Assert.Equal("Arrow", VendorRules.ItemNameLine(Row(-1, 0x100, 25, "Arrow"), 1, retailPlural: true));
        Assert.Equal("5 ", VendorRules.ItemNameLine(Row(-1, 0x100, 25, string.Empty), 5, retailPlural: true)); // "%d %hs" over an empty NAME_PLURAL (VendorItemsUI::UpdateItemsUI 0x004C44D0)
        Assert.Equal("5 ", VendorRules.ItemNameLine(Row(-1, 0x100, 25, string.Empty), 5, retailPlural: false));
    }

    [Fact]
    public void The_name_line_puts_the_material_in_front_of_the_name_and_of_the_vendors_plural()
    {
        // ACCWeenieObject::GetObjectName (11.6096 0x0058F510): "<material> <name>"; ACE's MaterialType.Gold is 0x3C (MaterialType.cs:65).
        static string? Gold(uint type) => type == 0x3C ? "Gold" : null;
        var box = Row(-1, 0x80, 25, "Box") with { Desc = Row(-1, 0x80, 25, "Box").Desc with { MaterialType = 0x3C } };
        Assert.Equal("Gold Box", VendorRules.ItemNameLine(box, 1, retailPlural: true, Gold));
        Assert.Equal("3 Gold Boxs", VendorRules.ItemNameLine(box, 3, retailPlural: true, Gold)); // G9 as retail
        Assert.Equal("3 Gold Boxes", VendorRules.ItemNameLine(box, 3, retailPlural: false, Gold)); // G9 fixed
        Assert.Equal("3 Boxes", VendorRules.ItemNameLine(box, 3, retailPlural: false)); // no lookup: no material
    }

    [Fact]
    public void A_non_stackable_lines_price_is_the_sum_of_its_units_as_retails_per_cell_total()
    {
        // VendorBuyUI::UpdateTransactionValue (11.6096 0x004C3D40) sums one cell per unit; the window keeps the server's charge, PriceToBuy (ACE prices each created object: Vendor.BuyItems_ValidateTransaction): the same for a non-stackable row.
        var stock = Stock(Row(-1, 0x80, guid: 0x80000020) with { Desc = Row(-1, 0x80).Desc with { Value = 10 } });
        var row = stock.Entries[0];
        Assert.Equal(7 * stock.PriceToBuy(row, 1), stock.PriceToBuy(row, 7));
    }

    [Fact]
    public void Only_an_existing_line_above_5000_is_refused()
    {
        Assert.False(VendorRules.LineTooBig(0, 5_000));
        Assert.False(VendorRules.LineTooBig(0, 9_999)); // a new line takes any split
        Assert.False(VendorRules.LineTooBig(4_999, 1));
        Assert.True(VendorRules.LineTooBig(4_999, 2));
    }

    [Fact]
    public void The_first_row_skips_a_row_all_in_the_cart_unless_retail_G1()
    {
        var limited = Row(2, 0x80, 100, guid: 0x80000010);
        var next = Row(-1, 0x80, 100, guid: 0x80000011);
        Assert.Equal(next.Guid, VendorRules.FirstRow([limited, next], g => g == limited.Guid ? 2u : 0u, retail: false));
        Assert.Equal(limited.Guid, VendorRules.FirstRow([limited, next], g => g == limited.Guid ? 2u : 0u, retail: true));
        Assert.Equal(0u, VendorRules.FirstRow([], static _ => 0, retail: false));
    }

    private const uint Pack = 0x80000200;
    private const uint Stack = 0x80000201;
    private const uint SideStack = 0x80000202;
    private const uint Note = 0x80000203;
    private const uint SideNote = 0x80000204;
    private const uint WornNote = 0x80000205;
    private const uint Other = 0x80000206;
    private const uint NoteWcid = 20630;
    private const uint Focus = 0x80000207;

    private static ReducerHarness Inventory(byte mainCapacity, byte sideCapacity, int mainFill, int sideFill, bool focus = false)
    {
        var h = new ReducerHarness();
        h.EnterWorld();
        var self = ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), name: "Tester");
        h.Reducer.OnCreateObject(h.Context, self with { Weenie = self.Weenie with { Header = WeenieHeaderFlags.ItemsCapacity, ItemsCapacity = mainCapacity } }, isUpdate: true);
        var main = new List<ContentDesc>();
        void Item(uint guid, uint container, uint wcid, ushort stack, uint? wielder = null)
        {
            var o = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Item");
            h.Reducer.OnCreateObject(h.Context, o with { Weenie = o.Weenie with { WeenieClassId = wcid, ContainerId = wielder is null ? container : null, WielderId = wielder, StackSize = stack } }, isUpdate: false);
        }

        var pack = ReducerHarness.Create(Pack, ReducerHarness.Stamps(), null, name: "Pack");
        h.Reducer.OnCreateObject(h.Context, pack with { Weenie = pack.Weenie with { Header = WeenieHeaderFlags.ItemsCapacity, ItemsCapacity = sideCapacity, ContainerId = Player } }, isUpdate: false);
        Item(Stack, Player, 377, 10);
        Item(Note, Player, NoteWcid, 2);
        Item(Other, Player, 2621, 4);
        main.AddRange([new ContentDesc(Stack, 0), new ContentDesc(Note, 0), new ContentDesc(Other, 0)]);
        if (focus)
        {
            var f = ReducerHarness.Create(Focus, ReducerHarness.Stamps(), null, name: "Foci of Enchantment"); // the world's foci weenies carry no ItemsCapacity (weenie_properties_int type 6 is absent for 15268 to 15271 and 43173)
            h.Reducer.OnCreateObject(h.Context, f with { Weenie = f.Weenie with { ContainerId = Player } }, isUpdate: false);
            main.Add(new ContentDesc(Focus, 2)); // ACE's ContainerType.Foci, listed with the side packs before the pack
        }

        main.Add(new ContentDesc(Pack, 1));
        for (var i = 0; i < mainFill; i++)
        {
            Item(0x80000300u + (uint)i, Player, 9, 1);
            main.Add(new ContentDesc(0x80000300u + (uint)i, 0));
        }

        Item(WornNote, 0, NoteWcid, 7, wielder: Player);
        h.Reducer.OnPlayerDescription(
            h.Context,
            new GameEventHeader(Player, 1, 0x0013),
            new PlayerDescriptionMsg
            {
                IntProperties = ImmutableDictionary<uint, int>.Empty,
                Attributes = [new AttributeDesc(1, 0, 100, 0)],
                Inventory = [.. main],
                Equipped = [new EquippedDesc(WornNote, 0x8000, 0)],
            });
        var side = new List<ViewContentsEntry> { new(SideStack, 0), new(SideNote, 0) };
        Item(SideStack, Pack, 377, 6);
        Item(SideNote, Pack, NoteWcid, 3);
        for (var i = 0; i < sideFill; i++)
        {
            Item(0x80000400u + (uint)i, Pack, 9, 1);
            side.Add(new ViewContentsEntry(0x80000400u + (uint)i, 0));
        }

        h.Reducer.OnViewContents(h.Context, new GameEventHeader(Player, 2, GameEventTypes.ViewContents), new ViewContentsEvent(Pack, [.. side]));
        return h;
    }

    [Fact]
    public void The_held_currency_counts_the_main_pack_and_the_side_packs_not_a_worn_one_or_another_class()
    {
        var h = Inventory(mainCapacity: 102, sideCapacity: 24, mainFill: 0, sideFill: 0);
        Assert.Equal(5, VendorStock.HeldCurrency(h.State, NoteWcid)); // 2 in the main pack, 3 in the side pack, the worn 7 not counted
        Assert.Equal(4, VendorStock.HeldCurrency(h.State, 2621));
        Assert.Equal(0, VendorStock.HeldCurrency(h.State, 0));
    }

    // VendorSellUI::AcceptDragObject (11.6096 0x004C5AF0): AttemptToPlaceInContainer with the player as the top container, the stack's own container preferred, no auto-merge, place 0.
    private static PlaceVerdict SplitFor(ReducerHarness h, uint stack) =>
        GamePlaceRules.ChooseContainer(h.State, stack, GamePlaceRules.PlayerOf(h.State), h.State.Objects.TryGet(stack, out var o) ? o.ContainerId ?? 0 : 0, autoMerge: false, 0, split: 2);

    [Fact]
    public void The_split_goes_into_the_stacks_own_container_else_the_main_pack_else_a_side_pack_with_room()
    {
        var roomy = Inventory(mainCapacity: 102, sideCapacity: 24, mainFill: 0, sideFill: 0);
        Assert.Equal((PlaceKind.Split, Player, 2), (SplitFor(roomy, Stack).Kind, SplitFor(roomy, Stack).Target, SplitFor(roomy, Stack).Amount)); // its own container, the main pack
        Assert.Equal(Pack, SplitFor(roomy, SideStack).Target); // its own side pack

        var mainFull = Inventory(mainCapacity: 3, sideCapacity: 24, mainFill: 0, sideFill: 0); // three ordinary items fill a main pack of three
        Assert.Equal(Pack, SplitFor(mainFull, Stack).Target);

        var sideFull = Inventory(mainCapacity: 102, sideCapacity: 2, mainFill: 0, sideFill: 0);
        Assert.Equal(Player, SplitFor(sideFull, SideStack).Target);

        var allFull = Inventory(mainCapacity: 3, sideCapacity: 2, mainFill: 0, sideFill: 0);
        Assert.Equal((PlaceKind.Refuse, "Backpack is completely full!"), (SplitFor(allFull, Stack).Kind, SplitFor(allFull, Stack).Line));
    }

    [Fact]
    public void A_foci_holds_no_items_so_it_is_never_the_splits_container_and_takes_no_main_pack_slot()
    {
        var mainFull = Inventory(mainCapacity: 3, sideCapacity: 24, mainFill: 0, sideFill: 0, focus: true);
        Assert.Equal(Pack, SplitFor(mainFull, Stack).Target); // the foci before the pack has no ItemsCapacity, which WillItemFitInContainer reads as 0

        var roomy = Inventory(mainCapacity: 4, sideCapacity: 24, mainFill: 0, sideFill: 0, focus: true);
        Assert.Equal(Player, SplitFor(roomy, Stack).Target); // ACE's CountPackItems leaves out a foci (UseBackpackSlot), so three items in a pack of four leave room
    }

    [Fact]
    public void A_type_with_a_covered_bit_stays_out_of_Miscellaneous_when_G3_is_fixed()
    {
        var misc = VendorRules.Filters.Single(static f => f.Label == VendorRules.MiscellaneousLabel);
        var magic = VendorRules.Filters.Single(static f => f.Label == "Magic Items");
        const uint Mixed = 0x8000 | 0x200000; // MagicItems with an uncovered bit
        Assert.True(VendorRules.Takes(magic, Mixed, retail: false));
        Assert.False(VendorRules.Takes(misc, Mixed, retail: false));
        Assert.Equal(["Magic Items"], Labels(VendorRules.FiltersFor(Stock(Row(-1, Mixed)), retail: false)));
        Assert.True(VendorRules.Takes(misc, 0x200000, retail: false)); // only uncovered bits
        Assert.False(VendorRules.Takes(misc, 0x200000, retail: true));
        Assert.Equal(0x490u, misc.Mask);
    }
}

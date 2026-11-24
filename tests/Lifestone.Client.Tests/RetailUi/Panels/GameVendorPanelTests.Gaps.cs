using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.RetailUi.Panels;

// The vendor window's retail gaps (retail-gap S11; docs/retail-ui.md section 23.11.1) over the real layout: the type filter (VendorItemsUI::OpenVendor, 11.6096 0x004C22C0), the quantity overlay (UpdateQuantityOverlay 0x004C18B0),
// the split of a buy (ItemHolder::GetObjectSplitSize 0x00587D30 through SplitSizeSource), the partial-stack sale (VendorSellUI::AcceptDragObject 0x004C5AF0) and the alternate currency; each glitch fixed by default and restored
// by UiRetailGlitches.VendorWindow.
public sealed partial class GameVendorPanelTests
{
    private const uint UnlimitedArrows = 0x80000360;
    private const uint LimitedArrows = 0x80000361;
    private const uint FiveBows = 0x80000362;
    private const uint PackStack = 0x80000108;
    private const uint NewStack = 0x80000109;
    private const uint Notes = 0x8000010A;
    private const uint ToolRow = 0x80000370;
    private const uint ReductionRow = 0x80000371;
    private const uint NoteWcid = 20630;
    private const string NotePlural = "Trade Notes (250,000)";

    private static string? Tooltip(UiItem cell) => cell.TooltipText?.Literal;

    private static AceVendorRow[] Weapons() =>
    [
        VendorRig.Row(-1, UnlimitedArrows, "Arrow", 300, 0x100, 5, stackSize: 1, maxStack: 1000),
        VendorRig.Row(175, LimitedArrows, "Arrow", 300, 0x100, 5, stackSize: 1, maxStack: 1000),
        VendorRig.Row(5, FiveBows, "Yag", 301, 0x100, 90),
    ];

    private static CreateObjectMsg Potions(uint guid, ushort stack, uint value) => Item(guid, "Potion of Healing", 0x80, value, stack: stack);

    private static CreateObjectMsg NotesInPack(ushort count)
    {
        var o = Item(Notes, "Trade Note (250,000)", 0x40000, 250_000u * count, stack: count);
        return o with { Weenie = o.Weenie with { WeenieClassId = NoteWcid } };
    }

    [RequiresLocalDatsFact]
    public void The_type_menu_lists_retails_categories_for_the_stock_and_the_shop_shows_the_selected_one()
    {
        using var g = Enter();
        var window = g.Window;
        var menu = window.TypeMenu!;
        Assert.Equal(["Miscellaneous", "Weapons"], window.TypeFilters.Select(static f => f.Label).ToArray());
        Assert.Equal(2, menu.ItemCount);
        Assert.Empty(g.Rig.Manager.Dialogs.OpenDialogs); // no not-built dialog
        Assert.Equal([KitRow, PotionRow, ZeroRow], Shown(window.ShopRow!));

        menu.Open();
        g.Frames(2);
        Assert.True(menu.IsOpen);
        Assert.True(g.Rig.Click(menu.GetItem(1)!)); // "Weapons" on the popup
        g.Frames(2);
        Assert.Equal("Weapons", window.TypeFilterLabel);
        Assert.Equal(0x101u, window.TypeFilterMask);
        Assert.Equal([ArrowRow], Shown(window.ShopRow!));
        Assert.Equal(ArrowRow, window.SelectedShopRow);
        Assert.Equal(ArrowRow, window.ShopRow!.SelectedItemId);
        Assert.DoesNotContain(g.Rig.Log.Lines, static l => l.Contains("TODO(m4-vendor-type-filter)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_refresh_keeps_the_selected_row_and_category_G1_G2()
    {
        using var g = Enter();
        var window = g.Window;
        g.Rig.Click(window.ShopRow!.CellAt(1)!);
        Assert.Equal(PotionRow, window.SelectedShopRow);
        g.Stock();
        g.Frames(3);
        Assert.Equal(PotionRow, window.SelectedShopRow); // fixed G1: the row stays

        g.Stock(rows: [VendorRig.Row(-1, 0x80000380, "Leather Cap", 50, 0x2, 40), .. ThelnothRows()]); // "Armor" comes before the selected "Miscellaneous"
        g.Frames(3);
        Assert.Equal(["Armor", "Miscellaneous", "Weapons"], window.TypeFilters.Select(static f => f.Label).ToArray());
        Assert.Equal("Miscellaneous", window.TypeFilterLabel); // fixed G2: the category, not the index
        Assert.Equal(PotionRow, window.SelectedShopRow);
    }

    [RequiresLocalDatsFact]
    public void Retail_selects_the_first_row_after_every_0062_and_keeps_the_menus_index_G1_G2()
    {
        using var g = Enter(glitches: UiRetailGlitches.VendorWindow);
        var window = g.Window;
        g.Rig.Click(window.ShopRow!.CellAt(1)!);
        g.Stock();
        g.Frames(3);
        Assert.Equal(KitRow, window.SelectedShopRow); // G1: the category's first row

        g.Stock(rows: [VendorRig.Row(-1, 0x80000380, "Leather Cap", 50, 0x2, 40), .. ThelnothRows()]);
        g.Frames(3);
        Assert.Equal("Armor", window.TypeFilterLabel); // G2: index 0 kept, now another category
        Assert.Equal(0x80000380u, window.SelectedShopRow);
    }

    [RequiresLocalDatsFact]
    public void A_row_no_category_covers_is_under_Miscellaneous_G3()
    {
        AceVendorRow[] rows = [VendorRig.Row(-1, 0x80000390, "Pyreal", 273, 0x40, 1), VendorRig.Row(-1, KitRow, "Handy Healing Kit", 628, 0x80, 10)];
        using (var g = Enter())
        {
            g.Stock(rows: rows);
            g.Frames(3);
            Assert.Equal([0x80000390u, KitRow], Shown(g.Window.ShopRow!));
        }

        using var retail = Enter(glitches: UiRetailGlitches.VendorWindow);
        retail.Stock(rows: rows);
        retail.Frames(3);
        Assert.Equal([KitRow], Shown(retail.Window.ShopRow!)); // G3: the Pyreal row is in no category
    }

    [RequiresLocalDatsFact]
    public void The_selected_limited_rows_cell_shows_its_listed_count_and_an_unlimited_one_none_G4()
    {
        using var g = Enter();
        var window = g.Window;
        g.Stock(rows: Weapons());
        g.Frames(3);
        var shop = window.ShopRow!;
        Assert.Equal([UnlimitedArrows, LimitedArrows, FiveBows], Shown(shop));
        Assert.All(Enumerable.Range(0, 3), i => Assert.Equal(-1, shop.CellAt(i)!.Quantity)); // no shop cell shows a count, the unlimited stackable's 1000 included
        Assert.Equal("1000 Arrows", Tooltip(shop.CellAt(0)!)); // the tooltip reads the shown stack
        Assert.Equal("175 Arrows", Tooltip(shop.CellAt(1)!));

        g.Rig.Click(shop.CellAt(1)!);
        Assert.Equal(175, shop.CellAt(1)!.Quantity);
        Assert.True(shop.CellAt(1)!.QuantityText is { Visible: true });
        g.Stock(rows: Weapons()); // a redraw keeps the overlay on the selected cell
        g.Frames(3);
        Assert.Equal(175, shop.FindItem(LimitedArrows)!.Quantity);

        window.SplitSizeSource = guid => guid == LimitedArrows ? 100u : null;
        Assert.True(window.AddToCart(LimitedArrows));
        Assert.Equal("75 Arrows", Tooltip(shop.FindItem(LimitedArrows)!)); // what is left after the buy list
        Assert.Equal(175, shop.FindItem(LimitedArrows)!.Quantity); // the overlay reads the listed amount
        window.SplitSizeSource = null;

        g.Rig.Click(shop.CellAt(0)!);
        Assert.Equal(-1, shop.CellAt(0)!.Quantity); // retail draws no unlimited mark
        Assert.Equal(-1, shop.FindItem(LimitedArrows)!.Quantity); // fixed G4: only the selected cell
    }

    [RequiresLocalDatsFact]
    public void Retail_keeps_the_overlay_on_every_cell_selected_until_the_list_is_rebuilt_G4()
    {
        using var g = Enter(glitches: UiRetailGlitches.VendorWindow);
        var window = g.Window;
        g.Stock(rows: Weapons());
        g.Frames(3);
        var shop = window.ShopRow!;
        g.Rig.Click(shop.CellAt(1)!);
        g.Rig.Click(shop.CellAt(2)!);
        Assert.Equal(175, shop.CellAt(1)!.Quantity);
        Assert.Equal(5, shop.CellAt(2)!.Quantity);
        g.Stock(rows: Weapons()); // the 0062 rebuilds the list
        g.Frames(3);
        Assert.Equal(-1, shop.CellAt(1)!.Quantity);
    }

    [RequiresLocalDatsFact]
    public void A_stackable_rows_buy_amount_is_the_split()
    {
        using var g = Enter();
        var window = g.Window;
        Assert.True(window.SelectTypeFilter(1)); // "Weapons": the arrow (unlimited, stacks to 25)
        g.Frames(2);
        var stock = g.Session.State.Vendor!;
        var arrow = stock.Find(ArrowRow)!;
        Assert.Equal(ArrowRow, window.SelectedShopRow);
        Assert.Equal(25u, window.ShownStackOf(ArrowRow));
        Assert.Equal("25 Arrows", window.ItemNameText); // a weapon's default split is the whole shown stack
        Assert.Equal(VendorRules.CostLine(stock.PriceToBuy(arrow, 25), 25, 10_000), window.ItemCostText);

        window.SplitSizeSource = guid => guid == ArrowRow ? 3u : null;
        window.StackSliderChanged(3, 25);
        Assert.Equal("3 Arrows", window.ItemNameText);
        Assert.Equal(VendorRules.CostLine(stock.PriceToBuy(arrow, 3), 3, 10_000), window.ItemCostText);
        Assert.NotNull(window.BuyNow(ArrowRow));
        Assert.Equal([(ArrowRow, 3u)], window.LastBuyItems.ToArray());

        Assert.True(window.AddToCart(ArrowRow));
        Assert.True(window.AddToCart(ArrowRow));
        Assert.Equal(6u, window.CartAmount(ArrowRow));
        window.OpenTab(GameVendorPanel.BuyTabId);
        g.Frames(2);
        Assert.Equal([ArrowRow], Shown(window.BuyRow!)); // a stackable line is one cell
        Assert.Equal(6, window.BuyRow!.CellAt(0)!.Quantity); // Lifestone's pack convention (TODO(m3-quantity-source)): retail's buy cells show no count

        window.SplitSizeSource = guid => guid == ArrowRow ? 25u : null; // the slider's maximum, the shown stack
        var adds = 0;
        while (window.AddToCart(ArrowRow) && adds < 400)
        {
            adds++;
        }

        Assert.Equal(6u + (25u * (uint)adds), window.CartAmount(ArrowRow));
        Assert.True(window.CartAmount(ArrowRow) + 25 > VendorRules.MaxLineAmount);
        Assert.Equal(VendorRules.TooMuchText, window.Status);
    }

    [RequiresLocalDatsFact]
    public void A_misc_rows_default_split_is_one()
    {
        using var g = Enter();
        var window = g.Window;
        g.Stock(rows: [VendorRig.Row(-1, PotionRow, "Potion of Healing", 377, 0x80, 170, stackSize: 1, maxStack: 100)]);
        g.Frames(3);
        Assert.Equal(100u, window.ShownStackOf(PotionRow));
        Assert.Equal("Potion of Healing", window.ItemNameText);
        Assert.Equal("costs 230p (you have 10,000p)", window.ItemCostText);
        Assert.NotNull(window.BuyNow(PotionRow));
        Assert.Equal([(PotionRow, 1u)], window.LastBuyItems.ToArray());
        Assert.NotNull(window.SplitSizeSource); // GamePanels.S11.cs binds the shell's stack split
        Assert.DoesNotContain(g.Rig.Log.Lines, static l => l.Contains(GameVendorPanel.SliderUnboundLine, StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_shop_click_puts_its_row_on_the_toolbars_slider_at_the_shown_stack_and_the_buy_takes_the_sliders_split()
    {
        using var g = Enter(extra: [Potions(PackStack, 10, 1_700)]);
        var window = g.Window;
        var selection = g.Screen.SelectionUi!;
        var selected = 0u;
        selection.SelectedProvider = () => selected;
        selection.SelectRequester = guid => selected = guid;
        var split = selection.Split!;
        var announced = 0;
        split.Changed += (_, _) => announced++;
        Assert.True(window.SelectTypeFilter(1)); // "Weapons": the arrow (unlimited, stacks to 25)
        g.Frames(2);
        var cell = window.ShopRow!.FindItem(ArrowRow)!;
        g.Rig.Click(cell);
        g.Frames(1);

        // ACCWeenieObject::SetSelectedObject: the toolbar shows the row with its slider at the shop's stack (VendorSubUI::SetObjectStackSize 0x004C1110) and retail's start (the whole stack for a weapon).
        Assert.Equal(ArrowRow, selected);
        Assert.Equal((ArrowRow, 25, 25), (split.Item, split.MaxSplitSize, split.SplitSize));
        Assert.True(split.Shown);
        Assert.Equal(25u, window.SplitFor(ArrowRow));

        Assert.True(split.SetAmount(3)); // the box's focus loss: CM_UI::SendNotice_StackSliderChanged, heard by gmVendorUI::RecvNotice_StackSliderChanged
        Assert.Equal(1, announced);
        Assert.Equal("3 Arrows", window.ItemNameText);
        Assert.True(window.AddToCart(ArrowRow));
        Assert.Equal(3u, window.CartAmount(ArrowRow));

        // A pack stack the slider does not show sells whole; once selected, at its split.
        Assert.Equal(10u, window.SplitFor(PackStack));
        selected = PackStack;
        g.Frames(1);
        Assert.True(split.SetAmount(4));
        Assert.Equal(4u, window.SplitFor(PackStack)); // ItemHolder::GetObjectSplitSize: the selected stack's split
    }

    [RequiresLocalDatsFact]
    public void A_selected_shop_row_stays_selected_when_the_window_closes_and_is_cleared_when_a_0062_drops_it()
    {
        using var g = Enter();
        var window = g.Window;
        var selection = g.Screen.SelectionUi!;
        var selected = 0u;
        selection.SelectedProvider = () => selected;
        selection.SelectRequester = guid => selected = guid;
        Assert.True(window.SelectTypeFilter(1)); // "Weapons": the arrow
        g.Frames(2);
        g.Rig.Click(window.ShopRow!.FindItem(ArrowRow)!);
        g.Frames(1);
        Assert.Equal(ArrowRow, selected);
        var shown = selection.NameText;
        Assert.NotEmpty(shown);

        // gmVendorUI::CloseVendor (11.6096 0x004C3C10) flushes the lists and leaves the selection: the field keeps the row.
        window.Close();
        g.Frames(2);
        Assert.Equal(ArrowRow, selected);
        Assert.Equal(shown, selection.NameText);

        // The next 0062 has no arrow row: VendorItemsUI::RemoveFromShop (0x004C48D0) clears the selection.
        g.Stock(rows: [.. ThelnothRows().Where(static r => r.Item.Guid != ArrowRow)]);
        g.Frames(3);
        Assert.Equal(0u, selected);
    }

    [RequiresLocalDatsFact]
    public void An_item_dropped_on_the_vendor_in_the_world_goes_into_the_sell_list_whole_or_once_the_used_vendor_opens()
    {
        using var g = Enter(openVendor: false, extra: [Potions(PackStack, 10, 1_700)]);
        var window = g.Window;
        var thelnoth = ReducerHarness.Create(Thelnoth, ReducerHarness.Stamps(), ReducerHarness.Position(Cell, 11, 20), name: "Thelnoth Cort the Healer");
        g.Create(thelnoth with { Weenie = thelnoth.Weenie with { Header = WeenieHeaderFlags.UseRadius, UseRadius = 3f, ObjectDescriptionFlags = GamePlaceRules.VendorFlag } });
        g.Frames(1);
        var world = g.Screen.PanelControllers!.WorldDrop!;
        world.ObjectAt = (_, _) => Thelnoth;

        // ClientUISystem::AttemptSellToVendor (11.6096 0x00564DB0), the window not open: the vendor is used, and its 0062 lists the item (Handle_VendorInfo 0x00566AB0).
        world.Drop(new UiDragPayload(PackKit, null!, null, Stack: false), null);
        Assert.Equal(PlaceKind.Sell, world.LastVerdict!.Value.Kind);
        Assert.Empty(window.SellItems);
        Assert.Contains(g.Rig.Log.Lines, static l => l.Contains("whose window is not open: the vendor is used", StringComparison.Ordinal));
        g.Stock();
        g.Frames(3);
        Assert.Equal([PackKit], window.SellItems.ToArray());
        Assert.Equal(GameVendorPanel.SellTabId, window.OpenTabId);

        // The window open on this vendor: CM_Vendor::SendNotice_AddItemToSell at once (VendorSellUI::AddItemToSell 0x004C5610).
        world.Drop(new UiDragPayload(PackStack, null!, null, Stack: false), null); // the whole stack of 10
        Assert.Equal([PackKit, PackStack], window.SellItems.ToArray());

        // A sale to another vendor waits for that vendor's window: Thelnoth's next 0062 does not list it, and forgets it (Handle_VendorInfo clears the attempt on every 0062), so that vendor's
        // window opened later lists nothing.
        const uint Other = 0x7A9B4099;
        window.SellFromWorld(Other, PackKit);
        g.Stock();
        g.Frames(3);
        Assert.Equal([PackKit, PackStack], window.SellItems.ToArray());
        g.Stock(vendor: Other);
        g.Frames(3);
        Assert.Equal(Other, window.ShownVendor);
        Assert.Empty(window.SellItems);
    }

    [RequiresLocalDatsFact]
    public void A_stackable_line_is_removed_whole_and_bought_whole_G5()
    {
        using var g = Enter();
        var window = g.Window;
        window.SelectTypeFilter(1);
        window.SplitSizeSource = guid => guid == ArrowRow ? 3u : null;
        window.AddToCart(ArrowRow);
        window.AddToCart(ArrowRow);
        window.RemoveFromCart(ArrowRow);
        Assert.Empty(window.Cart); // a stackable line goes whole

        window.AddToCart(ArrowRow);
        window.AddToCart(ArrowRow);
        g.Frames(3);
        Assert.NotNull(window.BuyLine(ArrowRow));
        Assert.Equal([(ArrowRow, 6u)], window.LastBuyItems.ToArray()); // fixed G5: the line's amount
        Assert.Equal(6u, window.CartAmount(ArrowRow)); // until it is confirmed
        window.ReplacePendingTrade(Ended(ActionKind.Buy, ActionOutcomeKind.Confirmed));
        g.Frames(3);
        Assert.Empty(window.Cart);
    }

    [RequiresLocalDatsFact]
    public void Retail_buys_the_split_of_a_stackable_line_and_drops_the_line_G5()
    {
        using var g = Enter(glitches: UiRetailGlitches.VendorWindow);
        var window = g.Window;
        window.SelectTypeFilter(1);
        window.SplitSizeSource = guid => guid == ArrowRow ? 3u : null;
        window.AddToCart(ArrowRow);
        window.AddToCart(ArrowRow);
        Assert.NotNull(window.BuyLine(ArrowRow));
        Assert.Equal([(ArrowRow, 3u)], window.LastBuyItems.ToArray());
        Assert.Empty(window.Cart);
    }

    [RequiresLocalDatsFact]
    public void A_limited_row_all_in_the_cart_leaves_the_shop_and_the_selection_clears()
    {
        using var g = Enter();
        var window = g.Window;
        const uint Two = 0x800003A0;
        g.Stock(rows: [VendorRig.Row(2, Two, "Mana Charge", 2_434, 0x80, 30, stackSize: 1, maxStack: 100), VendorRig.Row(-1, KitRow, "Handy Healing Kit", 628, 0x80, 10)]);
        g.Frames(3);
        Assert.Equal(KitRow, window.SelectedShopRow); // the kit was selected and is still listed (fixed G1)
        g.Rig.Click(window.ShopRow!.CellAt(0)!);
        Assert.Equal(Two, window.SelectedShopRow);
        Assert.True(window.AddToCart(Two)); // a Misc row adds one
        Assert.Equal([Two, KitRow], Shown(window.ShopRow!));
        Assert.True(window.AddToCart(Two));
        Assert.Equal([KitRow], Shown(window.ShopRow!));
        Assert.Equal(0u, window.SelectedShopRow);
    }

    [RequiresLocalDatsFact]
    public void A_stack_dragged_with_a_smaller_split_is_split_into_the_pack_and_the_new_stack_is_listed_G6()
    {
        using var g = Enter(extra: [Potions(PackStack, 10, 1_700)]);
        var window = g.Window;
        Assert.Equal(VendorSellVerdict.Ok, window.AddToSell(PackKit));
        window.SplitSizeSource = guid => guid == PackStack ? 4u : null;
        Assert.Equal(VendorSellVerdict.Ok, window.AddToSell(PackStack));
        var split = Assert.IsAssignableFrom<ActionHandle>(window.LastSplit);
        Assert.Equal((ActionKind.SplitToContainer, ActionSource.Ui), (split.Kind, split.Source));
        Assert.Equal(VendorRules.SplittingText("Potion of Healings"), window.Status);
        window.ReplacePendingSplit(new VendorTradeHandle(9_100, ActionKind.SplitToContainer, ActionSource.Ui, "split (test)", 0));
        g.Frames(2);
        Assert.Equal(PackStack, window.PendingSplitStack);
        Assert.Equal([PackKit], window.SellItems.ToArray()); // the placeholder is not in the trade
        Assert.Equal([PackKit, PackStack], Shown(window.SellRow!));
        Assert.False(window.SellRow!.FindItem(PackStack)!.SellMarkShown);
        Assert.Equal(4, window.SellRow.CellAt(1)!.Quantity);
        Assert.Null(window.SellAll());
        Assert.Equal("A transaction is already in progress", window.Status);

        // ACE's answer in the capture's order (C4): the 0022 of the new guid, the original's 0197, then the new stack's F745.
        g.Feed(AceM3Writers.PutObjInContainer(Player, g.NextEvent(), NewStack, Player, 7, 0));
        g.Frames(2);
        Assert.Equal(PackStack, window.PendingSplitStack);
        Assert.Equal(NewStack, window.PendingSplitNew);
        g.Feed(AceM3Writers.SetStackSize(1, PackStack, 6, 1_020));
        g.Frames(2);
        Assert.Equal(PackStack, window.PendingSplitStack); // the 0197 alone does not replace it
        g.Create(Potions(NewStack, 4, 680));
        g.Frames(2);
        Assert.Equal(0u, window.PendingSplitStack);
        Assert.Equal([PackKit, NewStack], window.SellItems.ToArray());
        Assert.True(window.SellRow.FindItem(NewStack)!.SellMarkShown);
        var stock = g.Session.State.Vendor!;
        Assert.True(g.Session.State.Objects.TryGet(NewStack, out var made));
        Assert.True(g.Session.State.Objects.TryGet(PackKit, out var kit));
        Assert.Equal(stock.PayoutFor(made) + stock.PayoutFor(kit), window.SellTotal);
        Assert.Equal($"Selling 5 items worth {VendorRules.Coins(window.SellTotal)}", window.SellText); // the kit and the four potions
    }

    [RequiresLocalDatsFact]
    public void A_refused_split_takes_the_placeholder_away_with_the_refusal_and_retail_lists_the_original_G6()
    {
        using (var g = Enter(extra: [Potions(PackStack, 10, 1_700)]))
        {
            var window = g.Window;
            window.SplitSizeSource = guid => guid == PackStack ? 4u : null;
            window.AddToSell(PackStack);
            window.ReplacePendingSplit(Ended(ActionKind.SplitToContainer, ActionOutcomeKind.ServerError, "TryAddToInventory failed!"));
            g.Frames(2);
            Assert.Equal(0u, window.PendingSplitStack);
            Assert.Empty(Shown(window.SellRow!));
            Assert.Equal("TryAddToInventory failed!", window.Status);
        }

        using var retail = Enter(glitches: UiRetailGlitches.VendorWindow, extra: [Potions(PackStack, 10, 1_700)]);
        retail.Window.SplitSizeSource = guid => guid == PackStack ? 4u : null;
        retail.Window.AddToSell(PackStack);
        Assert.Equal([PackStack], retail.Window.SellItems.ToArray()); // G6: the original waits in the list, marked
    }

    [RequiresLocalDatsFact]
    public void Sell_this_refuses_part_of_a_stack()
    {
        using var g = Enter(extra: [Potions(PackStack, 10, 1_700)]);
        var window = g.Window;
        Assert.Equal(VendorSellVerdict.Ok, window.AddToSell(PackStack)); // no slider: the whole stack
        Assert.Equal([PackStack], window.SellItems.ToArray());
        Assert.Equal("Selling 10 items worth " + VendorRules.Coins(window.SellTotal), window.SellText); // the stack's size, not one item
        window.SplitSizeSource = guid => guid == PackStack ? 4u : null;
        var sent = window.Sells;
        Assert.Null(window.SellLine(PackStack));
        Assert.Equal(VendorRules.PartOfStackText, window.Status);
        Assert.Equal(sent, window.Sells);
    }

    [RequiresLocalDatsFact]
    public void A_full_pack_refuses_the_split_with_retails_text()
    {
        using var g = Enter(extra: [Potions(PackStack, 10, 1_700)], packCapacity: 7); // seven items fill a main pack of seven, and no side pack
        var window = g.Window;
        window.SplitSizeSource = guid => guid == PackStack ? 4u : null;
        window.AddToSell(PackStack);
        Assert.Null(window.LastSplit);
        Assert.Equal(VendorRules.CannotSplitText, window.Status);
        Assert.Contains(g.Rig.Log.Lines, static l => l.Contains("Backpack is completely full!", StringComparison.Ordinal) && l.Contains(VendorRules.CannotSplitText, StringComparison.Ordinal));
        g.Rig.Frame();
        // VendorSellUI::AcceptDragObject (11.6096 0x004C5AF0) runs AttemptToPlaceInContainer loud: its full-pack line is notice 0x1A, which the spew box shows.
        var spew = Assert.IsType<GameSpewBox>(Assert.IsType<GamePlayScreen>(g.Rig.Flow.CurrentScreen).Chat!.Spew);
        Assert.True(spew.Contains("Backpack is completely full!"), string.Join(" | ", spew.Lines));
    }

    [RequiresLocalDatsFact]
    public void A_refresh_shows_the_shop_rows_own_stack_not_its_buy_lines_G8()
    {
        AceVendorRow[] rows = [VendorRig.Row(-1, UnlimitedArrows, "Arrow", 300, 0x100, 5, stackSize: 1, maxStack: 1000)];
        foreach (var retail in new[] { false, true })
        {
            using var g = Enter(glitches: retail ? UiRetailGlitches.VendorWindow : UiRetailGlitches.None);
            var window = g.Window;
            g.Stock(rows: rows);
            g.Frames(3);
            window.SplitSizeSource = guid => guid == UnlimitedArrows ? 6u : null;
            window.AddToCart(UnlimitedArrows);
            g.Stock(rows: rows);
            g.Frames(3);
            Assert.Equal(retail ? 6u : 1000u, window.ShownStackOf(UnlimitedArrows));
            Assert.Equal(retail ? "6 Arrows" : "1000 Arrows", Tooltip(window.ShopRow!.FindItem(UnlimitedArrows)!));
            window.SelectTypeFilter(0); // a menu choice rebuilds the list
            Assert.Equal(1000u, window.ShownStackOf(UnlimitedArrows));
        }
    }

    [RequiresLocalDatsFact]
    public void The_shop_drag_adds_the_split_like_add()
    {
        using var g = Enter();
        var window = g.Window;
        window.SelectTypeFilter(1);
        g.Frames(2);
        window.SplitSizeSource = guid => guid == ArrowRow ? 3u : null;
        g.DragTo(window.ShopRow!.CellAt(0)!, window.GetChildRecursive(GameVendorPanel.TabPanelId)!);
        Assert.Equal([new VendorCartLine(ArrowRow, 3)], window.Cart.ToArray());
    }

    [RequiresLocalDatsFact]
    public void An_alternate_currency_vendor_trades_with_its_texts_G7()
    {
        AceVendorRow[] rows = [VendorRig.Row(-1, ToolRow, "Armor Layering Tool (Top)", 42724, 0x800, 1, stackSize: 1, maxStack: 100), VendorRig.Row(-1, ReductionRow, "Armor Main Reduction Tool", 42622, 0x800, 50)];
        foreach (var retail in new[] { false, true })
        {
            using var g = Enter(glitches: retail ? UiRetailGlitches.VendorWindow : UiRetailGlitches.None, extra: [NotesInPack(3)]);
            var window = g.Window;
            g.Stock(rows: rows, altWcid: NoteWcid, altCount: 3, altPlural: NotePlural);
            g.Frames(3);
            var stock = g.Session.State.Vendor!;
            var price = stock.PriceToBuy(ToolRow, 1)!.Value;
            Assert.Equal(["Gems"], window.TypeFilters.Select(static f => f.Label).ToArray());
            Assert.Equal(3, window.HeldAlternate);
            Assert.Equal(VendorRules.AltCostLine(price, NotePlural, 3), window.ItemCostText);
            Assert.Equal(VendorRules.AltPurseLine(3, NotePlural), window.BuyPurseText);
            Assert.Equal("Selling 0 items worth 0p", window.SellText); // the sell page stays in pyreals
            Assert.Equal(VendorSellVerdict.Ok, window.AddToSell(PackKit)); // a sale to such a vendor is allowed (ACE pays coins)
            window.ClearSell();

            Assert.True(stock.PriceToBuy(ReductionRow, 1) > 3);
            var sent = window.Buys;
            Assert.Null(window.BuyNow(ReductionRow));
            Assert.Equal(GameVendorPanel.NotEnoughMoneyText, window.Status);
            Assert.Equal(sent, window.Buys);

            Assert.NotNull(window.BuyNow(ToolRow));
            g.Frames(2);
            g.Stock(rows: rows, altWcid: NoteWcid, altCount: 3, altPlural: NotePlural); // ACE's refresh: held + spent (the test's notes were not spent)
            g.Frames(3);
            Assert.Equal(retail ? 3 - price : 3, window.HeldAlternate); // G7: trade_num - m_last_sale
            window.Close();
            g.Stock(rows: rows, altWcid: NoteWcid, altCount: 2, altPlural: NotePlural); // a fresh open
            g.Frames(3);
            Assert.Equal(retail ? 2 : 3, window.HeldAlternate); // OpenVendor clears m_last_sale on a fresh open

            Assert.NotNull(window.BuyNow(ToolRow));
            g.Frames(2);
            Assert.Equal(retail ? 2 - price : 3, window.HeldAlternate);
            window.OpenTab(GameVendorPanel.BuyTabId); // gmVendorUI::OpenTab clears it too
            Assert.Equal(retail ? 2 : 3, window.HeldAlternate);
        }
    }

    [RequiresLocalDatsFact]
    public void A_double_click_on_a_stackable_buy_line_takes_one_unit_and_remove_takes_the_line()
    {
        using var g = Enter();
        var window = g.Window;
        window.SelectTypeFilter(1);
        window.SplitSizeSource = guid => guid == ArrowRow ? 6u : null;
        Assert.True(window.AddToCart(ArrowRow));
        window.OpenTab(GameVendorPanel.BuyTabId);
        g.Frames(2);
        window.RemoveOneFromCart(ArrowRow); // HandleMousePresses: RemoveProfileFromList(.., 1)
        Assert.Equal(5u, window.CartAmount(ArrowRow));
        window.RemoveFromCart(ArrowRow); // the remove button: RemoveProfileFromList(-1) for a stackable line
        Assert.Empty(window.Cart);
    }

    [RequiresLocalDatsFact]
    public void The_items_pages_buttons_ghost_and_its_texts_clear_when_the_selection_is_not_a_shop_cell_G1()
    {
        const uint Two = 0x800003A0;
        AceVendorRow[] rows = [VendorRig.Row(2, Two, "Mana Charge", 2_434, 0x80, 30, stackSize: 1, maxStack: 100), VendorRig.Row(-1, KitRow, "Handy Healing Kit", 628, 0x80, 10)];
        foreach (var retail in new[] { false, true })
        {
            using var g = Enter(glitches: retail ? UiRetailGlitches.VendorWindow : UiRetailGlitches.None);
            var window = g.Window;
            g.Stock(rows: rows);
            g.Frames(3);
            Assert.False(g.Button(GameVendorPanel.BuyNowButtonId).Ghosted);
            Assert.False(g.Button(GameVendorPanel.AddToBuyButtonId).Ghosted);
            g.Rig.Click(window.ShopRow!.FindItem(Two)!);
            Assert.True(window.AddToCart(Two));
            Assert.True(window.AddToCart(Two)); // the buy list holds both: the row leaves the shop
            g.Stock(rows: rows); // a refresh of the open vendor keeps the buy list
            g.Frames(3);
            Assert.Equal([KitRow], Shown(window.ShopRow!));
            Assert.Equal(retail ? Two : KitRow, window.SelectedShopRow); // G1: retail selects the category's first row, which the shop does not list
            Assert.Equal(!retail, window.SelectedRowListed);
            Assert.Equal(retail, g.Button(GameVendorPanel.BuyNowButtonId).Ghosted); // VendorItemsUI::UpdateItemsUI: state 13
            Assert.Equal(retail, g.Button(GameVendorPanel.AddToBuyButtonId).Ghosted);
            Assert.Equal(retail ? string.Empty : "Handy Healing Kit", window.ItemNameText);
            var sent = window.Buys;
            g.Rig.Click(g.Button(GameVendorPanel.BuyNowButtonId));
            Assert.Equal(retail ? sent : sent + 1, window.Buys); // a ghosted button buys nothing
        }
    }

    [RequiresLocalDatsFact]
    public void Retail_shows_no_overlay_after_a_rebuild_that_keeps_the_selection_G4()
    {
        foreach (var retail in new[] { false, true })
        {
            using var g = Enter(glitches: retail ? UiRetailGlitches.VendorWindow : UiRetailGlitches.None);
            var window = g.Window;
            g.Stock(rows: Weapons());
            g.Frames(3);
            var shop = window.ShopRow!;
            g.Rig.Click(shop.CellAt(1)!);
            Assert.Equal(175, shop.CellAt(1)!.Quantity);
            window.OpenTab(GameVendorPanel.BuyTabId);
            window.OpenTab(GameVendorPanel.ItemsTabId); // UpdateItemsList(0, false): the cells are flushed, the selection kept
            g.Frames(2);
            Assert.Equal(LimitedArrows, window.SelectedShopRow);
            Assert.Equal(retail ? -1 : 175, shop.FindItem(LimitedArrows)!.Quantity);
        }
    }

    [RequiresLocalDatsFact]
    public void Another_object_into_the_pack_does_not_take_the_splits_place_and_a_lost_split_ends_after_its_wait()
    {
        const uint Pickup = 0x8000010B;
        using var g = Enter(extra: [Potions(PackStack, 10, 1_700)]);
        var window = g.Window;
        window.SplitSizeSource = guid => guid == PackStack ? 4u : null;
        Assert.Equal(VendorSellVerdict.Ok, window.AddToSell(PackStack));
        Assert.Contains("container=0x" + Player.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), window.LastSplit!.Summary, StringComparison.Ordinal); // the stack's own container, the main pack (GamePlaceRules.ChooseContainer)
        window.ReplacePendingSplit(Ended(ActionKind.SplitToContainer, ActionOutcomeKind.Confirmed));
        Assert.Equal(VendorSellVerdict.AlreadyListed, window.SellVerdictFor(PackStack)); // the stack being split counts as listed
        Assert.Equal(VendorSellVerdict.AlreadyListed, window.AddToSell(PackStack));
        Assert.Empty(window.SellItems);

        g.Feed(AceM3Writers.PutObjInContainer(Player, g.NextEvent(), Pickup, Player, 7, 0)); // an automation pickup lands first
        var kit = Item(Pickup, "Handy Healing Kit", 0x80, 10);
        g.Create(kit with { Weenie = kit.Weenie with { WeenieClassId = 628 } });
        g.Frames(2);
        Assert.Equal(PackStack, window.PendingSplitStack);
        Assert.Equal(0u, window.PendingSplitNew); // not of the split's class
        Assert.Empty(window.SellItems);

        g.Rig.Run(GameVendorPanel.SplitArrivalSeconds + 1);
        Assert.Equal(0u, window.PendingSplitStack);
        Assert.Equal(GameVendorPanel.SplitLostText, window.Status);
        Assert.Empty(Shown(window.SellRow!));
        Assert.Equal(VendorSellVerdict.Ok, window.SellVerdictFor(PackStack));
    }

    [RequiresLocalDatsFact]
    public void Retails_split_match_takes_only_an_object_that_changed_after_the_send_G6()
    {
        const uint Held = 0x8000010C;
        using var g = Enter(glitches: UiRetailGlitches.VendorWindow, extra: [Potions(PackStack, 10, 1_700), Potions(Held, 4, 680)]);
        var window = g.Window;
        window.SplitSizeSource = guid => guid == PackStack ? 4u : null;
        window.AddToSell(PackStack);
        window.ReplacePendingSplit(new VendorTradeHandle(9_100, ActionKind.SplitToContainer, ActionSource.Ui, "split (test)", 0));
        g.Frames(3);
        Assert.Equal([PackStack], window.SellItems.ToArray()); // the held stack of four is not the split's
        g.Feed(AceM3Writers.PutObjInContainer(Player, g.NextEvent(), NewStack, Player, 9, 0));
        g.Feed(AceM3Writers.SetStackSize(1, PackStack, 6, 1_020));
        g.Create(Potions(NewStack, 4, 680));
        g.Frames(2);
        Assert.Equal([NewStack], window.SellItems.ToArray());
        Assert.Equal(0u, window.PendingSplitStack);
    }

    [RequiresLocalDatsFact]
    public void An_alternate_currency_vendors_texts_follow_the_notes_held()
    {
        AceVendorRow[] rows = [VendorRig.Row(-1, ToolRow, "Armor Layering Tool (Top)", 42724, 0x800, 1, stackSize: 1, maxStack: 100)];
        using var g = Enter(extra: [NotesInPack(3)]);
        var window = g.Window;
        g.Stock(rows: rows, altWcid: NoteWcid, altCount: 3, altPlural: NotePlural);
        g.Frames(3);
        Assert.Equal(VendorRules.AltPurseLine(3, NotePlural), window.BuyPurseText);
        g.Feed(AceM3Writers.SetStackSize(1, Notes, 2, 500_000)); // a note spent elsewhere
        g.Frames(1);
        Assert.Equal(2, window.HeldAlternate);
        Assert.Equal(VendorRules.AltPurseLine(2, NotePlural), window.BuyPurseText);
    }
}

using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// The amounts (retail-gap S11; docs/retail-ui.md section 23.11.1): the buy amount of a stack is the toolbar stack slider's split (ItemHolder::GetObjectSplitSize, 11.6096 0x00587D30; the slider is slice S10's, read through
// SplitSizeSource), the shop's shown stacks (VendorSubUI::SetObjectStackSize 0x004C1110), the quantity overlay (VendorItemsUI::UpdateQuantityOverlay 0x004C18B0) and the items page's texts (VendorItemsUI::UpdateItemsUI 0x004C44D0).
// G4 (the sticky overlay) and G8 (a shop row showing its buy line's amount after a 0062) are fixed unless --retail-vendor-window.
public sealed partial class GameVendorPanel
{
    /// <summary>The line logged once the first time a stack's split is taken with no slider bound (<see cref="SplitSizeSource"/> null: a window the shell's stack split was not given to).</summary>
    public const string SliderUnboundLine = "gmVendorUI: the toolbar's stack slider is not bound to this window: a stack is bought and sold at retail's default split (gmToolbarUI::HandleSelectionChanged 11.6096 0x004C0010)";

    private readonly HashSet<uint> _overlaid = [];
    private bool _adoptLines;
    private bool _selectionChanged;

    /// <summary>
    /// The toolbar stack slider's split for an object while the slider shows it (<c>ItemHolder::GetObjectSplitSize</c>, 11.6096 0x00587D30), or null for retail's default (<see cref="VendorRules.DefaultSplit"/> for a shop row, the
    /// whole stack for a pack item). GamePanels.S11.cs binds it to the shell's stack split (<see cref="GameStackSplit"/>).
    /// </summary>
    public Func<uint, uint?>? SplitSizeSource { get; set; }

    /// <summary>
    /// Makes an object the client's one selected object (<c>ACCWeenieObject::SetSelectedObject</c>, 11.6096 0x0058D110): a click on a shop cell selects its row, as every item list's click does
    /// (<c>UIElement_ItemList::ListenToElementMessage</c> 0x004E59E0), so the toolbar shows the row and its slider. GamePanels.S11.cs sets it; null selects nothing outside the window.
    /// </summary>
    public Action<uint>? SelectObject { get; set; }

    /// <summary>
    /// The toolbar's view of a shop row (<see cref="GameStackSplit.OutsideStackOf"/>): the stack the shop shows (<c>VendorSubUI::SetObjectStackSize</c> 0x004C1110, <see cref="ShownStackOf"/>), the split it starts at
    /// (<c>gmToolbarUI::HandleSelectionChanged</c> 0x004C0010: <see cref="VendorRules.DefaultSplit"/>) and the name, "N plural" above one; null for a row the shown window does not list.
    /// </summary>
    public OutsideStack? ShopStackOf(uint guid)
    {
        if (!Visible || _context?.Session.State.Vendor is not { } stock || stock.Find(guid) is not { } row)
        {
            return null;
        }

        var shown = Math.Max(1u, ShownStackOf(guid));
        return new OutsideStack((int)Math.Min(shown, int.MaxValue), (int)VendorRules.DefaultSplit(row, shown), VendorRules.ItemNameLine(row, shown, RetailPlural));
    }

    /// <summary>
    /// <see cref="ShopStackOf"/>'s shown stack alone, for the toolbar's per-frame check (<see cref="GameStackSplit.OutsideShownOf"/>): null while the window does not show, 0 when the open stock has no such row.
    /// </summary>
    public int? ShopShownOf(uint guid)
    {
        if (!Visible || _context?.Session.State.Vendor is not { } stock)
        {
            return null;
        }

        return stock.Find(guid) is null ? 0 : (int)Math.Min(Math.Max(1u, ShownStackOf(guid)), int.MaxValue);
    }

    /// <summary><c>gmVendorUI::RecvNotice_StackSliderChanged</c> (0x004C50F0): the slider moved, so the items page's name and cost lines are written again.</summary>
    /// <param name="splitSize">The new split.</param>
    /// <param name="maxSplitSize">The slider's maximum.</param>
    public void StackSliderChanged(uint splitSize, uint maxSplitSize)
    {
        _ = splitSize;
        _ = maxSplitSize;
        if (Visible)
        {
            RedrawTexts();
        }
    }

    /// <summary>
    /// What a buy or a sale of <paramref name="guid"/> takes now: <see cref="SplitSizeSource"/>'s split, else retail's default (<see cref="VendorRules.DefaultSplit"/> for a shop row, the whole stack for an item the player carries),
    /// clamped to one and the shown stack.
    /// </summary>
    public uint SplitFor(uint guid)
    {
        var state = _context?.Session.State;
        uint max;
        uint fallback;
        if (state?.Vendor?.Find(guid) is { } row)
        {
            max = Math.Max(1u, ShownStackOf(guid));
            fallback = VendorRules.DefaultSplit(row, max);
        }
        else if (state is not null && state.Objects.TryGet(guid, out var item))
        {
            max = item.StackSizeOr1();
            fallback = max;
        }
        else
        {
            return 1;
        }

        if (SplitSizeSource?.Invoke(guid) is { } split)
        {
            return Math.Clamp(split, 1u, max);
        }

        if (max > 1 && SplitSizeSource is null) // a bound source returns null for an object the slider is not showing
        {
            _context?.Manager.LogOnce("vendor:slider", LogSeverity.Warning, SliderUnboundLine);
        }

        return fallback;
    }

    /// <summary>The stack the shop shows for its row <paramref name="rowGuid"/> (the slider's maximum for it; <see cref="VendorRules.ShownStack"/>); 0 when the open stock has no such row.</summary>
    public uint ShownStackOf(uint rowGuid)
    {
        if (_context?.Session.State.Vendor?.Find(rowGuid) is not { } row)
        {
            return 0;
        }

        var inCart = CartAmount(rowGuid);
        return VendorRules.ShownStack(row, inCart, _adoptLines ? inCart : 0);
    }

    // The split of a buy-list line for retail's G5 (the slider over the line's cell, whose stack is the line's amount).
    private uint LineSplit(uint guid, uint lineAmount)
    {
        if (SplitSizeSource?.Invoke(guid) is { } split)
        {
            return Math.Clamp(split, 1u, Math.Max(1u, lineAmount));
        }

        return _context?.Session.State.Vendor?.Find(guid) is { } row ? Math.Min(lineAmount, VendorRules.DefaultSplit(row, lineAmount)) : lineAmount;
    }

    /// <summary>True when <see cref="UiRetailGlitches.ObjectPlural"/> restores retail's plural ending, here as in every window that names an object (<see cref="RetailObjectName.Plural"/>).</summary>
    private bool RetailPlural => (Manager.Services.RetailGlitches & UiRetailGlitches.ObjectPlural) != 0;

    // A shop cell's picture: the row's icon with the shown stack (the cell's tooltip names it, UiItem.TooltipOf).
    private UiItemIcon ShopIcon(VendorStockEntry entry) => IconOf(entry, (int)ShownStackOf(entry.Guid));

    /// <summary>
    /// The quantity overlay (<c>VendorItemsUI::UpdateQuantityOverlay</c>): the selected cell shows its row's listed amount (<see cref="VendorRules.QuantityOverlay"/>) and every other shop cell none. Retail's G4: a cell once selected
    /// keeps its count until the list is rebuilt.
    /// </summary>
    private void ApplyOverlay()
    {
        if (_shop is null || _context?.Session.State.Vendor is not { } stock)
        {
            return;
        }

        if (Retail && _selectedRow != 0 && _selectionChanged)
        {
            _overlaid.Add(_selectedRow); // only VendorItemsUI::HandleSetSelectedItem (0x004C55A0) writes the overlay, so a rebuild that keeps the selection shows none
        }

        _selectionChanged = false;

        for (var i = 0; i < _shop.CellCount; i++)
        {
            if (_shop.CellAt(i) is not { IsEmpty: false } cell)
            {
                continue;
            }

            var shows = Retail ? _overlaid.Contains(cell.ItemId) : cell.ItemId == _selectedRow;
            cell.SetQuantity(shows && stock.Find(cell.ItemId) is { } row ? VendorRules.QuantityOverlay(row) : -1);
        }
    }

    /// <summary>True when the selected row is a cell of the shop list now: the items page's texts are written and its "buy" and "add" buttons are Normal; otherwise both texts are empty and both buttons are ghosted (<c>VendorItemsUI::UpdateItemsUI</c>, 11.6096 0x004C44D0, state 13).</summary>
    public bool SelectedRowListed => _context?.Session.State.Vendor is { } stock && IsListedNow(stock, _selectedRow);

    // The items page's two lines for the selected row at its split: the name ("N plural" above one) and the cost, in pyreals or the vendor's currency; empty for a row the shop does not list (UpdateItemsUI: retail's G1 row included).
    private (string Name, string Cost) ItemTexts(VendorStock stock, long coins)
    {
        if (!IsListedNow(stock, _selectedRow) || stock.Find(_selectedRow) is not { } entry)
        {
            return (string.Empty, string.Empty);
        }

        var split = ShownStackOf(_selectedRow) > 1 ? SplitFor(_selectedRow) : 1u;
        var price = stock.PriceToBuy(entry, split);
        var name = VendorRules.ItemNameLine(entry, split, RetailPlural, _context?.Manager.Services.MaterialName);
        var cost = stock.AlternateCurrencyWcid != 0 ? VendorRules.AltCostLine(price, CurrencyName(stock), HeldAlternate) : VendorRules.CostLine(price, split, coins);
        return (name, cost);
    }

    // UpdateItemsUI's button states: Normal while the selection is a shop cell, else Ghosted (13). Only a change of ghosting is written, so a redraw leaves a hovered or pressed button as it is.
    private void SetItemButtons(bool listed)
    {
        foreach (var button in (ReadOnlySpan<UiButton?>)[_buyNowButton, _addButton])
        {
            if (button is not null && button.Ghosted == listed)
            {
                button.SetState(listed ? UiStateIds.Normal : UiStateIds.Ghosted);
            }
        }
    }

    // The buy list changed: its page, and the shop (a limited row the list holds all of leaves it: RemoveFromShop 0x004C48D0; a stackable limited row shows what is left).
    private void AfterCartChange(uint guid)
    {
        _ = guid;
        var made = 0;
        FillBuy(ref made);
        _buyList?.UpdateEmptySlots();
        FillShop(ref made);
        _shop?.UpdateEmptySlots();
        RedrawTexts();
        if (_more)
        {
            RegisterFrames();
        }
    }
}

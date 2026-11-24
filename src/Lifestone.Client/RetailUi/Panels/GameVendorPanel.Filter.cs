using Lifestone.Client.RetailUi.Core;
using Lifestone.Data.Ui;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

// The type filter (retail-gap S11; docs/retail-ui.md section 23.11.1): VendorItemsUI::OpenVendor (11.6096 0x004C22C0) rebuilds the menu 0x100000BF with one row per category the stock has (VendorRules.Filters), and
// VendorItemsUI::UpdateItemsList (0x004C2A90) lists the selected category's rows. G1 (the selection after a 0062), G2 (the category kept by index) and G3 (a type no category covers) are fixed unless --retail-vendor-window.
public sealed partial class GameVendorPanel
{
    private readonly List<VendorTypeFilter> _filters = new(18);
    private int _filterIndex = -1;
    private uint _selectedRow;
    private bool _selectedUnlisted;

    /// <summary>True when <see cref="UiRetailGlitches.VendorWindow"/> restores retail's glitches G1 to G10.</summary>
    private bool Retail => (Manager.Services.RetailGlitches & UiRetailGlitches.VendorWindow) != 0;

    /// <summary>The type filter menu's rows, in order (<see cref="VendorRules.FiltersFor"/> of the open stock).</summary>
    public IReadOnlyList<VendorTypeFilter> TypeFilters => _filters;

    /// <summary>The selected category's mask (0: none, and the shop lists nothing, as <c>UpdateItemsList</c> does for mask 0).</summary>
    public uint TypeFilterMask => _filterIndex >= 0 && _filterIndex < _filters.Count ? _filters[_filterIndex].Mask : 0;

    /// <summary>The selected category's label, or empty.</summary>
    public string TypeFilterLabel => _filterIndex >= 0 && _filterIndex < _filters.Count ? _filters[_filterIndex].Label : string.Empty;

    /// <summary>The selected shop row (0: none). With retail's G1 it can be a row the list does not show (one the buy list holds all of); the items page's texts and buttons act only on a listed row (<see cref="SelectedRowListed"/>).</summary>
    public uint SelectedShopRow => _selectedRow;

    /// <summary>What a menu choice does (<c>gmVendorUI::ListenToElementMessage</c> 0x004C62F0, message 7): the category <paramref name="index"/> is selected, the shop lists its rows and selects the first. False for an index out of range.</summary>
    public bool SelectTypeFilter(int index)
    {
        if (_menu?.ListBox is not { } box || index < 0 || index >= _filters.Count || box.GetItem(index) is not { } row)
        {
            return false;
        }

        _menu.SetSelectedItem(row, broadcast: false);
        OnTypeMenuChoice();
        return true;
    }

    /// <summary>
    /// <c>VendorItemsUI::OpenVendor</c> on a 0062: the menu's rows are made again for <paramref name="stock"/>. A fresh vendor starts at the first category; a refresh keeps the category (by its label; G2 fixed) or, retail, the index
    /// clamped. Then <c>UpdateItemsList(.., selectFirst)</c>: retail selects the category's first row (G1); the fix keeps the selected row while the category still lists it.
    /// </summary>
    private void RebuildTypeMenu(VendorStock? stock, bool fresh)
    {
        var label = TypeFilterLabel;
        var index = _filterIndex;
        _filters.Clear();
        _filters.AddRange(VendorRules.FiltersFor(stock, Retail));
        if (_menu?.ListBox is { } box)
        {
            box.Flush();
            for (var i = 0; i < _filters.Count; i++)
            {
                _menu.InsertTextItem(UiStringRef.FromLiteral(_filters[i].Label), i);
            }
        }

        if (fresh || _filters.Count == 0)
        {
            _filterIndex = _filters.Count > 0 ? 0 : -1;
        }
        else if (Retail)
        {
            _filterIndex = Math.Clamp(index, 0, _filters.Count - 1); // G2: the index, clamped
        }
        else
        {
            var kept = _filters.FindIndex(f => f.Label == label);
            _filterIndex = kept >= 0 ? kept : 0;
        }

        ShowMenuSelection();
        if (stock is null)
        {
            return;
        }

        if (fresh || Retail || !IsListedNow(stock, _selectedRow))
        {
            SelectFirstRow(stock); // G1: retail after every 0062; the fix only when the selected row left the category
        }
    }

    private void ShowMenuSelection()
    {
        if (_menu?.ListBox is not { } box)
        {
            return;
        }

        _menu.SetSelectedItem(_filterIndex >= 0 ? box.GetItem(_filterIndex) : null, broadcast: false);
    }

    /// <summary>The player chose a category (or <see cref="SelectTypeFilter"/>): the shop is rebuilt for it and its first row selected; the sticky overlays (G4) and the adopted lines (G8) go with the rebuild.</summary>
    private void OnTypeMenuChoice()
    {
        if (_menu is not null)
        {
            var chosen = _menu.SelectedIndex;
            _filterIndex = chosen >= 0 && chosen < _filters.Count ? chosen : _filterIndex;
        }

        _overlaid.Clear();
        _adoptLines = false;
        if (_context?.Session.State.Vendor is { } stock)
        {
            SelectFirstRow(stock);
        }

        ClearStatus();
        RedrawShop();
    }

    /// <summary>Opening the items tab: <c>UpdateItemsList(0, false)</c>, the list rebuilt and the selection kept.</summary>
    private void RebuildShopKeepingSelection()
    {
        _overlaid.Clear();
        _adoptLines = false;
        RedrawShop();
    }

    private void SelectFirstRow(VendorStock stock)
    {
        var rows = CategoryRows(stock);
        _selectedRow = VendorRules.FirstRow(rows, CartAmount, Retail);
        _selectedUnlisted = _selectedRow != 0 && !IsListedNow(stock, _selectedRow);
        _selectionChanged = true;
    }

    private bool IsListedNow(VendorStock stock, uint guid) =>
        guid != 0 && stock.Find(guid) is { } row && VendorRules.Takes(CurrentFilter, row.ItemType, Retail) && VendorRules.Listed(row, CartAmount(guid));

    private VendorTypeFilter CurrentFilter => _filterIndex >= 0 && _filterIndex < _filters.Count ? _filters[_filterIndex] : default;

    /// <summary>The rows the selected category takes, in the 0062's order (listed or not).</summary>
    private List<VendorStockEntry> CategoryRows(VendorStock stock)
    {
        var rows = new List<VendorStockEntry>(stock.Entries.Length);
        if (_filterIndex < 0)
        {
            return rows;
        }

        var filter = CurrentFilter;
        var retail = Retail;
        foreach (var entry in stock.Entries)
        {
            if (VendorRules.Takes(filter, entry.ItemType, retail))
            {
                rows.Add(entry);
            }
        }

        return rows;
    }

    /// <summary>The rows the shop lists: the category's, less a limited row the buy list holds all of (<c>UpdateItemsList</c>). Retail also skips a row whose object holds contents, which a shop row's description does not say.</summary>
    private IEnumerable<VendorStockEntry> ShopRows(VendorStock stock)
    {
        foreach (var entry in CategoryRows(stock))
        {
            if (VendorRules.Listed(entry, CartAmount(entry.Guid)))
            {
                yield return entry;
            }
        }
    }

    private void RedrawShop()
    {
        var made = 0;
        FillShop(ref made);
        _shop?.UpdateEmptySlots();
        RedrawTexts();
        if (_more)
        {
            RegisterFrames();
        }
    }

    /// <summary>After the shop's cells are filled: the selection follows <see cref="_selectedRow"/> (a row that left the list clears it, as <c>RemoveFromShop</c> does, unless retail's G1 chose an unlisted row), then the overlay.</summary>
    private void AfterShopFill()
    {
        if (_shop is null)
        {
            return;
        }

        if (_selectedRow != 0 && _shop.FindItem(_selectedRow) is null && !_selectedUnlisted && !_more)
        {
            _selectedRow = 0;
        }

        _shop.SelectItem(_selectedRow);
        ApplyOverlay();
    }
}

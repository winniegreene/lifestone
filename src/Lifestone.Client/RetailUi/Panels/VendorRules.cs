using System.Globalization;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>One row of the vendor window's type filter menu: its label and the ItemType mask it takes (<c>VendorItemsUI::AddTypeFilter</c>, 11.6096 0x004C1240, stores the mask in the row's property 0x10000039).</summary>
/// <param name="Label">The row's text.</param>
/// <param name="Mask">The ItemType bits the row takes: a stock row is listed under it when <c>(ItemType &amp; Mask) != 0</c>.</param>
public readonly record struct VendorTypeFilter(string Label, uint Mask);

/// <summary>
/// The vendor window's pure rules for the retail-gap slice S11 (docs/retail-ui.md section 23.11.1): the type filter, the shown stack and the quantity overlay, the split of a buy, the texts of the items page, the alternate
/// currency's texts and the container a split sale goes into. Re-expressed from the 11.4186 decompile of the <c>gmVendorUI</c> family, cited at 11.6096; the panel (<see cref="GameVendorPanel"/>) holds the state.
/// </summary>
public static class VendorRules
{
    /// <summary>The label of the category that takes the types no other covers when the glitch is fixed (G3).</summary>
    public const string MiscellaneousLabel = "Miscellaneous";

    /// <summary>The ItemType bits for which a stack in the vendor's container starts at a split of one (<c>gmToolbarUI::HandleSelectionChanged</c>, 11.6096 0x004C0010): Creature, Food, Misc, Useless, Gem, SpellComponents, PromissoryNote, CraftCookingBase, CraftAlchemyBase, bit 0x1000000, CraftAlchemyIntermediate and CraftFletchingIntermediate.</summary>
    public const uint SingleUnitTypes = 0x0DC41CB0;

    /// <summary>The most an existing buy-list line may hold (<c>VendorItemsUI::AddToBuyList</c>, 11.6096 0x004C49B0).</summary>
    public const int MaxLineAmount = 5000;

    /// <summary>Retail's text for a buy-list line above <see cref="MaxLineAmount"/> (<c>VendorItemsUI::AddToBuyList</c>).</summary>
    public const string TooMuchText = "I can't possibly sell you that much! Please be a little more reasonable.";

    /// <summary>Retail's text when "sell this" names a stack whose split is below its size (<c>gmVendorUI::SellSingleItem</c>, 11.6096 0x004C3730).</summary>
    public const string PartOfStackText = "Cannot sell part of a stack";

    /// <summary>Retail's text when no container takes the split of a stack dropped on the sell list (<c>VendorSellUI::AcceptDragObject</c>, 11.6096 0x004C5AF0).</summary>
    public const string CannotSplitText = "Cannot split the stack to sell it";

    /// <summary>The 18 categories of the type filter menu, in retail's order (<c>VendorItemsUI::OpenVendor</c>, 11.6096 0x004C22C0). There is no "All" row.</summary>
    public static IReadOnlyList<VendorTypeFilter> Filters { get; } =
    [
        new("Armor", 0x2),
        new("Books, Paper", 0x2000),
        new("Clothing", 0x4),
        new("Containers", 0x200),
        new("Food", 0x20),
        new("Gems", 0x800),
        new("Jewelry", 0x8),
        new("Keys, Tools", 0x20004000),
        new(MiscellaneousLabel, 0x490),
        new("Services", 0x100000),
        new("Spell Components", 0x1000),
        new("Trade Notes", 0x40000),
        new("Weapons", 0x101),
        new("Mana Stones", 0x80000),
        new("Magic Items", 0x8000),
        new("Alchemical Items", 0x4800000),
        new("Cooking Items", 0x400000),
        new("Fletching Items", 0x9000000),
    ];

    /// <summary>The union of the categories' masks: a row whose ItemType has none of these bits is in no category (G3).</summary>
    public static uint FilterUnion { get; } = Filters.Aggregate(0u, static (union, f) => union | f.Mask);

    /// <summary>
    /// The categories the menu offers for <paramref name="stock"/>, in retail's order: each one whose mask shares a bit with any row's ItemType (<c>VendorItemsUI::ListContainsType</c>, 11.6096 0x004C1980). With
    /// <paramref name="retail"/> false (the default), "Miscellaneous" also takes a row whose ItemType has none of the categories' bits (type 0 included), and is offered when such a row exists (G3).
    /// </summary>
    public static IReadOnlyList<VendorTypeFilter> FiltersFor(VendorStock? stock, bool retail)
    {
        if (stock is null || stock.Entries.IsDefaultOrEmpty)
        {
            return [];
        }

        var result = new List<VendorTypeFilter>(4);
        foreach (var filter in Filters)
        {
            foreach (var entry in stock.Entries)
            {
                if (Takes(filter, entry.ItemType, retail))
                {
                    result.Add(filter);
                    break;
                }
            }
        }

        return result;
    }

    /// <summary>
    /// True when the category <paramref name="filter"/> lists a row of <paramref name="itemType"/>: <c>(itemType &amp; Mask) != 0</c> (<c>VendorItemsUI::UpdateItemsList</c>, 11.6096 0x004C2A90), or, fixed (G3), a row under
    /// "Miscellaneous" whose type has none of <see cref="FilterUnion"/>'s bits (a row with a covered bit stays in its own categories only).
    /// </summary>
    public static bool Takes(VendorTypeFilter filter, uint itemType, bool retail) =>
        (itemType & filter.Mask) != 0 || (!retail && (itemType & FilterUnion) == 0 && filter.Label == MiscellaneousLabel);

    /// <summary>
    /// True when the shop lists the row: false only for a limited row the buy list holds all of (<c>VendorItemsUI::UpdateItemsList</c>); a listed 0 not in the buy list is listed, as retail lists it (M4 D16 keeps it unbuyable).
    /// </summary>
    public static bool Listed(VendorStockEntry row, uint inCart)
    {
        ArgumentNullException.ThrowIfNull(row);
        return !(inCart > 0 && row.Stack >= 0 && row.Stack - (long)inCart <= 0);
    }

    /// <summary>
    /// The stack the shop shows for the row (<c>VendorSubUI::SetObjectStackSize</c>, 11.6096 0x004C1110, under <c>UpdateItemsList</c>): an unlimited stackable shows its MaxStackSize, a limited stackable the lesser of what is left
    /// after the buy list and its MaxStackSize (0 for a listed 0), anything else its own stack. With <paramref name="adoptedLine"/> above 0 (retail's G8, the buy line's amount written into the shared object after a 0062), a
    /// stackable shows that.
    /// </summary>
    public static uint ShownStack(VendorStockEntry row, uint inCart, uint adoptedLine = 0)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.MaxStackSize <= 1)
        {
            return row.StackSize;
        }

        if (adoptedLine > 0)
        {
            return adoptedLine;
        }

        if (row.IsUnlimited)
        {
            return row.MaxStackSize;
        }

        var left = Math.Max(0L, row.Stack - (long)inCart);
        return (uint)Math.Min(left, row.MaxStackSize);
    }

    /// <summary>The split a shop row starts at (<c>gmToolbarUI::HandleSelectionChanged</c>, 11.6096 0x004C0010, the vendor branch): one for a stack of one or less, one for an ItemType in <see cref="SingleUnitTypes"/>, else the whole shown stack.</summary>
    public static uint DefaultSplit(VendorStockEntry row, uint shown)
    {
        ArgumentNullException.ThrowIfNull(row);
        return shown <= 1 || (row.ItemType & SingleUnitTypes) != 0 ? 1u : shown;
    }

    /// <summary>The count the selected shop cell shows (<c>VendorItemsUI::UpdateQuantityOverlay</c>, 11.6096 0x004C18B0): the row's listed amount, or -1 (hidden) for an unlimited row or a listed 0. Retail draws no unlimited mark.</summary>
    public static int QuantityOverlay(VendorStockEntry row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Stack > 0 ? row.Stack : -1;
    }

    /// <summary>
    /// The items page's name line (<c>VendorItemsUI::UpdateItemsUI</c>, 11.6096 0x004C44D0): the name for a split of one or less, else the split and the plural name, each through <see cref="RetailObjectName"/>
    /// (<paramref name="retailPlural"/>: retail's plural ending, <see cref="RetailObjectName.Plural"/>), so a material goes in front and a hidden admin's "+" goes; <paramref name="materialName"/> null names no material.
    /// </summary>
    public static string ItemNameLine(VendorStockEntry row, uint split, bool retailPlural, Func<uint, string?>? materialName = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        var flags = row.DescriptionFlags;
        return split <= 1
            ? RetailObjectName.Build(row.Name, null, 1, row.MaterialType, flags, RetailNameType.Single, materialName, retailPlural)
            : string.Create(CultureInfo.InvariantCulture, $"{split} {RetailObjectName.Build(row.Name, row.PluralName, (int)split, row.MaterialType, flags, RetailNameType.Plural, materialName, retailPlural)}");
    }

    /// <summary>The items page's cost line in pyreals (<c>UpdateItemsUI</c>): "costs" for a split of one or less and "cost" above, the price and the pyreals carried with commas.</summary>
    public static string CostLine(uint price, uint split, long coins) =>
        string.Create(CultureInfo.InvariantCulture, $"{(split <= 1 ? "costs" : "cost")} {Coins(price)} (you have {Coins(coins)})");

    /// <summary>The items page's cost line of an alternate-currency vendor (<c>UpdateItemsUI</c>): "This item costs %d %s. You have %d %s." with no commas.</summary>
    public static string AltCostLine(uint price, string currency, long held) =>
        string.Create(CultureInfo.InvariantCulture, $"This item costs {price} {currency}. You have {held} {currency}.");

    /// <summary>The buy page's first line of an alternate-currency vendor (<c>VendorBuyUI::UpdateTransactionValue</c>, 11.6096 0x004C3D40): "Buying %d %s worth %d %s.".</summary>
    public static string AltBuyingLine(long units, long total, string currency) =>
        string.Create(CultureInfo.InvariantCulture, $"Buying {units} {(units == 1 ? "item" : "items")} worth {total} {currency}.");

    /// <summary>The buy page's purse line of an alternate-currency vendor (<c>VendorBuyUI::UpdateTotalValue</c>, 11.6096 0x004C3FC0): "You have %d %s.".</summary>
    public static string AltPurseLine(long held, string currency) =>
        string.Create(CultureInfo.InvariantCulture, $"You have {held} {currency}.");

    /// <summary>The notice when a stack is split before it is sold (<c>VendorSellUI::AcceptDragObject</c>): the stack's name, plural for a stack.</summary>
    public static string SplittingText(string name) => "Splitting the " + name + " before selling them";

    /// <summary>True when adding <paramref name="split"/> to a line that holds <paramref name="existingLineAmount"/> is refused (<c>VendorItemsUI::AddToBuyList</c>): only an existing line is tested; a new line takes any split.</summary>
    public static bool LineTooBig(uint existingLineAmount, uint split) => existingLineAmount > 0 && (long)existingLineAmount + split > MaxLineAmount;

    /// <summary>
    /// The row a list rebuild selects first (<c>VendorItemsUI::UpdateItemsList</c> with selectFirst): retail takes the category's first row before it skips one the buy list holds all of, so it can select a row it does not list
    /// (G1); the fix takes the first listed row. 0 when the category lists none.
    /// </summary>
    /// <param name="categoryRows">The rows the category takes, in the 0062's order.</param>
    /// <param name="inCart">How many of a row the buy list holds.</param>
    /// <param name="retail">True for retail's choice.</param>
    public static uint FirstRow(IReadOnlyList<VendorStockEntry> categoryRows, Func<uint, uint> inCart, bool retail)
    {
        ArgumentNullException.ThrowIfNull(categoryRows);
        ArgumentNullException.ThrowIfNull(inCart);
        foreach (var row in categoryRows)
        {
            if (retail || Listed(row, inCart(row.Guid)))
            {
                return row.Guid;
            }
        }

        return 0;
    }

    /// <summary>Pyreals as the window writes them: digits with commas and "p".</summary>
    public static string Coins(long n) => n.ToString("N0", CultureInfo.InvariantCulture) + "p";
}

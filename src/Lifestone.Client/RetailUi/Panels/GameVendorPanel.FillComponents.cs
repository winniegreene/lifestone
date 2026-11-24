using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Magic;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

// The /fillcomps buy list (docs/retail-ui.md section 23.11.2): gmVendorUI::FillComponentList (11.6096 0x004C5130) over the book's desired components, the carried components and the open stock.
public sealed partial class GameVendorPanel : IComponentChatCommands
{
    /// <summary>The line of a fill with no open vendor (type 0x1A).</summary>
    public const string NeedVendorText = "You need an open vendor.";

    /// <summary>The line of a fill that reached its price limit (type 0; retail ends it with a newline, which the chat window's own break replaces).</summary>
    public const string FillAbortedText = "Buying aborted; max price reached.";

    /// <summary>The start of the line that names the components the vendor could not supply in full (<c>gmVendorUI::AddMissingComp</c> 0x004C3A80; type 0).</summary>
    public const string NotEnoughPrefix = "There was not enough: ";

    /// <summary>The lines the last fill wrote, oldest first.</summary>
    public IReadOnlyList<string> LastFillLines { get; private set; } = [];

    /// <summary>
    /// <c>gmVendorUI::FillComponentList</c>: with no open vendor, retail's line alone. Else, for each desired component in the player module's hash order (<see cref="Spellbook.DesiredComponentsInWalkOrder"/>)
    /// of <paramref name="category"/> the player carries fewer of than it wants (<see cref="SpellPageData.CarriedComponentCount"/>), the first stock row of its weenie class (<c>ShopHasItem</c> 0x004C1760)
    /// goes into the buy list for what is missing, less what the list holds of that row already, at most what a limited row has left beside that line; a component the row cannot cover, or no row
    /// sells, is named in the "not enough" line. With a limit, a component whose cost would take the fill past it is not begun, and the abort line is written. The buy tab opens.
    /// With <see cref="UiRetailGlitches.FillComponents"/>, retail's limit: each component is begun while the cost so far is below the limit (so the last one may pass it), and an abort takes out the buy
    /// list's last line (<c>PackableList::RemoveTail</c> 0x004C1B60), whoever added it. With <see cref="UiRetailGlitches.VendorWindow"/>, retail's G10 (docs/retail-ui.md section 23.11.1).
    /// </summary>
    public void FillComponentBuyList(int category, int maxToSpend)
    {
        if (_context is not { } context)
        {
            Manager.LogOnce("vendor:fill-detached", LogSeverity.Error, "gmVendorUI: /fillcomps reached the vendor window before it had a session; nothing was filled (TODO(m4-vendor-window-missing))");
            return;
        }

        var lines = new List<(int Type, string Text)>();
        if (ShownVendor == 0 || context.Session.State.Vendor is not { } stock || stock.Vendor != _shownVendor)
        {
            lines.Add((0x1A, NeedVendorText));
            Write(context, lines);
            return;
        }

        var state = context.Session.State;
        var book = state.Self.Spellbook;
        var retailLimit = (Manager.Services.RetailGlitches & UiRetailGlitches.FillComponents) != 0;
        var missing = new List<string>();
        long total = 0;
        var aborted = false;
        foreach (var desired in book.DesiredComponentsInWalkOrder())
        {
            if (retailLimit && maxToSpend != 0 && total >= maxToSpend)
            {
                aborted = true; // retail tests the limit only before a component: the last one may pass it
                break;
            }

            var (wcid, want) = desired;
            var held = state.CarriedComponentCount(wcid);
            if ((category != IComponentChatCommands.AnyCategory && CategoryOf(wcid) != category) || held >= want)
            {
                continue;
            }

            if (FirstRowOf(stock, wcid) is not { } entry)
            {
                missing.Add(ComponentName(wcid, null));
                continue;
            }

            var inCart = (long)CartAmount(entry.Guid);
            var ask = want - held - inCart; // negative takes back an overfilled line
            long left;
            if (Retail)
            {
                left = !entry.IsUnlimited && entry.Stack < want - held ? entry.Stack : want - held; // G10: ShopHasItem caps at the row's whole stock, before the line is taken off
            }
            else
            {
                left = entry.IsUnlimited ? ask : Math.Max(0, entry.Stack - inCart);
            }

            var shortOf = left < ask;
            if (shortOf)
            {
                ask = left;
            }

            if (!retailLimit && maxToSpend != 0 && total + SignedPrice(stock, entry, Retail ? ask : WouldAdd(entry, ask)) > maxToSpend)
            {
                aborted = true; // this component would pass the limit: it is not begun
                break;
            }

            if (shortOf)
            {
                missing.Add(ComponentName(wcid, entry));
            }

            var added = AddFillLine(entry, ask, lines);
            total += SignedPrice(stock, entry, Retail ? ask : added); // VendorSellPrice of the amount; G10: retail's counts the amount asked, even one the line limit refused
        }

        if (aborted)
        {
            if (retailLimit && _cart.Count > 0)
            {
                var tail = _cart[^1];
                _cart.RemoveAt(_cart.Count - 1);
                AfterCartChange(tail.Guid);
            }

            lines.Add((0, FillAbortedText));
        }

        if (missing.Count > 0)
        {
            lines.Add((0, NotEnoughPrefix + string.Join(", ", missing)));
        }

        Write(context, lines);
        OpenTab(BuyTabId); // m_last_sale = 0 and OpenTab(0x100000BA)
        context.Manager.Services.Log.Info("retailui", $"gmVendorUI: /fillcomps category {category} limit {maxToSpend}: {_cart.Count} buy lines, predicted {total}{(aborted ? ", aborted at the limit" : string.Empty)}{(missing.Count > 0 ? ", not enough of " + missing.Count : string.Empty)}");
    }

    // VendorItemsUI::AddToBuyList (0x004C49B0) with the fill's amount: an existing line takes it (refused above the line limit, with retail's line), a new line goes at the end. It has no stock
    // test: the caller's cap keeps a line within a limited row unless G10 is retail's. A new line of nothing is not made. Returns the change made to the list.
    private long AddFillLine(VendorStockEntry entry, long delta, List<(int Type, string Text)> lines)
    {
        var at = _cart.FindIndex(l => l.Guid == entry.Guid);
        var have = at >= 0 ? (long)_cart[at].Amount : 0;
        if (at >= 0 && VendorRules.LineTooBig((uint)have, (uint)Math.Max(delta, 0)))
        {
            lines.Add((0x1A, VendorRules.TooMuchText));
            return 0;
        }

        var amount = have + delta;
        if (amount <= 0 || delta == 0)
        {
            return 0;
        }

        if (at >= 0)
        {
            _cart[at] = new VendorCartLine(entry.Guid, (uint)amount);
        }
        else
        {
            _cart.Add(new VendorCartLine(entry.Guid, (uint)amount));
        }

        AfterCartChange(entry.Guid);
        return delta;
    }

    // What AddFillLine would add for delta: nothing above the line limit, nothing that leaves no line.
    private long WouldAdd(VendorStockEntry entry, long delta)
    {
        var at = _cart.FindIndex(l => l.Guid == entry.Guid);
        var have = at >= 0 ? (long)_cart[at].Amount : 0;
        if ((at >= 0 && VendorRules.LineTooBig((uint)have, (uint)Math.Max(delta, 0))) || delta == 0 || have + delta <= 0)
        {
            return 0;
        }

        return delta;
    }

    private static long SignedPrice(VendorStock stock, VendorStockEntry entry, long amount) =>
        amount >= 0 ? stock.PriceToBuy(entry, (uint)amount) : -(long)stock.PriceToBuy(entry, (uint)-amount);

    // ComponentTracker::DetermineComponentCategory (11.6096 0x00586D80): the SpellComponentTable's category, 8 for a class the table lacks. The pinned map stands in for the table and lacks the peas the
    // table holds, so a class outside it is filed as the components page files it, loudly.
    private int CategoryOf(uint wcid)
    {
        var category = SpellPageData.CategoryOf(wcid, out _, out var known);
        if (!known)
        {
            Manager.LogOnce($"vendor:fill-category:{wcid}", LogSeverity.Warning, $"TODO(m3-component-category): /fillcomps: the desired component class {wcid} is not in the pinned component map; it is filled as a pea (category 6), where retail reads the SpellComponentTable's category (8 when the table lacks it)");
        }

        return category;
    }

    // ShopHasItem: the first row of the stock (the 0062's order) whose weenie class is wcid.
    private static VendorStockEntry? FirstRowOf(VendorStock stock, uint wcid)
    {
        foreach (var entry in stock.Entries)
        {
            if (entry.WeenieClassId == wcid)
            {
                return entry;
            }
        }

        return null;
    }

    // ComponentTracker::GetCompNameFromWCID (11.6096 0x00586EC0): the SpellComponentTable's name, through the pinned component map; a class the map lacks takes the stock row's name, or none.
    private static string ComponentName(uint wcid, VendorStockEntry? entry) =>
        ComponentWeenies.TryGetByWcid(wcid, out var component) ? component.Name : entry?.Name ?? string.Empty;

    private void Write(UiLoginContext context, List<(int Type, string Text)> lines)
    {
        LastFillLines = [.. lines.Select(static l => l.Text)];
        foreach (var (type, text) in lines)
        {
            context.Notices?.DisplayStringInfo(type, UiStringRef.FromLiteral(text));
            context.Manager.Services.Log.Info("retailui", "gmVendorUI: /fillcomps line: " + text);
        }
    }
}

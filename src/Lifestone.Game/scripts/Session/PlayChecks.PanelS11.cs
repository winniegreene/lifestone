using System.Numerics;
using Lifestone.Client.Navigation;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.World;
using Lifestone.Data.World;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S11 (vendor): The vendor window's missing parts: partial-stack sales, the quantity overlay, the type filter, alternate currencies, the unlimited-stock mark (docs/retail-ui.md section 23.11.1). This file is the slice's
// alone. The first session holds no vendor, so PanelS11ChecksAsync judges the idle window; the vendor rows run in the second session (the replay visit's vendors) from VendorChecksAsync (PlayChecks.Vendor.cs), with Thelnoth's window
// open. Every row judges the session's state and the window's public members, never the stand-in's counters, and every number is read from the model (PriceToBuy, PayoutFor, VendorStock.HeldCurrency).
public sealed partial class PlayChecks
{
    /// <summary>Renald's and Ianto's guids and shop cells in the stand-in (<c>StandInWorld.RenaldGuid</c>, <c>IantoGuid</c>, internal to the client assembly; the world database's).</summary>
    private const uint VendorRenaldGuid = 0x7A9B4021, VendorRenaldCell = 0xA9B40141, VendorIantoGuid = 0x7A9B4076, VendorIantoCell = 0xA9B4012A;

    /// <summary>The weenie classes the rows read: the Potion of Healing, the Leather Bracers and Ianto's currency, the Trade Note (250,000).</summary>
    private const uint VendorPotionWcid = 377, VendorBracersWcid = 36, VendorNoteWcid = 20630;

    /// <summary>The first session: no vendor is open, so the window is hidden and its type menu has no category.</summary>
    private Task PanelS11ChecksAsync(GamePlayScreen shell)
    {
        var window = shell.Root?.GetChildRecursive(GameVendorPanel.WindowId) as GameVendorPanel;
        Check(
            "vendor-window-idle-has-no-categories",
            window is not null && !window.Visible && window.TypeFilters.Count == 0 && window.TypeFilterMask == 0 && window.SelectedShopRow == 0,
            $"window={window is not null} visible={window?.Visible} categories={window?.TypeFilters.Count} mask=0x{window?.TypeFilterMask ?? 0:X} selected=0x{window?.SelectedShopRow ?? 0:X8}");
        return Task.CompletedTask;
    }

    /// <summary>The vendor gap rows (second session, Thelnoth's window open after the M4 rows): the type filter, the split buy, the split sale, the quantity overlay (Renald) and the alternate currency (Ianto); Thelnoth is opened again at the end.</summary>
    private async Task VendorGapChecksAsync(IGameSessionView session, UiElementManager manager, GamePlayScreen shell, GameVendorPanel window)
    {
        _ = shell;
        await VendorTypeFilterCheckAsync(session, manager, window);
        await VendorQuantitySplitCheckAsync(session, manager, shell, window);
        await VendorSplitSellCheckAsync(session, shell, window);
        await VendorQuantityOverlayCheckAsync(session, manager, window);
        await VendorAltCurrencyCheckAsync(session, manager, window);
        await VendorReturnToThelnothAsync(session, window);
    }

    private async Task VendorTypeFilterCheckAsync(IGameSessionView session, UiElementManager manager, GameVendorPanel window)
    {
        const string name = "vendor-type-filter";
        window.OpenTab(GameVendorPanel.ItemsTabId);
        await Frames(2);
        var stock = session.State.Vendor;
        var expected = VendorRules.FiltersFor(stock, retail: false).Select(static f => f.Label).ToArray();
        var labels = window.TypeFilters.Select(static f => f.Label).ToArray();
        var shopRight = stock is not null && ShownRows(window).SequenceEqual(CategoryRows(stock, window));
        var menu = window.TypeMenu;
        var opened = menu is not null && ClickVendorElement(manager, menu);
        await Frames(3);
        var popupOpen = menu?.IsOpen == true;
        if (_framesDirectory is not null && popupOpen)
        {
            HideLightsHud();
            await Frames(4);
            SaveExtraFrame(PanelFramesPlan.VendorTypeFilterFrame); // PLACEHOLDER content: the stand-in's Thelnoth and shop; review only
            RestoreLightsHud();
        }

        var notesIndex = Array.IndexOf(labels, "Trade Notes");
        var notesRow = notesIndex >= 0 ? menu?.GetItem(notesIndex) : null;
        var clicked = notesRow is not null && popupOpen && ClickVendorElement(manager, notesRow);
        await Frames(3);
        var notes = stock?.Entries.Where(static e => (e.ItemType & VendorStock.PromissoryNoteType) != 0).Select(static e => e.Guid).ToArray() ?? [];
        var first = notes.Length > 0 ? stock!.Find(notes[0]) : null;
        var coins = session.State.Self.Qualities.CoinValue;
        var costRight = first is not null && window.ItemCostText == VendorRules.CostLine(stock!.PriceToBuy(first, 1), 1, coins);
        Check(
            name,
            stock is not null && labels.SequenceEqual(expected) && shopRight && opened && popupOpen && clicked && window.TypeFilterLabel == "Trade Notes" && ShownRows(window).SequenceEqual(notes) && notes.Length == 2
                && window.SelectedShopRow == notes[0] && costRight,
            $"menu=[{string.Join(", ", labels)}] expected=[{string.Join(", ", expected)}] shop_right={shopRight} opened={opened} popup={popupOpen} clicked={clicked} category='{window.TypeFilterLabel}' shown=[{string.Join(", ", ShownRows(window).Select(static g => $"0x{g:X8}"))}] selected=0x{window.SelectedShopRow:X8} cost='{window.ItemCostText}'");
        var misc = Array.IndexOf(labels, VendorRules.MiscellaneousLabel);
        window.SelectTypeFilter(Math.Max(0, misc));
        await Frames(2);
    }

    private async Task VendorQuantitySplitCheckAsync(IGameSessionView session, UiElementManager manager, GamePlayScreen shell, GameVendorPanel window)
    {
        const string name = "vendor-quantity-split";
        var stock = session.State.Vendor;
        var row = stock?.Entries.FirstOrDefault(static e => e.WeenieClassId == VendorPotionWcid);
        var cell = row is null ? null : window.ShopRow?.FindItem(row.Guid);
        var clicked = cell is not null && ClickVendorElement(manager, cell);
        await Frames(2);
        var split = shell.SelectionUi?.Split;
        if (stock is null || row is null || !clicked || split is null)
        {
            Check(name, false, $"setup: stock={stock is not null} potion_row={row is not null} clicked={clicked} stack_split={split is not null}");
            return;
        }

        var coins = session.State.Self.Qualities.CoinValue;
        var oneName = window.ItemNameText;
        var oneCost = window.ItemCostText;
        var onSlider = split.Item == row.Guid && split.MaxSplitSize == (int)window.ShownStackOf(row.Guid); // the click selected the row: the toolbar's slider shows it at the shop's stack
        split.SetAmount(5); // the box's focus loss: CM_UI::SendNotice_StackSliderChanged reaches the window
        await Frames(1);
        var fiveName = window.ItemNameText;
        var fiveCost = window.ItemCostText;
        var added = window.AddToCart(row.Guid);
        window.OpenTab(GameVendorPanel.BuyTabId);
        await Frames(2);
        var buyCells = window.BuyRow?.Items.OfType<UiItem>().Where(static c => !c.IsEmpty).ToArray() ?? [];
        Check(
            name,
            onSlider && oneName == VendorRules.ItemNameLine(row, 1, retailPlural: false, manager.Services.MaterialName) && oneCost == VendorRules.CostLine(stock.PriceToBuy(row, 1), 1, coins) && fiveName == VendorRules.ItemNameLine(row, 5, retailPlural: false, manager.Services.MaterialName)
                && fiveCost == VendorRules.CostLine(stock.PriceToBuy(row, 5), 5, coins) && added && window.CartAmount(row.Guid) == 5 && buyCells.Length == 1 && buyCells[0].Quantity == 5,
            $"on_slider={onSlider} (0x{split.Item:X8} of {split.MaxSplitSize}) one='{oneName}' / '{oneCost}' five='{fiveName}' / '{fiveCost}' added={added} line={window.CartAmount(row.Guid)} buy_cells={buyCells.Length} quantity={(buyCells.Length > 0 ? buyCells[0].Quantity : -1)}");
        window.ClearCart();
        window.OpenTab(GameVendorPanel.ItemsTabId);
        await Frames(2);
    }

    private async Task VendorSplitSellCheckAsync(IGameSessionView session, GamePlayScreen shell, GameVendorPanel window)
    {
        const string name = "vendor-split-sell";
        var state = session.State;
        var stack = state.Self.Inventory.Pack.Select(e => state.Objects.TryGet(e.Guid, out var o) ? o : null).FirstOrDefault(static o => o is not null && o.Weenie.WeenieClassId == VendorPotionWcid && o.StackSizeOr1() >= 2);
        if (stack is null || state.Vendor is not { } stock || shell.SelectionUi is not { Split: { } slider, SelectRequester: { } select })
        {
            Check(name, false, $"setup: the replay player holds no Potion of Healing stack of 2 or more in the main pack (the heal and hotbar rows use some), no vendor is open, or the shell has no stack split");
            return;
        }

        var before = stack.StackSizeOr1();
        select(stack.Guid); // the selected stack's split is what a sale takes (ItemHolder::GetObjectSplitSize)
        await Frames(1);
        slider.SetAmount(1);
        var verdict = window.AddToSell(stack.Guid);
        var split = window.LastSplit;
        var settled = split is not null && await WaitFor(() => window.PendingSplitStack == 0, 10.0); // the new stack's F745 comes after the split's Confirmed (the 0022): wait on the state
        var made = window.SellItems.Select(g => state.Objects.TryGet(g, out var o) ? o : null).FirstOrDefault(o => o is not null && o.Guid != stack.Guid && o.Weenie.WeenieClassId == VendorPotionWcid);
        var rest = state.Objects.TryGet(stack.Guid, out var original) ? original.StackSizeOr1() : 0;
        var marked = made is not null && window.SellRow?.FindItem(made.Guid) is { SellMarkShown: true };
        if (_framesDirectory is not null && settled)
        {
            HideLightsHud();
            await Frames(4);
            SaveExtraFrame(PanelFramesPlan.VendorSplitSellFrame); // PLACEHOLDER content: the stand-in's Thelnoth and shop; review only
            RestoreLightsHud();
        }

        var payout = made is null ? 0 : stock.PayoutFor(made);
        var coinsBefore = state.Self.Qualities.CoinValue;
        var sale = settled && made is not null ? window.SellAll() : null;
        var saleDone = sale is not null && await WaitFor(() => sale.IsCompleted, 20.0);
        var coinsAfter = await WaitFor(() => state.Self.Qualities.CoinValue != coinsBefore, 5.0) ? state.Self.Qualities.CoinValue : coinsBefore;
        Check(
            name,
            verdict == VendorSellVerdict.Ok && split is { Kind: ActionKind.SplitToContainer, Source: ActionSource.Ui } && split.Outcome?.Kind == ActionOutcomeKind.Confirmed && settled && made is not null && made.StackSizeOr1() == 1
                && rest == before - 1 && !window.SellItems.Contains(stack.Guid) && marked && saleDone && sale!.Outcome?.Kind == ActionOutcomeKind.Confirmed && coinsAfter - coinsBefore == payout,
            $"stack=0x{stack.Guid:X8} {before} -> {rest} verdict={verdict} split={split?.Outcome?.Kind.ToString() ?? "none"} ({split?.Outcome?.Detail}) settled={settled} new=0x{made?.Guid ?? 0:X8} size={made?.StackSizeOr1()} marked={marked} sale={sale?.Outcome?.Kind.ToString() ?? "none"} coins {coinsBefore} -> {coinsAfter} (predicted +{payout})");
    }

    private async Task VendorQuantityOverlayCheckAsync(IGameSessionView session, UiElementManager manager, GameVendorPanel window)
    {
        const string name = "vendor-quantity-overlay";
        var state = session.State;
        var opened = await PlaceAndOpenVendorAsync(session, window, "Renald's shop", VendorRenaldCell, new Vector3(139.234f, 16.83f, 94.005f), VendorRenaldGuid);
        var bracers = state.Self.Inventory.Pack.Select(e => state.Objects.TryGet(e.Guid, out var o) ? o : null).FirstOrDefault(static o => o is not null && o.Weenie.WeenieClassId == VendorBracersWcid);
        if (!opened || bracers is null)
        {
            Check(name, false, $"setup: renald_open={opened} bracers={bracers is not null}");
            return;
        }

        var revision = state.Vendor?.Revision ?? 0;
        var listed = window.AddToSell(bracers.Guid);
        var sale = window.SellAll();
        var sold = sale is not null && await WaitFor(() => sale.IsCompleted, 20.0) && sale.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        var refreshed = await WaitFor(() => state.Vendor is { } s && s.Revision > revision && s.Find(bracers.Guid) is { Stack: 1 }, 10.0); // the vendor resells the unique item: a row of stock 1
        var armor = window.TypeFilters.Select(static f => f.Label).ToList().IndexOf("Armor");
        window.SelectTypeFilter(Math.Max(0, armor));
        window.OpenTab(GameVendorPanel.ItemsTabId);
        await Frames(3);
        var cell = window.ShopRow?.FindItem(bracers.Guid);
        var clicked = cell is not null && ClickVendorElement(manager, cell);
        await Frames(2);
        var shown = cell?.Quantity ?? -2;
        if (_framesDirectory is not null && shown == 1)
        {
            HideLightsHud();
            await Frames(4);
            SaveExtraFrame(PanelFramesPlan.VendorQuantityFrame); // PLACEHOLDER content: the stand-in's Renald and shop; review only
            RestoreLightsHud();
        }

        var unlimited = state.Vendor?.Entries.FirstOrDefault(e => e.IsUnlimited && (e.ItemType & window.TypeFilterMask) != 0);
        var other = unlimited is null ? null : window.ShopRow?.FindItem(unlimited.Guid);
        var clickedOther = other is not null && ClickVendorElement(manager, other);
        await Frames(2);
        Check(
            name,
            listed == VendorSellVerdict.Ok && sold && refreshed && window.TypeFilterLabel == "Armor" && clicked && shown == 1 && clickedOther && other!.Quantity == -1 && cell!.Quantity == -1,
            $"listed={listed} sold={sold} ({sale?.Outcome?.Detail}) refreshed={refreshed} category='{window.TypeFilterLabel}' clicked={clicked} bracers_quantity={shown} unlimited='{unlimited?.Name}' clicked_other={clickedOther} other_quantity={other?.Quantity} bracers_after={cell?.Quantity}");
    }

    private async Task VendorAltCurrencyCheckAsync(IGameSessionView session, UiElementManager manager, GameVendorPanel window)
    {
        const string name = "vendor-alt-currency";
        var state = session.State;
        var opened = await PlaceAndOpenVendorAsync(session, window, "Ianto's shop", VendorIantoCell, new Vector3(60.03f, 139.4f, 66.005f), VendorIantoGuid);
        if (!opened || state.Vendor is not { AlternateCurrencyWcid: not 0 } stock)
        {
            Check(name, false, $"setup: ianto_open={opened} currency={state.Vendor?.AlternateCurrencyWcid}");
            return;
        }

        var plural = stock.AlternateCurrencyPluralName;
        var held = VendorStock.HeldCurrency(state, VendorNoteWcid);
        var first = stock.Find(window.SelectedShopRow);
        var price = first is null ? 0u : stock.PriceToBuy(first, 1);
        var costRight = first is not null && window.ItemCostText == VendorRules.AltCostLine(price, plural, held);
        var purseRight = window.BuyPurseText == VendorRules.AltPurseLine(held, plural);
        var menuRight = window.TypeFilters.Select(static f => f.Label).SequenceEqual(["Gems"]);
        var button = window.GetChildRecursive(GameVendorPanel.BuyNowButtonId);
        var clicked = button is not null && ClickVendorElement(manager, button);
        var buy = window.LastBuy;
        var bought = clicked && buy is not null && await WaitFor(() => buy.IsCompleted, 20.0) && buy.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        var spent = await WaitFor(() => VendorStock.HeldCurrency(state, VendorNoteWcid) == held - price, 5.0);
        var follows = await WaitFor(() => window.ItemCostText == VendorRules.AltCostLine(price, plural, held - price), 5.0);
        var tool = first is not null && state.Self.Inventory.Pack.Any(e => state.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == first.WeenieClassId);
        if (_framesDirectory is not null && follows)
        {
            HideLightsHud();
            await Frames(4);
            SaveExtraFrame(PanelFramesPlan.VendorAltCurrencyFrame); // PLACEHOLDER content: the stand-in's Ianto, shop and purse; review only
            RestoreLightsHud();
        }

        var dear = state.Vendor?.Entries.FirstOrDefault(e => state.Vendor.PriceToBuy(e, 1) > VendorStock.HeldCurrency(state, VendorNoteWcid));
        var buys = window.Buys;
        var refused = dear is not null && window.BuyNow(dear.Guid) is null && window.Status == GameVendorPanel.NotEnoughMoneyText && window.Buys == buys;
        var kit = state.Self.Inventory.Pack.Select(e => state.Objects.TryGet(e.Guid, out var o) ? o : null).FirstOrDefault(static o => o is not null && o.Weenie.WeenieClassId == VendorKitWcid);
        var kitVerdict = kit is null ? VendorSellVerdict.NotCarried : window.AddToSell(kit.Guid);
        Check(
            name,
            menuRight && costRight && purseRight && bought && buy!.Source == ActionSource.Ui && spent && follows && tool && refused && kitVerdict == VendorSellVerdict.WrongType && window.Status == "That item cannot be sold here",
            $"menu=[{string.Join(", ", window.TypeFilters.Select(static f => f.Label))}] held={held} price={price} cost_right={costRight} purse='{window.BuyPurseText}' bought={bought} ({buy?.Outcome?.Detail}) spent={spent} follows={follows} ('{window.ItemCostText}') tool={tool} dear='{dear?.Name}' refused={refused} kit={kitVerdict} ('{window.Status}')");
    }

    // Puts the player at a vendor's shop (the M4 row's place pattern, TODO(m4-vendor-approach): the walk through the door is not built) and opens him; true when his window shows his stock.
    private async Task<bool> PlaceAndOpenVendorAsync(IGameSessionView session, GameVendorPanel window, string label, uint cell, Vector3 at, uint vendor)
    {
        var destination = new TeleportDestination(label, [], new WorldLocation(label, new CellPosition(cell, at), HasHeight: true, HeadingDegrees: 0), "play-check retail-gap S11 (TODO(m4-vendor-approach): a stand-in convenience)");
        var place = session.Tools.Place(destination, ActionSource.Host);
        var arrived = await WaitFor(() => place.IsCompleted && session.State.Self.Position is { } p && p.CellId == cell, 30.0);
        await WaitFor(() => _mode.Flow.Stage == PlayStage.InWorld, 30.0);
        // The cell and InWorld are both reached while portal space still plays, and the vendor frames that follow must show the shop. The frames' view only: the rows do not judge it.
        var tunnelGone = await NamedWaitAsync($"the-portal-tunnel-ends-before-the-vendor-opens ({label})", () => _portal is { Director.Machine.TunnelVisible: false }, 25.0);
        // The arrival's camera zoom follows the tunnel for a second; the machine is Off once it ends. (Offline the LoginComplete it sends is refused, so the player's travel stays TeleportArrived.)
        var present = tunnelGone && await NamedWaitAsync($"the-arrival-ends-before-the-vendor-opens ({label})", () => _portal is { Director.Machine.State: Lifestone.Client.PortalSpace.TeleportAnimState.Off }, 10.0);
        if (!present && _framesDirectory is not null)
        {
            FrameFailed($"{label}: portal space or the arrival still showed (tunnel_gone={tunnelGone}), so the vendor frames taken there would show it");
        }

        var here = await WaitFor(() => session.State.Objects.TryGet(vendor, out _), 10.0);
        var open = session.Actions.OpenVendor(vendor, ActionSource.Host);
        var confirmed = await WaitFor(() => open.IsCompleted, 20.0) && open.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        return arrived && here && confirmed && await WaitFor(() => window.Drawn && window.ShownVendor == vendor, 15.0);
    }

    // The later rows examine Thelnoth: he is opened again at the M4 row's spot.
    private async Task VendorReturnToThelnothAsync(IGameSessionView session, GameVendorPanel window)
    {
        var back = await PlaceAndOpenVendorAsync(session, window, "Thelnoth's shop", VendorThelnothCell, new Vector3(30.02f, 157.9f, 66.005f), VendorThelnothGuid);
        if (!back)
        {
            Log.Warn(LogCategory, "play-check retail-gap S11: Thelnoth could not be opened again after the vendor gap rows; the close that follows acts on what is open");
        }
    }

    private static uint[] ShownRows(GameVendorPanel window) =>
        window.ShopRow is { } list ? [.. Enumerable.Range(0, list.CellCount).Select(list.CellAt).Where(static c => c is { IsEmpty: false }).Select(static c => c!.ItemId)] : [];

    private static uint[] CategoryRows(VendorStock stock, GameVendorPanel window)
    {
        var filter = new VendorTypeFilter(window.TypeFilterLabel, window.TypeFilterMask);
        return [.. stock.Entries.Where(e => VendorRules.Takes(filter, e.ItemType, retail: false)).Select(static e => e.Guid)];
    }
}

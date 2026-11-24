using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Toolbar;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S14 (trade): The secure trade window (gmSecureTradeUI 0x10000012). This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
// Every row judges the session's trade model and the drawn window, never the stand-in's counters. The partner is the stand-in trader, a person the stand-in creates itself (no Place; the vendors' D23 pattern).
public sealed partial class PlayChecks
{
    /// <summary>
    /// The secure trade window on the stand-in (docs/retail-ui.md section 23.21): the trader's request opens it; a pack item dragged onto the player's list is offered; the trader's offer shows on the other side; the
    /// trader's accept lights and a new offer clears it (the review frame); both accepts complete the trade; Clear All resets; the close button ends it; a use of the trader asks for a trade; IgnoreTradeRequests blocks the
    /// trader's request; the trader walking away closes it by range.
    /// </summary>
    private async Task PanelS14ChecksAsync(GamePlayScreen shell)
    {
        const string openName = "trade-window-opens-on-the-traders-request";
        const string dragName = "trade-a-pack-item-dragged-onto-the-self-list-is-offered";
        const string offerName = "trade-the-partner-s-offer-shows-on-the-other-side";
        const string lightName = "trade-the-partner-s-accept-lights-and-a-new-offer-clears-it";
        const string completeName = "trade-accepted-by-both-completes";
        const string clearName = "trade-clear-all-resets-both-lists";
        const string closeName = "trade-the-close-button-closes-the-negotiations";
        const string useName = "trade-use-on-a-player-opens-negotiations";
        const string ignoreName = "trade-ignore-trade-requests-blocks-the-request";
        const string rangeName = "trade-the-partner-walking-away-closes-it";
        string[] all = [openName, dragName, offerName, lightName, completeName, clearName, closeName, useName, ignoreName, rangeName];
        var session = _host.Session;
        var window = shell.Root?.GetChildRecursive(GameSecureTradePanel.WindowId) as GameSecureTradePanel;
        var page = shell.PanelControllers?.ControllersOf(GameInventoryPage.Panel).OfType<GameInventoryPage>().FirstOrDefault();
        if (_host.StandIn is not { } server || session is null || window is null || page is null || _ui?.Manager is not { } manager)
        {
            foreach (var name in all)
            {
                Check(name, false, $"setup: stand_in={_host.StandIn is not null} session={session is not null} window={window is not null} inventory_page={page is not null}");
            }

            return;
        }

        var trade = session.State.Trade;
        var objects = session.State.Objects;
        var chat = session.State.Chat;

        // --- the trader arrives and asks ---
        var arrived = server.TraderArrives() && await WaitFor(() => objects.Contains(StandInServer.TraderGuid) && objects.Contains(StandInServer.TraderKitGuid), 10.0);
        server.TraderRequestsTrade();
        var opened = await WaitFor(() => trade.IsOpen && window.Visible, 10.0);
        var traderName = objects.TryGet(StandInServer.TraderGuid, out var trader) ? trader.Name : string.Empty;
        Check(
            openName,
            arrived && opened && trade.Partner == StandInServer.TraderGuid && window.Parent?.Visible == true && window.PartnerNameText == traderName && window.LightState == UiStateIds.Ghosted && window.ButtonState == UiStateIds.Ghosted,
            $"arrived={arrived} open={trade.IsOpen} shown={window.Visible} floaty={window.Parent?.Visible} partner=0x{trade.Partner:X8} name='{window.PartnerNameText}' want='{traderName}' light={window.LightState} button={window.ButtonState}");
        if (!opened)
        {
            foreach (var name in all.Skip(1))
            {
                Check(name, false, "the trade did not open");
            }

            server.TraderLeaves();
            return;
        }

        // --- a wand dragged from the pack onto the player's list ---
        var floaty = window.Parent!;
        var floatyAt = (floaty.Box.X0, floaty.Box.Y0);
        var (wand, wandWhy) = await SpawnTradeItem(session);
        var opened7 = await OpenPanelAsync(shell, GameInventoryPage.Panel, 14);
        floaty.MoveTo(95, 20); // the environment floaty (0,400) overlaps the inventory page's lower rows (docs/retail-ui.md 23.11): moved up for the drag, put back after
        await Frames(2);
        // ACE grants an item at the front of the pack (placement 0; StandInWorld.Tools cites the ACE functions), so its cell is in view at the list's first row; the scroll is a guard that names why when it is not.
        var (cell, cellWhy) = wand == 0 ? (null, "no wand") : await ScrollPackToAsync(manager, page.PackList, () => page.PackList.FindItem(wand));
        if (cell is not null && window.SelfRow is { } selfList)
        {
            DragTradeCell(manager, cell, selfList);
        }

        var offer = window.LastAction;
        var offered = offer is { Kind: ActionKind.AddToTrade, Source: ActionSource.Ui } && await WaitFor(() => offer.IsCompleted, 10.0) && offer.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        await Frames(16);
        var mark = page.PackList.FindItem(wand)?.TradeMarkShown == true;
        var packCount = session.State.Self.Inventory.Pack.Count;
        var notBack = await ScrollPackBackAsync(manager, page.PackList, "s14");
        Check(
            dragName,
            opened7 && cell is not null && offered && trade.Mine.SequenceEqual([wand]) && Shown(window.SelfRow).SequenceEqual([wand]) && window.SelfTotalText.Contains('1', StringComparison.Ordinal) && mark,
            $"wand=0x{wand:X8}{wandWhy} page={opened7} pack={packCount} cell={cell is not null} ({cellWhy}) action={offer?.Kind}/{offer?.Source} outcome={offer?.Outcome?.Kind} mine=[{string.Join(",", trade.Mine.Select(static g => g.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)))}] total='{window.SelfTotalText}' mark={mark}"
                + (notBack is null ? string.Empty : $" (the pack list did not scroll back to its first row: {notBack})"));

        // --- the trader's offer ---
        server.TraderOffers();
        var theirs = await WaitFor(() => trade.Theirs.Contains(StandInServer.TraderKitGuid), 10.0);
        await Frames(2);
        Check(
            offerName,
            theirs && Shown(window.OtherRow).SequenceEqual([StandInServer.TraderKitGuid]) && window.OtherTotalText.Contains('1', StringComparison.Ordinal) && window.ButtonState == UiStateIds.Normal,
            $"theirs={theirs} shown={Shown(window.OtherRow).Count()} total='{window.OtherTotalText}' button={window.ButtonState}");

        // --- the trader accepts; a second item offered clears it (the review frame) ---
        server.TraderAccepts();
        var lit = await WaitFor(() => trade.PartnerAccepted, 10.0);
        await Frames(2);
        var litLight = window.LightState;
        var (second, secondWhy) = await SpawnTradeItem(session);
        await Frames(4);
        var secondOffered = window.OfferDrop(second) && window.LastAction is { } add2 && await WaitFor(() => add2.IsCompleted, 10.0) && add2.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        await Frames(2);
        Check(
            lightName,
            lit && litLight == UiStateIds.Highlight && secondOffered && !trade.PartnerAccepted && !trade.IAccepted && window.LightState == UiStateIds.Ghosted && window.ButtonState == UiStateIds.Normal,
            $"lit={lit} light_then={litLight} second=0x{second:X8}{secondWhy} offered={secondOffered} partner_accepted={trade.PartnerAccepted} light={window.LightState} button={window.ButtonState}");
        if (_framesDirectory is not null)
        {
            HideLightsHud();
            await Frames(4);
            SaveExtraFrame(PanelFramesPlan.TradeWindowFrame); // review only; placeholder content: the stand-in trader and its kit
            RestoreLightsHud();
        }

        // --- both accept: the kit arrives, the offered items go ---
        var tradeButton = window.GetChildRecursive(GameSecureTradePanel.TradeButtonId);
        var completedBefore = chat.Total;
        var pressed = tradeButton is not null && ClickVendorElement(manager, tradeButton);
        await Frames(1);
        var accept = window.LastAction;
        var accepted = accept is { Kind: ActionKind.AcceptTrade, Source: ActionSource.Ui } && await WaitFor(() => accept.IsCompleted, 10.0) && accept.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        var highlight = window.ButtonState == UiStateIds.Highlight || trade.Resets > 0;
        server.TraderAccepts();
        var received = await WaitFor(() => session.State.Self.Inventory.Contains(StandInServer.TraderKitGuid), 10.0);
        var gone = wand != 0 && second != 0 && await WaitFor(() => !objects.Contains(wand) && !objects.Contains(second), 10.0); // the offered items existed, and went
        await Frames(16);
        var completeLine = ChatSince(session, completedBefore).Any(static l => l.Kind == ChatKind.WeenieError && l.ChatType == TradeState.TradeCompleteError);
        var marksClear = session.State.TradeStates.Count == 0;
        Check(
            completeName,
            pressed && accepted && highlight && received && gone && completeLine && trade.Mine.Count == 0 && trade.Theirs.Count == 0 && marksClear && window.Visible,
            $"pressed={pressed} accept={accept?.Kind}/{accept?.Outcome?.Kind} highlight={highlight} kit_received={received} offered=0x{wand:X8}{wandWhy},0x{second:X8}{secondWhy} offered_gone={gone} trade_complete_line={completeLine} lists={trade.Mine.Count}/{trade.Theirs.Count} marks_clear={marksClear} shown={window.Visible}");

        // --- Clear All ---
        var (third, thirdWhy) = await SpawnTradeItem(session);
        await Frames(4);
        var thirdOffered = window.OfferDrop(third) && window.LastAction is { } add3 && await WaitFor(() => add3.IsCompleted, 10.0);
        var clearButton = window.GetChildRecursive(GameSecureTradePanel.ClearAllId);
        var cleared = clearButton is not null && ClickVendorElement(manager, clearButton);
        await Frames(1);
        var reset = window.LastAction;
        var resetDone = reset is { Kind: ActionKind.ResetTrade, Source: ActionSource.Ui } && await WaitFor(() => reset.IsCompleted, 10.0) && reset.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        await Frames(2);
        Check(
            clearName,
            thirdOffered && cleared && resetDone && trade.Mine.Count == 0 && !session.State.TradeStates.IsTrading(third) && Shown(window.SelfRow).Count() == 0,
            $"third=0x{third:X8}{thirdWhy} offered={thirdOffered} pressed={cleared} reset={reset?.Kind}/{reset?.Outcome?.Kind} mine={trade.Mine.Count} mark={session.State.TradeStates.Get(third)}");

        // --- the close button ---
        var closeBefore = chat.Total;
        var closeButton = window.GetChildRecursive(GameSecureTradePanel.CloseButtonId);
        var closed = closeButton is not null && ClickVendorElement(manager, closeButton);
        await Frames(1);
        var close = window.LastAction;
        var closeDone = close is { Kind: ActionKind.CloseTrade, Source: ActionSource.Ui } && await WaitFor(() => close.IsCompleted, 10.0) && close.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        await Frames(2);
        var cancelledLine = ChatSince(session, closeBefore).Any(static l => l.Text == TradeState.CancelledLine);
        Check(
            closeName,
            closed && closeDone && !trade.IsOpen && !window.Visible && cancelledLine,
            $"pressed={closed} close={close?.Kind}/{close?.Outcome?.Kind} open={trade.IsOpen} shown={window.Visible} cancelled_line={cancelledLine}");
        floaty.MoveTo(floatyAt.X0, floatyAt.Y0);
        await ClosePanelAsync(shell, GameInventoryPage.Panel);

        // --- the toolbar's Use on the selected trader: ItemHolder::UseObject, whose DetermineUseResult (11.6096 0x00589290) answers 5 for another player, and the trade window's request ---
        var previous = _mode.Selection.Selected;
        _mode.Selection.Select(StandInServer.TraderGuid);
        await Frames(2);
        var useButton = shell.Root?.GetChildRecursive(GameToolbar.UseButtonId);
        var used = useButton is not null && ClickVendorElement(manager, useButton);
        await Frames(1);
        var ask = window.LastAction;
        var useResult = manager.ItemUse is GameItemUse itemUse ? itemUse.LastUseResult : -1;
        var asked = ask is { Kind: ActionKind.OpenTrade, Source: ActionSource.Ui } && await WaitFor(() => ask.IsCompleted, 10.0) && ask.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        var shownAfterUse = await WaitFor(() => window.Visible, 5.0);
        Check(useName, used && useResult == 5 && asked && trade.IsOpen && shownAfterUse, $"pressed={used} use_result={useResult} action={ask?.Kind}/{ask?.Source} outcome={ask?.Outcome?.Kind} ({ask?.Outcome?.Detail}) open={trade.IsOpen} shown={window.Visible}");
        _mode.Selection.Select(previous);
        if (trade.IsOpen)
        {
            window.Close();
            await WaitFor(() => !trade.IsOpen, 10.0);
        }

        // --- IgnoreTradeRequests (word 1 bit 0x20000): the trader's request never reaches the player ---
        var q = session.State.Self.Qualities;
        var words = (q.CharacterOptions1, q.CharacterOptions2);
        var set = session.Actions.SetCharacterOptions(words.CharacterOptions1 | TradeState.IgnoreTradeRequestsOption, words.CharacterOptions2, ActionSource.Host);
        var setDone = await WaitFor(() => set.IsCompleted, 10.0) && (q.CharacterOptions1 & TradeState.IgnoreTradeRequestsOption) != 0;
        server.TraderRequestsTrade();
        await WaitFor(static () => false, 2.0);
        var blocked = !trade.IsOpen && !window.Visible;
        var restore = session.Actions.SetCharacterOptions(words.CharacterOptions1, words.CharacterOptions2, ActionSource.Host);
        await WaitFor(() => restore.IsCompleted, 10.0);
        Check(ignoreName, setDone && blocked, $"option_set={setDone} open={trade.IsOpen} shown={window.Visible} restored={restore.IsCompleted}");

        // --- the trader walks 10 m away: the range watch closes the trade ---
        server.TraderRequestsTrade();
        var reopened = await WaitFor(() => trade.IsOpen && window.Visible, 10.0);
        var rangeBefore = window.RangeCloses;
        server.TraderWalksAway(10f);
        var rangeClosed = await WaitFor(() => window.RangeCloses > rangeBefore, 3.0);
        var hidden = await WaitFor(() => !window.Visible && !trade.IsOpen, 5.0);
        var bodies = session.BodyDistance(StandInServer.TraderGuid) is not null || !objects.Contains(StandInServer.TraderGuid);
        Check(
            rangeName,
            reopened && (bodies ? rangeClosed && hidden && window.LastAction is { Kind: ActionKind.CloseTrade, Source: ActionSource.Ui } : false),
            bodies
                ? $"reopened={reopened} range_closes={window.RangeCloses - rangeBefore} hidden={hidden}"
                : "n/a: no bodies (the shot check has no Setup sizes; TODO(trade-range-no-body)): not a pass");
        if (trade.IsOpen)
        {
            window.Close();
            await WaitFor(() => !trade.IsOpen, 10.0);
        }

        server.TraderLeaves();
        await WaitFor(() => !objects.Contains(StandInServer.TraderGuid), 5.0);
    }

    /// <summary>
    /// A placeholder wand the stand-in grants, for the trade rows (the actions' pattern). The visit's item kinds get the wand first: the stand-in answers an item request from the visit's table when it answers, and the
    /// action checks, which set it, run after the panels. A guid of 0 comes with why, for the row's detail.
    /// </summary>
    private async Task<(uint Guid, string Why)> SpawnTradeItem(IGameSessionView session)
    {
        Visit.Items = new Dictionary<uint, StandInItemKind>(Visit.Items ?? StandInItemKind.Default) { [PlaceholderWandWcid] = PlaceholderWandKind };
        var spawn = session.Tools.SpawnItem(PlaceholderWandWcid, null, ActionSource.Host);
        if (!await WaitFor(() => spawn.IsCompleted, 10.0))
        {
            return (0, " (grant: no answer in 10 s)");
        }

        if (spawn.Outcome?.Kind != ActionOutcomeKind.Confirmed || spawn.Result is not { Guid: not 0 } result)
        {
            return (0, $" (grant: {spawn.Outcome?.Kind} {spawn.Outcome?.Detail})");
        }

        var arrived = await WaitFor(() => session.State.Objects.Contains(result.Guid), 5.0);
        return arrived ? (result.Guid, string.Empty) : (0, $" (granted 0x{result.Guid:X8}, no object in 5 s)");
    }

    /// <summary>A drag with the UI input from <paramref name="cell"/> onto <paramref name="target"/> (press, past the threshold, over the target, release), as the drag rows do.</summary>
    private static void DragTradeCell(UiElementManager manager, UiItem cell, UiElement target)
    {
        var input = manager.Input;
        var from = DragCenter(cell);
        var to = DragCenter(target);
        input.MouseMove(from.X, from.Y);
        input.MouseButton(UiMouseButton.Left, true);
        input.MouseMove(from.X + 14, from.Y + 6);
        input.MouseMove(to.X, to.Y);
        input.MouseButton(UiMouseButton.Left, false);
    }

    private static IEnumerable<uint> Shown(UiItemList? list) =>
        list is null ? [] : Enumerable.Range(0, list.CellCount).Select(list.CellAt).Where(static c => c is { IsEmpty: false }).Select(static c => c!.ItemId);

    private static IEnumerable<ChatLine> ChatSince(IGameSessionView session, long total)
    {
        var chat = session.State.Chat;
        var fresh = (int)Math.Min(chat.Count, Math.Max(0, chat.Total - total));
        for (var i = chat.Count - fresh; i < chat.Count; i++)
        {
            yield return chat[i];
        }
    }
}

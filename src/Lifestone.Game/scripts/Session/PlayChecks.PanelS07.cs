using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.StandIn;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S07 (allegiance): The social page's allegiance tab (gmAllegianceUI 0x1000002C). This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
public sealed partial class PlayChecks
{
    // Stand-in guids and Lifestone-authored placeholder names for the scripted allegiance (never a real character's).
    private const uint S07Monarch = 0x7E000101;
    private const uint S07Patron = 0x7E000102;
    private const uint S07VassalA = 0x7E000201;
    private const uint S07VassalB = 0x7E000202;

    /// <summary>
    /// The social page's allegiance tab on the stand-in (docs/retail-ui.md section 23.18.1): it opens and asks the server; with no allegiance it is empty; a scripted tree draws its blocks and rows; a selected
    /// vassal enables Kick, which asks and breaks; a swear request opens the tab's own dialog and Yes answers it; Swear stays ghosted without another player selected; Break asks and sends; the ignore box sets
    /// the option at once; a login notice writes its line and marks the member. Each fails with "no controller" when the tab is absent.
    /// </summary>
    private async Task PanelS07ChecksAsync(GamePlayScreen shell)
    {
        const string openName = "the-allegiance-tab-opens-and-asks-the-server";
        const string emptyName = "with-no-allegiance-the-tab-is-empty";
        const string treeName = "a-scripted-allegiance-draws-its-tree";
        const string kickName = "a-vassal-row-selects-and-kick-asks-then-breaks";
        const string acceptName = "a-swear-request-opens-the-tab-s-dialog-and-yes-answers";
        const string swearName = "swear-stays-ghosted-without-another-player-selected";
        const string breakName = "break-asks-then-sends";
        const string boxName = "the-ignore-requests-box-sets-the-option-at-once";
        const string loginName = "a-login-notice-writes-the-line-and-marks-the-member";
        string[] names = [openName, emptyName, treeName, kickName, acceptName, swearName, breakName, boxName, loginName];
        var tab = shell.PanelControllers?.ControllersOf(GameAllegianceTab.Page).OfType<GameAllegianceTab>().FirstOrDefault();
        if (tab is null || _host.StandIn is not { } server || _ui?.Manager is not { } manager || _host.Session is not { } session)
        {
            foreach (var name in names)
            {
                Check(name, false, "no controller: the allegiance tab, the stand-in server or the UI manager is absent");
            }

            return;
        }

        // 1. Open the page (it opens on its allegiance tab, the dats' open flag) and see the request answered.
        var opened = await OpenPanelAsync(shell, GameAllegianceTab.Page, 8);
        var panel = shell.PanelHost?.ElementFor(GameAllegianceTab.Page) as UiPanel;
        panel?.OpenTab(GameAllegianceTab.TabHeaderId);
        await Frames(4);
        var answered = await WaitFor(() => tab.Updates >= 1 && !tab.Awaiting, 2.0);
        Check(openName, opened && tab.Tab.IsShown && answered && server.AllegianceSends.Contains((0x001Fu, 1u)),
            string.Create(CultureInfo.InvariantCulture, $"opened={opened} shown={tab.Tab.IsShown} updates={tab.Updates} awaiting={tab.Awaiting} sends={string.Join(",", server.AllegianceSends)}"));

        // 2. ACE's no-allegiance answer.
        Check(emptyName, !tab.MonarchShown && !tab.PatronShown && tab.RowElements.Count == 0 && tab.SwearState == UiStateIds.Ghosted && tab.BreakState == UiStateIds.Ghosted && tab.KickState == UiStateIds.Ghosted,
            $"monarch={tab.MonarchShown} patron={tab.PatronShown} rows={tab.RowElements.Count} swear={tab.SwearState} break={tab.BreakState} kick={tab.KickState} name='{tab.AllegianceNameText}' rank='{tab.PlayerRankText}'");

        // 3. A scripted tree (placeholder names): hide and show the tab for a fresh request.
        server.SetAllegiance(new StandInAllegiance(
            "(stand-in) Order",
            new StandInAllegianceMember(S07Monarch, "(stand-in) Monarch", 3, 60),
            new StandInAllegianceMember(S07Patron, "(stand-in) Patron", 2, 40, LoggedIn: false),
            [new StandInAllegianceMember(S07VassalA, "(stand-in) Vassal A", 1, 10, CpTithed: 55), new StandInAllegianceMember(S07VassalB, "(stand-in) Vassal B", 1, 11, LoggedIn: false, CpTithed: 66)],
            PlayerPassUp: 1234));
        await ReopenS07Async(shell, tab);
        var rows = tab.VassalRows;
        var offlineMark = tab.RowElements.Count > 0 && tab.RowElements[0].GetChildRecursive(GameAllegianceTab.RowOfflineId)?.Visible == true;
        Check(treeName, tab.MonarchShown && tab.PatronShown && tab.PatronState == UiStateIds.Ghosted && rows.Count == 2 && rows[0].Guid == S07VassalB && offlineMark && tab.BreakState == UiStateIds.Normal && tab.SwearState == UiStateIds.Ghosted,
            string.Create(CultureInfo.InvariantCulture, $"monarch={tab.MonarchShown} label='{tab.MonarchLabelText}' patron={tab.PatronShown} patron_state={tab.PatronState} rows={string.Join(",", rows.Select(static r => r.Guid.ToString("X8", CultureInfo.InvariantCulture)))} offline_mark={offlineMark} break={tab.BreakState} swear={tab.SwearState} (placeholder names: the stand-in's)"));

        // 4. Select row 0, Kick, Yes: the stand-in takes 0x001E with that vassal and the next update has one row.
        var kickOk = false;
        var kickDetail = "no rows";
        if (tab.VassalList is { } list && tab.RowElements.Count > 0 && tab.Buttons.Kick is { } kick)
        {
            list.SetSelectedItem(tab.RowElements[0], true);
            var selected = tab.SelectedVassal;
            var enabled = tab.KickState == UiStateIds.Normal;
            await ClickAsync(this, manager, kick);
            var dialog = tab.OpenDialogs.Kick;
            await AnswerS07Async(manager, dialog, yes: true);
            var sent = await WaitFor(() => server.AllegianceSends.Contains((0x001Eu, selected)), 2.0);
            var oneRow = await WaitFor(() => tab.RowElements.Count == 1, 2.0);
            kickOk = selected == S07VassalB && enabled && dialog != 0 && sent && oneRow;
            kickDetail = string.Create(CultureInfo.InvariantCulture, $"selected=0x{selected:X8} enabled={enabled} dialog={dialog} sent={sent} rows={tab.RowElements.Count}");
        }

        Check(kickName, kickOk, kickDetail);

        // 5. A swear request to the player: the tab's accept dialog, not the gameplay Yes/No; Yes answers it and the tree gains the vassal.
        var vassals = tab.RowElements.Count;
        var context = server.AskSwearRequest("(stand-in) Hopeful");
        var shown = await WaitFor(() => tab.OpenDialogs.Accept != 0, 2.0);
        var generic = shell.Confirmations?.Open ?? -1;
        await AnswerS07Async(manager, tab.OpenDialogs.Accept, yes: true);
        var recorded = await WaitFor(() => server.QuestionAnswers.Contains((1u, context, true)), 2.0);
        var gained = await WaitFor(() => tab.RowElements.Count == vassals + 1, 2.0);
        Check(acceptName, context != 0 && shown && generic == 0 && recorded && gained,
            string.Create(CultureInfo.InvariantCulture, $"context={context} shown={shown} gameplay_dialogs={generic} answered={recorded} rows={vassals}->{tab.RowElements.Count}"));

        // 6. Swear with no allegiance: ghosted with nothing selected and with the player selected. A stand-in player to swear to would be a creature by ItemType in a drawn run, which no play check places
        // (M4 4.1 t2, D23; NoStandInCreatureInDrawnRunsTests), so the selected-player path (the dialog and the 0x001D) is GameAllegianceTabTests' (TODO(allegiance-swear-playcheck)).
        server.SetAllegiance(null);
        await ReopenS07Async(shell, tab);
        var emptyGhosted = tab.SwearState == UiStateIds.Ghosted;
        shell.SelectionUi?.SelectRequester?.Invoke(session.State.Self.Guid);
        await Frames(4);
        var selfGhosted = tab.SwearState == UiStateIds.Ghosted;
        shell.SelectionUi?.SelectRequester?.Invoke(0);
        await Frames(2);
        Check(swearName, emptyGhosted && selfGhosted && tab.OpenDialogs.Swear == 0,
            $"ghosted_with_none={emptyGhosted} ghosted_with_self={selfGhosted} (the selected-player path is a unit test: a stand-in player is a creature by ItemType, TODO(allegiance-swear-playcheck))");

        // 7. Break: a scripted patron; Yes sends 0x001E with the patron's guid and the update has no patron.
        server.SetAllegiance(new StandInAllegiance(
            "(stand-in) Order",
            new StandInAllegianceMember(S07Monarch, "(stand-in) Monarch", 3, 60),
            new StandInAllegianceMember(S07Patron, "(stand-in) Patron", 2, 40),
            ImmutableArray<StandInAllegianceMember>.Empty));
        await ReopenS07Async(shell, tab);
        var breakOk = false;
        var breakDetail = "no Break button";
        if (tab.Buttons.Break is { } breakButton)
        {
            var enabled = tab.BreakState == UiStateIds.Normal;
            var requestsBefore = tab.Requests.Count;
            var breakUpdatesBefore = tab.Updates;
            await ClickAsync(this, manager, breakButton);
            var dialog = tab.OpenDialogs.Break;
            await AnswerS07Async(manager, dialog, yes: true);
            var sent = await WaitFor(() => server.AllegianceSends.Contains((0x001Eu, S07Patron)), 2.0);
            var gone = await WaitFor(() => !tab.MonarchShown && !tab.PatronShown, 2.0);

            // The break clears the player's allegiance id (property 26), and the tab asks again (OnQualityChanged 0x00491090); that answer must land here, not inside a later row's count
            // of updates ("break-re-ask-answered"). The break brings one 0x0020 of its own (ACE Player_Allegiance.HandleActionBreakAllegiance ends with a GameEventAllegianceUpdate), and each
            // request one more; the break's own update ends the tab's wait before the re-ask's answer comes, so the wait counts updates, not the wait flag alone.
            var reAskAnswered = await WaitFor(() => tab.Updates - breakUpdatesBefore >= 1 + tab.Requests.Count - requestsBefore && !tab.Awaiting, 2.0);
            breakOk = enabled && dialog != 0 && sent && gone && reAskAnswered;
            breakDetail = $"enabled={enabled} dialog={dialog} sent={sent} gone={gone} re_ask_answered={reAskAnswered} updates={tab.Updates - breakUpdatesBefore} requests={tab.Requests.Count - requestsBefore}";
        }

        Check(breakName, breakOk, breakDetail);

        // 8. The ignore box applies at once (0x01A1 word 1 bit 4), then is restored.
        var boxOk = false;
        var boxDetail = "no box or options";
        var option = PlayerOptionTable.All.FirstOrDefault(static o => o.Name == "IgnoreAllegianceRequests");
        if (tab.IgnoreBox is { } box && shell.Options is { } options && option is not null)
        {
            var before = options.Get(option);
            await ClickAsync(this, manager, box);
            var after = options.Get(option);
            var stored = server.StoredOptions is { } words && ((words.One & option.Mask) != 0) == after;
            await ClickAsync(this, manager, box);
            boxOk = after == !before && stored && options.Get(option) == before;
            boxDetail = string.Create(CultureInfo.InvariantCulture, $"before={before} after={after} stored={stored} restored={options.Get(option)}");
        }

        Check(boxName, boxOk, boxDetail);

        // 9. A login notice (the fix on): the chat line and the patron's field turns Normal.
        server.SetAllegiance(new StandInAllegiance(
            "(stand-in) Order",
            new StandInAllegianceMember(S07Monarch, "(stand-in) Monarch", 3, 60),
            new StandInAllegianceMember(S07Patron, "(stand-in) Patron", 2, 40, LoggedIn: false),
            ImmutableArray<StandInAllegianceMember>.Empty));
        await ReopenS07Async(shell, tab);
        // Every request is answered first, and no update may land after the notice: the mark must come from the notice alone (the stand-in's member is online from then on).
        var ghosted = tab.PatronState == UiStateIds.Ghosted;
        var updatesBefore = tab.Updates;
        server.SendAllegianceLogin(S07Patron, true);
        var lined = await WaitFor(() => ChatHasS07(session, "(stand-in) Patron is logged in."), 2.0);
        var marked = await WaitFor(() => tab.PatronState == UiStateIds.Normal, 1.0);
        var noUpdate = tab.Updates == updatesBefore;
        Check(loginName, ghosted && lined && marked && noUpdate, string.Create(CultureInfo.InvariantCulture, $"ghosted_before={ghosted} line={lined} normal_after={marked} updates={updatesBefore}->{tab.Updates}"));

        // Clean up: no allegiance, the page closed.
        server.SetAllegiance(null);
        await ClosePanelAsync(shell, GameAllegianceTab.Page);
    }

    // Closes and reopens the page, then waits until every request sent meanwhile is answered (the hide's off and the show's on each get a 0x0020), so no late update redraws the list mid-check.
    private async Task ReopenS07Async(GamePlayScreen shell, GameAllegianceTab tab)
    {
        var asked = tab.Requests.Count;
        var updates = tab.Updates;
        await ClosePanelAsync(shell, GameAllegianceTab.Page);
        await OpenPanelAsync(shell, GameAllegianceTab.Page, 8);
        await WaitFor(() => tab.Requests.Count > asked && tab.Updates - updates >= tab.Requests.Count - asked && !tab.Awaiting, 3.0);
    }

    private async Task AnswerS07Async(UiElementManager manager, uint dialog, bool yes)
    {
        if (dialog == 0 || manager.Dialogs.Find(dialog) is not { } open || open.GetChildRecursive(yes ? UiConfirmationDialog.YesButton : UiConfirmationDialog.NoButton) is not { } button)
        {
            return;
        }

        await ClickAsync(this, manager, button);
    }

    private static bool ChatHasS07(Lifestone.Client.Session.Contracts.IGameSessionView session, string line)
    {
        var chat = session.State.Chat;
        for (var i = chat.Count - 1; i >= 0 && i >= chat.Count - 20; i--)
        {
            if (chat[i].Text == line)
            {
                return true;
            }
        }

        return false;
    }
}

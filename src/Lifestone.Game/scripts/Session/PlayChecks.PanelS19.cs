using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S19 (dialogs-misc): the server's pop-up as retail's message box and the mid-air log-off refusal (docs/retail-ui.md sections 21.11 and 21.8). This file is the slice's alone; its checks
// run on the stand-in after the built pages' checks (PlayChecks.Panels.cs). The credits and the help are login and character-creation screens, checked by their unit tests and the login review frames.
public sealed partial class PlayChecks
{
    private async Task PanelS19ChecksAsync(GamePlayScreen shell)
    {
        await ServerPopupCheckAsync(shell);
        await MidAirLogOffCheckAsync(shell);
    }

    /// <summary>
    /// The stand-in sends a pop-up (GameEvent 0x0004): one message box opens with its words, the main chat does not show them, the session's chat log keeps them, and OK closes the box.
    /// </summary>
    private async Task ServerPopupCheckAsync(GamePlayScreen shell)
    {
        const string name = "a-server-pop-up-is-retails-message-box-and-not-a-chat-line";
        var server = _host.StandIn;
        if (shell.Popups is not { } popups || _ui?.Manager is not { } manager || server is null || _host.Session is not { } session)
        {
            Check(name, false, $"popups={shell.Popups is not null} manager={_ui?.Manager is not null} server={server is not null} session={_host.Session is not null}");
            return;
        }

        var shownBefore = popups.Shown;
        server.SendPopup();
        var shown = await WaitFor(() => popups.Shown == shownBefore + 1 && popups.OpenContexts.Count > 0, 10.0);
        var dialog = popups.OpenContexts.Count > 0 ? manager.Dialogs.Find(popups.OpenContexts[^1]) : null;
        var text = (dialog?.GetChildRecursive(UiDialog.TextElement) as UiTextElement)?.Text ?? string.Empty;
        var inChat = shell.Chat?.Main?.LogText.Contains(StandInServer.PopupText, StringComparison.Ordinal) == true;
        var inLog = Enumerable.Range(0, session.State.Chat.Count).Any(i => session.State.Chat[i] is { Kind: ChatKind.Popup } line && line.Text == StandInServer.PopupText);
        if (shown && _framesDirectory is not null)
        {
            HideLightsHud();
            await Frames(4);
            SaveExtraFrame(PanelFramesPlan.ServerPopupFrame); // placeholder words: the stand-in's own
            RestoreLightsHud();
        }

        if (dialog?.GetChildRecursive(UiMessageDialog.OkButton) is { } ok)
        {
            await ClickAsync(this, manager, ok);
        }

        var closed = await WaitFor(() => popups.OpenContexts.Count == 0, 5.0);
        Check(
            name,
            shown && dialog is UiMessageDialog && text == StandInServer.PopupText && !inChat && inLog && closed,
            $"shown={shown} message_box={dialog is UiMessageDialog} text_matches={text == StandInServer.PopupText} in_main_chat={inChat} in_session_log={inLog} closed_by_ok={closed} sent={server.PopupsSent}");
    }

    /// <summary>
    /// Report-only in its first gate (a log line, not a result): the logout confirmation's Yes while the body is in a jump is refused with retail's spew-box line, and the character stays in the
    /// world. The pointer rests on Yes before the jump, and Yes is pressed in the frame the body is first read off the ground, with no frame between the read and the press, so a landing cannot turn
    /// the press into a real log off; when contact is back at the press, or the body does not leave the ground within 2 s, No is pressed and the check says so. It never logs off, and it leaves no
    /// confirmation open for the checks after it.
    /// </summary>
    private async Task MidAirLogOffCheckAsync(GamePlayScreen shell)
    {
        const string name = "the-log-off-is-refused-in-mid-air";
        void Report(bool ok, string detail) => Log.Info(LogCategory, (ok ? "PASS " : "FAIL ") + name, ("detail", detail), ("report_only", true));

        if (shell.Logout is not { } logout || _ui?.Manager is not { } manager || shell.Chat?.Spew is not { } spew || _host.Session is not { } session)
        {
            Report(false, $"logout={shell.Logout is not null} manager={_ui?.Manager is not null} spew={shell.Chat?.Spew is not null} session={_host.Session is not null}");
            return;
        }

        var refusedBefore = logout.Refused;
        var lastBefore = logout.Last;
        if (!logout.RequestEndCharacterSession())
        {
            Report(false, "the logout confirmation did not open");
            return;
        }

        await Frames(2);
        var dialog = manager.Dialogs.OpenDialogs.OfType<UiConfirmationDialog>().FirstOrDefault();
        if (dialog?.GetChildRecursive(UiConfirmationDialog.YesButton) is not { } yes || dialog.GetChildRecursive(UiConfirmationDialog.NoButton) is not { } no)
        {
            CloseLogoutQuestion(manager, logout, dialog);
            Report(false, $"the logout confirmation has no Yes or No button (dialog={dialog is not null}); it was closed");
            return;
        }

        // The pointer rests on Yes first, so the press below needs no frame for the hover.
        var (yesX, yesY) = Middle(yes);
        manager.Input.MouseMove(yesX, yesY);
        await Frames(2);

        session.Actions.Move.ChargeJump(ActionSource.Host);
        await Frames(20);
        session.Actions.Move.Jump(ActionSource.Host);
        var airborne = await WaitFor(() => !session.Actions.Move.InContact, 2.0);

        // The same frame as the read: InContact is read again and the press follows with no await between them.
        var stillAirborne = airborne && !session.Actions.Move.InContact;
        var pressed = stillAirborne ? yes : no;
        var (x, y) = Middle(pressed);
        manager.Input.MouseMove(x, y);
        manager.Input.MouseButton(UiMouseButton.Left, true);
        manager.Input.MouseButton(UiMouseButton.Left, false);
        await Frames(2);
        if (!stillAirborne)
        {
            CloseLogoutQuestion(manager, logout, dialog);
            Report(false, $"the stand-in body was not off the ground at the press (airborne_within_2s={airborne}); No was pressed in_contact={session.Actions.Move.InContact}");
            return;
        }

        var refused = await WaitFor(() => logout.Refused == refusedBefore + 1, 2.0);
        var line = spew.Contains(EndSessionRules.MidAirText);
        var stayed = ReferenceEquals(logout.Last, lastBefore) && session.State.Self.Guid != 0; // no log off was sent and the player is still here
        var landed = await WaitFor(() => session.Actions.Move.InContact, 5.0);
        CloseLogoutQuestion(manager, logout, dialog);
        Report(refused && line && stayed, $"airborne={airborne} refused={refused} spew_line={line} in_world={stayed} landed_after={landed}");
    }

    private static (int X, int Y) Middle(UiElement element)
    {
        var box = element.ScreenBox;
        return ((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
    }

    // A confirmation still open after the check (a missing button, a press that missed) is closed with no answer, so the later slices' checks start without it.
    private void CloseLogoutQuestion(UiElementManager manager, GameLogout logout, UiDialog? dialog)
    {
        if (!logout.IsOpen)
        {
            return;
        }

        if (dialog is not null)
        {
            manager.Dialogs.CloseDialog(dialog.Context);
        }

        Log.Info(LogCategory, "the mid-air check closed the logout confirmation it opened", ("still_open", logout.IsOpen));
    }
}

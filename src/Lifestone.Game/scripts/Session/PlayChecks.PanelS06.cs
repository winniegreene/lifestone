using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.StandIn;
using Lifestone.Data.Ui;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S06 (chat-windows): The chat options tab (gmChatOptionsUI 0x10000042), the floating chat windows, time stamps, opacity, clickable names, chat history and the chat-mode keys. This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
public sealed partial class PlayChecks
{
    /// <summary>
    /// The chat windows on the stand-in (docs/retail-ui.md sections 21.2.1 and 21.8): a floating chat opens from its main-chat button and Alt+1 and closes from its own button; each window shows what its
    /// mask has; a player's name is a tell link; time stamps follow the option; Enter begins chat mode, sends and leaves it, Tab toggles it; Up recalls the last line; the Chat tab lists its sections and
    /// applies a filter; an idle floating chat fades to its default opacity. The speaker is the stand-in's PLACEHOLDER "Stand-in Player Speaker". The shell is left as it was found.
    /// </summary>
    private async Task PanelS06ChecksAsync(GamePlayScreen shell)
    {
        const string buttonName = "a-floaty-chat-opens-from-its-main-chat-button-and-the-button-lights";
        const string altName = "alt-1-toggles-floaty-chat-1";
        const string maskName = "each-chat-window-shows-what-its-mask-has";
        const string tagName = "a-players-name-in-chat-is-a-tell-link";
        const string stampName = "time-stamps-follow-the-option";
        const string modeName = "enter-begins-chat-mode-and-tab-leaves-it";
        const string sendName = "enter-sends-and-leaves-chat-mode";
        const string historyName = "up-recalls-the-last-line";
        const string tabName = "the-chat-tab-lists-its-sections-and-applies-a-filter";
        const string fadeName = "an-idle-floaty-chat-fades-to-its-default-opacity";
        string[] all = [buttonName, altName, maskName, tagName, stampName, modeName, sendName, historyName, tabName, fadeName];
        if (shell.Chat is not { Main: { } main } chat || _ui?.Manager is not { } manager || _host.StandIn is not { } server || chat.Floaty(2) is not { } floaty1 || chat.Floaty(5) is not { } floaty4)
        {
            foreach (var name in all)
            {
                Check(name, false, "the shell has no chat windows, the UI no manager, or the stand-in no server levers");
            }

            return;
        }

        // 1. A mouse click on the main chat's button 0x10000522 (the mouse path, down and up at its centre) opens floating chat 1 and lights it; its close button 0x1000052A hides it.
        var button = chat.FloatyButton(2);
        if (button is { Visible: true })
        {
            var box = button.ScreenBox;
            manager.Input.MouseMove((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
            manager.Input.MouseButton(UiMouseButton.Left, down: true);
            manager.Input.MouseButton(UiMouseButton.Left, down: false);
        }

        await Frames(2);
        var openedByButton = floaty1.Window.Visible && button?.State == UiStateIds.Highlight;
        floaty1.Window.GetChildRecursive(GameChatWindow.CloseButtonId)?.BroadcastElementMessage(UiMessageIds.ButtonClick);
        await Frames(2);
        Check(buttonName, openedByButton && !floaty1.Window.Visible && button?.State == UiStateIds.Normal, $"opened={openedByButton} shown_after_close={floaty1.Window.Visible} button_state={button?.State}");

        // 2. Alt+1's action (map 0x10000009, 0x10000114) toggles it.
        manager.Input.FireAction(GameChat.FloatyToggleMap, GameChat.FirstFloatyToggleAction);
        await Frames(2);
        var shownByAlt = floaty1.Window.Visible;
        manager.Input.FireAction(GameChat.FloatyToggleMap, GameChat.FirstFloatyToggleAction);
        await Frames(2);
        Check(altName, shownByAlt && !floaty1.Window.Visible, $"shown={shownByAlt} hidden_after={!floaty1.Window.Visible}");

        // 3. A speech reaches the main chat and floating chat 1 (speech is in its mask), not floating chat 4 (types 27 to 30).
        floaty1.Window.SetVisible(true);
        floaty4.Window.SetVisible(true);
        var said = "S06 check line " + Environment.TickCount64.ToString(CultureInfo.InvariantCulture);
        server.Say(said);
        await WaitFor(() => main.LogText.Contains(said, StringComparison.Ordinal), 5.0);
        Check(
            maskName,
            main.LogText.Contains(said, StringComparison.Ordinal) && floaty1.LogText.Contains(said, StringComparison.Ordinal) && !floaty4.LogText.Contains(said, StringComparison.Ordinal),
            $"main={main.LogText.Contains(said, StringComparison.Ordinal)} floaty1={floaty1.LogText.Contains(said, StringComparison.Ordinal)} floaty4={floaty4.LogText.Contains(said, StringComparison.Ordinal)} (placeholder speaker)");

        // 4. The speaker's name carries a Tell tag; a click on it (the mouse path at its glyph) starts a tell in the main chat; Escape leaves.
        var glyphs = main.Log!.Glyphs.Glyphs;
        var tagged = -1;
        for (var i = glyphs.Count - 1; i >= 0; i--)
        {
            if (glyphs[i].Tag is { Text: StandInServer.ChatSpeakerName })
            {
                tagged = i;
                break;
            }
        }

        if (tagged >= 0 && main.Log.TryGetGlyphScreenPoint(tagged, out var gx, out var gy))
        {
            manager.Input.MouseMove(gx, gy);
            manager.Input.MouseButton(UiMouseButton.Left, down: true);
            manager.Input.MouseButton(UiMouseButton.Left, down: false);
            await Frames(2);
        }

        var tellText = main.Entry?.Text ?? string.Empty;
        var focused = main.IsTextEntryFocused;
        main.OnChildAction(main.Entry!, new UiInputAction(UiInputRouter.TextEditMap, Lifestone.Client.RetailUi.Text.UiTextElement.TextActions.Escape, new RetailActivation(true, 1f, RetailToggleType.Impulse, 0, 0)));
        var unfocused = !main.IsTextEntryFocused;
        main.Entry?.ClearAllText();
        Check(tagName, tagged >= 0 && focused && tellText == ChatEntryRules.StartTellText(StandInServer.ChatSpeakerName) && unfocused, $"tagged_glyph={tagged} focused={focused} entry='{tellText}' escape_unfocused={unfocused}");

        // 5. Display Time Stamps on: a line starts with H:MM:SS; set back off.
        var stamp = Lifestone.Client.RetailUi.Options.PlayerOptionTable.All.First(static o => o.Name == "DisplayTimeStamps");
        var options = shell.Options;
        var setOn = options?.TrySet(stamp, true) == true;
        options?.SaveToServer(force: false); // DisplayTimeStamps waits for the 0x01A1, which an Apply would send: the stand-in stores it
        await WaitFor(() => server.StoredOptions is { } s && (s.Two & stamp.Mask) != 0, 5.0);
        chat.Local("S06 time stamp line");
        var lastLine = main.LogText[(main.LogText.LastIndexOf('\n') + 1)..];
        var stamped = Regex.IsMatch(lastLine, @"^\d{1,2}:\d{2}:\d{2} S06 time stamp line$");
        options?.TrySet(stamp, false); // the stamp was written into the line when it was added, so the frame below still shows it
        options?.SaveToServer(force: false);
        if (_framesDirectory is not null)
        {
            HideLightsHud(); // the developer HUD would cover the chat windows; the shell's own windows stay
            await Frames(2); // the stamped line is drawn in the frames after it is added
            SaveExtraFrame(PanelFramesPlan.ChatWindowsFrame); // floating chat 1 over the main chat with the tagged line and a stamped line (placeholder speaker)
            RestoreLightsHud();
        }

        await WaitFor(() => server.StoredOptions is { } s && (s.Two & stamp.Mask) == 0, 5.0);
        Check(stampName, setOn && stamped, $"set={setOn} last_line='{lastLine}'");

        // 6. Enter (Begin Chat Mode, map 0x1000000A) focuses the entry; Tab (Enter/Exit Chat Mode, map 0x1000000D) leaves.
        manager.Input.KeyDown(DikScanCodes.Return);
        manager.Input.KeyUp(DikScanCodes.Return);
        await Frames(1);
        var began = main.IsTextEntryFocused && manager.Input.KeyboardCaptured;
        manager.Input.KeyDown(DikScanCodes.Tab);
        manager.Input.KeyUp(DikScanCodes.Tab);
        await Frames(1);
        Check(modeName, began && !main.IsTextEntryFocused, $"began={began} left={!main.IsTextEntryFocused}");

        // 7. Enter in the focused entry sends a Talk and leaves chat mode (Stay in Chat Mode is off in the stand-in's word 1).
        var talks = chat.TalkSent;
        main.ActivateChatEntry();
        main.TypeIntoEntry("S06 says hello");
        manager.Input.KeyDown(DikScanCodes.Return);
        manager.Input.KeyUp(DikScanCodes.Return);
        await Frames(2);
        Check(sendName, chat.TalkSent == talks + 1 && main.Entry?.Text.Length == 0 && !main.IsTextEntryFocused, $"talks={chat.TalkSent - talks} entry='{main.Entry?.Text}' focused={main.IsTextEntryFocused}");

        // 8. Up recalls the line just sent; Down past it clears.
        main.ActivateChatEntry();
        main.SelectCommandFromHistory(previous: true);
        var recalled = main.Entry?.Text;
        main.SelectCommandFromHistory(previous: false);
        var cleared = main.Entry?.Text.Length == 0;
        main.DeactivateChatEntry();
        Check(historyName, recalled == "S06 says hello" && cleared, $"recalled='{recalled}' cleared={cleared}");

        // 9. The Chat tab: six headers and five filter lists; Area Speech off in floating chat 1, Apply; Defaults, Apply. Apply sets every window's opacities, so they are put back after.
        var savedOpacities = chat.Windows.Select(static w => (Window: w, w.Opacity.Default, w.Opacity.Active)).ToArray();
        var savedSetting = chat.Settings.Opacities;
        var tab = shell.PanelControllers?.ControllersOf(GameOptionsPanel.PanelId).OfType<GameChatOptionsTab>().FirstOrDefault();
        var tabOk = false;
        var tabDetail = "no Chat tab controller";
        if (tab is not null && await OpenPanelAsync(shell, GameOptionsPanel.PanelId, 4))
        {
            (shell.PanelHost?.ElementFor(GameOptionsPanel.PanelId) as UiPanel)?.OpenTab(UiChatOptionsPage.TabButtonId); // UIElement_Panel::OpenTab, as a click on the tab header
            await Frames(2);
            var page = tab.Built();
            var filter = page.FilterOf(2);
            var area = filter?.ChildButtons.Count > 3 ? filter.ChildButtons[3] : null;
            if (filter is not null && area is not null)
            {
                area.SetState(UiStateIds.Normal);
                area.BroadcastElementMessage(UiMessageIds.ButtonClick); // the window's mask changes at once (UIOption_CheckboxBitfield64::Apply)
                var cleared1004 = (floaty1.TextTypeMask & 0x1004) == 0;
                page.SaveCurrentValues(); // Apply
                page.RestoreDefaultValues(); // Defaults, at once
                page.SaveCurrentValues();
                tabOk = page.Headers.Count == 6 && page.Filters.Count == 5 && cleared1004 && floaty1.TextTypeMask == ChatTextTypes.DefaultMask(2);
                tabDetail = string.Create(CultureInfo.InvariantCulture, $"headers={page.Headers.Count} filters={page.Filters.Count} area_cleared_at_once={cleared1004} mask_after_defaults=0x{floaty1.TextTypeMask:X}");
            }

            await ClosePanelAsync(shell, GameOptionsPanel.PanelId);
        }

        foreach (var (window, idleOpacity, activeOpacity) in savedOpacities)
        {
            window.SetDefaultOpacity(idleOpacity); // SetDefaultOpacity then SetActiveOpacity, the order that keeps active at or above idle
            window.SetActiveOpacity(activeOpacity);
        }

        chat.Settings.Opacities = savedSetting; // the settings file takes it at its next write
        Check(tabName, tabOk, tabDetail);

        // 10. Floating chat 1, the mouse away, fades to its default opacity; its focused entry brings it to the active one.
        manager.Input.MouseMove(0, 0);
        await Frames(45);
        var idle = floaty1.Window.SurfaceAlpha;
        floaty1.ActivateChatEntry();
        await Frames(45);
        var active = floaty1.Window.SurfaceAlpha;
        floaty1.DeactivateChatEntry();
        floaty1.Window.SetVisible(false);
        floaty4.Window.SetVisible(false);
        await Frames(2);
        Check(
            fadeName,
            Math.Abs(idle - floaty1.Opacity.Default) < 0.001f && Math.Abs(active - floaty1.Opacity.Active) < 0.001f,
            string.Create(CultureInfo.InvariantCulture, $"idle={idle:0.###} want={floaty1.Opacity.Default:0.###} active={active:0.###} want={floaty1.Opacity.Active:0.###}"));
    }
}

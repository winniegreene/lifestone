using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Options.Keyboard;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S03 (keyboard-config): The keyboard configuration window (gmKeyboardUI 0x1000000E, UIOption_ActionKeyMap 0x10000034) and the options page's Gameplay tab buttons. This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
// docs/retail-ui.md section 21.8.2. The checks run on the memory key map store (--bindings-store auto) and leave the default bindings behind, so the later slices' checks see retail's keys.
public sealed partial class PlayChecks
{
    private const uint S03OptionsPage = 10;
    private const uint S03MovementMap = 4;
    private const uint S03GameplayTab = 0x1000020D;

    private async Task PanelS03ChecksAsync(GamePlayScreen shell)
    {
        var panels = shell.PanelControllers;
        var manager = panels?.Context.Manager;
        var session = manager?.Services.KeyMaps;
        var page = panels?.Keyboard;
        var window = shell.Root?.GetChildRecursive(UiKeyboardPage.WindowId);
        if (manager is null || session is null || page is null || window is null || panels?.GameplayButtons is not { } buttons)
        {
            Check("keyboard-window-opens-from-configure-keyboard", false, $"panels={panels is not null} keymaps={session is not null} page={page is not null} window={window is not null} gameplay_buttons={panels?.GameplayButtons is not null}");
            return;
        }

        // 1. Configure Keyboard (its click action 0x1000001F) shows the window, with no dialog. The options page keeps the tab it last showed (an earlier check may leave it on another),
        // so the Gameplay tab is opened first: a hidden button's box could land on another tab's widget.
        var opened = await OpenPanelAsync(shell, S03OptionsPage);
        var gameplayTab = (shell.PanelHost?.ElementFor(S03OptionsPage) as UiPanel)?.OpenTab(S03GameplayTab) ?? false;
        await Frames(1);
        var configureShown = false;
        if (gameplayTab && shell.Root?.GetChildRecursive(GameplayOptionsButtons.ConfigureKeyboardId) is { IsShown: true } configure)
        {
            configureShown = true;
            await ClickAsync(this, manager, configure);
        }

        await Frames(4);
        var dialogs = manager.Dialogs.OpenDialogs.Count();
        Check("keyboard-window-opens-from-configure-keyboard", opened && configureShown && window.IsShown && dialogs == 0,
            $"options_open={opened} gameplay_tab={gameplayTab} configure_shown={configureShown} window_shown={window.IsShown} dialogs={dialogs}");

        // 2. Every tab lists its class's user-bindable actions under one header per input map (the rows build over frames).
        for (var i = 0; i < 60 && !page.IsBuilt; i++)
        {
            await Frames(1);
        }

        var plan = KeyboardConfigRules.Plan(session.Actions);
        var tabs = plan.Select(c => (c.ActionClass, Want: c.ActionCount + c.Maps.Count, Have: page.ListOf(c.ActionClass)?.Items.Count ?? -1)).ToList();
        Check("keyboard-tabs-list-every-bindable-action", page.IsBuilt && tabs.All(static t => t.Want == t.Have) && page.Rows.Count == session.Actions.Actions.Count(static a => a.IsUserBindable),
            $"built={page.IsBuilt} rows={page.Rows.Count} tabs=[{string.Join(", ", tabs.Select(static t => $"{t.ActionClass}:{t.Have}/{t.Want}"))}]");
        SaveExtraFrame(PanelFramesPlan.KeyboardFrame);

        // 3. A key no conflicting map binds, bound to the first movement row with a free button: the router's best match for it is that action.
        var row = page.Rows.FirstOrDefault(static r => r.ActionMapId == S03MovementMap && r.Current.Count < r.KeyButtons.Count);
        var free = 0;
        foreach (var (_, dik) in DirectInputNames.NamesOf(RetailDeviceType.Keyboard))
        {
            var qc = new RetailQualifiedControl(RetailKeyBindings.Keyboard(dik), 0, RetailQualifiedControl.Click);
            if (dik is > 1 and < 0x80 && session.Live.FindConflictingControls(qc, S03MovementMap).Count == 0 && !session.Extras.Any(b => b.Control == qc.Control))
            {
                free = dik;
                break;
            }
        }

        var startKeys = row is null ? [] : session.Live.FindKeysForAction(row.ActionId, row.ActionMapId);
        var bound = false;
        if (row is not null && free != 0)
        {
            await ClickAsync(this, manager, row.KeyButtons[row.Current.Count]);
            await Frames(2);
            SaveExtraFrame(PanelFramesPlan.KeyboardBindingFrame);
            var waiting = page.IsWaitingForKey;
            manager.Input.KeyDown(free);
            manager.Input.KeyUp(free);
            await Frames(2);
            bound = waiting && manager.Input.Bindings is { } bindings && bindings.TryFindBestMatch(S03MovementMap, RetailKeyBindings.Keyboard(free), 0, 1, out var match) && match.ActionId == row.ActionId;
        }

        Check("keyboard-rebinds-a-key-and-the-router-uses-it", bound, $"row={(row is null ? "none" : $"0x{row.ActionId:X}")} key=0x{free:X2} waiting_left={page.IsWaitingForKey}");

        // 4. Cancel restores the row's keys (the new key stays on the placeholder action, as retail's RestoreSavedValue leaves it) and closes the window.
        if (page.CancelButton is { } cancel)
        {
            await ClickAsync(this, manager, cancel);
            await Frames(2);
        }

        var restored = row is null || session.Live.FindKeysForAction(row.ActionId, row.ActionMapId).ToHashSet().SetEquals(startKeys);
        Check("keyboard-cancel-restores-the-start", restored && !window.IsShown, $"restored={restored} window_shown={window.IsShown}");

        // 5. A key another movement action holds asks first; No keeps both.
        manager.Input.FireAction(0x10000009, UiKeyboardPage.ToggleAction);
        await Frames(2);
        var target = page.Rows.FirstOrDefault(static r => r.ActionMapId == S03MovementMap && r.Current.Count < r.KeyButtons.Count);
        bool PlainKey(RetailQualifiedControl k) => k.MetaMode == 0 && session.Live.DeviceTypeOf(k.Control) == RetailDeviceType.Keyboard;
        var owner = page.Rows.FirstOrDefault(r => r.ActionMapId == S03MovementMap && !ReferenceEquals(r, target) && r.Current.Any(PlainKey));
        var asked = false;
        var kept = false;
        if (target is not null && owner is not null && window.IsShown)
        {
            var taken = owner.Current.First(PlainKey);
            await ClickAsync(this, manager, target.KeyButtons[target.Current.Count]);
            await Frames(2);
            manager.Input.KeyDown(taken.Control.Semantic);
            manager.Input.KeyUp(taken.Control.Semantic);
            await Frames(2);
            var ask = manager.Dialogs.OpenDialogs.OfType<Lifestone.Client.RetailUi.Dialogs.UiConfirmationDialog>().FirstOrDefault();
            asked = ask is not null;
            if (ask?.GetChildRecursive(Lifestone.Client.RetailUi.Dialogs.UiConfirmationDialog.NoButton) is { } no)
            {
                await ClickAsync(this, manager, no);
                await Frames(2);
            }

            kept = owner.Current.Contains(taken) && !target.Current.Contains(taken);
        }

        Check("keyboard-conflict-asks-and-no-keeps-both", asked && kept, $"asked={asked} kept={kept} target={target is not null} owner={owner is not null}");

        // 6. Save As writes a file the load dialog lists (only on the memory store: a check never writes the owner's key map).
        var memory = session.Store is MemoryKeymapStore;
        var listed = false;
        if (memory)
        {
            page.SaveKeymap("s03-check", confirm: true);
            listed = session.List().Contains("s03-check.keymap") && page.FileLabel?.Text == "s03-check.keymap";
            session.Load(RetailKeyMapSession.DefaultFileName);
            page.InitOptions();
            page.FinishBuild();
        }

        Check("keyboard-save-as-and-load-list-the-file", memory && listed, $"memory_store={memory} listed={listed} file='{session.CurrentFileName}'");

        // 7. Use Mouse Turning Settings puts the wheel on the camera map's zoom rows and prints a line a row; then Defaults and OK leave the defaults behind.
        // Its global message 0xC also reaches the Config tab (gmConfigUI::SetMouseTurningDefaults 0x0049EB70), which sets the six mouse turning preferences: they are read first and put back after
        // the verdict, as the Config tab's own check does. Left on, mouse turning makes a mouse look turn the body, not the camera, and the later checks that look with the mouse see the wrong view.
        var config = panels.ControllersOf(GameOptionsPanel.PanelId).OfType<GameConfigTab>().FirstOrDefault();
        var putBackTheMouseTurning = config is null ? null : KeepTheMouseTurningPreferences(config);
        if (shell.Root?.GetChildRecursive(GameplayOptionsButtons.MouseTurningId) is { } turning)
        {
            turning.BroadcastElementMessage(Lifestone.Client.RetailUi.Core.UiMessageIds.ButtonClick);
            await Frames(2);
        }

        var wheelUp = KeyboardConfigRules.Wheel(session.Live, up: true);
        var zoom = wheelUp is { } up && session.Live.FindKeysForAction(KeyboardConfigRules.ZoomInAction, KeyboardConfigRules.MouseTurningInputMap).Contains(new RetailQualifiedControl(up, 0, RetailQualifiedControl.Click));
        page.RestoreDefaultValues();
        page.Ok();
        var defaults = session.Live.ToBindings().ToHashSet().SetEquals(session.DefaultsForRows().ToBindings());
        Check("mouse-turning-binds-the-wheel-to-zoom", zoom && buttons.LastMouseTurningLines.Count == 2 && defaults, $"zoom={zoom} lines={buttons.LastMouseTurningLines.Count} defaults_left={defaults}");
        if (putBackTheMouseTurning is null)
        {
            Log.Warn(LogCategory, "play-check retail-gap S03: the options page's Config tab has no controller (GameConfigTab), so the mouse turning preferences were not put back");
        }
        else
        {
            putBackTheMouseTurning();
        }

        if (window.IsShown)
        {
            manager.Input.FireAction(0x10000009, UiKeyboardPage.ToggleAction);
            await Frames(2);
        }

        // 8. Help answers with its message; Urgent Assistance and Report Abuse each open their in-game support page in place of the options (Lifestone's addition: retail opened a web page).
        var helpAnswered = false;
        if (shell.Root?.GetChildRecursive(GameplayOptionsButtons.HelpFilesId) is not null)
        {
            buttons.OpenHelp(); // the button's click action 0x7B, as F1
            await Frames(2);
            if (manager.Dialogs.OpenDialogs.OfType<Lifestone.Client.RetailUi.Dialogs.UiMessageDialog>().FirstOrDefault() is { } message)
            {
                helpAnswered = true;
                manager.Dialogs.CloseDialog(message.Context);
                await Frames(2);
            }
        }

        var pagesOpened = 0;
        foreach (var (id, supportPage) in new[] { (GameplayOptionsButtons.UrgentAssistanceId, Lifestone.Client.RetailUi.Panels.SupportPageRules.AssistancePage), (GameplayOptionsButtons.ReportAbuseId, Lifestone.Client.RetailUi.Panels.SupportPageRules.AbusePage) })
        {
            if (shell.Root?.GetChildRecursive(id) is not { } button)
            {
                continue;
            }

            await OpenPanelAsync(shell, S03OptionsPage);
            button.BroadcastElementMessage(Lifestone.Client.RetailUi.Core.UiMessageIds.ButtonClick);
            await Frames(2);
            if (buttons.LastSupportPage == supportPage && shell.PanelHost is { IsOpen: true } host && host.CurrentPanel == supportPage)
            {
                pagesOpened++;
                await ClosePanelAsync(shell, supportPage);
            }
        }

        Check("help-and-support-buttons-answer", helpAnswered && pagesOpened == 2, $"help_answered={helpAnswered} support_pages_opened={pagesOpened}/2 help={buttons.HelpRequests} support={buttons.SupportRequests}");
        await ClosePanelAsync(shell, S03OptionsPage);
    }
}

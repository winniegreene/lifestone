using System.Collections.Immutable;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.LifestonePanels;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Options.Keyboard;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Options.Keyboard;

/// <summary>
/// The keyboard configuration window and the Gameplay tab's buttons (docs/retail-ui.md section 21.8.2) in the real gameplay layout: the window opens from Configure Keyboard,
/// lists every user-bindable action, binds, erases, asks before an overwrite, refuses Lifestone's keys, saves, cancels, loads, and the mouse-turning, help and support buttons answer.
/// </summary>
public sealed class GameKeyboardWindowTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint OptionsButton = 0x1000019B;
    private const uint MovementMap = 4;

    private sealed record Rig(LoginRig Login, GamePlayScreen Screen, MemoryKeymapStore Store, RetailKeyMapSession Session, UserPreferences Prefs) : IDisposable
    {
        public UiKeyboardPage Page => Screen.PanelControllers!.Keyboard!;

        public void Dispose() => Login.Dispose();
    }

    private Rig EnterGame(MemoryKeymapStore? store = null, UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        rig.Run(2.5);
        store ??= new MemoryKeymapStore();
        var prefs = new UserPreferences(log: rig.Log);
        var session = RetailKeyMapSession.FromDats(fixture.Dats, store, rig.Manager.Input, LifestoneHotkeys.Bindings, glitches, rig.Log, rig.Manager.Services.Strings);
        session.Preferences = prefs; // Input.KeymapFile, as the Godot host gives it
        session.LoadAtStartup();
        rig.Manager.Services.KeyMaps = session;
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        handler!.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(1, 1, 0x0013), new PlayerDescriptionMsg { IntProperties = ImmutableDictionary<uint, int>.Empty });
        rig.Frame();
        return new Rig(rig, screen, store, session, prefs);
    }

    private static void OpenKeyboard(Rig r)
    {
        Assert.True(r.Login.Click(r.Screen.Root!.GetChildRecursive(OptionsButton)!));
        r.Login.Frame();
        Assert.True(r.Login.Click(r.Screen.Root.GetChildRecursive(GameplayOptionsButtons.ConfigureKeyboardId)!));
        r.Login.Frame();
        r.Page.FinishBuild();
        r.Login.Frame();
    }

    private static void Key(Rig r, int dik)
    {
        r.Login.Manager.Input.KeyDown(dik);
        r.Login.Manager.Input.KeyUp(dik);
        r.Login.Frame();
    }

    // A keyboard key the live map binds in none of map 4's conflicting maps, found at run time.
    private static int FreeKey(Rig r)
    {
        foreach (var (_, dik) in DirectInputNames.NamesOf(RetailDeviceType.Keyboard))
        {
            var qc = new RetailQualifiedControl(RetailKeyBindings.Keyboard(dik), 0, 3);
            if (dik is > 0x01 and < 0x80 && r.Session.Live.FindConflictingControls(qc, MovementMap).Count == 0 && !LifestoneHotkeys.Bindings.Any(b => b.Control == qc.Control))
            {
                return dik;
            }
        }

        throw new InvalidOperationException("no free key");
    }

    [RequiresLocalDatsFact]
    public void Configure_Keyboard_opens_the_window_and_its_tabs_list_every_user_bindable_action()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        Assert.True(r.Screen.Root!.GetChildRecursive(UiKeyboardPage.WindowId)!.IsShown);
        Assert.Empty(r.Login.Manager.Dialogs.OpenDialogs);
        Assert.DoesNotContain(r.Login.Log.Lines, static l => l.Contains("TODO(g6-options-buttons)", StringComparison.Ordinal));

        var plan = KeyboardConfigRules.Plan(r.Session.Actions);
        Assert.Equal(r.Session.Actions.Actions.Count(static a => a.IsUserBindable), r.Page.Rows.Count);
        foreach (var group in plan)
        {
            var list = r.Page.ListOf(group.ActionClass);
            Assert.NotNull(list);
            Assert.Equal(group.ActionCount + group.Maps.Count, list.Items.Count); // a header per input map and a row per action
        }

        Assert.Equal(6, r.Page.Lists.Count);
        Assert.True(r.Page.RevertButton!.State == UiStateIds.Ghosted); // nothing differs at open
        Assert.Equal(RetailKeyMapSession.DefaultFileName, r.Page.FileLabel!.Text);
        Assert.Equal("acclient.keymap", RetailKeyMapSession.DefaultFileName);

        // A row's key buttons show its current keys by name.
        var row = r.Page.Rows.First(x => x.ActionMapId == MovementMap && x.Current.Count > 0);
        Assert.Equal(r.Page.KeyName(row.Current[0]), row.KeyButtons[0].Text);
        Assert.Equal(3, row.KeyButtons.Count);
    }

    [RequiresLocalDatsFact]
    public void A_left_click_waits_for_a_key_and_its_release_binds_it_and_the_router_fires_the_action()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        var row = r.Page.Rows.First(x => x.ActionMapId == MovementMap && x.Current.Count < 3);
        var free = FreeKey(r);
        Assert.True(r.Login.Click(row.KeyButtons[row.Current.Count]));
        r.Login.Frame();
        Assert.True(r.Page.IsWaitingForKey);
        var wait = Assert.Single(r.Login.Manager.Dialogs.OpenDialogs);
        Assert.Contains(row.Text, Assert.IsType<UiTextElement>(wait.GetChildRecursive(UiDialog.TextElement)).Text, StringComparison.Ordinal);
        Assert.Same(r.Page, r.Login.Manager.Input.KeyHitHandler);

        r.Login.Manager.Input.MouseWheel(1); // an axis: eaten, binds nothing (the window cannot bind the wheel)
        Assert.True(r.Page.IsWaitingForKey);
        var before = r.Session.Version;
        Key(r, free);
        Assert.False(r.Page.IsWaitingForKey);
        Assert.Null(r.Login.Manager.Input.KeyHitHandler);
        Assert.Empty(r.Login.Manager.Dialogs.OpenDialogs);
        Assert.True(r.Session.Version > before);
        Assert.Contains(row.Current, k => k.Control == RetailKeyBindings.Keyboard(free));
        Assert.True(r.Login.Manager.Input.Bindings!.TryFindBestMatch(MovementMap, RetailKeyBindings.Keyboard(free), 0, 1, out var match));
        Assert.Equal(row.ActionId, match.ActionId);
        Assert.Equal(UiStateIds.Normal, r.Page.RevertButton!.State);
    }

    [RequiresLocalDatsFact]
    public void Escape_ends_the_wait_with_nothing_bound()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        var row = r.Page.Rows.First(x => x.ActionMapId == MovementMap);
        var keys = row.Current.ToList();
        Assert.True(r.Login.Click(row.KeyButtons[0]));
        r.Login.Frame();
        Key(r, DikScanCodes.Escape);
        Assert.False(r.Page.IsWaitingForKey);
        Assert.Equal(keys, row.Current);
        Assert.Empty(r.Login.Manager.Dialogs.OpenDialogs);
    }

    [RequiresLocalDatsFact]
    public void A_key_another_movement_action_uses_asks_first_No_keeps_both_and_Yes_moves_it()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        var rows = r.Page.Rows.Where(x => x.ActionMapId == MovementMap && x.Current.Count > 0).ToList();
        var (target, owner) = (rows.First(x => x.Current.Count < 3), rows.First(x => x.Current.Count > 0));
        if (ReferenceEquals(target, owner))
        {
            owner = rows.First(x => !ReferenceEquals(x, target));
        }

        var taken = owner.Current.First(k => k.MetaMode == 0 && r.Session.Live.DeviceTypeOf(k.Control) == RetailDeviceType.Keyboard);
        void Bind()
        {
            Assert.True(r.Login.Click(target.KeyButtons[target.Current.Count]));
            r.Login.Frame();
            Key(r, taken.Control.Semantic);
        }

        Bind();
        var ask = Assert.IsType<UiConfirmationDialog>(Assert.Single(r.Login.Manager.Dialogs.OpenDialogs));
        Assert.Contains(owner.Text, Assert.IsType<UiTextElement>(ask.GetChildRecursive(UiDialog.TextElement)).Text, StringComparison.Ordinal);
        Assert.True(r.Login.Click(ask.GetChildRecursive(UiConfirmationDialog.NoButton)!));
        r.Login.Run(0.3);
        Assert.Contains(taken, owner.Current);
        Assert.DoesNotContain(taken, target.Current);

        Bind();
        Assert.True(r.Login.Click(Assert.Single(r.Login.Manager.Dialogs.OpenDialogs).GetChildRecursive(UiConfirmationDialog.YesButton)!));
        r.Login.Run(0.3);
        Assert.Contains(taken, target.Current);
        Assert.DoesNotContain(taken, owner.Current); // the owner's row refreshed from the live map
        Assert.Equal(target.ActionId, r.Session.Live.ActionOf(taken, MovementMap));
    }

    [RequiresLocalDatsFact]
    public void A_lifestone_key_is_refused_with_the_cant_overwrite_message()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        var row = r.Page.Rows.First(x => x.ActionMapId == MovementMap && x.Current.Count < 3);
        Assert.True(r.Login.Click(row.KeyButtons[row.Current.Count]));
        r.Login.Frame();
        var count = row.Current.Count;
        Key(r, LifestoneHotkeys.ToolsKey);
        var message = Assert.IsType<UiMessageDialog>(Assert.Single(r.Login.Manager.Dialogs.OpenDialogs));
        Assert.Contains("non user-bindable", Assert.IsType<UiTextElement>(message.GetChildRecursive(UiDialog.TextElement)).Text, StringComparison.Ordinal);
        Assert.Equal(count, row.Current.Count);
        Assert.Equal(0, r.Screen.Hotkeys!.ToolsPresses); // Lifestone's fix: the release that opened the message does not go on to the maps (D-S03-5)
    }

    [RequiresLocalDatsFact]
    public void A_right_click_erases_a_key_to_the_placeholder_and_Cancel_restores_it()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        var row = r.Page.Rows.First(x => x.ActionMapId == MovementMap && x.Current.Count > 0);
        var key = row.Current[0];
        Assert.True(r.Login.Click(row.KeyButtons[0], UiMouseButton.Right));
        r.Login.Frame();
        Assert.DoesNotContain(key, row.Current);
        Assert.Equal(KeyboardConfigRules.PlaceholderAction, r.Session.Live.ActionOf(key, MovementMap));
        Assert.Equal(UiStateIds.Normal, r.Page.RevertButton!.State);

        Assert.True(r.Login.Click(r.Page.CancelButton!));
        r.Login.Frame();
        Assert.Contains(key, row.Current);
        Assert.Equal(row.ActionId, r.Session.Live.ActionOf(key, MovementMap));
        Assert.False(r.Screen.Root!.GetChildRecursive(UiKeyboardPage.WindowId)!.IsShown); // Cancel's click action closes the window
        Assert.Equal(0, r.Store.WriteCount);
    }

    [RequiresLocalDatsFact]
    public void OK_writes_the_current_file_once_and_closes_and_a_read_only_file_is_not_written()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        var row = r.Page.Rows.First(x => x.ActionMapId == MovementMap && x.Current.Count > 0);
        Assert.True(r.Login.Click(row.KeyButtons[0], UiMouseButton.Right));
        r.Login.Frame();
        Assert.True(r.Login.Click(r.Page.OkButton!));
        r.Login.Frame();
        Assert.Equal(1, r.Store.WriteCount);
        Assert.NotNull(r.Store.Read(RetailKeyMapSession.DefaultFileName));
        Assert.False(r.Screen.Root!.GetChildRecursive(UiKeyboardPage.WindowId)!.IsShown);
        Assert.Equal(UiStateIds.Ghosted, r.Page.RevertButton!.State);

        // A second session reads the file: the erased key stays on the placeholder, so the defaults do not bring it back.
        var again = RetailKeyMapSession.FromDats(fixture.Dats, r.Store, null, [], UiRetailGlitches.None, r.Login.Log, null);
        again.LoadAtStartup();
        Assert.Equal(r.Session.Live.ToBindings().ToHashSet(), again.Live.ToBindings().ToHashSet()); // the same bindings (the defaults' merge moves exact duplicates to the end, so the order differs, as in retail)
        var placeholder = r.Session.Live.BindingsOf(MovementMap).First(static b => b.Action == KeyboardConfigRules.PlaceholderAction).Control;
        Assert.Equal(KeyboardConfigRules.PlaceholderAction, again.Live.ActionOf(placeholder, MovementMap));

        r.Store.SetReadOnly(RetailKeyMapSession.DefaultFileName, true);
        r.Page.Erase(row, 0);
        r.Page.Ok();
        Assert.IsType<UiMessageDialog>(Assert.Single(r.Login.Manager.Dialogs.OpenDialogs));
        Assert.Equal(1, r.Store.WriteCount);
    }

    [RequiresLocalDatsFact]
    public void Defaults_rebuild_the_live_map_and_every_row_shows_its_defaults()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        var start = r.Session.Live.Clone();
        var row = r.Page.Rows.First(x => x.ActionMapId == MovementMap && x.Current.Count > 0);
        r.Page.Erase(row, 0);
        Assert.False(r.Session.Live.ContentEquals(start));
        Assert.True(r.Login.Click(r.Page.DefaultsButton!));
        r.Login.Frame();
        Assert.True(r.Session.Live.ContentEquals(start));
        Assert.All(r.Page.Rows, x => Assert.Equal(r.Session.Live.FindKeysForAction(x.ActionId, x.ActionMapId), x.Current)); // Lifestone's fix: the rows' defaults are the live defaults
    }

    [RequiresLocalDatsFact]
    public void With_retails_row_defaults_the_quickslot_rows_show_alt_keys_the_live_map_gives_the_chat_windows()
    {
        using var r = EnterGame(glitches: UiRetailGlitches.KeymapDefaults);
        OpenKeyboard(r);
        r.Page.RestoreDefaultValues();
        var odd = r.Page.Rows.Where(x => x.Current.Count != r.Session.Live.FindKeysForAction(x.ActionId, x.ActionMapId).Count).ToList();
        Assert.NotEmpty(odd); // retail's glitch: rows whose defaults the live map refused
        Assert.All(odd, x => Assert.Equal(0x1000000Cu, x.ActionMapId));
    }

    [RequiresLocalDatsFact]
    public void Save_As_writes_a_file_that_Load_lists_and_loads()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        r.Page.SaveKeymap("mine", confirm: true);
        Assert.Equal("mine.keymap", r.Session.CurrentFileName);
        Assert.Equal("mine.keymap", r.Page.FileLabel!.Text);
        Assert.Equal("mine.keymap", r.Prefs.GetText(PreferenceTable.KeymapFile));
        r.Page.SaveKeymap("mine.keymap", confirm: true); // exists: asks
        Assert.IsType<UiConfirmationDialog>(Assert.Single(r.Login.Manager.Dialogs.OpenDialogs));
        Assert.True(r.Login.Click(Assert.Single(r.Login.Manager.Dialogs.OpenDialogs).GetChildRecursive(UiConfirmationDialog.YesButton)!));
        r.Login.Run(0.3);
        Assert.Equal(2, r.Store.WriteCount);

        r.Page.OpenLoadDialog();
        var load = Assert.IsType<UiConfirmationMenuDialog>(Assert.Single(r.Login.Manager.Dialogs.OpenDialogs));
        Assert.True(r.Login.Click(load.GetChildRecursive(UiConfirmationMenuDialog.OkButton)!));
        r.Login.Run(0.3);
        r.Page.FinishBuild();
        Assert.Equal("mine.keymap", r.Session.CurrentFileName);
        Assert.True(r.Page.IsBuilt);
    }

    [RequiresLocalDatsFact]
    public void Mouse_turning_binds_the_wheel_to_zoom_before_the_window_opened_and_prints_a_line_a_row()
    {
        using var r = EnterGame();
        Assert.True(r.Login.Click(r.Screen.Root!.GetChildRecursive(OptionsButton)!));
        r.Login.Frame();
        Assert.True(r.Login.Click(r.Screen.Root.GetChildRecursive(GameplayOptionsButtons.MouseTurningId)!));
        r.Login.Frame();
        var buttons = r.Screen.PanelControllers!.GameplayButtons!;
        Assert.Equal(1, buttons.MouseTurningPresses);
        Assert.Equal(2, buttons.LastMouseTurningLines.Count);
        var up = KeyboardConfigRules.Wheel(r.Session.Live, up: true)!.Value;
        var down = KeyboardConfigRules.Wheel(r.Session.Live, up: false)!.Value;
        Assert.Equal(new RetailQualifiedControl(up, 0, 3), r.Session.Live.FindKeysForAction(KeyboardConfigRules.ZoomInAction, KeyboardConfigRules.MouseTurningInputMap)[0]);
        Assert.Equal(new RetailQualifiedControl(down, 0, 3), r.Session.Live.FindKeysForAction(KeyboardConfigRules.ZoomOutAction, KeyboardConfigRules.MouseTurningInputMap)[0]);
        Assert.True(r.Login.Manager.Input.Bindings!.TryFindBestMatch(KeyboardConfigRules.MouseTurningInputMap, up, 0, 1, out var match));
        Assert.Equal(KeyboardConfigRules.ZoomInAction, match.ActionId);
        Assert.Contains(r.Login.Log.Lines, static l => l.Contains("TODO(s03-mouse-turning-lines)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Help_files_answers_with_its_message()
    {
        using var r = EnterGame();
        Assert.True(r.Login.Click(r.Screen.Root!.GetChildRecursive(OptionsButton)!));
        r.Login.Frame();
        var buttons = r.Screen.PanelControllers!.GameplayButtons!;
        Assert.True(r.Login.Click(r.Screen.Root.GetChildRecursive(GameplayOptionsButtons.HelpFilesId)!));
        r.Login.Frame();
        var dialog = Assert.IsType<UiMessageDialog>(Assert.Single(r.Login.Manager.Dialogs.OpenDialogs));
        Assert.Equal(RetailHelp.Text, Assert.IsType<UiTextElement>(dialog.GetChildRecursive(UiDialog.TextElement)).Text);
        Assert.True(r.Login.Click(dialog.GetChildRecursive(UiMessageDialog.OkButton)!));
        r.Login.Run(0.3);
        Assert.Equal(1, buttons.HelpRequests);
        Assert.Single(r.Login.Log.Lines, static l => l.Contains("placeholder: Help (action 0x7B", StringComparison.Ordinal)); // the one help answer character creation gives too
    }

    // Lifestone's addition: retail's Urgent Assistance and Report Abuse ShellExecute Turbine's support web page (gmGameplayOptionsUI::ListenToElementMessage 0x0049E390), which is gone.
    [RequiresLocalDatsTheory]
    [InlineData(GameplayOptionsButtons.UrgentAssistanceId, SupportPageRules.AssistancePage)]
    [InlineData(GameplayOptionsButtons.ReportAbuseId, SupportPageRules.AbusePage)]
    public void A_support_button_opens_its_in_game_support_page_in_place_of_the_options(uint button, uint page)
    {
        using var r = EnterGame();
        Assert.True(r.Login.Click(r.Screen.Root!.GetChildRecursive(OptionsButton)!));
        r.Login.Frame();
        var host = r.Screen.PanelHost!;
        Assert.Equal(GameOptionsPanel.PanelId, host.CurrentPanel);
        var buttons = r.Screen.PanelControllers!.GameplayButtons!;
        Assert.True(r.Login.Click(r.Screen.Root.GetChildRecursive(button)!));
        r.Login.Frame();

        Assert.Equal(1, buttons.SupportRequests);
        Assert.Equal(page, buttons.LastSupportPage);
        Assert.Equal(page, host.CurrentPanel);
        Assert.True(host.IsOpen);
        Assert.True(host.ElementFor(page)!.Visible);
        Assert.False(host.ElementFor(GameOptionsPanel.PanelId)!.Visible);
        Assert.Empty(r.Login.Manager.Dialogs.OpenDialogs);
        Assert.DoesNotContain(r.Login.Log.Lines, static l => l.Contains("TODO(s03-support", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Exit_Game_asks_nothing_and_queues_the_epilogue()
    {
        using var r = EnterGame();
        Assert.True(r.Login.Click(r.Screen.Root!.GetChildRecursive(OptionsButton)!));
        r.Login.Frame();
        Assert.True(r.Login.Click(r.Screen.Root.GetChildRecursive(0x10000617)!));
        r.Login.Run(0.3);
        Assert.Equal(UiModes.Epilogue, r.Login.Flow.CurrentMode);
        Assert.Equal(1, r.Login.Host.Exits);
        Assert.Equal(1, r.Screen.Logout!.ExitConfirmed);
    }
    [RequiresLocalDatsFact]
    public void The_rows_build_over_frames_from_the_shown_tab_at_most_a_frames_worth_each_frame()
    {
        using var r = EnterGame();
        Assert.True(r.Login.Click(r.Screen.Root!.GetChildRecursive(OptionsButton)!));
        r.Login.Frame();
        Assert.True(r.Login.Click(r.Screen.Root.GetChildRecursive(GameplayOptionsButtons.ConfigureKeyboardId)!));
        Assert.False(r.Page.IsBuilt);
        var shownList = r.Page.Lists.First(l => l.List.IsShown).List;
        var counts = new List<int>();
        for (var i = 0; i < 200 && !r.Page.IsBuilt; i++)
        {
            r.Login.Frame();
            counts.Add(r.Page.Rows.Count);
        }

        Assert.True(r.Page.IsBuilt, $"rows={r.Page.Rows.Count} counts={string.Join(',', counts.Take(8))}");
        Assert.True(counts.Count > 2); // the build spans frames
        var steps = counts.Zip(counts.Skip(1), static (a, b) => b - a).Prepend(counts[0]).ToList();
        Assert.All(steps, static s => Assert.InRange(s, 0, UiKeyboardPage.RowsPerFrame));
        Assert.True(shownList.Items.Count > 0);
        var firstRow = r.Page.Rows[0];
        Assert.Contains(shownList.Items, item => ReferenceEquals(item, firstRow) || ReferenceEquals(item.GetChildRecursive(firstRow.ElementId), firstRow)); // the shown tab's rows come first

        var built = r.Page.Rows.Count;
        r.Login.Frame();
        Assert.Equal(built, r.Page.Rows.Count); // the frame listener is gone: nothing more is built
    }

    [RequiresLocalDatsFact]
    public void An_edit_while_the_rows_build_finishes_the_build_first_so_Cancel_still_restores_the_start()
    {
        using var r = EnterGame();
        Assert.True(r.Login.Click(r.Screen.Root!.GetChildRecursive(OptionsButton)!));
        r.Login.Frame();
        Assert.True(r.Login.Click(r.Screen.Root.GetChildRecursive(GameplayOptionsButtons.ConfigureKeyboardId)!));
        r.Login.Frame();
        Assert.False(r.Page.IsBuilt);
        var row = r.Page.Rows.FirstOrDefault(x => x.Current.Count < 3) ?? r.Page.Rows[0];
        var start = r.Session.Live.Clone();
        var free = FreeKey(r);
        Assert.True(r.Page.BeginBinding(row, row.Current.Count));
        Assert.True(r.Page.IsBuilt); // the edit finished the build
        Key(r, free);
        Assert.Contains(row.Current, k => k.Control == RetailKeyBindings.Keyboard(free));

        r.Page.RestoreSavedValues();
        foreach (var other in r.Page.Rows)
        {
            Assert.True(r.Session.Live.FindKeysForAction(other.ActionId, other.ActionMapId).ToHashSet().SetEquals(start.FindKeysForAction(other.ActionId, other.ActionMapId)));
        }
    }

    [RequiresLocalDatsFact]
    public void Load_makes_its_file_the_next_starts_and_a_file_listing_the_mouse_first_keeps_the_devices()
    {
        using var r = EnterGame();
        OpenKeyboard(r);
        r.Page.SaveKeymap("mine", confirm: false);
        Assert.Equal("mine.keymap", r.Prefs.GetText(PreferenceTable.KeymapFile));
        r.Page.SaveKeymap("Mine.KEYMAP", confirm: false);
        Assert.Contains("Mine.KEYMAP.keymap", r.Store.List()); // the extension test is case-sensitive, as retail's strcmp

        r.Session.Load(RetailKeyMapSession.DefaultFileName);
        Assert.Equal(RetailKeyMapSession.DefaultFileName, r.Prefs.GetText(PreferenceTable.KeymapFile));
        r.Session.Load("mine.keymap");
        Assert.Equal("mine.keymap", r.Prefs.GetText(PreferenceTable.KeymapFile)); // gmClient::InitKeymap assigns the preference
        Assert.Contains("[Input]", r.Prefs.Format(), StringComparison.Ordinal);
        Assert.Contains("KeymapFile=mine.keymap", r.Prefs.Format(), StringComparison.Ordinal); // UserPreferences.ini keeps it, under retail's section and key

        // A restart reads the preferences file and loads the chosen file.
        var prefsAgain = new UserPreferences(log: r.Login.Log);
        prefsAgain.Load(r.Prefs.Format());
        var restart = RetailKeyMapSession.FromDats(fixture.Dats, r.Store, null, LifestoneHotkeys.Bindings, UiRetailGlitches.None, r.Login.Log, r.Login.Manager.Services.Strings);
        restart.Preferences = prefsAgain;
        restart.LoadAtStartup();
        Assert.Equal("mine.keymap", restart.CurrentFileName);

        // Swap the Devices lines and every binding's device index: the merge maps them back by GUID, so the keyboard stays device 0.
        var text = r.Session.FormatLive();
        var swapped = text.Replace("Keyboard [ GUID_SysKeyboard ] Mouse [ GUID_SysMouse ]", "Mouse [ GUID_SysMouse ] Keyboard [ GUID_SysKeyboard ]", StringComparison.Ordinal)
            .Replace("[ 0 DIK_", "[ X DIK_", StringComparison.Ordinal).Replace("[ 1 DIMOFS_", "[ 0 DIMOFS_", StringComparison.Ordinal).Replace("[ X DIK_", "[ 1 DIK_", StringComparison.Ordinal);
        Assert.NotEqual(text, swapped);
        r.Store.Write("swapped.keymap", swapped);
        r.Session.Load("swapped.keymap");
        Assert.Empty(r.Session.LastProblems);
        Assert.Equal(RetailDeviceType.Keyboard, r.Session.Live.Devices[0].Type);
        Assert.Equal(RetailDeviceType.Mouse, r.Session.Live.Devices[1].Type);
        var forward = r.Session.Live.BindingsOf(MovementMap).First(b => b.Control.Control.DeviceIndex == RetailKeyBindings.KeyboardDevice);
        Assert.True(r.Login.Manager.Input.Bindings!.TryFindBestMatch(MovementMap, forward.Control.Control, forward.Control.MetaMode, 1, out _));
    }

    [RequiresLocalDatsFact]
    public void The_gameplay_buttons_let_go_of_the_router_when_disposed_and_the_window_disposes_them_with_the_shell()
    {
        using var r = EnterGame();
        var buttons = r.Screen.PanelControllers!.GameplayButtons!;
        r.Login.Manager.Input.FireAction(0x10000009, GameplayOptionsButtons.OpenHelpAction);
        Assert.Equal(1, buttons.HelpRequests);
        buttons.Dispose();
        r.Login.Manager.Input.FireAction(0x10000009, GameplayOptionsButtons.OpenHelpAction);
        Assert.Equal(1, buttons.HelpRequests); // the router no longer reaches it, though its page still stands

        var owned = new Owned();
        r.Page.DisposeWithShell(owned);
        r.Login.Manager.DeleteElement(r.Screen.Root!);
        Assert.True(owned.Disposed);
    }

    private sealed class Owned : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}

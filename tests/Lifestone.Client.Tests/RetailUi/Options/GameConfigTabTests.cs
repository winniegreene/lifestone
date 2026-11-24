using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Options;

/// <summary>The Config tab's rules (docs/retail-ui.md section 21.8.1), without the dats.</summary>
public sealed class ConfigPageRulesTests
{
    [Fact]
    public void The_page_lists_27_options_under_6_headers_with_a_separator_after_each_section()
    {
        Assert.Equal(39, ConfigPageRules.Rows.Count);
        Assert.Equal(27, ConfigPageRules.OptionCount);
        Assert.Equal(6, ConfigPageRules.Rows.Count(static r => r.Kind == ConfigRowKind.Header));
        Assert.Equal(6, ConfigPageRules.Rows.Count(static r => r.Kind == ConfigRowKind.Separator));
        Assert.Equal(ConfigRowKind.Separator, ConfigPageRules.Rows[^1].Kind);
        Assert.All(ConfigPageRules.Rows.Where(static r => r.Preference.Length != 0), static r => Assert.NotNull(PreferenceTable.Find(r.Preference)));
        var stiffness = ConfigPageRules.Rows.Single(static r => r.Preference == "Camera.Stiffness");
        Assert.Equal((ConfigRowKind.SliderLabelled, (object)0.45f, "ID_Graphics_Value_Soft", "ID_Graphics_Value_Hard"), (stiffness.Kind, stiffness.Default!, stiffness.MinToken, stiffness.MaxToken)); // 0x3EE66666
        Assert.Equal(ConfigRowKind.Slider, ConfigPageRules.Rows.Single(static r => r.Preference == "Input.MouseLookSensitivity").Kind); // template 3: no labels
        var resolution = ConfigPageRules.Rows.Single(static r => r.Preference == "Display.Resolution");
        Assert.True(resolution.Confirm);
        Assert.False(resolution.FromUi);
    }

    [Fact]
    public void The_mouse_turning_lines_name_each_new_value_or_retail_s_0_95_for_all()
    {
        var adjustment = ConfigPageRules.MouseTurning[1];
        Assert.Equal("from 41.000000 to 50.000000.", ConfigPageRules.MouseTurningLine("from %f to %f.", adjustment, 41f, retailText: false));
        Assert.Equal("from 41.000000 to 0.950000.", ConfigPageRules.MouseTurningLine("from %f to %f.", adjustment, 41f, retailText: true)); // glitch G3
        Assert.Equal("a toggle line", ConfigPageRules.MouseTurningLine("a toggle line", ConfigPageRules.MouseTurning[4], false, false));
    }

    [Fact]
    public void The_high_resolution_message_asks_when_the_saved_or_applied_texture_detail_is_very_high()
    {
        Assert.True(ConfigPageRules.AsksHighResChange("Render.LandscapeTextureDetail", 2, 0));
        Assert.True(ConfigPageRules.AsksHighResChange("Render.EnvironmentTextureDetail", 0, 1));
        Assert.True(ConfigPageRules.AsksHighResChange("Render.LandscapeTextureDetail", 0, 0)); // Reset or the hide revert from a saved VeryHigh
        Assert.False(ConfigPageRules.AsksHighResChange("Render.LandscapeTextureDetail", 2, 1)); // Medium saved, High picked
        Assert.False(ConfigPageRules.AsksHighResChange("Render.TextureFiltering", 0, 0));
    }
}

/// <summary>
/// The Config tab over the real layout (<see cref="GameConfigTab"/>; docs/retail-ui.md section 21.8.1), through the shell the game builds (the seam <c>GamePanels.S02.cs</c>): its rows, the widgets' live
/// changes, Apply, Reset, Defaults, the revert on hide, the resolution's confirmation, the high-resolution message, the mouse turning defaults and an outside change.
/// </summary>
public sealed class GameConfigTabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private sealed class FakeText : IMouseTurningText
    {
        public string? Template(string preference) => preference is "Camera.Stiffness" or "Camera.AdjustmentSpeed" or "Input.MouseLookSensitivity" ? preference + " %f -> %f" : preference + " toggled";
    }

    private sealed class Chat : IUiNoticeSink
    {
        public List<(int Type, string Text)> Lines { get; } = [];

        public void DisplayStringInfo(int textType, in UiStringRef text) => Lines.Add((textType, text.Literal ?? string.Empty));
    }

    private sealed class Rig(LoginRig login, GamePlayScreen screen, UserPreferences prefs, MemoryScreenLayoutStore store) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public UserPreferences Prefs { get; } = prefs;

        public MemoryScreenLayoutStore Store { get; } = store;

        public GameConfigTab Tab => Assert.Single(screen.PanelControllers!.ControllersOf(GameOptionsPanel.PanelId).OfType<GameConfigTab>());

        public GamePlayScreen Screen => screen;

        public UiConfigPage Page => Tab.Page;

        public UiElement Options => screen.PanelHost!.ElementFor(GameOptionsPanel.PanelId)!;

        public void Dispose() => Login.Dispose();

        public void OpenTab()
        {
            if (!Options.IsShown)
            {
                Assert.True(screen.PanelHost!.Toggle(GameOptionsPanel.PanelId));
                Login.Frame();
            }

            Assert.True(Login.Click(Options.GetChildRecursive(UiConfigPage.TabButtonId)!));
            Login.Frame();
            Assert.True(Page.IsShown);
        }

        public void ClosePage()
        {
            Assert.True(screen.PanelHost!.Toggle(GameOptionsPanel.PanelId));
            Login.Frame();
            Assert.False(Page.IsShown);
        }

        public void Answer(uint context, bool yes)
        {
            var dialog = Assert.IsAssignableFrom<UiDialog>(Login.Dialog(context));
            Assert.True(Login.Click(dialog.GetChildRecursive(yes ? UiConfirmationDialog.YesButton : UiConfirmationDialog.NoButton)!));
            Login.Frame();
        }
    }

    private Rig Enter(Action<UserPreferences>? before = null, IMouseTurningText? mouseTurningText = null)
    {
        var login = new LoginRig(fixture, liveGame: true);
        var store = new MemoryScreenLayoutStore();
        var prefs = new UserPreferences(log: login.Log) { Store = store, DisplayModeChoices = [(800, 600), (1024, 768), (1280, 720)] };
        prefs.Initialize("Display.Resolution", DisplayModes.Pack(800, 600));
        prefs.Initialize("Display.FullScreen", false);
        before?.Invoke(prefs);
        login.Manager.Services.Preferences = prefs;
        login.Manager.Services.MouseTurningText = mouseTurningText ?? new FakeText();
        login.Run(2.5);
        login.Flow.QueueUIMode(UiModes.GamePlay);
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameOptionsPanel.PanelId).OfType<GameConfigTab>().Any() == true, 5), "the Config tab was not built: " + string.Join(" | ", login.Log.Lines.Where(static l => l.Contains("gmConfigUI", StringComparison.Ordinal))));
        return new Rig(login, screen, prefs, store);
    }

    [RequiresLocalDatsFact]
    public void The_tab_lists_retail_s_39_rows_and_27_options_with_the_live_values_and_apply_and_reset_ghosted()
    {
        using var rig = Enter(p => p.Set("Sound.SoundVolume", 0.25f, false));
        rig.OpenTab();
        Assert.Equal(39, rig.Tab.Rows.Count);
        Assert.Equal(27, rig.Page.Options.Count);
        Assert.Equal(UiStateIds.Ghosted, rig.Page.ApplyButton!.State);
        Assert.Equal(UiStateIds.Ghosted, rig.Page.ResetButton!.State);
        Assert.Equal(0.25f, rig.Page.SliderOf("Sound.SoundVolume")!.Position, 3); // the reload drew the live value, not the template's 0.5
        Assert.Equal((0.35f - 0.2857143f) / (1f - 0.2857143f), rig.Page.SliderOf("Camera.Stiffness")!.Position, 3);
        Assert.True(rig.Page.ToggleOf("Sound.SoundDisabled")!.Current);
        Assert.Equal("800x600", rig.Page.MenuOf("Display.Resolution")!.ListBox!.SelectedItem is { } row ? ((Lifestone.Client.RetailUi.Text.UiTextElement)row).Text : null);
    }

    [RequiresLocalDatsFact]
    public void A_slider_applies_at_once_reset_restores_it_and_apply_writes_the_file()
    {
        using var rig = Enter();
        rig.OpenTab();
        var volume = rig.Page.SliderOf("Sound.SoundVolume")!;
        volume.SetScrollbarPosition(0.5f); // the slider's own position message
        Assert.Equal(0.5f, rig.Prefs.GetFloat("Sound.SoundVolume"), 3);
        Assert.Equal(UiStateIds.Normal, rig.Page.ApplyButton!.State);

        Assert.True(rig.Login.Click(rig.Page.ResetButton!));
        Assert.Equal(1f, rig.Prefs.GetFloat("Sound.SoundVolume"));
        Assert.Equal(1f, volume.Position);
        Assert.Equal(UiStateIds.Ghosted, rig.Page.ApplyButton.State);

        var stiffness = rig.Page.SliderOf("Camera.Stiffness")!;
        stiffness.SetScrollbarPosition(0.5f);
        Assert.Null(rig.Store.Read(UserPreferences.FileName));
        Assert.True(rig.Login.Click(rig.Page.ApplyButton));
        Assert.Contains("[Camera]\r\nStiffness=" + rig.Prefs.GetFloat("Camera.Stiffness").ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), rig.Store.Read(UserPreferences.FileName), StringComparison.Ordinal);
        Assert.False(rig.Page.Changed);
    }

    [RequiresLocalDatsFact]
    public void Each_apply_saves_the_shell_s_waiting_character_options_as_every_player_option_page_does()
    {
        using var rig = Enter();
        Assert.Same(rig.Screen.Options, rig.Tab.CharacterOptions); // PlayerOptionPage::SaveCurrentValues (0x004F3370) calls CPlayerModule::SaveToServer(false)
        rig.OpenTab();
        rig.Page.SliderOf("Sound.SoundVolume")!.SetScrollbarPosition(0.5f);
        Assert.True(rig.Login.Click(rig.Page.ApplyButton!));
        Assert.False(rig.Screen.Options!.Unsaved);
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("GameAction 0x01A1", StringComparison.Ordinal)); // nothing waited: nothing is sent
    }

    [RequiresLocalDatsFact]
    public void Closing_the_page_undoes_what_was_not_applied()
    {
        using var rig = Enter();
        rig.OpenTab();
        rig.Page.SliderOf("Render.FieldOfView")!.SetScrollbarPosition(1f);
        Assert.Equal(160f, rig.Prefs.GetFloat("Render.FieldOfView"));
        rig.ClosePage();
        Assert.Equal(90f, rig.Prefs.GetFloat("Render.FieldOfView"));
    }

    [RequiresLocalDatsFact]
    public void Defaults_sets_gmconfigui_s_values_without_a_todo()
    {
        using var rig = Enter();
        rig.OpenTab();
        Assert.True(rig.Login.Click(rig.Page.DefaultsButton!));
        Assert.Equal((0.45f, 40f, 0.55f, false), (rig.Prefs.GetFloat("Camera.Stiffness"), rig.Prefs.GetFloat("Camera.AdjustmentSpeed"), rig.Prefs.GetFloat("Input.MouseLookSensitivity"), rig.Prefs.GetBool("Render.AutomaticDegrades")));
        Assert.Equal(0x03200258u, rig.Prefs.GetChoice("Display.Resolution"));
        Assert.Equal(0, rig.Page.MenuOf("Display.Resolution")!.Confirmations); // Defaults never asks
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(config-defaults", StringComparison.Ordinal) || l.Contains("TODO(config-display-modes)", StringComparison.Ordinal));
        Assert.True(rig.Login.Click(rig.Page.ResetButton!));
        Assert.Equal(0.35f, rig.Prefs.GetFloat("Camera.Stiffness"));
    }

    [RequiresLocalDatsFact]
    public void The_mouse_turning_lines_come_from_the_exe_text_at_gmConfigUI_s_six_addresses()
    {
        // Invented lines at the six addresses SetMouseTurningDefaults (11.6096 0x0049EB70) pushes; the user's exe gives the real ones at run time (RetailExeTextTests).
        var lines = ConfigPageRules.MouseTurning.ToDictionary(static r => ExeMouseTurningText.AddressOf(r.Preference)!.Value, static r => r.Value is float ? r.Preference + " was %f, now %f" : r.Preference + " flipped");
        using var rig = Enter(mouseTurningText: new ExeMouseTurningText(() => RetailExeText.From(lines)));
        var chat = new Chat();
        rig.Page.Chat = chat;
        rig.Login.Manager.BroadcastGlobalMessage(ConfigPageRules.MouseTurningMessage, 0);
        Assert.Equal(6, lines.Count);
        Assert.Equal(6, chat.Lines.Count);
        Assert.Equal(6, rig.Page.MouseTurningLines); // the play check reports this count
        Assert.Equal("Camera.AdjustmentSpeed was 41.000000, now 50.000000", chat.Lines[1].Text);
        Assert.Equal("Input.UseMouseTurning flipped", chat.Lines[5].Text);
        Assert.Null(ExeMouseTurningText.AddressOf("Sound.SoundVolume"));
        Assert.Null(new ExeMouseTurningText(() => RetailExeText.Missing("no exe")).Template("Camera.Stiffness")); // a read that found nothing: no line
    }

    [RequiresLocalDatsFact]
    public void The_mouse_turning_message_sets_retail_s_six_values_says_each_and_commits()
    {
        using var rig = Enter();
        var chat = new Chat();
        rig.Page.Chat = chat;
        rig.Login.Manager.BroadcastGlobalMessage(ConfigPageRules.MouseTurningMessage, 0);
        Assert.Equal((0.95f, 50f, 0.7f, false, true, true), (rig.Prefs.GetFloat("Camera.Stiffness"), rig.Prefs.GetFloat("Camera.AdjustmentSpeed"), rig.Prefs.GetFloat("Input.MouseLookSensitivity"), rig.Prefs.GetBool("Camera.AlignToSlope"), rig.Prefs.GetBool("Input.InvertMouseLookYAxis"), rig.Prefs.GetBool("Input.UseMouseTurning")));
        Assert.Equal(6, chat.Lines.Count);
        Assert.All(chat.Lines, static l => Assert.Equal(7, l.Type));
        Assert.Equal("Camera.AdjustmentSpeed 41.000000 -> 50.000000", chat.Lines[1].Text);
        Assert.Equal(1, rig.Page.Commits);
        Assert.NotNull(rig.Store.Read(UserPreferences.FileName));
        Assert.False(rig.Page.Changed);
    }

    [RequiresLocalDatsFact]
    public void A_new_resolution_asks_on_the_second_frame_no_puts_it_back_and_yes_commits_the_page()
    {
        using var rig = Enter();
        rig.OpenTab();
        var menu = rig.Page.MenuOf("Display.Resolution")!;
        var opened = new List<uint>();
        rig.Login.Manager.Dialogs.DialogOpened += d => opened.Add(d.Context);

        menu.Choose(1);
        Assert.Equal(DisplayModes.Pack(1024, 768), rig.Prefs.GetChoice("Display.Resolution")); // applied at once
        Assert.Empty(opened);
        rig.Login.Frame();
        Assert.Empty(opened); // the first frame
        rig.Login.Frame();
        var first = Assert.Single(opened);
        menu.Choose(2); // refused while the question is open
        Assert.Equal(DisplayModes.Pack(1024, 768), rig.Prefs.GetChoice("Display.Resolution"));
        rig.Answer(first, yes: false);
        Assert.Equal(DisplayModes.Pack(800, 600), rig.Prefs.GetChoice("Display.Resolution"));

        rig.Page.SliderOf("Sound.SoundVolume")!.SetScrollbarPosition(0.5f); // another change, not applied
        menu.Choose(2);
        rig.Login.Frame();
        rig.Login.Frame();
        rig.Answer(opened[^1], yes: true);
        Assert.Equal(DisplayModes.Pack(1280, 720), rig.Prefs.GetChoice("Display.Resolution"));
        Assert.False(rig.Page.Changed); // the confirmed change committed the whole page
        Assert.Equal(UiStateIds.Ghosted, rig.Page.ApplyButton!.State);
        Assert.Contains("SoundVolume=0.50", rig.Store.Read(UserPreferences.FileName), StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void The_high_resolution_message_follows_the_saved_value_as_retail_s_does()
    {
        using var rig = Enter();
        rig.OpenTab();
        var menu = rig.Page.MenuOf("Render.LandscapeTextureDetail")!;
        menu.Choose(4); // VeryHigh (value 0), Medium saved: asks
        Assert.Equal(1, rig.Page.HighResMessages);
        menu.Choose(3); // High: the saved value is still Medium, so no message
        Assert.Equal(1, rig.Page.HighResMessages);
        menu.Choose(4);
        Assert.True(rig.Login.Click(rig.Page.ApplyButton!)); // VeryHigh saved
        menu.Choose(3); // from a saved VeryHigh: asks
        Assert.Equal(3, rig.Page.HighResMessages);
        Assert.True(rig.Login.Click(rig.Page.ResetButton!)); // the revert asks too
        Assert.Equal(4, rig.Page.HighResMessages);
    }

    [RequiresLocalDatsFact]
    public void A_disabled_sound_ghosts_its_slider_which_then_takes_no_change_and_an_outside_change_shows_at_once()
    {
        using var rig = Enter(p => p.Set("Sound.AmbientSoundDisabled", false, false));
        rig.OpenTab();
        var ambient = (UiOptionCheckboxSlider)rig.Page.OptionOf("Sound.AmbientSoundDisabled")!;
        Assert.True(ambient.Slider!.Ghosted); // the refresh set it (the G4 fix)
        ambient.Slider.SetScrollbarPosition(0.2f);
        Assert.Equal(1f, rig.Prefs.GetFloat("Sound.AmbientSoundVolume"));

        Assert.True(rig.Login.Click(ambient.Toggle!.Box));
        Assert.True(rig.Prefs.GetBool("Sound.AmbientSoundDisabled"));
        Assert.False(ambient.Slider.Ghosted);

        rig.Prefs.Set("Render.FieldOfView", 120f, false); // another writer
        Assert.Equal((120f - 10f) / 150f, rig.Page.SliderOf("Render.FieldOfView")!.Position, 3);
    }

    [RequiresLocalDatsFact]
    public void With_retail_s_slider_state_the_refresh_leaves_a_disabled_sound_s_slider_live()
    {
        using var rig = Enter(p => p.Set("Sound.AmbientSoundDisabled", false, false));
        var ambient = (UiOptionCheckboxSlider)rig.Page.OptionOf("Sound.AmbientSoundDisabled")!;
        ambient.RetailSliderState = true;
        ambient.Slider!.SetState(UiStateIds.Normal);
        ambient.Refresh();
        Assert.False(ambient.Slider.Ghosted);
    }

    [RequiresLocalDatsFact]
    public void The_chat_tab_s_bitfield_list_lists_its_children_and_a_click_toggles_one_mask()
    {
        using var rig = Enter();
        var list = Assert.IsType<UiOptionCheckboxBitfield64>(rig.Login.Manager.CreateDetachedElement(0x2100002B, 0x10000520));
        ulong value = 0b101;
        var source = new Source("Chat.Window1", () => value, v => value = v);
        list.Bind(source, 0);
        list.AddChild(0b001, "x", "x");
        list.AddChild(0b010, "y", "y");
        list.AddChild(0b100, "z", "z");
        list.CreateChildren();
        list.SaveCurrentValue();
        list.Refresh();
        Assert.Equal(3, list.ChildButtons.Count);
        Assert.Equal([true, false, true], list.ChildButtons.Select(static b => b.Highlighted));
        Assert.True(list.ChildButtons[1].TryGetIntegerProperty(UiOptionCheckboxBitfield64.ChildIndexProperty, out var index) && index == 1);

        list.ChildButtons[1].BroadcastElementMessage(UiMessageIds.ButtonClick);
        Assert.Equal(0b111UL, value);
        Assert.True(list.Changed);
        list.RestoreSavedValue();
        Assert.Equal(0b101UL, value);
    }

    [RequiresLocalDatsFact]
    public void Every_token_the_tab_and_its_dialogs_use_is_in_the_dats()
    {
        using var rig = Enter();
        rig.OpenTab();
        var strings = rig.Login.Manager.Services.Strings!;
        var tokens = new List<(uint Table, string Token)>();
        foreach (var def in PreferenceTable.All.Where(static d => d.LabelToken.Length != 0))
        {
            tokens.Add((PreferenceTable.StringTableEnum, def.LabelToken));
            tokens.Add((PreferenceTable.StringTableEnum, def.TooltipToken));
            tokens.AddRange(def.MenuTokens.Select(static t => (PreferenceTable.StringTableEnum, t)));
        }

        foreach (var row in ConfigPageRules.Rows)
        {
            tokens.AddRange(new[] { row.Token, row.MinToken, row.MaxToken }.Where(static t => t.Length != 0).Select(static t => (PreferenceTable.StringTableEnum, t)));
        }

        tokens.Add((PreferenceTable.DialogTableEnum, "ID_Option_ConfirmChange"));
        tokens.Add((PreferenceTable.DialogTableEnum, "ID_Option_HighResChange"));
        var missing = tokens.Where(t => !(strings.TryReference(t.Table, t.Token, out var reference) && strings.Exists(reference))).Select(static t => t.Token).ToList();
        Assert.Empty(missing);
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(config-option-strings)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_wrong_token_is_not_drawn_and_logs_its_todo_once()
    {
        using var rig = Enter();
        Assert.False(UiOptionDialogs.TryLabel(rig.Login.Manager, "ID_Graphics_Value_Bilinear", out _)); // the wrong token the filtering menu once used
        Assert.False(UiOptionDialogs.TryLabel(rig.Login.Manager, "ID_Graphics_Value_Bilinear", out _));
        Assert.Single(rig.Login.Log.Lines, static l => l.Contains("ID_Graphics_Value_Bilinear", StringComparison.Ordinal) && l.Contains("TODO(config-option-strings)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Re_selecting_the_current_resolution_asks_as_retail_does()
    {
        using var rig = Enter();
        rig.OpenTab();
        var menu = rig.Page.MenuOf("Display.Resolution")!;
        Assert.True(menu.Apply(userRequested: true)); // the player's selection of 800x600, the value already set
        rig.Login.Frame();
        rig.Login.Frame();
        Assert.Equal(1, menu.Confirmations); // UIOption_Menu::HandleDialogAndNotices tests only the request and the confirm flag
    }

    [RequiresLocalDatsFact]
    public void With_retail_s_stale_rows_an_outside_change_waits_for_the_next_reload()
    {
        using var rig = Enter();
        rig.OpenTab();
        rig.Tab.RetailStaleRows = true;
        var fov = rig.Page.SliderOf("Render.FieldOfView")!;
        var before = fov.Position;
        rig.Prefs.Set("Render.FieldOfView", 120f, false);
        Assert.Equal(before, fov.Position);
        rig.Page.ReloadOptions();
        Assert.Equal((120f - 10f) / 150f, fov.Position, 3);
    }

    [RequiresLocalDatsFact]
    public void The_bitfield_box_sets_and_clears_its_mask_and_keeps_the_source_s_other_bits()
    {
        using var rig = Enter();
        var row = rig.Login.Manager.CreateDetachedElement(0x2100002B, 0x10000218)!; // the toggle row's template; its box 0x10000219 is a boolean button
        var template = row.GetChildRecursive(0x10000219)!;
        var box = new UiOptionCheckboxBitfield(new UiElementInit(rig.Login.Manager, template.Layout, template.Desc));
        uint value = 0b1001;
        var source = new Source32("Chat.Filter", () => value, v => value = v);
        box.Bind(source, 0b0010, defaultValue: false);
        box.SaveCurrentValue();
        Assert.False(box.Current);

        Click(box);
        Assert.Equal(0b1011u, value);
        Assert.True(box.Changed);
        box.RestoreSavedValue(); // Reset
        Assert.Equal(0b1001u, value);
        Assert.False(box.Changed);

        value = 0b1111; // another writer sets the mask
        box.Follow("Chat.Filter");
        Assert.True(box.Current);
        Click(box);
        Assert.Equal(0b1101u, value);
        box.RestoreDefaultValue();
        Assert.Equal(0b1101u, value);
        Assert.False(box.Current);

        // The mouse's release on a boolean button flips the highlight, then the click reaches the box (UiButton's release).
        static void Click(UiOptionCheckboxBitfield b)
        {
            b.SetBoolProperty(UiPropertyIds.ButtonHighlighted, !b.Highlighted);
            b.BroadcastElementMessage(UiMessageIds.ButtonClick);
        }
    }

    private sealed class Source32(string name, Func<uint> get, Action<uint> set) : IUiOptionSource<uint>
    {
        public string Name { get; } = name;

        public uint Value => get();

        public bool TrySet(uint value, bool userRequested)
        {
            set(value);
            return true;
        }
    }

    private sealed class Source(string name, Func<ulong> get, Action<ulong> set) : IUiOptionSource<ulong>
    {
        public string Name { get; } = name;

        public ulong Value => get();

        public bool TrySet(ulong value, bool userRequested)
        {
            set(value);
            return true;
        }
    }
}

using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;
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

namespace Lifestone.Client.Tests.RetailUi.Options;

/// <summary>
/// The options page's Chat tab over the user's dats (<c>gmChatOptionsUI</c>, docs/retail-ui.md section 21.8): its rows in <c>InitOptions</c>'s order on the option widgets, each change reaching the
/// windows at once, Apply, Reset, Defaults and the page's hide, the partly set filter's image, and the opacity sliders' names, link and Apply.
/// </summary>
public sealed class GameChatOptionsTabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private sealed class Rig(LoginRig login, GamePlayScreen screen) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public GamePlayScreen Screen { get; } = screen;

        public GameChatOptionsTab Tab => Assert.Single(Screen.PanelControllers!.ControllersOf(GameOptionsPanel.PanelId).OfType<GameChatOptionsTab>());

        public GameChat Chat => Screen.Chat!;

        public void Dispose() => Login.Dispose();

        public void OpenChatTab()
        {
            Assert.True(Screen.PanelHost!.Toggle(GameOptionsPanel.PanelId));
            Login.Frame();
            var panel = Screen.PanelHost.ElementFor(GameOptionsPanel.PanelId)!;
            Assert.True(Login.Click(panel.GetChildRecursive(UiChatOptionsPage.TabButtonId)!));
            Login.Frame();
            Assert.True(Tab.Page.IsShown);
        }
    }

    private Rig Enter(MemoryScreenLayoutStore? store = null, UiRetailGlitches glitches = UiRetailGlitches.None, bool inWorld = false)
    {
        IInboundMessageHandler? handler = null;
        var login = inWorld
            ? new LoginRig(
                fixture,
                h =>
                {
                    handler = h;
                    StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
                    StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
                },
                liveGame: true,
                glitches: glitches)
            : new LoginRig(fixture, liveGame: true, glitches: glitches);
        if (store is not null)
        {
            login.Manager.Services.ScreenLayouts = store;
        }

        login.Run(2.5);
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        if (inWorld)
        {
            // The character's options exist in the world once the description arrived (retail's PlayerModule), as GameShellG6Tests' rig enters it.
            Assert.IsAssignableFrom<IAcSessionSink>(handler).OnSessionEvent(
                Lifestone.Net.Session.SessionEvent.PhaseChanged(login.Time.GetTimestamp(), Lifestone.Net.Session.SessionPhase.CharacterSelect, Lifestone.Net.Session.SessionPhase.InWorld));
            handler!.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(1));
            handler.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(1, 1, 0x0013), new PlayerDescriptionMsg { Options1 = StandInPlayerStats.AceDefaultOptions1, Options2 = PlayerOptionTable.DefaultWord2 });
            login.Frame();
        }

        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameOptionsPanel.PanelId).OfType<GameChatOptionsTab>().Any() == true, 5), "the Chat tab was not built");
        return new Rig(login, screen);
    }

    // What the filter's check shows now: the button's highlight passed to its first child (state 6), and that child's live image.
    private static void AssertCheckShows(UiOptionCheckboxBitfield64 filter, int child, uint image)
    {
        var check = filter.ChildButtons[child].Children[0];
        Assert.Equal(UiStateIds.Highlight, check.State);
        Assert.Equal(image, check.Image.Did);
    }

    private static void AssertOpacities(GameChatWindow window, float idle, float active)
    {
        Assert.Equal(idle, window.Opacity.Default, 3);
        Assert.Equal(active, window.Opacity.Active, 3);
    }

    private static void Click(UiButton button)
    {
        button.SetState(button.Highlighted ? UiStateIds.Normal : UiStateIds.Highlight); // the boolean button's own flip, then its click
        button.BroadcastElementMessage(UiMessageIds.ButtonClick);
    }

    [RequiresLocalDatsFact]
    public void The_rows_are_built_when_the_tab_first_shows_not_in_the_shells_build()
    {
        using var rig = Enter();
        Assert.False(rig.Tab.IsBuilt); // GamePanels' contract: a staged unit builds nothing but look-ups
        rig.OpenChatTab();
        Assert.True(rig.Tab.IsBuilt);
    }

    [RequiresLocalDatsFact]
    public void The_rows_are_in_InitOptions_order_on_the_option_widgets_with_the_dats_labels_and_the_buttons_ghosted_until_a_change()
    {
        using var rig = Enter();
        rig.OpenChatTab();
        var page = rig.Tab.Page;
        Assert.Equal(6, page.Headers.Count);
        Assert.All(page.Headers, h => Assert.NotEqual(string.Empty, Assert.IsAssignableFrom<UiTextElement>(h).Text));
        Assert.Equal([8u, 2, 3, 4, 5], page.FilterWindows);
        Assert.Equal([12, 13, 13, 13, 13], page.Filters.Select(static f => f.ChildButtons.Count));
        Assert.All(page.Filters.SelectMany(static f => f.ChildButtons), b => Assert.NotEqual(string.Empty, b.Text));
        Assert.All(page.Filters, f => Assert.Equal(f.Items.Sum(static i => i.Box.Height), f.Box.Height)); // CreateChildren: each option as tall as its rows
        Assert.Equal(7, page.Options.Count); // two sliders and five bitfields, all registered with the page
        Assert.Equal((0.5f, 1f), (page.IdleSlider!.Default, page.ActiveSlider!.Default)); // the defaults collection's (enum group 2, value 22)
        Assert.DoesNotContain(rig.Login.Log.Lines, l => l.Contains("TODO(chat-options-option-info)", StringComparison.Ordinal));
        Assert.Equal(UiStateIds.Ghosted, page.ApplyButton!.State);
        Assert.Equal(UiStateIds.Ghosted, page.ResetButton!.State);

        // Floating chat 1's default mask: Area Speech (its fourth row, after Gameplay, Combat and Magic) and Tells checked, Gameplay not.
        var floaty1 = page.FilterOf(2)!;
        Assert.True(floaty1.ChildButtons[3].Highlighted);
        Assert.True(floaty1.ChildButtons[4].Highlighted);
        Assert.False(floaty1.ChildButtons[0].Highlighted);
    }

    [RequiresLocalDatsFact]
    public void Apply_saves_the_shell_s_waiting_character_options_first_as_every_player_option_page_does()
    {
        using var rig = Enter(inWorld: true);
        var options = rig.Screen.Options!;
        Assert.Same(options, rig.Tab.CharacterOptions); // PlayerOptionPage::SaveCurrentValues (0x004F3370) calls CPlayerModule::SaveToServer(false)
        rig.OpenChatTab();
        Assert.True(options.TrySet(PlayerOptionTable.SideBySideVitals, !options.Get(PlayerOptionTable.SideBySideVitals))); // a toggle key's change: it waits for the block
        Assert.True(options.Unsaved);
        var sends = options.SendCount;

        var page = rig.Tab.Page;
        Click(page.FilterOf(2)!.ChildButtons[3]); // a change on the tab, so its Apply is live
        page.ApplyButton!.BroadcastElementMessage(UiMessageIds.ButtonClick);
        Assert.Equal(1, page.Commits);
        Assert.Equal(0x18UL, rig.Chat.Floaty(2)!.TextTypeMask);

        // This rig's stand-in has no world part (AnswerLocally), so the Action API refuses the block at once as offline (GameShellG6Tests' rig says the same) and the change keeps waiting;
        // the line shows the Apply asked for it. The answered block is GameOptionsTests' and StandInRetail6Tests'.
        Assert.Equal(1, rig.Login.Log.Lines.Count(static l => l.Contains("the options block (GameAction 0x01A1) was not sent at a save", StringComparison.Ordinal)));
        Assert.Equal((true, sends), (options.Unsaved, options.SendCount));
    }

    [RequiresLocalDatsFact]
    public void A_filter_click_changes_the_window_at_once_and_Reset_Apply_Defaults_and_closing_the_page_follow_the_page_rules()
    {
        var store = new MemoryScreenLayoutStore();
        using var rig = Enter(store);
        rig.OpenChatTab();
        var page = rig.Tab.Page;
        var floaty1 = page.FilterOf(2)!;
        var window = rig.Chat.Floaty(2)!;

        Click(floaty1.ChildButtons[3]); // Area Speech off: UIOption_CheckboxBitfield64::Apply reaches the window at once
        Assert.Equal(0x18UL, floaty1.Current);
        Assert.Equal(0x18UL, window.TextTypeMask);
        Assert.Equal(UiStateIds.Normal, page.ApplyButton!.State);

        page.RestoreSavedValues(); // Reset
        Assert.Equal(ChatTextTypes.DefaultMask(2), window.TextTypeMask);
        Assert.Equal(UiStateIds.Ghosted, page.ApplyButton.State);

        Click(floaty1.ChildButtons[3]);
        var writes = store.WriteCount;
        page.ApplyButton.BroadcastElementMessage(UiMessageIds.ButtonClick);
        Assert.Equal(0x18UL, window.TextTypeMask);
        Assert.Equal(1, page.Commits);
        Assert.True(store.WriteCount > writes); // the layout file's masks and the chat settings are written at Apply
        Assert.Contains(store.Names, n => n.StartsWith("UI-", StringComparison.Ordinal));

        page.RestoreDefaultValues(); // Defaults: applied at once, not yet kept
        Assert.Equal(ChatTextTypes.DefaultMask(2), window.TextTypeMask);
        rig.Screen.PanelHost!.Toggle(GameOptionsPanel.PanelId); // closing the options page undoes the change not applied
        rig.Login.Frame();
        Assert.False(page.IsShown);
        Assert.Equal(0x18UL, window.TextTypeMask);
    }

    [RequiresLocalDatsFact]
    public void A_partly_set_filter_shows_the_lists_partial_image_and_a_full_one_its_full_image()
    {
        using var rig = Enter();
        rig.OpenChatTab();
        var floaty1 = rig.Tab.Page.FilterOf(2)!;
        Assert.True(floaty1.TryGetDataIdProperty(UiOptionCheckboxBitfield64.AllSetImageProperty, out var full));
        Assert.True(floaty1.TryGetDataIdProperty(UiOptionCheckboxBitfield64.SomeSetImageProperty, out var partial));
        Assert.NotEqual(full, partial);

        rig.Chat.Floaty(2)!.TextTypeMask = 0x1000; // Area Speech (0x1004) partly set, Tells (0x18) clear
        rig.Tab.Page.ReloadOptions();
        Assert.True(floaty1.ChildButtons[3].Highlighted);
        Assert.Equal(new UiImageMedia(partial, UiDrawMode.Normal), Assert.Single(floaty1.CheckMedia(3)));
        AssertCheckShows(floaty1, 3, partial);
        Assert.False(floaty1.ChildButtons[4].Highlighted);

        rig.Chat.Floaty(2)!.TextTypeMask = 0x1004;
        rig.Tab.Page.ReloadOptions();
        Assert.Equal(new UiImageMedia(full, UiDrawMode.Normal), Assert.Single(floaty1.CheckMedia(3)));
        AssertCheckShows(floaty1, 3, full);
        Assert.DoesNotContain(rig.Login.Log.Lines, l => l.Contains("partial-image", StringComparison.Ordinal));
    }

    // A partly set filter cleared and checked again: Lifestone redraws the check at the click; retail's click never calls Refresh (UIOption_CheckboxBitfield64::ListenToElementMessage,
    // 11.6096 0x00485EA0), so the partial image stays under --retail-option-bitfield-check.
    [RequiresLocalDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_click_redraws_the_check_and_the_retail_flag_keeps_the_last_refreshs_image(bool retail)
    {
        using var rig = Enter(glitches: retail ? UiRetailGlitches.OptionBitfieldStaleCheck : UiRetailGlitches.None);
        rig.OpenChatTab();
        var floaty1 = rig.Tab.Page.FilterOf(2)!;
        Assert.True(floaty1.TryGetDataIdProperty(UiOptionCheckboxBitfield64.AllSetImageProperty, out var full));
        Assert.True(floaty1.TryGetDataIdProperty(UiOptionCheckboxBitfield64.SomeSetImageProperty, out var partial));
        rig.Chat.Floaty(2)!.TextTypeMask = 0x1018; // Area Speech (0x1004) partly set
        rig.Tab.Page.ReloadOptions();
        AssertCheckShows(floaty1, 3, partial);

        Click(floaty1.ChildButtons[3]); // cleared
        Assert.Equal(0x18UL, rig.Chat.Floaty(2)!.TextTypeMask);
        Assert.False(floaty1.ChildButtons[3].Highlighted);
        Click(floaty1.ChildButtons[3]); // checked: all of Area Speech's types
        Assert.Equal(0x101CUL, rig.Chat.Floaty(2)!.TextTypeMask);
        AssertCheckShows(floaty1, 3, retail ? partial : full);

        rig.Tab.Page.ReloadOptions(); // the next Refresh draws the full image in both
        AssertCheckShows(floaty1, 3, full);
    }

    [RequiresLocalDatsFact]
    public void The_sliders_are_linked_each_move_reaches_every_window_and_Apply_writes_the_settings()
    {
        var store = new MemoryScreenLayoutStore();
        using var rig = Enter(store);
        rig.OpenChatTab();
        var page = rig.Tab.Page;
        var idle = page.IdleSlider!;
        var active = page.ActiveSlider!;

        active.SetScrollbarPosition(0.6f);
        idle.SetScrollbarPosition(0.8f); // above the active one: the active slider follows
        Assert.Equal(0.8f, active.Current, 3);
        active.SetScrollbarPosition(0.3f); // below the default one: the default slider follows
        Assert.Equal(0.3f, idle.Current, 3);

        idle.SetScrollbarPosition(0.2f);
        active.SetScrollbarPosition(0.9f);
        Assert.All(rig.Chat.Windows, w => Assert.Equal((0.2f, 0.9f), (w.Opacity.Default, w.Opacity.Active)));
        Assert.DoesNotContain("OPACITY 0.2 0.9", store.Read(rig.Chat.SettingsFileName!) ?? string.Empty, StringComparison.Ordinal); // not kept before Apply
        page.SaveCurrentValues();
        Assert.Equal((0.2f, 0.9f), rig.Chat.Settings.Opacities);
        Assert.Contains("OPACITY 0.2 0.9", store.Read(rig.Chat.SettingsFileName!), StringComparison.Ordinal);
    }

    // gmFloatyMainChatUI::RecvNotice_GameplayOptionChanged (11.6096 0x004D31D0) calls SetActiveOpacity alone for option 0x10000081; SetActiveOpacity (0x004F48A0) lowers a higher default.
    [RequiresLocalDatsFact]
    public void An_opacity_move_changes_only_its_own_opacity_and_no_file_keeps_it_until_Apply()
    {
        var store = new MemoryScreenLayoutStore();
        using var rig = Enter(store);
        rig.OpenChatTab();
        var page = rig.Tab.Page;
        var main = rig.Chat.Main!;
        var floaty = rig.Chat.Floaty(2)!;
        AssertOpacities(main, 1f, 1f); // gmMainChatUI::gmMainChatUI 0x004CDD60
        AssertOpacities(floaty, GameChatWindow.DefaultOpacity, 1f);

        page.ActiveSlider!.SetScrollbarPosition(0.7f);
        Assert.Equal(0.5f, page.IdleSlider!.Current, 3); // above the default slider: no link
        AssertOpacities(main, 0.7f, 0.7f);
        AssertOpacities(floaty, GameChatWindow.DefaultOpacity, 0.7f);
        Assert.Null(rig.Chat.Settings.Opacities);
        floaty.Window.SetVisible(true); // a floating chat shown writes the settings file, without the opacity not applied
        Assert.DoesNotContain("OPACITY", store.Read(rig.Chat.SettingsFileName!) ?? string.Empty, StringComparison.Ordinal);

        rig.Screen.PanelHost!.Toggle(GameOptionsPanel.PanelId); // closing the page puts the active opacity back, and only it
        rig.Login.Frame();
        AssertOpacities(main, 0.7f, 1f);
        AssertOpacities(floaty, GameChatWindow.DefaultOpacity, 1f);
        Assert.Null(rig.Chat.Settings.Opacities);

        Assert.True(rig.Screen.PanelHost.Toggle(GameOptionsPanel.PanelId));
        rig.Login.Frame();
        page.RestoreDefaultValues(); // Defaults, then Apply: the pair is kept
        page.SaveCurrentValues();
        Assert.Equal((0.5f, 1f), rig.Chat.Settings.Opacities);
        Assert.Contains("OPACITY 0.5 1", store.Read(rig.Chat.SettingsFileName!), StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void A_filter_change_not_applied_is_not_written_by_the_world_exit()
    {
        var store = new MemoryScreenLayoutStore();
        using var rig = Enter(store);
        rig.OpenChatTab();
        var page = rig.Tab.Page;
        var window = rig.Chat.Floaty(2)!;
        var tag = ScreenLayoutFile.Windows.First(w => w.ElementId == window.Window.ElementId).Tag;
        var defaultMask = ChatTextTypes.DefaultMask(2);

        Click(page.FilterOf(2)!.ChildButtons[3]); // Area Speech off, shown at once, not applied
        Assert.Equal(0x18UL, window.TextTypeMask);
        Assert.Equal(defaultMask, window.KeptTextTypeMask);
        var name = rig.Screen.LayoutFileName!;
        rig.Login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.CharacterManagement); // leaving the world writes the layout before anything is taken down
        rig.Login.Frame();
        var text = store.Read(name)!;
        Assert.Contains(ScreenLayoutFile.MaskLine(tag, defaultMask), text, StringComparison.Ordinal);
        Assert.DoesNotContain(ScreenLayoutFile.MaskLine(tag, 0x18), text, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void Showing_the_page_refreshes_the_character_tab_as_its_own_handler_did()
    {
        using var rig = Enter();
        var panel = rig.Screen.OptionsPanel!;
        var box = panel.Boxes.First(static b => b.Option is not null);
        box.Current = !box.Saved; // a change on the Character tab left unapplied
        Assert.True(rig.Screen.PanelHost!.Toggle(GameOptionsPanel.PanelId));
        rig.Login.Frame();
        Assert.Equal(box.Saved, box.Current);
    }
}

using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// The chat windows over the user's dats (docs/retail-ui.md section 21.2.1): the windows' classes and the main chat's key maps, the floating chats opening from their buttons and Alt+1 and closing,
/// the type-26 and destination rules, the time stamp, the chat-mode keys, the history keys, a tagged name's click, the reply key, the fade and the per-character settings.
/// </summary>
public sealed class GameChatWindowsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint SpeakerGuid = 0x50000F06;

    private static GamePlayScreen EnterGame(LoginRig rig)
    {
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        rig.RunUntil(() => rig.Flow.CurrentScreen is GamePlayScreen { IsBuilt: true }, 20);
        return Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
    }

    private static void Tap(LoginRig rig, int dik)
    {
        rig.Manager.Input.KeyDown(dik);
        rig.Manager.Input.KeyUp(dik);
        rig.Frame();
    }

    [RequiresLocalDatsFact]
    public void The_windows_are_retails_chat_classes_and_the_main_chat_hears_the_chat_maps()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        Assert.All(chat.Windows, w => Assert.True(w.HandlesKeys));
        Assert.IsType<UiChatWindowElement>(chat.Main!.Window);
        var maps = rig.Manager.Input.InputMaps;
        Assert.Contains(maps, m => m.InputMapId == GameChatWindow.ChatModeMap && ReferenceEquals(m.Callback, chat.Main.Window) && m.Priority == 3010);
        Assert.Contains(maps, m => m.InputMapId == GameChatWindow.ChatMap && ReferenceEquals(m.Callback, chat.Main.Window) && m.Priority == 1000);
        Assert.DoesNotContain(maps, m => m.InputMapId == GameChatWindow.ChatMap && chat.Windows.Any(w => !w.IsMain && ReferenceEquals(m.Callback, w.Window)));
        Assert.All(Enumerable.Range(2, 4), id => Assert.NotNull(chat.FloatyButton((uint)id)));
    }

    [RequiresLocalDatsFact]
    public void A_floaty_opens_from_its_main_chat_button_lights_it_closes_from_its_own_button_and_alt_1_toggles_it()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var store = new MemoryScreenLayoutStore();
        rig.Manager.Services.ScreenLayouts = store;
        var chat = EnterGame(rig).Chat!;
        rig.Frame();
        var floaty = chat.Floaty(2)!;
        var button = Assert.IsAssignableFrom<UiElement>(chat.FloatyButton(2));
        Assert.False(floaty.Window.Visible); // the layout hides the floating chats

        Assert.True(rig.Click(button));
        rig.Frame();
        Assert.True(floaty.Window.Visible);
        Assert.Equal(UiStateIds.Highlight, button.State);
        Assert.Contains("SHOWN <FCH1> 1", store.Read(chat.SettingsFileName!), StringComparison.Ordinal);

        var close = Assert.IsAssignableFrom<UiElement>(floaty.Window.GetChildRecursive(GameChatWindow.CloseButtonId));
        close.BroadcastElementMessage(UiMessageIds.ButtonClick);
        rig.Frame();
        Assert.False(floaty.Window.Visible);
        Assert.Equal(UiStateIds.Normal, button.State);

        rig.Manager.Input.FireAction(GameChat.FloatyToggleMap, GameChat.FirstFloatyToggleAction);
        rig.Frame();
        Assert.True(floaty.Window.Visible);
        rig.Manager.Input.FireAction(GameChat.FloatyToggleMap, GameChat.FirstFloatyToggleAction);
        rig.Frame();
        Assert.False(floaty.Window.Visible);
        Assert.Contains("SHOWN <FCH1> 0", store.Read(chat.SettingsFileName!), StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void Type_26_reaches_a_window_whose_mask_has_it_and_a_destination_reaches_its_window_alone()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var main = chat.Main!;
        Assert.Same(chat.SpewSink, rig.Screens.Notices.SpewBox);
        main.TextTypeMask |= 1UL << ChatTextTypes.SpewBox;
        rig.Screens.Notices.DisplayStringInfo(ChatTextTypes.SpewBox, UiStringRef.FromLiteral("You are too fatigued to attack!"));
        rig.Frame();
        Assert.Contains("too fatigued", main.LogText, StringComparison.Ordinal);
        Assert.Contains("You are too fatigued to attack!", chat.Spew!.Lines);
        Assert.DoesNotContain("too fatigued", chat.Floaty(2)!.LogText, StringComparison.Ordinal);

        chat.Deliver(ChatTextTypes.System, "for floaty four", 0, destination: 5);
        Assert.Contains("for floaty four", chat.Floaty(5)!.LogText, StringComparison.Ordinal);
        Assert.DoesNotContain("for floaty four", main.LogText, StringComparison.Ordinal);

        chat.ClearChatBuffer(5);
        Assert.Equal(string.Empty, chat.Floaty(5)!.LogText);
        Assert.NotEqual(string.Empty, main.LogText);
        chat.ClearChatBuffer(0);
        Assert.All(chat.Windows, w => Assert.Equal(string.Empty, w.LogText));
    }

    [RequiresLocalDatsFact]
    public void Time_stamps_follow_the_option_and_never_stamp_type_26()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var chat = screen.Chat!;
        chat.LocalNow = static () => new DateTime(2026, 11, 22, 9, 5, 3);
        var option = PlayerOptionTable.All.First(static o => o.Name == "DisplayTimeStamps");
        Assert.Same(screen.Options, chat.Options);
        Assert.False(chat.DisplayTimeStamps); // ACE's default word 2 has the bit clear
        rig.Actions.SetSessionOption(option.Word, option.Mask, true); // offline the rig sends no options; the session's override is what the options read
        Assert.True(screen.Options!.Get(option));
        Assert.True(chat.DisplayTimeStamps);

        chat.Local("stamped line");
        Assert.Contains("9:05:03 stamped line", chat.Main!.LogText, StringComparison.Ordinal);
        var log = chat.Main.Log!;
        var at = log.Text.IndexOf("9:05:03 ", StringComparison.Ordinal);
        Assert.Equal(ChatTextTypes.ColorOf(ChatTextTypes.Emote).ToColor32(), log.Glyphs.Glyphs[at].Color.ToColor32());

        chat.Main.TextTypeMask |= 1UL << ChatTextTypes.SpewBox;
        chat.Deliver(ChatTextTypes.SpewBox, "unstamped");
        Assert.DoesNotContain("9:05:03 unstamped", chat.Main.LogText, StringComparison.Ordinal);
        Assert.Contains("unstamped", chat.Main.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void Enter_begins_chat_mode_sends_and_leaves_it_tab_toggles_and_escape_leaves()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var main = chat.Main!;
        Assert.False(main.IsTextEntryFocused);

        Tap(rig, DikScanCodes.Return); // Begin Chat Mode (map 0x1000000A)
        Assert.True(main.IsTextEntryFocused);
        Assert.True(rig.Manager.Input.KeyboardCaptured);

        main.TypeIntoEntry("hello");
        Tap(rig, DikScanCodes.Return); // the entry's Accept: HandleEnterKey
        Assert.Equal(1, chat.TalkSent);
        Assert.False(main.IsTextEntryFocused); // Stay in Chat Mode is off in ACE's default word 1
        Assert.Equal(string.Empty, main.Entry!.Text);

        Tap(rig, DikScanCodes.Tab); // Enter/Exit Chat Mode (map 0x1000000D)
        Assert.True(main.IsTextEntryFocused);
        Tap(rig, DikScanCodes.Tab);
        Assert.False(main.IsTextEntryFocused);

        Tap(rig, DikScanCodes.Return);
        Tap(rig, DikScanCodes.Escape);
        Assert.False(main.IsTextEntryFocused);
    }

    [RequiresLocalDatsFact]
    public void Stay_in_chat_mode_keeps_the_entry_after_enter()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var chat = screen.Chat!;
        var stay = PlayerOptionTable.All.First(static o => o.Name == "StayInChatMode");
        rig.Actions.SetSessionOption(stay.Word, stay.Mask, true);
        Assert.True(chat.StayInChatMode);
        Tap(rig, DikScanCodes.Return);
        chat.Main!.TypeIntoEntry("hi");
        Tap(rig, DikScanCodes.Return);
        Assert.Equal(1, chat.TalkSent);
        Assert.True(chat.Main.IsTextEntryFocused);
    }

    [RequiresLocalDatsFact]
    public void Up_recalls_the_history_with_its_tags_and_down_past_the_last_clears()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var main = chat.Main!;
        main.TypeIntoEntry("first");
        main.ProcessCommand();
        main.Entry!.SetText("<Tell:IIDString:1342177281:Bob>Bob<\\Tell> second");
        Assert.Equal("Bob second", main.Entry.Text);
        main.ProcessCommand();
        Assert.Equal("<Tell:IIDString:0x50000001:Bob>Bob<\\Tell> second", main.History[^1]); // the pre-parsed text, its tag rebuilt (TextTag::BuildStartTag), is sent and kept

        Tap(rig, DikScanCodes.Return);
        Tap(rig, DikScanCodes.Up);
        Assert.Equal("Bob second", main.Entry.Text);
        Assert.Equal("<Tell:IIDString:0x50000001:Bob>Bob<\\Tell> second", main.Entry.PreParsedText);
        Tap(rig, DikScanCodes.Up);
        Assert.Equal("first", main.Entry.Text);
        Tap(rig, DikScanCodes.Down);
        Tap(rig, DikScanCodes.Down);
        Assert.Equal(string.Empty, main.Entry.Text);
        Assert.Equal(-1, main.HistoryPosition);
    }

    [RequiresLocalDatsFact]
    public void A_players_name_is_a_tell_link_and_a_tell_names_the_reply_target()
    {
        IInboundMessageHandler? handler = null;
        using var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var main = chat.Main!;
        var context = new InboundContext(0, MessageQueue.SmartBox, 0);
        handler!.OnSpeech(context, new SpeechMsg("hello <Tell:IIDString:1:Eve>Eve<\\Tell>", "Stand-in Player Speaker", SpeakerGuid, 2, null));
        rig.Frame();
        Assert.Contains("Stand-in Player Speaker says, \"hello <Tell:IIDString:1:Eve>Eve<\\Tell>\"", main.LogText, StringComparison.Ordinal); // the message is drawn as written

        var glyphs = main.Log!.Glyphs.Glyphs;
        var tagged = Enumerable.Range(0, glyphs.Count).Where(i => glyphs[i].Tag is not null).ToList();
        Assert.Equal("Stand-in Player Speaker".Length, tagged.Count);
        var tag = glyphs[tagged[0]].Tag!;
        Assert.Equal((UiTextTagParser.TellType, SpeakerGuid, "Stand-in Player Speaker"), (tag.Type, tag.Id, tag.Text));

        // The click's notice: the main chat's entry, not focused, starts the tell.
        rig.Manager.RaiseTextTagClicked(tag, UiMouseActions.Left);
        Assert.True(main.IsTextEntryFocused);
        Assert.Equal("@tell Stand-in Player Speaker, ", main.Entry!.Text);
        main.Entry.SetText("typed");
        rig.Manager.RaiseTextTagClicked(tag, UiMouseActions.Left);
        Assert.Equal("typed", main.Entry.Text); // a focused entry ignores the click
        main.DeactivateChatEntry();
        main.Entry.ClearAllText();

        // A tell names the last teller; "/r " becomes the tell to them.
        handler.OnTell(context, new GameEventHeader(0, 1, 0x02BD), new TellEvent("psst", "Stand-in Player Speaker", SpeakerGuid, rig.Session.State.Self.Guid, 3, 0));
        rig.Frame();
        Assert.Equal("Stand-in Player Speaker", chat.LastTeller);
        main.ActivateChatEntry();
        foreach (var c in "/r ")
        {
            rig.Manager.Input.Character(c);
        }

        Assert.Equal("@tell Stand-in Player Speaker, ", main.Entry.Text);
        Assert.Equal(main.Entry.Text.Length, main.Entry.CursorPosition);

        // The line it builds sends a Tell, not a Talk: '@' is a command prefix as '/' is (OnChatCommand's DoCommand); offline the action layer refuses it and names the player.
        foreach (var c in "hi")
        {
            rig.Manager.Input.Character(c);
        }

        Tap(rig, DikScanCodes.Return);
        Assert.Equal(0, chat.TalkSent);
        Assert.Equal(1, chat.CommandsRun);
        rig.Frame();
        Assert.Contains("your tell to Stand-in Player Speaker was not sent", main.LogText, StringComparison.Ordinal);

        // The tag click's line, typed on and sent, is a Tell too.
        rig.Manager.RaiseTextTagClicked(tag, UiMouseActions.Left);
        foreach (var c in "again")
        {
            rig.Manager.Input.Character(c);
        }

        Tap(rig, DikScanCodes.Return);
        Assert.Equal(0, chat.TalkSent);
        Assert.Equal(2, chat.CommandsRun);
    }

    // A floaty's plain text whatever the focus is ChatCommandsS05Tests' (the Selected row cannot be chosen with no target: GameChatTests).
    [RequiresLocalDatsFact]
    public void Plain_text_from_a_floaty_is_public_speech_and_its_window_is_the_command_source()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        chat.Submit("to everyone", 2);
        Assert.Equal(1, chat.TalkSent); // OnChatCommand: a source other than 1 or 8 is PublicChat
        Assert.Equal(Lifestone.Client.Session.Contracts.ActionKind.Talk, chat.LastTalk!.Kind);
        Assert.Equal(2u, chat.CommandSource);
        chat.Submit("from the main chat", 8);
        Assert.Equal(8u, chat.CommandSource);
        Assert.Equal(2, chat.TalkSent);
    }

    // The command table's /title (DoTitle) names the floating chat it was typed in; the main chat has no title to set.
    [RequiresLocalDatsFact]
    public void Title_names_the_floaty_it_was_typed_in()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var floaty = Assert.Single(chat.Windows, w => w.WindowId == 2);
        chat.Submit("/title Hunting party", 2);
        Assert.Equal("Hunting party", floaty.CurrentTitle);
        chat.Submit("/title Nope", 1);
        Assert.Equal("Hunting party", floaty.CurrentTitle);
    }

    // A received @monarch channel line (Handle_Communication__ChannelBroadcast) names the Monarch-Reply key's target in every chat window.
    [RequiresLocalDatsFact]
    public void A_monarch_channel_line_names_the_monarch_reply_target()
    {
        IInboundMessageHandler? handler = null;
        using var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        Assert.Null(chat.LastAtMonarchUser);
        handler!.OnChannelBroadcast(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(0, 1, 0x0147), new ChannelBroadcastEvent(ChannelIds.Monarch, "Stand-in Monarch", "rally"));
        rig.Frame();
        Assert.Equal("Stand-in Monarch", chat.LastAtMonarchUser);
        Assert.All(chat.Windows, w => Assert.Equal("Stand-in Monarch", w.LastAtMonarchUser?.Invoke()));
    }

    [RequiresLocalDatsFact]
    public void An_empty_enter_keeps_the_history_cursor()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var main = chat.Main!;
        foreach (var line in new[] { "one", "two" })
        {
            main.TypeIntoEntry(line);
            main.ProcessCommand();
        }

        main.ActivateChatEntry();
        main.SelectCommandFromHistory(previous: true);
        Assert.Equal("two", main.Entry!.Text);
        main.Entry.ClearAllText();
        Assert.False(main.ProcessCommand()); // ChatInterface::ProcessCommand returns before m_LastInputHistoryPos is touched
        main.SelectCommandFromHistory(previous: true);
        Assert.Equal("one", main.Entry.Text);
    }

    [RequiresLocalDatsFact]
    public void A_clear_empties_the_log_and_leaves_the_new_text_indicator_as_it_was()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var main = chat.Main!;
        var indicator = main.Window.GetChildRecursive(GameChatWindow.NewTextIndicatorId)!;
        chat.Local("a line");
        indicator.SetVisible(true);
        chat.ClearChatBuffer(main.WindowId);
        Assert.Equal(string.Empty, main.LogText);
        Assert.True(indicator.Visible); // RecvNotice_ClearChatBuffer only clears the log's text
    }

    [RequiresLocalDatsFact]
    public void An_idle_floaty_fades_to_its_default_and_its_focused_entry_brings_it_to_the_active_opacity()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var floaty = chat.Floaty(2)!;
        floaty.Window.SetVisible(true);
        rig.Run(1);
        Assert.Equal(GameChatWindow.DefaultOpacity, floaty.Window.SurfaceAlpha);
        Assert.Equal(1f, chat.Main!.Window.SurfaceAlpha); // the main chat stays opaque until the Chat tab applies

        floaty.ActivateChatEntry();
        rig.Run(1);
        Assert.Equal(GameChatWindow.ActiveOpacity, floaty.Window.SurfaceAlpha);
        floaty.DeactivateChatEntry();
        rig.Frame();
        Assert.True(floaty.Window.SurfaceAlpha < GameChatWindow.ActiveOpacity);

        chat.SetOpacities(0.2f, 0.9f);
        rig.Run(1);
        Assert.Equal(0.2f, floaty.Window.SurfaceAlpha, 3);
        Assert.Equal(0.2f, chat.Main.Window.SurfaceAlpha, 3);
    }

    [RequiresLocalDatsFact]
    public void The_floaty_opacity_flag_keeps_the_floaties_old_opacities_until_the_next_load()
    {
        using var rig = new LoginRig(fixture, liveGame: true, glitches: UiRetailGlitches.ChatFloatyOpacityAtLogin);
        var chat = EnterGame(rig).Chat!;
        chat.SetOpacities(0.2f, 0.9f);
        Assert.Equal(0.2f, chat.Main!.Opacity.Default);
        Assert.Equal(GameChatWindow.DefaultOpacity, chat.Floaty(2)!.Opacity.Default);
        chat.ShowDefaultOpacity(0.3f); // the Chat tab's moves: the same rule
        chat.ShowActiveOpacity(0.8f);
        Assert.Equal((0.3f, 0.8f), (chat.Main.Opacity.Default, chat.Main.Opacity.Active));
        Assert.Equal((GameChatWindow.DefaultOpacity, GameChatWindow.ActiveOpacity), (chat.Floaty(2)!.Opacity.Default, chat.Floaty(2)!.Opacity.Active));
    }

    [RequiresLocalDatsFact]
    public void The_settings_are_read_back_at_the_next_entry()
    {
        var store = new MemoryScreenLayoutStore();
        using (var first = new LoginRig(fixture, liveGame: true))
        {
            first.Manager.Services.ScreenLayouts = store;
            var chat = EnterGame(first).Chat!;
            first.Frame();
            chat.SetOpacities(0.3f, 0.8f);
            chat.Floaty(3)!.Window.SetVisible(true);
            chat.SetWindowTitle(3, "Allegiance");
            Assert.False(chat.SetWindowTitle(8, "no"));
        }

        using var second = new LoginRig(fixture, liveGame: true);
        second.Manager.Services.ScreenLayouts = store;
        var again = EnterGame(second).Chat!;
        second.Frame();
        Assert.Equal((0.3f, 0.8f), again.Settings.Opacities);
        Assert.Equal(0.3f, again.Main!.Opacity.Default);
        Assert.True(again.Floaty(3)!.Window.Visible);
        Assert.Equal("Allegiance", again.Floaty(3)!.CurrentTitle);
        Assert.Equal(UiStateIds.Highlight, again.FloatyButton(3)!.State);
    }

    [RequiresLocalDatsFact]
    public void The_option_collections_name_both_sliders_and_hold_the_defaults_the_window_constants_equal()
    {
        var info = GameplayOptionInfo.Load(fixture.Dats);
        Assert.True(info.TryGetNameAndTooltip(UiChatOptionsPage.DefaultOpacityProperty, out var idleName, out _));
        Assert.True(info.TryGetNameAndTooltip(UiChatOptionsPage.ActiveOpacityProperty, out _, out _));
        Assert.NotEqual(0u, idleName.TableId);
        Assert.True(info.TryGetDefault(UiChatOptionsPage.DefaultOpacityProperty, out var idle));
        Assert.True(info.TryGetDefault(UiChatOptionsPage.ActiveOpacityProperty, out var active));
        Assert.Equal(GameChatWindow.DefaultOpacity, Assert.IsType<UiFloatProperty>(idle).Value);
        Assert.Equal(GameChatWindow.ActiveOpacity, Assert.IsType<UiFloatProperty>(active).Value);

        var names = new Lifestone.Data.Dat.EnumMapperNames(fixture.Dats);
        Assert.True(names.TryGetEnum(UiTextTagParser.MapId, "Tell", out var tell));
        Assert.Equal(UiTextTagParser.TellType, tell);
        Assert.True(names.TryGetEnum(UiTextTagParser.MapId, "iidstring", out var format));
        Assert.Equal(UiTextTagParser.FormatIidString, format);
    }
}

using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// The spew box and the chat windows of the in-game shell (docs/retail-ui.md section 21.2): type 26 to the spew box only, identical text replaced and the rows capped,
/// the other types to the chat windows by their masks, the mod's machine channel filtered, the entry sending Talk, the '/' commands (ChatCommandsTests has the parse), and the talk-focus menu answering NotInM2 for the channels.
/// </summary>
public sealed class GameChatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static GamePlayScreen EnterGame(LoginRig rig)
    {
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        return Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
    }

    private static UiStringRef Lit(string text) => UiStringRef.FromLiteral(text);

    // ------------------------------------------------------------------ no dats

    [Fact]
    public void The_default_masks_are_the_ones_read_from_the_exe()
    {
        Assert.Equal(0xFBFFFFFFUL, ChatTextTypes.DefaultMask(1));
        Assert.Equal(0xFBFFFFFFUL, ChatTextTypes.DefaultMask(8));
        Assert.Equal(0x101CUL, ChatTextTypes.DefaultMask(2));
        Assert.Equal(0x40C00UL, ChatTextTypes.DefaultMask(3));
        Assert.Equal(0x80000UL, ChatTextTypes.DefaultMask(4));
        Assert.Equal(0x78000000UL, ChatTextTypes.DefaultMask(5));
        Assert.Equal(ulong.MaxValue & ~(1UL << 26), ChatTextTypes.DefaultMask(6));
        Assert.False(ChatTextTypes.IsActive(ChatTextTypes.DefaultMask(1), ChatTextTypes.SpewBox));
        Assert.True(ChatTextTypes.IsActive(ChatTextTypes.DefaultMask(1), ChatTextTypes.System));
        Assert.True(ChatTextTypes.IsActive(ChatTextTypes.DefaultMask(2), ChatTextTypes.Speech));
        Assert.False(ChatTextTypes.IsActive(ChatTextTypes.DefaultMask(2), ChatTextTypes.System));
    }

    [Fact]
    public void The_colour_table_pairs_types_and_colours_as_the_exe_does()
    {
        Assert.Equal(new UiRgbaColor(1f, 1f, 1f, 1f), ChatTextTypes.ColorOf(2));
        Assert.Equal(ChatTextTypes.ColorOf(3), ChatTextTypes.ColorOf(31));
        Assert.Equal(new UiRgbaColor(1f, 0f, 0f, 1f), ChatTextTypes.ColorOf(26));
        Assert.Equal(new UiRgbaColor(0.5f, 1f, 0.498f, 1f), ChatTextTypes.ColorOf(0)); // the green default
        Assert.Equal(new UiRgbaColor(0.5f, 1f, 0.498f, 1f), ChatTextTypes.ColorOf(24));
    }

    [Fact]
    public void Under_the_clean_hud_a_lifestone_line_is_hidden_unless_it_answers_what_the_person_typed()
    {
        const string Line = GameChatWindow.LifestonePrefix + "order #8 trip: waiting";
        Assert.True(GameChatWindow.Hides(Line, answer: false, hide: true));
        Assert.False(GameChatWindow.Hides(Line, answer: true, hide: true)); // the reply to a typed command shows
        Assert.False(GameChatWindow.Hides(Line, answer: false, hide: false));
        Assert.False(GameChatWindow.Hides("You incinerate Tusker Slave", answer: false, hide: true)); // the server's own lines are never Lifestone's
    }

    [Fact]
    public void The_mods_machine_channel_is_never_shown()
    {
        var machine = new ChatLine(0, ChatKind.System, 5, null, 0, "#lifestone/1 {\"v\":1}");
        Assert.False(ChatLineText.TryFormat(machine, 1, out _, out _));
        Assert.False(ChatLineText.TryFormat(machine with { Text = "  #lifestone/1 x" }, 1, out _, out _));
        Assert.True(ChatLineText.TryFormat(machine with { Text = "Lifestone: teleporting" }, 1, out var type, out var text));
        Assert.Equal((ChatTextTypes.System, "Lifestone: teleporting"), (type, text));
    }

    [Fact]
    public void A_server_popup_is_not_a_chat_window_line()
    {
        // Handle_Communication__PopUpString (11.6096 0x00580B90) makes a message box and writes nothing to the chat (ServerPopup shows it).
        Assert.False(ChatLineText.TryFormat(new ChatLine(0, ChatKind.Popup, 0, null, 0, "Welcome to the server"), 1, out _, out _));
    }

    [Fact]
    public void Speech_tells_and_emotes_are_formatted_and_typed()
    {
        Assert.True(ChatLineText.TryFormat(new ChatLine(0, ChatKind.Speech, 2, "Bob", 7, "hi [there]"), 1, out var t, out var s));
        Assert.Equal((2, "Bob says, \"hi [there]\""), (t, s));
        ChatLineText.TryFormat(new ChatLine(0, ChatKind.Speech, 2, "Me", 1, "hi"), 1, out t, out s);
        Assert.Equal("You say, \"hi\"", s);
        ChatLineText.TryFormat(new ChatLine(0, ChatKind.Tell, 3, "Ann", 9, "psst"), 1, out t, out s);
        Assert.Equal((3, "Ann tells you, \"psst\""), (t, s));
        ChatLineText.TryFormat(new ChatLine(0, ChatKind.Emote, 0, "Cy", 4, "waves."), 1, out t, out s);
        Assert.Equal((12, "Cy waves."), (t, s));
        Assert.True(ChatLineText.TryFormat(new ChatLine(0, ChatKind.SoulEmote, 0, "Cy", 4, "flaps about."), 1, out t, out s));
        Assert.Equal((12, "Cy flaps about."), (t, s));
        Assert.False(ChatLineText.TryFormat(new ChatLine(0, ChatKind.SoulEmote, 0, "Me", 1, "flaps about."), 1, out _, out _)); // HearSoulEmote drops the player's own (ACE echoes a pose's)
        Assert.False(ChatLineText.TryFormatDisplay(new ChatLine(0, ChatKind.SoulEmote, 0, "Me", 1, "flaps about."), 1, out _));
        ChatLineText.TryFormat(new ChatLine(0, ChatKind.System, 99, null, 0, "odd"), 1, out t, out _);
        Assert.Equal(ChatTextTypes.System, t); // a type outside 0 to 33 is system text
    }

    // ------------------------------------------------------------------ with dats

    [RequiresLocalDatsFact]
    public void The_spew_box_is_the_class_0x10000016_window_with_its_list_and_the_router_sends_it_type_26_only()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var chat = Assert.IsType<GameChat>(screen.Chat);
        var spew = Assert.IsType<GameSpewBox>(chat.Spew);
        Assert.Equal(0x10000016u, screen.SpewBox!.ClassId);
        Assert.IsType<UiListBox>(screen.SpewBox.GetChildRecursive(GameSpewBox.ListBoxId));
        Assert.Same(chat.SpewSink, rig.Screens.Notices.SpewBox); // S06: type 26 reaches the spew box and the windows whose mask has it
        Assert.Same(chat.ChatSink, rig.Screens.Notices.Chat);
        Assert.DoesNotContain("spew box", screen.Placeholders);
        Assert.DoesNotContain("chat", screen.Placeholders);

        rig.Screens.Notices.DisplayStringInfo(26, Lit("In Portal Space - Please Wait..."));
        rig.Screens.Notices.DisplayStringInfo(5, Lit("a system line"));
        rig.Frame();
        Assert.Equal(["In Portal Space - Please Wait..."], spew.Lines);
        Assert.Equal(1, spew.Accepted);
        Assert.All(chat.Windows, w => Assert.DoesNotContain("Portal Space", w.LogText, StringComparison.Ordinal));
        Assert.Contains("a system line", chat.Main!.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void An_identical_notice_replaces_the_top_row_and_the_rows_are_capped_newest_first()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var spew = EnterGame(rig).Chat!.Spew!;
        var notices = rig.Screens.Notices;
        Assert.True(spew.MaxRows >= 1);

        notices.DisplayStringInfo(26, Lit("same"));
        rig.Frame();
        notices.DisplayStringInfo(26, Lit("  same \n"));
        notices.DisplayStringInfo(26, Lit("same"));
        rig.Frame();
        Assert.Equal(["same"], spew.Lines); // the same text, trimmed, replaces rather than adds

        for (var i = 0; i < spew.MaxRows + 3; i++)
        {
            notices.DisplayStringInfo(26, Lit("line " + i));
        }

        rig.Frame();
        Assert.Equal(spew.MaxRows, spew.Lines.Count);
        Assert.Equal("line " + (spew.MaxRows + 2), spew.Lines[0]);
    }

    [RequiresLocalDatsFact]
    public void Each_chat_window_shows_the_types_its_mask_has_and_a_players_brackets_stay()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        Assert.Equal(5, chat.Windows.Count);
        Assert.Contains(chat.Main!.WindowId, new uint[] { 1, 8 });
        Assert.Equal(ChatTextTypes.DefaultMask(chat.Main.WindowId), chat.Main.TextTypeMask);

        foreach (var type in new[] { 2, 3, 5, 10, 12, 19, 27 })
        {
            foreach (var window in chat.Windows)
            {
                window.DisplayText(type, $"text of type {type} [x]");
            }
        }

        foreach (var window in chat.Windows)
        {
            foreach (var type in new[] { 2, 3, 5, 10, 12, 19, 27 })
            {
                Assert.Equal(ChatTextTypes.IsActive(window.TextTypeMask, type), window.LogText.Contains($"text of type {type} [x]", StringComparison.Ordinal));
            }
        }

        // Retail's defaults put speech in floating chat 1 and not the fellowship's, so at least two windows differ.
        Assert.Contains(chat.Windows, w => w.WindowId == 2 && w.LogText.Contains("type 2 ", StringComparison.Ordinal));
        Assert.Contains(chat.Windows, w => w.WindowId == 4 && w.LogText.Contains("type 19 ", StringComparison.Ordinal) && !w.LogText.Contains("type 2 ", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void The_session_chat_lines_reach_the_windows_and_the_machine_channel_does_not()
    {
        IInboundMessageHandler? handler = null;
        using var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var context = new InboundContext(0, MessageQueue.SmartBox, 0);
        handler!.OnServerMessage(context, new ServerMessageMsg("A server line.", 5));
        handler.OnServerMessage(context, new ServerMessageMsg("#lifestone/1 {\"v\":1,\"verb\":\"status\"}", 5));
        handler.OnServerMessage(context, new ServerMessageMsg("Cannot log off while in mid-air.", 26));
        rig.Frame();
        Assert.Contains("A server line.", chat.Main!.LogText, StringComparison.Ordinal);
        Assert.DoesNotContain("#lifestone", chat.Main.LogText, StringComparison.Ordinal);
        Assert.Contains("Cannot log off while in mid-air.", chat.Spew!.Lines);
        Assert.DoesNotContain("mid-air", chat.Main.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void The_entry_sends_what_is_typed_as_Talk_by_Enter_or_Send_and_clears()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var main = chat.Main!;
        Assert.False(main.ProcessCommand()); // an empty entry sends nothing
        Assert.Equal(0, chat.TalkSent);

        main.TypeIntoEntry("hello there");
        Assert.True(main.ProcessCommand());
        Assert.Equal(1, chat.TalkSent);
        var talk = Assert.IsAssignableFrom<ActionHandle>(chat.LastTalk);
        Assert.Equal(ActionKind.Talk, talk.Kind);
        Assert.Equal(ActionSource.Ui, talk.Source);
        Assert.Equal(string.Empty, main.Entry!.Text);
        Assert.Equal(["hello there"], main.History);

        // The Send button does the same.
        main.TypeIntoEntry("@acehelp"); // '@help' is retail's DoHelp; a name outside the table still goes to the server as Talk
        var send = Assert.IsAssignableFrom<UiElement>(main.Window.GetChildRecursive(GameChatWindow.SendButtonId));
        send.BroadcastElementMessage(UiMessageIds.ButtonClick);
        Assert.Equal(2, chat.TalkSent);
        Assert.Equal(["hello there", "@acehelp"], main.History);

        // Offline, the action layer refuses the Talk; the chat says so.
        rig.Frame();
        Assert.Contains("was not sent", main.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void A_slash_tell_is_sent_as_a_Tell_from_the_Ui_and_the_chat_reports_what_the_action_layer_made_of_it()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        chat.Main!.TypeIntoEntry("/t Lifestone Tools, hello");
        Assert.True(chat.Main.ProcessCommand());
        Assert.Equal(1, chat.CommandsRun);
        Assert.Equal(0, chat.TalkSent); // a Tell, not a Talk
        Assert.Equal(["/t Lifestone Tools, hello"], chat.Main.History);

        // Offline, the action layer refuses the Tell; the chat names the player.
        rig.Frame();
        Assert.Contains("your tell to Lifestone Tools was not sent", chat.Main.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void A_slash_recall_asks_for_the_recall_and_the_chat_says_it_did_not_happen_offline()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        chat.Main!.TypeIntoEntry("/lifestone");
        chat.Main.ProcessCommand();
        rig.Frame();
        Assert.Contains("the lifestone recall did not happen", chat.Main.LogText, StringComparison.Ordinal);
        Assert.Equal(0, chat.TalkSent);
    }

    [RequiresLocalDatsFact]
    public void S05_a_room_command_with_no_rooms_says_turbine_chat_is_not_available_and_logs_nothing_typed()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        chat.Main!.TypeIntoEntry("/general bob is here");
        chat.Main.ProcessCommand();
        chat.Main.TypeIntoEntry("/trade bob is here");
        chat.Main.ProcessCommand();
        Assert.Equal(0, chat.TalkSent);
        Assert.Equal(2, chat.CommandsDeclined);
        Assert.Contains("Turbine chat is not available.", chat.Main.LogText, StringComparison.Ordinal); // SendTurbineChat's first test (no rooms on this rig)
        Assert.DoesNotContain("bob", chat.Main.LogText, StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Log.Lines, l => l.Contains("bob", StringComparison.Ordinal)); // what was typed is not written to the log
    }

    [RequiresLocalDatsFact]
    public void M5_7_D145_typed_stop_and_auto_reach_the_autopilots_controls_show_their_answer_and_send_nothing()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        chat.Main!.TypeIntoEntry("/stop");
        chat.Main.ProcessCommand();
        Assert.Contains(ChatCommands.NoAutopilotLine, chat.Main.LogText, StringComparison.Ordinal); // no autopilot wired yet: it says so

        var calls = new List<string>();
        chat.Autopilot = new Controls(calls);
        chat.Main.TypeIntoEntry("/stop");
        chat.Main.ProcessCommand();
        chat.Main.TypeIntoEntry("/auto");
        chat.Main.ProcessCommand();
        chat.Main.TypeIntoEntry("/auto check");
        chat.Main.ProcessCommand();
        chat.Main.TypeIntoEntry("/auto reload");
        chat.Main.ProcessCommand();
        rig.Frame();
        Assert.Equal(["stop", "auto", "check", "reload"], calls);
        Assert.Contains("the stop answer", chat.Main.LogText, StringComparison.Ordinal);
        Assert.Contains("the auto answer", chat.Main.LogText, StringComparison.Ordinal);
        Assert.Contains("the reload answer", chat.Main.LogText, StringComparison.Ordinal);
        Assert.Equal((0, 5, 1), (chat.TalkSent, chat.CommandsRun, chat.CommandsDeclined)); // only the unwired /stop was declined
        Assert.Null(chat.LastTalk);
    }

    private sealed class Controls(List<string> calls) : IAutopilotChatControls
    {
        public IReadOnlyList<string> Settings(string action)
        {
            calls.Add(action);
            return [$"the {action} answer"];
        }

        public string Stop()
        {
            calls.Add("stop");
            return "the stop answer";
        }

        public string Auto()
        {
            calls.Add("auto");
            return "the auto answer";
        }
    }

    [RequiresLocalDatsFact]
    public void A_slash_command_the_table_does_not_know_goes_to_the_server_as_Talk_and_an_at_line_stays_Talk()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        chat.Main!.TypeIntoEntry("/acehelp");
        chat.Main.ProcessCommand();
        Assert.Equal(1, chat.TalkSent);
        Assert.Equal(ActionKind.Talk, chat.LastTalk!.Kind);
    }

    [RequiresLocalDatsFact]
    public void S05_the_Selected_row_is_disabled_with_no_target_and_choosing_it_keeps_All()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var menu = Assert.IsType<UiMenu>(chat.FocusMenu);
        Assert.False(chat.IsFocusEnabled(TalkFocus.Selected)); // gmMainChatUI::SetSelected: focus 2 is enabled only with a speakable target
        menu.SetSelectedItem(menu.GetItem(2), true); // row 2: "Tell to selected"
        Assert.Equal(TalkFocus.All, chat.Focus);
        Assert.Equal(1, chat.FocusRefusals);

        chat.Main!.TypeIntoEntry("hello you");
        chat.Main.ProcessCommand();
        Assert.Equal(1, chat.TalkSent); // still local speech
    }

    [RequiresLocalDatsFact]
    public void The_talk_focus_menu_lists_retails_rows_and_a_disabled_row_keeps_All()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var chat = EnterGame(rig).Chat!;
        var menu = Assert.IsType<UiMenu>(chat.FocusMenu);
        Assert.Equal(14, menu.ItemCount); // the squelch row and the 13 focuses
        Assert.Equal(TalkFocus.All, chat.Focus);
        var all = menu.GetItem(menu.SelectedIndex)!;
        Assert.True(all.InqProperty(GameChat.TalkFocusProperty, out var value) && value is UiEnumProperty { Value: 1 });
        Assert.DoesNotContain(rig.Log.Lines, l => l.Contains("TODO(g4-chat-strings)", StringComparison.Ordinal));

        // Choose "Monarch" (row 1) as a player would: S05, the row is disabled (no allegiance), so the chat goes back to All (gmMainChatUI::HandleSelection ignores a disabled row).
        menu.SetSelectedItem(menu.GetItem(1), true);
        Assert.Equal(1, chat.FocusRefusals);
        Assert.Equal(TalkFocus.All, chat.Focus);
        Assert.Equal(menu.GetItem(menu.SelectedIndex), all);

        // Plain speech still goes.
        chat.Main!.TypeIntoEntry("still local");
        chat.Main.ProcessCommand();
        Assert.Equal(1, chat.TalkSent);
    }

    [RequiresLocalDatsFact]
    public void A_long_log_is_cut_back_at_a_line_break()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var main = EnterGame(rig).Chat!.Main!;
        for (var i = 0; i < 400; i++)
        {
            main.DisplayText(ChatTextTypes.System, $"line {i:000} " + new string('x', 30));
        }

        Assert.InRange(main.Log!.Glyphs.Count, 1, GameChatWindow.LogLimit);
        Assert.StartsWith("line ", main.LogText, StringComparison.Ordinal);
        Assert.EndsWith("line 399 " + new string('x', 30), main.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void A_log_filled_past_one_page_while_at_the_end_keeps_following_new_lines()
    {
        // 3.1 fix B: ChatInterface::RecvNotice_DisplayFinalStringInfo (11.6096 0x004F52A0) appends the line break, then asks UIElement_Text::IsAtVerticalEnd
        // (11.6096 0x004695E0: is the LAST GLYPH in view), then appends the text and scrolls to the end when it was. A paper-height test is false right after the
        // break (the empty line is below the view), so the log stopped following at the first page and the new-text indicator came up.
        using var rig = new LoginRig(fixture, liveGame: true);
        var main = EnterGame(rig).Chat!.Main!;
        var log = main.Log!;
        for (var i = 0; i < 60; i++)
        {
            main.DisplayText(ChatTextTypes.System, $"line {i:000} " + new string('x', 30)); // no frame between: the layout is redone on demand
            Assert.True(log.IsAtVerticalEnd, $"the view left the end after line {i}");
            Assert.False(main.IndicatorShown, $"the new-text indicator came up at line {i}");
        }

        Assert.True(log.ScrollY > 0, "sixty lines fill more than one page of the main chat");
        rig.Frame();
        Assert.True(log.IsAtVerticalEnd);
        Assert.False(main.IndicatorShown);
    }

    [RequiresLocalDatsFact]
    public void A_log_scrolled_away_from_the_end_keeps_its_place_and_shows_the_indicator()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var main = EnterGame(rig).Chat!.Main!;
        var log = main.Log!;
        for (var i = 0; i < 60; i++)
        {
            main.DisplayText(ChatTextTypes.System, $"line {i:000} " + new string('x', 30));
        }

        log.SetScrollableXY(0, 0);
        Assert.False(log.IsAtVerticalEnd);
        var scroll = log.ScrollY;
        main.DisplayText(ChatTextTypes.System, "a new line");
        Assert.Equal(scroll, log.ScrollY);
        Assert.True(main.IndicatorShown);
    }

    [RequiresLocalDatsFact]
    public void The_shell_unregisters_its_windows_when_it_goes()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        EnterGame(rig);
        Assert.NotNull(rig.Screens.Notices.SpewBox);
        rig.Flow.QueueUIMode(UiModes.CharacterManagement);
        rig.Frame();
        rig.Frame();
        Assert.Null(rig.Screens.Notices.SpewBox);
        Assert.Null(rig.Screens.Notices.Chat);
    }
}

using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// The chat's text over the user's dats in the real in-game shell (docs/retail-ui.md sections 21.2 and 21.2.1): a pose typed in the main chat acts and shows the player's own line from the user's
/// ChatPoseTable, a speaker across the Olthoi line is caught by the main chat, and the main chat's maximise button grows and restores the real window. Every expected line is read from the dats at
/// run time; none is written here.
/// </summary>
public sealed class ChatTextShellTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint PlayerGuid = 0x50000001;

    private static GamePlayScreen EnterGame(LoginRig rig)
    {
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        rig.RunUntil(() => rig.Flow.CurrentScreen is GamePlayScreen { IsBuilt: true }, 20);
        return Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
    }

    private static LoginRig HandlerRig(DatSetFixture fixture, Action<IInboundMessageHandler> keep, Func<RetailExeText>? exeText = null) =>
        new(fixture, h =>
        {
            keep(h);
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, exeText: exeText);

    private static void BecomeOlthoi(LoginRig rig, IInboundMessageHandler handler, in InboundContext context)
    {
        handler.OnPlayerDescription(context, new GameEventHeader(rig.Session.State.Self.Guid, 1, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { IntProperties = ImmutableDictionary<uint, int>.Empty.Add(ChatOlthoi.HeritageProperty, 12) });
        rig.Frame();
        Assert.True(ChatOlthoi.IsOlthoi(rig.Session.State.Self.Qualities));
    }

    [RequiresLocalDatsFact]
    public void A_pose_typed_in_the_main_chat_shows_the_players_own_line_and_the_rest_is_said()
    {
        IInboundMessageHandler? handler = null;
        using var rig = HandlerRig(fixture, h => handler = h);
        var chat = EnterGame(rig).Chat!;
        var table = ChatPoseTableData.Load(fixture.Dats)!;
        var pose = table.Poses.First(p => p.Value == "Wave" && !p.Key.Contains(' ', StringComparison.Ordinal)).Key;
        Assert.True(table.TryGetPose(pose, out _, out var emote));

        chat.Main!.TypeIntoEntry("*" + pose + "* hello");
        Assert.True(chat.Main.ProcessCommand());
        Assert.Equal(1, chat.TalkSent); // "hello", the pose taken out
        Assert.Contains("You " + emote.MyEmote, chat.Main.LogText, StringComparison.Ordinal);
        Assert.DoesNotContain("*" + pose + "*", chat.Main.LogText, StringComparison.Ordinal);

        // ACE's EnqueueBroadcast sends the pose's SoulEmote 0x01E2 back to its sender: HearSoulEmote drops the player's own and shows another's.
        var context = new InboundContext(0, MessageQueue.SmartBox, 0);
        handler!.OnPlayerCreate(context, new PlayerCreateMsg(PlayerGuid)); // the stand-in names no player object
        Assert.Equal(PlayerGuid, rig.Session.State.Self.Guid);
        handler.OnEmote(context, new EmoteMsg(PlayerGuid, "Echoed Self", emote.OtherEmote, IsSoulEmote: true));
        handler.OnEmote(context, new EmoteMsg(0x50000F06, "Stand-in Human", emote.OtherEmote, IsSoulEmote: true));
        rig.Frame();
        Assert.DoesNotContain("Echoed Self", chat.Main.LogText, StringComparison.Ordinal);
        Assert.Contains("Stand-in Human " + emote.OtherEmote, chat.Main.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void An_olthoi_player_hearing_a_human_without_the_exes_lines_keeps_the_words_says_so_once_and_can_reply()
    {
        IInboundMessageHandler? handler = null;
        using var rig = HandlerRig(fixture, h => handler = h);
        var chat = EnterGame(rig).Chat!;
        var context = new InboundContext(0, MessageQueue.SmartBox, 0);
        BecomeOlthoi(rig, handler!, context);

        handler!.OnSpeech(context, new SpeechMsg("first words", "Stand-in Human", 0x50000F06, 2, null));
        handler.OnSpeech(context, new SpeechMsg("second words", "Stand-in Human", 0x50000F06, 2, null));
        handler.OnTell(context, new GameEventHeader(0, 1, 0x02BD), new TellEvent("third words", "Stand-in Human", 0x50000F06, rig.Session.State.Self.Guid, 3, 0));
        rig.Frame();
        Assert.Contains("first words", chat.Main!.LogText, StringComparison.Ordinal); // the rig has no exe beside the dats: the words stay
        Assert.Contains("third words", chat.Main.LogText, StringComparison.Ordinal);
        Assert.Equal("Stand-in Human", chat.LastTeller); // a tell that shows its words sets the last teller, as HearDirectSpeech's shown branch does
        Assert.Single(rig.Log.Entries, e => e.Message.Contains("Olthoi speech lines", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void An_olthoi_player_hearing_a_human_sees_the_name_and_an_exe_line_untagged_in_the_lines_own_type_and_a_swapped_tell_sets_no_teller()
    {
        // The ten human lines are invented here (the exe's own are never committed); all ten are the same, so the roll does not matter.
        const string Invented = "an invented line for the test";
        var exe = RetailExeText.From(RetailExeText.HumanSpeechLines.ToDictionary(a => a, _ => Invented));
        IInboundMessageHandler? handler = null;
        using var rig = HandlerRig(fixture, h => handler = h, () => exe);
        var chat = EnterGame(rig).Chat!;
        var context = new InboundContext(0, MessageQueue.SmartBox, 0);
        BecomeOlthoi(rig, handler!, context);

        handler!.OnSpeech(context, new SpeechMsg("first words", "Stand-in Human", 0x50000F06, 2, null));
        handler.OnTell(context, new GameEventHeader(0, 1, 0x02BD), new TellEvent("second words", "Stand-in Human", 0x50000F06, rig.Session.State.Self.Guid, 3, 0));
        rig.Frame();
        var log = chat.Main!.Log!;
        var text = log.Text;
        var swapped = "Stand-in Human " + Invented; // "%s %s"
        var speech = text.IndexOf(swapped, StringComparison.Ordinal);
        var tell = text.IndexOf(swapped, speech + 1, StringComparison.Ordinal);
        Assert.True(speech >= 0 && tell > speech, text);
        Assert.DoesNotContain("words", text, StringComparison.Ordinal);
        Assert.Null(log.Glyphs.Glyphs[speech].Tag); // untagged: the name is not a tell link
        Assert.Null(log.Glyphs.Glyphs[tell].Tag);
        Assert.Equal(ChatTextTypes.ColorOf(ChatTextTypes.Speech).ToColor32(), log.Glyphs.Glyphs[speech].Color.ToColor32()); // the line's own type
        Assert.Equal(ChatTextTypes.ColorOf(ChatTextTypes.Tell).ToColor32(), log.Glyphs.Glyphs[tell].Color.ToColor32());
        Assert.Null(chat.LastTeller); // HearDirectSpeech's swapped branch sets no teller
        Assert.DoesNotContain(rig.Log.Entries, e => e.Message.Contains("Olthoi speech lines", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void The_main_chats_maximise_button_grows_the_window_by_half_its_parent_and_a_second_click_restores_it()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var main = EnterGame(rig).Chat!.Main!;
        var window = main.Window;
        var button = Assert.IsAssignableFrom<UiElement>(window.GetChildRecursive(GameChatWindow.MaximizeButtonId));
        Assert.True(window.TryGetIntegerProperty(Lifestone.Data.Ui.UiPropertyIds.ElementMaxHeight, out var maxHeight)); // the dats give the window both bounds, so the button acts
        Assert.True(window.TryGetIntegerProperty(Lifestone.Data.Ui.UiPropertyIds.ElementMinHeight, out var minHeight));
        var before = window.Box;
        var parentHeight = window.Parent!.Box.Height;
        var half = parentHeight / 2;
        var top = before.Y0 + before.Height < parentHeight && before.Y0 < half ? before.Y0 : Math.Max(before.Y0 - half, 0);
        var grown = Math.Clamp(Math.Min(before.Height + half, parentHeight - top), minHeight, maxHeight); // ResizeTo keeps the window's own bounds
        var log = main.Log!;
        for (var i = 0; i < 80; i++)
        {
            main.DisplayText(ChatTextTypes.Speech, "line " + i); // more than the grown log shows, so the restore scrolls
        }

        var logHeight = log.Box.Height;
        Assert.True(log.IsAtVerticalEnd);

        button.BroadcastElementMessage(UiMessageIds.ButtonClick);
        Assert.True(main.Maximized);
        Assert.Equal((before.X0, top, before.Width, grown), (window.Box.X0, window.Box.Y0, window.Box.Width, window.Box.Height));
        Assert.Equal(button.Desc.States.ContainsKey(GameChatWindow.MaximizedButtonState) ? GameChatWindow.MaximizedButtonState : 0u, button.State);
        Assert.True(log.Box.Height > logHeight); // the log grows with its window
        Assert.True(log.IsAtVerticalEnd); // gmMainChatUI::ResizeTo keeps a log that was at its end there

        button.BroadcastElementMessage(UiMessageIds.ButtonClick);
        Assert.False(main.Maximized);
        Assert.Equal(before, window.Box);
        Assert.Equal(button.Desc.States.ContainsKey(GameChatWindow.RestoredButtonState) ? GameChatWindow.RestoredButtonState : 0u, button.State);
        Assert.Equal(logHeight, log.Box.Height);
        Assert.True(log.IsAtVerticalEnd); // the shrink would leave the last line below the view without it
    }
}

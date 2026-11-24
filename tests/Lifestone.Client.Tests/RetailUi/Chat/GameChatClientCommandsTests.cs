using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Session.StandIn;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// The client commands over the user's dats and the shell's real hooks (docs/retail-ui.md section 21.2): the layout files through the game screen's keeper, the SmartBox's frame-rate display, the
/// chat copy and the command files through the chat, and <c>/day</c> through the character's options.
/// </summary>
public sealed class GameChatClientCommandsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static GamePlayScreen EnterGame(LoginRig rig)
    {
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        rig.RunUntil(() => rig.Flow.CurrentScreen is GamePlayScreen { IsBuilt: true, LayoutLoaded: true }, 20);
        return Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
    }

    // In the world with a description, so the character's options can change (GameOptions.TrySet), as the shell tests' rig does.
    private static (LoginRig Rig, GamePlayScreen Screen) EnterWorld(DatSetFixture fixture, IChatFileStore? files = null)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        if (files is not null)
        {
            rig.Manager.Services.ChatFiles = new ChatFiles(files, rig.Log);
        }

        var screen = EnterGame(rig);
        Assert.IsAssignableFrom<IAcSessionSink>(handler).OnSessionEvent(
            Lifestone.Net.Session.SessionEvent.PhaseChanged(rig.Time.GetTimestamp(), Lifestone.Net.Session.SessionPhase.CharacterSelect, Lifestone.Net.Session.SessionPhase.InWorld));
        handler!.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(1));
        handler.OnPlayerDescription(new InboundContext(0, MessageQueue.SmartBox, 0), new GameEventHeader(1, 1, 0x0013),
            new PlayerDescriptionMsg { Options1 = PlayerOptionTable.DefaultWord1, Options2 = PlayerOptionTable.DefaultWord2 & ~PlayerOptionTable.PersistentAtDay.Mask });
        rig.Frame();
        return (rig, screen);
    }

    [RequiresLocalDatsFact]
    public void The_shell_wires_every_client_command_s_hook()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var commands = screen.Chat!.Commands;
        Assert.Same(screen, commands.Layouts);
        Assert.Same(screen.Options, commands.Options);
        Assert.IsType<GameFramerateDisplay>(commands.Framerate);
        Assert.NotNull(commands.Preferences);

        // The chat's file commands reach the process's files only when the host gave some (RetailUiSetup does; this rig does not): without them /log names its hook.
        Assert.NotNull(commands.Files);
        Assert.Null(rig.Manager.Services.ChatFiles);
        screen.Chat.Submit("/log x");
        Assert.Contains(rig.Log.Lines, static l => l.Contains("TODO(s05-chat-files)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Saveui_and_loadui_write_and_read_the_named_layout_file_beside_the_kept_one()
    {
        // gmGamePlayUI::CreateScreenLayoutPath (11.6096 0x004EB320): NAME.txt, UI-Default.txt for no name, the character's file for #auto.
        using var rig = new LoginRig(fixture, liveGame: true);
        var store = new MemoryScreenLayoutStore();
        rig.Manager.Services.ScreenLayouts = store;
        var screen = EnterGame(rig);
        var chat = screen.Chat!;
        var main = screen.MainChat!;

        main.MoveTo(40, 50);
        chat.Submit("/saveui mine");
        Assert.Contains(ScreenLayoutFile.Line("<CHAT>", 40, 50, main.Box.Width, main.Box.Height), store.Read("mine.txt"), StringComparison.Ordinal);
        chat.Submit("/saveui");
        Assert.NotNull(store.Read(GamePlayScreen.DefaultLayoutFile));
        chat.Submit("/saveautoui");
        Assert.Equal(screen.LayoutFileName, screen.LayoutFileOf(ChatCommands.AutoLayoutName));
        Assert.Contains(ScreenLayoutFile.Line("<CHAT>", 40, 50, main.Box.Width, main.Box.Height), store.Read(screen.LayoutFileName!), StringComparison.Ordinal);

        main.MoveTo(90, 120);
        chat.Submit("/loadui mine");
        Assert.Equal((40, 50), (main.Box.X0, main.Box.Y0));
        chat.Submit("/loadui nothing-saved"); // a missing file changes nothing and prints nothing, as LoadScreenLayout
        Assert.Equal((40, 50), (main.Box.X0, main.Box.Y0));
        Assert.Equal(4, screen.CommandLayoutFiles);
        Assert.DoesNotContain("Lifestone:", chat.Main!.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void Framerate_shows_the_smartbox_s_display_with_retail_s_string_and_hides_it_again()
    {
        // gmSmartBoxUI::RecvNotice_SetFramerateDisplay (11.6096 0x004D7240): the SmartBox's text element 0x10000047; UpdateFPSMeter (0x004D7000) writes ID_SmartBox_FPS each frame.
        using var rig = new LoginRig(fixture, liveGame: true);
        var screen = EnterGame(rig);
        var display = Assert.IsType<GameFramerateDisplay>(screen.Chat!.Commands.Framerate);
        var element = Assert.IsAssignableFrom<UiTextElement>(screen.SmartBox!.GetChildRecursive(GameFramerateDisplay.DisplayId));
        Assert.False(element.Visible);

        screen.Chat.Submit("/framerate");
        for (var i = 0; i < GameFramerateDisplay.FrameWindow + 2; i++)
        {
            rig.Frame();
        }

        Assert.True(display.Shown);
        Assert.True(element.Visible);
        Assert.True(display.FramesPerSecond > 0, $"{display.FramesPerSecond} fps");
        Assert.False(string.IsNullOrWhiteSpace(element.Text));
        Assert.DoesNotContain(rig.Log.Lines, static l => l.Contains("TODO(s05-framerate-display)", StringComparison.Ordinal));

        screen.Chat.Submit("/framerate");
        Assert.False(display.Shown);
        Assert.False(element.Visible);
    }

    [RequiresLocalDatsFact]
    public void Log_copies_every_line_but_type_26_with_its_time_stamp_and_closes_with_retail_s_line()
    {
        // DoSetOutput (11.6096 0x0057F200), StartCopyOutputToFile (0x0057D670), CloseLogFile (0x0057BA90) and AddTextToScroll's fprintf (0x005649F0).
        using var rig = new LoginRig(fixture, liveGame: true);
        var store = new MemoryChatFileStore();
        rig.Manager.Services.ChatFiles = new ChatFiles(store, rig.Log);
        var chat = EnterGame(rig).Chat!;

        chat.Submit("/log session");
        chat.Deliver(ChatTextTypes.System, "a system line");
        chat.Deliver(ChatTextTypes.SpewBox, "a spew line");
        chat.Deliver(0, new string('w', GameChat.LongCopiedLine));
        chat.Deliver(0, new string('d', GameChat.LongCopiedLine), destination: 0xDEAD); // to a window that is none: AddTextToScroll sends its own line with no override destination
        chat.Submit("/log");
        chat.Deliver(ChatTextTypes.System, "after the close");

        var copied = store.TextOf("session.txt")!;
        Assert.StartsWith("Copying chat to session.txt.  Run command again with no arguments to turn off logging.\n", copied, StringComparison.Ordinal);
        Assert.Contains("a system line\n", copied, StringComparison.Ordinal);
        Assert.DoesNotContain("a spew line", copied, StringComparison.Ordinal);
        Assert.Contains(new string('w', GameChat.LongCopiedLine) + "\n", copied, StringComparison.Ordinal); // 2,049 characters with the line end: the file alone
        Assert.Contains("Wrote long string (2049 characters) to log file instead of to the screen.\n", copied, StringComparison.Ordinal);
        Assert.EndsWith("Chat log session.txt closed.\n", copied, StringComparison.Ordinal);
        Assert.DoesNotContain("after the close", copied, StringComparison.Ordinal);

        var log = chat.Main!.LogText;
        Assert.Contains("Wrote long string (2049 characters)", log, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('w', GameChat.LongCopiedLine), log, StringComparison.Ordinal);
        Assert.Contains("Chat log session.txt closed.", log, StringComparison.Ordinal);
        Assert.Equal(2, CountOf(log, "Wrote long string (2049 characters)"));
        Assert.True(log.IndexOf("Chat output now directed only to the screen.", StringComparison.Ordinal) > log.IndexOf("Chat log session.txt closed.", StringComparison.Ordinal));
        Assert.DoesNotContain("directed only", copied, StringComparison.Ordinal);

        chat.Submit("/log");
        Assert.Contains("Please specify a file to append chat messages to.", chat.Main.LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void A_second_log_closes_the_first_into_its_own_file_and_the_copy_outlives_the_shell()
    {
        // StartCopyOutputToFile closes the open copy first; s_pLogFile is the process's, so a new world entry keeps copying.
        using var rig = new LoginRig(fixture, liveGame: true);
        var store = new MemoryChatFileStore();
        var files = new ChatFiles(store, rig.Log);
        rig.Manager.Services.ChatFiles = files;
        var chat = EnterGame(rig).Chat!;
        chat.Submit("/log one");
        chat.Submit("/log two.log");
        Assert.EndsWith("Chat log one.txt closed.\n", store.TextOf("one.txt"), StringComparison.Ordinal);
        Assert.StartsWith("Copying chat to two.log.", store.TextOf("two.log"), StringComparison.Ordinal);
        Assert.Equal("two.log", files.CopyName);
        files.CloseCopy();
    }

    [RequiresLocalDatsFact]
    public void The_process_s_end_closes_the_copy_through_the_chat_and_after_it_left_the_world_alone()
    {
        // ClientCommunicationSystem::OnShutdown (11.6096 0x0057BBA0) runs CloseLogFile: "Chat log NAME closed." through AddTextToScroll, so it is shown and copied, then fclose.
        using var rig = new LoginRig(fixture, liveGame: true);
        var store = new MemoryChatFileStore();
        var files = new ChatFiles(store, rig.Log);
        rig.Manager.Services.ChatFiles = files;
        var screen = EnterGame(rig);
        var chat = screen.Chat!;
        chat.Submit("/log ending");
        Assert.NotNull(files.ChatCloser);
        Assert.True(files.Shutdown());
        Assert.Null(files.CopyName);
        Assert.EndsWith("Chat log ending.txt closed.\n", store.TextOf("ending.txt"), StringComparison.Ordinal);
        Assert.Contains("Chat log ending.txt closed.", chat.Main!.LogText, StringComparison.Ordinal);

        // The copy outlives the chat (a world exit), and the process's end still writes the line.
        chat.Submit("/log after");
        chat.Dispose();
        Assert.Null(files.ChatCloser);
        Assert.Equal("after.txt", files.CopyName);
        Assert.True(files.Shutdown());
        Assert.EndsWith("Chat log after.txt closed.\n", store.TextOf("after.txt"), StringComparison.Ordinal);
    }

    private static int CountOf(string text, string part)
    {
        var count = 0;
        for (var at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    [RequiresLocalDatsFact]
    public void Loadfile_shows_each_line_runs_it_as_typed_and_stops_a_file_that_loads_itself()
    {
        // LoadFile (11.6096 0x00582590): each line in type 0, then OnChatCommand; Lifestone runs files 8 deep at most.
        var store = new MemoryChatFileStore();
        var (rig, screen) = EnterWorld(fixture, store);
        using var disposeRig = rig;
        var chat = screen.Chat!;
        store.Put("night.txt", "/day\r\n/framerate\r\n");
        var dayWas = screen.Options!.Get(PlayerOptionTable.PersistentAtDay);
        var commandsBefore = chat.CommandsRun;

        chat.Submit("/loadfile night.txt");
        Assert.Equal(!dayWas, screen.Options.Get(PlayerOptionTable.PersistentAtDay));
        Assert.True(((GameFramerateDisplay)chat.Commands.Framerate!).Shown);
        Assert.Equal(commandsBefore + 3, chat.CommandsRun);
        Assert.Contains("/day", chat.Main!.LogText, StringComparison.Ordinal); // the echo

        store.Put("loop.txt", "/loadfile loop.txt");
        chat.Submit("/loadfile loop.txt");
        Assert.Contains("runs files at most 8 deep", chat.Main.LogText, StringComparison.Ordinal);

        chat.Submit("/loadfile missing.txt");
        rig.Frame();
        Assert.Contains("Cannot open file missing.txt", chat.Spew!.Lines);
    }

    [RequiresLocalDatsFact]
    public void Day_flips_the_daylight_option_and_its_line_reaches_the_spew_box()
    {
        var (rig, screen) = EnterWorld(fixture);
        using var disposeRig = rig;
        Assert.False(screen.Options!.Get(PlayerOptionTable.PersistentAtDay));
        screen.Chat!.Submit("/day");
        rig.Frame();
        Assert.True(screen.Options.Get(PlayerOptionTable.PersistentAtDay));
        Assert.True(PlayerOptionTable.PersistentAtDay.IsOn(rig.Session.State.Self.Qualities)); // the player's words, which the play mode's sky follows (WorldOptionEffects)
        Assert.Contains("Let there be light!", screen.Chat.Spew!.Lines);
        screen.Chat.Submit("/day");
        rig.Frame();
        Assert.False(screen.Options.Get(PlayerOptionTable.PersistentAtDay));
        Assert.Contains("Normality has been restored.", screen.Chat.Spew.Lines);
    }

    [RequiresLocalDatsFact]
    public void Render_sets_the_client_preferences_the_config_tab_shows()
    {
        using var rig = new LoginRig(fixture, liveGame: true);
        var prefs = new UserPreferences();
        rig.Manager.Services.Preferences = prefs;
        var chat = EnterGame(rig).Chat!;
        chat.Submit("/render radius 15");
        chat.Submit("/render fov 100");
        Assert.Equal(15u, prefs.GetChoice("Render.LandscapeDrawDistance"));
        Assert.Equal(100f, prefs.GetFloat("Render.FieldOfView"));
    }
}

using System.Reflection;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Ui;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// The client commands of retail's table (docs/retail-ui.md section 21.2): <c>/day</c>, <c>/endurance</c>, <c>/framerate</c>, <c>/render</c>, the four layout files, <c>/log</c>, <c>/loadfile</c> and
/// <c>/friends old</c>, each as its retail handler parses and answers (<c>ClientCommunicationSystem::Do*</c>). No dats: the hooks are recording fakes, the options a world action rig's.
/// </summary>
public sealed class ChatCommandsClientTests
{
    private static ChatCommands Make(out ChatCommandsTests.Recorder recorder, bool retail = false)
    {
        var actions = DispatchProxy.Create<IActionApi, ChatCommandsTests.Recorder>();
        recorder = (ChatCommandsTests.Recorder)(object)actions;
        return new ChatCommands(actions, static () => null, static () => false) { RetailQuirks = retail };
    }

    private static string Invalid
    {
        get
        {
            WeenieErrorText.TryFormat(0x0026, null, out _, out var text);
            return text;
        }
    }

    // ------------------------------------------------------------------ /day

    [Fact]
    public void Day_flips_the_persistent_daylight_option_and_says_which_way()
    {
        // DoDay (11.4186 0x005706F0): LScape::SetDay(!always-daylight), then PlayerModule::SetPersistentAtDay; the line in type 0x1A. The option is the one owner the sky follows.
        var r = new WorldActionRig();
        r.H.Describe(new PlayerDescriptionMsg { Options1 = PlayerOptionTable.DefaultWord1, Options2 = PlayerOptionTable.DefaultWord2 & ~PlayerOptionTable.PersistentAtDay.Mask });
        var options = new GameOptions(new View(r.H), r.H.Log);
        var commands = new ChatCommands(r.H.Api, static () => null, static () => false) { Options = options };

        var on = commands.Run("/day");
        Assert.Equal([new ChatCommandLine(ChatTextTypes.SpewBox, "Let there be light!")], on.Lines);
        Assert.True(options.Get(PlayerOptionTable.PersistentAtDay));
        r.Tick();
        Assert.True(PlayerOptionTable.PersistentAtDay.IsOn(r.H.State.Self.Qualities)); // set in the player's words at once: the sky's QualitiesChanged follows

        var off = commands.Run("@DAY with words");
        Assert.Equal([new ChatCommandLine(ChatTextTypes.SpewBox, "Normality has been restored.")], off.Lines);
        Assert.False(options.Get(PlayerOptionTable.PersistentAtDay));
        Assert.False(off.Failed);
    }

    [Fact]
    public void A_command_whose_hook_the_shell_lacks_names_the_hook_s_todo_and_does_nothing()
    {
        var commands = Make(out var recorder);
        Assert.Contains("TODO(s05-chat-options)", Assert.Single(commands.Run("/day").Lines).Text, StringComparison.Ordinal);
        Assert.Contains("TODO(s05-framerate-display)", Assert.Single(commands.Run("/framerate").Lines).Text, StringComparison.Ordinal);
        Assert.Contains("TODO(s05-layout-files)", Assert.Single(commands.Run("/saveui").Lines).Text, StringComparison.Ordinal);
        Assert.Contains("TODO(s05-chat-files)", Assert.Single(commands.Run("/log x").Lines).Text, StringComparison.Ordinal);
        Assert.Contains("TODO(s05-chat-files)", Assert.Single(commands.Run("/loadfile x").Lines).Text, StringComparison.Ordinal);
        Assert.Contains("TODO(s05-render-preferences)", Assert.Single(commands.Run("/render fov 90").Lines).Text, StringComparison.Ordinal);
        Assert.Empty(recorder.Calls);
    }

    // ------------------------------------------------------------------ /endurance

    [Fact]
    public void Endurance_prints_the_exe_s_paragraph_in_type_0_whatever_the_words()
    {
        // DoEndurance (11.6096 0x0057D3C0) pushes the paragraph at 0x007DF318; the test's text is made up (nothing of the exe is in the repository).
        var commands = Make(out _);
        commands.ExeText = static () => RetailExeText.From(new Dictionary<uint, string> { [RetailExeText.EnduranceHelpText] = "A made-up paragraph.\nIts second line." });
        Assert.Equal([new ChatCommandLine(0, "A made-up paragraph.\nIts second line.")], commands.Run("/endurance").Lines);
        Assert.Equal([new ChatCommandLine(0, "A made-up paragraph.\nIts second line.")], commands.Run("/endurance please").Lines);

        // The exe's paragraph ends with a line break; AddTextToScroll (0x005649F0) trims line breaks off both ends, inner ones stay.
        commands.ExeText = static () => RetailExeText.From(new Dictionary<uint, string> { [RetailExeText.EnduranceHelpText] = "\nA made-up paragraph.\nIts second line.\n" });
        Assert.Equal([new ChatCommandLine(0, "A made-up paragraph.\nIts second line.")], commands.Run("/endurance").Lines);

        commands.ExeText = static () => RetailExeText.Missing("no acclient.exe here");
        var missing = commands.Run("/endurance");
        Assert.Contains("no acclient.exe here", Assert.Single(missing.Lines).Text, StringComparison.Ordinal);
        Assert.Contains("TODO(s05-endurance-exe)", missing.TodoMessage, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ /framerate

    private sealed class Display : IFramerateDisplayCommands
    {
        public bool Shown { get; private set; }

        public int Sets { get; private set; }

        public void SetFramerateDisplay(bool show)
        {
            Shown = show;
            Sets++;
        }
    }

    [Fact]
    public void Framerate_toggles_the_display_and_any_word_is_retail_s_line()
    {
        // DoFrameRate (11.6096 0x005715A0) and CM_UI::SendNotice_SetFramerateDisplay (0x0047A450); nothing printed.
        var commands = Make(out _);
        var display = new Display();
        commands.Framerate = display;
        Assert.Empty(commands.Run("/framerate").Lines);
        Assert.True(display.Shown);
        Assert.Empty(commands.Run("/framerate").Lines);
        Assert.False(display.Shown);
        Assert.Equal([new ChatCommandLine(ChatTextTypes.SpewBox, "Unexpected arguments to @framerate")], commands.Run("/framerate on").Lines);
        Assert.Equal(2, display.Sets);
    }

    [Fact]
    public void Retail_framerate_keeps_its_flag_for_the_process_so_a_new_display_needs_two_commands()
    {
        // G9: fShowFramerate is a process global; a display made again at a new world entry starts hidden while the flag may be set, and the first /framerate then only clears it.
        var first = Make(out _, retail: true);
        var before = new Display();
        first.Framerate = before;
        first.Run("/framerate");
        var flag = before.Shown;

        var second = Make(out _, retail: true);
        var after = new Display();
        second.Framerate = after;
        second.Run("/framerate");
        Assert.Equal(!flag, after.Shown); // follows the process's flag, not the new display
        first.Run("/framerate"); // put the process's flag back for any other test
        Assert.Equal(flag, before.Shown);
    }

    // ------------------------------------------------------------------ /render

    [Theory]
    [InlineData("/render radius 10", "Landscape radius set", 10u, null)]
    [InlineData("/render RADIUS 25", "Landscape radius set", 25u, null)]
    [InlineData("/render radius 26", "Radius must be between 5 and 25", 8u, null)]
    [InlineData("/render radius ten", "Radius must be between 5 and 25", 8u, null)] // atoi reads 0
    [InlineData("/render radius 7x", "Landscape radius set", 7u, null)] // atoi stops at the x
    [InlineData("/render radius", "Must specify a radius", 8u, null)]
    [InlineData("/render fov 120", "Field of view set", 8u, 120f)]
    [InlineData("/render fov 9", "Field of view must be between 10 and 160", 8u, null)]
    [InlineData("/render fov", "Must specify a field of view", 8u, null)]
    public void Render_sets_retail_s_two_preferences_within_their_bounds(string line, string status, uint radius, float? fov)
    {
        // GraphicsOptions::HandleRenderOption (11.6096 0x00455D50): UIPreferences::ModifyPreference of Render.LandscapeDrawDistance (5 to 25) or Render.FieldOfView (10 to 160); the status in type 0x1A.
        var commands = Make(out _);
        var prefs = new UserPreferences();
        commands.Preferences = () => prefs;
        var result = commands.Run(line);
        Assert.Equal([new ChatCommandLine(ChatTextTypes.SpewBox, status)], result.Lines);
        Assert.False(result.Failed);
        Assert.Equal(radius, prefs.GetChoice("Render.LandscapeDrawDistance"));
        Assert.Equal(fov ?? 90f, prefs.GetFloat("Render.FieldOfView"));
    }

    [Fact]
    public void Render_with_no_option_or_usage_prints_the_usage_and_fails_and_an_unknown_option_does_nothing()
    {
        var commands = Make(out _);
        var prefs = new UserPreferences();
        commands.Preferences = () => prefs;
        foreach (var line in (string[])["/render", "/render usage", "/render USAGE more"])
        {
            var result = commands.Run(line);
            Assert.Equal([new ChatCommandLine(0, ChatCommands.RenderUsage)], result.Lines); // the 0x26 line follows only under G3
            Assert.True(result.Failed);
        }

        var unknown = commands.Run("/render gamma 2");
        Assert.Empty(unknown.Lines);
        Assert.False(unknown.Failed);
        Assert.False(prefs.Dirty);
    }

    [Fact]
    public void Retail_render_reads_its_option_from_the_second_word()
    {
        // G10: HandleRenderOption reads argv[1] of the words after the command, so "/render radius 10" reads "10" as the option and changes nothing; "/render x radius 10" sets it.
        var commands = Make(out _, retail: true);
        var prefs = new UserPreferences();
        commands.Preferences = () => prefs;
        Assert.Empty(commands.Run("/render radius 10").Lines);
        Assert.Equal(8u, prefs.GetChoice("Render.LandscapeDrawDistance"));
        Assert.Equal([new ChatCommandLine(ChatTextTypes.SpewBox, "Landscape radius set")], commands.Run("/render x radius 10").Lines);
        Assert.Equal(10u, prefs.GetChoice("Render.LandscapeDrawDistance"));
        var usage = commands.Run("/render radius");
        Assert.Equal([new ChatCommandLine(0, ChatCommands.RenderUsage), new ChatCommandLine(ChatTextTypes.SpewBox, Invalid)], usage.Lines);
    }

    // ------------------------------------------------------------------ the layout files

    private sealed class Layouts : IUiLayoutCommands
    {
        public List<string> Calls { get; } = [];

        public void SaveLayoutFile(string name) => Calls.Add("save:" + name);

        public void LoadLayoutFile(string name) => Calls.Add("load:" + name);
    }

    [Theory]
    [InlineData("/saveui", "save:", null)]
    [InlineData("/saveui mine", "save:mine", null)]
    [InlineData("/loadui", "load:", null)]
    [InlineData("/LOADUI mine", "load:mine", null)]
    [InlineData("/saveui 0123456789abcdef", "save:0123456789abcdef", null)] // 16 characters: the line allows them
    [InlineData("/saveui 0123456789abcdefg", null, "The file name must be 16 characters or less.")]
    [InlineData("/loadui a b", null, "Please use @help loadui for proper usage.")]
    [InlineData("/saveui a b", null, "Please use @help saveui for proper usage.")]
    [InlineData("/saveautoui", "save:#auto", null)]
    [InlineData("/loadautoui", "load:#auto", null)]
    [InlineData("/saveautoui x", null, "Please use @help saveautoui for proper usage.")]
    [InlineData("/loadautoui x", null, "Please use @help loadautoui for proper usage.")]
    public void The_layout_commands_parse_as_retail_and_post_their_notice(string line, string? call, string? text)
    {
        // DoSaveUI 0x00570DC0, DoLoadUI 0x00570F20, DoSaveAutoUI 0x00571080, DoLoadAutoUI 0x00571100: the lines in type 0x1A; the notices print nothing.
        var commands = Make(out _);
        var layouts = new Layouts();
        commands.Layouts = layouts;
        var result = commands.Run(line);
        Assert.Equal(call is null ? [] : [call], layouts.Calls);
        Assert.Equal(text is null ? [] : [new ChatCommandLine(ChatTextTypes.SpewBox, text)], result.Lines);
        Assert.False(result.Failed);
    }

    [Fact]
    public void Retail_layout_names_stop_at_15_characters_and_a_name_with_a_folder_is_refused()
    {
        // G11: the length test counts the terminator against 16. A folder, a drive or ".." is Lifestone's refusal (the files stay in the user data).
        var retail = Make(out _, retail: true);
        var layouts = new Layouts();
        retail.Layouts = layouts;
        Assert.Equal("The file name must be 16 characters or less.", Assert.Single(retail.Run("/saveui 0123456789abcdef").Lines).Text);
        retail.Run("/saveui 0123456789abcde");
        Assert.Equal(["save:0123456789abcde"], layouts.Calls);

        var commands = Make(out _);
        commands.Layouts = layouts;
        foreach (var name in (string[])["..\\up", "c:x", "a/b", "x..y"])
        {
            Assert.StartsWith("Lifestone: a layout is kept", Assert.Single(commands.Run("/loadui " + name).Lines).Text, StringComparison.Ordinal);
        }

        Assert.Single(layouts.Calls);
    }

    // ------------------------------------------------------------------ /log and /loadfile

    private sealed class Files : IChatFileCommands
    {
        public List<string> Calls { get; } = [];

        public bool Open { get; set; } = true;

        public bool HasCopy { get; set; }

        public ChatFileLoad Load { get; set; } = ChatFileLoad.Loaded;

        public bool StartCopy(string name)
        {
            Calls.Add("start:" + name);
            return Open;
        }

        public bool CloseCopy()
        {
            Calls.Add("close");
            return HasCopy;
        }

        public ChatFileLoad LoadFile(string name, uint windowId)
        {
            Calls.Add("load:" + name + "@" + windowId);
            return Load;
        }
    }

    [Theory]
    [InlineData("/log chat", "start:chat.txt", "Copying chat to chat.txt.  Run command again with no arguments to turn off logging.")]
    [InlineData("/log my chat.log", "start:my chat.log", "Copying chat to my chat.log.  Run command again with no arguments to turn off logging.")]
    public void Log_names_the_copy_adding_txt_to_a_name_with_no_extension(string line, string call, string text)
    {
        // DoSetOutput (11.6096 0x0057F200): JoinArgs, PSUtils::get_extension, StartCopyOutputToFile; the line in type 0.
        var commands = Make(out _);
        var files = new Files();
        commands.Files = files;
        Assert.Equal([new ChatCommandLine(0, text)], commands.Run(line).Lines);
        Assert.Equal([call], files.Calls);
    }

    [Fact]
    public void Log_says_when_the_copy_failed_closes_with_no_words_and_refuses_a_folder()
    {
        var commands = Make(out _);
        var files = new Files { Open = false };
        commands.Files = files;
        Assert.Equal([new ChatCommandLine(0, "Failed to redirect to file x.txt!")], commands.Run("/log x").Lines);

        files.HasCopy = true;
        Assert.Equal([new ChatCommandLine(0, "Chat output now directed only to the screen.")], commands.Run("/log").Lines); // after CloseLogFile's own line (DoSetOutput)
        files.HasCopy = false;
        Assert.Equal([new ChatCommandLine(0, "Please specify a file to append chat messages to.")], commands.Run("/log").Lines);

        files.Calls.Clear();
        Assert.StartsWith("Lifestone: /log keeps its files", Assert.Single(commands.Run("/log ../secrets").Lines).Text, StringComparison.Ordinal);
        Assert.StartsWith("Lifestone: /log keeps its files", Assert.Single(commands.Run("/log chat.").Lines).Text, StringComparison.Ordinal); // get_extension finds none: "chat..txt"
        Assert.StartsWith("Lifestone: /log keeps its files", Assert.Single(commands.Run("/log c:\\x.txt").Lines).Text, StringComparison.Ordinal);
        Assert.Empty(files.Calls);
    }

    [Theory]
    [InlineData(ChatFileLoad.Loaded, null)]
    [InlineData(ChatFileLoad.NotOpened, "Cannot open file my file.txt")]
    public void Loadfile_runs_the_file_in_the_typing_window_or_says_it_cannot_open_it(ChatFileLoad load, string? text)
    {
        // DoLoadFile (11.6096 0x005826F0): JoinArgs; "You must provide a file name." and "Cannot open file NAME" in type 0x1A.
        var commands = Make(out _);
        var files = new Files { Load = load };
        commands.Files = files;
        var result = commands.Run("/loadfile my file.txt", 3);
        Assert.Equal(["load:my file.txt@3"], files.Calls);
        Assert.Equal(text is null ? [] : [new ChatCommandLine(ChatTextTypes.SpewBox, text)], result.Lines);
        Assert.Equal([new ChatCommandLine(ChatTextTypes.SpewBox, "You must provide a file name.")], commands.Run("/loadfile").Lines);
    }

    [Theory]
    [InlineData(ChatFileLoad.TooDeep, "runs files at most 8 deep")]
    [InlineData(ChatFileLoad.TooLarge, "reads files of at most 1048576 bytes")]
    public void Loadfile_says_so_when_lifestone_s_guards_stop_a_file(ChatFileLoad load, string text)
    {
        var commands = Make(out _);
        commands.Files = new Files { Load = load };
        var line = Assert.Single(commands.Run("/loadfile deep.txt").Lines);
        Assert.Equal(ChatTextTypes.System, line.Type);
        Assert.Contains(text, line.Text, StringComparison.Ordinal);
        Assert.StartsWith("Lifestone:", line.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_file_lines_are_fgets_pieces_with_the_line_end_gone_and_the_date_in_place()
    {
        // LoadFile (11.6096 0x00582590) reads with fgets into 1,024 bytes; MakeLoadFileVariableSubstitutions (0x00581450) drops "\n" and puts strftime("%Y-%m-%d-%a") for %DATE%.
        var monday = new DateTime(2026, 11, 23, 9, 30, 0, DateTimeKind.Local);
        var longLine = new string('x', 1030);
        var lines = ChatCommands.LoadFileLines("/day\r\nsaid on %DATE%, again %DATE%\n\n" + longLine + "\nlast", monday).ToList();
        Assert.Equal(["/day", "said on 2026-11-23-Mon, again 2026-11-23-Mon", string.Empty, new string('x', 1023), new string('x', 7), "last"], lines);
        Assert.Empty(ChatCommands.LoadFileLines(string.Empty, monday));
    }

    [Theory]
    [InlineData("chat.txt", true)]
    [InlineData("my chat log.txt", true)]
    [InlineData("#auto", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("..", false)]
    [InlineData("a..b", false)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("c:a", false)]
    [InlineData("name.", false)]
    [InlineData("name ", false)]
    [InlineData("a*b", false)]
    [InlineData("a\tb", false)]
    public void A_chat_file_name_is_bare(string name, bool bare) => Assert.Equal(bare, ChatFiles.IsBareName(name));

    // ------------------------------------------------------------------ the process's chat files

    [Fact]
    public void The_chat_files_copy_lines_to_the_open_file_close_it_and_refuse_a_large_read()
    {
        var store = new MemoryChatFileStore();
        var log = new RecordingLogSink();
        var files = new ChatFiles(store, log);
        Assert.False(files.CloseCopy());
        files.Copy("before any copy");
        Assert.True(files.StartCopy("chat.txt"));
        Assert.Equal("chat.txt", files.CopyName);
        files.Copy("one");
        files.Copy("two");
        Assert.True(files.CloseCopy());
        files.Copy("after");
        Assert.Equal("one\ntwo\n", store.TextOf("chat.txt"));
        Assert.Null(files.CopyName);

        // OnShutdown (11.6096 0x0057BBA0) runs CloseLogFile: with no chat in a world, the closing line is written here, then the copy closes.
        Assert.False(files.Shutdown());
        Assert.True(files.StartCopy("end.txt"));
        files.Copy("last words");
        Assert.True(files.Shutdown());
        Assert.Null(files.CopyName);
        Assert.Equal("last words\nChat log end.txt closed.\n", store.TextOf("end.txt"));

        store.Put("big.txt", new string('a', (int)ChatFiles.MaxReadBytes + 1));
        Assert.Null(files.Read("big.txt", out var tooLarge));
        Assert.True(tooLarge);
        Assert.Null(files.Read("none.txt", out tooLarge));
        Assert.False(tooLarge);
        Assert.Throws<ChatFileException>(() => store.Append("../out.txt", "x"));
    }

    // ------------------------------------------------------------------ /friends old over the Action API

    [Fact]
    public void Friends_old_sends_0xF7CD_and_aces_answer_line_confirms_it()
    {
        // Proto_UI::SendFriendsCommand (11.6096 0x00547810) with command 0 and an empty name; ACE's FriendsOldHandler answers one Broadcast line.
        var r = new WorldActionRig();
        var handle = r.H.Api.FriendsOld(ActionSource.Ui);
        r.Tick();
        var send = Assert.Single(r.H.Net.Of(FakeSendKind.FriendsOld));
        Assert.Equal((0u, string.Empty), (send.Guid, send.Text));
        Assert.Null(handle.Outcome);
        r.H.ServerMessage("That command is not used in the emulator.");
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, handle.Outcome!.Value.Kind);
    }

    private sealed class View(ActionHarness h) : IGameSessionView
    {
        public GameState State => h.State;

        public IEventBus Events => h.R.Bus;

        public IActionApi Actions => h.Api;

        public PlayerTools Tools => null!;

        public SessionClock Clock => h.R.Clock;

        public ActionLog ActionLog => h.ActionLog;

        public LinkStats Link => default;
    }
}

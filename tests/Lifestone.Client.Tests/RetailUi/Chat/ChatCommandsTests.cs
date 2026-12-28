using System.Reflection;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session.Autopilot;

namespace Lifestone.Client.Tests.RetailUi.Chat;

/// <summary>
/// The entry's '/' commands (docs/retail-ui.md section 21.2): retail's <c>DoCommand</c> parse (the first word, case-blind; the arguments joined with single spaces),
/// the comma rule of <c>DoTell</c>, the reply and retell memories, the emote, AFK, the two recalls, the commands answered by name, the unknown command sent on to the
/// server, and the talk focus rule (<see cref="ChatCommands.Say"/>). No dats: the Action API is a recording proxy.
/// </summary>
public sealed class ChatCommandsTests
{
    private const string Null = "<null>";

    private static (ChatCommands Commands, Recorder Recorder) Make(string? lastTeller = null, bool afk = false)
    {
        var actions = DispatchProxy.Create<IActionApi, Recorder>();
        var recorder = (Recorder)(object)actions;
        return (new ChatCommands(actions, () => lastTeller, () => afk), recorder);
    }

    // ------------------------------------------------------------------ tell

    [Theory]
    [InlineData("/t Lifestone Tools, hello")]
    [InlineData("/tell Lifestone Tools, hello")]
    [InlineData("/TELL Lifestone Tools, hello")]
    [InlineData("/send Lifestone Tools, hello")]
    [InlineData("/whisper Lifestone Tools, hello")]
    [InlineData("/w Lifestone Tools, hello")]
    [InlineData("  /t   Lifestone   Tools ,   hello  ")]
    [InlineData("/t +Lifestone Tools, hello")]
    public void A_tell_names_the_player_up_to_the_comma_and_sends_the_rest_from_the_Ui(string line)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("Tell", call.Name);
        Assert.Equal(["Lifestone Tools", "hello"], call.Args);
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.Equal(ActionKind.Tell, Assert.IsAssignableFrom<ActionHandle>(result.Handle).Kind);
        Assert.Equal("Lifestone Tools", commands.LastTellee);
        Assert.Empty(result.Lines);
    }

    [Fact]
    public void A_tell_keeps_the_commas_after_the_first_and_collapses_runs_of_spaces_as_retail_joins_the_words()
    {
        var (commands, recorder) = Make();
        commands.Run("/t Bob, one,  two   three, four");
        Assert.Equal(["Bob", "one, two three, four"], Assert.Single(recorder.Calls).Args);
    }

    [Theory]
    [InlineData("/t Bob hello")]
    [InlineData("/t")]
    [InlineData("/t , hello")]
    [InlineData("/tell ,")]
    public void A_tell_without_a_name_before_a_comma_gets_retails_usage_line_and_sends_nothing(string line)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        Assert.Empty(recorder.Calls);
        Assert.Null(result.Handle);
        var shown = Assert.Single(result.Lines);
        Assert.Equal(new ChatCommandLine(ChatTextTypes.SpewBox, "Use comma after the name for targeted chat."), shown);
        Assert.Null(commands.LastTellee);
    }

    [Fact]
    public void A_tell_with_no_text_is_handed_on_empty_and_the_action_layer_refuses_it()
    {
        var (commands, recorder) = Make();
        commands.Run("/t Bob,");
        Assert.Equal(["Bob", ""], Assert.Single(recorder.Calls).Args);
    }

    // ------------------------------------------------------------------ reply and retell

    [Theory]
    [InlineData("/r thanks")]
    [InlineData("/reply thanks")]
    [InlineData("/rp thanks")]
    [InlineData("/R thanks")]
    public void A_reply_tells_the_last_teller(string line)
    {
        var (commands, recorder) = Make(lastTeller: "Holtburg Hunter");
        var result = commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("Tell", call.Name);
        Assert.Equal(["Holtburg Hunter", "thanks"], call.Args);
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.NotNull(result.Handle);
    }

    [Fact]
    public void A_reply_with_no_one_to_reply_to_says_so_in_retails_words_and_sends_nothing()
    {
        var (commands, recorder) = Make(lastTeller: null);
        var result = commands.Run("/r thanks");
        Assert.Empty(recorder.Calls);
        Assert.Equal(new ChatCommandLine(ChatTextTypes.SpewBox, "Someone must @tell you first!"), Assert.Single(result.Lines));
    }

    [Fact]
    public void A_reply_with_no_text_asks_for_it_before_looking_for_a_teller()
    {
        var (commands, recorder) = Make(lastTeller: "Holtburg Hunter");
        var result = commands.Run("/r");
        Assert.Empty(recorder.Calls);
        Assert.Equal(new ChatCommandLine(ChatTextTypes.SpewBox, "You must specify the text you wish to say!"), Assert.Single(result.Lines));
    }

    [Fact]
    public void A_retell_goes_to_the_last_player_this_one_told()
    {
        var (commands, recorder) = Make();
        var none = commands.Run("/rt hi again");
        Assert.Empty(recorder.Calls);
        Assert.Equal("You must first provide a name using @tell", Assert.Single(none.Lines).Text);

        commands.Run("/t Bob, hi");
        commands.Run("/retell hi again");
        Assert.Equal(2, recorder.Calls.Count);
        Assert.Equal(["Bob", "hi again"], recorder.Calls[1].Args);
    }

    // ------------------------------------------------------------------ say and emote

    [Theory]
    [InlineData("/e waves hello", "waves hello")]
    [InlineData("/emote waves   hello", "waves hello")]
    [InlineData("/em waves", "waves")]
    [InlineData("/me waves", "waves")]
    [InlineData("/EMOTE waves", "waves")]
    public void An_emote_sends_its_text_from_the_Ui(string line, string text)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("Emote", call.Name);
        Assert.Equal([text], call.Args);
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.Equal(ActionKind.Emote, result.Handle!.Kind);
    }

    [Fact]
    public void An_empty_emote_does_nothing_as_retails_does()
    {
        var (commands, recorder) = Make();
        var result = commands.Run("/e");
        Assert.Empty(recorder.Calls);
        Assert.Empty(result.Lines);
        Assert.Null(result.Handle);
    }

    [Theory]
    [InlineData("/say hello there")]
    [InlineData("/s hello there")]
    public void Say_is_local_speech(string line)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("Talk", call.Name);
        Assert.Equal(["hello there"], call.Args);
        Assert.True(result.IsTalk);
    }

    // ------------------------------------------------------------------ afk

    [Theory]
    [InlineData("/afk")]
    [InlineData("/afk on")]
    [InlineData("/AFK ON")]
    public void Afk_turns_the_mode_on_when_it_is_off(string line)
    {
        var (commands, recorder) = Make(afk: false);
        var result = commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("SetAfk", call.Name);
        Assert.Equal(["True", Null], call.Args);
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.NotNull(result.SuccessLine);
    }

    [Theory]
    [InlineData("/afk")]
    [InlineData("/afk on")]
    public void Afk_on_while_away_sends_nothing(string line)
    {
        var (commands, recorder) = Make(afk: true);
        commands.Run(line);
        Assert.Empty(recorder.Calls);
    }

    [Fact]
    public void Afk_off_turns_the_mode_off_only_while_away()
    {
        var (away, awayCalls) = Make(afk: true);
        away.Run("/afk off");
        var call = Assert.Single(awayCalls.Calls);
        Assert.Equal(["False", Null], call.Args);

        var (back, backCalls) = Make(afk: false);
        back.Run("/afk off");
        Assert.Empty(backCalls.Calls);
    }

    [Fact]
    public void Afk_msg_sets_the_message_alone_with_retails_confirmation_line()
    {
        var (commands, recorder) = Make();
        var result = commands.Run("/afk msg  gone   to  lunch ");
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("SetAfkMessage", call.Name);
        Assert.Equal(["gone to lunch"], call.Args); // the mode is left as it is: no SetAfk call
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.Equal(new ChatCommandLine(0, "New AFK message set: gone to lunch"), Assert.Single(result.Lines));
        Assert.Null(result.TodoKey);
    }

    [Fact]
    public void Afk_msg_is_cut_at_retails_limit_and_an_empty_one_uses_the_default_words()
    {
        var (commands, recorder) = Make();
        commands.Run("/afk msg " + new string('x', 300));
        Assert.Equal(ChatCommands.AfkMessageLimit, recorder.Calls[0].Args[0].Length);

        var result = commands.Run("/afk msg");
        Assert.Equal([""], recorder.Calls[1].Args);
        Assert.Equal("New AFK message set: I am currently away from the keyboard.", Assert.Single(result.Lines).Text);
    }

    [Fact]
    public void Afk_with_another_word_gets_a_usage_line_and_sends_nothing()
    {
        var (commands, recorder) = Make();
        var result = commands.Run("/afk gone");
        Assert.Empty(recorder.Calls);
        Assert.Equal(ChatTextTypes.SpewBox, Assert.Single(result.Lines).Type);
        Assert.Equal("chat:afk-help", result.TodoKey);
    }

    // ------------------------------------------------------------------ recalls

    [Theory]
    [InlineData("/house recall")]
    [InlineData("/hou recall")]
    [InlineData("/HOUSE Recall")]
    public void M6_villa_house_recall_asks_for_the_house_recall_from_the_Ui(string line)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("RecallHouse", call.Name);
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.Equal(ActionKind.RecallHouse, result.Handle!.Kind);
        Assert.Contains("house recall did not happen", result.FailurePrefix, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/house")]
    [InlineData("/house nonsense")]
    public void S05_a_house_line_with_no_known_subcommand_gets_retails_usage_line_and_sends_nothing(string line)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        Assert.Empty(recorder.Calls);
        Assert.Equal("Please see @help House for more information on how to use this command", Assert.Single(result.Lines).Text);
    }

    [Theory]
    [InlineData("/lifestone")]
    [InlineData("/lif")]
    [InlineData("/ls")]
    [InlineData("/LIFESTONE")]
    public void The_lifestone_command_asks_for_the_recall_from_the_Ui(string line)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("RecallLifestone", call.Name);
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.Equal(ActionKind.RecallLifestone, result.Handle!.Kind);
        Assert.Contains("lifestone recall did not happen", result.FailurePrefix, StringComparison.Ordinal);
        Assert.NotNull(result.SuccessLine);
    }

    [Theory]
    [InlineData("/marketplace")]
    [InlineData("/mar")]
    [InlineData("/mp")]
    public void The_marketplace_command_asks_for_the_recall_from_the_Ui(string line)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("RecallMarketplace", call.Name);
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.Equal(ActionKind.RecallMarketplace, result.Handle!.Kind);
    }

    [Theory]
    [InlineData("/lifestone now", "lifestone")]
    [InlineData("/mp now", "marketplace")]
    public void A_recall_given_arguments_points_to_the_help_and_does_not_recall(string line, string word)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        Assert.Empty(recorder.Calls);
        Assert.Equal(new ChatCommandLine(ChatTextTypes.SpewBox, "Please see @help " + word + " for more information on how to use this command."), Assert.Single(result.Lines));
    }

    // ------------------------------------------------------------------ answered by name, and unknown

    [Fact]
    public void A_name_outside_retails_table_goes_to_the_server_as_Talk_with_an_at_sign_as_retail_sends_it()
    {
        var (commands, recorder) = Make();
        var result = commands.Run("/acehelp  now");
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("Talk", call.Name);
        Assert.Equal(["@acehelp  now"], call.Args);
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.True(result.IsTalk);
        Assert.Empty(result.Lines);
    }

    [Fact]
    public void A_blank_line_runs_nothing()
    {
        var (commands, recorder) = Make();
        Assert.Same(ChatCommandResult.Nothing, commands.Run("   "));
        Assert.Empty(recorder.Calls);
    }

    [Theory]
    [InlineData("/tell x, y", true)]
    [InlineData("   /tell", true)]
    [InlineData("@help", true)] // S05: OnChatCommand runs '@' lines through DoCommand too
    [InlineData("hello /there", false)]
    [InlineData("", false)]
    public void A_line_that_starts_with_a_slash_or_an_at_sign_is_a_command(string line, bool expected) => Assert.Equal(expected, ChatCommands.IsCommand(line));

    // ------------------------------------------------------------------ the talk focus

    [Fact]
    public void The_All_focus_speaks_the_text_locally()
    {
        var (commands, recorder) = Make();
        var result = commands.Say(TalkFocus.All, "hello", "Bob");
        var call = Assert.Single(recorder.Calls);
        Assert.Equal(("Talk", ActionSource.Ui), (call.Name, call.Source));
        Assert.Equal(["hello"], call.Args);
        Assert.True(result.IsTalk);
    }

    [Fact]
    public void The_Selected_focus_tells_the_selected_creature_by_name()
    {
        var (commands, recorder) = Make();
        var result = commands.Say(TalkFocus.Selected, "hello", "Holtburg Hunter");
        var call = Assert.Single(recorder.Calls);
        Assert.Equal("Tell", call.Name);
        Assert.Equal(["Holtburg Hunter", "hello"], call.Args);
        Assert.Equal(ActionSource.Ui, call.Source);
        Assert.False(result.IsTalk);
        Assert.Contains("Holtburg Hunter", result.FailurePrefix, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void The_Selected_focus_with_nothing_selected_says_so_and_sends_nothing(string? selected)
    {
        var (commands, recorder) = Make();
        var result = commands.Say(TalkFocus.Selected, "hello", selected);
        Assert.Empty(recorder.Calls);
        Assert.Null(result.Handle);
        Assert.Contains("select a creature", Assert.Single(result.Lines).Text, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ the autopilot's controls (M5 7 D145)

    private sealed class Controls : IAutopilotChatControls
    {
        public List<string> Calls { get; } = [];

        public IReadOnlyList<string> Settings(string action)
        {
            Calls.Add(action);
            return [action + " line"];
        }

        public string Stop()
        {
            Calls.Add("stop");
            return "stopped line";
        }

        public string Auto()
        {
            Calls.Add("auto");
            return "auto line";
        }

        public string Run(AutopilotTask task)
        {
            Calls.Add("run:" + task.Name);
            return "run line " + task.Name;
        }
    }

    [Theory]
    [InlineData("/stop", "stop", "stopped line")]
    [InlineData("/STOP", "stop", "stopped line")]
    [InlineData("  /stop  ", "stop", "stopped line")]
    [InlineData("/stop now please", "stop", "stopped line")]
    [InlineData("/auto", "auto", "auto line")]
    [InlineData("/Auto", "auto", "auto line")]
    [InlineData("/auto,", "auto", "auto line")]
    [InlineData("/auto settings", "settings", "settings line")]
    [InlineData("/AUTO   Check", "check", "check line")]
    [InlineData("/auto reload", "reload", "reload line")]
    public void M5_7_D145_stop_and_auto_are_the_clients_own_commands_answered_with_a_local_line_and_never_sent(string line, string call, string answer)
    {
        var (commands, recorder) = Make();
        var controls = new Controls();
        commands.Autopilot = controls;
        var result = commands.Run(line);
        Assert.Empty(recorder.Calls); // never sent: the recording Action API throws on anything but the chat's calls and saw none
        Assert.Null(result.Handle);
        Assert.False(result.IsTalk);
        Assert.True(result.ClientHandled);
        Assert.Equal(new ChatCommandLine(ChatTextTypes.System, answer), Assert.Single(result.Lines));
        Assert.Equal([call], controls.Calls);
        Assert.Null(result.TodoKey);
    }

    [Theory]
    [InlineData("/auto level-up", "run:job")]
    [InlineData("/AUTO Level-Up", "run:job")]
    [InlineData("/auto errand", "run:errand")]
    [InlineData("/auto quest holtburg-sword", "run:quest:holtburg-sword")]
    [InlineData("/auto quest:holtburg-sword", "run:quest:holtburg-sword")]
    public void M6_6_MD1_auto_with_a_task_chooses_it_through_the_controls_and_sends_nothing(string line, string call)
    {
        var (commands, recorder) = Make();
        var controls = new Controls();
        commands.Autopilot = controls;
        var result = commands.Run(line);
        Assert.Empty(recorder.Calls);
        Assert.Null(result.Handle);
        Assert.True(result.ClientHandled);
        Assert.Equal([call], controls.Calls);
        Assert.Equal("run line " + call[4..], Assert.Single(result.Lines).Text);
    }

    [Theory]
    [InlineData("/auto banana")]
    [InlineData("/auto reload other.ini")]
    [InlineData("/auto quest")] // no key
    [InlineData("/auto quest a b")]
    [InlineData("/auto errand now")]
    [InlineData("/auto level-up please")]
    public void M6_6_MD1_auto_with_an_unknown_argument_answers_its_usage_and_starts_nothing(string line)
    {
        var (commands, recorder) = Make();
        var controls = new Controls();
        commands.Autopilot = controls;
        var result = commands.Run(line);
        Assert.Empty(recorder.Calls);
        Assert.Empty(controls.Calls);
        Assert.Null(result.Handle);
        Assert.True(result.ClientHandled);
        var text = Assert.Single(result.Lines).Text;
        Assert.Contains("/auto [level-up | level-up quest <key> | quest <key> | errand]", text, StringComparison.Ordinal); // M6 14: the start quest joins the usage
        Assert.Contains("nothing was started", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/auto quest:")]
    [InlineData("/auto quest:Upper")] // the key is the quest file's name in lower case
    public void M6_6_MD1_auto_with_a_bad_quest_key_names_it_and_starts_nothing(string line)
    {
        var (commands, _) = Make();
        var controls = new Controls();
        commands.Autopilot = controls;
        var result = commands.Run(line);
        Assert.Empty(controls.Calls);
        Assert.True(result.ClientHandled);
        Assert.Contains("names no quest key", Assert.Single(result.Lines).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void M6_6_MD1_a_refusal_from_the_controls_is_the_chat_line_and_auto_with_a_task_without_an_autopilot_says_so()
    {
        var (commands, _) = Make();
        Assert.Equal(ChatCommands.NoAutopilotLine, Assert.Single(commands.Run("/auto errand").Lines).Text);
        commands.Autopilot = new Refusing();
        Assert.Equal("refused: nothing was started", Assert.Single(commands.Run("/auto quest:x").Lines).Text);
    }

    private sealed class Refusing : IAutopilotChatControls
    {
        public string Stop() => "stop";

        public string Auto() => "auto";

        public string Run(AutopilotTask task) => "refused: nothing was started";
    }

    private sealed class Answering(string auto) : IAutopilotChatControls
    {
        public string Stop() => "She stops where she stands.";

        public string Auto() => auto;

        public string Run(AutopilotTask task) => $"It checks her state first, then does her {task.Name}.";

        public IReadOnlyList<string>? Command(string name, string line) => name is "status" or "trip" ? ["Hunting in Holtburg.", $"Her {name} is on its way to her."] : null;
    }

    /// <summary>Whatever the autopilot answers to a typed line says "he" of a man: a refused start, the stop, a task, and an order's own lines. A woman, and a character the server has not described yet, read it as it is written.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(2)]
    [InlineData(AutopilotVoice.Man)]
    public void The_autopilots_answers_go_by_the_gender_the_server_sent(int? gender)
    {
        var refusal = AutopilotHostLogic.PolicyRefusal(new AutopilotOptions { Job = AutopilotJob.LevelUp, Climber = "Hazzard", CharacterPolicy = Policies.Of("plays_as = climber") })!;
        Assert.EndsWith("which has it and the rest of her values)", refusal, StringComparison.Ordinal);
        var state = new GameState();
        if (gender is { } sent)
        {
            state.Self.Qualities.Ints[PlayerQualities.GenderProperty] = sent;
        }

        var (commands, recorder) = Make();
        commands.State = () => state;
        commands.Autopilot = new Answering("The autopilot did not start: " + refusal);
        string Said(string line) => string.Join(" / ", commands.Run(line).Lines.Select(l => l.Text));

        var (she, her) = gender == AutopilotVoice.Man ? ("He", "his") : ("She", "her");
        Assert.EndsWith($"which has it and the rest of {her} values)", Said("/auto"), StringComparison.Ordinal);
        Assert.Equal($"{she} stops where {she.ToLowerInvariant()} stands.", Said("/stop"));
        Assert.Equal($"It checks {her} state first, then does {her} errand.", Said("/auto errand"));
        foreach (var order in new[] { "status", "trip" })
        {
            Assert.Equal($"Hunting in Holtburg. / {(her == "his" ? "His" : "Her")} {order} is on its way to {(her == "his" ? "him" : "her")}.", Said("/" + order));
        }

        Assert.Empty(recorder.Calls);
    }

    [Theory]
    [InlineData("/stop")]
    [InlineData("/auto")]
    public void M5_7_D145_stop_and_auto_without_an_autopilot_say_so_and_still_send_nothing(string line)
    {
        var (commands, recorder) = Make();
        var result = commands.Run(line);
        Assert.Empty(recorder.Calls);
        Assert.Null(result.Handle);
        Assert.Equal(new ChatCommandLine(ChatTextTypes.System, ChatCommands.NoAutopilotLine), Assert.Single(result.Lines));
    }

    [Theory]
    [InlineData("/stop-now")] // ACE's own command: a different name, still the server's
    [InlineData("/stopall")]
    [InlineData("/autorun")]
    public void M5_7_D145_names_that_only_start_like_stop_or_auto_are_not_the_controls_and_go_to_the_server(string line)
    {
        var (commands, recorder) = Make();
        var controls = new Controls();
        commands.Autopilot = controls;
        var result = commands.Run(line);
        Assert.Empty(controls.Calls);
        Assert.True(result.IsTalk);
        Assert.Equal("@" + line[1..], Assert.Single(Assert.Single(recorder.Calls).Args));
    }

    [Fact]
    public void M5_7_D145_neither_control_is_a_name_of_retails_client_table()
    {
        // InitializeCommands (11.6096 0x005827F0): the names the parser builds, the channels and the rest of the table. /stop and /auto are none of them, so Lifestone's two take no retail command's place.
        var table = ChatCommands.RetailNames.Concat(ChatCommands.TurbineNames).ToList(); // S05: the table is data now
        Assert.True(table.Count > 50, "the table's sets were read: " + table.Count);
        Assert.DoesNotContain(table, static n => n.Equals(ChatCommands.StopCommand, StringComparison.OrdinalIgnoreCase) || n.Equals(ChatCommands.AutoCommand, StringComparison.OrdinalIgnoreCase));
        string[] built = ["tell", "t", "send", "whisper", "w", "reply", "r", "rp", "retell", "rt", "say", "s", "e", "em", "emote", "me", "afk", "lifestone", "lif", "ls", "marketplace", "mar", "mp"];
        Assert.DoesNotContain(ChatCommands.StopCommand, built);
        Assert.DoesNotContain(ChatCommands.AutoCommand, built);
    }

    // ------------------------------------------------------------------ what comes of an action

    [Fact]
    public void A_failed_action_is_reported_with_its_prefix_and_the_servers_detail()
    {
        Assert.Equal(
            "Lifestone: the lifestone recall did not happen (YoureTooBusy).",
            ChatCommands.FailureLine("the lifestone recall did not happen", new ActionOutcome(ActionOutcomeKind.ServerError, 0x001D, "YoureTooBusy")));
        Assert.Equal("Lifestone: your message was not sent (Refused).", ChatCommands.FailureLine("your message was not sent", new ActionOutcome(ActionOutcomeKind.Refused)));
    }

    /// <summary>An <see cref="IActionApi"/> that records the chat-related calls and answers a handle for each; anything else is not part of the chat.</summary>
    public class Recorder : DispatchProxy
    {
        private long _nextId;

        /// <summary>The calls so far.</summary>
        public List<Call> Calls { get; } = [];

        private static string Text(object? value) => value is null ? "<null>" : value.ToString()!;

        /// <summary>S05: a command message as "0xOPCODE u:1 s:name ...".</summary>
        public static string Describe(CommandMessage m) => "0x" + m.Opcode.ToString("X4", System.Globalization.CultureInfo.InvariantCulture) + string.Concat(m.Fields.Select(static f => f.IsText ? " s:" + f.Text : " u:" + f.Number));

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var name = targetMethod!.Name;
            var arguments = args ?? [];
            (ActionKind Kind, string[] Args)? recorded = name switch
            {
                nameof(IActionApi.Talk) => (ActionKind.Talk, [Text(arguments[0])]),
                nameof(IActionApi.Tell) => (ActionKind.Tell, [Text(arguments[0]), Text(arguments[1])]),
                nameof(IActionApi.Emote) => (ActionKind.Emote, [Text(arguments[0])]),
                nameof(IActionApi.SetAfk) => (ActionKind.SetAfk, [Text(arguments[0]), Text(arguments[1])]),
                nameof(IActionApi.SetAfkMessage) => (ActionKind.SetAfk, [Text(arguments[0])]),
                nameof(IActionApi.RecallLifestone) => (ActionKind.RecallLifestone, []),
                nameof(IActionApi.RecallMarketplace) => (ActionKind.RecallMarketplace, []),
                nameof(IActionApi.RecallHouse) => (ActionKind.RecallHouse, []), // M6 villa
                nameof(IActionApi.CommandAction) => (ActionKind.CommandAction, [Describe((CommandMessage)arguments[0]!)]), // S05
                nameof(IActionApi.ChatChannel) => (ActionKind.ChatChannel, [Text(arguments[0]), Text(arguments[1])]),
                nameof(IActionApi.TurbineChat) => (ActionKind.TurbineChat, [Text(arguments[0]), Text(arguments[1]), Text(arguments[2])]),
                nameof(IActionApi.SetCharacterOption) => (ActionKind.SetCharacterOption, [Text(arguments[0]), Text(arguments[1])]),
                nameof(IActionApi.Suicide) => (ActionKind.Suicide, []),
                nameof(IActionApi.SetDesiredComponentLevel) => (ActionKind.SetDesiredComponentLevel, [Text(arguments[0]), Text(arguments[1])]), // /fillcomps clear
                nameof(IActionApi.FriendsOld) => (ActionKind.FriendsOld, []), // /friends old
                _ => null,
            };
            if (recorded is not { } call)
            {
                throw new NotSupportedException("the chat commands called " + name);
            }

            var source = (ActionSource)arguments[^1]!;
            Calls.Add(new Call(name, call.Args, source));
            return new ActionHandle(++_nextId, call.Kind, source, name, 0);
        }
    }

    /// <summary>One recorded call.</summary>
    /// <param name="Name">The Action API member.</param>
    /// <param name="Args">Its arguments before the source (a bool as text).</param>
    /// <param name="Source">The source it was asked with.</param>
    public sealed record Call(string Name, string[] Args, ActionSource Source);
}

using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>A line the command parser wants shown in the chat: its chat type (<see cref="ChatTextTypes"/>) and text.</summary>
/// <param name="Type">The chat text type; retail's usage lines use 26 (<see cref="ChatTextTypes.SpewBox"/>), a message of the shell's own <see cref="ChatTextTypes.System"/>.</param>
/// <param name="Text">The text.</param>
public readonly record struct ChatCommandLine(int Type, string Text);

/// <summary>What one entry line came to: the action it asked for, the lines to show now, and the named TODO to log.</summary>
public sealed class ChatCommandResult
{
    /// <summary>A line that asked for nothing and showed nothing (an empty emote: retail's <c>DoEmote</c> does nothing for one).</summary>
    public static ChatCommandResult Nothing { get; } = new();

    /// <summary>The action handle, or null when the line only showed text.</summary>
    public ActionHandle? Handle { get; init; }

    /// <summary>The start of the chat line reporting a refused, failed or timed-out <see cref="Handle"/> ("your message was not sent").</summary>
    public string FailurePrefix { get; init; } = "the action did not happen";

    /// <summary>The chat line when <see cref="Handle"/> is confirmed, or null for none.</summary>
    public string? SuccessLine { get; init; }

    /// <summary>The lines to show now.</summary>
    public IReadOnlyList<ChatCommandLine> Lines { get; init; } = [];

    /// <summary>The key of the named TODO to log once (with <see cref="TodoMessage"/>), or null.</summary>
    public string? TodoKey { get; init; }

    /// <summary>The log text of <see cref="TodoKey"/>. It never holds what the player typed.</summary>
    public string? TodoMessage { get; init; }

    /// <summary>M5 7 D145: true for a command the client carried out itself (<c>/stop</c>, <c>/auto</c>): its answer is a line alone, but the command was not declined.</summary>
    public bool ClientHandled { get; init; }

    /// <summary>True when the line was a Talk (plain speech, <c>/say</c>, or a command sent on to the server).</summary>
    public bool IsTalk => Handle?.Kind == ActionKind.Talk;

    /// <summary>
    /// S05: true when retail's command function returned false: <c>DoCommand</c> (11.6096 0x0057EFF0) then prints "That is not a valid command." (<c>HandleFailureEvent(0x26)</c>). Lifestone adds that line only
    /// when the command printed none of its own (retail prints both: <c>--retail-chat-commands</c>).
    /// </summary>
    public bool Failed { get; init; }

    /// <summary>S05: a yes/no question the chat opens before anything is sent (<c>/die</c>, <c>/house abandon</c>), or null.</summary>
    public ChatCommandDialog? Dialog { get; init; }
}

/// <summary>S05: a yes/no question a chat command asks (<c>DieDialogCallback</c>, 11.6096 0x0057C840; <c>HouseAbandonDialogCallback_First</c>, 0x00580F50): its text and what a yes does.</summary>
/// <param name="Text">The question.</param>
/// <param name="Yes">What a yes runs (it may ask again: the house abandon asks twice).</param>
public sealed record ChatCommandDialog(string Text, Func<ChatCommandResult> Yes);

/// <summary>
/// The autopilot's two typed controls (M5 7 D145): <c>/stop</c> and <c>/auto</c>, answered by the client and never sent to the server. The play host's autopilot implements it; each call does what its command asks (or nothing, when the
/// autopilot is already where the command would put it) and returns the plain line the chat window shows.
/// </summary>
public interface IAutopilotChatControls
{
    /// <summary><c>/stop</c>: the autopilot stops where it stands and the movement keys are the person's again. Returns the chat line.</summary>
    string Stop();

    /// <summary><c>/auto</c>: the autopilot checks every state a fight needs and resumes. Returns the chat line.</summary>
    string Auto();

    /// <summary>Inspect or reload the active profile locally, outside the order queue.</summary>
    IReadOnlyList<string> Settings(string action) => ["Lifestone: this client has no autopilot settings file."];

    /// <summary>
    /// M6 6 MD1, <c>/auto &lt;task&gt;</c>: chooses the task the autopilot runs and then does what <see cref="Auto"/> does. The task type is in the session contract (<see cref="AutopilotTask"/>). A refusal (the dial is running, no such quest file) is the returned line and nothing starts.
    /// The default answers that this host cannot choose a task, so a host that has not built it fails in plain words, never silently.
    /// </summary>
    /// <param name="task">The parsed task.</param>
    /// <returns>The chat line.</returns>
    string Run(AutopilotTask task) => "Lifestone: this host cannot choose a task (TODO(m6-chat-task-host)); nothing was started.";

    /// <summary>
    /// The autopilot's orders (the command registry, 2026-11-17): <c>/trip</c>, <c>/rebuff</c>, <c>/quest &lt;key&gt;</c>, <c>/ladder</c>, <c>/help</c>, <c>/status</c> and the rest. Returns the lines for the chat window (the host's runner may send
    /// them through its own line instead and return none), or null when <paramref name="name"/> is no order, so the line goes its usual way. The default knows no order.
    /// </summary>
    /// <param name="name">The command's name, lower case, without the slash.</param>
    /// <param name="line">The whole line as typed, trimmed.</param>
    IReadOnlyList<string>? Command(string name, string line) => null;
}

/// <summary>
/// The entry's <c>/</c> commands (docs/retail-ui.md section 21.2). Retail's <c>ChatInterface::ProcessCommand</c> (11.6096 0x004F5D60) hands the line to
/// <c>ClientCommunicationSystem::OnChatCommand</c> (11.6096 0x005821A0), which turns a leading <c>/</c> into <c>@</c> and calls <c>DoCommand</c> (11.6096 0x0057EFF0):
/// the line is split on spaces and tabs, the first word (without its <c>@</c> and a trailing comma) is looked up, case-blind, in the table <c>InitializeCommands</c>
/// (11.6096 0x005827F0) fills, and the rest are the arguments. A name that is not in the table is tried as a channel (<c>DoChannelCommand</c>, 11.6096 0x00578270) and,
/// failing that, the whole line goes to the server as Talk (<c>CM_Communication::Event_Talk</c>), which is how ACE's own <c>@</c> commands are reached.
/// </summary>
/// <remarks>
/// <para>
/// <b>Built here</b> (names and aliases are the table's): tell (<c>tell</c> <c>t</c> <c>send</c> <c>whisper</c> <c>w</c>; <c>DoTell</c>, 11.4186 0x00577E40, no 11.6096
/// address in the symbol table), reply (<c>reply</c> <c>r</c> <c>rp</c>; <c>DoReply</c>, 11.4186 0x00577910), retell (<c>retell</c> <c>rt</c>; <c>DoReTell</c>, 11.6096
/// 0x005789A0), say (<c>say</c> <c>s</c>), emote (<c>e</c> <c>em</c> <c>emote</c> <c>me</c>; <c>DoEmote</c>, 11.6096 0x005798A0), AFK (<c>afk</c>; <c>DoAFK</c>, 11.6096
/// 0x0057C1C0), the lifestone recall (<c>lifestone</c> <c>lif</c> <c>ls</c>; <c>DoLifestone</c>, 11.4186 0x0056FC70) and the marketplace recall (<c>marketplace</c>
/// <c>mar</c> <c>mp</c>; <c>DoMarketplace</c>, 11.6096 0x00570AB0). The arguments are joined with single spaces (<c>JoinArgs</c>, 11.6096 0x00576890), so runs of spaces in
/// a message collapse, as retail's do.
/// </para>
/// <para>
/// <b>Lifestone's own (M5 7 D145):</b> <c>/stop</c> and <c>/auto</c>, the autopilot's controls (<see cref="Autopilot"/>), handled here and never sent: neither name is in retail's table (built, channel or other, below) nor one of
/// ACE's commands (ACE has <c>stop-now</c>, a different name; its command table is matched by the whole name). Each answers with a local system line; <c>/stop</c> reads no arguments, <c>/auto</c> takes an optional task (M6 6 MD1).
/// </para>
/// <para>
/// <b>S05 chat-commands:</b> the rest of retail's table (<c>ChatCommands.Table.cs</c>: the channels and chat rooms, squelch, allegiance, house, character and help families), the <c>@</c> prefix as a
/// client command and the <c>:</c> and <c>;</c> emote prefixes (<see cref="Submit"/>), and the talk focus's channels (<see cref="Say"/>). Help-only and unknown names go on as Talk, as retail sends them.
/// </para>
/// <para>
/// <b>Two differences from retail, both because the Action API takes names.</b> Retail replies to the last teller by id (<c>Event_TalkDirect</c>) and to the selected
/// object by id; here both are a <see cref="IActionApi.Tell"/> to the name. A tell's name loses the trailing space a space before the comma leaves (retail sends it
/// with the space, which names no one).
/// </para>
/// </remarks>
public sealed partial class ChatCommands
{
    /// <summary>Retail's AFK message limit: <c>DoAFK</c> cuts a longer one at 0xC0 characters.</summary>
    public const int AfkMessageLimit = 0xC0;

    private const string UseComma = "Use comma after the name for targeted chat.";
    private const string NeedText = "You must specify the text you wish to say!";
    private const string NeedTell = "Someone must @tell you first!";
    private const string NeedTellee = "You must first provide a name using @tell";

    private readonly IActionApi _actions;
    private readonly Func<string?> _lastTeller;
    private readonly Func<bool> _isAfk;

    /// <summary>Makes the parser over the Action API.</summary>
    /// <param name="actions">The actions the commands ask for (all with <see cref="ActionSource.Ui"/>).</param>
    /// <param name="lastTeller">The name of the last player who sent a tell to this player (retail's <c>GetLastTeller</c>), or null when none has.</param>
    /// <param name="isAfk">True while the server's AFK flag is set (<see cref="PlayerQualities.Afk"/>): <c>DoAFK</c> sends the mode only when it would change.</param>
    public ChatCommands(IActionApi actions, Func<string?> lastTeller, Func<bool> isAfk)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(lastTeller);
        ArgumentNullException.ThrowIfNull(isAfk);
        _actions = actions;
        _lastTeller = lastTeller;
        _isAfk = isAfk;
    }

    /// <summary>Lifestone's <c>/stop</c> command (M5 7 D145).</summary>
    public const string StopCommand = "stop";

    /// <summary>Lifestone's <c>/auto</c> command (M5 7 D145).</summary>
    public const string AutoCommand = "auto";

    /// <summary>The line <c>/stop</c> and <c>/auto</c> answer when no autopilot is wired to the chat (another host, or before the play host wired it).</summary>
    public const string NoAutopilotLine = "Lifestone: there is no autopilot in this session; nothing was sent.";

    /// <summary>The autopilot's controls for <c>/stop</c> and <c>/auto</c> (M5 7 D145; the play host wires them), or null for none.</summary>
    public IAutopilotChatControls? Autopilot { get; set; }

    /// <summary>The name of the last tell this player sent (retail's <c>SetLastTelleeName</c>), or null.</summary>
    public string? LastTellee { get; private set; }

    /// <summary>True when <paramref name="line"/> is a command line this parser takes (it starts with '/' or, S05, '@': <c>OnChatCommand</c> runs both through <c>DoCommand</c>).</summary>
    public static bool IsCommand(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var trimmed = line.TrimStart();
        return trimmed.StartsWith('/') || trimmed.StartsWith('@');
    }

    /// <summary>
    /// Speaks <paramref name="text"/> to what the talk focus names (<c>OnChatCommand</c>'s switch on <c>GetTalkFocus</c>, 11.6096 0x005821A0): All is local speech (<c>PublicChat</c>), Selected a tell to
    /// the last creature selected, Fellows, Patron, Monarch and Vassals their group channel (GameAction 0x0147), Allegiance to Society and Olthoi their chat room (<c>SendTurbineChat</c>; S05).
    /// </summary>
    /// <param name="focus">The talk focus.</param>
    /// <param name="text">The text.</param>
    /// <param name="selectedName">The name of the last speakable (creature) target, or null for none.</param>
    public ChatCommandResult Say(TalkFocus focus, string text, string? selectedName)
    {
        ArgumentNullException.ThrowIfNull(text);
        switch (focus)
        {
            case TalkFocus.All:
                return PublicChat(text);
            case TalkFocus.Selected:
                if (string.IsNullOrWhiteSpace(selectedName))
                {
                    // Retail sends nothing (its Selected row is disabled until a creature is selected); the shell says so rather than drop the text.
                    return Lines(ChatTextTypes.System, "Lifestone: you must select a creature to tell first (nothing was sent).");
                }

                return TellTo(selectedName, text);
            default:
                return SayOnFocusChannel(focus, text);
        }
    }

    /// <summary>Runs one '/' or '@' line (see the class remarks) typed in the chat window <paramref name="windowId"/>. The line is trimmed first, as <c>OnChatCommand</c> does.</summary>
    public ChatCommandResult Run(string line, uint windowId = 1)
    {
        ArgumentNullException.ThrowIfNull(line);
        var trimmed = line.Trim();
        if (trimmed.Length == 0)
        {
            return ChatCommandResult.Nothing;
        }

        // DoCommand: split on spaces and tabs, the command is the first word without its '@' and a trailing comma.
        var words = trimmed.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var name = words[0][1..].TrimEnd(',');
        var args = words.Length > 1 ? words[1..] : [];

        // S05: the autopilot's help, ?, status and clear answer first while one is wired (docs/commands.md); retail's rows answer when it returns null.
        if (Autopilot is { } pilot && name.ToLowerInvariant() is "help" or "?" or "status" or "clear" && pilot.Command(name.ToLowerInvariant(), trimmed) is { } pilotLines)
        {
            return AutopilotLines(pilotLines);
        }

        switch (name.ToLowerInvariant())
        {
            case "tell" or "t" or "send" or "whisper" or "w":
                return Tell(args);
            case "reply" or "r" or "rp":
                return Reply(args);
            case "retell" or "rt":
                return Retell(args);
            case "say" or "s":
                // DoSay (11.6096 0x005820C0): no text is retail's line; else PublicChat, as a plain line.
                return args.Length == 0 ? Lines(ChatTextTypes.SpewBox, NeedText) : PublicChat(Join(args));
            case "e" or "em" or "emote" or "me":
                return Emote(args);
            case "afk":
                return Afk(args);
            case "lifestone" when trimmed.StartsWith('@') && args.Length > 0 && IsModVerb(args[0]):
                // A Lifestone deviation (docs/retail-ui.md section 21.2): '@lifestone <verb>' is the server mod's Player-level command (ToolsWire.Command), so a line naming one of its verbs
                // goes to the server as Talk, as typed, instead of DoLifestone's usage line.
                return Talk(trimmed);
            case "lifestone" or "lif" or "ls":
                return args.Length > 0
                    ? Lines(ChatTextTypes.SpewBox, "Please see @help lifestone for more information on how to use this command.")
                    : Recall(_actions.RecallLifestone(ActionSource.Ui), "the lifestone recall did not happen", "Lifestone: you are at your lifestone.");
            case "marketplace" or "mar" or "mp":
                return args.Length > 0
                    ? Lines(ChatTextTypes.SpewBox, "Please see @help marketplace for more information on how to use this command.")
                    : Recall(_actions.RecallMarketplace(ActionSource.Ui), "the marketplace recall did not happen", "Lifestone: you are in the marketplace.");
            case StopCommand:
                return AutopilotLine(static c => c.Stop());
            case AutoCommand:
                return args.Length == 0 ? AutopilotLine(static c => c.Auto()) : AutoTask(args);
        }

        // The autopilot's orders (the command registry): after the client's own commands, before the channels and retail's unbuilt names (help, status and clear answer the autopilot while one is wired).
        if (Autopilot?.Command(name.ToLowerInvariant(), trimmed) is { } orderLines)
        {
            return AutopilotLines(orderLines);
        }

        // S05: the rest of retail's table, then DoChannelCommand, then the whole line as Talk with its first character turned into '@' (ChatCommands.Table.cs).
        return RunRetail(name, args, trimmed, windowId);
    }

    /// <summary>The usage line <c>/auto</c> answers for an argument it does not know (M6 6 MD1).</summary>
    public const string AutoUsage = "Lifestone: /auto [level-up | level-up quest <key> | quest <key> | errand], nothing was started. Type /auto settings to find the file, /auto check to preview or /auto reload to apply.";

    // M6 6 MD1: /auto <task>. level-up is the Job task; "quest <key>" and "quest:<key>" are the quest task; errand is the errand. Anything else answers the usage line and sends nothing.
    private ChatCommandResult AutoTask(string[] args)
    {
        var word = args[0].ToLowerInvariant();
        string text;
        switch (word)
        {
            case "settings" or "check" or "reload" when args.Length == 1:
                var lines = Autopilot?.Settings(word) ?? [NoAutopilotLine];
                return new ChatCommandResult { Lines = [.. lines.Select(l => new ChatCommandLine(ChatTextTypes.System, l))], ClientHandled = true };
            case "level-up" or "levelup" or "job" when args.Length == 1:
                text = "job";
                break;
            case "level-up" or "levelup" or "job" when args.Length == 3 && args[1].Equals("quest", StringComparison.OrdinalIgnoreCase):
                // M6 14 the start quest (the owner's ruling, 2026-11-16: start the quest on request (a way to trigger the autopilot to start the quest at once)): the level up job, its first errand the quest named (--autopilot-start-quest's twin)
                if (!Session.Quests.QuestCatalog.All.Any(q => q.Key == args[2]))
                {
                    return Lines(ChatTextTypes.System, $"Lifestone: '{args[2]}' is no quest of the catalog; nothing was started.", clientHandled: true);
                }

                return AutopilotLine(c => c.Run(new AutopilotTask(AutopilotTaskKind.Job, args[2])));
            case "errand" when args.Length == 1:
                text = "errand";
                break;
            case "quest" when args.Length == 2:
                text = "quest:" + args[1];
                break;
            case var w when w.StartsWith("quest:", StringComparison.Ordinal) && args.Length == 1:
                text = "quest:" + args[0]["quest:".Length..];
                break;
            default:
                return Lines(ChatTextTypes.System, AutoUsage, clientHandled: true);
        }

        if (!AutopilotTask.TryParse(text, out var task, out var error))
        {
            return Lines(ChatTextTypes.System, "Lifestone: " + error + "; nothing was started.", clientHandled: true);
        }

        return AutopilotLine(c => c.Run(task));
    }

    private static string Join(string[] args) => string.Join(' ', args).Trim();

    // The first word of each of the server mod's verbs (ToolsWire.Verbs: "status", "place", "quest" and the rest), matched case-blind.
    private static bool IsModVerb(string word) =>
        Lifestone.ServerTools.ToolsWire.Verbs.Any(v => v.Split(' ')[0].Equals(word, StringComparison.OrdinalIgnoreCase));

    // JoinArgsAsName (11.6096 0x005769E0): the words joined, the blanks trimmed, then the leading '+' signs.
    private static string JoinArgsAsName(string[] args) => Join(args).TrimStart('+');

    // M5 7 D145: /stop and /auto are the client's; nothing goes to the server (no handle), and the answer is a local system line.
    private ChatCommandResult AutopilotLine(Func<IAutopilotChatControls, string> run) => Autopilot is { } controls ? AutopilotLines([run(controls)]) : Lines(ChatTextTypes.System, NoAutopilotLine);

    /// <summary>What the autopilot answers to a typed line, in the words for the character's gender (<see cref="AutopilotVoice"/>).</summary>
    private ChatCommandResult AutopilotLines(IReadOnlyList<string> said)
    {
        var gender = State?.Invoke().Self.Qualities.Gender ?? 0;
        return new ChatCommandResult { Lines = [.. said.Select(l => new ChatCommandLine(ChatTextTypes.System, AutopilotVoice.Of(l, gender)))], ClientHandled = true };
    }

    private static ChatCommandResult Lines(int type, string text, bool clientHandled = false) => new() { Lines = [new ChatCommandLine(type, text)], ClientHandled = clientHandled };

    private ChatCommandResult Talk(string text) => new()
    {
        Handle = _actions.Talk(text, ActionSource.Ui),
        FailurePrefix = "your message was not sent",
    };

    private ChatCommandResult TellTo(string name, string text) => new()
    {
        Handle = _actions.Tell(name, text, ActionSource.Ui),
        FailurePrefix = "your tell to " + name + " was not sent",
    };

    private static ChatCommandResult Recall(ActionHandle handle, string failure, string done) => new() { Handle = handle, FailurePrefix = failure, SuccessLine = done };

    // DoTell: JoinArgsAsName joins the words, trims the blanks and then leading '+'; the name is what comes before the first comma (which must not be the first
    // character), the text what follows, trimmed. No comma: retail's usage line.
    private ChatCommandResult Tell(string[] args)
    {
        var joined = JoinArgsAsName(args);
        var comma = joined.IndexOf(',', StringComparison.Ordinal);
        if (comma < 1)
        {
            return Lines(ChatTextTypes.SpewBox, UseComma);
        }

        var name = joined[..comma].TrimEnd();
        LastTellee = name;
        return TellTo(name, joined[(comma + 1)..].Trim());
    }

    // DoReply: the text first ("You must specify..."), then the last teller ("Someone must @tell you first!"); both are type 26 lines.
    private ChatCommandResult Reply(string[] args)
    {
        var text = Join(args);
        if (text.Length == 0)
        {
            return Lines(ChatTextTypes.SpewBox, NeedText);
        }

        return _lastTeller() is { Length: > 0 } teller ? TellTo(teller, text) : Lines(ChatTextTypes.SpewBox, NeedTell);
    }

    // DoReTell: the text to the last tellee. Retail's text for an empty message is not read: it is the reply's (TODO(m5-6-retell-empty-text)).
    private ChatCommandResult Retell(string[] args)
    {
        var text = Join(args);
        if (LastTellee is not { Length: > 0 } tellee)
        {
            return Lines(ChatTextTypes.SpewBox, NeedTellee);
        }

        return text.Length == 0 ? Lines(ChatTextTypes.SpewBox, NeedText) : TellTo(tellee, text);
    }

    // DoEmote: an empty emote does nothing; else Event_Emote.
    private ChatCommandResult Emote(string[] args)
    {
        var text = Join(args);
        return text.Length == 0
            ? ChatCommandResult.Nothing
            : new ChatCommandResult { Handle = _actions.Emote(text, ActionSource.Ui), FailurePrefix = "your emote was not sent" };
    }

    // DoAFK: "/afk" and "/afk on" turn the mode on when it is off; "/afk off" turns it off when it is on; "/afk msg <text>" sets the message (cut at 0xC0
    // characters) and says so. Anything else gets retail's help, whose text is not copied (TODO(g4-chat-help)).
    private ChatCommandResult Afk(string[] args)
    {
        var sub = args.Length == 0 ? string.Empty : args[0].ToLowerInvariant();
        switch (sub)
        {
            case "" or "on":
                return _isAfk()
                    ? ChatCommandResult.Nothing
                    : new ChatCommandResult { Handle = _actions.SetAfk(true, null, ActionSource.Ui), FailurePrefix = "AFK was not set", SuccessLine = "Lifestone: you are away from the keyboard." };
            case "off":
                return _isAfk()
                    ? new ChatCommandResult { Handle = _actions.SetAfk(false, null, ActionSource.Ui), FailurePrefix = "AFK was not cleared", SuccessLine = "Lifestone: you are back at the keyboard." }
                    : ChatCommandResult.Nothing;
            case "msg":
                var message = Join(args[1..]);
                if (message.Length > AfkMessageLimit)
                {
                    message = message[..AfkMessageLimit];
                }

                // retail's "/afk msg" stores the message and leaves the mode as it is (GameAction 0x0010 alone)
                return new ChatCommandResult
                {
                    Handle = _actions.SetAfkMessage(message, ActionSource.Ui),
                    FailurePrefix = "The AFK message was not set",
                    Lines = [new ChatCommandLine(0, "New AFK message set: " + (message.Length == 0 ? "I am currently away from the keyboard." : message))],
                };
            default:
                return new ChatCommandResult
                {
                    Lines = [new ChatCommandLine(ChatTextTypes.SpewBox, "Usage: /afk, /afk on, /afk off, /afk msg <text>.")],
                    TodoKey = "chat:afk-help",
                    TodoMessage = "TODO(g4-chat-help): retail's /afk help text (HelpAFK, 11.6096 not in the symbol table) is not copied; a short usage line is shown",
                };
        }
    }

    /// <summary>Formats the failure line of a handle: "Lifestone: &lt;prefix&gt; (&lt;detail&gt;)."</summary>
    internal static string FailureLine(string prefix, ActionOutcome outcome)
    {
        return "Lifestone: " + prefix + " (" + (outcome.Detail ?? outcome.Kind.ToString()) + ").";
    }
}

using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Chat;

// S05 chat-commands (docs/retail-ui.md section 21.2): retail's command table, InitializeCommands (11.6096 0x005827F0), and DoCommand's dispatch (0x0057EFF0).
public sealed partial class ChatCommands
{
    private delegate ChatCommandResult Handler(string[] args, string line, uint windowId);

    private Dictionary<string, Handler?>? _table;

    /// <summary>S05: the session's state the commands read (the rooms, the options, the squelch list, the player), or null where no session is wired (the commands that need it answer so).</summary>
    public Func<GameState>? State { get; set; }

    /// <summary>S05: true restores retail's command quirks (<c>--retail-chat-commands</c>, <see cref="Core.UiRetailGlitches.ChatCommands"/>; docs/retail-ui.md section 21.2).</summary>
    public bool RetailQuirks { get; set; }

    /// <summary>S05: the real-time clock in seconds the spam counter reads (retail's <c>Timer::get_real_time</c>); a monotonic clock by default, a test's own otherwise.</summary>
    public Func<double> RealTime { get; set; } = static () => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

    /// <summary>S05: logs a named TODO once by its key (the chat's <c>LogOnce</c>), or null.</summary>
    public Action<string, string>? TodoLog { get; set; }

    /// <summary>The friends tab the <c>/friends</c> commands post to (the shell's <c>GameFriendsTab</c>), or null.</summary>
    public IFriendsChatCommands? Friends { get; set; }

    /// <summary>S05: the chat windows' commands (<c>/clear</c>, <c>/title</c>; the chat window is S06's), or null.</summary>
    public IChatWindowCommands? Windows { get; set; }

    /// <summary>The window lock <c>/lockui</c> toggles (the shell's <c>GameWindowLocks</c>), or null.</summary>
    public IUiLockCommands? UiLock { get; set; }

    /// <summary>The vendor window <c>/fillcomps</c> fills the buy list of (the shell's <c>GameVendorPanel</c>), or null.</summary>
    public IComponentChatCommands? Components { get; set; }

    /// <summary>
    /// The table's names, in <c>InitializeCommands</c>' order (re-expressed: each name and the family it runs; a null handler is a help-only row, which <c>DoCommand</c> sends on to
    /// <c>DoChannelCommand</c>). The client's built commands (tell, reply, say, emote, AFK, the two recalls) are matched before it, in <see cref="Run"/>.
    /// </summary>
    public static IReadOnlyList<string> RetailNames { get; } =
    [
        "?", "help", "commands", "allegiances", "allegiance", "all", "ab", "alh", "ah", "motd", "speaker", "channels",
        "a", "co-vassals", "covassals", "covassal", "c", "fellowship", "fellows", "fellow", "f", "group", "g", "party", "monarch", "m", "patron", "p", "vassals", "vassal", "v",
        "join", "leave", "chatting", "chat", "notell", "mr", "pr", "death", "consent", "corpse", "cor", "die", "permit", "pkarena", "pka", "pklarena", "pla", "emotes", "fillcomps", "loadfile",
        "friends", "friends_add", "friends_remove", "house", "hou", "hslist", "hor", "hr", "hom", "hoa", "squelch", "unsquelch", "messagetypes", "message_types", "msgtypes", "msg_types",
        "status", "age", "birth", "day", "endurance", "framerate", "loc", "pklite", "pkl", "render", "version", "saveui", "loadui", "saveautoui", "loadautoui", "lockui", "text", "clear",
        "filter", "unfilter", "log", "title", "index", "clist", "on", "off",
    ];

    /// <summary>The TurbineChat rows <c>StartupTurbineChatSystem</c> (11.6096 0x0057FCC0) adds once the character list says TurbineChat is on (<c>a</c> becomes the allegiance room).</summary>
    public static IReadOnlyList<string> TurbineNames { get; } = ["a", "guild", "gu", "general", "cg", "trade", "ct", "lfg", "clfg", "roleplay", "crp", "society", "soc", "olthoi", "o"];

    /// <summary>True when the TurbineChat rows are in the table (the last F658's UseTurbineChat word).</summary>
    public bool TurbineChatOn => State?.Invoke().Characters.UseTurbineChat == true;

    /// <summary>The table's handler for <paramref name="name"/>, or false when the table has no row (a help-only row is a row with no handler).</summary>
    internal bool HasRow(string name, out bool hasHandler)
    {
        var table = Table();
        var lower = name.ToLowerInvariant();
        if (TurbineChatOn && TurbineNames.Contains(lower))
        {
            hasHandler = true;
            return true;
        }

        if (table.TryGetValue(lower, out var handler))
        {
            hasHandler = handler is not null;
            return true;
        }

        hasHandler = false;
        return false;
    }

    // DoCommand after the client's built rows: a row with a handler runs (a false result adds HandleFailureEvent(0x26)); no row, or a help-only row, goes to DoChannelCommand.
    private ChatCommandResult RunRetail(string name, string[] args, string line, uint windowId)
    {
        var lower = name.ToLowerInvariant();
        Handler? handler = null;
        if (TurbineChatOn && TurbineRow(lower) is { } turbine)
        {
            handler = turbine;
        }
        else
        {
            Table().TryGetValue(lower, out handler);
        }

        if (handler is not null)
        {
            var result = handler(args, line, windowId);
            return result.Failed ? WithInvalidLine(result) : result;
        }

        return DoChannelCommand(lower, args, line);
    }

    // HandleFailureEvent(0x26): "That is not a valid command." in type 26. Retail prints it after the command's own line too (G3); Lifestone only when the command printed none.
    private ChatCommandResult WithInvalidLine(ChatCommandResult result)
    {
        if (result.Lines.Count > 0 && !RetailQuirks)
        {
            return result;
        }

        WeenieErrorText.TryFormat(0x0026, null, out var type, out var text);
        return new ChatCommandResult
        {
            Handle = result.Handle,
            FailurePrefix = result.FailurePrefix,
            SuccessLine = result.SuccessLine,
            Lines = [.. result.Lines, new ChatCommandLine(type, text)],
            TodoKey = result.TodoKey,
            TodoMessage = result.TodoMessage,
            Failed = true,
        };
    }

    private Handler? TurbineRow(string name) => name switch
    {
        "a" or "guild" or "gu" => (args, _, _) => TurbineCommand(ChatRooms.ChatTypes.Allegiance, args),
        "general" or "cg" => (args, _, _) => TurbineCommand(ChatRooms.ChatTypes.General, args),
        "trade" or "ct" => (args, _, _) => TurbineCommand(ChatRooms.ChatTypes.Trade, args),
        "lfg" or "clfg" => (args, _, _) => TurbineCommand(ChatRooms.ChatTypes.Lfg, args),
        "roleplay" or "crp" => (args, _, _) => TurbineCommand(ChatRooms.ChatTypes.Roleplay, args),
        "society" or "soc" => (args, _, _) => TurbineCommand(ChatRooms.ChatTypes.Society, args),
        "olthoi" or "o" => (args, _, _) => TurbineCommand(ChatRooms.ChatTypes.Olthoi, args),
        _ => null,
    };

    private Dictionary<string, Handler?> Table()
    {
        if (_table is not null)
        {
            return _table;
        }

        var t = new Dictionary<string, Handler?>(StringComparer.OrdinalIgnoreCase);
        void Add(Handler? handler, params string[] names)
        {
            foreach (var n in names)
            {
                t[n] = handler;
            }
        }

        Add((a, _, _) => Help(a), "?", "help");
        Add(null, "commands", "allegiances", "channels", "chatting", "death", "status", "text", "mr", "pr");
        Add((a, _, _) => Allegiance(a), "allegiance", "all");
        Add((a, _, _) => AllegianceBroadcast(a), "ab");
        Add((a, _, _) => AllegianceHometown(a), "alh", "ah");
        Add((a, _, _) => Motd(a), "motd");
        Add((_, _, _) => Lines(0, "This command is no longer in use, please see @allegiance officer."), "speaker"); // DoSpeaker (11.4186 0x0057DAB0; not in the 11.6096 map), type 0
        Add((a, l, _) => ChannelHack(a, l), "a", "co-vassals", "covassals", "covassal", "c", "fellowship", "fellows", "fellow", "f", "group", "g", "party", "monarch", "m", "patron", "p", "vassals", "vassal", "v");
        Add((a, _, _) => JoinOrLeave(a, true), "join");
        Add((a, _, _) => JoinOrLeave(a, false), "leave");
        Add((a, _, _) => ChatToggle(a), "chat");
        Add((a, _, _) => NoTell(a), "notell");
        Add((a, _, _) => Consent(a), "consent");
        Add((a, _, _) => Corpse(a), "corpse", "cor");
        Add((a, _, _) => Die(a), "die");
        Add((a, _, _) => Permit(a), "permit");
        Add((a, _, _) => PkArena(a, lite: false), "pkarena", "pka");
        Add((a, _, _) => PkArena(a, lite: true), "pklarena", "pla");
        Add((_, _, _) => EmoteList(), "emotes");
        Add((a, _, _) => FillComps(a), "fillcomps");
        Add((a, _, w) => LoadFile(a, w), "loadfile");
        Add((a, _, _) => FriendsCommand(a), "friends");
        Add((a, _, _) => FriendsAdd(a), "friends_add");
        Add((a, _, _) => FriendsRemove(a), "friends_remove");
        Add((a, _, _) => House(a), "house", "hou");
        Add((a, _, _) => HouseAvailable(a), "hslist");
        Add((a, _, _) => HouseRecall(a), "hor", "hr");
        Add((a, _, _) => MansionRecall(a), "hom", "hoa");
        Add((a, _, _) => Squelch(a, add: true), "squelch");
        Add((a, _, _) => Squelch(a, add: false), "unsquelch");
        Add((_, _, _) => MessageTypes(), "messagetypes", "message_types", "msgtypes", "msg_types");
        Add((_, _, _) => Query(CommandOpcodes.QueryAge), "age");
        Add((_, _, _) => Query(CommandOpcodes.QueryBirth), "birth");
        Add((_, _, _) => Day(), "day");
        Add((_, _, _) => Endurance(), "endurance");
        Add((a, _, _) => FrameRate(a), "framerate");
        Add((a, _, _) => Loc(a), "loc");
        Add((a, _, _) => PkLite(a), "pklite", "pkl");
        Add((a, _, _) => Render(a), "render");
        Add((a, _, _) => Version(a), "version");
        Add((a, _, _) => LayoutFile(a, save: true), "saveui");
        Add((a, _, _) => LayoutFile(a, save: false), "loadui");
        Add((a, _, _) => AutoLayoutFile(a, save: true), "saveautoui");
        Add((a, _, _) => AutoLayoutFile(a, save: false), "loadautoui");
        Add((a, _, _) => LockUi(a), "lockui");
        Add((a, _, w) => Clear(a, w), "clear");
        Add((a, _, _) => Filter(a, add: true), "filter");
        Add((a, _, _) => Filter(a, add: false), "unfilter");
        Add((a, _, _) => Log(a), "log");
        Add((a, _, w) => Title(a, w), "title");
        Add((_, _, _) => Send(CommandMessage.Of(0x0149)), "index");
        Add((a, _, _) => ChannelSwitch(0x0148, a), "clist");
        Add((a, _, _) => ChannelSwitch(0x0145, a), "on");
        Add((a, _, _) => ChannelSwitch(0x0146, a), "off");
        _table = t;
        return t;
    }

    // A command action the commands send (the allow-list is checked again by the Action API).
    private ChatCommandResult Send(CommandMessage action, string? failure = null) => new()
    {
        Handle = _actions.CommandAction(action, ActionSource.Ui),
        FailurePrefix = failure ?? "the command was not sent",
    };

    /// <summary>
    /// S05: one entry line as <c>ClientCommunicationSystem::OnChatCommand</c> (11.6096 0x005821A0) takes it, typed in the chat window <paramref name="windowId"/> (1 and 8 the main chat, 2 to 5 the
    /// floating chats): a <c>/</c> or <c>@</c> line runs the table (<see cref="Run"/>); a <c>:</c> or <c>;</c> line is <c>@emote</c> with the rest; plain text in a floating chat is local speech
    /// whatever the focus, and in the main chat goes by the talk focus (<see cref="Say"/>).
    /// </summary>
    public ChatCommandResult Submit(string text, uint windowId, TalkFocus focus, string? selectedName)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return ChatCommandResult.Nothing;
        }

        switch (trimmed[0])
        {
            case '/' or '@':
                return Run(trimmed, windowId);
            case ':' or ';':
                return Run("@emote " + trimmed[1..], windowId);
            default:
                return windowId is 1 or 8 ? Say(focus, trimmed, selectedName) : PublicChat(trimmed);
        }
    }
}

/// <summary>
/// The friends tab's notices the <c>/friends</c> commands post (<c>CM_Social::SendNotice_ChatCommand_*</c>, received by <c>gmFriendsUI</c>); <c>GameFriendsTab</c> implements it and writes its own lines.
/// The commands parse the words (<c>DoFriends</c> 11.6096 0x0057C9D0, <c>DoFriendsAdd</c> 0x00579D80, <c>DoFriendsRemove</c> 0x00579E50).
/// </summary>
public interface IFriendsChatCommands
{
    /// <summary><c>RecvNotice_ChatCommand_AddFriend</c> (11.6096 0x0048D750): <c>Request_AddFriend</c> with the name.</summary>
    void Add(string name);

    /// <summary><c>RecvNotice_ChatCommand_RemoveFriend</c> (11.6096 0x0048DDA0): the first friend of that name goes.</summary>
    void Remove(string name);

    /// <summary><c>RecvNotice_ChatCommand_RemoveAllFriends</c> (11.6096 0x0048E300).</summary>
    void RemoveAll();

    /// <summary><c>RecvNotice_ChatCommand_DisplayFriends</c> (11.6096 0x0048DA40): the list's lines, the online friends alone when <paramref name="onlineOnly"/>.</summary>
    void Display(bool onlineOnly);
}

/// <summary>S05: the chat windows' commands (S06's windows): <c>/clear</c> (<c>DoClear</c>, 11.4186 0x0056E600) and <c>/title</c> (<c>DoTitle</c>, 11.6096 0x0057B410).</summary>
public interface IChatWindowCommands
{
    /// <summary>Clears the chat window <paramref name="windowId"/>, or every window when <paramref name="all"/>.</summary>
    void Clear(uint windowId, bool all);

    /// <summary>Sets the floating chat <paramref name="windowId"/>'s title; false when that window has none (the main chat).</summary>
    bool SetTitle(uint windowId, string title);
}

/// <summary>The window lock <c>/lockui</c> toggles (<c>DoLockUI</c> 11.6096 0x00571180); <c>GameWindowLocks</c> implements it.</summary>
public interface IUiLockCommands
{
    /// <summary><c>PlayerModule::SetLockUI(!LockUI)</c> and the broadcast of global message 13; false when the send was refused. Retail prints nothing either way.</summary>
    bool ToggleLock();
}

/// <summary>
/// The vendor window <c>/fillcomps</c> posts to (<c>CM_UI::SendNotice_FillComponentBuyList</c> 11.6096 0x00479F90, received by <c>gmVendorUI::RecvNotice_FillComponentBuyList</c> 0x004C56C0);
/// <c>GameVendorPanel</c> implements it and writes its own lines. The commands parse the words (<c>DoFillComponents</c> 0x00570B20).
/// </summary>
public interface IComponentChatCommands
{
    /// <summary>Every category (retail's <c>Undef_SpellComponentCategory</c>, 8).</summary>
    const int AnyCategory = 8;

    /// <summary><c>gmVendorUI::FillComponentList</c> (11.6096 0x004C5130): the open vendor's stock fills the buy list up to the desired components of <paramref name="category"/> (0 to 6, or <see cref="AnyCategory"/>), spending at most <paramref name="maxToSpend"/> (0: no limit).</summary>
    void FillComponentBuyList(int category, int maxToSpend);
}

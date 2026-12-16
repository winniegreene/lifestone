using Lifestone.Client.Diagnostics;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>The talk focus of the main chat (<c>gmCCommunicationSystem::SetTalkFocus</c>, 11.6096 0x00589E70): who the entry's lines go to.</summary>
public enum TalkFocus : uint
{
    /// <summary>Everyone in earshot (local speech, <c>Talk</c>): the only focus M2 honours.</summary>
    All = 1,

    /// <summary>The selected creature (a tell).</summary>
    Selected = 2,

    /// <summary>The fellowship.</summary>
    Fellows = 3,

    /// <summary>The patron.</summary>
    Patron = 4,

    /// <summary>The monarch.</summary>
    Monarch = 5,

    /// <summary>The vassals.</summary>
    Vassals = 6,

    /// <summary>The allegiance (also "wants to be in allegiance chat").</summary>
    Allegiance = 7,

    /// <summary>The General channel.</summary>
    General = 8,

    /// <summary>The Trade channel.</summary>
    Trade = 9,

    /// <summary>The LFG channel.</summary>
    Lfg = 10,

    /// <summary>The Roleplay channel.</summary>
    Roleplay = 11,

    /// <summary>The Society channel.</summary>
    Society = 12,

    /// <summary>The Olthoi channel.</summary>
    Olthoi = 13,
}

/// <summary>
/// The in-game chat system of the shell (docs/retail-ui.md section 21.2): the spew box, the main chat and the four floating chats, the talk-focus menu, and the
/// session's chat lines. It is registered on the router the notices go through (<see cref="UiNoticeRouter.SpewBox"/>, <see cref="UiNoticeRouter.Chat"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Lines.</b> Every <see cref="ChatReceived"/> line (and those already in <see cref="GameState.Chat"/> when the shell is made) is formatted
/// (<see cref="ChatLineText"/>) and shown by each window whose mask has its type (with the time stamp and the tagged speaker name: docs/retail-ui.md section 21.2.1, <see cref="Deliver(int, string, int, uint)"/>); type 26 goes to the spew box and to the windows whose mask has it; the mod's <c>#lifestone/1</c> lines are never shown.
/// </para>
/// <para>
/// <b>Entry.</b> <c>ClientCommunicationSystem::OnChatCommand</c> (11.4186 0x00581320, 11.6096 0x005821A0) parses the line. A <c>/</c> line goes to
/// <see cref="ChatCommands"/> and runs retail's command table, as an <c>@</c> line does (an <c>@lifestone</c> line naming a server-mod verb goes to the server as Talk, a Lifestone
/// deviation); a <c>:</c> or <c>;</c> line is an emote; plain text goes by the talk focus (<see cref="ChatCommands.Say"/>; docs/retail-ui.md section 21.2). A Talk is <c>DoSay</c> (11.6096 0x005820C0), ending in <c>CM_Communication::Event_Talk</c>
/// (11.6096 0x006A53E0). An action the action layer refuses or the server fails (offline, not in the world, a recall ACE refuses) is reported in the chat.
/// </para>
/// <para>
/// <b>Talk focus.</b> Retail has no channel tabs: the main chat's popup menu 0x10000014 (<c>gmMainChatUI::InitTalkFocusMenu</c>, 11.4186 0x004CDC50, 11.6096
/// 0x004CE8C0) holds one row per focus, each with its value in property 0x1000000B. <see cref="TalkFocus.All"/> is local speech; <see cref="TalkFocus.Selected"/> sends plain
/// text as a tell to the last creature selected (<c>OnChatCommand</c>'s case 2 sends <c>Event_TalkDirect</c> to <c>GetLastSpeakableTarget</c>; the target is kept as
/// <c>gmMainChatUI::RecvNotice_SelectionChanged</c>, 11.6096 0x004CECC0, does: a selected object whose item type is creature, other than the player, becomes the target and
/// stays it). The channel rows are enabled by <see cref="ChatTalkFocus"/>; a disabled row keeps the previous focus. The text swap of the Selected row
/// (<c>gmMainChatUI::SetSelected</c>, 11.6096 0x004CE3A0) is not built (<c>TODO(g4-chat-focus-row)</c>).
/// </para>
/// </remarks>
public sealed partial class GameChat : IDisposable
{
    /// <summary>The talk-focus popup menu in the main chat.</summary>
    public const uint TalkFocusMenuId = 0x10000014;

    /// <summary>Master property 0x1000000B on a menu row: its <see cref="TalkFocus"/>.</summary>
    public const uint TalkFocusProperty = 0x1000000B;

    private const uint StringTableEnum = 0x10000001;

    /// <summary>ITEM_TYPE creature: what <c>PublicWeenieDesc::IsTalkable</c> (11.4186) accepts.</summary>
    private const uint CreatureItemType = ItemTypeIds.Creature;

    private readonly UiLoginContext _context;
    private readonly List<GameChatWindow> _windows = [];
    private readonly FanOut _sink;
    private readonly IDisposable _subscription;
    private readonly List<(ActionHandle Handle, ChatCommandResult Result)> _sending = [];
    private readonly ChatCommands _commands;
    private string? _lastTeller;
    private uint _speakableGuid;
    private string? _speakableName;
    private readonly UiMenu? _menu;
    private readonly UiElement? _allRow;
    private readonly IDisposable[] _s05Subscriptions = [];
    private readonly SpewAndChat _spewSink;
    private readonly UiElement?[] _floatyButtons = new UiElement?[4];
    private readonly ChatWindowSettings _settings = new();
    private string? _lastAtMonarchUser;
    private string? _lastAtPatronUser;
    private bool _settingsLoaded;
    private bool _loadingSettings;
    private string? _settingsName;
    private readonly UserPreferences? _preferences;
    private bool _disposed;

    /// <summary>The main chat's buttons that open the floating chats (0x10000522 for floating chat 1 ... 0x10000525 for 4; their click actions 0x10000114 ... 0x10000117 are the floaties' toggle actions).</summary>
    public const uint FirstFloatyButtonId = 0x10000522;

    /// <summary>The gameplay map whose Alt+1 ... Alt+4 fire the floaty toggles (map 0x10000009, actions 0x10000114 ... 0x10000117).</summary>
    public const uint FloatyToggleMap = 0x10000009;

    /// <summary>The first floaty toggle action (floating chat 1).</summary>
    public const uint FirstFloatyToggleAction = 0x10000114;

    /// <summary>Makes the chat over the shell's windows (any may be null when the layout lacks it) and registers it on <see cref="UiLoginContext.Notices"/>.</summary>
    public GameChat(UiLoginContext context, UiElement? spewWindow, UiElement? mainChat, IReadOnlyList<UiElement> floatingChats)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        if (spewWindow is not null)
        {
            Spew = new GameSpewBox(context.Manager, spewWindow);
        }

        if (mainChat is not null)
        {
            Main = Add(mainChat);
        }

        foreach (var window in floatingChats)
        {
            Add(window);
        }

        _sink = new FanOut(this);
        _spewSink = new SpewAndChat(this);
        if (context.Notices is { } router)
        {
            router.SpewBox = _spewSink; // type 26 reaches the spew box and every chat window whose mask has it (RecvNotice_DisplayFinalStringInfo)
            router.Chat = _sink;
        }

        WireWindows(mainChat);

        // ChatInterface::PostInit (11.6096 0x004F4A30) sets the font from gmClient's choices; gmClient::GRPCallback_OnFontPreferenceChanged sends each change to every window.
        _preferences = context.Manager.Services.Preferences;
        ApplyChatFont();
        if (_preferences is not null)
        {
            _preferences.Changed += OnPreferenceChanged;
        }

        if (mainChat?.GetChildRecursive(TalkFocusMenuId) is UiMenu menu)
        {
            _menu = menu;
            _allRow = InitTalkFocusMenu(menu);
            menu.RegisterForElementMessages(new MenuListener(this));
        }

        _commands = new ChatCommands(context.Session.Actions, () => _lastTeller, () => context.Session.State.Self.Qualities.Afk)
        {
            // S05 chat-commands: the commands read the session, log their TODOs once, and clear or name the chat windows.
            State = () => context.Session.State,
            RetailQuirks = (context.Manager.Services.RetailGlitches & UiRetailGlitches.ChatCommands) != 0,
            TodoLog = (key, message) => context.Manager.LogOnce(key, LogSeverity.Warning, message),
            Windows = new WindowCommands(this),
            Poses = context.Manager.Services.ChatPoses,
            Files = new FileCommands(this),
            ExeText = context.Manager.Services.ExeText,
        };
        AttachFiles();
        foreach (var line in EntryLines(context.Session.State.Chat))
        {
            NoteTeller(line, swapped: Show(line, replayed: true));
        }

        _subscription = context.Session.Events.Subscribe<ChatReceived>(OnChat);
        _s05Subscriptions =
        [
            context.Session.Events.Subscribe<ChatRoomsChanged>((in ChatRoomsChanged _) => RoomsArrived()),
            context.Session.Events.Subscribe<QualitiesChanged>((in QualitiesChanged e) =>
            {
                // EnableChatTalkFocuses runs on the player description and the option changes only (RecvNotice_PlayerDescReceived 0x0056F690, RecvNotice_PlayerOptionChanged 0x0056F6A0).
                if (e.Change is QualityChange.Description or QualityChange.Options)
                {
                    RefreshFocusRows();
                }
            }),
            context.Session.Events.Subscribe<AvailableHousesReceived>((in AvailableHousesReceived _) => ShowAvailableHouses()),
        ];
        RefreshFocusRows();
    }

    /// <summary>The spew box, or null without its window.</summary>
    public GameSpewBox? Spew { get; }

    /// <summary>The main chat, or null without its window.</summary>
    public GameChatWindow? Main { get; }

    /// <summary>Every chat window (the main chat first).</summary>
    public IReadOnlyList<GameChatWindow> Windows => _windows;

    /// <summary>The chat windows as the router's chat sink.</summary>
    public IUiNoticeSink ChatSink => _sink;

    /// <summary>The router's spew box sink: type 26 to the spew box and to every chat window whose mask has it.</summary>
    public IUiNoticeSink SpewSink => _spewSink;

    /// <summary>The talk focus: the menu row last chosen while enabled, <see cref="TalkFocus.All"/> after its row was disabled.</summary>
    public TalkFocus Focus { get; private set; } = TalkFocus.All;

    /// <summary>
    /// The selected object's id, 0 for none (<c>ACCWeenieObject::selectedID</c>); the play mode gives its <c>ObjectSelection</c>. Read each <see cref="Update"/> to keep the
    /// Selected focus's target. Null leaves the Selected focus without a target.
    /// </summary>
    public Func<uint>? SelectedProvider { get; set; }

    /// <summary>The Selected focus's target (retail's last speakable target) as its id, 0 for none.</summary>
    public uint SpeakableTarget => _speakableGuid;

    /// <summary>The name of the last player who sent a tell (retail's last teller), or null.</summary>
    public string? LastTeller => _lastTeller;

    /// <summary>M5 7 D145: the autopilot's controls for <c>/stop</c> and <c>/auto</c> (<see cref="ChatCommands.Autopilot"/>; the play host's autopilot wires them), or null for none.</summary>
    public IAutopilotChatControls? Autopilot
    {
        get => _commands.Autopilot;
        set => _commands.Autopilot = value;
    }

    /// <summary>The talk-focus menu, or null.</summary>
    public UiMenu? FocusMenu => _menu;

    /// <summary>Lines handed to <see cref="IActionApi.Talk"/> so far (plain speech, '@' lines, and '/' lines the server is left to answer).</summary>
    public int TalkSent { get; private set; }

    /// <summary>The last Talk handle, or null.</summary>
    public ActionHandle? LastTalk { get; private set; }

    /// <summary>The talk-focus choices of a disabled row (and squelch-row choices with no target) so far.</summary>
    public int FocusRefusals { get; private set; }

    /// <summary>The '/' commands run so far (each answered by an action or a line).</summary>
    public int CommandsRun { get; private set; }

    /// <summary>The '/' commands answered with a line alone (a channel, a command not built, a usage line) so far.</summary>
    public int CommandsDeclined { get; private set; }

    /// <summary>
    /// The player's options (<see cref="GameOptions"/>), read for Display Time Stamps and Stay in Chat Mode; set by the Chat tab's factory (the shell makes them after the chat). Null: the qualities' words.
    /// </summary>
    public GameOptions? Options { get; set; }

    /// <summary>The local time the time stamps show (<c>wcsftime</c> of the local time); tests set it.</summary>
    public Func<DateTime> LocalNow { get; set; } = static () => DateTime.Now;

    /// <summary>The language filter of <c>ClientSystem::AddTextToScroll</c> (S23's Filter Language option), applied to every line first; null for none.</summary>
    public Func<string, string>? LanguageFilter { get; set; }

    /// <summary>The window a line was typed in (retail's <c>m_idCurrentCommandSource</c>): S05's <c>/title</c> and <c>/clear</c> answer it. 0 before any line.</summary>
    public uint CommandSource { get; private set; }

    /// <summary>The last speaker on the @monarch channel (<c>gmCCommunicationSystem::SetLastAtMonarchUserName</c>, 11.6096 0x0058A3C0), or null.</summary>
    public string? LastAtMonarchUser => _lastAtMonarchUser;

    /// <summary>The last speaker on the @patron channel (<c>SetLastAtPatronUserName</c>, 11.6096 0x0058A480), or null.</summary>
    public string? LastAtPatronUser => _lastAtPatronUser;

    /// <summary>The settings kept per character (the opacities, the floaties' visibility and titles; <see cref="ChatWindowSettings"/>).</summary>
    public ChatWindowSettings Settings => _settings;

    /// <summary>The settings file's name once it is known, or null.</summary>
    public string? SettingsFileName => _settingsName;

    /// <summary>How many times the settings file was written.</summary>
    public int SettingsWrites { get; private set; }

    /// <summary>Raised by the Chat tab's Apply (<see cref="CommitOptions"/>), so the shell writes the layout file's <c>LS-CHATMASK</c> lines at once (retail writes the options at Apply).</summary>
    public event Action? MasksApplied;

    /// <summary>True while Display Time Stamps is on (<c>PlayerModule::DisplayTimeStamps</c>, 11.6096 0x005D4A00: options word 2, bit 0x40).</summary>
    public bool DisplayTimeStamps => OptionOn(DisplayTimeStampsOption, 2, 0x40);

    /// <summary>True while Stay in Chat Mode is on (<c>PlayerModule::StayInChatMode</c>, 11.6096 0x005D3DF0: options word 1, bit 0x800).</summary>
    public bool StayInChatMode => OptionOn(StayInChatModeOption, 1, 0x800);

    /// <summary>The floating chat whose window id is <paramref name="windowId"/> (2 to 5), or null.</summary>
    public GameChatWindow? Floaty(uint windowId) => _windows.FirstOrDefault(w => w.WindowId == windowId && !w.IsMain);

    /// <summary>The last @monarch speaker, for Monarch-Reply and <c>/mr</c>; a received @monarch channel line sets it too (<see cref="ChatCommands.LastAtMonarchName"/>).</summary>
    public void NoteAtMonarchUser(string name) => _lastAtMonarchUser = name;

    /// <summary>The last @patron speaker, for Patron-Reply and <c>/pr</c>; a received @patron channel line sets it too (<see cref="ChatCommands.LastAtPatronName"/>).</summary>
    public void NoteAtPatronUser(string name) => _lastAtPatronUser = name;

    /// <summary>
    /// Both opacities set and kept in the settings file, as the settings load sets them (<c>gmFloatyMainChatUI::UpdateFromPlayerModule</c>'s order: <c>SetDefaultOpacity</c>, then
    /// <c>SetActiveOpacity</c>). Every window takes them; under <see cref="UiRetailGlitches.ChatFloatyOpacityAtLogin"/> the floating chats take them only during the load.
    /// </summary>
    public void SetOpacities(float idle, float active)
    {
        _settings.Opacities = (idle, active);
        foreach (var window in _loadingSettings ? _windows : OpacityListeners())
        {
            window.SetDefaultOpacity(idle);
            window.SetActiveOpacity(active);
        }

        WriteSettings();
    }

    /// <summary>
    /// The Chat tab's default (idle) opacity option (0x10000080), heard at once: every window calls <c>ChatInterface::SetDefaultOpacity</c> (11.6096 0x004F4820) and nothing else, so the active
    /// opacity stays (<c>gmFloatyMainChatUI::RecvNotice_GameplayOptionChanged</c>, 0x004D31D0). Nothing is kept until the tab's Apply (<see cref="CommitOptions"/>).
    /// </summary>
    public void ShowDefaultOpacity(float idle)
    {
        foreach (var window in OpacityListeners())
        {
            window.SetDefaultOpacity(idle);
        }
    }

    /// <summary>The Chat tab's active opacity option (0x10000081), heard at once: every window calls <c>ChatInterface::SetActiveOpacity</c> (11.6096 0x004F48A0) alone (<see cref="ShowDefaultOpacity"/>).</summary>
    public void ShowActiveOpacity(float active)
    {
        foreach (var window in OpacityListeners())
        {
            window.SetActiveOpacity(active);
        }
    }

    // The windows that hear an opacity option: all of them, or only the main chat under the retail glitch (its floating chats take them at the next settings load).
    private IEnumerable<GameChatWindow> OpacityListeners()
    {
        var retail = (_context.Manager.Services.RetailGlitches & UiRetailGlitches.ChatFloatyOpacityAtLogin) != 0;
        return retail ? _windows.Where(static w => w.IsMain) : _windows;
    }

    /// <summary><c>gmFloatyChatUI::RecvNotice_SetChatWindowTitle</c> (11.6096 0x004CEFD0) for S05's <c>/title</c>: the floating chat <paramref name="windowId"/> (2 to 5) shows the title. False for another id.</summary>
    public bool SetWindowTitle(uint windowId, string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (Floaty(windowId) is not { } window)
        {
            return false;
        }

        window.SetWindowTitle(title);
        return true;
    }

    /// <summary><c>CM_UI::SendNotice_ClearChatBuffer</c> (11.6096 0x00479E90) for S05's <c>/clear</c>: 0 empties every window's log, a window id that window's.</summary>
    public void ClearChatBuffer(uint windowId)
    {
        foreach (var window in _windows)
        {
            window.ClearChatBuffer(windowId);
        }
    }

    /// <summary>The font the chat logs are in (<see cref="ChatFontRules"/>), or null while none was set (the layout's).</summary>
    public IUiFont? ChatFont { get; private set; }

    /// <summary>
    /// The Chat tab's Apply (<c>PlayerOptionPage::SaveCurrentValues</c>, 11.6096 0x004F3370): the settings file gets <paramref name="opacities"/> (null while the tab set none: the file keeps
    /// its own), each window keeps the mask it shows, and <see cref="MasksApplied"/> writes the masks. Until then the other writes of the two files keep the last applied values.
    /// </summary>
    public void CommitOptions((float Default, float Active)? opacities)
    {
        if (opacities is { } o)
        {
            _settings.Opacities = o;
        }

        foreach (var window in _windows)
        {
            window.KeepTextTypeMask();
        }

        WriteSettings();
        MasksApplied?.Invoke();
    }

    // CM_UI::SendNotice_FontSettingsChanged (11.6096 0x00479FF0) to every window: the font Chat_<face>_<size> (the preferences', else their start values), or a named error and the font kept.
    private void ApplyChatFont()
    {
        var face = _preferences?.GetChoice(ChatFontRules.FacePreference) ?? (uint)PreferenceTable.Find(ChatFontRules.FacePreference)!.Start;
        var size = _preferences?.GetChoice(ChatFontRules.SizePreference) ?? (uint)PreferenceTable.Find(ChatFontRules.SizePreference)!.Start;
        var services = _context.Manager.Services;
        if (services.EnumMaps is not { } maps || services.Fonts is not { } fonts)
        {
            _context.Manager.LogOnce("chat:font:source", LogSeverity.Warning, "ChatInterface::RecvNotice_FontSettingsChanged: no enum maps or fonts are wired; the chat logs keep the layout's font");
            return;
        }

        if (!ChatFontRules.TryFontDid(maps, face, size, out var did) || fonts.GetFont(did) is not { } font)
        {
            _context.Manager.LogOnce(
                $"chat:font:{face}:{size}",
                LogSeverity.Error,
                $"ChatInterface::RecvNotice_FontSettingsChanged: the chat font {ChatFontRules.FontName(face, size) ?? $"of face {face}, size {size}"} is not in the dats' font map (group 2, enum 0x{ChatFontRules.MapEnum:X8}); the chat logs keep their font");
            return;
        }

        ChatFont = font;
        foreach (var window in _windows)
        {
            window.SetChatFont(font);
        }
    }

    private void OnPreferenceChanged(PreferenceChanged change)
    {
        if (string.Equals(change.Name, ChatFontRules.FacePreference, StringComparison.OrdinalIgnoreCase) || string.Equals(change.Name, ChatFontRules.SizePreference, StringComparison.OrdinalIgnoreCase))
        {
            ApplyChatFont();
        }
    }

    /// <summary>
    /// Every line to the windows (<c>ClientSystem::AddTextToScroll</c>, 11.6096 0x005649F0, then <c>RecvNotice_DisplayFinalStringInfo</c>): the language filter first, then the time stamp when Display
    /// Time Stamps is on and the type is not 26, then the <c>/log</c> copy of a line that is not type 26 (<c>GameChat.Files.cs</c>); type 26 also reaches the spew box. <paramref name="destination"/> 0 lets each window's mask decide; a window id sends the line to that window alone.
    /// </summary>
    public void Deliver(int type, string text, int taggedLength = -1, uint destination = 0) => DeliverAt(type, text, taggedLength, destination, null);

    // Deliver with the time stamp's moment: null is now, a replayed line passes the time it arrived (AddTextToScroll stamps each line once, when it arrives).
    private void DeliverAt(int type, string text, int taggedLength, uint destination, DateTime? at, bool answer = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (LanguageFilter is { } filter)
        {
            text = filter(text);
        }

        var prefix = TimeStamp(type, at);
        if (type != ChatTextTypes.SpewBox && CopyTooLong(type, prefix, text))
        {
            return;
        }

        if (type == ChatTextTypes.SpewBox)
        {
            Spew?.DisplayStringInfo(type, UiStringRef.FromLiteral(text));
        }

        foreach (var window in _windows)
        {
            window.DisplayText(type, text, prefix, taggedLength, destination, answer);
        }
    }

    /// <summary>
    /// A notice's line to the windows (the router's notices; see <see cref="Deliver(int, string, int, uint)"/>). With a <see cref="LanguageFilter"/>, or while <c>/log</c> copies the chat, the reference is
    /// resolved and its text filtered and copied first, as <c>ClientCommunicationSystem::RecvNotice_DisplayStringInfo</c> sends every notice through <c>AddTextToScroll</c>.
    /// </summary>
    public void Deliver(int type, in UiStringRef text, uint destination = 0)
    {
        if (LanguageFilter is not null || (type != ChatTextTypes.SpewBox && _context.Manager.Services.ChatFiles?.CopyName is not null))
        {
            if (text.IsLiteral)
            {
                DeliverAt(type, text.Literal!, -1, destination, null);
                return;
            }

            if (_context.Manager.Services.Strings is { } strings && strings.TryGetString(text, out var resolved))
            {
                DeliverAt(type, resolved, -1, destination, null);
                return;
            }

            _context.Manager.LogOnce("chat:filter-unresolved", LogSeverity.Warning, "TODO(chat-language-filter-notices): a notice's string did not resolve, so the language filter and the chat copy could not read it; the notice is shown unfiltered and not copied");
        }

        if (type == ChatTextTypes.SpewBox)
        {
            Spew?.DisplayStringInfo(type, text);
        }

        var prefix = TimeStamp(type, null);
        foreach (var window in _windows)
        {
            window.DisplayStringInfo(type, text, prefix, destination);
        }
    }

    /// <summary>Follows the selection and reports an action the action layer refused, the server failed or timed out, once it completes (a confirmed recall or AFK change says so).</summary>
    public void Update()
    {
        TryLoadSettings();
        for (var i = 0; i < _windows.Count; i++)
        {
            _windows[i].UseTime(); // the opacity fade (ChatInterface::ListenToGlobalMessage)
        }

        var target = _speakableGuid;
        NoteSelection();
        if (_speakableGuid != target)
        {
            RefreshFocusRows(); // S05: a new speakable target enables the Selected row (gmMainChatUI::SetSelected)
        }

        for (var i = _sending.Count - 1; i >= 0; i--)
        {
            var (handle, result) = _sending[i];
            if (!handle.IsCompleted)
            {
                continue;
            }

            _sending.RemoveAt(i);
            // NotImplemented is a loud stub (the stand-in's unanswered rows); Cancelled the session ending. Both are said, so no line vanishes without a word.
            if (handle.Outcome is { Kind: ActionOutcomeKind.Refused or ActionOutcomeKind.ServerError or ActionOutcomeKind.TimedOut or ActionOutcomeKind.NotImplemented or ActionOutcomeKind.Cancelled } outcome)
            {
                Local(ChatCommands.FailureLine(result.FailurePrefix, outcome));
            }
            else if (handle.Outcome is { Kind: ActionOutcomeKind.Confirmed } && result.SuccessLine is { } done)
            {
                Local(done);
            }
        }
    }

    /// <summary>A line of the shell's own, shown in the chat as system text (never sent).</summary>
    public void Local(string text) => Show(ChatTextTypes.System, text);

    /// <summary>Shows <paramref name="text"/> as <see cref="Local"/> does, as an answer to what the person typed: shown under <c>--clean-hud</c> too (<see cref="GameChatWindow.Hides"/>).</summary>
    public void Answer(string text) => DeliverAt(ChatTextTypes.System, text, 0, 0, null, answer: true);

    /// <summary>
    /// Sends what was typed in the main chat (<see cref="Submit(string, uint)"/> with window 1, one of the two main chat ids <c>OnChatCommand</c> tests).
    /// </summary>
    public void Submit(string text) => Submit(text, 1);

    /// <summary>
    /// Sends what was typed in the chat window <paramref name="windowId"/> (1 and 8 the main chat, 2 to 5 the floating chats; <c>ChatInterface::ProcessCommand</c> hands its window id on, kept as
    /// <see cref="CommandSource"/>) as <c>OnChatCommand</c> (11.6096 0x005821A0) takes it: a '/' or '@' line runs the command table, a ':' or ';' line is an emote, plain text in a floating chat is
    /// local speech and in the main chat goes by the talk focus (<see cref="ChatCommands.Submit"/>).
    /// </summary>
    public void Submit(string text, uint windowId)
    {
        ArgumentNullException.ThrowIfNull(text);
        CommandSource = windowId;
        NoteSelection();
        var trimmed = text.TrimStart();
        var isCommand = ChatCommands.IsCommand(text) || trimmed.StartsWith(':') || trimmed.StartsWith(';');
        if (isCommand)
        {
            CommandsRun++;
        }

        var result = _commands.Submit(text, windowId, Focus, SpeakableName());
        if (isCommand && result.Handle is null && result.Lines.Count > 0 && !result.ClientHandled)
        {
            CommandsDeclined++;
        }

        Apply(result);
    }

    // Shows a command's lines, logs its TODO, opens its question and tracks its action.
    private void Apply(ChatCommandResult result)
    {
        if (result.Dialog is { } dialog)
        {
            // The yes/no question (DieDialogCallback, HouseAbandonDialogCallback_First); a yes runs the command's next step.
            var data = UiDialogData.Of(UiDialogType.Confirmation, UiStringRef.FromLiteral(dialog.Text)).WithQueue(DialogFactory.ImmediateQueue);
            _context.Manager.Dialogs.MakeCallbackDialog(data, answer =>
            {
                if (answer.ConfirmationResponse == true)
                {
                    Apply(dialog.Yes());
                }
            });
        }

        if (result.TodoKey is { } key && result.TodoMessage is { } message)
        {
            _context.Manager.LogOnce(key, LogSeverity.Warning, message);
        }

        foreach (var line in result.Lines)
        {
            DeliverAt(line.Type, line.Text, 0, 0, null, answer: true); // the reply to the person's typed command
        }

        if (result.Handle is { } handle)
        {
            if (result.IsTalk)
            {
                TalkSent++;
                LastTalk = handle;
            }

            _sending.Add((handle, result));
        }
    }

    /// <summary>The main chat's menu choice of a focus row (<c>gmMainChatUI::HandleSelection</c>, 11.6096 0x004CE1B0).</summary>
    public void SelectFocus(TalkFocus focus)
    {
        // S05 (gmMainChatUI::HandleSelection, 11.6096 0x004CE1B0): a disabled row is ignored and the menu goes back to the focus it had; an enabled one becomes the focus.
        if (IsFocusEnabled(focus))
        {
            Focus = focus;
            FocusRules.Chose(focus);
            return;
        }

        FocusRefusals++;
        var back = GetRow(Focus) ?? _allRow;
        if (_menu is not null && back is not null)
        {
            _menu.SetSelectedItem(back, false);
        }
    }

    /// <summary>S05: the talk-focus rows' enable rules (<see cref="ChatTalkFocus"/>); S07 and S08 call <see cref="ChatTalkFocus.SetEnabled"/> for the fellowship and allegiance rows, then <see cref="RefreshFocusRows"/>.</summary>
    public ChatTalkFocus FocusRules { get; } = new();

    /// <summary>S05: the chat commands (the reply-key names <see cref="ChatCommands.LastAtMonarchName"/> and <see cref="ChatCommands.LastAtPatronName"/> for S06, and the hooks other slices wire).</summary>
    public ChatCommands Commands => _commands;

    /// <summary>S05: true when the row of <paramref name="focus"/> may be chosen now.</summary>
    public bool IsFocusEnabled(TalkFocus focus) => FocusRules.IsEnabled(focus, _context.Session.State, SpeakableName() is { Length: > 0 }, ChatOlthoi.IsOlthoi(_context.Session.State.Self.Qualities));

    /// <summary>
    /// S05: puts each focus row in its enabled (1) or disabled (13) state (<c>gmMainChatUI::ResetAllTalkFocusMenuButtons</c>, 11.6096 0x004CE110), and falls back to All when the current focus was
    /// disabled (<c>gmMainChatUI::EnableSelection</c>, 0x004CED10).
    /// </summary>
    public void RefreshFocusRows()
    {
        if (!FocusRules.GroupRowsDriven)
        {
            _context.Manager.LogOnce(
                "chat:focus-group-rows",
                LogSeverity.Warning,
                "TODO(s05-focus-group-rows-s07-s08): the Fellows, Patron, Monarch and Vassals talk-focus rows stay disabled until the fellowship (S08) and allegiance (S07) tabs drive them");
        }

        if (_menu is not null)
        {
            for (var i = 0; i < _menu.ItemCount; i++)
            {
                if (_menu.GetItem(i) is { } row && row.InqProperty(TalkFocusProperty, out var value) && value is UiEnumProperty { Value: var v })
                {
                    row.SetState(IsFocusEnabled((TalkFocus)v) ? ChatTalkFocus.EnabledState : ChatTalkFocus.DisabledState);
                }
            }
        }

        if (!IsFocusEnabled(Focus))
        {
            Focus = TalkFocus.All;
            if (_menu is not null && _allRow is not null)
            {
                _menu.SetSelectedItem(_allRow, false);
            }
        }
    }

    // Handle_Communication__Recv_ChatRoomTracker (11.6096 0x0056F2A0): the Allegiance row follows the allegiance room, and a player who chose it before gets it back as the focus.
    private void RoomsArrived()
    {
        RefreshFocusRows();
        if (FocusRules.WantsAllegianceChat && IsFocusEnabled(TalkFocus.Allegiance) && Focus != TalkFocus.Allegiance)
        {
            Focus = TalkFocus.Allegiance;
            if (_menu is not null && GetRow(TalkFocus.Allegiance) is { } row)
            {
                _menu.SetSelectedItem(row, false);
            }
        }
    }

    // The squelch toggle row (gmMainChatUI::ToggleSquelchOnCurrentSpeakableTarget, 11.6096 0x004CDEA0): with a speakable target, ModifyCharacterSquelch of the opposite of
    // gmCCommunicationSystem::IsSquelched(id, "", 1) (the globals' "all" or the entry's full mask), by id and name, all types; the menu goes back to the focus.
    private void SquelchRowChosen()
    {
        if (_speakableGuid != 0 && SpeakableName() is { Length: > 0 } name)
        {
            var squelched = _context.Session.State.Squelches.IsSquelched(_speakableGuid, string.Empty, 1);
            Apply(new ChatCommandResult
            {
                Handle = _context.Session.Actions.CommandAction(
                    CommandMessage.Of(CommandOpcodes.ModifyCharacterSquelch, CommandField.Flag(!squelched), CommandField.U32(_speakableGuid), CommandField.Str(name), CommandField.U32(1)),
                    ActionSource.Ui),
                FailurePrefix = "the squelch was not sent",
            });
        }
        else
        {
            FocusRefusals++;
        }

        var back = GetRow(Focus) ?? _allRow;
        if (_menu is not null && back is not null)
        {
            _menu.SetSelectedItem(back, false);
        }
    }

    // S05: GameEvent 0x0271 printed as Handle_House__Recv_AvailableHouses does.
    private void ShowAvailableHouses()
    {
        if (ChatStateReads.TryGetAvailableHouses(_context.Session.State, out var type, out var locations, out var total))
        {
            foreach (var line in ChatCommands.AvailableHousesLines(type, locations, total))
            {
                Show(line.Type, line.Text);
            }
        }
    }

    // /clear and /title (DoClear, DoTitle) on these windows: the clear notice (0 is every window) and the floating chat's title.
    private sealed class WindowCommands(GameChat owner) : IChatWindowCommands
    {
        public void Clear(uint windowId, bool all) => owner.ClearChatBuffer(all ? 0 : windowId);

        public bool SetTitle(uint windowId, string title) => owner.SetWindowTitle(windowId, title);
    }

    /// <summary>
    /// <c>CM_UI::SendNotice_StartTell</c> (11.6096 0x0047A5B0): the main chat alone hears it, and its <see cref="GameChatWindow.StartTell"/> (<c>ChatInterface::StartTell</c> 0x004F4E50) activates the
    /// entry, sets it to "@tell &lt;name&gt;, " and puts the caret at its end. The friends tab's Send Tell calls it. False, logged, when the shell has no main chat entry.
    /// </summary>
    public bool StartTell(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (Main is not { Entry: not null } main)
        {
            _context.Manager.LogOnce("chat:start-tell", LogSeverity.Warning, "ChatInterface::StartTell: the main chat has no entry; the tell is not started (TODO(social-start-tell))");
            return false;
        }

        main.StartTell(name);
        return true;
    }

    /// <summary>Unregisters from the router and stops listening.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription.Dispose();
        if (_preferences is not null)
        {
            _preferences.Changed -= OnPreferenceChanged;
        }

        foreach (var s in _s05Subscriptions)
        {
            s.Dispose();
        }

        _context.Manager.TextTagClicked -= OnTextTagClicked;
        if (Main?.Window is UiChatWindowElement main)
        {
            _context.Manager.Input.UnregisterInputMap(GameChatWindow.ChatModeMap, main);
            _context.Manager.Input.UnregisterInputMap(GameChatWindow.ChatMap, main);
        }

        if (_context.Notices is { } router)
        {
            if (ReferenceEquals(router.SpewBox, _spewSink))
            {
                router.SpewBox = null;
            }

            if (ReferenceEquals(router.Chat, _sink))
            {
                router.Chat = null;
            }
        }

        Spew?.Dispose();
        foreach (var window in _windows)
        {
            window.Dispose();
        }

        (_commands.Framerate as IDisposable)?.Dispose(); // the frame-rate display the shell made for /framerate hears every frame
        DetachFiles();
    }

    private GameChatWindow Add(UiElement window)
    {
        var chat = new GameChatWindow(_context.Manager, window, (w, text) => Submit(text, w.WindowId));
        _windows.Add(chat);
        return chat;
    }

    // The windows' keys, buttons and notices (docs/retail-ui.md section 21.2.1).
    private void WireWindows(UiElement? mainChat)
    {
        foreach (var window in _windows)
        {
            window.StayInChatMode = () => StayInChatMode;
            window.LastTeller = () => _lastTeller;
            window.LastAtMonarchUser = () => _lastAtMonarchUser;
            window.LastAtPatronUser = () => _lastAtPatronUser;
            window.SelectedPlayerName = SelectedPlayerName;
            window.VisibilityChanged += OnWindowVisibilityChanged;
            window.TitleChanged += OnWindowTitleChanged;
        }

        // gmMainChatUI::RecvNotice_SetPanelVisibility (11.6096 0x004CD9F0): each floaty button shows its window's visibility (state 6 shown, 1 hidden).
        for (var i = 0; i < _floatyButtons.Length; i++)
        {
            _floatyButtons[i] = mainChat?.GetChildRecursive(FirstFloatyButtonId + (uint)i);
            if (Floaty((uint)(i + 2)) is { } floaty)
            {
                SetFloatyButton(floaty.WindowId, floaty.Window.Visible);
            }
        }

        // gmMainChatUI::PostInit (11.6096 0x004CEDA0): the main chat hears the chat-mode map at 3010 (above the focused entry) and the chat map at 1000; the floaties register neither.
        if (Main?.Window is UiChatWindowElement main)
        {
            _context.Manager.Input.RegisterInputMap(GameChatWindow.ChatModeMap, main, GameChatWindow.ChatModeMapPriority);
            _context.Manager.Input.RegisterInputMap(GameChatWindow.ChatMap, main, GameChatWindow.ChatMapPriority);
        }

        _context.Manager.TextTagClicked += OnTextTagClicked;
    }

    // gmMainChatUI::RecvNotice_TextTag_IIDStringClick (11.6096 0x004CDA80): a Tell tag's click starts a tell in the main chat, unless its entry has the focus.
    private void OnTextTagClicked(UiTextTag tag, uint button)
    {
        if (tag.Type == UiTextTagParser.TellType && Main is { IsTextEntryFocused: false } main && tag.Text.Length > 0)
        {
            main.StartTell(tag.Text);
        }
    }

    // ChatInterface::OnAction's Tell to Selected: the selected object's name when its id is a player's.
    private string? SelectedPlayerName()
    {
        var selected = SelectedProvider?.Invoke() ?? 0;
        return ChatTextTags.IsPlayerId(selected) && _context.Session.State.Objects.TryGet(selected, out var obj) && !string.IsNullOrEmpty(obj.Name) ? obj.Name : null;
    }

    private void OnWindowVisibilityChanged(GameChatWindow window, bool shown)
    {
        if (window.IsMain)
        {
            return;
        }

        SetFloatyButton(window.WindowId, shown);
        if (TagOf(window) is { } tag)
        {
            _settings.Shown[tag] = shown; // gmFloatyChatUI::SetVisible stores it (Option_Placement_Visibility 0x1000008A)
            WriteSettings();
        }
    }

    private void OnWindowTitleChanged(GameChatWindow window, string title)
    {
        if (TagOf(window) is { } tag)
        {
            _settings.Titles[tag] = title; // Option_Placement_Title 0x1000008D
            WriteSettings();
        }
    }

    private void SetFloatyButton(uint windowId, bool shown)
    {
        var index = (int)windowId - 2;
        if (index >= 0 && index < _floatyButtons.Length && _floatyButtons[index] is { } button)
        {
            button.SetState(shown ? UiStateIds.Highlight : UiStateIds.Normal);
        }
    }

    /// <summary>The main chat's button that opens the floating chat <paramref name="windowId"/> (2 to 5), or null.</summary>
    public UiElement? FloatyButton(uint windowId) => windowId is >= 2 and <= 5 ? _floatyButtons[windowId - 2] : null;

    private static string? TagOf(GameChatWindow window)
    {
        foreach (var w in ScreenLayoutFile.Windows)
        {
            if (w.ElementId == window.Window.ElementId)
            {
                return w.Tag;
            }
        }

        return null;
    }

    private static readonly PlayerOptionDef? DisplayTimeStampsOption = PlayerOptionTable.All.FirstOrDefault(static o => o.Name == "DisplayTimeStamps");

    private static readonly PlayerOptionDef? StayInChatModeOption = PlayerOptionTable.All.FirstOrDefault(static o => o.Name == "StayInChatMode");

    private bool OptionOn(PlayerOptionDef? option, int word, uint mask)
    {
        if (Options is { } options && option is not null)
        {
            return options.Get(option);
        }

        var q = _context.Session.State.Self.Qualities;
        return ((word == 1 ? q.CharacterOptions1 : q.CharacterOptions2) & mask) != 0;
    }

    private string? TimeStamp(int type, DateTime? at) => type != ChatTextTypes.SpewBox && DisplayTimeStamps ? ChatEntryRules.TimeStampPrefix(at ?? LocalNow()) : null;

    // The settings file: read once the world and the character are known (the layout file's conditions), applied in gmFloatyChatUI::UpdateFromPlayerModule's order (opacities, visibility, title).
    private void TryLoadSettings()
    {
        if (_settingsLoaded || _disposed)
        {
            return;
        }

        var state = _context.Session.State;
        if ((state.Self.Name ?? SelectedCharacterName(state)) is not { Length: > 0 } character)
        {
            return;
        }

        _settingsLoaded = true;
        var store = _context.Manager.Services.ScreenLayouts;
        if (store is null)
        {
            _context.Manager.LogOnce("chat:settings-store", LogSeverity.Warning, "TODO(g6-layout-store): the host gave the chat no layout store; the chat opacities, floating chats and titles last for the session only");
            return;
        }

        _settingsName = ChatWindowSettingsFile.Name(state.WorldName ?? "world", character);
        if (store.Read(_settingsName) is not { } text)
        {
            return;
        }

        var loaded = ChatWindowSettingsFile.Parse(text, out var bad);
        if (bad > 0)
        {
            _context.Manager.LogOnce("chat:settings-bad", LogSeverity.Warning, $"the chat settings file {_settingsName} has {bad} line(s) not understood; they were skipped");
        }

        _loadingSettings = true;
        try
        {
            if (loaded.Opacities is { } o)
            {
                SetOpacities(o.Default, o.Active);
            }

            foreach (var window in _windows)
            {
                if (TagOf(window) is not { } tag || window.IsMain)
                {
                    continue;
                }

                if (loaded.Shown.TryGetValue(tag, out var shown))
                {
                    window.Window.SetVisible(shown);
                }

                if (loaded.Titles.TryGetValue(tag, out var title))
                {
                    window.SetWindowTitle(title);
                }
            }
        }
        finally
        {
            _loadingSettings = false;
        }
    }

    // The selected character's name from the character list, or null; a plain loop, as TryLoadSettings runs each frame until it loads.
    private static string? SelectedCharacterName(GameState state)
    {
        var entries = state.Characters.Entries;
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Guid == state.Characters.SelectedGuid)
            {
                return entries[i].Name;
            }
        }

        return null;
    }

    private void WriteSettings()
    {
        if (_loadingSettings || _settingsName is null || _context.Manager.Services.ScreenLayouts is not { } store)
        {
            return;
        }

        store.Write(_settingsName, ChatWindowSettingsFile.Format(_settings));
        SettingsWrites++;
    }

    /// <summary>The lines of the current world entry, oldest first (what a new shell replays).</summary>
    internal static IEnumerable<ChatLine> EntryLines(ChatLog log)
    {
        // Only the lines of the current world entry: a new entry's chat starts empty (retail's chat log dies with gmGamePlayUI).
        var fromEntry = Math.Min(log.Count, (int)Math.Max(0, log.Total - log.EntryMark));
        for (var i = log.Count - fromEntry; i < log.Count; i++)
        {
            yield return log[i];
        }
    }

    private void OnChat(in ChatReceived e)
    {
        _commands.NoteReceived(e.Line); // the @monarch and @patron speakers (Handle_Communication__ChannelBroadcast)
        _lastAtMonarchUser = _commands.LastAtMonarchName ?? _lastAtMonarchUser;
        _lastAtPatronUser = _commands.LastAtPatronName ?? _lastAtPatronUser;
        NoteTeller(e.Line, swapped: Show(e.Line, replayed: false));
    }

    // gmCCommunicationSystem::GetLastTeller: the last player who sent this one a tell. HearDirectSpeech sets it only on the branch that shows the words, so a tell shown swapped sets nothing; one
    // that keeps its words for want of the exe's lines sets it.
    private void NoteTeller(in ChatLine line, bool swapped)
    {
        if (line.Kind == ChatKind.Tell && !swapped && !string.IsNullOrEmpty(line.Sender) && line.SenderGuid != _context.Session.State.Self.Guid)
        {
            _lastTeller = line.Sender;
        }
    }

    // gmMainChatUI::RecvNotice_SelectionChanged: a selected creature (PublicWeenieDesc::IsTalkable is item type 0x10), other than the player, becomes the target and stays it.
    private void NoteSelection()
    {
        var selected = SelectedProvider?.Invoke() ?? 0;
        var state = _context.Session.State;
        if (selected != 0 && selected != state.Self.Guid && state.Objects.TryGet(selected, out var obj) && obj.ItemType == CreatureItemType)
        {
            _speakableGuid = selected;
            _speakableName = obj.Name;
        }
    }

    private string? SpeakableName()
    {
        if (_speakableGuid != 0 && _context.Session.State.Objects.TryGet(_speakableGuid, out var obj) && !string.IsNullOrEmpty(obj.Name))
        {
            return obj.Name;
        }

        return _speakableName;
    }

    private UiElement? GetRow(TalkFocus focus)
    {
        if (_menu is null)
        {
            return null;
        }

        for (var i = 0; i < _menu.ItemCount; i++)
        {
            if (_menu.GetItem(i) is { } row && row.InqProperty(TalkFocusProperty, out var value) && value is UiEnumProperty { Value: var v } && v == (uint)focus)
            {
                return row;
            }
        }

        return null;
    }

    // A session line; true when it was shown swapped across the Olthoi line. A replayed one is stamped with the local time it arrived (ChatLine.Time on the session clock), not the time the shell
    // was made.
    private bool Show(in ChatLine line, bool replayed)
    {
        var state = _context.Session.State;
        if (ChatSquelch.Hides(line, state.Squelches, state.Self.Guid)) // the client's squelch test (IsSquelched)
        {
            return false;
        }

        if (!ChatLineText.TryFormatDisplay(line, state.Self.Guid, out var display, state.ChatRooms))
        {
            return false;
        }

        var swapped = ChatOlthoi.Swaps(line, state.Self.Qualities, state.Self.Guid, out var senderIsOlthoi) && OlthoiSwapped(line, ref display, senderIsOlthoi);
        DateTime? at = replayed ? LocalNow().AddSeconds(line.Time - _context.Session.Clock.Now) : null;
        DeliverAt(display.Type, display.Text, display.TaggedLength, 0, at);
        return swapped;
    }

    // HearSpeech, HearDirectSpeech and HearEmote: the swapped line ("Name line", untagged) in the line's own type. The ten lines of each kind are read from the user's exe; without them the words
    // stay (false), said once.
    private bool OlthoiSwapped(in ChatLine line, ref ChatDisplayLine display, bool senderIsOlthoi)
    {
        var services = _context.Manager.Services;
        var exe = services.ExeText?.Invoke();
        if (ChatOlthoi.SwappedText(line.Sender ?? string.Empty, senderIsOlthoi, ChatOlthoi.Roll(services.Random), exe) is { } swapped)
        {
            display = new ChatDisplayLine(display.Type, swapped, 0);
            return true;
        }

        _context.Manager.LogOnce("chat:olthoi-lines", LogSeverity.Warning,
            "the Olthoi speech lines are read from acclient.exe beside the dats, which gave none (" + (exe?.Problem ?? "no exe") + "); a speaker across the Olthoi line keeps its words");
        return false;
    }

    // A line of the shell's own or a command's answer: shown as written (no tags).
    private void Show(int type, string text) => Deliver(type, text, taggedLength: 0);

    // gmMainChatUI::InitTalkFocusMenu: a row for the squelch toggle, then one per focus, in retail's order. Returns the All row.
    private UiElement? InitTalkFocusMenu(UiMenu menu)
    {
        menu.ListBox?.Flush();
        var strings = _context.Manager.Services.Strings;
        (string Token, TalkFocus? Focus)[] rows =
        [
            ("ID_Chat_SquelchSelectedNoSelection", null),
            ("ID_Chat_TellToMonarch", TalkFocus.Monarch),
            ("ID_Chat_TellToSelectedNoSelection", TalkFocus.Selected),
            ("ID_Chat_TellToPatron", TalkFocus.Patron),
            ("ID_Chat_TellToAll", TalkFocus.All),
            ("ID_Chat_TellToVassals", TalkFocus.Vassals),
            ("ID_Chat_TellToFellows", TalkFocus.Fellows),
            ("ID_Chat_TellToAllegiance", TalkFocus.Allegiance),
            ("ID_Chat_TellToGeneral", TalkFocus.General),
            ("ID_Chat_TellToTrade", TalkFocus.Trade),
            ("ID_Chat_TellToLFG", TalkFocus.Lfg),
            ("ID_Chat_TellToRoleplay", TalkFocus.Roleplay),
            ("ID_Chat_TellToSociety", TalkFocus.Society),
            ("ID_Chat_TellToOlthoi", TalkFocus.Olthoi),
        ];
        UiElement? all = null;
        var index = 0;
        foreach (var (token, focus) in rows)
        {
            UiStringRef text;
            if (strings is not null && strings.TryReference(StringTableEnum, token, out var reference))
            {
                text = reference;
            }
            else
            {
                text = UiStringRef.FromLiteral(token);
                _context.Manager.LogOnce($"chat:string:{token}", LogSeverity.Warning, $"TODO(g4-chat-strings): string {token} is not in the game string table; the talk-focus menu shows its name");
            }

            if (menu.InsertTextItem(text, index++) is { } row)
            {
                if (focus is { } f)
                {
                    row.SetProperty(new UiEnumProperty(TalkFocusProperty, (uint)f));
                    if (f == TalkFocus.All)
                    {
                        all = row;
                    }
                }
            }
        }

        if (all is not null)
        {
            menu.SetSelectedItem(all, false);
        }

        return all;
    }

    private sealed class MenuListener(GameChat owner) : IUiElementListener
    {
        public UiListenResult ListenToElementMessage(in UiElementMessage message)
        {
            if (message.MessageId == UiMessageIds.MenuSelection && message.ElementId == TalkFocusMenuId)
            {
                if (message.Item is { } row && row.InqProperty(TalkFocusProperty, out var value) && value is UiEnumProperty focus)
                {
                    owner.SelectFocus((TalkFocus)focus.Value);
                }
                else
                {
                    owner.SquelchRowChosen(); // the squelch toggle row
                }
            }

            return UiListenResult.Default;
        }
    }

    // The router's chat sink: the notices' lines to every window (with the time stamp).
    private sealed class FanOut(GameChat owner) : IUiNoticeSink
    {
        public void DisplayStringInfo(int textType, in UiStringRef text) => owner.Deliver(textType, text);
    }

    // The router's spew box sink: type 26 to the spew box and to every chat window whose mask has it (RecvNotice_DisplayFinalStringInfo; no default mask has bit 26).
    private sealed class SpewAndChat(GameChat owner) : IUiNoticeSink
    {
        public void DisplayStringInfo(int textType, in UiStringRef text) => owner.Deliver(textType, text);
    }
}

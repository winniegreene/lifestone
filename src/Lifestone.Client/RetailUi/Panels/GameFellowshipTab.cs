using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The social page's fellowship tab (page 12; <c>gmFellowshipUI</c>, class 0x1000002D, tab page 0x10000292 of layout 0x21000030; 11.6096 0x0048E610 to 0x00490B60; docs/retail-ui.md section 23.18.2): the
/// not-in frame (the explanation, the name entry, the four fellowship options and Create) or the in frame (the name, one row per fellow with its level, share and three vitals, and the six buttons),
/// over the session's one fellowship (<see cref="GameState.Fellowship"/>), and the fellowship invitation's dialog.
/// </summary>
/// <remarks>
/// <para><b>Built</b> (<c>PostInit</c> 0x00490020): the option boxes take their option, label and tooltip (table 0x10000003); then <see cref="Update"/>. It claims the type-4 questions from the
/// shell's <see cref="ServerConfirmation"/> and wraps the radar's and the selection's relations with <see cref="FellowshipRelations"/>.</para>
/// <para><b>Update</b> (<c>Update</c> 0x0048F720), <b>stats</b> (<c>UpdateFellowStats</c> 0x0048EE00), <b>vitals</b> (<c>UpdateFellowVitals</c> 0x0048F040), <b>selection</b> (<c>UpdateFellowSelection</c>
/// 0x0048F3D0) and <b>buttons</b> (<c>UpdateButtons</c> 0x0048E9A0, <see cref="FellowshipRules.Buttons"/>) as retail; the session's notices drive them and write retail's chat lines
/// (<see cref="FellowshipRules.ChatLine"/>).</para>
/// <para><b>Glitches</b> (<c>--retail-fellowship-tab</c>): a. a fellow selected in the world selects its row without refreshing the buttons (the default refreshes them); b. a non-leader of an open
/// fellowship with no player selected keeps Recruit's state (the default ghosts it); c. Open/Close flips the shown word before the server answers (the default shows the server's); d. the share sums
/// 32 bits (the default 64); e. the share truncates a float (six even fellows 44, eight 34, an exact 7/20 34; the default 45, 35 and 35; <see cref="FellowshipRules.EvenSplitPercent"/> cites the x87
/// precision); f. Create sends a name that formats to nothing (the default logs and sends nothing).</para>
/// <para><b>Talk focus.</b> The fellowship talk-focus enable (<c>SetTalkFocusEnabled(3, ...)</c> 0x00589EB0) is raised as <see cref="TalkFocusEnabled"/>, which the seam (<c>GamePanels.S08.cs</c>)
/// gives to the main chat's Fellows row.</para>
/// <para><b>Global messages.</b> Retail registers the tab for global messages 1 (an unclaimed key action) and 3 (the frame), 3 only while not in a fellowship, but <c>gmFellowshipUI</c> has no
/// <c>ListenToGlobalMessage</c> of its own: its listener slot is an inherited empty one (11.6096 0x004F64C0, a bare <c>ret 8</c>), so neither message does anything, and Lifestone registers neither.</para>
/// </remarks>
public sealed class GameFellowshipTab : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The social page's panel id.</summary>
    public const uint Page = 12;

    /// <summary><c>gmFellowshipUI</c>'s class.</summary>
    public const uint ClassId = 0x1000002D;

    /// <summary>The fellowship tab's header button.</summary>
    public const uint TabId = 0x1000028E;

    /// <summary>The fellowship tab page.</summary>
    public const uint TabPageId = 0x10000292;

    /// <summary>The not-in-a-fellowship frame.</summary>
    public const uint NotInFrameId = 0x1000026B;

    /// <summary>The in-a-fellowship frame.</summary>
    public const uint InFrameId = 0x10000275;

    /// <summary>The fellowship name entry.</summary>
    public const uint NameEntryId = 0x1000026F;

    /// <summary>Create Fellowship.</summary>
    public const uint CreateId = 0x10000274;

    /// <summary>The fellowship's name text.</summary>
    public const uint NameTextId = 0x10000276;

    /// <summary>The fellows list.</summary>
    public const uint ListId = 0x10000279;

    /// <summary>Leader.</summary>
    public const uint LeaderId = 0x1000027B;

    /// <summary>Quit.</summary>
    public const uint QuitId = 0x1000027C;

    /// <summary>Open/Close.</summary>
    public const uint OpenId = 0x1000027D;

    /// <summary>Recruit.</summary>
    public const uint RecruitId = 0x1000027E;

    /// <summary>Dismiss.</summary>
    public const uint DismissId = 0x1000027F;

    /// <summary>Disband.</summary>
    public const uint DisbandId = 0x10000280;

    /// <summary>A row's instance-id attribute (the fellow's guid).</summary>
    public const uint RowFellowProperty = 0x1000000D;

    /// <summary>The confirmation type of a fellowship invitation (ACE <c>ConfirmationType.Fellowship</c>).</summary>
    public const uint InviteType = 4;

    private const uint RowNameId = 0x10000283;
    private const uint RowStatsId = 0x10000284;
    private static readonly (uint Meter, uint Text, string Token)[] Vitals =
    [
        (0x10000285, 0x10000286, "ID_Fellowship_FellowHealthStatus"),
        (0x10000287, 0x10000288, "ID_Fellowship_FellowStaminaStatus"),
        (0x10000289, 0x1000028A, "ID_Fellowship_FellowManaStatus"),
    ];

    private static readonly uint NameVariable = StringHash.Tokenize("NAME");
    private static readonly uint LevelVariable = StringHash.Tokenize("LEVEL");
    private static readonly uint ExperienceVariable = StringHash.Tokenize("EXPERIENCE");
    private static readonly uint CurVariable = StringHash.Tokenize("CUR");
    private static readonly uint MaxVariable = StringHash.Tokenize("MAX");
    private static readonly uint PlayerVariable = StringHash.Tokenize("PLAYER");

    private readonly UiLoginContext _context;
    private readonly GamePanels _panels;
    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly UiElement _tab;
    private readonly UiElement? _notIn;
    private readonly UiElement? _in;
    private readonly UiTextElement? _entry;
    private readonly UiElement? _create;
    private readonly UiTextElement? _nameText;
    private readonly UiListBox? _list;
    private readonly Dictionary<uint, UiElement> _buttons = [];
    private readonly List<(UiOptionCheckbox Box, uint PlayerOption)> _boxes = new(4);
    private readonly List<IDisposable> _subscriptions = [];
    private readonly List<string> _lines = [];
    private readonly FellowshipRelations? _radarRelations;
    private readonly FellowshipRelations? _selectionRelations;
    private readonly bool _retail;
    private uint _selectedFellow;
    private bool? _shownOpen;
    private uint _lastSelection;
    private uint _requestDialog;
    private uint _requestContext;
    private bool _requestWithdrawn;
    private bool _requestShown;
    private bool _disposed;
    private readonly UiElement? _page;
    private readonly IUiElementListener _visibility;

    private GameFellowshipTab(GamePanels panels, UiElement tab)
    {
        _panels = panels;
        _context = panels.Context;
        _manager = _context.Manager;
        _session = _context.Session;
        _tab = tab;
        _retail = (_manager.Services.RetailGlitches & UiRetailGlitches.FellowshipTab) != 0;
        _notIn = tab.GetChildRecursive(NotInFrameId);
        _in = tab.GetChildRecursive(InFrameId);
        _entry = tab.GetChildRecursive(NameEntryId) as UiTextElement;
        _create = tab.GetChildRecursive(CreateId);
        _nameText = tab.GetChildRecursive(NameTextId) as UiTextElement;
        _list = tab.GetChildRecursive(ListId) as UiListBox;
        foreach (var id in (uint[])[LeaderId, QuitId, OpenId, RecruitId, DismissId, DisbandId])
        {
            if (tab.GetChildRecursive(id) is { } button)
            {
                _buttons[id] = button;
            }
        }

        if (_notIn is null || _in is null || _list is null || _entry is null || _create is null || _buttons.Count != 6)
        {
            _manager.Services.Log.Error(UiElementManager.Category, "gmFellowshipUI: the fellowship tab lacks a frame, the name entry, Create, the list or a button; the parts it has are driven (TODO(social-layout))");
        }

        PostInitBoxes();

        var events = _session.Events;
        _subscriptions.Add(events.Subscribe<FellowshipChanged>(OnFellowshipChanged));
        _subscriptions.Add(events.Subscribe<QualitiesChanged>(OnQualitiesChanged));
        _subscriptions.Add(events.Subscribe<ConfirmationRequested>(OnConfirmationRequested));
        _subscriptions.Add(events.Subscribe<ConfirmationClosed>(OnConfirmationClosed));
        if (panels.Screen.Options is { } options)
        {
            options.Changed += OnOptionChanged;
        }

        tab.RegisterForElementMessages(this);

        // The social page hides and re-shows itself on a tab switch (UiPanel), so whether the tab shows settles only with the page's own visibility message: the page is heard for that.
        _page = panels.Host.ElementFor(Page);
        _visibility = new VisibilityListener(this);
        _page?.RegisterForElementMessages(_visibility);

        // The radar's and the selection indicator's fellowship relations (data only; their drawing is other slices').
        if (panels.Screen.RadarUi is { } radar)
        {
            _radarRelations = new FellowshipRelations(_session.State, radar.Relations);
            radar.Relations = _radarRelations;
        }

        if (panels.Screen.SelectionUi is { } selection)
        {
            _selectionRelations = new FellowshipRelations(_session.State, selection.Relations);
            selection.Relations = _selectionRelations;
        }

        // The invitation is this tab's (ClientUISystem::Handle_Character__ConfirmationRequest, 11.6096 0x00564E40, sends type 4 to gmFellowshipUI); a question already open moves here.
        var open = panels.Screen.Confirmations?.ClaimType(InviteType, "gmFellowshipUI");
        if (open is not null)
        {
            foreach (var (context, text) in open)
            {
                MakeFellowRequestDialog(context, text);
            }
        }
        else
        {
            foreach (var q in _session.State.PendingConfirmations.Where(static q => q.Type == InviteType).ToList())
            {
                MakeFellowRequestDialog(q.Context, q.Text);
            }
        }

        _lastSelection = SelectionNow;
        Update();
        SyncUpdateRequest();
    }

    /// <summary>Makes the controller for the social page's fellowship tab (the factory <c>GamePanels.S08.cs</c> queues); null, with the reason logged, when the page or the tab is missing.</summary>
    public static GameFellowshipTab? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(Page) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmFellowshipUI: the social page (panel {Page}) is missing from the layout; the fellowship tab is not built (TODO(g4-panel-page))");
            return null;
        }

        if (root.GetChildRecursive(TabPageId) is not { } tab)
        {
            log.Error(UiElementManager.Category, $"gmFellowshipUI: the fellowship tab 0x{TabPageId:X8} is missing from the social page; it is not built (TODO(social-layout))");
            return null;
        }

        return new GameFellowshipTab(panels, tab);
    }

    /// <inheritdoc/>
    public uint PanelId => Page;

    /// <summary>Raised when the fellowship talk focus (3, the main chat's Fellows row) is enabled or disabled; the seam gives it to the main chat.</summary>
    public event Action<bool>? TalkFocusEnabled;

    /// <summary>The fellowship talk-focus enable after the last fellowship notice.</summary>
    public bool TalkFocusNow { get; private set; }

    /// <summary>The tab page.</summary>
    public UiElement Tab => _tab;

    /// <summary>True while the in-a-fellowship frame shows (the model has a fellowship).</summary>
    public bool InFellowship => _session.State.Fellowship is not null;

    /// <summary>The list's rows now.</summary>
    public IReadOnlyList<UiElement> Rows => _list?.Items ?? [];

    /// <summary>The rows' fellow guids, in row order.</summary>
    public IReadOnlyList<uint> RowGuids => [.. Rows.Select(GuidOf)];

    /// <summary>The remembered fellow (<c>m_iidSelectedFellow</c>; 0 for none).</summary>
    public uint SelectedFellow => _selectedFellow;

    /// <summary>The element of the not-in frame, the in frame, the name entry, Create or a button (by element id), or null.</summary>
    public UiElement? Element(uint id) => _tab.GetChildRecursive(id);

    /// <summary>The six buttons' states now (<see cref="UiStateIds"/>), by element id.</summary>
    public IReadOnlyDictionary<uint, uint> ButtonStates => _buttons.ToDictionary(static kv => kv.Key, static kv => kv.Value.State);

    /// <summary>The Open button's text now.</summary>
    public string OpenText => (_buttons.TryGetValue(OpenId, out var open) ? (open as UiTextElement)?.Text ?? FindText(open)?.Text : null) ?? string.Empty;

    /// <summary>True while the fellowship invitation's dialog is open.</summary>
    public bool RequestDialogOpen => _requestDialog != 0;

    /// <summary>The invitation's dialog id (0 for none).</summary>
    public uint RequestDialog => _requestDialog;

    /// <summary>The chat lines this tab wrote, oldest first.</summary>
    public IReadOnlyList<string> Lines => _lines;

    /// <summary>How many FellowshipUpdateRequests the tab sent (one per change of whether it shows).</summary>
    public int UpdateRequests { get; private set; }

    /// <summary>The value of the last FellowshipUpdateRequest the tab sent (false before any: the server's panel flag starts closed).</summary>
    public bool LastUpdateRequest => _requestShown;

    /// <summary>The four option boxes (IgnoreFellowshipRequests, AutoAccept, ShareXP, ShareLoot).</summary>
    public IReadOnlyList<UiOptionCheckbox> OptionBoxes => [.. _boxes.Select(static b => b.Box)];

    /// <summary>The fellow guid of row <paramref name="row"/> (0 for none).</summary>
    public static uint GuidOf(UiElement row) =>
        row.InqProperty(RowFellowProperty, out var property) && property is UiInstanceIdProperty id ? id.Value : 0u;

    /// <inheritdoc/>
    public void OnShown() => SyncUpdateRequest();

    /// <inheritdoc/>
    public void OnHidden() => SyncUpdateRequest();

    /// <inheritdoc/>
    /// <remarks><c>RecvNotice_SelectionChanged</c> (0x0048F4A0): a change of the world selection runs <see cref="UpdateSelection"/> while in a fellowship. Allocation-free when nothing changed.</remarks>
    public void Step(double now)
    {
        var selection = SelectionNow;
        if (selection == _lastSelection)
        {
            return;
        }

        _lastSelection = selection;
        if (_session.State.Fellowship is not null)
        {
            UpdateSelection();
        }
    }

    /// <summary>The world selection changed (tests; the shell's step calls it through <see cref="Step"/>).</summary>
    public void SelectionChanged()
    {
        _lastSelection = SelectionNow;
        if (_session.State.Fellowship is not null)
        {
            UpdateSelection();
        }
    }

    /// <summary><c>gmFellowshipUI::Update</c> (11.6096 0x0048F720): the frame by whether there is a fellowship; with one, the name and one row per fellow in member order, then the selection.</summary>
    public void Update()
    {
        var fellowship = _session.State.Fellowship;
        if (fellowship is null)
        {
            _notIn?.SetVisible(true);
            _in?.SetVisible(false);
            _shownOpen = null;
            RefreshCreate();
            return;
        }

        _shownOpen = null; // Fellowship::operator= copies the system's fellowship back in, its openness with it (6.1c's flipped word ends here)
        _notIn?.SetVisible(false);
        _in?.SetVisible(true);
        _nameText?.SetText(fellowship.Name);
        if (_list is { } list)
        {
            list.Flush();
            foreach (var member in fellowship.Members)
            {
                if (list.AddItemFromTemplateList(0) is not { } row)
                {
                    _manager.LogOnce("fellowship:row", LogSeverity.Error, "gmFellowshipUI: the fellows list's row template is missing; the fellows are not listed (TODO(social-layout))");
                    break;
                }

                row.SetProperty(new UiInstanceIdProperty(RowFellowProperty, member.Guid));
                if (row.GetChildRecursive(RowNameId) is UiTextElement name)
                {
                    name.SetText(Render("ID_Fellowship_FellowName", new UiStringVariables().SetText(NameVariable, member.Name)) ?? member.Name);
                }

                UpdateStats(row, fellowship, member);
                UpdateVitals(row, member);
            }
        }

        UpdateSelection();
    }

    /// <summary><c>UpdateFellowSelection</c> (0x0048F3D0): the world selection's row becomes the selected row and the remembered fellow; otherwise the remembered fellow's row; then the buttons.</summary>
    public void UpdateSelection()
    {
        if (_session.State.Fellowship is null || _list is not { } list)
        {
            return;
        }

        var selection = SelectionNow;
        if (RowOf(selection) is { } row)
        {
            list.SetSelectedItem(row, broadcast: false);
            _selectedFellow = selection;
            if (_retail)
            {
                return; // 6.1a: retail returns without UpdateButtons
            }

            UpdateButtons();
            return;
        }

        list.SetSelectedItem(RowOf(_selectedFellow), broadcast: false);
        UpdateButtons();
    }

    /// <summary><c>UpdateButtons</c> (0x0048E9A0), in a fellowship.</summary>
    public void UpdateButtons()
    {
        if (_session.State.Fellowship is not { } fellowship)
        {
            return;
        }

        var selection = SelectionNow;
        var buttons = FellowshipRules.Buttons(fellowship, Player, selection, IsPlayerObject(selection), _selectedFellow, _retail);
        Set(LeaderId, buttons.Leader);
        Set(QuitId, buttons.Quit);
        Set(OpenId, buttons.Open);
        Set(RecruitId, buttons.Recruit);
        Set(DismissId, buttons.Dismiss);
        Set(DisbandId, buttons.Disband);
        var open = _retail && _shownOpen is { } shown ? shown : fellowship.Open;
        if (_buttons.TryGetValue(OpenId, out var button) && Render(FellowshipRules.OpenButtonToken(open)) is { } word)
        {
            if (button is UiTextElement text)
            {
                text.SetText(word);
            }
            else
            {
                FindText(button)?.SetText(word);
            }
        }
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId is UiMessageIds.ListBoxSelection or UiMessageIds.ListBoxReselect && ReferenceEquals(message.Element, _list))
        {
            ListSelected();
            return UiListenResult.Handled;
        }

        if (message.MessageId is UiMessageIds.CharacterTyped or UiMessageIds.TextDeleted && ReferenceEquals(message.Element, _entry))
        {
            RefreshCreate();
            return UiListenResult.Default;
        }

        if (message.MessageId != UiMessageIds.ButtonClick)
        {
            return UiListenResult.Default;
        }

        if (message.Element is UiOptionCheckbox box)
        {
            foreach (var (b, playerOption) in _boxes)
            {
                if (ReferenceEquals(b, box))
                {
                    OptionBoxClicked(b, playerOption);
                    return UiListenResult.Handled;
                }
            }
        }

        switch (message.ElementId)
        {
            case CreateId:
                CreateFellowship();
                return UiListenResult.Handled;
            case LeaderId:
                AssignLeadership(_selectedFellow);
                return UiListenResult.Handled;
            case QuitId:
                Quit();
                return UiListenResult.Handled;
            case OpenId:
                ToggleOpen();
                return UiListenResult.Handled;
            case RecruitId:
                Recruit();
                return UiListenResult.Handled;
            case DismissId:
                Dismiss();
                return UiListenResult.Handled;
            case DisbandId:
                if (_session.State.Fellowship is not null)
                {
                    _session.Actions.QuitFellowship(true, ActionSource.Ui);
                }

                return UiListenResult.Handled;
            default:
                return UiListenResult.Default;
        }
    }

    /// <summary>
    /// <c>gmFellowshipUI::OnVisibilityChanged</c> (11.6096 0x0048E740) overrides <c>UIElement::OnVisibilityChanged</c>, so it runs whenever whether the tab shows changes, by a tab switch or by its page
    /// showing or hiding, and sends <c>Event_UpdateRequest</c> (GameAction 0x00A6) with the new value. The controller hears every visibility message under the page, and the page's show and hide, and
    /// sends only a change.
    /// </summary>
    private void SyncUpdateRequest()
    {
        var shown = _tab.IsShown;
        if (shown == _requestShown)
        {
            return;
        }

        _requestShown = shown;
        UpdateRequests++;
        _session.Actions.FellowshipUpdateRequest(shown, ActionSource.Ui);
    }

    /// <summary>Answers the open invitation (the dialog's Yes or No, for tests and the checks): closes the dialog with the answer.</summary>
    public bool AnswerRequest(bool accept)
    {
        if (_requestDialog == 0)
        {
            return false;
        }

        var context = _requestContext;
        var dialog = _requestDialog;
        _requestDialog = 0;
        _requestContext = 0;
        _requestWithdrawn = true; // the dialog's own callback below must not answer twice
        _manager.Dialogs.CloseDialog(dialog);
        Respond(context, accept);
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var s in _subscriptions)
        {
            s.Dispose();
        }

        if (_panels.Screen.Options is { } options)
        {
            options.Changed -= OnOptionChanged;
        }

        _tab.UnregisterForElementMessages(this);
        _page?.UnregisterForElementMessages(_visibility);
        if (_panels.Screen.RadarUi is { } radar && ReferenceEquals(radar.Relations, _radarRelations))
        {
            radar.Relations = _radarRelations!.Inner;
        }

        if (_panels.Screen.SelectionUi is { } selection && ReferenceEquals(selection.Relations, _selectionRelations))
        {
            selection.Relations = _selectionRelations!.Inner;
        }

        // ~gmFellowshipUI closes an open request dialog (no answer).
        if (_requestDialog != 0)
        {
            _requestWithdrawn = true;
            _manager.Dialogs.CloseDialog(_requestDialog);
            _requestDialog = 0;
        }
    }

    // ---------------------------------------------------------------- the notices

    private void OnFellowshipChanged(in FellowshipChanged change)
    {
        var current = _session.State.Fellowship;
        switch (change.Change)
        {
            case FellowshipChange.FullUpdate:
                _shownOpen = null;
                SetTalkFocus(true);
                Line(FellowshipRules.ChatLine(change, current, Player));
                Update();
                break;
            case FellowshipChange.LeaderChanged:
                break; // the FullUpdate before it rebuilt the tab
            case FellowshipChange.FellowAdded:
                Update();
                Line(FellowshipRules.ChatLine(change, current, Player));
                break;
            case FellowshipChange.FellowUpdated:
                SetTalkFocus(true); // Handle_Fellowship__UpdateFellow (11.6096 0x00569E60) enables it after every UpdateFellow, after the added and updated notices
                // FellowUpdated (11.4186 0x0048FCD0; RecvNotice_FellowUpdated 11.6096 0x004908F0): type 1 rebuilds, 2 refreshes that row's stats, 3 its vitals.
                if (current?.Find(change.Fellow) is { } fellow && RowOf(change.Fellow) is { } row && change.UpdateType is 2 or 3)
                {
                    if (change.UpdateType == 2)
                    {
                        UpdateStats(row, current, fellow);
                    }
                    else
                    {
                        UpdateVitals(row, fellow);
                    }
                }
                else if (change.UpdateType == 1 || RowOf(change.Fellow) is null)
                {
                    Update();
                }

                break;
            case FellowshipChange.Disbanded:
                _selectedFellow = 0;
                SetTalkFocus(false);
                Line(FellowshipRules.ChatLine(change, current, Player));
                Update();
                break;
            case FellowshipChange.Quit:
            case FellowshipChange.Dismissed:
                if (change.Fellow == Player || change.Change == FellowshipChange.Dismissed || _selectedFellow == change.Fellow)
                {
                    _selectedFellow = 0; // FellowDismissed clears it at once; FellowQuit clears it for the player or the remembered fellow
                }

                if (!change.WasFellow)
                {
                    // FellowQuit (11.4186 0x0048FAE0) returns at once for an id that is no fellow; FellowDismissed (0x0048FC50) has only cleared the remembered fellow. No line, no Update.
                    break;
                }

                if (change.Fellow == Player)
                {
                    SetTalkFocus(false);
                }

                Line(FellowshipRules.ChatLine(change, current, Player));
                Update();
                break;
            case FellowshipChange.Dropped:
                _selectedFellow = 0;
                Update();
                break;
        }
    }

    private void OnQualitiesChanged(in QualitiesChanged change)
    {
        if (change.Change is QualityChange.Options or QualityChange.Description)
        {
            RefreshBoxes();
        }
    }

    private void OnOptionChanged(PlayerOptionDef option) => RefreshBoxes();

    private void OnConfirmationRequested(in ConfirmationRequested request)
    {
        if (request.Type == InviteType)
        {
            MakeFellowRequestDialog(request.Context, request.Text);
        }
    }

    // RecvNotice_AbortConfirmationRequest (0x0048E710, type 4 only): the dialog closes and is forgotten; nothing is sent (ACE dropped the question: TODO(m5-6-abort-no-unverified)).
    private void OnConfirmationClosed(in ConfirmationClosed closed)
    {
        if (closed.Type != InviteType || closed.Context != _requestContext || _requestDialog == 0)
        {
            return;
        }

        var dialog = _requestDialog;
        _requestDialog = 0;
        _requestContext = 0;
        _requestWithdrawn = true;
        _manager.Dialogs.CloseDialog(dialog);
        _manager.Services.Log.Info("retailui", $"gmFellowshipUI: the fellowship invitation (context {closed.Context}) closed ({closed.Reason}); its dialog closes with no answer");
    }

    // MakeFellowRequestDialog (0x00490900): a request already open drops the new one; else a confirmation dialog, not modal, with ID_Fellowship_FellowshipRequest {PLAYER = the server's text}.
    private void MakeFellowRequestDialog(uint context, string inviter)
    {
        if (_requestDialog != 0)
        {
            _manager.Services.Log.Warn("retailui", $"gmFellowshipUI::MakeFellowRequestDialog: a fellowship invitation is already open; the new one (context {context}) is dropped (ACE holds one question per type)");
            return;
        }

        var text = Render("ID_Fellowship_FellowshipRequest", new UiStringVariables().SetText(PlayerVariable, inviter)) ?? inviter;
        var data = UiDialogData.Of(UiDialogType.Confirmation, UiStringRef.FromLiteral(text));
        _requestContext = context;
        _requestWithdrawn = false;
        _requestDialog = _manager.Dialogs.MakeCallbackDialog(data, OnRequestClosed);
    }

    // RecvNotice_CloseDialog (0x0048F5A0): the remembered dialog's close answers (4, context, yes) through CM_Character::Event_ConfirmationResponse (0x006A2030). The answer property 0x92 reads false
    // unless Yes set it, so a close by any other path (Escape included) is a No.
    private void OnRequestClosed(UiDialogData answer)
    {
        if (_requestWithdrawn)
        {
            _requestWithdrawn = false;
            return;
        }

        var context = _requestContext;
        _requestDialog = 0;
        _requestContext = 0;
        if (answer.ConfirmationResponse is not { } accepted)
        {
            _manager.Services.Log.Info("retailui", $"gmFellowshipUI: the fellowship invitation's dialog (context {context}) closed with no button: answered No, as retail's unset answer property reads");
            accepted = false;
        }

        Respond(context, accepted);
    }

    private void Respond(uint context, bool accepted)
    {
        var handle = _session.Actions.RespondToConfirmation(InviteType, context, accepted, ActionSource.Ui);
        _manager.Services.Log.Info("retailui", $"gmFellowshipUI: the fellowship invitation (context {context}) was answered {(accepted ? "Yes" : "No")} (action {handle.Id})");
    }

    // ---------------------------------------------------------------- the clicks

    private void ListSelected()
    {
        // ListenToElementMessage (0x004904A0), messages 4 and 0x43: the row's fellow becomes the world selection (and the target of a target mode), the remembered fellow, then the buttons.
        var guid = _list?.SelectedItem is { } row ? GuidOf(row) : 0u;
        if (guid != 0)
        {
            _panels.Screen.SelectionUi?.SelectRequester?.Invoke(guid);
            if (_manager.TargetMode.Active)
            {
                _manager.TargetMode.Execute(guid);
            }
        }

        _selectedFellow = guid;
        UpdateButtons();
    }

    private void CreateFellowship()
    {
        // CreateFellowship (0x0048FA10): the entry formatted as a character name, written back, and sent with the player's ShareXP option.
        if (_entry is null)
        {
            return;
        }

        var name = CharGenNames.Format(_entry.Text);
        _entry.SetText(name);
        if (name.Length == 0 && !_retail)
        {
            // 6.1f: retail sends the empty name and ACE's Player.FellowshipCreate makes a fellowship with no name; the default sends nothing.
            _manager.Services.Log.Info("retailui", "gmFellowshipUI: the fellowship name formats to nothing; Create sends nothing (glitch 6.1f's fix; --retail-fellowship-tab sends it)");
            RefreshCreate();
            return;
        }

        var shareXp = OptionOf("FellowshipShareXP") is { } def && _panels.Screen.Options is { } options ? options.Get(def) : WordBit("FellowshipShareXP");
        _session.Actions.CreateFellowship(name, shareXp, ActionSource.Ui);
    }

    private void AssignLeadership(uint fellow)
    {
        if (_session.State.Fellowship is not { } fellowship)
        {
            return;
        }

        Click(FellowshipRules.Leader(fellowship, Player, fellow), target => _session.Actions.AssignFellowshipLeader(target, ActionSource.Ui));
    }

    private void Quit()
    {
        // Quit 0x1000027C: a leader first hands the leadership to the first non-leader (if any), then quits.
        if (_session.State.Fellowship is not { } fellowship)
        {
            return;
        }

        if (fellowship.Leader == Player && fellowship.FirstNonLeader is var next and not 0)
        {
            AssignLeadership(next);
        }

        _session.Actions.QuitFellowship(false, ActionSource.Ui);
    }

    private void ToggleOpen()
    {
        if (_session.State.Fellowship is not { } fellowship)
        {
            return;
        }

        var shown = _retail && _shownOpen is { } s ? s : fellowship.Open;
        var wanted = !shown;
        _session.Actions.SetFellowshipOpenness(wanted, ActionSource.Ui);
        if (_retail)
        {
            _shownOpen = wanted; // 6.1c: retail flips its own copy before the server answers
            UpdateButtons();
        }
    }

    private void Recruit()
    {
        if (_session.State.Fellowship is not { } fellowship)
        {
            return;
        }

        var selection = SelectionNow;
        Click(FellowshipRules.Recruit(fellowship, Player, selection, IsPlayerObject(selection)), target => _session.Actions.RecruitFellow(target, ActionSource.Ui));
    }

    private void Dismiss()
    {
        if (_session.State.Fellowship is not { } fellowship)
        {
            return;
        }

        Click(FellowshipRules.Dismiss(fellowship, Player, _selectedFellow), target => _session.Actions.DismissFellow(target, ActionSource.Ui));
    }

    private void Click(in FellowshipClick click, Func<uint, ActionHandle> send)
    {
        if (click.Send)
        {
            send(click.Target);
        }
        else if (click.ErrorLiteral is { } literal)
        {
            Notice(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromLiteral(literal));
        }
        else if (click.ErrorToken is { } token)
        {
            var strings = _manager.Services.Strings;
            Notice(UiNoticeRouter.SpewBoxTextType, strings is not null && strings.TryReference(FellowshipRules.StringTableEnum, token, out var reference) ? reference : UiStringRef.FromLiteral(token));
        }
    }

    // ---------------------------------------------------------------- the option boxes

    private void PostInitBoxes()
    {
        var strings = _manager.Services.Strings;
        foreach (var (elementId, name, playerOption) in FellowshipRules.OptionBoxes)
        {
            if (_tab.GetChildRecursive(elementId) is not UiOptionCheckbox box)
            {
                _manager.LogOnce("fellowship:box:" + name, LogSeverity.Error, $"gmFellowshipUI: the {name} check box 0x{elementId:X8} is missing or not a UIOption_Checkbox; it is not shown (TODO(social-layout))");
                continue;
            }

            box.Option = OptionOf(name);
            if (box.Option is { } def && strings is not null)
            {
                if (strings.TryReference(GameOptionsPanel.OptionTableEnum, def.LabelToken, out var label))
                {
                    box.SetStringInfo(label);
                }

                if (strings.TryReference(GameOptionsPanel.OptionTableEnum, def.HelpToken, out var help))
                {
                    box.SetTooltip(help);
                }
            }

            _boxes.Add((box, playerOption));
        }

        RefreshBoxes();
    }

    private void RefreshBoxes()
    {
        foreach (var (box, _) in _boxes)
        {
            if (box.Option is { } def)
            {
                var on = _panels.Screen.Options is { } options ? options.Get(def) : WordBit(def.Name);
                box.Saved = on;
                box.Current = on;
            }
        }
    }

    // UIOption_Checkbox::ListenToElementMessage (0x00486D60) applies a box outside the options page at once; CPlayerModule::OnChanged sends the exclusion first.
    private void OptionBoxClicked(UiOptionCheckbox box, uint playerOption)
    {
        if (!box.TogglesItself)
        {
            box.Current = !box.Current;
        }

        var wanted = box.Current;
        var options = _panels.Screen.Options;
        if (options is null || box.Option is null)
        {
            _manager.LogOnce("fellowship:no-options", LogSeverity.Warning, "gmFellowshipUI: the shell has no character options; the box is put back");
            box.Current = box.Saved;
            return;
        }

        foreach (var (option, value) in FellowshipRules.OptionSends(playerOption, wanted, CurrentOf))
        {
            var def = option == playerOption ? box.Option : DefOf(option);
            if (def is null || !options.TrySet(def, value))
            {
                box.Current = box.Saved; // a refused send puts the box back (the combat window's rule)
                RefreshBoxes();
                return;
            }
        }

        RefreshBoxes();
    }

    private bool CurrentOf(uint playerOption) => DefOf(playerOption) is { } def && (_panels.Screen.Options?.Get(def) ?? WordBit(def.Name));

    private static PlayerOptionDef? DefOf(uint playerOption)
    {
        foreach (var (_, name, number) in FellowshipRules.OptionBoxes)
        {
            if (number == playerOption)
            {
                return OptionOf(name);
            }
        }

        return null;
    }

    private static PlayerOptionDef? OptionOf(string name)
    {
        foreach (var def in PlayerOptionTable.All)
        {
            if (def.Name == name)
            {
                return def;
            }
        }

        return null;
    }

    private bool WordBit(string name)
    {
        var q = _session.State.Self.Qualities;
        return OptionOf(name) is { } def && ((def.Word == 1 ? q.CharacterOptions1 : q.CharacterOptions2) & def.Mask) != 0;
    }

    // ---------------------------------------------------------------- helpers

    private uint Player => _session.State.Self.Guid;

    private uint SelectionNow => _panels.Screen.SelectionUi is { } s ? s.SelectedProvider?.Invoke() ?? s.Selected : 0; // the world selection (ACCWeenieObject::selectedID): the play mode's, else what the display shows

    private bool IsPlayerObject(uint guid) =>
        guid != 0 && (guid == Player || (_session.State.Objects.TryGet(guid, out var o) && (o.DescriptionFlags & WorldObjectTable.PlayerFlag) != 0));

    private void RefreshCreate()
    {
        // Typed or deleted (0x12, 0x44): Create ghosted for an empty entry.
        _create?.SetState(string.IsNullOrEmpty(_entry?.Text) ? UiStateIds.Ghosted : UiStateIds.Normal);
    }

    private void UpdateStats(UiElement row, FellowshipState fellowship, FellowEntry fellow)
    {
        if (row.GetChildRecursive(RowStatsId) is not UiTextElement stats)
        {
            return;
        }

        var levelXp = _session.XpTable?.CharacterLevelXpList;
        if (levelXp is null && fellowship.ShareXp && !fellowship.EvenSplit)
        {
            _manager.LogOnce("fellowship:xp-table", LogSeverity.Warning, "gmFellowshipUI: no XpTable, so a proportional share shows 0 (TODO(fellowship-xp-table))");
        }

        var percent = FellowshipRules.XpPercent(fellowship, fellow, levelXp, _retail);
        var language = _manager.Services.Strings?.Language;
        var text = language is null ? null : Render("ID_Fellowship_FellowStats", new UiStringVariables().SetInteger(LevelVariable, fellow.Level, language).SetInteger(ExperienceVariable, percent, language));
        stats.SetText(text ?? $"{fellow.Level}/{percent}%");
    }

    private void UpdateVitals(UiElement row, FellowEntry fellow)
    {
        var language = _manager.Services.Strings?.Language;
        (uint Cur, uint Max)[] values = [(fellow.CurHealth, fellow.MaxHealth), (fellow.CurStamina, fellow.MaxStamina), (fellow.CurMana, fellow.MaxMana)];
        for (var i = 0; i < Vitals.Length; i++)
        {
            var (meterId, textId, token) = Vitals[i];
            var (cur, max) = values[i];
            row.GetChildRecursive(meterId)?.SetFloatProperty(UiPropertyIds.MeterPosition, max == 0 ? 0f : Math.Clamp(cur / (float)max, 0f, 1f)); // a maximum of 0 cannot come from ACE: guarded
            if (row.GetChildRecursive(textId) is UiTextElement text)
            {
                var line = language is null ? null : Render(token, new UiStringVariables().SetInteger(CurVariable, cur, language).SetInteger(MaxVariable, max, language));
                text.SetText(line ?? $"{cur}/{max}");
            }
        }
    }

    /// <summary>The meter fill of a row's vital (0 health, 1 stamina, 2 mana), for tests.</summary>
    public static float MeterFill(UiElement row, int vital) =>
        row.GetChildRecursive(Vitals[vital].Meter) is { } meter && meter.InqProperty(UiPropertyIds.MeterPosition, out var p) && p is UiFloatProperty f ? f.Value : -1f;

    /// <summary>The text of a row's part (<paramref name="elementId"/>: 0x10000283 name, 0x10000284 stats, 0x10000286/88/8A the vitals), for tests.</summary>
    public static string RowText(UiElement row, uint elementId) => (row.GetChildRecursive(elementId) as UiTextElement)?.Text ?? string.Empty;

    private UiElement? RowOf(uint guid)
    {
        if (guid == 0 || _list is null)
        {
            return null;
        }

        foreach (var row in _list.Items)
        {
            if (GuidOf(row) == guid)
            {
                return row;
            }
        }

        return null;
    }

    private void Set(uint id, SocialButtonState state)
    {
        if (state != SocialButtonState.Unchanged && _buttons.TryGetValue(id, out var button))
        {
            button.SetState(state == SocialButtonState.Normal ? UiStateIds.Normal : UiStateIds.Ghosted);
        }
    }

    private static UiTextElement? FindText(UiElement element)
    {
        foreach (var child in element.Children)
        {
            if (child is UiTextElement text)
            {
                return text;
            }
        }

        return null;
    }

    private string? Render(string token, UiStringVariables? variables = null)
    {
        var strings = _manager.Services.Strings;
        if (strings is null || !strings.TryReference(FellowshipRules.StringTableEnum, token, out var reference))
        {
            _manager.LogOnce("fellowship:string:" + token, LogSeverity.Warning, $"gmFellowshipUI: the string {token} is not in the string tables; a plain text stands in (TODO(social-strings))");
            return null;
        }

        return strings.TryGetString(reference, variables, out var text) ? text : null;
    }

    private void Line(string? text)
    {
        if (text is null)
        {
            return;
        }

        _lines.Add(text);
        Notice(0, UiStringRef.FromLiteral(text)); // ClientSystem::AddTextToScroll(text, 0)
    }

    private void Notice(int type, in UiStringRef text)
    {
        if (_context.Notices is { } notices)
        {
            notices.DisplayStringInfo(type, text);
        }
        else
        {
            _manager.LogOnce("fellowship:no-notices", LogSeverity.Warning, "gmFellowshipUI: the shell has no notice router; the chat lines are logged only");
            _manager.Services.Log.Info("retailui", "gmFellowshipUI: " + text);
        }
    }

    private sealed class VisibilityListener(GameFellowshipTab owner) : IUiElementListener
    {
        public UiListenResult ListenToElementMessage(in UiElementMessage message)
        {
            if (message.MessageId == UiMessageIds.VisibilityChanged)
            {
                owner.SyncUpdateRequest();
            }

            return UiListenResult.Default;
        }
    }

    // ClientFellowshipSystem calls gmCCommunicationSystem::SetTalkFocusEnabled(3, enabled) (11.6096 0x00589EB0) at every FullUpdate and UpdateFellow, and off at a disband, a quit or a dismissal.
    private void SetTalkFocus(bool enabled)
    {
        TalkFocusNow = enabled;
        if (TalkFocusEnabled is null)
        {
            _manager.LogOnce(
                "fellowship:talk-focus",
                LogSeverity.Warning,
                "gmFellowshipUI: the fellowship talk-focus enable is computed but no chat menu hears it (TODO(fellowship-talk-focus): a shell with no main chat)");
            return;
        }

        TalkFocusEnabled(enabled);
    }
}

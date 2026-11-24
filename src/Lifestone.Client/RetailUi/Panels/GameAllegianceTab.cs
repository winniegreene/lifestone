using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// Retail-gap S07: the social page's allegiance tab (panel 12; <c>gmAllegianceUI</c>, class 0x1000002C, tab page 0x10000291, header 0x1000028C; 11.6096 0x00490B90 to 0x004933F0; docs/retail-ui.md
/// section 23.18.1): the allegiance's name, the player's followers and rank, the monarch and the patron with their online states and the pass-up, the vassals, the Swear, Break and Kick buttons with their
/// confirmations, the accept dialog for someone swearing to the player, and the "Ignore allegiance requests" box.
/// </summary>
/// <remarks>
/// <para><b>Built</b> (<c>PostInit</c> 0x00491170): the elements of the layout, the box as an option box applied at once, and a request for the profile (<c>Event_UpdateRequest(1)</c> with the busy count up).
/// It asks again when shown, when the player's description arrives (<c>RecvNotice_PlayerDescReceived</c> 0x00491020) and when the player's Patron (25) or Monarch (26) changes
/// (<c>OnQualityChanged</c> 0x00491090), and sends <c>Event_UpdateRequest(0)</c> when hidden (<c>OnVisibilityChanged</c> 0x00491520).</para>
/// <para><b>Updates</b> (<c>Update</c> 0x00492950) on every 0x0020 (and on a 0x0003 while waiting): the busy wait ends, then the texts, blocks, rows and buttons are drawn from <see cref="AllegianceRules"/>.
/// The enchantment notice re-runs the player's lines alone (<c>RecvNotice_EnchantmentsChanged</c> 0x00492330).</para>
/// <para><b>Lifestone's guard.</b> Retail holds the busy count until an answer comes; the session's request can end with no answer (a refused send, a timeout, a 0x0020 the codec refused, a replay), so the wait
/// also ends when the newest request's handle ends without one (logged). Not a retail glitch fix: ACE always answers.</para>
/// <para><b>Glitches</b> (<see cref="UiRetailGlitches.AllegianceTab"/>, <c>--retail-allegiance-tab</c>): G1 an absent rank property reads as a buff; G2 a login notice leaves the marks stale; G3 the accept dialog
/// closed by the server's 0x0276 answers No (the Action API refuses that reply; nothing reaches the wire).</para>
/// <para><b>Talk focus.</b> The talk-focus enables (<c>SetTalkFocusEnabled</c> 0x00589EB0) are computed and raised as <see cref="TalkFocusEnabled"/>, which the seam (<c>GamePanels.S07.cs</c>) gives to the
/// main chat's <see cref="Chat.GameChat.FocusRules"/>.</para>
/// <para><b>The buffed rank</b> is the AllegianceRank int with the player's enchantments applied (<see cref="Session.Contracts.PlayerQualities.TryGetEnchantedInt(uint, out int)"/>).</para>
/// </remarks>
public sealed class GameAllegianceTab : IGamePanel, IUiElementListener, IUiGlobalListener, IDisposable
{
    /// <summary>The class id of <c>gmAllegianceUI</c>.</summary>
    public const uint ClassId = 0x1000002C;

    /// <summary>The social page's panel id.</summary>
    public const uint Page = 12;

    /// <summary>The allegiance tab page.</summary>
    public const uint TabPageId = 0x10000291;

    /// <summary>The allegiance tab's header button.</summary>
    public const uint TabHeaderId = 0x1000028C;

    /// <summary>The "Ignore allegiance requests" box (UIOption_Checkbox).</summary>
    public const uint IgnoreBoxId = 0x10000262;

    /// <summary>The allegiance name text.</summary>
    public const uint AllegianceNameId = 0x10000251;

    /// <summary>The player's followers text.</summary>
    public const uint PlayerFollowersId = 0x10000252;

    /// <summary>The player's rank text.</summary>
    public const uint PlayerRankId = 0x10000253;

    /// <summary>The monarch field.</summary>
    public const uint MonarchFieldId = 0x10000255;

    /// <summary>The monarch label text.</summary>
    public const uint MonarchLabelId = 0x10000256;

    /// <summary>The monarch name text.</summary>
    public const uint MonarchNameId = 0x10000257;

    /// <summary>The monarch followers text.</summary>
    public const uint MonarchFollowersId = 0x10000258;

    /// <summary>The pass-up sub-field (one copy inside each field).</summary>
    public const uint PassUpFieldId = 0x10000490;

    /// <summary>The pass-up value text (one copy inside each field).</summary>
    public const uint PassUpTextId = 0x10000492;

    /// <summary>The patron field.</summary>
    public const uint PatronFieldId = 0x1000025A;

    /// <summary>The patron name text.</summary>
    public const uint PatronNameId = 0x1000025C;

    /// <summary>The vassal list box.</summary>
    public const uint VassalListId = 0x10000260;

    /// <summary>The Swear button.</summary>
    public const uint SwearButtonId = 0x10000263;

    /// <summary>The Break button.</summary>
    public const uint BreakButtonId = 0x10000264;

    /// <summary>The Kick button.</summary>
    public const uint KickButtonId = 0x10000265;

    /// <summary>The vassal row's name text.</summary>
    public const uint RowNameId = 0x10000268;

    /// <summary>The vassal row's pass-up text.</summary>
    public const uint RowPassUpId = 0x10000269;

    /// <summary>The vassal row's offline mark.</summary>
    public const uint RowOfflineId = 0x100004AA;

    /// <summary>The row attribute that holds the vassal's guid (InstanceID 0x10000001).</summary>
    public const uint RowInstanceIdProperty = 0x10000001;

    /// <summary>The key action that clears the vassal selection (0x27: Escape, ActionMap 0x26000000; <c>ListenToGlobalMessage</c> 0x00490B90).</summary>
    public const int ClearSelectionAction = 0x27;

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly UiElement _tab;
    private readonly GameOptions? _options;
    private readonly GameSelection? _selection;
    private readonly ServerConfirmation? _confirmations;
    private readonly UiOptionCheckbox? _ignoreBox;
    private readonly PlayerOptionDef? _ignoreOption;
    private readonly UiTextElement? _name, _followers, _rank, _monarchLabel, _monarchName, _monarchFollowers, _monarchPassUp, _patronName, _patronPassUp;
    private readonly UiElement? _monarchField, _monarchPassUpField, _patronField;
    private readonly UiListBox? _vassals;
    private readonly UiButton? _swear, _break, _kick;
    private readonly List<IDisposable> _subscriptions = [];
    private readonly List<AllegianceVassalRow> _rows = [];
    private AllegianceProfile? _shown;
    private ActionHandle? _request;
    private bool _awaiting;
    private bool _visible;
    private bool _disposed;
    private uint _lastSelected;
    private uint _selectedVassal;
    private uint _possibleNewPatron;
    private uint _possibleKickedVassal;
    private uint _swearDialog, _breakDialog, _kickDialog, _acceptDialog;
    private uint _acceptContext;
    private bool _talkLogged;

    private GameAllegianceTab(UiElementManager manager, IGameSessionView session, UiElement tab, GameOptions? options, GameSelection? selection, ServerConfirmation? confirmations)
    {
        _manager = manager;
        _session = session;
        _tab = tab;
        _options = options;
        _selection = selection;
        _confirmations = confirmations;
        var missing = new List<string>();
        T Find<T>(UiElement? root, uint id)
            where T : UiElement
        {
            if (root?.GetChildRecursive(id) is T found)
            {
                return found;
            }

            missing.Add($"0x{id:X8}");
            return null!;
        }

        _ignoreBox = Find<UiOptionCheckbox>(tab, IgnoreBoxId);
        _name = Find<UiTextElement>(tab, AllegianceNameId);
        _followers = Find<UiTextElement>(tab, PlayerFollowersId);
        _rank = Find<UiTextElement>(tab, PlayerRankId);
        _monarchField = Find<UiElement>(tab, MonarchFieldId);
        _monarchLabel = Find<UiTextElement>(tab, MonarchLabelId);
        _monarchName = Find<UiTextElement>(tab, MonarchNameId);
        _monarchFollowers = Find<UiTextElement>(tab, MonarchFollowersId);
        // The pass-up ids are in both fields: retail looks each up inside its field (GetChildRecursive(m_pMonarchField, ...), GetChildRecursive(m_pPatronField, ...)).
        _monarchPassUpField = Find<UiElement>(_monarchField, PassUpFieldId);
        _monarchPassUp = Find<UiTextElement>(_monarchPassUpField, PassUpTextId);
        _patronField = Find<UiElement>(tab, PatronFieldId);
        _patronName = Find<UiTextElement>(tab, PatronNameId);
        _patronPassUp = Find<UiTextElement>(_patronField, PassUpTextId);
        _vassals = Find<UiListBox>(tab, VassalListId);
        _swear = Find<UiButton>(tab, SwearButtonId);
        _break = Find<UiButton>(tab, BreakButtonId);
        _kick = Find<UiButton>(tab, KickButtonId);
        if (missing.Count > 0)
        {
            manager.Services.Log.Error(UiElementManager.Category, $"gmAllegianceUI: the allegiance tab lacks {string.Join(", ", missing)} (or they are not of retail's class); those parts do nothing (TODO(social-layout))");
        }

        // The box: UIOption_Checkbox with SetPlayerOption(IgnoreAllegianceRequests), its label and tooltip from table enum 0x10000003, applied at once (no options page owns it).
        _ignoreOption = PlayerOptionTable.All.FirstOrDefault(static o => o.Name == "IgnoreAllegianceRequests");
        if (_ignoreBox is { } box && _ignoreOption is { } option)
        {
            box.Option = option;
            var strings = manager.Services.Strings;
            if (strings is not null && strings.TryReference(GameOptionsPanel.OptionTableEnum, option.LabelToken, out var label))
            {
                box.SetStringInfo(label);
            }

            if (strings is not null && strings.TryReference(GameOptionsPanel.OptionTableEnum, option.HelpToken, out var help))
            {
                box.SetTooltip(help);
            }

            var value = options?.Get(option) ?? false;
            box.Saved = value;
            box.Current = value;
            box.RegisterForElementMessages(this);
            if (options is not null)
            {
                options.Changed += OnOptionChanged;
            }
        }

        foreach (var element in new UiElement?[] { _swear, _break, _kick, _vassals })
        {
            element?.RegisterForElementMessages(this);
        }

        tab.RegisterForElementMessages(this);
        manager.RegisterForGlobalMessage(this, UiGlobalMessageIds.ActionStart);
        _subscriptions.Add(session.Events.Subscribe<AllegianceChanged>(OnAllegianceChanged));
        _subscriptions.Add(session.Events.Subscribe<AllegianceUpdateAborted>(OnAborted));
        _subscriptions.Add(session.Events.Subscribe<AllegianceLoginNoticed>(OnLoginNoticed));
        _subscriptions.Add(session.Events.Subscribe<QualitiesChanged>(OnQualitiesChanged));
        _subscriptions.Add(session.Events.Subscribe<ConfirmationRequested>(OnConfirmationRequested));
        _subscriptions.Add(session.Events.Subscribe<ConfirmationClosed>(OnConfirmationClosed));
        _subscriptions.Add(session.Events.Subscribe<SelfTravelChanged>(OnTravelChanged));

        // Type 1 is this window's (ClientUISystem::Handle_Character__ConfirmationRequest, 0x00564E40); an open one is shown here.
        if (confirmations is not null)
        {
            foreach (var (context, text) in confirmations.ClaimType(1, "gmAllegianceUI"))
            {
                MakeAcceptSwearConfirmationDialog(context, text);
            }
        }
        else
        {
            foreach (var open in session.State.PendingConfirmations.Where(static p => p.Type == 1).ToList())
            {
                MakeAcceptSwearConfirmationDialog(open.Context, open.Text);
            }
        }

        _visible = tab.IsShown;
        Await();

        // PostInit (0x00491170) raises the busy count, asks and draws nothing; a profile the session already holds is drawn here, and the wait still holds for the answer.
        if (session.State.Allegiance is not null)
        {
            Draw();
        }
        else
        {
            DrawButtons();
        }
    }

    /// <summary>Makes the controller for the social page's allegiance tab (the factory <c>GamePanels.S07.cs</c> queues); null, with the reason logged, when the page or the tab is missing.</summary>
    public static GameAllegianceTab? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(Page) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmAllegianceUI: the social page (panel {Page}) is missing from the layout; the allegiance tab is not built (TODO(g4-panel-page))");
            return null;
        }

        if (root.GetChildRecursive(TabPageId) is not { } tab || tab.ClassId != ClassId)
        {
            log.Error(UiElementManager.Category, $"gmAllegianceUI: the allegiance tab 0x{TabPageId:X8} of class 0x{ClassId:X8} is missing from the social page; it is not built (TODO(social-layout))");
            return null;
        }

        return new GameAllegianceTab(panels.Context.Manager, panels.Context.Session, tab, panels.Screen.Options, panels.Screen.SelectionUi, panels.Screen.Confirmations);
    }

    /// <inheritdoc/>
    public uint PanelId => Page;

    /// <summary>Raised when one of the three talk-focus enables changes (Patron 4, Monarch 5, Vassals 6); the seam gives it to the main chat's talk-focus rows.</summary>
    public event Action<TalkFocus, bool>? TalkFocusEnabled;

    /// <summary>The tab page.</summary>
    public UiElement Tab => _tab;

    /// <summary>How many times <see cref="Update"/> ran.</summary>
    public int Updates { get; private set; }

    /// <summary>True while the busy wait for an update is up.</summary>
    public bool Awaiting => _awaiting;

    /// <summary>How many update requests the tab sent, and the last one's word.</summary>
    public (int Count, bool LastOn) Requests { get; private set; }

    /// <summary>The profile drawn now (the session's, with login notices applied when the fix is on).</summary>
    public AllegianceProfile? Profile => _shown;

    /// <summary>The allegiance name text now.</summary>
    public string AllegianceNameText => _name?.Text ?? string.Empty;

    /// <summary>The player's followers text now.</summary>
    public string PlayerFollowersText => _followers?.Text ?? string.Empty;

    /// <summary>The player's rank text now.</summary>
    public string PlayerRankText => _rank?.Text ?? string.Empty;

    /// <summary>The rank text's state now.</summary>
    public uint PlayerRankState => _rank?.State ?? 0;

    /// <summary>True when the monarch field shows.</summary>
    public bool MonarchShown => _monarchField?.Visible ?? false;

    /// <summary>The monarch field's state.</summary>
    public uint MonarchState => _monarchField?.State ?? 0;

    /// <summary>The monarch label text now.</summary>
    public string MonarchLabelText => _monarchLabel?.Text ?? string.Empty;

    /// <summary>The monarch name text now.</summary>
    public string MonarchNameText => _monarchName?.Text ?? string.Empty;

    /// <summary>The monarch followers text now.</summary>
    public string MonarchFollowersText => _monarchFollowers?.Text ?? string.Empty;

    /// <summary>True when the monarch field's pass-up sub-field shows.</summary>
    public bool PassUpShown => _monarchPassUpField?.Visible ?? false;

    /// <summary>The monarch field's pass-up text.</summary>
    public string MonarchPassUpText => _monarchPassUp?.Text ?? string.Empty;

    /// <summary>True when the patron field shows.</summary>
    public bool PatronShown => _patronField?.Visible ?? false;

    /// <summary>The patron field's state.</summary>
    public uint PatronState => _patronField?.State ?? 0;

    /// <summary>The patron name text now.</summary>
    public string PatronNameText => _patronName?.Text ?? string.Empty;

    /// <summary>The patron field's pass-up text.</summary>
    public string PatronPassUpText => _patronPassUp?.Text ?? string.Empty;

    /// <summary>The rows drawn now.</summary>
    public IReadOnlyList<AllegianceVassalRow> VassalRows => _rows;

    /// <summary>The list's row elements now.</summary>
    public IReadOnlyList<UiElement> RowElements => _vassals?.Items ?? [];

    /// <summary>The selected vassal (0 for none).</summary>
    public uint SelectedVassal => _selectedVassal;

    /// <summary>The Swear button's state.</summary>
    public uint SwearState => _swear?.State ?? 0;

    /// <summary>The Break button's state.</summary>
    public uint BreakState => _break?.State ?? 0;

    /// <summary>The Kick button's state.</summary>
    public uint KickState => _kick?.State ?? 0;

    /// <summary>The Swear, Break and Kick buttons (null when the layout lacks one).</summary>
    public (UiButton? Swear, UiButton? Break, UiButton? Kick) Buttons => (_swear, _break, _kick);

    /// <summary>The vassal list box.</summary>
    public UiListBox? VassalList => _vassals;

    /// <summary>The "Ignore allegiance requests" box.</summary>
    public UiOptionCheckbox? IgnoreBox => _ignoreBox;

    /// <summary>The open dialogs: swear, break, kick and accept (0 for none).</summary>
    public (uint Swear, uint Break, uint Kick, uint Accept) OpenDialogs => (_swearDialog, _breakDialog, _kickDialog, _acceptDialog);

    /// <summary>The accept dialog's server context (0 for none).</summary>
    public uint AcceptContext => _acceptContext;

    /// <summary>The last No the retail glitch G3 made for a question the server closed (null when none).</summary>
    public ActionHandle? RetailNo { get; private set; }

    /// <summary>The talk-focus enables after the last update.</summary>
    public (bool Patron, bool Monarch, bool Vassals) TalkFocusNow { get; private set; }

    /// <inheritdoc/>
    public void OnShown() => VisibilityChanged(_tab.IsShown);

    /// <inheritdoc/>
    public void OnHidden() => VisibilityChanged(false);

    /// <inheritdoc/>
    /// <remarks>While the page shows: the selection is compared with the last (retail's SelectionChanged notice re-runs <c>UpdateSwearButton</c>), and the tab's own visibility (a tab switch).</remarks>
    public void Step(double now)
    {
        VisibilityChanged(_tab.IsShown);
        var selected = _selection?.Selected ?? 0;
        if (selected != _lastSelected)
        {
            _lastSelected = selected;
            UpdateSwearButton();
        }
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.VisibilityChanged && ReferenceEquals(message.Element, _tab))
        {
            VisibilityChanged(message.Param1 != 0 && _tab.IsShown);
            return UiListenResult.Default;
        }

        if (message.MessageId == UiMessageIds.ListBoxSelection && ReferenceEquals(message.Element, _vassals))
        {
            var item = _vassals!.SelectedItem;
            _selectedVassal = item is not null && item.InqProperty(RowInstanceIdProperty, out var p) && p is UiInstanceIdProperty iid ? iid.Value : 0;
            UpdateKickButton();
            return UiListenResult.Handled;
        }

        if (message.MessageId != UiMessageIds.ButtonClick)
        {
            return UiListenResult.Default;
        }

        if (ReferenceEquals(message.Element, _ignoreBox) && _ignoreBox is { } box && _ignoreOption is { } option)
        {
            // UIOption_Checkbox::ListenToElementMessage (11.6096 0x00486D60): the highlight is the value; Apply (0x00487020) sets it at once when no options page owns the box.
            if (!box.TogglesItself)
            {
                box.Current = !box.Current;
            }

            if (_options is { } options && options.TrySet(option, box.Current))
            {
                box.Saved = box.Current;
            }

            return UiListenResult.Handled;
        }

        if (ReferenceEquals(message.Element, _swear))
        {
            MakeSwearConfirmationDialog();
            return UiListenResult.Handled;
        }

        if (ReferenceEquals(message.Element, _break))
        {
            MakeBreakConfirmationDialog();
            return UiListenResult.Handled;
        }

        if (ReferenceEquals(message.Element, _kick))
        {
            MakeKickConfirmationDialog();
            return UiListenResult.Handled;
        }

        return UiListenResult.Default;
    }

    /// <inheritdoc/>
    /// <remarks><c>ListenToGlobalMessage</c> (11.6096 0x00490B90): ActionStart of key action 0x27 (Escape) clears the vassal selection, which ghosts Kick.</remarks>
    public void ListenToGlobalMessage(uint messageId, int data)
    {
        if (messageId == UiGlobalMessageIds.ActionStart && data == ClearSelectionAction && _vassals is { } list)
        {
            list.SetSelectedItem(null, true);
            _selectedVassal = 0;
            UpdateKickButton();
        }
    }

    /// <summary>
    /// <c>gmAllegianceUI::Update</c> (11.6096 0x00492950): the wait ends; then the player's lines, the monarch, the patron, the vassals, Swear, Break and Kick from <see cref="AllegianceRules"/>.
    /// Runs on every 0x0020 whether or not the tab shows; tests call it.
    /// </summary>
    public void Update()
    {
        EndWait();
        Updates++;
        Draw();
    }

    // Update's drawing half, which leaves the busy wait alone.
    private void Draw()
    {
        _shown = _session.State.Allegiance;
        UpdatePlayerData();
        UpdateMonarchData();
        UpdatePatronData();
        UpdateVassalsData();
        DrawButtons();
        UpdateTalkFocus();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        if (_options is not null)
        {
            _options.Changed -= OnOptionChanged;
        }

        foreach (ref var dialog in new Span<uint>([_swearDialog, _breakDialog, _kickDialog, _acceptDialog]))
        {
            if (dialog != 0)
            {
                _manager.Dialogs.CloseDialog(dialog);
            }
        }

        _swearDialog = _breakDialog = _kickDialog = _acceptDialog = 0;
        _manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.ActionStart);
        _tab.UnregisterForElementMessages(this);
        EndWait();
    }

    private uint Self => _session.State.Self.Guid;

    private bool Retail => (_manager.Services.RetailGlitches & UiRetailGlitches.AllegianceTab) != 0;

    // --- requests ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private void VisibilityChanged(bool visible)
    {
        if (visible == _visible)
        {
            return;
        }

        _visible = visible;
        if (visible)
        {
            Await();
            UpdateSwearButton();
        }
        else
        {
            EndWait();
            Request(false);
        }
    }

    private bool InWorld => _session.State.Self.Travel != SelfTravel.NotInWorld;

    private void Await()
    {
        if (!InWorld)
        {
            return; // asked at the world entry (OnTravelChanged)
        }

        if (!_awaiting)
        {
            _awaiting = true;
            _manager.Busy.Increment();
        }

        Request(true);
    }

    private void Request(bool on)
    {
        if (!InWorld)
        {
            return;
        }

        var handle = _session.Actions.RequestAllegianceUpdate(on, ActionSource.Client);
        Requests = (Requests.Count + 1, on);
        if (!on)
        {
            return;
        }

        _request = handle;
        if (handle.IsCompleted)
        {
            OnRequestEnded(handle);
        }
        else
        {
            handle.Completed += OnRequestEnded;
        }
    }

    // Lifestone's guard: the newest request ended with no update (refused, failed, timed out, cancelled), so the busy count comes down (retail's send cannot fail and ACE always answers).
    private void OnRequestEnded(ActionHandle handle)
    {
        if (!ReferenceEquals(handle, _request) || !_awaiting || handle.Outcome is not { } outcome || outcome.Kind == ActionOutcomeKind.Confirmed)
        {
            return;
        }

        _manager.Services.Log.Warn(UiElementManager.Category, $"gmAllegianceUI: the allegiance update request ended {outcome.Kind} with no answer ({outcome.Detail}); the busy wait ends (Lifestone's guard: retail waits for the answer)");
        EndWait();
    }

    private void EndWait()
    {
        if (_awaiting)
        {
            _awaiting = false;
            _manager.Busy.Decrement();
        }
    }

    private void OnAllegianceChanged(in AllegianceChanged change) => Update();

    // A shell built before the world entry (retail's PostInit always runs in the world) asks when the player enters it; outside the world the tab sends nothing.
    private void OnTravelChanged(in SelfTravelChanged change)
    {
        if (change.Previous == SelfTravel.NotInWorld && change.Travel != SelfTravel.NotInWorld)
        {
            Await();
        }
    }

    private void OnAborted(in AllegianceUpdateAborted aborted)
    {
        if (_awaiting)
        {
            Update();
        }
    }

    private void OnQualitiesChanged(in QualitiesChanged change)
    {
        switch (change.Change)
        {
            case QualityChange.Description:
                // RecvNotice_PlayerDescReceived (0x00491020).
                Await();
                break;
            case QualityChange.InstanceId when change.Key is 25 or 26:
                // OnQualityChanged (0x00491090), one body for a change and a removal.
                Await();
                break;
            case QualityChange.Enchantments:
                // RecvNotice_EnchantmentsChanged (0x00492330): the player's lines alone.
                UpdatePlayerData();
                break;
            case QualityChange.Int when change.Key == AllegianceRules.RankProperty:
                UpdatePlayerData();
                break;
        }
    }

    // G2 (fixed): the login notice marks the member (the profile's revision unchanged); retail leaves the marks as the last 0x0020 drew them.
    private void OnLoginNoticed(in AllegianceLoginNoticed notice)
    {
        if (Retail || _shown is null)
        {
            return;
        }

        var marked = _shown.WithLogin(notice.Member, notice.LoggedIn);
        if (ReferenceEquals(marked, _shown))
        {
            return;
        }

        _shown = marked;
        UpdateMonarchData();
        UpdatePatronData();
        MarkVassalRow(notice.Member, notice.LoggedIn);
        UpdateTalkFocus();
    }

    // The noticed vassal's row is marked in place: the list, its scroll, the selection and Kick stay as they are (retail's RecvNotice_AllegianceLogin 0x00492500 touches none of them).
    private void MarkVassalRow(uint guid, bool loggedIn)
    {
        var index = _rows.FindIndex(r => r.Guid == guid);
        if (index < 0)
        {
            return;
        }

        _rows[index] = _rows[index] with { OfflineShown = !loggedIn };
        if (_vassals is null)
        {
            return;
        }

        foreach (var item in _vassals.Items)
        {
            if (item.InqProperty(RowInstanceIdProperty, out var p) && p is UiInstanceIdProperty iid && iid.Value == guid && item.GetChildRecursive(RowOfflineId) is UiTextElement offline)
            {
                offline.SetVisible(!loggedIn);
                return;
            }
        }
    }

    private void OnOptionChanged(PlayerOptionDef option)
    {
        // UIOption_Checkbox::RecvNotice_PlayerOptionChanged (0x00486DF0).
        if (_ignoreBox is { } box && ReferenceEquals(option, _ignoreOption) && _options is { } options)
        {
            var value = options.Get(option);
            box.Saved = value;
            box.Current = value;
        }
    }

    // --- drawing ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private void UpdatePlayerData()
    {
        var qualities = _session.State.Self.Qualities;
        int? rankProperty = qualities is not null && qualities.TryGetEnchantedInt(AllegianceRules.RankProperty, out var r) ? r : null; // InqInt(0x1E, raw 0): the enchanted rank
        var (name, followers, rank) = AllegianceRules.PlayerLines(_shown, Self, rankProperty, Retail);
        Render(_name, name);
        Render(_followers, followers);
        Render(_rank, rank);
        _rank?.SetState(rank.State);
    }

    private void UpdateMonarchData()
    {
        var block = AllegianceRules.MonarchBlock(_shown, Self);
        _monarchField?.SetVisible(block.Shown);
        if (!block.Shown)
        {
            _monarchName?.SetText(" ");
            _monarchFollowers?.SetText(" ");
            return;
        }

        if (_monarchLabel is not null && block.LabelToken is { } label)
        {
            Render(_monarchLabel, new AllegianceText(label, [], []));
        }

        _monarchPassUpField?.SetVisible(block.PassUp is not null);
        if (block.PassUp is { } passUp)
        {
            Render(_monarchPassUp, passUp);
        }

        Render(_monarchName, block.Name);
        Render(_monarchFollowers, block.Followers);
        _monarchField?.SetState(block.State);
    }

    private void UpdatePatronData()
    {
        var block = AllegianceRules.PatronBlock(_shown, Self);
        _patronField?.SetVisible(block.Shown);
        if (!block.Shown)
        {
            _patronName?.SetText(" ");
            return;
        }

        Render(_patronName, block.Name);
        _patronField?.SetState(block.State);
        Render(_patronPassUp, block.PassUp);
    }

    private void UpdateVassalsData()
    {
        _rows.Clear();
        _vassals?.Flush();
        _selectedVassal = 0;
        foreach (var row in AllegianceRules.VassalRows(_shown, Self))
        {
            _rows.Add(row);
            if (_vassals is not { } list)
            {
                continue;
            }

            var item = list.AddItemFromTemplateList(0);
            if (item?.GetChildRecursive(RowNameId) is not UiTextElement name || item.GetChildRecursive(RowPassUpId) is not UiTextElement passUp || item.GetChildRecursive(RowOfflineId) is not UiTextElement offline)
            {
                // Retail leaves the loop at a missing child; a failed row would make it retry the same vassal without end (a glitch on a broken layout only): Lifestone stops.
                _manager.LogOnce("allegiance:row", LogSeverity.Error, "gmAllegianceUI: the vassal row template lacks 0x10000268, 0x10000269 or 0x100004AA; the later vassals are not listed (TODO(social-layout))");
                break;
            }

            item.SetProperty(new UiInstanceIdProperty(RowInstanceIdProperty, row.Guid));
            name.SetText(row.Name);
            Render(passUp, row.PassUp);
            offline.SetVisible(row.OfflineShown);
        }
    }

    private void DrawButtons()
    {
        UpdateSwearButton();
        _break?.SetState(AllegianceRules.BreakEnabled(_shown, Self) ? UiStateIds.Normal : UiStateIds.Ghosted);
        UpdateKickButton();
    }

    private void UpdateSwearButton()
    {
        var selected = _selection?.Selected ?? 0;
        var isPlayer = selected != 0 && _session.State.Objects.TryGet(selected, out var obj) && (obj.DescriptionFlags & RadarRules.PlayerBit) != 0;
        _swear?.SetState(AllegianceRules.SwearEnabled(_shown, Self, selected, isPlayer) ? UiStateIds.Normal : UiStateIds.Ghosted);
    }

    private void UpdateKickButton() => _kick?.SetState(AllegianceRules.KickEnabled(_selectedVassal) ? UiStateIds.Normal : UiStateIds.Ghosted);

    private void UpdateTalkFocus()
    {
        var now = AllegianceRules.TalkFocus(_shown, Self);
        var before = TalkFocusNow;
        TalkFocusNow = now;
        if (TalkFocusEnabled is null)
        {
            if (!_talkLogged)
            {
                _talkLogged = true;
                _manager.LogOnce("allegiance:talk-focus", LogSeverity.Warning, "gmAllegianceUI: the Patron, Monarch and Vassals talk-focus enables are computed but no chat menu hears them (TODO(allegiance-talk-focus): a shell with no main chat)");
            }

            return;
        }

        if (now.Patron != before.Patron)
        {
            TalkFocusEnabled(TalkFocus.Patron, now.Patron);
        }

        if (now.Monarch != before.Monarch)
        {
            TalkFocusEnabled(TalkFocus.Monarch, now.Monarch);
        }

        if (now.Vassals != before.Vassals)
        {
            TalkFocusEnabled(TalkFocus.Vassals, now.Vassals);
        }
    }

    private void Render(UiTextElement? element, AllegianceText? text)
    {
        if (element is null)
        {
            return;
        }

        if (text is null)
        {
            element.SetText(" ");
            return;
        }

        var strings = _manager.Services.Strings;
        if (strings is null || !strings.TryReference(AllegianceRules.TableEnum, text.Token, out var reference))
        {
            _manager.LogOnce($"allegiance:string:{text.Token}", LogSeverity.Warning, $"gmAllegianceUI: the string {text.Token} does not resolve in the string tables; the token is drawn (TODO(allegiance-strings))");
            element.SetText(text.Token);
            return;
        }

        element.SetStringInfo(reference, Variables(text));
    }

    private UiStringVariables Variables(AllegianceText text)
    {
        var variables = new UiStringVariables();
        foreach (var (name, value) in text.Texts)
        {
            variables.SetText(name, value);
        }

        var language = _manager.Services.Strings?.Language;
        foreach (var (name, value) in text.Numbers)
        {
            if (language is not null)
            {
                variables.SetInteger(StringHash.Tokenize(name), value, language);
            }
            else
            {
                variables.SetText(name, value.ToString(CultureInfo.InvariantCulture));
            }
        }

        return variables;
    }

    // --- dialogs ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private uint MakeDialog(string token, string player, Action<UiDialogData> answer)
    {
        var strings = _manager.Services.Strings;
        UiStringRef text;
        if (strings is not null && strings.TryReference(AllegianceRules.TableEnum, token, out var reference))
        {
            text = reference;
        }
        else
        {
            _manager.LogOnce($"allegiance:string:{token}", LogSeverity.Warning, $"gmAllegianceUI: the string {token} does not resolve in the string tables; the dialog shows the name alone (TODO(allegiance-strings))");
            text = UiStringRef.FromLiteral(player);
        }

        // A type 1 dialog (property 0x8E) with text 0xC5 and the PLAYER variable; no modal flag, the default queue (MakeSwearConfirmationDialog 0x00492A90 and its siblings).
        var data = UiDialogData.Of(UiDialogType.Confirmation, text).WithTextVariable(StringHash.Tokenize("PLAYER"), player);
        return _manager.Dialogs.MakeCallbackDialog(data, answer);
    }

    // MakeSwearConfirmationDialog (11.6096 0x00492A90): refused while open or with no name; remembers the selection as the possible patron.
    private void MakeSwearConfirmationDialog()
    {
        var selected = _selection?.Selected ?? 0;
        if (_swearDialog != 0 || selected == 0 || !_session.State.Objects.TryGet(selected, out var obj) || string.IsNullOrEmpty(obj.Name))
        {
            return;
        }

        _possibleNewPatron = selected;
        _swearDialog = MakeDialog(AllegianceRules.SwearConfirmation, obj.Name, answer =>
        {
            _swearDialog = 0;
            var target = _possibleNewPatron;
            _possibleNewPatron = 0;
            if (answer.ConfirmationResponse == true && !_disposed)
            {
                var handle = _session.Actions.SwearAllegiance(target, ActionSource.Ui);
                _manager.Services.Log.Info(UiElementManager.Category, $"gmAllegianceUI: swear to 0x{target:X8} (action {handle.Id})");
            }
        });
    }

    // MakeBreakConfirmationDialog (0x00492ED0): refused while open or with no patron; the patron's plain name.
    private void MakeBreakConfirmationDialog()
    {
        if (_breakDialog != 0 || _shown?.PatronOf(Self) is not { } patron)
        {
            return;
        }

        _breakDialog = MakeDialog(AllegianceRules.BreakConfirmation, patron.Name, answer =>
        {
            _breakDialog = 0;
            // CloseBreakConfirmationDialog (0x00490D70): Event_BreakAllegiance(GetPatron(player)) on Yes.
            if (answer.ConfirmationResponse == true && !_disposed && _shown?.PatronOf(Self) is { } now)
            {
                var handle = _session.Actions.BreakAllegiance(now.Guid, ActionSource.Ui);
                _manager.Services.Log.Info(UiElementManager.Category, $"gmAllegianceUI: break with the patron 0x{now.Guid:X8} (action {handle.Id})");
            }
        });
    }

    // MakeKickConfirmationDialog (0x004930F0): refused while open or when the selected vassal is not in the profile; the guid it opened with is the one Yes sends.
    private void MakeKickConfirmationDialog()
    {
        if (_kickDialog != 0 || _shown?.Get(_selectedVassal) is not { } vassal)
        {
            return;
        }

        _possibleKickedVassal = vassal.Guid;
        _kickDialog = MakeDialog(AllegianceRules.KickConfirmation, vassal.Name, answer =>
        {
            _kickDialog = 0;
            var target = _possibleKickedVassal;
            _possibleKickedVassal = 0;
            if (answer.ConfirmationResponse == true && !_disposed)
            {
                var handle = _session.Actions.BreakAllegiance(target, ActionSource.Ui);
                _manager.Services.Log.Info(UiElementManager.Category, $"gmAllegianceUI: kick the vassal 0x{target:X8} (action {handle.Id})");
            }
        });
    }

    private void OnConfirmationRequested(in ConfirmationRequested request)
    {
        if (request.Type == 1)
        {
            MakeAcceptSwearConfirmationDialog(request.Context, request.Text);
        }
    }

    // MakeAcceptSwearConfirmationDialog (0x00492C70): refused while one is open; PLAYER = the server's text (the requester's name); keeps the context.
    private void MakeAcceptSwearConfirmationDialog(uint context, string text)
    {
        if (_acceptDialog != 0)
        {
            return;
        }

        _acceptContext = context;
        _acceptDialog = MakeDialog(AllegianceRules.AcceptSwearConfirmation, text, answer =>
        {
            _acceptDialog = 0;
            var held = _acceptContext;
            _acceptContext = 0;
            if (held == 0 || _disposed || answer.ConfirmationResponse is not { } accepted)
            {
                return; // closed by the server's done (G3 fixed), or with no answer: nothing is sent
            }

            // CloseAcceptSwearConfirmationDialog (0x00490D30): Event_ConfirmationResponse(1, context, answer).
            var handle = _session.Actions.RespondToConfirmation(1, held, accepted, ActionSource.Ui);
            _manager.Services.Log.Info(UiElementManager.Category, $"gmAllegianceUI: the allegiance request (context {held}) answered {(accepted ? "Yes" : "No")} (action {handle.Id})");
        });
    }

    // RecvNotice_AbortConfirmationRequest (0x00491060): a type-1 done closes the accept dialog (the context is not compared), then UpdateSwearButton.
    private void OnConfirmationClosed(in ConfirmationClosed closed)
    {
        if (closed.Type != 1 || _acceptDialog == 0)
        {
            return;
        }

        var held = _acceptContext;
        _acceptContext = 0;
        var dialog = _acceptDialog;
        _acceptDialog = 0;
        _manager.Dialogs.CloseDialog(dialog);
        if (Retail && closed.Reason == ConfirmationCloseReason.ServerDone && held != 0)
        {
            // G3 (--retail-allegiance-tab): retail's close runs the dialog's callback while the field still holds the context, so a No goes out (inferred from the code's shape; ACE ignores it).
            // The Action API refuses a reply to a type-1 question the server closed (RespondToConfirmationTracker), so this No stops there and nothing reaches the wire.
            var handle = _session.Actions.RespondToConfirmation(1, held, false, ActionSource.Ui);
            RetailNo = handle;
            _manager.Services.Log.Info(UiElementManager.Category, $"gmAllegianceUI: the server closed the allegiance request (context {held}); retail answers No (action {handle.Id})");
        }

        UpdateSwearButton();
    }
}

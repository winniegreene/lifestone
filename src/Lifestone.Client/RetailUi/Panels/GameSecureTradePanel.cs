using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The secure trade window: <c>gmSecureTradeUI</c> (class 0x10000012; <c>Register</c> 11.6096 0x004CA8B0, <c>PostInit</c> 0x004CAD50), window 0x1000005F (panel id 0x14) of the environment floaty
/// <c>gmFloatyEnvPanelUI</c>, over the session's trade model (<see cref="GameState.Trade"/>, retail's <c>ClientTradeSystem</c>) and the six trade actions of <see cref="IActionApi"/>.
/// </summary>
/// <remarks>
/// <para><b>Layout</b> (layout 0x2100000D, 600 by 110; <c>cache/m4/2-2/layout-envpanel.txt</c> lines 103-130): the partner's half on the left (the partner's name 0x1000007E, the acceptance light 0x1000007F with states 6 and 0x0D,
/// the total 0x10000080, the list 0x10000081), the player's half on the right (the layout's own name text 0x10000085, the trade toggle button 0x10000086, the total 0x10000087, the list 0x10000088, Clear All 0x1000008A) and
/// the close button 0x1000008B. The totals are <c>ID_SecureTrade_TotalItemsLabel</c> of string table enum 0x10000001 with the integer ITEMS (<c>SetMyItemNumber</c> 0x004CA4C0, <c>SetOtherItemNumber</c> 0x004CA560).</para>
/// <para><b>One model.</b> The lists are drawn from <see cref="TradeState.Mine"/> and <see cref="TradeState.Theirs"/>; an add the window sent shows at once at the head of its list while its handle is pending, as retail inserts its
/// cell at position 0 before the server's echo (<c>gmSecureTradeUI::AddItem</c> 0x004CB370). The trade button reads the player's acceptance (Highlight) or not (Normal), ghosted with both lists empty
/// (<c>UpdateTradeButtonState</c> 0x004CA2F0); the light reads the partner's acceptance.</para>
/// <para><b>Hiding</b> for any reason ends the negotiations (<c>OnVisibilityChanged</c> 0x004CB060): while a trade is open the window sends CloseTradeNegotiations (retail sends it even with none open, design row G2). A server close hides the
/// window by default; <see cref="UiRetailGlitches.TradeCloseStaysOpen"/> keeps retail's emptied, nameless window (row G1).</para>
/// <para><b>The range watch</b> (<c>RecvNotice_RegisterTrade</c> 0x004CB1B0: range 5.0 with cylinders, checked every 1.0 s): a partner farther than <see cref="SecureTradeRules.RangeMetres"/> or gone closes the negotiations
/// (<c>OnObjectRangeExit</c> 0x004CB0B0). Without body sizes (<see cref="IGameSessionView.BodyDistance"/> null) it does not close by range (<c>TODO(trade-range-no-body)</c>).</para>
/// <para><b>Trade marks.</b> The window sets the client trade state of its own items through <see cref="IActionApi.SetTradeState"/> where retail calls <c>ACCWeenieObject::SetTradeState</c> (0x0058CF70): 1 on an add, 0 on a refusal,
/// a reset, a clear, a close and every hide. The marks of every cell follow the shared store (<see cref="UiTradeMarks"/>).</para>
/// </remarks>
public sealed class GameSecureTradePanel : UiField
{
    /// <summary>The retail class id (<c>gmSecureTradeUI</c>).</summary>
    public const uint RetailClassId = 0x10000012;

    /// <summary>The window's element id in the gameplay layout (inside <see cref="UiFloatyEnvPanel"/>).</summary>
    public const uint WindowId = 0x1000005F;

    /// <summary>The window's layout.</summary>
    public const uint LayoutId = 0x2100000D;

    /// <summary>The partner's name (<c>m_pOtherPlayerName</c>).</summary>
    public const uint PartnerNameId = 0x1000007E;

    /// <summary>The partner's acceptance light (<c>m_pOtherTradeStatusIndicator</c>: state 6 accepted, 0x0D not).</summary>
    public const uint PartnerLightId = 0x1000007F;

    /// <summary>The partner's total (<c>m_pOtherTotalItemsLabel</c>).</summary>
    public const uint PartnerTotalId = 0x10000080;

    /// <summary>The partner's list (<c>m_pOtherItemsList</c>).</summary>
    public const uint PartnerListId = 0x10000081;

    /// <summary>The player's name text (<c>m_pSelfPlayerName</c>: never written, the layout's string shows).</summary>
    public const uint SelfNameId = 0x10000085;

    /// <summary>The trade toggle button (<c>m_pTradeButton</c>).</summary>
    public const uint TradeButtonId = 0x10000086;

    /// <summary>The player's total (<c>m_pSelfTotalItemsLabel</c>).</summary>
    public const uint SelfTotalId = 0x10000087;

    /// <summary>The player's list (<c>m_pSelfItemsList</c>, the drop target).</summary>
    public const uint SelfListId = 0x10000088;

    /// <summary>Clear All (<c>m_pClearAllItemsButton</c>).</summary>
    public const uint ClearAllId = 0x1000008A;

    /// <summary>The close button.</summary>
    public const uint CloseButtonId = 0x1000008B;

    /// <summary>The totals' string table enum and token.</summary>
    public const uint StringTableEnum = 0x10000001;

    /// <summary>The totals' token.</summary>
    public const string TotalToken = "ID_SecureTrade_TotalItemsLabel";

    /// <summary>The frames between two redraws while the window shows (the guardian window's).</summary>
    public const int RefreshFrames = 15;

    /// <summary>
    /// The item list properties that make a drag an alias, not the item (<c>UIElement_ItemList::InqDropIconInfo</c>, 11.6096 0x004E3380, sets drop flags 4, 2 and 8 from them): the shortcut bar's, the vendor's and the salvage window's.
    /// The window ignores a drop with any of them (<c>gmSecureTradeUI::HandleDropRelease</c> 0x004CBA00 and <c>OnItemListDragOver</c> 0x004CB570 test the flags against 0xE). The trade lists carry the vendor alias in the layout.
    /// </summary>
    public const uint ShortcutAliasProperty = 0x10000012, VendorAliasProperty = 0x10000013, SalvageAliasProperty = 0x10000014;

    private static readonly ConditionalWeakTable<UiLoginContext, GameSecureTradePanel> ByContext = new();
    private static readonly uint ItemsVariable = StringHash.Tokenize("ITEMS");

    private readonly UiStringVariables _variables = new();
    private readonly List<(uint Item, ActionHandle Handle)> _pending = new(8);
    private readonly HashSet<uint> _pendingItems = [];
    private readonly HashSet<uint> _ownStates = [];
    private readonly List<uint> _scratch = new(16);
    private UiLoginContext? _context;
    private UiTextElement? _partnerName;
    private UiElement? _light;
    private UiTextElement? _partnerTotal;
    private UiItemList? _partnerList;
    private UiButton? _tradeButton;
    private UiTextElement? _selfTotal;
    private UiItemList? _selfList;
    private IDisposable[] _subscriptions = [];
    private bool _frameRegistered;
    private int _framesSinceRefresh;
    private double _nextRangeCheck;
    private bool _serverClosed;
    private bool _rangeArmed;
    private bool _marksDirty;
    private int _selfCount = -1;
    private int _partnerCount = -1;
    private ActionHandle? _hideClose;
    private ActionHandle? _acceptPending;
    private ActionHandle? _declinePending;
    private ActionHandle? _splitHandle;
    private (uint Stack, uint Wcid, int Amount)? _splitWatch;
    private (uint Player, uint Item)? _attemptPair;
    private string _partnerNameText = string.Empty;
    private string _selfTotalText = string.Empty;
    private string _partnerTotalText = string.Empty;

    /// <summary>True when <paramref name="list"/> is an alias list (<see cref="ShortcutAliasProperty"/>, <see cref="VendorAliasProperty"/> or <see cref="SalvageAliasProperty"/> true): a drag from it is not the item. Allocation-free.</summary>
    public static bool IsAliasList(UiItemList? list) =>
        list is not null && ((list.TryGetBoolProperty(ShortcutAliasProperty, out var shortcut) && shortcut) || (list.TryGetBoolProperty(VendorAliasProperty, out var vendor) && vendor)
            || (list.TryGetBoolProperty(SalvageAliasProperty, out var salvage) && salvage));

    /// <summary>The window of <paramref name="init"/>.</summary>
    public GameSecureTradePanel(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>The window of <paramref name="context"/>'s shell, once attached (the toolbar's Use and the world's drop ask it).</summary>
    public static GameSecureTradePanel? Of(UiLoginContext context) => ByContext.TryGetValue(context, out var panel) ? panel : null;

    /// <summary>The partner the window shows (0 while hidden).</summary>
    public uint ShownPartner => Visible ? Trade?.Partner ?? 0 : 0;

    /// <summary>The partner's name text as drawn.</summary>
    public string PartnerNameText => _partnerNameText;

    /// <summary>The player's total as drawn.</summary>
    public string SelfTotalText => _selfTotalText;

    /// <summary>The partner's total as drawn.</summary>
    public string OtherTotalText => _partnerTotalText;

    /// <summary>The trade button's state (<see cref="UiStateIds"/>: Ghosted, Highlight or Normal).</summary>
    public uint ButtonState => _tradeButton is null ? 0 : _tradeButton.Ghosted ? UiStateIds.Ghosted : _tradeButton.Highlighted ? UiStateIds.Highlight : UiStateIds.Normal;

    /// <summary>The partner's light's state (6 accepted, 0x0D not).</summary>
    public uint LightState => _light?.State ?? 0;

    /// <summary>The player's list (tests read its cells).</summary>
    public UiItemList? SelfRow => _selfList;

    /// <summary>The partner's list.</summary>
    public UiItemList? OtherRow => _partnerList;

    /// <summary>How many presses the window forwarded (the trade button, Clear All, the close).</summary>
    public int Presses { get; private set; }

    /// <summary>The last action the window started, or null.</summary>
    public ActionHandle? LastAction { get; private set; }

    /// <summary>How many times the range watch closed the trade.</summary>
    public int RangeCloses { get; private set; }

    /// <summary>The items whose add is in flight, newest first.</summary>
    public IReadOnlyList<uint> PendingAdds => [.. _pending.Select(static p => p.Item)];

    private TradeState? Trade => _context?.Session.State.Trade;

    /// <summary>The window's parts are found by id; the layout shows the window by default, so it hides itself (the floaty follows).</summary>
    protected internal override void PostInit()
    {
        base.PostInit();
        _partnerName = GetChildRecursive(PartnerNameId) as UiTextElement;
        _light = GetChildRecursive(PartnerLightId);
        _partnerTotal = GetChildRecursive(PartnerTotalId) as UiTextElement;
        _partnerList = GetChildRecursive(PartnerListId) as UiItemList;
        _tradeButton = GetChildRecursive(TradeButtonId) as UiButton;
        _selfTotal = GetChildRecursive(SelfTotalId) as UiTextElement;
        _selfList = GetChildRecursive(SelfListId) as UiItemList;
        SetVisible(false);
        (Parent as UiFloatyEnvPanel)?.UpdateVisibility();
        if (_partnerList is not null)
        {
            _partnerList.ItemExamined += OnExamined;
        }

        if (_selfList is not null)
        {
            _selfList.ItemExamined += OnExamined;
        }
    }

    /// <summary>Hands the window the session: it follows the trade events and opens at once when a trade is open now.</summary>
    public void Attach(UiLoginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        ByContext.AddOrUpdate(context, this);
        foreach (var earlier in _subscriptions)
        {
            earlier.Dispose();
        }

        var events = context.Session.Events;
        _subscriptions =
        [
            events.Subscribe<TradeRegistered>(OnRegistered),
            events.Subscribe<TradeItemAdded>(OnItemAdded),
            events.Subscribe<TradeItemRemoved>(OnItemRemoved),
            events.Subscribe((in TradeAccepted _) => OnAnswer()),
            events.Subscribe((in TradeDeclined _) => OnAnswer()),
            events.Subscribe((in TradeReset _) => OnFlushed()),
            events.Subscribe((in TradeAcceptanceCleared _) => OnFlushed()),
            events.Subscribe<TradeFailed>(OnFailed),
            events.Subscribe<TradeClosed>(OnClosed),
            events.Subscribe<TradeStateChanged>(OnTradeStateChanged),
            events.Subscribe<ObjectCreated>(OnObjectCreated),
            events.Subscribe<InventoryFailed>(OnInventoryFailed),
        ];
        var log = context.Manager.Services.Log;
        if (_partnerName is null || _light is null || _partnerTotal is null || _partnerList is null || _tradeButton is null || _selfTotal is null || _selfList is null
            || GetChildRecursive(ClearAllId) is not UiButton || GetChildRecursive(CloseButtonId) is not UiButton)
        {
            log.Error(UiElementManager.Category, "gmSecureTradeUI: the window lacks one of its texts, buttons, lists or the light; the trade window cannot show or act (TODO(trade-window-missing))");
        }

        if (_selfList is not null)
        {
            context.Manager.Input.Drag.RegisterTarget(_selfList, new TradeDrop(this));
        }

        context.Manager.ItemTradeStateOf = guid => context.Session.State.TradeStates.Get(guid) != 0;
        var trade = context.Session.State.Trade;
        if (trade.IsOpen)
        {
            foreach (var item in trade.Mine)
            {
                if (context.Session.State.TradeStates.Get(item) == 1)
                {
                    _ownStates.Add(item); // a rebuilt shell takes over the marks set before, so its reset clears them
                }
            }

            Open();
        }
    }

    /// <summary>Shows the window for the open trade and draws it (what a RegisterTrade does: <c>RecvNotice_RegisterTrade</c> 0x004CB1B0).</summary>
    public void Open()
    {
        if (Trade is not { IsOpen: true })
        {
            return;
        }

        _serverClosed = false;
        _hideClose = null;
        _rangeArmed = true;
        SetVisible(true);
        (Parent as UiFloatyEnvPanel)?.UpdateVisibility();
        RegisterFrames();
        _nextRangeCheck = Manager.Now + SecureTradeRules.RangeCheckSeconds;
        Redraw();
    }

    /// <summary>The close button: hides the window, which ends the negotiations (<c>OnVisibilityChanged</c>).</summary>
    public void Close()
    {
        Presses++;
        SetVisible(false);
        (Parent as UiFloatyEnvPanel)?.UpdateVisibility();
    }

    /// <summary>
    /// Offers <paramref name="item"/> from a drop on the player's list (<c>gmSecureTradeUI::AcceptDragObject</c> 0x004CB630): refused with retail's line, split first for a partial stack (<paramref name="splitAmount"/>), else the
    /// item or a pack's contents ("Trading contents of ..."), each with its trade state set and an AddToTrade at slot 0. True when anything was asked.
    /// </summary>
    public bool OfferDrop(uint item, int? splitAmount = null)
    {
        if (_context is not { } context || Trade is not { IsOpen: true })
        {
            return false;
        }

        var state = context.Session.State;
        switch (SecureTradeRules.Plan(state, item, splitAmount, _pendingItems))
        {
            case TradeDropPlan.Refuse:
                if (SecureTradeRules.Acceptable(state, item, _pendingItems) == TradeDropVerdict.NotCarried)
                {
                    Spew(TradeState.NotCarriedLine);
                }

                return false;
            case TradeDropPlan.SplitFirst:
                return SplitFirst(item, splitAmount!.Value);
        }

        if (SecureTradeRules.HoldsItems(state, item))
        {
            Spew(string.Format(CultureInfo.InvariantCulture, SecureTradeRules.ContentsLineFormat, NameOf(item)));
        }

        var any = false;
        foreach (var add in SecureTradeRules.ItemsToAdd(state, item, _pendingItems))
        {
            context.Session.Actions.SetTradeState(add, 1, ActionSource.Ui);
            _ownStates.Add(add);
            var handle = context.Session.Actions.AddToTrade(add, 0, ActionSource.Ui);
            _pending.Insert(0, (add, handle));
            _pendingItems.Add(add);
            LastAction = handle;
            any = true;
            context.Manager.Services.Log.Info("retailui", "trade window: offer " + Hex(add) + ": " + handle.Summary);
        }

        Redraw();
        return any;
    }

    /// <summary>
    /// The toolbar split's amount for an item (<c>ItemHolder::GetObjectSplitSize</c>, 11.6096 0x00587D30: the split of the selected stack, else the whole stack); GamePanels.S14.cs sets it to the stack split's. Null: every
    /// item is offered whole.
    /// </summary>
    public Func<uint, int>? SplitOf { get; set; }

    // gmSecureTradeUI::TradeAnItemForDummies (11.6096 0x004CB940, heard from CM_Trade::SendNotice_TradeAnItemForDummies 0x006AE6C0): an item already listed does nothing; the selected stack with a split below its size is
    // refused with "You must split the stack before trading it."; anything else is added whole (AddItem with its contents).
    private bool OfferForDummies(uint item)
    {
        if (_context is not { } context)
        {
            return false;
        }

        if (SecureTradeRules.Listed(context.Session.State, item, _pendingItems))
        {
            return false; // ItemList_IsInList(m_pSelfItemsList): a pending add's cell is in the list already
        }

        if (SplitOf?.Invoke(item) is { } split && GamePlaceRules.IsSplitting(context.Session.State, item, split))
        {
            Spew(SecureTradeRules.MustSplitLine);
            return false;
        }

        return OfferDrop(item);
    }

    /// <summary>
    /// The use of another player (<c>CPlayerSystem::UsingItem</c>'s case 5, 11.6096 0x00563D10, reached from <c>ItemHolder::UseObject</c> 0x005898B0, over <c>DetermineUseResult</c> 0x00589290): when <paramref name="guid"/> opens a trade, the peace test with retail's line, else OpenTrade. True when handled
    /// (the caller sends no Use).
    /// </summary>
    public bool UseOpensTrade(uint guid)
    {
        if (_context is not { } context || !SecureTradeRules.OpensTrade(context.Session.State, guid))
        {
            return false;
        }

        if (!SecureTradeRules.InPeace(context.Session.State))
        {
            Spew(TradeState.PeaceModeLine);
            return true;
        }

        LastAction = context.Session.Actions.OpenTrade(guid, ActionSource.Ui);
        context.Manager.Services.Log.Info("retailui", "trade window: use of a player asks for a trade: " + LastAction.Summary);
        return true;
    }

    /// <summary>
    /// An item dropped on another player (<c>ClientTradeSystem::AttemptToTradeItem</c> 0x0056ED30, the DragItemOnPlayerOpensSecureTrade option's path): trading with that player, the item is offered; with someone else, retail's
    /// line; not trading, the player is used (a trade request, or a plain Use when the use rule opens no trade) and the item is offered once a trade with that player opens. True whenever the window is attached: retail's
    /// <c>ItemHolder::AttemptPlaceIn3D</c> (0x00589430) returns after this call whatever it did, so the item never drops on the ground.
    /// </summary>
    public bool TradeItemWith(uint player, uint item)
    {
        if (_context is not { } context)
        {
            return false;
        }

        if (!context.Session.State.Self.Inventory.Contains(item))
        {
            return true; // AttemptToTradeItem: an object the player does not own does nothing
        }

        var trade = context.Session.State.Trade;
        if (trade.IsOpen)
        {
            if (trade.Partner == player)
            {
                OfferForDummies(item);
                return true;
            }

            Spew(SecureTradeRules.OtherTradeLine);
            return true;
        }

        if (!UseOpensTrade(player))
        {
            LastAction = context.Session.Actions.Use(player, ActionSource.Ui); // ItemHolder::UseObject's other results: a plain use
            context.Manager.Services.Log.Info("retailui", "trade window: an item dropped on " + Hex(player) + ", whose use opens no trade: Use " + LastAction.Summary);
        }

        _attemptPair = (player, item);
        return true;
    }

    /// <summary>Redraws from the model: the partner's name, both lists (the pending adds at the head of the player's), the totals, the button and the light.</summary>
    public void Redraw()
    {
        if (_context is not { } context || Trade is not { } trade || !Visible)
        {
            return;
        }

        _framesSinceRefresh = 0;
        var objects = context.Session.State.Objects;
        SetText(_partnerName, ref _partnerNameText, _serverClosed ? string.Empty : objects.TryGet(trade.Partner, out var partner) ? partner.Name : string.Empty);
        _scratch.Clear();
        foreach (var (item, _) in _pending)
        {
            if (!trade.IsMine(item))
            {
                _scratch.Add(item);
            }
        }

        _scratch.AddRange(trade.Mine);
        var selfCells = Fill(_selfList, _scratch);
        _scratch.Clear();
        _scratch.AddRange(trade.Theirs);
        var partnerCells = Fill(_partnerList, _scratch);
        if (selfCells != _selfCount)
        {
            _selfCount = selfCells;
            SetText(_selfTotal, ref _selfTotalText, TotalText(selfCells));
        }

        if (partnerCells != _partnerCount)
        {
            _partnerCount = partnerCells;
            SetText(_partnerTotal, ref _partnerTotalText, TotalText(partnerCells));
        }

        var accepted = (trade.IAccepted || _acceptPending is { IsCompleted: false }) && _declinePending is not { IsCompleted: false };
        ApplyButton(SecureTradeRules.ButtonStateFor(accepted, selfCells + partnerCells));
        _light?.SetState(SecureTradeRules.LightStateFor(trade.PartnerAccepted));
    }

    /// <summary>The totals text: <c>ID_SecureTrade_TotalItemsLabel</c> with ITEMS, or a labelled placeholder when the string does not render (<c>TODO(trade-total-string)</c>).</summary>
    public string TotalText(int count)
    {
        var strings = _context?.Manager.Services.Strings;
        if (strings is not null && strings.TryReference(StringTableEnum, TotalToken, out var reference))
        {
            if (strings.Language is { } language)
            {
                _variables.SetInteger(ItemsVariable, count, language);
            }
            else
            {
                _variables.SetText(ItemsVariable, count.ToString(CultureInfo.InvariantCulture));
            }

            if (strings.TryGetString(reference, _variables, out var text))
            {
                return text;
            }
        }

        _context?.Manager.LogOnce("trade:total-string", LogSeverity.Warning, "gmSecureTradeUI: the string " + TotalToken + " does not render in the string tables; the totals show a placeholder (TODO(trade-total-string))");
        return "Items: " + count.ToString(CultureInfo.InvariantCulture) + " (placeholder)";
    }

    /// <summary>
    /// The hide (<c>gmSecureTradeUI::OnVisibilityChanged</c>, 11.6096 0x004CB060): the range watch stops, an open trade's negotiations close, and the window's lists and its items' trade states are reset (<c>Reset</c> 0x004CACF0).
    /// </summary>
    protected override void OnVisibilityChanged(bool shownNow)
    {
        base.OnVisibilityChanged(shownNow);
        if (shownNow || _context is not { } context)
        {
            return;
        }

        _rangeArmed = false;
        if (context.Session.State.Trade.IsOpen)
        {
            // The frames stay registered while the close is in flight: an unanswered close shows the window again (WatchHideClose).
            LastAction = context.Session.Actions.CloseTrade(ActionSource.Ui);
            _hideClose = LastAction;
            context.Manager.Services.Log.Info("retailui", "trade window: hidden while a trade is open: CloseTradeNegotiations " + LastAction.Summary);
        }
        else if (!_marksDirty)
        {
            UnregisterFrames();
        }

        ResetWindow();
    }

    /// <inheritdoc/>
    protected internal override void ListenToGlobalMessage(uint messageId, int data)
    {
        base.ListenToGlobalMessage(messageId, data);
        if (messageId != UiGlobalMessageIds.Frame || _context is not { } context)
        {
            return;
        }

        if (_marksDirty)
        {
            _marksDirty = false;
            UiTradeMarks.Sync(this, context.Session.State.TradeStates); // once a frame however many trade states changed
        }

        if (!Visible)
        {
            WatchHideClose(context);
            if (_hideClose is null && !Visible)
            {
                UnregisterFrames();
            }

            return;
        }

        var changed = SettlePending();
        if (_splitHandle is { IsCompleted: true })
        {
            // gmSecureTradeUI::RecvNotice_ServerSaysAttemptFailed (0x004CA4B0) forgets a split the server failed without a line; a split that succeeded is watched by its new stack.
            _splitHandle = null;
        }

        if (_rangeArmed && context.Session.State.Trade.IsOpen && Manager.Now >= _nextRangeCheck)
        {
            _nextRangeCheck = Manager.Now + SecureTradeRules.RangeCheckSeconds;
            CheckRange(context);
        }

        if (changed || ++_framesSinceRefresh >= RefreshFrames)
        {
            Redraw();
        }
    }

    /// <summary>
    /// The close a hide sent: ACE ignores it during the 0.5 s finalize (<c>HandleActionCloseTradeNegotiations</c> returns while <c>TradeTransferInProgress</c>) and answers nothing with the partner offline, so the trade can stay
    /// open. Retail's window then stays hidden over the open trade; Lifestone shows it again unless <see cref="UiRetailGlitches.TradeHiddenWhileOpen"/> restores retail.
    /// </summary>
    private void WatchHideClose(UiLoginContext context)
    {
        if (_hideClose is not { IsCompleted: true } close)
        {
            return;
        }

        _hideClose = null;
        if (close.Outcome is { Kind: ActionOutcomeKind.Confirmed } || !context.Session.State.Trade.IsOpen)
        {
            return;
        }

        if ((context.Manager.Services.RetailGlitches & UiRetailGlitches.TradeHiddenWhileOpen) != 0)
        {
            context.Manager.Services.Log.Info("retailui", "trade window: the close was not answered and the trade is still open; the window stays hidden (--retail-trade-hidden-while-open)");
            return;
        }

        context.Manager.Services.Log.Info("retailui", "trade window: the close was not answered (" + (close.Outcome?.Kind.ToString() ?? "none") + ") and the trade is still open: the window shows it again");
        Open();
    }

    /// <inheritdoc/>
    protected internal override UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.ButtonClick)
        {
            switch (message.ElementId)
            {
                case TradeButtonId:
                    PressTrade();
                    return UiListenResult.Handled;
                case ClearAllId:
                    PressClearAll();
                    return UiListenResult.Handled;
                case CloseButtonId:
                    _context?.Manager.Services.Log.Info("retailui", "trade window: closed by the player");
                    Close();
                    return UiListenResult.Handled;
            }
        }

        return base.ListenToElementMessage(message);
    }

    /// <summary>
    /// The trade button's click (<c>ListenToElementMessage</c> 0x004CBA70): the toggle has flipped the button before the click, so a highlighted button accepts (<c>AcceptTheTrade</c> 0x004CA600) and a normal one declines
    /// (<c>DeclineTheTrade</c> 0x004CA680).
    /// </summary>
    public ActionHandle? PressTrade()
    {
        if (_context is not { } context || _tradeButton is null || _tradeButton.Ghosted)
        {
            return null;
        }

        Presses++;
        ActionHandle handle;
        if (_tradeButton.Highlighted)
        {
            handle = context.Session.Actions.AcceptTrade(ActionSource.Ui);
            _acceptPending = handle;
            _declinePending = null;
        }
        else
        {
            handle = context.Session.Actions.DeclineTrade(ActionSource.Ui);
            _declinePending = handle;
            _acceptPending = null;
        }

        LastAction = handle;
        context.Manager.Services.Log.Info("retailui", "trade window: trade button: " + handle.Summary);
        Redraw();
        return handle;
    }

    /// <summary>Clear All: ResetTrade; the window changes nothing until the answer (<c>ClientTradeSystem::ResetTrade</c>).</summary>
    public ActionHandle? PressClearAll()
    {
        if (_context is not { } context)
        {
            return null;
        }

        Presses++;
        LastAction = context.Session.Actions.ResetTrade(ActionSource.Ui);
        context.Manager.Services.Log.Info("retailui", "trade window: Clear All: " + LastAction.Summary);
        return LastAction;
    }

    /// <inheritdoc/>
    protected internal override void OnDeleting()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions = [];
        UnregisterFrames();
        if (_context is not null && _selfList is not null)
        {
            _context.Manager.Input.Drag.UnregisterTarget(_selfList);
        }

        base.OnDeleting();
    }

    private bool SplitFirst(uint stack, int amount)
    {
        var context = _context!;
        var state = context.Session.State;
        if (!state.Objects.TryGet(stack, out var o))
        {
            return false;
        }

        // AcceptDragObject (0x004CB630): AttemptToPlaceInContainer from the stack's own container; with no room its own line, then the window's, and nothing is sent.
        var verdict = SecureTradeRules.SplitDestination(state, stack, amount, _pendingItems, context.Manager.Services.MaterialName);
        if (verdict.Kind != PlaceKind.Split)
        {
            if (verdict.Line is { } walkLine)
            {
                Spew(walkLine);
            }

            Spew(SecureTradeRules.CannotSplitLine);
            context.Manager.Services.Log.Info("retailui", "trade window: no container takes the split of " + Hex(stack) + ": " + (verdict.Line ?? "refused") + "; nothing was sent");
            return false;
        }

        var split = context.Session.Actions.SplitToContainer(stack, verdict.Target, verdict.Placement, amount, ActionSource.Ui);
        LastAction = split;
        if (split.Outcome is { Kind: ActionOutcomeKind.Refused })
        {
            Spew(SecureTradeRules.CannotSplitLine); // the Action API refused the split: one line, nothing watched
            return false;
        }

        _splitHandle = split;
        _splitWatch = (stack, o.WeenieClassOf(), amount);
        Spew(SecureTradeRules.SplittingLine(state, stack, context.Manager.Services.MaterialName));
        return true;
    }

    private void CheckRange(UiLoginContext context)
    {
        var trade = context.Session.State.Trade;
        var known = context.Session.State.Objects.TryGet(trade.Partner, out _);
        var distance = known ? context.Session.BodyDistance(trade.Partner) : null;
        if (known && distance is null)
        {
            context.Manager.LogOnce("trade:range-no-body", LogSeverity.Warning, "gmSecureTradeUI: the partner's or the player's body size is unknown, so the 5 m range watch cannot close the trade (TODO(trade-range-no-body)); the server's close still works");
        }

        if (!SecureTradeRules.ShouldClose(distance, known))
        {
            return;
        }

        RangeCloses++;
        _rangeArmed = false; // CPlayerSystem::CalculateObjectRangeChecks (0x005600D0) calls OnObjectRangeExit once, then drops the handler
        LastAction = context.Session.Actions.CloseTrade(ActionSource.Ui);
        context.Manager.Services.Log.Info(
            "retailui",
            "trade window: the partner left the range (OnObjectRangeExit): CloseTradeNegotiations " + LastAction.Summary,
            new LogField("partner", trade.Partner),
            new LogField("distance", distance?.ToString("0.00", CultureInfo.InvariantCulture) ?? "gone"));
        ResetWindow();
    }

    /// <summary>Settles the finished adds: a confirmed one is in the model's list now, a refused one loses its trade state (<c>RemoveAddedItem</c>). True when anything settled.</summary>
    private bool SettlePending()
    {
        var any = false;
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            var (item, handle) = _pending[i];
            if (!handle.IsCompleted)
            {
                continue;
            }

            _pending.RemoveAt(i);
            _pendingItems.Remove(item);
            any = true;
            if (handle.Outcome is not { Kind: ActionOutcomeKind.Confirmed })
            {
                ClearOwnState(item);
            }
        }

        if (_acceptPending is { IsCompleted: true })
        {
            _acceptPending = null;
            any = true;
        }

        if (_declinePending is { IsCompleted: true })
        {
            _declinePending = null;
            any = true;
        }

        return any;
    }

    /// <summary><c>gmSecureTradeUI::Reset</c> (0x004CACF0) and <c>FlushTradeLists</c> (0x004CA6B0): the window's own items lose their trade state, the pending adds and the split watch are dropped, the lists empty.</summary>
    private void ResetWindow()
    {
        foreach (var item in _ownStates.ToArray())
        {
            ClearOwnState(item);
        }

        _pending.Clear();
        _pendingItems.Clear();
        _splitWatch = null;
        _splitHandle = null;
        _acceptPending = null;
        _declinePending = null;
        _partnerList?.FlushItems();
        _selfList?.FlushItems();
        _selfList?.UpdateEmptySlots();
    }

    private void ClearOwnState(uint item)
    {
        if (_ownStates.Remove(item))
        {
            _context?.Session.Actions.SetTradeState(item, 0, ActionSource.Ui);
        }
    }

    private int Fill(UiItemList? list, List<uint> items)
    {
        if (list is null || _context is null)
        {
            return items.Count;
        }

        var objects = _context.Session.State.Objects;
        var shown = 0;
        foreach (var guid in items)
        {
            if (!objects.TryGet(guid, out var item))
            {
                continue; // drawn when its CreateObject arrives (ACE's TrackObject sends it before the add)
            }

            if ((shown >= list.CellCount && !list.EnsureCells(shown + 1)) || list.CellAt(shown) is not { } cell)
            {
                break;
            }

            cell.ShowItem(guid, GameInventoryPage.IconOf(item));
            shown++;
        }

        for (var i = list.CellCount - 1; i >= shown; i--)
        {
            if (list.CellAt(i) is { IsEmpty: false } leftover)
            {
                leftover.Clear();
            }
        }

        list.UpdateEmptySlots();
        return items.Count;
    }

    /// <summary>Puts the trade button in <paramref name="target"/> (Ghosted, Highlight or Normal) through the toggle button's own state rule.</summary>
    private void ApplyButton(uint target)
    {
        var button = _tradeButton;
        if (button is null)
        {
            return;
        }

        if (target == UiStateIds.Ghosted)
        {
            if (button.Highlighted)
            {
                button.SetState(UiStateIds.Normal);
            }

            if (!button.Ghosted)
            {
                button.SetState(UiStateIds.Ghosted);
            }

            return;
        }

        for (var i = 0; i < 2 && button.Ghosted; i++)
        {
            button.SetState(UiStateIds.Normal);
        }

        if (target == UiStateIds.Highlight && !button.Highlighted)
        {
            button.SetState(UiStateIds.Highlight);
        }
        else if (target == UiStateIds.Normal && button.Highlighted)
        {
            button.SetState(UiStateIds.Normal);
        }
    }

    private void OnRegistered(in TradeRegistered registered)
    {
        Open();
        if (_attemptPair is { } pair)
        {
            _attemptPair = null;
            if (pair.Player == registered.Partner)
            {
                OfferForDummies(pair.Item); // ClientTradeSystem::Handle_Trade__Recv_RegisterTrade (0x0056EE00): AttemptToTradeItem again, so the drag that asked for the trade lands in it
            }
        }
    }

    private void OnItemAdded(in TradeItemAdded added)
    {
        if (added.Mine && _context is { } context && _ownStates.Add(added.Item))
        {
            context.Session.Actions.SetTradeState(added.Item, 1, ActionSource.Ui); // AddMyItem: an item not shown yet is inserted with trade state 1
        }

        Redraw();
    }

    private void OnItemRemoved(in TradeItemRemoved removed)
    {
        if (removed.Mine)
        {
            ClearOwnState(removed.Item);
        }

        Redraw();
    }

    private void OnAnswer() => Redraw();

    private void OnFlushed()
    {
        foreach (var item in _ownStates.ToArray())
        {
            ClearOwnState(item);
        }

        _pending.Clear();
        _pendingItems.Clear();
        _splitWatch = null;
        if (!Visible && _hideClose is null && Trade is { IsOpen: true } && _context is { } context && (context.Manager.Services.RetailGlitches & UiRetailGlitches.TradeHiddenWhileOpen) == 0)
        {
            // A reset of a trade still open while no close is in flight: the window shows it (retail's RecvNotice_ResetTrade 0x004CB260 only resets the hidden window).
            context.Manager.Services.Log.Info("retailui", "trade window: a reset of the open trade while the window was hidden: it shows again");
            Open();
            return;
        }

        Redraw();
    }

    private void OnFailed(in TradeFailed failed)
    {
        ClearOwnState(failed.Item);
        var item = failed.Item;
        _pending.RemoveAll(p => p.Item == item);
        _pendingItems.Remove(item);
        Redraw();
    }

    private void OnClosed(in TradeClosed closed)
    {
        _attemptPair = null;
        if (!Visible)
        {
            ResetWindow();
            return;
        }

        if (_context is { } context && (context.Manager.Services.RetailGlitches & UiRetailGlitches.TradeCloseStaysOpen) != 0)
        {
            // gmSecureTradeUI::RecvNotice_CloseTrade (0x004CB140): Reset, then the partner's name emptied; the window stays.
            ResetWindow();
            _serverClosed = true;
            Redraw();
            return;
        }

        SetVisible(false); // the trade is closed, so the hide sends nothing
        (Parent as UiFloatyEnvPanel)?.UpdateVisibility();
    }

    private void OnTradeStateChanged(in TradeStateChanged changed)
    {
        _marksDirty = true;
        RegisterFrames(); // the next frame syncs every cell once, shown or hidden
    }

    private void OnObjectCreated(in ObjectCreated created)
    {
        if (_context is not { } context)
        {
            return;
        }

        if (_splitWatch is { } watch && created.Guid != watch.Stack && context.Session.State.Objects.TryGet(created.Guid, out var o)
            && o.WeenieClassOf() == watch.Wcid && o.StackSizeOr1() == watch.Amount)
        {
            // gmSecureTradeUI::ItemAttributesChanged (11.4186 0x004CA9D0): the new stack of the split's class and size is added.
            _splitWatch = null;
            OfferDrop(created.Guid);
            return;
        }

        if (Visible && context.Session.State.Trade is { IsOpen: true } trade && (created.Guid == trade.Partner || trade.Holds(created.Guid)))
        {
            Redraw();
        }
    }

    private void OnInventoryFailed(in InventoryFailed failed)
    {
        if (_splitWatch is not null)
        {
            _splitWatch = null; // RecvNotice_ServerSaysAttemptFailed (0x004CA4B0): any failure forgets the pending split, whatever item it names
            _splitHandle = null;
        }
    }

    private void OnExamined(UiItemList list, UiItem cell)
    {
        if (_context is { } context && cell.ItemId != 0)
        {
            GameExaminePanel.Of(context)?.Open(cell.ItemId);
        }
    }

    private void Spew(string text) => _context?.Notices?.DisplayStringInfo(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromLiteral(text));

    private string NameOf(uint item) => _context is { } c && c.Session.State.Objects.TryGet(item, out var o) ? o.Name : string.Empty;

    private static string Hex(uint guid) => "0x" + guid.ToString("X8", CultureInfo.InvariantCulture);

    private static void SetText(UiTextElement? element, ref string shown, string text)
    {
        if (shown == text)
        {
            return;
        }

        shown = text;
        element?.SetText(text);
    }

    private void RegisterFrames()
    {
        if (!_frameRegistered)
        {
            _frameRegistered = true;
            Manager.RegisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
        }
    }

    private void UnregisterFrames()
    {
        if (_frameRegistered)
        {
            _frameRegistered = false;
            Manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
        }
    }

    /// <summary>
    /// The player's list as a drop target (<c>HandleDropRelease</c> 0x004CBA00 and <c>OnItemListDragOver</c> 0x004CB570): an item the player carries and has not listed, no spell and no alias drag (a shortcut, vendor or
    /// salvage list's, the trade lists' own included), which retail ignores without a line; the cell under the pointer shows accept or reject.
    /// </summary>
    private sealed class TradeDrop(GameSecureTradePanel panel) : IUiDropTarget
    {
        /// <inheritdoc/>
        public bool HighlightsCell => true;

        /// <inheritdoc/>
        public bool Accepts(in UiDragPayload drag, UiItem? cell) =>
            panel.Visible && panel._context is { } context && context.Session.State.Trade.IsOpen && drag.SpellId == 0 && !IsAlias(drag.SourceList)
            && !ReferenceEquals(drag.SourceList, panel._selfList) && !ReferenceEquals(drag.SourceList, panel._partnerList)
            && SecureTradeRules.Acceptable(context.Session.State, drag.ItemId, panel._pendingItems) == TradeDropVerdict.Ok;

        /// <inheritdoc/>
        public string? Refusal(in UiDragPayload drag, UiItem? cell)
        {
            if (drag.SpellId != 0 || IsAlias(drag.SourceList))
            {
                return "the trade window ignores a spell or an alias drag (a shortcut, vendor, salvage or trade list's) without a line";
            }

            if (panel._context is { } context && SecureTradeRules.Acceptable(context.Session.State, drag.ItemId, panel._pendingItems) == TradeDropVerdict.NotCarried)
            {
                panel.Spew(TradeState.NotCarriedLine);
                return TradeState.NotCarriedLine;
            }

            return "the trade window takes an item the player carries and has not offered, while a trade is open";
        }

        /// <inheritdoc/>
        public void Drop(in UiDragPayload drag, UiItem? cell)
        {
            // gmSecureTradeUI::AcceptDragObject (0x004CB630): the drag's split (GenItemHolder::splitSize, UiDragPayload.Amount); a part of the stack is split into a pack first.
            panel.OfferDrop(drag.ItemId, drag.Amount > 0 ? drag.Amount : null);
        }

        private static bool IsAlias(UiItemList? list) => IsAliasList(list);
    }
}

/// <summary>
/// The trade marks of every item cell (shared with the salvage window): each <see cref="UiItem"/> under a root shows its trade mark while its object's client trade state is not 0 (<see cref="GameState.TradeStates"/>;
/// <c>UIElement_UIItem::UIItem_Update</c> 11.6096 0x004E2E60). One picture of the state for every cell, so the trade and salvage windows never clear each other's marks.
/// </summary>
public static class UiTradeMarks
{
    /// <summary>Marks every cell of the tree <paramref name="from"/> belongs to from <paramref name="states"/>. Allocation-free.</summary>
    public static void Sync(UiElement from, ItemTradeStates states)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(states);
        var root = from;
        while (root.Parent is { } up)
        {
            root = up;
        }

        Mark(root, states);
    }

    private static void Mark(UiElement element, ItemTradeStates states)
    {
        if (element is UiItem cell)
        {
            cell.SetTradeState(cell.ItemId != 0 && states.Get(cell.ItemId) != 0);
            return;
        }

        var children = element.Children;
        for (var i = 0; i < children.Count; i++)
        {
            Mark(children[i], states);
        }
    }
}

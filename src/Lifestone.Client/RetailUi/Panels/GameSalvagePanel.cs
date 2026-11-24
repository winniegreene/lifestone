using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What <see cref="GameSalvagePanel.TryAdd"/> did with an item.</summary>
public enum SalvageAdd
{
    /// <summary>The item was listed.</summary>
    Added,

    /// <summary>The item holds items: its contents were offered one by one ("Adding contents of ...").</summary>
    Contents,

    /// <summary>The player does not own the item ("You can only salvage items that you own!" on a release).</summary>
    NotOwned,

    /// <summary>The item is listed already.</summary>
    AlreadyListed,

    /// <summary><c>gmSalvageUI::IsItemSuitable</c> refused it (material, Structure, another material, retained).</summary>
    NotSuitable,

    /// <summary>The client knows no such object.</summary>
    NoObject,

    /// <summary>The window is closed (no salvage tool).</summary>
    Closed,

    /// <summary>The fix: the item is worn or wielded, and ACE salvages only items in the packs (<c>Container.GetInventoryItem</c>); <see cref="UiRetailGlitches.SalvageList"/> lists it as retail does.</summary>
    Worn,
}

/// <summary>
/// The salvage window (docs/retail-ui.md section 23.20): <c>gmSalvageUI</c> (class 0x10000011, window 0x1000005E of the gameplay layout, panel id 0x13) in the environment floaty <c>gmFloatyEnvPanelUI</c>. A use of a
/// salvage tool (the Ust) opens it (<see cref="SalvagePanelOpened"/>; retail's <c>RecvNotice_OpenSalvagePanel</c>, 11.6096 0x004CC090); items dragged from the packs are listed (<c>OnItemListDragOver</c> 0x004CC330,
/// <c>HandleDropRelease</c> 0x004CC3C0, <c>DragItemAcceptable</c> 0x004CC240, <c>AddNewItem</c> 0x004CC020, <c>_AddContainedItems</c> 0x004CC0E0, <c>_AddItem</c> 0x004CBEC0, <c>IsItemSuitable</c> 0x004CBC30); a double click or a drag out
/// removes one (<c>ListenToElementMessage</c> 0x004CC540, <c>RecvNotice_ItemListBeginDrag</c> 0x004CBE10, <c>RemoveItem</c> 0x004CBBC0); the Salvage button sends the list (<c>Salvage</c> 0x004CC430: GameAction 0x027D) and the window stays open;
/// the close button hides it (<c>OnVisibilityChanged</c> 0x004CC060, <c>CloseSalvagePanel</c> 0x004CBFD0). The result event (GameEvent 0x02B4) writes retail's chat lines whether the window shows or not (<see cref="SalvageText"/>).
/// </summary>
/// <remarks>
/// <para><b>The trade state.</b> Each listed item's trade state is 1 (<see cref="IActionApi.SetTradeState"/>, retail's <c>ACCWeenieObject::SetTradeState</c> 0x0058CF70): its cells everywhere show the trade mark
/// (<see cref="UiItem.SetTradeState"/>, swept from <see cref="GameState.TradeStates"/> on every frame the store changes, whether the window shows or not, so a secure trade's states are drawn too), and the Action API refuses to drop,
/// give, merge or use it, or to move anything into it (<see cref="TradeLockText"/>); the refusal's line is written on the spew box (<see cref="ItemRefusalLine"/>). Open, Close and Salvage clear the states this window set.</para>
/// <para><b>A drag out of the list is a removal only.</b> The list is an alias list (property 0x10000014): its drags carry retail's DropItemFlags 8, which every drop target refuses, so the window owns the drag
/// (<see cref="IUiDragSourceOwner"/>): the item leaves the list when the drag begins and the release does nothing anywhere. A drag that began in the hotbar, a vendor list or this list is refused with no accept state
/// (<see cref="IUiDropTarget.ShowsAnswerFor"/>), and a release of an item the player does not own says so (<see cref="IUiDropTarget.Refused"/>).</para>
/// <para><b>Fixes</b> (<see cref="UiRetailGlitches.SalvageList"/> restores retail's): the window's material follows the first item still listed (retail keeps the first item's until the list is empty, which shows when SalvageMultiple
/// is turned off while two materials are listed); and the list holds only items in the packs, which ACE salvages: a worn item is not listed, and one that leaves the packs (taken by the server, or wielded) leaves the list at the
/// next sweep (retail lists and sends both; ACE skips them in silence).</para>
/// <para><b>Named unknowns</b> (logged once): <c>TODO(salvage-open-address)</c> <c>OpenSalvagePanel</c>'s 11.6096 address is inferred (0x004CBF70: its neighbours moved by 0xBF0); <c>TODO(salvage-add-notice-sender)</c> no sender of the add
/// and remove notices is in the decompile; <c>TODO(salvage-floaty-stack)</c> retail's floaty shows one panel at a time through a stack whose address is unknown, so the window closes when another panel window of the floaty shows.</para>
/// </remarks>
public sealed class GameSalvagePanel : UiElement, IUiDragSourceOwner
{
    /// <summary>The retail class id (<c>gmSalvageUI</c>).</summary>
    public const uint RetailClassId = 0x10000011;

    /// <summary>The window's element id in the gameplay layout (inside <see cref="UiFloatyEnvPanel"/>).</summary>
    public const uint WindowId = 0x1000005E;

    /// <summary>The layout the window's parts come from.</summary>
    public const uint LayoutId = 0x2100000C;

    /// <summary>The salvage list (an alias list: property 0x10000014).</summary>
    public const uint ListId = 0x10000074;

    /// <summary>The list's scroll bar.</summary>
    public const uint ScrollBarId = 0x10000075;

    /// <summary>The Salvage button.</summary>
    public const uint SalvageButtonId = 0x10000076;

    /// <summary>The fixed text over the list (retail never changes it).</summary>
    public const uint TitleTextId = 0x10000077;

    /// <summary>The close button.</summary>
    public const uint CloseButtonId = 0x10000078;

    /// <summary>The window's panel id (property 0x10000029).</summary>
    public const uint PanelId = 0x13;

    /// <summary>The list property that makes a list the salvage list (<c>UIElement_ItemList::InitItemList</c> reads it as <c>salvageList</c>; DropItemFlags 8).</summary>
    public const uint SalvageListProperty = 0x10000014;

    /// <summary>The list property of the shortcut bar's lists (DropItemFlags 4).</summary>
    public const uint ShortcutListProperty = 0x10000012;

    /// <summary>The list property of a vendor's lists (DropItemFlags 2).</summary>
    public const uint VendorListProperty = 0x10000013;

    /// <summary>The frames between two sweeps (the trade marks and the stale-item rule) while the window shows: Lifestone's period, as the guardian window's.</summary>
    public const int RefreshFrames = 15;

    private readonly List<uint> _items = new(16);
    private readonly HashSet<UiElement> _othersAtOpen = [];
    private UiLoginContext? _context;
    private UiItemList? _list;
    private UiButton? _button;
    private IDisposable[] _subscriptions = [];
    private uint _tool;
    private uint _material;
    private bool _initialized;
    private bool _frameRegistered;
    private bool _closing;
    private int _framesSinceSweep;
    private long _sweptRevision = -1;
    private uint _dragRemoved;

    /// <summary>The window of <paramref name="init"/>.</summary>
    public GameSalvagePanel(in UiElementInit init)
        : base(init)
    {
    }

    /// <summary>The salvage tool the window shows (0 while it is closed).</summary>
    public uint ShownTool => Visible ? _tool : 0;

    /// <summary>The listed items, in list order.</summary>
    public IReadOnlyList<uint> Items => _items;

    /// <summary>The window's material (0: none yet).</summary>
    public uint Material => _material;

    /// <summary>True while the Salvage button is ghosted.</summary>
    public bool ButtonGhosted => _button?.Ghosted ?? true;

    /// <summary>The salvage list (a test reads its cells).</summary>
    public UiItemList? List => _list;

    /// <summary>The list's drop target (a test asks it directly), or null before <see cref="Attach"/>.</summary>
    public IUiDropTarget? ListTarget { get; private set; }

    /// <summary>The last Salvage the button sent, or null.</summary>
    public ActionHandle? LastSalvage { get; private set; }

    /// <summary>How many times the window opened.</summary>
    public int Opens { get; private set; }

    /// <summary>How many Salvage presses sent.</summary>
    public int Presses { get; private set; }

    /// <summary>How many releases on the list were refused.</summary>
    public int Refusals { get; private set; }

    /// <summary>The result lines written so far (the last event's).</summary>
    public IReadOnlyList<string> LastResultLines { get; private set; } = [];

    private bool RetailList => (Manager.Services.RetailGlitches & UiRetailGlitches.SalvageList) != 0;

    /// <summary>The parts are found by id; the layout shows the window by default, so it hides itself (the floaty follows).</summary>
    protected internal override void PostInit()
    {
        base.PostInit();
        _list = GetChildRecursive(ListId) as UiItemList;
        _button = GetChildRecursive(SalvageButtonId) as UiButton;
        if (_list is not null)
        {
            _list.DragSource = !_list.TryGetBoolProperty(0x10000016, out var drags) || drags; // ItemList_BeginDrag (0x004E3F60) reads 0x10000016 first
            _list.ItemActivated += OnListActivated; // a double click removes; the list's own select and examine stay (no use in this list)
        }

        Ghost(true);
        SetVisible(false);
        (Parent as UiFloatyEnvPanel)?.UpdateVisibility();
        _initialized = true;
    }

    /// <summary>Hands the window the session: it follows the open notice and the result event, and takes drops on its list.</summary>
    public void Attach(UiLoginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        foreach (var earlier in _subscriptions)
        {
            earlier.Dispose();
        }

        var events = context.Session.Events;
        _subscriptions =
        [
            events.Subscribe<SalvagePanelOpened>(OnOpened),
            events.Subscribe<SalvageResultsReceived>(OnResults),
            events.Subscribe<ItemRefusalLine>(OnRefusalLine),
        ];
        var log = context.Manager.Services.Log;
        if (_list is null || _button is null || GetChildRecursive(CloseButtonId) is not UiButton)
        {
            log.Error(UiElementManager.Category, "gmSalvageUI: the window lacks its list, its Salvage button or its close button; it cannot list or salvage (TODO(salvage-window-missing))");
        }

        if (_list is not null)
        {
            ListTarget = new SalvageDrop(this);
            context.Manager.Input.Drag.RegisterTarget(_list, ListTarget);
            context.Manager.Input.Drag.RegisterSourceOwner(_list, this);
        }

        RegisterFrames(); // the trade-mark sweep runs while the window is hidden too

        Manager.LogOnce(
            "salvage:notes",
            LogSeverity.Info,
            "gmSalvageUI: TODO(salvage-open-address) OpenSalvagePanel's 11.6096 address is inferred (0x004CBF70); TODO(salvage-add-notice-sender) no sender of the add and remove notices is in the decompile, the window's own drop and double click reach them");
    }

    /// <summary><c>OpenSalvagePanel</c>: the tool is kept, the list emptied (the trade states cleared), the material forgotten, the button ghosted, and the window shows over the floaty's other windows.</summary>
    public void Open(uint tool)
    {
        ClearAllTradeStates();
        _items.Clear();
        _list?.FlushItems();
        _material = 0;
        _tool = tool;
        Ghost(true);
        _othersAtOpen.Clear();
        if (Parent is { } floaty)
        {
            foreach (var sibling in floaty.Children)
            {
                if (!ReferenceEquals(sibling, this) && sibling.Visible)
                {
                    _othersAtOpen.Add(sibling);
                }
            }

            floaty.BringToFront(this);
        }

        SetVisible(true);
        (Parent as UiFloatyEnvPanel)?.UpdateVisibility();
        RegisterFrames();
        Redraw();
        Opens++;
        _context?.Manager.Services.Log.Info("retailui", $"salvage window: opened for the tool 0x{tool:X8}");
    }

    /// <summary>The close button: the window hides, which closes it (<c>CloseSalvagePanel</c>).</summary>
    public void Close()
    {
        if (Visible)
        {
            SetVisible(false); // OnVisibilityChanged closes the panel
            (Parent as UiFloatyEnvPanel)?.UpdateVisibility();
        }
        else
        {
            ClosePanel();
        }
    }

    /// <summary>
    /// A release of <paramref name="item"/> on the list, or a container's contents (<c>DragItemAcceptable</c> then <c>AddNewItem</c>). <paramref name="silent"/> is the drag-over's question (no line); a release says
    /// "You can only salvage items that you own!" for an item the player does not own.
    /// </summary>
    public SalvageAdd TryAdd(uint item, bool silent = false)
    {
        var verdict = Acceptable(item);
        if (verdict == SalvageAdd.NotOwned && !silent)
        {
            Spew(SalvageText.NotOwned);
        }

        if (verdict != SalvageAdd.Added || silent)
        {
            if (!silent && verdict != SalvageAdd.Added)
            {
                Refusals++;
                _context?.Manager.Services.Log.Info("retailui", $"salvage window: 0x{item:X8} not added: {verdict}");
            }

            return verdict;
        }

        return AddNewItem(item);
    }

    /// <summary><c>DragItemAcceptable</c> without its line: no object, not owned, already listed, a container that holds items (acceptable), else <see cref="SalvageRules.IsSuitable"/>. Allocation-free.</summary>
    public SalvageAdd Acceptable(uint item)
    {
        if (_context is not { } context || _tool == 0 || !Visible)
        {
            return SalvageAdd.Closed;
        }

        var state = context.Session.State;
        if (item == 0 || !state.Objects.TryGet(item, out var obj))
        {
            return SalvageAdd.NoObject;
        }

        if (!state.Self.Inventory.Contains(item))
        {
            return SalvageAdd.NotOwned;
        }

        if (!RetailList && state.Self.Inventory.Find(item).Kind == InventoryPlaceKind.Equipped)
        {
            return SalvageAdd.Worn;
        }

        if (_items.Contains(item))
        {
            return SalvageAdd.AlreadyListed;
        }

        if (state.Self.Inventory.ItemsIn(item).Count > 0)
        {
            return SalvageAdd.Added;
        }

        return SalvageRules.IsSuitable(obj, _material, SalvageRules.SalvageMultiple(state.Self.Qualities)) ? SalvageAdd.Added : SalvageAdd.NotSuitable;
    }

    /// <summary><c>RemoveItem</c>: the item's trade state goes to 0 and it leaves the list; an empty list forgets the material and ghosts the button. True when it was listed.</summary>
    public bool RemoveItem(uint item)
    {
        if (!_items.Remove(item))
        {
            return false;
        }

        SetTradeState(item, 0);
        if (_items.Count == 0)
        {
            _material = 0;
            Ghost(true);
        }
        else if (!RetailList && _context is { } context)
        {
            _material = context.Session.State.Objects.TryGet(_items[0], out var first) ? SalvageRules.MaterialOf(first) : 0; // the fix: the material follows the first item still listed
        }

        Redraw();
        return true;
    }

    /// <summary>The Salvage button (<c>Salvage</c>): the ids from the last listed to the first go out as GameAction 0x027D, the trade states clear, the list empties and the button ghosts; the window stays open. Null when there is nothing to send.</summary>
    public ActionHandle? PressSalvage()
    {
        if (_context is not { } context || _tool == 0 || _items.Count == 0 || ButtonGhosted)
        {
            return null;
        }

        var ids = new uint[_items.Count];
        for (var i = 0; i < ids.Length; i++)
        {
            ids[i] = _items[_items.Count - 1 - i];
        }

        ClearAllTradeStates();
        var handle = context.Session.Actions.Salvage(_tool, ids, ActionSource.Ui);
        _items.Clear();
        _list?.FlushItems();
        _material = 0;
        Ghost(true);
        Redraw();
        Presses++;
        LastSalvage = handle;
        context.Manager.Services.Log.Info("retailui", "salvage window: Salvage pressed: " + handle.Summary + (handle.Outcome is { } o ? " (" + o.Kind + ": " + o.Detail + ")" : string.Empty));
        return handle;
    }

    /// <summary>Writes the result lines of <paramref name="results"/> to the chat as retail's handler does (text type 0), whether the window shows or not.</summary>
    public void WriteResultLines(SalvageResults results)
    {
        ArgumentNullException.ThrowIfNull(results);
        if (_context is not { } context)
        {
            return;
        }

        // Handle_Inventory__Recv_SalvageOperationsResultData (0x005663C0) asks IsSquelched(0, "", 0x19) first and writes nothing when the type is squelched (only the global squelches can hold it: no speaker).
        if (context.Session.State.Squelches.IsSquelched(0, string.Empty, SalvageText.SalvagingTextType))
        {
            LastResultLines = [];
            context.Manager.Services.Log.Info("retailui", "salvage result lines: text type 0x19 is squelched; nothing is written");
            return;
        }

        foreach (var line in results.Results)
        {
            if (SalvageText.IsTwoPlaceTie(line.Workmanship))
            {
                Manager.LogOnce("salvage:ws-tie", LogSeverity.Warning, "gmSalvageUI: TODO(salvage-ws-tie) a workmanship lies halfway between two values of two places (" + line.Workmanship.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "): it is rounded by .NET's F2; the tie rule of retail's %.2lf is not read");
            }
        }

        var objects = context.Session.State.Objects;
        var lines = SalvageText.ResultLines(
            results,
            Manager.Services.MaterialName,
            g => objects.TryGet(g, out var o) ? o.Name : null);
        LastResultLines = lines;
        foreach (var line in lines)
        {
            context.Notices?.DisplayStringInfo(SalvageText.ResultTextType, UiStringRef.FromLiteral(line));
            context.Manager.Services.Log.Info("retailui", "salvage result line: " + line);
        }
    }

    /// <inheritdoc/>
    public bool OwnsTarget(IUiDropTarget? target) => false; // DropItemFlags 8: no target takes a drag from the salvage list, this list included

    /// <inheritdoc/>
    public void DragReleasedAway(in UiDragPayload drag, IUiDropTarget? target)
    {
        if (RemoveItem(drag.ItemId))
        {
            _context?.Manager.Services.Log.Info("retailui", $"salvage window: 0x{drag.ItemId:X8} dragged out of the list (removed; the release does nothing)");
        }
    }

    /// <summary>Hidden after the window was made: the panel closes (<c>OnVisibilityChanged</c> then <c>CloseSalvagePanel</c>).</summary>
    protected override void OnVisibilityChanged(bool shownNow)
    {
        base.OnVisibilityChanged(shownNow);
        if (!shownNow && _initialized)
        {
            ClosePanel();
        }
    }

    /// <summary>
    /// The frame: the trade marks follow the store whenever it changes (and every <see cref="RefreshFrames"/> frames while a state is set, for cells drawn since), shown or not. While the window shows, a drag that began from the
    /// list removes its item, another window of the floaty showing closes this one, and the sweep applies the stale-item rule.
    /// </summary>
    protected internal override void ListenToGlobalMessage(uint messageId, int data)
    {
        base.ListenToGlobalMessage(messageId, data);
        if (messageId != UiGlobalMessageIds.Frame || _context is not { } context)
        {
            return;
        }

        if (Visible && !WindowFrame())
        {
            return;
        }

        var states = context.Session.State.TradeStates;
        if (_framesSinceSweep < RefreshFrames)
        {
            _framesSinceSweep++;
        }

        if (states.Revision != _sweptRevision || (_framesSinceSweep >= RefreshFrames && (states.Count > 0 || Visible)))
        {
            Sweep();
        }
    }

    /// <summary>The shown window's share of the frame; false when the window closed.</summary>
    private bool WindowFrame()
    {
        var drag = Manager.Input.Drag;
        if (drag.Phase == UiDragPhase.Dragging && drag.Source is { } source && IsListCell(source))
        {
            if (_dragRemoved != drag.ItemId && RemoveItem(drag.ItemId))
            {
                _context?.Manager.Services.Log.Info("retailui", $"salvage window: 0x{drag.ItemId:X8} removed as its drag began (RecvNotice_ItemListBeginDrag)");
            }

            _dragRemoved = drag.ItemId;
        }
        else if (drag.Phase != UiDragPhase.Dragging)
        {
            _dragRemoved = 0;
        }

        if (Parent is { } floaty)
        {
            var children = floaty.Children;
            for (var i = 0; i < children.Count; i++)
            {
                var sibling = children[i];
                if (!ReferenceEquals(sibling, this) && sibling.Visible && !_othersAtOpen.Contains(sibling) && sibling.TryGetEnumProperty(UiPropertyIds.ElementPanelId, out var id) && id != 0)
                {
                    Manager.LogOnce("salvage:floaty-stack", LogSeverity.Warning, "gmSalvageUI: TODO(salvage-floaty-stack) another window of the environment floaty showed: the salvage window closes (retail's floaty shows one panel at a time through its remembered-panel stack, address unknown)");
                    Close();
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>The buttons: Salvage and close.</summary>
    protected internal override UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.ButtonClick)
        {
            switch (message.ElementId)
            {
                case SalvageButtonId:
                    PressSalvage();
                    return UiListenResult.Handled;
                case CloseButtonId:
                    _context?.Manager.Services.Log.Info("retailui", "salvage window: closed by the player");
                    Close();
                    return UiListenResult.Handled;
            }
        }

        return base.ListenToElementMessage(message);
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
        if (_list is not null && _context is not null)
        {
            _context.Manager.Input.Drag.UnregisterTarget(_list);
            _context.Manager.Input.Drag.UnregisterSourceOwner(_list);
        }

        base.OnDeleting();
    }

    /// <summary>The trade marks of every item cell in the UI from <see cref="GameState.TradeStates"/>, and the stale-item rule while the window shows.</summary>
    public void Sweep()
    {
        _framesSinceSweep = 0;
        if (_context is not { } context)
        {
            return;
        }

        if (Visible && !RetailList)
        {
            var inventory = context.Session.State.Self.Inventory;
            for (var i = _items.Count - 1; i >= 0; i--)
            {
                var item = _items[i];
                var place = inventory.Find(item);
                if (!place.Held || place.Kind == InventoryPlaceKind.Equipped)
                {
                    context.Manager.Services.Log.Info("retailui", $"salvage window: 0x{item:X8} is no longer in the packs ({(place.Held ? "wielded" : "not held")}): it leaves the list (the fix; --retail-salvage-list keeps it)");
                    RemoveItem(item);
                }
            }
        }

        Mark();
    }

    /// <summary>The trade marks of every item cell in the UI from <see cref="GameState.TradeStates"/> (retail's <c>SetTradeState</c> re-draws every cell of the object).</summary>
    public void Mark()
    {
        if (_context is not { } context)
        {
            return;
        }

        UiTradeMarks.Sync(this, context.Session.State.TradeStates); // the sweep the trade window shares (GameSecureTradePanel.cs)
        _sweptRevision = context.Session.State.TradeStates.Revision;
    }

    private SalvageAdd AddNewItem(uint item)
    {
        var inventory = _context!.Session.State.Self.Inventory;
        if (inventory.ItemsIn(item).Count > 0)
        {
            AddContainedItems(item);
            Redraw();
            return SalvageAdd.Contents;
        }

        var added = AddItem(item);
        Redraw();
        return added ? SalvageAdd.Added : SalvageAdd.NotSuitable;
    }

    private void AddContainedItems(uint container)
    {
        var state = _context!.Session.State;
        var name = state.Objects.TryGet(container, out var c) ? c.Name : string.Empty;
        Spew(SalvageText.AddingContents(name));
        var contents = SalvageRules.ContainedItems(state, container).Select(static e => e.Guid).ToArray();
        foreach (var guid in contents)
        {
            if (!state.Objects.TryGet(guid, out _))
            {
                continue;
            }

            if (state.Self.Inventory.ItemsIn(guid).Count > 0)
            {
                AddContainedItems(guid);
            }
            else
            {
                AddItem(guid);
            }
        }
    }

    /// <summary><c>_AddItem</c>: refused silently when listed already or unsuitable; else the trade state is 1, the id is appended, and the first item sets the material and ungrays the button.</summary>
    private bool AddItem(uint item)
    {
        var state = _context!.Session.State;
        if (_items.Contains(item) || !state.Objects.TryGet(item, out var obj) || !SalvageRules.IsSuitable(obj, _material, SalvageRules.SalvageMultiple(state.Self.Qualities)))
        {
            return false;
        }

        SetTradeState(item, ItemTradeStates.Trading);
        _items.Add(item);
        if (_items.Count == 1)
        {
            _material = SalvageRules.MaterialOf(obj);
            Ghost(false);
        }

        _context.Manager.Services.Log.Info("retailui", $"salvage window: listed 0x{item:X8} (material {SalvageRules.MaterialOf(obj)}; the window's {_material})");
        return true;
    }

    /// <summary><c>CloseSalvagePanel</c>: the tool goes, every trade state the window set clears, the list empties, the material is forgotten and the button ghosts.</summary>
    private void ClosePanel()
    {
        if (_closing)
        {
            return;
        }

        _closing = true;
        try
        {
            var had = _tool != 0 || _items.Count > 0;
            _tool = 0;
            ClearAllTradeStates();
            _items.Clear();
            _list?.FlushItems();
            _material = 0;
            Ghost(true);
            _othersAtOpen.Clear();
            if (had)
            {
                Mark();
                _context?.Manager.Services.Log.Info("retailui", "salvage window: closed (CloseSalvagePanel)");
            }
        }
        finally
        {
            _closing = false;
        }
    }

    private void ClearAllTradeStates()
    {
        foreach (var item in _items)
        {
            SetTradeState(item, 0);
        }
    }

    private void SetTradeState(uint item, int state) => _context?.Session.Actions.SetTradeState(item, state, ActionSource.Ui);

    private void Spew(string line) => _context?.Notices?.DisplayStringInfo(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromLiteral(line));

    /// <summary>Draws the listed items in order and clears the rest of the cells (the list keeps one empty slot to drop on: property 0x10000017).</summary>
    private void Redraw()
    {
        if (_list is null || _context is null)
        {
            return;
        }

        var objects = _context.Session.State.Objects;
        var shown = 0;
        foreach (var guid in _items)
        {
            if (!objects.TryGet(guid, out var obj))
            {
                continue;
            }

            if ((shown >= _list.CellCount && !_list.EnsureCells(shown + 1)) || _list.CellAt(shown) is not { } cell)
            {
                break;
            }

            cell.ShowItem(guid, GameInventoryPage.IconOf(obj));
            shown++;
        }

        for (var i = _list.CellCount - 1; i >= shown; i--)
        {
            if (_list.CellAt(i) is { IsEmpty: false } leftover)
            {
                leftover.Clear();
            }
        }

        _list.UpdateEmptySlots();
        Mark();
    }

    private bool IsListCell(UiElement element)
    {
        for (var e = element.Parent; e is not null; e = e.Parent)
        {
            if (ReferenceEquals(e, _list))
            {
                return true;
            }
        }

        return false;
    }

    private void Ghost(bool ghosted)
    {
        if (_button is null || _button.Ghosted == ghosted)
        {
            return;
        }

        _button.SetState(ghosted ? UiStateIds.Ghosted : UiStateIds.Normal);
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

    private void OnListActivated(UiItemList list, UiItem cell)
    {
        if (cell.ItemId != 0)
        {
            RemoveItem(cell.ItemId);
        }
    }

    private void OnOpened(in SalvagePanelOpened opened) => Open(opened.Tool);

    private void OnResults(in SalvageResultsReceived received) => WriteResultLines(received.Results);

    private void OnRefusalLine(in ItemRefusalLine refused) => Spew(refused.Line); // retail's ItemHolder writes each refusal on the spew box (0x1A)

    /// <summary>A release on the list that the drop target refused: retail's <c>AcceptDragObject</c> asks <c>DragItemAcceptable</c> aloud, which speaks only for an item the player does not own.</summary>
    private void ReleaseRefused(uint item)
    {
        if (Acceptable(item) == SalvageAdd.NotOwned)
        {
            TryAdd(item);
        }
    }

    /// <summary>
    /// The list as a drop target (<c>OnItemListDragOver</c>, <c>HandleDropRelease</c>): an item drag that did not begin in the hotbar, a vendor list or the salvage list (retail's DropItemFlags bits 0xE, read from the source list's
    /// properties 0x10000012, 0x10000013 and 0x10000014), and that <c>DragItemAcceptable</c> takes silently. Retail gives an alias drag, and a drag of no item, no accept state at all (<see cref="ShowsAnswerFor"/>).
    /// </summary>
    private sealed class SalvageDrop(GameSalvagePanel panel) : IUiDropTarget
    {
        /// <inheritdoc/>
        public bool HighlightsCell => true;

        /// <inheritdoc/>
        public bool Accepts(in UiDragPayload drag, UiItem? cell) =>
            panel.Visible && drag.SpellId == 0 && !IsAlias(drag.SourceList) && panel.Acceptable(drag.ItemId) == SalvageAdd.Added;

        /// <inheritdoc/>
        public string? Refusal(in UiDragPayload drag, UiItem? cell) =>
            drag.SpellId != 0 ? "a spell is not an item" : IsAlias(drag.SourceList) ? "a drag from the hotbar, a vendor list or the salvage list (DropItemFlags 0xE)" : "gmSalvageUI: " + panel.Acceptable(drag.ItemId);

        /// <inheritdoc/>
        public void Drop(in UiDragPayload drag, UiItem? cell) => panel.TryAdd(drag.ItemId);

        /// <inheritdoc/>
        public void Refused(in UiDragPayload drag, UiItem? cell)
        {
            if (panel.Visible && drag.ItemId != 0 && drag.SpellId == 0 && !IsAlias(drag.SourceList))
            {
                panel.ReleaseRefused(drag.ItemId);
            }
        }

        /// <inheritdoc/>
        public bool ShowsAnswerFor(in UiDragPayload drag) => drag.ItemId != 0 && !IsAlias(drag.SourceList); // OnItemListDragOver (0x004CC330) sets no state for these

        private static bool IsAlias(UiItemList? list) =>
            list is not null
            && ((list.TryGetBoolProperty(ShortcutListProperty, out var shortcut) && shortcut)
                || (list.TryGetBoolProperty(VendorListProperty, out var vendor) && vendor)
                || (list.TryGetBoolProperty(SalvageListProperty, out var salvage) && salvage));
    }
}

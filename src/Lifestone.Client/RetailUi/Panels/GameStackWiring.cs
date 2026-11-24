using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.RetailUi.Toolbar;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// Retail-gap S10's wiring (docs/retail-ui.md sections 21.7 and 23.10), a controller of the inventory page (7) so the panels dispose it: the stack split on the toolbar's selection field (<see cref="GameStackSplit"/>), the item lists
/// that select the client's one selected object and follow it, and the drag's split amount and select-on-begin.
/// </summary>
/// <remarks>
/// <para><b>One selected object</b> (<c>ACCWeenieObject::selectedID</c>): a click on a cell of the pack list, the side-pack column, the player's own cell or the container window's item row makes its object the selection
/// (<c>UIElement_ItemList::ListenToElementMessage</c>, 11.6096 0x004E59E0, then <c>ACCWeenieObject::SetSelectedObject</c> 0x0058D110), and those lists follow the selection (<c>UIElement_ItemList::RecvNotice_SetSelectedItem</c>
/// 0x004E41F0): the old object's cell loses its selected frame, the new one's gains it. This closes <c>TODO(m3-selected-object)</c> for these four lists; the spellbook and the spell bars keep their own selection, the paperdoll's slots
/// are the paperdoll's and the vendor's shop list the vendor window's.</para>
/// </remarks>
public sealed class GameStackWiring : IGamePanel, IDisposable
{
    private readonly UiLoginContext _context;
    private readonly GameSelection? _selection;
    private readonly List<UiItemList> _lists = [];
    private readonly List<IDisposable> _subscriptions = [];
    private readonly UiElement? _packButton;
    private readonly GameInventoryPage? _page;
    private readonly GameContainerPanel? _window;
    private GameWorldKeys? _keys;
    private GameHotbar? _hotbar;
    private bool _disposed;

    /// <summary>
    /// Builds the split on <paramref name="toolbar"/>, wires the lists of <paramref name="page"/> and <paramref name="window"/> to <paramref name="selection"/>, gives every drop target (the page's, the window's, the paperdoll's, the
    /// world's, the toolbar's inventory button) one <see cref="GameDropState"/> whose lines go to <paramref name="chat"/>.
    /// </summary>
    public GameStackWiring(UiLoginContext context, UiElement? toolbar, GameSelection? selection, GameInventoryPage? page, GameContainerPanel? window, Action<string>? chat = null, GameWorldDrop? world = null, GamePaperDoll? doll = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _selection = selection;
        _page = page;
        Drops = new GameDropState { Chat = chat };
        Split = new GameStackSplit(context, toolbar);
        var split = Split;
        Drops.Traded = guid => split.IsTraded?.Invoke(guid) == true;
        if (selection is null)
        {
            context.Manager.LogOnce("stack-wiring:selection", LogSeverity.Error, "retail-gap S10: the shell has no selection display (GameSelection); the stack split and the lists' one selected object are not wired");
        }
        else
        {
            selection.Split = Split;
            selection.Changed += OnSelectionChanged;
        }

        if (page is not null)
        {
            _lists.Add(page.PackList);
            _lists.Add(page.SidePackList);
            _lists.Add(page.TopContainerList);
        }
        else
        {
            context.Manager.LogOnce("stack-wiring:page", LogSeverity.Error, "retail-gap S10: the inventory page has no controller; its lists do not select the one selected object (TODO(m3-selected-object))");
        }

        if (window?.ItemRow is { } row)
        {
            _lists.Add(row);
        }
        else
        {
            context.Manager.LogOnce("stack-wiring:window", LogSeverity.Error, "retail-gap S10: the container window or its item row 0x1000006A is missing; its row does not select the one selected object (TODO(m3-selected-object))");
        }

        foreach (var list in _lists)
        {
            list.ItemSelected += OnItemSelected;
        }

        if (page is not null)
        {
            page.PackDrop.Shared = Drops;
            page.OwnerDrop.Shared = Drops;
            page.SidePackDrop.Shared = Drops;
            page.DropState = Drops; // the pending cell and the open container (PlaceInBackpack's preferred one)
        }

        if (window is not null)
        {
            if (window.ItemRowDrop is { } row2)
            {
                row2.Shared = Drops;
            }

            if (window.ContainerCellDrop is { } own)
            {
                own.Shared = Drops;
            }

            window.PlaceInBackpack = item => PlaceInBackpack(item); // the double click on an entry (CPlayerSystem::UsingItem 0x00563D10 over PlaceInBackpack)
            _window = window;
        }

        if (world is not null)
        {
            world.Shared = Drops;
            WorldDrop = world;
        }

        if (doll is not null)
        {
            foreach (var slot in GamePaperDoll.SlotTable)
            {
                if (doll.DropOf(slot.ElementId) is { } slotDrop)
                {
                    slotDrop.Notice ??= chat;
                    slotDrop.Shared = Drops;
                }
            }

            if (doll.FigureDrop is { } figure)
            {
                figure.Shared = Drops;
            }
        }

        Drops.Select = Select; // AttemptMerge selects the stack it merged into; the give key selects its receiver

        context.Manager.ItemCooldownPhaseOf = CooldownPhaseOf;
        var drag = context.Manager.Input.Drag;
        drag.AmountOf = Split.AmountFor;
        drag.SelectOnBegin = SelectDragged;
        _subscriptions.Add(context.Session.Events.Subscribe<InventoryChanged>((in InventoryChanged changed) => drag.ServerAnswered(changed.Guid))); // a ghost --retail-drag-ghost kept goes when the server answers for its item
        _subscriptions.Add(context.Session.Events.Subscribe<InventoryFailed>((in InventoryFailed failed) => drag.ServerAnswered(failed.Item)));

        // A drag that starts on a world object (RecvNotice_SmartBoxObjectFound reason 6) carries it in a hidden cell of the pack list's template; the object under the pointer is the world drop's pick.
        var template = page?.PackList is { } packList && packList.TryGetEnumProperty(UiItemList.TemplateProperty, out var t) ? t : 0u;
        WorldDragSource = new GameWorldDragSource(context, template) { ObjectAt = (x, y) => WorldDrop?.ObjectAt?.Invoke(x, y) ?? 0 };
        drag.WorldPressSource = WorldDragSource;

        // gmToolbarUI::HandleDropRelease (0x004BF450) over the inventory button 0x100001B1: into the pack.
        _packButton = toolbar?.GetChildRecursive(GameToolbarPackDrop.InventoryButtonId);
        if (_packButton is not null)
        {
            PackDrop = new GameToolbarPackDrop(context, _packButton.GetChildRecursive(GameToolbarPackDrop.OverlayId) ?? toolbar!.GetChildRecursive(GameToolbarPackDrop.OverlayId)) { Shared = Drops };
            drag.RegisterTarget(_packButton, PackDrop);
        }
        else
        {
            context.Manager.LogOnce("stack-wiring:pack-button", LogSeverity.Error, "retail-gap S10: the toolbar's inventory button 0x100001B1 is missing; nothing dropped on it goes into the pack");
        }

        context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"retail-gap S10: the stack split and the one selected object are wired over {_lists.Count} item lists"));
        context.Manager.LogOnce(
            "stack-wiring:todos",
            LogSeverity.Warning,
            "retail-gap S10's lists select the one selected object but for: TODO(m3-selected-object) the spellbook and the spell bars keep their own selection");
    }

    /// <summary>The place, give and drop keys go through this wiring (<see cref="GameWorldKeys.Placement"/>) until it is disposed.</summary>
    public void AttachKeys(GameWorldKeys keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        _keys = keys;
        keys.Placement = this;
    }

    /// <summary>The hotbar hears every merge the drops send (<c>gmToolbarUI::RecvNotice_FullMergingItem</c>, 11.6096 0x004BF640) until this wiring is disposed.</summary>
    public void AttachHotbar(GameHotbar hotbar)
    {
        ArgumentNullException.ThrowIfNull(hotbar);
        _hotbar = hotbar;
        Drops.MergeSent += hotbar.MoveMergedShortcut;
    }

    /// <summary>The stack split.</summary>
    public GameStackSplit Split { get; }

    /// <summary>What every drop target shares (the chat lines, the ready check, the pending cell).</summary>
    public GameDropState Drops { get; }

    /// <summary>The toolbar's inventory button as a drop target, or null without the button.</summary>
    public GameToolbarPackDrop? PackDrop { get; }

    /// <summary>The world view's drop target, or null.</summary>
    public GameWorldDrop? WorldDrop { get; }

    /// <summary>The world as a drag source (a drag that starts on a world object).</summary>
    public GameWorldDragSource WorldDragSource { get; }

    /// <summary>
    /// Into the pack (<c>CPlayerSystem::PlaceInBackpack</c>, 11.6096 0x0055E5E0) with the split: the world keys 0x1000002C (the open side pack first) and 0x1000011C (<paramref name="mainPack"/>) call it for the selection, the
    /// container window for the entry double-clicked.
    /// </summary>
    public Lifestone.Client.Session.Contracts.ActionHandle? PlaceInBackpack(uint item, bool mainPack = false) => GameDrops.PlaceInBackpack(_context, Drops, item, Split.AmountFor(item), mainPack);

    /// <summary>
    /// To the previous selection with the split, when it is a creature (<c>CPlayerSystem::OnAction</c> action 0x10000040, the give key): <see cref="GameDrops.GiveTo"/>, with the world drop's sale and trade hooks.
    /// </summary>
    public Lifestone.Client.Session.Contracts.ActionHandle? GiveTo(uint item, uint target) => GameDrops.GiveTo(_context, Drops, item, target, Split.AmountFor(item), WorldDrop);

    /// <summary>Onto the ground with the split (<c>CPlayerSystem::OnAction</c> action 0x10000041, the drop key).</summary>
    public Lifestone.Client.Session.Contracts.ActionHandle? PlaceIn3D(uint item) => GameDrops.PlaceIn3D(_context, Drops, item, Split.AmountFor(item), WorldDrop?.OnGround?.Invoke() ?? true);

    /// <summary>The lists that select the one selected object and follow it.</summary>
    public IReadOnlyList<UiItemList> Lists => _lists;

    /// <inheritdoc/>
    public uint PanelId => GameInventoryPage.Panel;

    /// <inheritdoc/>
    public void OnShown()
    {
        var selected = _selection?.Selected ?? 0;
        if (selected != 0)
        {
            OnSelectionChanged(0, selected); // the lists drew afresh: the selected object's cell shows its frame
        }
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
    }

    /// <summary>Makes <paramref name="guid"/> the one selected object (<c>ACCWeenieObject::SetSelectedObject</c>), through the play mode's selection; nothing without one.</summary>
    public void Select(uint guid)
    {
        if (guid == 0 || _selection?.SelectRequester is not { } request)
        {
            return;
        }

        request(guid);
    }

    /// <summary>
    /// The cooldown step of <paramref name="item"/>'s cells (<c>UIElement_UIItem::UpdateCooldownDisplay</c>, 11.6096 0x004E2AB0): an object whose description names a shared cooldown (its CooldownId above 0) and whose cooldown
    /// runs in the player's enchantments (<c>CEnchantmentRegistry::OnCooldown</c> 0x00595230, spell 0x8000 plus the id) shows the step of the time left over its CooldownDuration; anything else none.
    /// </summary>
    public int CooldownPhaseOf(uint item)
    {
        var session = _context.Session;
        if (!session.State.Objects.TryGet(item, out var obj) || obj.SharedCooldownOf() is not { Id: > 0 } cooldown)
        {
            return 0;
        }

        return UiItem.CooldownStep(session.State.Self.Qualities.SharedCooldownLeft(cooldown.Id, session.Clock.Now), cooldown.Duration);
    }

    // ItemList_BeginDrag's SetSelectedObject(itemID): object 0, a spell cell's, clears the selection.
    private void SelectDragged(uint guid) => _selection?.SelectRequester?.Invoke(guid);

    private void OnItemSelected(UiItemList list, UiItem cell) => Select(cell.ItemId);

    // UIElement_ItemList::RecvNotice_SetSelectedItem (0x004E41F0) over ItemList_SetSelectedItem: each list selects the new object's cell, or none.
    private void OnSelectionChanged(uint old, uint selected)
    {
        foreach (var list in _lists)
        {
            if (list.SelectedItemId != selected)
            {
                list.SelectItem(selected);
            }
        }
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

        foreach (var list in _lists)
        {
            list.ItemSelected -= OnItemSelected;
        }

        if (_selection is not null)
        {
            _selection.Changed -= OnSelectionChanged;
            if (ReferenceEquals(_selection.Split, Split))
            {
                _selection.Split = null;
            }
        }

        if (_context.Manager.ItemCooldownPhaseOf == CooldownPhaseOf)
        {
            _context.Manager.ItemCooldownPhaseOf = null;
        }

        var drag = _context.Manager.Input.Drag;
        drag.AmountOf = null;
        drag.SelectOnBegin = null;
        if (_packButton is not null)
        {
            drag.UnregisterTarget(_packButton);
        }

        if (_page is not null && ReferenceEquals(_page.DropState, Drops))
        {
            _page.DropState = null;
        }

        if (_window is not null)
        {
            _window.PlaceInBackpack = null;
        }

        if (_keys is not null && ReferenceEquals(_keys.Placement, this))
        {
            _keys.Placement = null;
        }

        if (_hotbar is not null)
        {
            Drops.MergeSent -= _hotbar.MoveMergedShortcut;
        }

        WorldDragSource.Dispose();
        Split.Dispose();
    }
}

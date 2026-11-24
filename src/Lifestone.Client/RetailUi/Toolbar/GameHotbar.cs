using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Toolbar;

/// <summary>
/// The shortcut bar of the toolbar (M4 3.2 h2, D24 (1)): the 18 one-cell item lists of <c>gmToolbarUI</c> (class 0x10000031; <c>InitShortcutArray</c>, 11.6096 0x004BE9E0) drawn from <see cref="SelfState.Shortcuts"/>. The first nine, the lists 0x100001A7 to
/// 0x100001AF in the layout's top row, are the bar the player sees in the lower right of the screen; the second nine, 0x100006B7 to 0x100006BF, lie below the toolbar window's 100 pixels and are clipped away (the owner resizes the floaty in retail to see them), so
/// the number keys 1 to 9 use slots 0 to 8 (shown as 1 to 9; Ctrl with a digit is the same action) and Alt with 1 to 9 uses slots 9 to 17 (the keymap's actions 0x1000004B to 0x1000004D and 0x10000132 to 0x10000137).
/// </summary>
/// <remarks>
/// <para>
/// <b>The slots.</b> Each list shows its slot's object as a cell (<see cref="GameInventoryPage.IconOf"/>: the icon, the type background, the stack count), ghosted with the ghosted number when the player does not hold the object (<see cref="ShortcutBar.IsMissing"/>),
/// and the layout's empty-slot art when the slot is empty (the cell of an empty list is the empty cell of <c>UIElement_ItemList</c>, and each list's own template bakes its slot's number into that art as a large numeral); a cell with an item shows its slot's number in a corner box
/// (<see cref="UiItem.SetShortcutNumber"/>, the dats' own digit art). A spell-only row is not drawn or used, retail-exact (retail gap S09): retail's toolbar reads only a row's object
/// (<c>UpdateFromPlayerDesc</c> 0x004C04A0 adds no cell for it, <c>UseShortcut</c> 0x004BDFE0 reads the cell's object), so the slot shows empty. In Magic mode every item slot's number is drawn from the ghosted digit array
/// (<c>RecvNotice_SetCombatMode</c> 0x004BE2A0: the digit keys cast from the spell bar then, not use the items); empty slots keep their own art. Retail sets that ghost once at the mode change, so a shortcut added, moved or
/// rebuilt in Magic mode shows its number plain; Lifestone ghosts every item slot while the mode is Magic (<c>--retail-hotbar-magic-ghost</c> restores retail's). The bar redraws on <see cref="ShortcutsChanged"/>, <see cref="InventoryChanged"/> (the holdings, a stack count, a missing object coming back) and the create or update of an object it names. An object the world table does not know yet
/// (a missing row at login) is drawn as retail draws it: <c>gmToolbarUI::AddShortcut</c> (11.6096 0x004BE630) adds the cell for the id with <c>UIElement_ItemList::ItemList_AddItem</c> (0x004E4A90) whether or not the world table
/// knows the object, and for an unknown one only remembers the slot number (<c>UIElement_UIItem::SetDelayedShortcutNum</c> 0x004E1EC0), so the cell has no icon until the object arrives and <see cref="OnObjectCreated"/> draws it. The cell is blank
/// and ghosted here; whether retail ghosts a never-seen object is not read (<c>TODO(m4-shortcut-missing-icon)</c> narrowed to that, logged once).
/// </para>
/// <para>
/// <b>Use.</b> A number key (input map 0x1000000C, which <c>ClientUISystem::OnBeginCharacterSession</c>, 11.6096 table, registers at priority 1000 with the keymap dat's actions 0x10000042 to 0x1000004D and 0x10000132 to 0x10000137; <c>gmToolbarUI::ListenToGlobalMessage</c>
/// 0x004BF170 turns the action into <c>UseShortcut</c> 0x004BDFE0) calls <see cref="IActionApi.UseShortcut"/>. A focused chat entry registers the keyboard stop map, so the key never gets here
/// while it has the focus. The select variants (actions 0x1000004E to 0x10000059 for slots 0 to 11 and 0x10000138 to 0x1000013D for 12 to 17, <c>UseShortcut(slot, false)</c>) select the slot's object
/// (<see cref="SelectRequester"/>, retail's <c>ACCWeenieObject::SetSelectedObject</c> 0x0058D110); the keymap dat binds no key to them, so a person reaches them through the keyboard configuration (retail gap S03).
/// <c>UseShortcut</c> reads the slot list's first cell, which an empty slot has too (its empty-state cell, object 0): in a target mode it runs the mode on the cell's object when it has one (<c>ExecuteTargetModeForItem</c>
/// 0x005658D0) and ends the mode either way (<c>SetTargetMode(0)</c>); otherwise the select variant selects the object, so an empty slot (or a spell-only row) clears the selection, and the use of object 0 does nothing. Every shortcut key is ignored while the toolbar's stack-size box has the focus (<see cref="StackBoxHasFocus"/>, retail gap S10's box). The key 0, action 0x1000010D,
/// makes a shortcut to the selected object (<c>CreateShortcutToItem</c> 0x004BE750 with slot -1).
/// </para>
/// <para>
/// <b>A click</b> (retail gap S09). Each slot is a plain item list (<c>InitShortcutArray</c> sets no list flags), so <c>UIElement_ItemList::ListenToElementMessage</c> (0x004E59E0) decides: a left press selects the slot's object,
/// in a target mode it runs the mode on it instead (<see cref="UiItemList"/>), a left double press uses it once, a right press examines it. No sender of the toolbar's UseShortcut notice exists in the decompile, so a single
/// click does not use the item (until M6 it did, an unsourced choice).
/// </para>
/// <para>
/// <b>The cooldown overlay.</b> While the action a use started is not complete the slot shows the last cooldown step (<see cref="UiItem.SetCooldown"/>, the dats' art), cleared when it completes. Retail drives the steps from the item's cooldown in the enchantment
/// registry, which the client does not track for items; only a use started from this bar shows it (<c>TODO(m4-shortcut-cooldown-source)</c>), and since M6 item 15 the automation's drink, which is the use of its kind's slot
/// (<see cref="ShortcutUsed"/>, the player's rules; with the rule off the automation's drink shows nothing here).
/// </para>
/// <para>
/// <b>Drag.</b> Every slot list is a drag source and a drop target. An item from a pack onto a slot adds it (<c>HandleDropRelease</c> 0x004BF450, <c>CreateShortcutToItem</c>: <see cref="IActionApi.AddShortcut"/>, which moves an item that is already on the bar and puts an occupant
/// to the right); a slot dragged onto another slot moves it, an occupied target swapping with the dragged slot (retail's drag-begin removes the dragged shortcut first, <c>RecvNotice_ItemListBeginDrag</c> 0x004BE5C0, and the drop gives the displaced one the freed slot); a slot
/// dragged anywhere else (the world, a pack, a panel) is removed (<see cref="IActionApi.RemoveShortcut"/>) and the item it names stays where it is (<see cref="IUiDragSourceOwner"/>). Retail removes the shortcut when the drag begins, so even a drag that ends nowhere loses it; here an Escape
/// or a lost focus keeps it. An object the player does not hold cannot be dropped on a slot (retail picks it up first: <c>TODO(m4-shortcut-pickup)</c>).
/// </para>
/// </remarks>
public sealed class GameHotbar : IDisposable, IUiDragSourceOwner
{
    /// <summary>The number of slots.</summary>
    public const int SlotCount = ShortcutBar.SlotCount;

    /// <summary>The slots of the bar that shows (the toolbar window's top row); the other nine are clipped.</summary>
    public const int VisibleSlots = 9;

    /// <summary>The input map of the gameplay shortcut keys (registered by <c>ClientUISystem::OnBeginCharacterSession</c>).</summary>
    public const uint InputMap = 0x1000000C;

    /// <summary>The priority <c>ClientUISystem::OnBeginCharacterSession</c> registers the map at.</summary>
    public const int InputMapPriority = 1000;

    /// <summary>The action of slot 0 (key 1); slots 0 to 11 are the actions 0x10000042 to 0x1000004D.</summary>
    public const uint FirstUseAction = 0x10000042;

    /// <summary>The action of slot 12 (0x10000132); slots 12 to 17 are 0x10000132 to 0x10000137.</summary>
    public const uint FirstHighUseAction = 0x10000132;

    /// <summary>The action that makes a shortcut to the selected object (key 0).</summary>
    public const uint CreateShortcutAction = 0x1000010D;

    /// <summary>The select variant of slot 0; slots 0 to 11 are 0x1000004E to 0x10000059 (<c>gmToolbarUI::ListenToGlobalMessage</c> 0x004BF170, <c>UseShortcut(slot, false)</c>; retail gap S09).</summary>
    public const uint FirstSelectAction = 0x1000004E;

    /// <summary>The select variant of slot 12; slots 12 to 17 are 0x10000138 to 0x1000013D.</summary>
    public const uint FirstHighSelectAction = 0x10000138;

    private static readonly uint[] ListIds =
    [
        0x100001A7, 0x100001A8, 0x100001A9, 0x100001AA, 0x100001AB, 0x100001AC, 0x100001AD, 0x100001AE, 0x100001AF,
        0x100006B7, 0x100006B8, 0x100006B9, 0x100006BA, 0x100006BB, 0x100006BC, 0x100006BD, 0x100006BE, 0x100006BF,
    ];

    /// <summary>
    /// The item type of money (ACE <c>ItemType.Money</c>): the UI's stand-in for <c>ACCWeenieObject::IsCoinstack</c> (11.6096 0x004BDEE0), which the action tests by weenie class (the retail UI reads no weenie class: <c>TODO(m4-shortcut-coin-test)</c>). The action's own
    /// refusal is the one that counts; this only keeps the slot from lighting up for a stack of pyreals.
    /// </summary>
    private const uint MoneyItemType = 0x40;

    private readonly UiLoginContext _context;
    private readonly UiElement _window;
    private readonly bool[] _watched = new bool[SlotCount];
    private readonly UiItemList?[] _lists = new UiItemList?[SlotCount];
    private readonly SlotDrop?[] _drops = new SlotDrop?[SlotCount];
    private readonly ActionHandle?[] _busy = new ActionHandle?[SlotCount];
    private readonly List<IDisposable> _subscriptions = [];
    private readonly List<ActionHandle> _recent = [];
    private readonly KeySink _keys;
    private bool _disposed;
    private bool _loggedBlankIcon;
    private bool _loggedSpell;
    private bool _loggedNoSelect;
    private bool _loggedStackBox;
    private bool _magic; // the combat mode is Magic (8): RecvNotice_SetCombatMode's "mode is not Magic" flag, inverted
    private readonly bool[] _retailGhost = new bool[SlotCount]; // --retail-hotbar-magic-ghost: the ghost set at the mode change, per slot
    private readonly bool[] _awaitingObject = new bool[SlotCount]; // the slot's object was not in the world table when the slot was drawn (retail's delayed number)

    /// <summary>The bar over the slot lists of <paramref name="window"/> (the toolbar window); <paramref name="selectedSource"/> reads the selected object for the create-shortcut key.</summary>
    public GameHotbar(UiLoginContext context, UiElement window, Func<uint>? selectedSource = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(window);
        _context = context;
        _window = window;
        SelectedSource = selectedSource;
        var drag = context.Manager.Input.Drag;
        for (var i = 0; i < SlotCount; i++)
        {
            if (window.GetChildRecursive(ListIds[i]) is not UiItemList list)
            {
                context.Manager.Services.Log.Error(UiElementManager.Category, $"gmToolbarUI: the toolbar has no shortcut list 0x{ListIds[i]:X8} (slot {i}); that slot is not drawn (TODO(m4-shortcut-list-missing))");
                continue;
            }

            _lists[i] = list;
            list.DragSource = true;
            var slot = i;
            list.ItemSelected += (_, cell) => OnCellPressed(slot, cell); // UIElement_ItemList's left press (not in a target mode, which the list runs itself)
            list.ItemActivated += (_, cell) => OnCellDoublePressed(slot, cell); // its left double press: ItemHolder::UseObject
            _drops[i] = new SlotDrop(this, i);
            drag.RegisterTarget(list, _drops[i]!);
            drag.RegisterSourceOwner(list, this);
        }

        var events = context.Session.Events;
        _subscriptions.Add(events.Subscribe<ShortcutsChanged>(OnShortcutsChanged));
        _subscriptions.Add(events.Subscribe<InventoryChanged>(OnInventoryChanged));
        _subscriptions.Add(events.Subscribe<ObjectCreated>(OnObjectCreated));
        _subscriptions.Add(events.Subscribe<ObjectUpdated>(OnObjectUpdated));
        _subscriptions.Add(events.Subscribe<ShortcutUsed>(OnShortcutUsed));
        _keys = new KeySink(this);
        context.Manager.Input.RegisterInputMap(InputMap, _keys, InputMapPriority);
        _magic = context.Session.State.Self.Qualities.CombatMode == CombatModes.Magic;
        context.Manager.ItemShortcutOf = ShortcutOf;
        Refresh();
    }

    /// <summary>
    /// The shortcut slot <paramref name="item"/> is on and whether its number is ghosted, as retail keeps them on the object (<c>ACCWeenieObject::SetShortcutNum</c>, 11.6096 0x0058CF30, from <c>gmToolbarUI::AddShortcut</c>
    /// 0x004BE630, which <c>UpdateFromPlayerDesc</c> runs for every row in slot order, so the last slot holding it wins; the ghost is the Magic mode's, <see cref="MagicGhosted"/>); -1 for an object on no slot.
    /// Every item cell reads it (<see cref="UiElementManager.ItemShortcutOf"/>).
    /// </summary>
    public (int Slot, bool Ghosted) ShortcutOf(uint item)
    {
        if (item == 0)
        {
            return (-1, false);
        }

        var bar = _context.Session.State.Self.Shortcuts;
        for (var i = SlotCount - 1; i >= 0; i--)
        {
            if (bar[i].IsItem && bar[i].ObjectId == item)
            {
                return (i, MagicGhosted(i));
            }
        }

        return (-1, false);
    }

    /// <summary>Where the create-shortcut key reads the selected object from (0 for none).</summary>
    public Func<uint>? SelectedSource { get; set; }

    /// <summary>
    /// Selects an object in the world, 0 clearing the selection (retail's <c>ACCWeenieObject::SetSelectedObject</c>): the select keys and a press on a slot (retail gap S09; the S09 seam sets it to the shell's selection). False when no
    /// selection is attached; null or false is logged once and nothing is selected.
    /// </summary>
    public Func<uint, bool>? SelectRequester { get; set; }

    /// <summary>
    /// True while the toolbar's stack-size entry box has the focus (retail gap S10's box, <c>m_pStackSizeEntryBox</c>): <c>gmToolbarUI::ListenToGlobalMessage</c> (0x004BF170) then ignores every shortcut action. GamePanels.S10.cs
    /// sets it to the box's focus; with none attached the keys act and <c>TODO(s10-stack-box-focus)</c> is logged once at the first shortcut key.
    /// </summary>
    public Func<bool>? StackBoxHasFocus { get; set; }

    /// <summary>How many uses a key or a click asked for (an empty slot counts: the Action API refuses it).</summary>
    public int Uses { get; private set; }

    /// <summary>How many selects a select key or a press on a slot made (retail gap S09).</summary>
    public int Selects { get; private set; }

    /// <summary>True while the bar draws the Magic mode (<see cref="SetCombatMode"/>).</summary>
    public bool MagicMode => _magic;

    /// <summary>The slot a select-variant action selects (0 to 17), or -1 (<c>gmToolbarUI::ListenToGlobalMessage</c> 0x004BF170).</summary>
    public static int SlotOfSelectAction(uint action) => action switch
    {
        >= FirstSelectAction and <= FirstSelectAction + 11 => (int)(action - FirstSelectAction),
        >= FirstHighSelectAction and <= FirstHighSelectAction + 5 => 12 + (int)(action - FirstHighSelectAction),
        _ => -1,
    };

    /// <summary>
    /// <c>gmToolbarUI::RecvNotice_SetCombatMode</c> (11.6096 0x004BE2A0), the shortcut half: in Magic mode (8) every slot whose cell holds an object draws its number from the ghosted array; empty slots are untouched. The toolbar calls
    /// it with its combat buttons (<see cref="GameToolbar.SetCombatModeButtons"/>).
    /// </summary>
    public void SetCombatMode(int mode)
    {
        var magic = mode == CombatModes.Magic;
        if (magic == _magic)
        {
            return;
        }

        _magic = magic;
        var shortcuts = _context.Session.State.Self.Shortcuts;
        for (var i = 0; i < SlotCount; i++)
        {
            _retailGhost[i] = magic && shortcuts[i].IsItem; // the ghost retail sets now, on every cell that holds an object
        }

        SyncItemCells();
        Refresh();
    }

    /// <summary>True when slot <paramref name="slot"/>'s number is drawn ghosted for the Magic mode now (not counting a missing object).</summary>
    public bool MagicGhosted(int slot) => slot is >= 0 and < SlotCount && (RetailMagicGhost ? _retailGhost[slot] : _magic) && _context.Session.State.Self.Shortcuts[slot].IsItem;

    private bool RetailMagicGhost => (_context.Manager.Services.RetailGlitches & UiRetailGlitches.HotbarMagicGhost) != 0;

    /// <summary>M6 item 15: how many automation drinks the bar showed on their slots (<see cref="ShortcutUsed"/>).</summary>
    public int AutomationUses { get; private set; }

    /// <summary>The handle of the last use, or null.</summary>
    public ActionHandle? LastUse { get; private set; }

    /// <summary>The handle of the last add or remove a drop or the create key sent, or null.</summary>
    public ActionHandle? LastAction { get; private set; }

    /// <summary>The sends of adds and removes so far (a drop that swaps counts each).</summary>
    public int Sends { get; private set; }

    /// <summary>The last <see cref="RecentCapacity"/> adds and removes a drop or the create key sent, oldest first (a swap sends four: the order is retail's).</summary>
    public IReadOnlyList<ActionHandle> RecentSends => _recent;

    /// <summary>How many sends <see cref="RecentSends"/> keeps.</summary>
    public const int RecentCapacity = 32;

    /// <summary>The slot list of <paramref name="slot"/> (0 to 17), or null when the layout lacks it.</summary>
    public UiItemList? ListOf(int slot) => slot is >= 0 and < SlotCount ? _lists[slot] : null;

    /// <summary>The cell of <paramref name="slot"/>, or null.</summary>
    public UiItem? CellOf(int slot) => ListOf(slot)?.CellAt(0);

    /// <summary>The slot whose list is <paramref name="list"/>, or -1.</summary>
    public int SlotOfList(UiItemList? list)
    {
        if (list is null)
        {
            return -1;
        }

        for (var i = 0; i < SlotCount; i++)
        {
            if (ReferenceEquals(_lists[i], list))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>The drop target of <paramref name="slot"/> (for a test), or null.</summary>
    public IUiDropTarget? DropOf(int slot) => slot is >= 0 and < SlotCount ? _drops[slot] : null;

    /// <summary>The slot an input action uses (0 to 17), or -1.</summary>
    public static int SlotOfAction(uint action) => action switch
    {
        >= FirstUseAction and <= FirstUseAction + 11 => (int)(action - FirstUseAction),
        >= FirstHighUseAction and <= FirstHighUseAction + 5 => 12 + (int)(action - FirstHighUseAction),
        _ => -1,
    };

    /// <summary>True while a use started from this bar is not complete for <paramref name="slot"/>.</summary>
    public bool IsBusy(int slot) => slot is >= 0 and < SlotCount && _busy[slot] is { IsCompleted: false };

    /// <summary>Redraws every slot from the model.</summary>
    public void Refresh()
    {
        for (var i = 0; i < SlotCount; i++)
        {
            RefreshSlot(i);
        }
    }

    // The objects' numbers changed with the bar or the mode, and retail's SetShortcutNum announces each change to every list (GenItemHolder::ItemAttributesChanged_s): every cell that shows an object takes its number
    // again; the bar then draws its own cells. Only a shortcut change or a mode change runs it.
    private void SyncItemCells()
    {
        var elements = _context.Manager.Elements;
        for (var i = 0; i < elements.Count; i++)
        {
            if (elements[i] is UiItem { ItemId: not 0 } cell)
            {
                cell.UpdateExtras();
            }
        }
    }

    private void RefreshSlot(int slot)
    {
        if (_lists[slot] is not { } list)
        {
            return;
        }

        list.EnsureCells(1);
        if (list.CellAt(0) is not { } cell)
        {
            return;
        }

        cell.SetSelectable(false); // a hotbar click uses the item; the selected frame is the pack's
        if (!_watched[slot])
        {
            // The screen does not dispose the toolbar: the bar ends with its cells (the window is deleted before they are).
            _watched[slot] = true;
            cell.Deleting += OnCellDeleting;
        }

        var bar = _context.Session.State.Self.Shortcuts;
        var row = bar[slot];
        if (!row.IsItem)
        {
            if (row.IsSpell && !_loggedSpell)
            {
                _loggedSpell = true;
                _context.Manager.Services.Log.Info("retailui", $"hotbar: shortcut slot {slot} holds a spell and no object; retail's toolbar neither draws nor uses it (gmToolbarUI::UpdateFromPlayerDesc 0x004C04A0), so the slot shows empty");
            }

            if (!cell.IsEmpty)
            {
                cell.Clear();
            }

            cell.SetGhosted(false);
            cell.SetCooldown(0);
            cell.SetShortcutNumber(slot, false);
            return;
        }

        var missing = bar.IsMissing(slot);
        UiItemIcon icon;
        var known = _context.Session.State.Objects.TryGet(row.ObjectId, out var obj);
        _awaitingObject[slot] = !known;
        if (known)
        {
            icon = GameInventoryPage.IconOf(obj!);
        }
        else
        {
            icon = default;
            if (!_loggedBlankIcon)
            {
                _loggedBlankIcon = true;
                _context.Manager.Services.Log.Warn("retailui", $"TODO(m4-shortcut-missing-icon): shortcut slot {slot} names object 0x{row.ObjectId:X8}, which the world table does not know; the cell is blank until the object arrives, as retail's AddShortcut 0x004BE630 and SetDelayedShortcutNum 0x004E1EC0 leave it (whether retail ghosts it is not read)");
            }
        }

        cell.ShowItem(row.ObjectId, icon);
        cell.SetGhosted(missing);
        cell.SetShortcutNumber(slot, missing || MagicGhosted(slot)); // the frame ghosts only for a missing object; the number also for the Magic mode
        cell.SetCooldown(IsBusy(slot) ? UiItem.CooldownSteps : 0);
    }

    private void OnShortcutsChanged(in ShortcutsChanged change)
    {
        if (CheckAlive())
        {
            // gmToolbarUI::AddShortcut (0x004BE630) writes the number unghosted: an add or a move into a slot, and a description's rebuild of the bar (UpdateFromPlayerDesc adds every row), lose retail's Magic ghost.
            if (change.Change == ShortcutChange.Description)
            {
                Array.Clear(_retailGhost);
            }
            else if (change.Change == ShortcutChange.Added && change.Slot is >= 0 and < SlotCount)
            {
                _retailGhost[change.Slot] = false;
            }

            SyncItemCells();
            Refresh();
        }
    }

    private void OnInventoryChanged(in InventoryChanged change)
    {
        if (CheckAlive())
        {
            Refresh();
        }
    }

    private void OnObjectCreated(in ObjectCreated created)
    {
        if (CheckAlive() && _context.Session.State.Self.Shortcuts.SlotOf(created.Guid) is var slot and >= 0)
        {
            if (_awaitingObject[slot])
            {
                _retailGhost[slot] = false; // the delayed number (SetDelayedShortcutNum 0x004E1EC0) is applied unghosted when the object arrives
            }

            RefreshSlot(slot);
        }
    }

    private void OnObjectUpdated(in ObjectUpdated updated)
    {
        if (CheckAlive() && _context.Session.State.Self.Shortcuts.SlotOf(updated.Guid) is var slot and >= 0)
        {
            RefreshSlot(slot);
        }
    }

    private void OnCellDeleting(UiItem cell)
    {
        if (_window.IsDeleted)
        {
            Dispose();
        }
    }

    // The session outlives the screen: a bar whose window is gone ends itself at the first event it hears (and at once when its cells are deleted).
    private bool CheckAlive()
    {
        if (_disposed)
        {
            return false;
        }

        if (_window.IsDeleted)
        {
            Dispose();
            return false;
        }

        return true;
    }

    /// <summary>
    /// <c>gmToolbarUI::UseShortcut(slot, use)</c> (11.6096 0x004BDFE0), the part before the use or the select. Retail reads the slot list's first cell, which an empty slot has too (<c>ItemList_Flush</c> 0x004E49F0 clears
    /// cells to the empty state and keeps them; <c>UIElement::IsVisible</c> reads the visible flags, not the clipping, so the clipped row has its empty cells as well). In a target mode the mode runs on the cell's object when it has one
    /// (<c>ExecuteTargetModeForItem</c> 0x005658D0) and ends either way (<c>SetTargetMode(0)</c> 0x005656E0). True when the shortcut was handled here (nothing more to do).
    /// </summary>
    private bool ShortcutPrelude(int slot)
    {
        var mode = _context.Manager.TargetMode;
        if (!mode.Active || slot is < 0 or >= SlotCount || _lists[slot] is null)
        {
            return mode.Active; // no slot list: retail's UseShortcut returns before the target mode too
        }

        var row = _context.Session.State.Self.Shortcuts[slot];
        if (row.IsItem)
        {
            mode.Execute(row.ObjectId);
        }

        mode.Set(UiTargetModeKind.None);
        return true;
    }

    /// <summary>
    /// A select key (<c>UseShortcut(slot, false)</c>, 11.6096 0x004BDFE0): selects the slot's object (<see cref="SelectRequester"/>); an empty slot or a spell-only row selects object 0, which clears the selection
    /// (<c>ACCWeenieObject::SetSelectedObject(0)</c> 0x0058D110); in a target mode the mode runs on the object instead. True when the selection was set.
    /// </summary>
    public bool SelectSlot(int slot)
    {
        if (ShortcutPrelude(slot) || slot is < 0 or >= SlotCount || _lists[slot] is null)
        {
            return false;
        }

        var row = _context.Session.State.Self.Shortcuts[slot];
        var guid = row.IsItem ? row.ObjectId : 0u;
        Selects++;
        if (SelectRequester is { } select && select(guid))
        {
            _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"hotbar: slot {slot + 1} selected 0x{guid:X8}"));
            return true;
        }

        if (!_loggedNoSelect)
        {
            _loggedNoSelect = true;
            _context.Manager.Services.Log.Warn("retailui", "hotbar: a shortcut select found no world selection attached (SelectRequester is null or refused); nothing is selected");
        }

        return false;
    }

    /// <summary>
    /// <c>gmToolbarUI::UseShortcut</c> (11.6096 0x004BDFE0), a use key: in a target mode the mode runs on the slot's object instead (no use; null), otherwise uses it through <see cref="IActionApi.UseShortcut"/>; the slot shows the
    /// cooldown while the action is not complete. An empty slot or a missing object gets the Action API's refusal (a handle, logged; nothing is sent, as retail's use of object 0 sends nothing), except in a target mode, where an empty slot only ends the mode (null). Returns the handle.
    /// </summary>
    public ActionHandle? UseSlot(int slot)
    {
        if (ShortcutPrelude(slot))
        {
            return null;
        }

        Uses++;
        var handle = _context.Session.Actions.UseShortcut(slot, ActionSource.Ui);
        LastUse = handle;
        _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"hotbar: slot {slot + 1} used: {handle.Summary}"));
        TrackBusy(slot, handle);
        return handle;
    }

    /// <summary>
    /// <c>gmToolbarUI::UseShortcut</c> (0x004BDFE0) through the item use (<see cref="IUiItemUse.TakeShortcut"/>; docs/retail-ui.md "Using one item on another"): an occupied slot ends a target mode in progress
    /// (running it on the slot's object, if any), and an object's slot goes through <c>ItemHolder::UseObject</c>; the slot shows the cooldown while that use is not complete. True when the item use took the
    /// slot; anything else keeps <see cref="UseSlot"/>.
    /// </summary>
    internal bool TakenByItemUse(int slot)
    {
        if (slot is < 0 or >= SlotCount || _context.Manager.ItemUse is not { } use || _context.Session.State.Self.Shortcuts[slot] is not { IsEmpty: false } row)
        {
            return false;
        }

        if (!use.TakeShortcut(row.ObjectId, use: true, out var handle))
        {
            return false;
        }

        if (handle is not null)
        {
            Uses++;
            LastUse = handle;
            TrackBusy(slot, handle);
        }

        return true;
    }

    /// <summary>The slot shows the cooldown overlay until <paramref name="handle"/> completes (nothing for a handle that has).</summary>
    internal void TrackBusy(int slot, ActionHandle handle)
    {
        if (slot is < 0 or >= SlotCount || handle.IsCompleted)
        {
            return;
        }

        _busy[slot] = handle;
        handle.Completed += done => OnUseCompleted(slot, done);
        if (handle.IsCompleted)
        {
            OnUseCompleted(slot, handle); // completed between the check and the subscription
        }
        else
        {
            RefreshSlot(slot);
        }
    }

    // M6 15: the automation drank from this slot (the player's rules): the slot shows what a person's own use of it shows, the cooldown overlay until the drink completes.
    private void OnShortcutUsed(in ShortcutUsed used)
    {
        if (CheckAlive())
        {
            AutomationUses++;
            TrackBusy(used.Slot, used.Action);
        }
    }

    private void OnUseCompleted(int slot, ActionHandle done)
    {
        if (_disposed || !ReferenceEquals(_busy[slot], done))
        {
            return;
        }

        _busy[slot] = null;
        if (!_window.IsDeleted)
        {
            RefreshSlot(slot);
        }
    }

    // UIElement_ItemList::ListenToElementMessage (0x004E59E0), param 7 outside a target mode: the slot's object is selected (ACCWeenieObject::SetSelectedObject), as a select key selects it.
    private void OnCellPressed(int slot, UiItem cell)
    {
        if (!_disposed && cell.ItemId != 0 && !_context.Manager.TargetMode.Active)
        {
            SelectSlot(slot);
        }
    }

    // Param 10, the left double press: ItemHolder::UseObject (0x005898B0), once (the toolbar's lists are neither vendor, salvage nor container lists).
    private void OnCellDoublePressed(int slot, UiItem cell)
    {
        if (!_disposed && cell.ItemId != 0 && !TakenByItemUse(slot))
        {
            UseSlot(slot);
        }
    }

    /// <summary>
    /// An action of the shortcut map (0x1000000C) started, as the keymap delivers it to the bar (<c>gmToolbarUI::ListenToGlobalMessage</c> 0x004BF170): a use or select variant of a slot, or the key 0. True when the action is the bar's.
    /// The play checks and the tests fire the select variants through it, since the keymap binds no key to them.
    /// </summary>
    public bool Action(uint actionId) => _keys.OnInputAction(InputMap, actionId, new RetailActivation(true, 1f, Lifestone.Data.Ui.RetailToggleType.Impulse, 0, 0));

    /// <summary>The key 0 (action 0x1000010D): a shortcut to the selected object on the first empty slot (<c>CreateShortcutToItem</c> with slot -1).</summary>
    public ActionHandle? CreateForSelection()
    {
        var selected = SelectedSource?.Invoke() ?? 0;
        if (selected == 0)
        {
            return null;
        }

        return Send(_context.Session.Actions.AddShortcut(ShortcutBar.AutoSlot, selected, ActionSource.Ui));
    }

    /// <summary>
    /// <c>gmToolbarUI::RecvNotice_FullMergingItem</c> (11.6096 0x004BF640), heard from <c>CM_UI::SendNotice_FullMergingItem</c> (0x0047A050), which <c>ItemHolder::AttemptMerge</c> (0x00588720) sends with every merge, whole or
    /// part: the first slot naming the merged stack <paramref name="from"/> is removed and the stack it merged into takes that slot (<c>RemoveShortcut</c>, then <c>CreateShortcutToItem(mergeTo, slot, 0, 1)</c>, which moves a
    /// shortcut the stack already had). Nothing when no slot names <paramref name="from"/>. The stack wiring's drops raise it (<see cref="GameDropState.MergeSent"/>).
    /// </summary>
    public void MoveMergedShortcut(uint from, uint to)
    {
        if (_disposed || from == 0 || to == 0 || from == to)
        {
            return;
        }

        var bar = _context.Session.State.Self.Shortcuts;
        for (var slot = 0; slot < SlotCount; slot++)
        {
            if (bar[slot].IsItem && bar[slot].ObjectId == from)
            {
                var actions = _context.Session.Actions;
                _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"hotbar: 0x{from:X8} merged into 0x{to:X8}; shortcut {slot + 1} follows the stack it merged into"));
                Send(actions.RemoveShortcut(slot, ActionSource.Ui));
                Send(actions.AddShortcut(slot, to, ActionSource.Ui));
                return;
            }
        }
    }

    // ListenToGlobalMessage (0x004BF170) acts on the shortcut actions only while m_pStackSizeEntryBox does not have the focus (S10's box).
    private bool StackBoxFocused()
    {
        if (StackBoxHasFocus is { } focused)
        {
            return focused();
        }

        if (!_loggedStackBox)
        {
            _loggedStackBox = true;
            _context.Manager.Services.Log.Warn("retailui", "TODO(s10-stack-box-focus): the toolbar's stack-size box (retail gap S10) is not attached; retail ignores the shortcut keys while it has the focus, and here they always act");
        }

        return false;
    }

    private ActionHandle Send(ActionHandle handle)
    {
        Sends++;
        LastAction = handle;
        if (_recent.Count == RecentCapacity)
        {
            _recent.RemoveAt(0);
        }

        _recent.Add(handle);
        _context.Manager.Services.Log.Info("retailui", "hotbar: " + handle.Summary);
        return handle;
    }

    /// <inheritdoc/>
    public bool OwnsTarget(IUiDropTarget? target) => target is SlotDrop slot && ReferenceEquals(slot.Bar, this);

    /// <inheritdoc/>
    public void DragReleasedAway(in UiDragPayload drag, IUiDropTarget? target)
    {
        var from = SlotOfList(drag.SourceList);
        if (from < 0 || !_context.Session.State.Self.Shortcuts[from].IsItem)
        {
            return;
        }

        _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"hotbar: shortcut {from + 1} dragged off the bar; it is removed (the item stays where it is)"));
        Send(_context.Session.Actions.RemoveShortcut(from, ActionSource.Ui));
    }

    /// <summary>
    /// <c>gmToolbarUI::HandleDropRelease</c> (11.6096 0x004BF450) on slot <paramref name="slot"/>: a pack item is added; a slot dragged from another slot moves, swapping with an occupant (the occupant takes the freed slot).
    /// </summary>
    private void DropOn(int slot, in UiDragPayload drag)
    {
        var bar = _context.Session.State.Self.Shortcuts;
        var actions = _context.Session.Actions;
        var from = SlotOfList(drag.SourceList);
        if (from == slot)
        {
            return;
        }

        var occupant = bar[slot];
        if (from >= 0 && occupant.IsItem)
        {
            // R(from), R(slot), A(slot, item), A(from, occupant): the swap, in the order retail's calls make
            Send(actions.RemoveShortcut(from, ActionSource.Ui));
            Send(actions.RemoveShortcut(slot, ActionSource.Ui));
            Send(actions.AddShortcut(slot, drag.ItemId, ActionSource.Ui));
            Send(actions.AddShortcut(from, occupant.ObjectId, ActionSource.Ui));
            return;
        }

        Send(actions.AddShortcut(slot, drag.ItemId, ActionSource.Ui));
    }

    private bool CanDrop(in UiDragPayload drag)
    {
        var from = SlotOfList(drag.SourceList);
        if (from >= 0)
        {
            // A ghosted (missing) shortcut cannot move or swap: the add of an item the player does not carry is refused by the Action API after the removes were sent, which would lose both shortcuts (3.2-R18).
            return !_context.Session.State.Self.Shortcuts.IsMissing(from);
        }

        var state = _context.Session.State;
        if (drag.ItemId == 0 || !state.Self.Inventory.Contains(drag.ItemId))
        {
            return false;
        }

        return !(state.Objects.TryGet(drag.ItemId, out var obj) && (obj.ItemType & MoneyItemType) != 0);
    }

    private string? RefusalOf(in UiDragPayload drag)
    {
        var state = _context.Session.State;
        if (SlotOfList(drag.SourceList) is var from and >= 0 && state.Self.Shortcuts.IsMissing(from))
        {
            return "a shortcut whose item the player does not carry cannot be moved (TODO(m4-shortcut-pickup): retail picks the item up first)";
        }

        if (drag.ItemId == 0 || !state.Self.Inventory.Contains(drag.ItemId))
        {
            return "only an item the player carries can have a shortcut (TODO(m4-shortcut-pickup): retail picks it up first)";
        }

        return "a stack of pyreals cannot have a shortcut (ACCWeenieObject::IsCoinstack)";
    }

    /// <summary>Ends the bar: the subscriptions, the key map, the drag registrations. Safe to call twice.</summary>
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

        _subscriptions.Clear();
        var input = _context.Manager.Input;
        input.UnregisterInputMap(InputMap, _keys);
        var drag = input.Drag;
        for (var i = 0; i < SlotCount; i++)
        {
            if (_lists[i] is { } list)
            {
                drag.UnregisterTarget(list);
                drag.UnregisterSourceOwner(list);
                list.DragSource = false;
            }
        }

        if (_context.Manager.ItemShortcutOf == ShortcutOf)
        {
            _context.Manager.ItemShortcutOf = null;
        }
    }

    private sealed class SlotDrop(GameHotbar bar, int slot) : IUiDropTarget
    {
        public GameHotbar Bar => bar;

        public bool HighlightsCell => true;

        public bool Accepts(in UiDragPayload drag, UiItem? cell) => bar.CanDrop(drag);

        public string? Refusal(in UiDragPayload drag, UiItem? cell) => bar.RefusalOf(drag);

        public void Drop(in UiDragPayload drag, UiItem? cell) => bar.DropOn(slot, drag);
    }

    // The map's registrant: a number key uses its slot. A key that is not ours, and the release of one, passes on.
    private sealed class KeySink(GameHotbar bar) : IInputActionSink
    {
        public bool OnInputAction(uint inputMapId, uint actionId, RetailActivation activation)
        {
            if (inputMapId != InputMap || bar._disposed)
            {
                return false;
            }

            if (actionId == CreateShortcutAction)
            {
                if (activation.Start && !bar.StackBoxFocused())
                {
                    bar.CreateForSelection();
                }

                return true;
            }

            var slot = SlotOfAction(actionId);
            var select = slot < 0 ? SlotOfSelectAction(actionId) : -1;
            if (slot < 0 && select < 0)
            {
                return false;
            }

            if (activation.Start && !bar.StackBoxFocused())
            {
                if (slot >= 0)
                {
                    if (!bar.TakenByItemUse(slot))
                    {
                        bar.UseSlot(slot);
                    }
                }
                else
                {
                    bar.SelectSlot(select);
                }
            }

            return true;
        }
    }
}

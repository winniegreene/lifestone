using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>Why a drop is refused before anything is sent.</summary>
public enum DropVerdict
{
    /// <summary>The drop may go to the Action API.</summary>
    Ok,

    /// <summary>The target names no container (an empty part of a list, no open container).</summary>
    NoTarget,

    /// <summary>A pack dropped on itself.</summary>
    Self,

    /// <summary>A pack dropped on one of its own contents (the target container lies inside the item).</summary>
    OwnContents,

    /// <summary>The item is already in the open container (the container window's own entries).</summary>
    AlreadyThere,

    /// <summary>The item is not one the player holds, so the target (a paperdoll slot, the world) cannot take it: it is in the open container or on the ground.</summary>
    NotHeld,

    /// <summary>The item does not fit the paperdoll slot, or is worn there already.</summary>
    DoesNotFit,

    /// <summary>The item cannot be held while in combat (<see cref="GameInventoryPage.HoldRefused"/>).</summary>
    InCombat,

    /// <summary>Another character wields the item (<c>CPlayerSystem::AutoWield</c>, 11.6096 0x005617D0: "The %s is being wielded by someone else").</summary>
    WieldedByOther,
}

/// <summary>
/// The rules of the drops the panels' drop targets share: what a dropped item turns into in the Action API (<see cref="ActionSource.Ui"/> always, never a packet), and the local refusals. The decisions are retail's
/// (<see cref="GamePlaceRules"/>: <c>UIElement_ItemList::AcceptDragObject</c> 11.6096 0x004E4EE0, <c>ItemHolder::AttemptToPlaceInContainer</c> 0x00588F70, <c>AttemptPlaceIn3D</c> 0x00589430); this class sends them
/// (docs/retail-ui.md section 23.10).
/// </summary>
public static class GameDrops
{
    /// <summary>The player's guid (the main pack's container).</summary>
    public static uint PlayerGuid(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var self = session.State.Self;
        return self.Inventory.Owner != 0 ? self.Inventory.Owner : self.Guid;
    }

    /// <summary>Whether <paramref name="item"/> may be put into <paramref name="container"/>: not into itself or its own contents (OpenAC #221's neighbour: a pack move moves that pack), not into the container it is already listed in on the ground.</summary>
    public static DropVerdict CheckMove(IGameSessionView session, uint item, uint container)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (item == 0 || container == 0)
        {
            return DropVerdict.NoTarget;
        }

        if (item == container)
        {
            return DropVerdict.Self;
        }

        var state = session.State;
        var inventory = state.Self.Inventory;
        var place = inventory.Find(container);
        if (place.Kind == InventoryPlaceKind.InSidePack && place.Container == item)
        {
            return DropVerdict.OwnContents;
        }

        // Only the open ground container can list an item the player does not hold (an item in a side pack is held). ContainerViews.TryGet builds a snapshot for a side pack on every call: asking it here, on every pointer move
        // while an item is carried over a side pack's cell, allocated a view and its entries each time (M4 2.2 fix R8).
        if (state.Containers.Viewed is { } view && view.Guid == container && !inventory.Find(item).Held)
        {
            var entries = view.Entries;
            for (var i = 0; i < entries.Count; i++) // an index loop: this runs on every pointer move while an item is carried (M4 2.2 fix R8: no boxed enumerator)
            {
                if (entries[i].Guid == item)
                {
                    return DropVerdict.AlreadyThere;
                }
            }
        }

        return DropVerdict.Ok;
    }

    /// <summary>
    /// Sends the move: a part of a stack (<paramref name="amount"/> above 0 and below the stack) is <see cref="IActionApi.SplitToContainer"/> (GameAction 0x0055); a whole item <see cref="IActionApi.MoveToPack"/> for an item the
    /// player holds (a pack from the side-pack column moves that pack alone), <see cref="IActionApi.PickUp"/> for one on the ground or in the open container. The slot is <paramref name="placement"/>, retail's
    /// (<see cref="GamePlaceRules.ListDrop"/>).
    /// </summary>
    public static ActionHandle Move(IGameSessionView session, uint item, uint container, int placement, int amount = 0)
    {
        ArgumentNullException.ThrowIfNull(session);
        placement = Math.Max(0, placement);
        if (GamePlaceRules.IsSplitting(session.State, item, amount))
        {
            return session.Actions.SplitToContainer(item, container, placement, amount, ActionSource.Ui);
        }

        return session.State.Self.Inventory.Find(item).Held
            ? session.Actions.MoveToPack(item, container, (uint)placement, ActionSource.Ui)
            : session.Actions.PickUp(item, container, placement, ActionSource.Ui);
    }

    /// <summary>
    /// Sends what <paramref name="verdict"/> decided for <paramref name="item"/> (<c>ACCWeenieObject::UIAttemptMerge</c>, <c>UIAttemptPutInContainer</c>, <c>UIAttemptSplitToContainer</c>, <c>UIAttemptGive</c>, <c>UIAttemptPutIn3D</c>,
    /// <c>UIAttemptSplitTo3D</c>, 11.6096 0x0058E450 to 0x0058E680), through the Action API only; null for a refusal, a sale or a trade (the vendor and trade windows' hooks).
    /// </summary>
    public static ActionHandle? Send(IGameSessionView session, uint item, in PlaceVerdict verdict)
    {
        ArgumentNullException.ThrowIfNull(session);
        var actions = session.Actions;
        return verdict.Kind switch
        {
            PlaceKind.Merge => actions.MergeStack(item, verdict.Target, verdict.Amount, ActionSource.Ui),
            PlaceKind.Place => Move(session, item, verdict.Target, verdict.Placement),
            PlaceKind.Split => actions.SplitToContainer(item, verdict.Target, verdict.Placement, verdict.Amount, ActionSource.Ui),
            PlaceKind.Give => actions.Give(verdict.Target, item, verdict.Amount, ActionSource.Ui),
            PlaceKind.Drop => actions.Drop(item, ActionSource.Ui),
            PlaceKind.SplitTo3D => actions.SplitTo3D(item, verdict.Amount, ActionSource.Ui),
            _ => null,
        };
    }

    /// <summary>
    /// <c>CPlayerSystem::PlaceInBackpack</c> (11.6096 0x0055E5E0) for <paramref name="item"/> with the split <paramref name="amount"/>: into the pack (the inventory page's open container first unless <paramref name="mainPack"/> or the
    /// MainPackPreferred option), merging onto a matching stack; the line of a failure goes to <paramref name="shared"/>'s chat. Every way into the pack calls it: the keys 0x1000002C and 0x1000011C, the world drop on the player,
    /// the toolbar's inventory button and the container window's double click (<c>CPlayerSystem::UsingItem</c> 0x00563D10). Item 0 does nothing.
    /// </summary>
    public static ActionHandle? PlaceInBackpack(UiLoginContext context, GameDropState shared, uint item, int amount, bool mainPack = false)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(shared);
        if (item == 0)
        {
            return null;
        }

        var session = context.Session;
        if (!GamePlaceRules.ReadyForUiMove(session, shared.LastMove, out var busy))
        {
            shared.Say(busy!);
            return null;
        }

        var preferMain = shared.Options?.Get(PlayerOptionTable.MainPackPreferred);
        var verdict = GamePlaceRules.PlaceInBackpack(session.State, item, shared.OpenContainer?.Invoke() ?? 0, mainPack, amount, shared.Traded, preferMain, context.Manager.Services.MaterialName);
        if (!verdict.Sends)
        {
            shared.Say(verdict.Line);
            return null;
        }

        var handle = Send(session, item, verdict);
        shared.Sent(context, item, handle, verdict);
        if (verdict.Pending)
        {
            shared.ShowPending(item, GamePlaceRules.PlayerOf(session.State), 0, handle, inPlayer: true);
        }

        return handle;
    }

    /// <summary>
    /// <c>CPlayerSystem::OnAction</c>'s drop-the-selection key (action 0x10000041, 11.6096 0x00562600; S04 binds it): an owned item goes to <see cref="GamePlaceRules.WorldDrop"/> over no object, with its split; not owned, "You must
    /// pick that up first".
    /// </summary>
    public static ActionHandle? PlaceIn3D(UiLoginContext context, GameDropState shared, uint item, int amount, bool onGround = true)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(shared);
        var session = context.Session;
        if (!session.State.Self.Inventory.Find(item).Held)
        {
            shared.Say("You must pick that up first");
            return null;
        }

        if (!GamePlaceRules.ReadyForUiMove(session, shared.LastMove, out var busy))
        {
            shared.Say(busy!);
            return null;
        }

        var verdict = GamePlaceRules.WorldDrop(session.State, item, 0, onGround, amount, shared.Traded, null, materialName: context.Manager.Services.MaterialName);
        shared.Say(verdict.Line);
        var handle = Send(session, item, verdict);
        shared.Sent(context, item, handle, verdict);
        return handle;
    }

    /// <summary>
    /// The give key (<c>CPlayerSystem::OnAction</c> action 0x10000040, 11.6096 0x00562600; S04 binds it): the selection <paramref name="item"/> is given to the previous selection <paramref name="target"/> when that is a creature or a
    /// character ("You must select a creature or a character to give that to." otherwise), through <see cref="GamePlaceRules.WorldDrop"/> with no ground drop (<c>AttemptPlaceIn3D(item, target, 0)</c>), and the target becomes the
    /// selection. Retail's <c>AttemptPlaceIn3D</c> also prints "Cannot give %s to %s" after a put into an open chest on this path; the key runs only for a creature, so that line is not reachable and Lifestone does not build it.
    /// A vendor or a trading partner takes the world drop's branches (<paramref name="world"/>'s sale and trade hooks), as the key's <c>AttemptPlaceIn3D</c> is the world drop's.
    /// </summary>
    public static ActionHandle? GiveTo(UiLoginContext context, GameDropState shared, uint item, uint target, int amount, GameWorldDrop? world = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(shared);
        var session = context.Session;
        if (item == 0 || target == 0 || item == target)
        {
            return null;
        }

        if (!session.State.Objects.TryGet(target, out var to) || (to.ItemType & GamePlaceRules.CreatureType) == 0)
        {
            shared.Say("You must select a creature or a character to give that to.");
            return null;
        }

        ActionHandle? handle = null;
        if (!GamePlaceRules.ReadyForUiMove(session, shared.LastMove, out var busy))
        {
            shared.Say(busy!);
        }
        else
        {
            var verdict = GamePlaceRules.WorldDrop(session.State, item, target, onGround: true, amount, shared.Traded, world?.TradesWith, dropIfGiveFails: false, materialName: context.Manager.Services.MaterialName);
            handle = Carry(context, shared, world, item, amount, verdict);
        }

        shared.Select?.Invoke(target);
        return handle;
    }

    /// <summary>
    /// Acts on what <see cref="GamePlaceRules.WorldDrop"/> decided for <paramref name="item"/> (<c>ItemHolder::AttemptPlaceIn3D</c>, 11.6096 0x00589430), for the world drop and the give key alike: into the pack through
    /// <see cref="PlaceInBackpack"/>; a sale to <paramref name="world"/>'s vendor hook (<c>ClientUISystem::AttemptSellToVendor</c> 0x00564DB0) or an offer to its trade hook (<c>ClientTradeSystem::AttemptToTradeItem</c>
    /// 0x0056ED30), neither of which is a UI move (null); anything else its line, then the send. A sale or trade with no hook attached logs an error once and sends nothing.
    /// </summary>
    public static ActionHandle? Carry(UiLoginContext context, GameDropState shared, GameWorldDrop? world, uint item, int split, in PlaceVerdict verdict)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(shared);
        switch (verdict.Kind)
        {
            case PlaceKind.Backpack:
                return PlaceInBackpack(context, shared, item, split);
            case PlaceKind.Sell:
                if (world?.SellToVendor is { } sell)
                {
                    sell(verdict.Target, item);
                }
                else
                {
                    context.Manager.LogOnce("drop:world-sell", LogSeverity.Error, "an item dropped on a vendor is offered for sale by the vendor window (ClientUISystem::AttemptSellToVendor 0x00564DB0); the shell has no vendor window attached, so nothing is sent");
                }

                return null;
            case PlaceKind.Trade:
                if (world?.TradeWith is { } trade)
                {
                    trade(verdict.Target, item);
                }
                else
                {
                    context.Manager.LogOnce("drop:world-trade", LogSeverity.Error, "an item dropped on a player opens a secure trade with the option on (ClientTradeSystem::AttemptToTradeItem 0x0056ED30); the shell has no trade window attached, so nothing is sent");
                }

                return null;
            default:
                shared.Say(verdict.Line);
                var handle = Send(context.Session, item, verdict);
                shared.Sent(context, item, handle, verdict);
                return handle;
        }
    }

    /// <summary>The cell of <paramref name="list"/> whose box holds the screen point, or null (<c>UIElement_ListBox::GetItemUnderMouse</c>, 11.6096 0x0046E5E0: an empty slot included).</summary>
    public static UiItem? CellUnder(UiItemList list, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(list);
        for (var i = 0; i < list.CellCount; i++)
        {
            if (list.CellAt(i) is { IsShown: true } cell)
            {
                var box = cell.ScreenBox;
                if (x >= box.X0 && x < box.X1 && y >= box.Y0 && y < box.Y1)
                {
                    return cell;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The cell's centre lies in the list's box and a press or a drop there lands on the cell. A filled cell is what the hit test finds. An empty cell is not mouse-visible (<c>UiItem.GetShouldBeMouseVisible</c>),
    /// so the hit test finds the list there and the drop finds the cell by its box (<see cref="CellUnder"/>).
    /// </summary>
    public static bool LandsOn(UiElementManager manager, UiItemList list, UiItem cell)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(cell);
        var box = cell.ScreenBox;
        var (x, y) = ((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        var view = list.ScreenBox;
        return cell.IsShown && view.X0 <= x && x < view.X1 && view.Y0 <= y && y < view.Y1 && ReferenceEquals(manager.HitTest(x, y), cell.IsEmpty ? list : cell)
            && ReferenceEquals(CellUnder(list, x, y), cell);
    }

    /// <summary>The cell's index in <paramref name="list"/> clamped to the items it shows (an empty slot past them is the end), or -1 for no cell (<c>AcceptDragObject</c> steps 1 and 7).</summary>
    public static int ListPlacement(UiItemList list, UiItem? cell)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (cell is null)
        {
            return -1;
        }

        for (var i = 0; i < list.CellCount; i++)
        {
            if (ReferenceEquals(list.CellAt(i), cell))
            {
                return Math.Min(i, list.OccupiedCount);
            }
        }

        return -1;
    }

    /// <summary>
    /// True when the player holds <paramref name="item"/> or sees it: an entry of the open container, or an object on the ground in the object table (retail-gap S10: retail's paperdoll wields such an item straight from there,
    /// <c>gmPaperDollUI::AcceptDragObject</c> 11.6096 0x004A3E80 tests no ownership). Allocation-free.
    /// </summary>
    public static bool HeldOrVisible(GameState state, uint item)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (item == 0)
        {
            return false;
        }

        if (state.Self.Inventory.Find(item).Held)
        {
            return true;
        }

        if (state.Containers.Viewed is { } view)
        {
            var entries = view.Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                if (entries[i].Guid == item)
                {
                    return true;
                }
            }
        }

        return state.Objects.TryGet(item, out var obj) && obj.ContainerId is null or 0 && obj.WielderId is null or 0 && obj.InWorld;
    }

    /// <summary>
    /// <c>ACCWeenieObject::UIAttemptWield</c> (11.6096 0x0058E3C0): a part of a stack (<paramref name="amount"/> above 0 and below the stack) is GameAction 0x019B StackableSplitToWield, anything else 0x001A GetAndWieldItem (for an
    /// item not held, ACE walks to it and picks it up first).
    /// </summary>
    public static ActionHandle SendWield(IGameSessionView session, uint item, EquipMask mask, int amount)
    {
        ArgumentNullException.ThrowIfNull(session);
        return GamePlaceRules.IsSplitting(session.State, item, amount)
            ? session.Actions.SplitToWield(item, mask, amount, ActionSource.Ui)
            : session.Actions.Wield(item, mask, ActionSource.Ui);
    }

    /// <summary>
    /// The paperdoll's ready check (<c>CPlayerSystem::AutoWield</c> 0x005617D0 and <c>gmPaperDollUI::AcceptPaperDollDragObject</c> 0x004A4DE0 call <c>IsPlayerReadyToMakeInventoryRequest(0)</c>, 0x0058DE80, before they wield):
    /// false with retail's line when a UI move is outstanding or an attack is in progress. True with no shared state.
    /// </summary>
    public static bool ReadyToWield(UiLoginContext context, GameDropState? shared)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (shared is null || GamePlaceRules.ReadyForUiMove(context.Session, shared.LastMove, out var busy))
        {
            return true;
        }

        shared.Say(busy);
        context.Manager.Services.Log.Info("retailui", "drag: the wield is refused: " + busy);
        return false;
    }

    /// <summary>The sentence the log carries for a refusal.</summary>
    public static string Describe(DropVerdict verdict) => verdict switch
    {
        DropVerdict.NoTarget => "there is no container under the pointer",
        DropVerdict.Self => "a pack cannot be put in itself",
        DropVerdict.OwnContents => "a pack cannot be put in its own contents",
        DropVerdict.AlreadyThere => "the item is already in that container",
        DropVerdict.NotHeld => "the item is not carried, or not in sight",
        DropVerdict.DoesNotFit => "the item does not fit that slot, or is worn there already",
        DropVerdict.WieldedByOther => "the item is wielded by someone else",
        DropVerdict.InCombat => "the item cannot be held in combat",
        _ => "refused",
    };

    /// <summary>The index of <paramref name="cell"/> among the list's cells, or 0 for none.</summary>
    public static int CellIndex(UiItemList list, UiItem? cell)
    {
        if (cell is null)
        {
            return 0;
        }

        for (var i = 0; i < list.CellCount; i++)
        {
            if (ReferenceEquals(list.CellAt(i), cell))
            {
                return i;
            }
        }

        return 0;
    }

    /// <summary>
    /// The mask a paperdoll drop wields at. A ring or bracelet slot asks for its own side when that side is free, else for the free side (<see cref="WieldSlotChoice"/>, as the inventory page's double click does), and when both
    /// sides are worn for the slot dropped on (the server swaps it). Any other slot sends the item's own valid locations whole, as the double click does (ACE stores the mask as given; a coat covers several slots), which includes
    /// the slot's bits. Zero when the item does not fit the slot.
    /// </summary>
    public static uint WieldMask(PlayerInventory inventory, uint slotMask, uint valid)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        if ((valid & slotMask) == 0)
        {
            return 0;
        }

        const uint pairs = (uint)(EquipMask.WristWearLeft | EquipMask.WristWearRight | EquipMask.FingerWearLeft | EquipMask.FingerWearRight);
        if ((slotMask & pairs) == 0)
        {
            return valid;
        }

        if (inventory.EquippedAt(slotMask) is null)
        {
            return slotMask;
        }

        var choice = WieldSlotChoice.Choose(inventory, valid);
        return inventory.EquippedAt(choice & pairs) is null ? choice & pairs : slotMask;
    }
}

/// <summary>
/// A target that puts the dragged item into a container: the inventory page's pack list (the container it shows), the player's own cell (the main pack), a side pack's cell (that pack), the container window's item row and its
/// own cell (the open container). With its <see cref="List"/> the drop is retail's (<c>UIElement_ItemList::AcceptDragObject</c>, 11.6096 0x004E4EE0, in <see cref="GamePlaceRules.ListDrop"/>): a merge onto a stack of its
/// kind, exact placement before the cell dropped on, the split amount, the fit fallback and retail's lines to chat; without one, the old rule (<see cref="GameDrops.Move"/> into the container, slot from the placement function).
/// </summary>
public sealed class GameContainerDrop : IUiDropTarget, IUiDragAcceptState
{
    private readonly UiLoginContext _context;
    private readonly Func<UiItem?, uint> _containerFor;
    private readonly Func<UiItem?, int>? _placementFor;

    /// <summary>A target whose container is <paramref name="containerFor"/> (given the cell under the pointer; 0 for none).</summary>
    /// <param name="context">The session the drop acts on.</param>
    /// <param name="containerFor">The container guid for the cell under the pointer, or 0.</param>
    /// <param name="highlightsCell">True when the answer shows on the cell under the pointer.</param>
    /// <param name="placementFor">The slot to put the item in, or null for the first.</param>
    /// <param name="list">The list the target is registered on: its drops follow retail's list rule (<see cref="GamePlaceRules.ListDrop"/>), the container it shows being <paramref name="listParent"/>.</param>
    /// <param name="listParent">The container <paramref name="list"/> shows (its parent container in retail's terms); null: <paramref name="containerFor"/> of no cell.</param>
    public GameContainerDrop(UiLoginContext context, Func<UiItem?, uint> containerFor, bool highlightsCell, Func<UiItem?, int>? placementFor = null, UiItemList? list = null, Func<uint>? listParent = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(containerFor);
        _context = context;
        _containerFor = containerFor;
        HighlightsCell = highlightsCell;
        _placementFor = placementFor;
        List = list;
        ListParent = listParent ?? (() => containerFor(null));
    }

    /// <inheritdoc/>
    public bool HighlightsCell { get; }

    /// <summary>The list this target stands for (null: the old rule).</summary>
    public UiItemList? List { get; }

    /// <summary>The container <see cref="List"/> shows.</summary>
    public Func<uint> ListParent { get; }

    /// <summary>What the drops share (the chat line sink, the ready check, the pending cell); the S10 wiring gives every target one instance.</summary>
    public GameDropState Shared { get; set; } = new();

    /// <summary>The verdict of the last drop, or null.</summary>
    public PlaceVerdict? LastVerdict { get; private set; }

    /// <summary>The last move a drop sent, or null.</summary>
    public ActionHandle? LastAction { get; private set; }

    /// <summary>How many drops this target sent.</summary>
    public int Drops { get; private set; }

    /// <summary>
    /// The hover answer, quiet and allocation-free (<c>UIElement_ItemList::ItemList_DragOver</c>, 0x004E4090): over an item list a container is refused and anything else taken; over a container list a non-container item is taken
    /// onto a container cell and a container anywhere; a pack never into itself or its own contents. The release decides the rest, with retail's lines.
    /// </summary>
    public bool Accepts(in UiDragPayload drag, UiItem? cell)
    {
        if (drag.ItemId == 0)
        {
            return false;
        }

        if (List is null)
        {
            return GameDrops.CheckMove(_context.Session, drag.ItemId, _containerFor(cell)) == DropVerdict.Ok;
        }

        var state = _context.Session.State;
        var isContainer = state.Objects.TryGet(drag.ItemId, out var moved) && (moved.ItemType & GamePlaceRules.ContainerType) != 0;
        if (!List.IsContainerList)
        {
            return !isContainer && (cell?.ItemId is not { } under || under == 0 || under != drag.ItemId);
        }

        if (isContainer)
        {
            return GameDrops.CheckMove(_context.Session, drag.ItemId, cell is { IsEmpty: false } c ? c.ItemId : ListParent()) == DropVerdict.Ok;
        }

        return cell is { IsEmpty: false } && GameDrops.CheckMove(_context.Session, drag.ItemId, cell.ItemId) == DropVerdict.Ok;
    }

    /// <summary>
    /// <c>UIElement_ItemList::ItemList_DragOver</c> (11.6096 0x004E4090) over <c>UIElement_UIItem::SetDragAcceptState</c>: on an item list a container is rejected (0x10000041) and anything else accepted (0x10000040); on a container
    /// list a container is accepted and another item takes 0x10000046 over a filled cell whose container has a free item slot (<c>ACCWeenieObject::GetNumEmptyItemSlots</c>), else 0x10000041. A spell or shortcut drag: none (0).
    /// </summary>
    public uint DragAcceptState(in UiDragPayload drag, UiItem? cell)
    {
        if (List is null || drag.ItemId == 0 || cell is null)
        {
            return 0;
        }

        var state = _context.Session.State;
        var isContainer = state.Objects.TryGet(drag.ItemId, out var moved) && (moved.ItemType & GamePlaceRules.ContainerType) != 0;
        if (!List.IsContainerList)
        {
            return isContainer ? UiItem.DragRejectState : UiItem.DragAcceptState;
        }

        if (isContainer)
        {
            return UiItem.DragAcceptState;
        }

        return !cell.IsEmpty && GamePlaceRules.HasEmptyItemSlot(state, cell.ItemId) ? UiItem.DragIntoContainerState : UiItem.DragRejectState;
    }

    /// <inheritdoc/>
    public string? Refusal(in UiDragPayload drag, UiItem? cell)
    {
        if (List is null)
        {
            return GameDrops.Describe(GameDrops.CheckMove(_context.Session, drag.ItemId, _containerFor(cell)));
        }

        var verdict = Decide(drag, cell);
        Shared.Say(verdict.Line); // the release's lines (notice 0x1A), once
        return verdict.Line ?? "the list does not take it there";
    }

    /// <inheritdoc/>
    public void Drop(in UiDragPayload drag, UiItem? cell)
    {
        var session = _context.Session;
        if (List is null)
        {
            var container = _containerFor(cell);
            var placement = _placementFor?.Invoke(cell) ?? 0;
            Drops++;
            LastAction = GameDrops.Move(session, drag.ItemId, container, placement, drag.Amount);
            _context.Manager.Input.Drag.KeepGhostUntil(LastAction);
            _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"drag: item 0x{drag.ItemId:X8} dropped into container 0x{container:X8}: {LastAction.Summary}"));
            return;
        }

        if (!GamePlaceRules.ReadyForUiMove(session, Shared.LastMove, out var busy))
        {
            Shared.Say(busy);
            return;
        }

        var verdict = Decide(drag, cell);
        LastVerdict = verdict;
        if (!verdict.Sends)
        {
            Shared.Say(verdict.Line);
            _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"drag: item 0x{drag.ItemId:X8} on 0x{List.ElementId:X8}: refused ({verdict.Line ?? "no move"}); nothing was sent"));
            return;
        }

        Drops++;
        LastAction = GameDrops.Send(session, drag.ItemId, verdict);
        Shared.Sent(_context, drag.ItemId, LastAction, verdict);
        if (verdict.Pending)
        {
            Shared.ShowPending(drag.ItemId, verdict.Target, verdict.PendingIndex, LastAction, inPlayer: false);
        }

        _context.Manager.Input.Drag.KeepGhostUntil(LastAction);
        _context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"drag: item 0x{drag.ItemId:X8} x{verdict.Amount} {verdict.Kind} into 0x{verdict.Target:X8} slot {verdict.Placement}: {LastAction?.Summary}"));
    }

    private PlaceVerdict Decide(in UiDragPayload drag, UiItem? cell)
    {
        var list = List!;
        if (cell is null)
        {
            var drag2 = _context.Manager.Input.Drag;
            cell = GameDrops.CellUnder(list, drag2.LastReleaseX, drag2.LastReleaseY); // an empty slot is not mouse-visible, so the hit test passes it: retail's GetItemUnderMouse finds it by its box
        }

        var index = GameDrops.ListPlacement(list, cell);
        var cellItem = cell is { IsEmpty: false } ? cell.ItemId : 0u;
        if (index < 0 && list.CellCount == 1 && list.CellAt(0) is { } only)
        {
            index = 0; // a one-cell list (the player's own cell, a container's own cell): its cell answers even while empty
            cellItem = only.ItemId;
        }

        var split = drag.Amount > 0 ? drag.Amount : GamePlaceRules.StackOf(_context.Session.State, drag.ItemId).Stack;
        var pending = Shared.PendingIn(ListParent());
        var crossList = (_context.Manager.Services.RetailGlitches & UiRetailGlitches.DropCrossListNoMove) != 0;
        return GamePlaceRules.ListDrop(_context.Session.State, drag.ItemId, cellItem, index, ListParent(), list.IsContainerList, list.OccupiedCount, split, pending, Shared.Traded, crossList, _context.Manager.Services.MaterialName);
    }
}

/// <summary>
/// What the drop targets share (retail-gap S10): retail's one-at-a-time request (<c>ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest</c>, 11.6096 0x0058DE80: the last UI move's handle), the chat sink for the lines
/// (notice 0x1A: <c>ECM_UI::SendNotice_DisplayStringInfo</c>), the trade window's traded test, the inventory page's open container (<c>gmInventoryUI</c>'s <c>mOpenContainerID</c>) and the pending cell
/// (<c>UIElement_ItemList::SetAsPendingItem</c> 0x004E3240, <c>gmInventoryUI::RecvNotice_ShowPendingInPlayer</c> 0x004A6EC0), cleared when the move's handle completes.
/// </summary>
public sealed class GameDropState
{
    /// <summary>Where retail's lines go (the shell's chat); null logs them only.</summary>
    public Action<string>? Chat { get; set; }

    /// <summary>True for an item in the trade window (the trade window sets it); null: nothing is traded.</summary>
    public Func<uint, bool>? Traded { get; set; }

    /// <summary>The inventory page's open container (the player, or a side pack), or null.</summary>
    public Func<uint>? OpenContainer { get; set; }

    /// <summary>The player's options as the options page holds them (a change on its way included), for MainPackPreferred; null reads the model's option word.</summary>
    public GameOptions? Options { get; set; }

    /// <summary>Makes an object the one selected object (<c>ACCWeenieObject::SetSelectedObject</c>; the S10 wiring sets it): a merge selects the stack it merged into (<c>ItemHolder::AttemptMerge</c>, 11.6096 0x00588720). Null: nothing.</summary>
    public Action<uint>? Select { get; set; }

    /// <summary>The last UI move other than a split to the wield slot (retail records none for that one), or null.</summary>
    public ActionHandle? LastMove { get; private set; }

    /// <summary>The pending cell: the item, its container and index, and the move's handle; null for none.</summary>
    public (uint Item, uint Container, int Index, ActionHandle Handle, bool InPlayer)? Pending => _pending is { } p && !p.Handle.IsCompleted ? p : null;

    /// <summary>The lines said so far (a test reads them).</summary>
    public IReadOnlyList<string> Lines => _lines;

    /// <summary>A stack was merged into another: (from, to) (<c>CM_UI::SendNotice_FullMergingItem</c>, 11.6096 0x0047A050; the hotbar moves a shortcut to the merged-into stack, <c>GameHotbar.MoveMergedShortcut</c>).</summary>
    public event Action<uint, uint>? MergeSent;

    /// <summary>The pending cell changed (the inventory page redraws).</summary>
    public event Action? PendingChanged;

    private readonly List<string> _lines = [];
    private (uint Item, uint Container, int Index, ActionHandle Handle, bool InPlayer)? _pending;

    /// <summary>Says <paramref name="line"/> (each of its lines) in chat; null says nothing.</summary>
    public void Say(string? line)
    {
        if (string.IsNullOrEmpty(line))
        {
            return;
        }

        foreach (var one in line.Split('\n'))
        {
            _lines.Add(one);
            Chat?.Invoke(one);
        }
    }

    /// <summary>The item a placement waits for in <paramref name="container"/>'s list, or 0.</summary>
    public uint PendingIn(uint container) => Pending is { } p && p.Container == container && !p.InPlayer ? p.Item : 0;

    /// <summary>A move was sent: it is the outstanding request; a merge is announced and selects the stack it merged into (<c>AttemptMerge</c>: <c>SendNotice_FullMergingItem</c>, then <c>SetSelectedObject(mergeTo)</c>).</summary>
    public void Sent(UiLoginContext context, uint item, ActionHandle? handle, in PlaceVerdict verdict)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (handle is not null)
        {
            LastMove = handle;
        }

        if (verdict.Kind == PlaceKind.Merge)
        {
            Select?.Invoke(verdict.Target);
            MergeSent?.Invoke(item, verdict.Target);
        }
    }

    /// <summary>
    /// A wield was sent from the paperdoll (<c>ACCWeenieObject::UIAttemptWield</c>, 11.6096 0x0058E3C0): a whole item's GetAndWieldItem is the outstanding request (retail's <c>prevRequest</c> 7); a split to the wield slot
    /// (<paramref name="splitting"/>) is not recorded, as retail records none for it.
    /// </summary>
    public void SentWield(ActionHandle? handle, bool splitting)
    {
        if (handle is not null && !splitting)
        {
            LastMove = handle;
        }
    }

    /// <summary>Shows a ghosted pending cell for <paramref name="item"/> at <paramref name="index"/> of <paramref name="container"/>'s list until <paramref name="handle"/> completes.</summary>
    public void ShowPending(uint item, uint container, int index, ActionHandle? handle, bool inPlayer)
    {
        if (handle is null || handle.IsCompleted)
        {
            return;
        }

        _pending = (item, container, index, handle, inPlayer);
        PendingChanged?.Invoke();
    }

    /// <summary>Forgets a pending cell whose move completed; true when one went (the page redraws).</summary>
    public bool StepPending()
    {
        if (_pending is { } p && p.Handle.IsCompleted)
        {
            _pending = null;
            PendingChanged?.Invoke();
            return true;
        }

        return false;
    }
}

/// <summary>
/// The world view as a drop target (<c>UIElement_SmartBoxWrapper::HandleDropRelease</c>, 11.6096 0x004E6110, then <c>ItemHolder::AttemptPlaceIn3D</c> 0x00589430 over the object under the pointer: <see cref="GamePlaceRules.WorldDrop"/>):
/// every item drag is taken and the release decides with retail's lines: on the player into the pack, on a stack a merge, on a vendor a sale (the vendor window's hook), on a trading partner a trade (the trade window's hook), on a
/// creature a give of the split, on the open container into it, anywhere else to the ground (a part split to the ground), in the air refused.
/// </summary>
public sealed class GameWorldDrop(UiLoginContext context) : IUiDropTarget
{
    /// <inheritdoc/>
    public bool HighlightsCell => false;

    /// <summary>The last drop sent, or null.</summary>
    public ActionHandle? LastAction { get; private set; }

    /// <summary>The verdict of the last drop, or null.</summary>
    public PlaceVerdict? LastVerdict { get; private set; }

    /// <summary>How many drops this target sent.</summary>
    public int Drops { get; private set; }

    /// <summary>What the drops share; the S10 wiring gives every target one instance.</summary>
    public GameDropState Shared { get; set; } = new();

    /// <summary>The object under the screen point (the world pick, <c>UIElement_SmartBoxWrapper::FindObject</c> 0x004E60C0), 0 for none; the play mode sets it. Null: no object is ever under the pointer.</summary>
    public Func<int, int, uint>? ObjectAt { get; set; }

    /// <summary>True while the player stands on the ground (the live body's contact); the play mode sets it. Null: on the ground.</summary>
    public Func<bool>? OnGround { get; set; }

    /// <summary>The vendor window's sale of a whole stack to a vendor (<see cref="GameVendorPanel.SellFromWorld"/>, which GamePanels.S11.cs sets): (vendor, item). Null sends nothing, logged once as an error.</summary>
    public Action<uint, uint>? SellToVendor { get; set; }

    /// <summary>True when a drop on <c>target</c> opens or adds to a trade (the DragItemOnPlayerOpensSecureTrade option, S14 sets it); null: no trade branch.</summary>
    public Func<uint, bool>? TradesWith { get; set; }

    /// <summary>The trade window's offer of an item to a player (S14 sets it): (player, item). Null sends nothing, logged once as an error.</summary>
    public Action<uint, uint>? TradeWith { get; set; }

    /// <inheritdoc/>
    public bool Accepts(in UiDragPayload drag, UiItem? cell) => drag.ItemId != 0;

    /// <inheritdoc/>
    public string? Refusal(in UiDragPayload drag, UiItem? cell) => "a spell or a shortcut is not dropped on the world";

    /// <inheritdoc/>
    public void Drop(in UiDragPayload drag, UiItem? cell)
    {
        var session = context.Session;
        var drag2 = context.Manager.Input.Drag;
        var under = ObjectAt?.Invoke(drag2.LastReleaseX, drag2.LastReleaseY) ?? 0;
        var split = drag.Amount > 0 ? drag.Amount : GamePlaceRules.StackOf(session.State, drag.ItemId).Stack;
        if (!GamePlaceRules.ReadyForUiMove(session, Shared.LastMove, out var busy))
        {
            Shared.Say(busy);
            return;
        }

        var verdict = GamePlaceRules.WorldDrop(session.State, drag.ItemId, under, OnGround?.Invoke() ?? true, split, Shared.Traded, TradesWith, materialName: context.Manager.Services.MaterialName);
        LastVerdict = verdict;
        LastAction = GameDrops.Carry(context, Shared, this, drag.ItemId, split, verdict);

        if (LastAction is not null)
        {
            Drops++;
            drag2.KeepGhostUntil(LastAction);
        }

        context.Manager.Services.Log.Info("retailui", string.Create(CultureInfo.InvariantCulture, $"drag: item 0x{drag.ItemId:X8} x{split} dropped on the world view over 0x{under:X8}: {verdict.Kind} {(verdict.Line is null ? string.Empty : "(" + verdict.Line.Replace('\n', ' ') + ") ")}{LastAction?.Summary}"));
    }
}

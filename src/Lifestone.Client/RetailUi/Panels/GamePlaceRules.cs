using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What a placement rule decided (<see cref="PlaceVerdict.Kind"/>).</summary>
public enum PlaceKind
{
    /// <summary>Nothing is sent (<see cref="PlaceVerdict.Line"/> says why, or the refusal is silent).</summary>
    Refuse,

    /// <summary>GameAction 0x0054 StackableMerge {item, <see cref="PlaceVerdict.Target"/>, <see cref="PlaceVerdict.Amount"/>}.</summary>
    Merge,

    /// <summary>GameAction 0x0019 PutItemInContainer {item, <see cref="PlaceVerdict.Target"/>, <see cref="PlaceVerdict.Placement"/>} (a pick-up for an item not held).</summary>
    Place,

    /// <summary>GameAction 0x0055 StackableSplitToContainer {item, <see cref="PlaceVerdict.Target"/>, <see cref="PlaceVerdict.Placement"/>, <see cref="PlaceVerdict.Amount"/>}.</summary>
    Split,

    /// <summary>GameAction 0x00CD GiveObjectRequest {<see cref="PlaceVerdict.Target"/>, item, <see cref="PlaceVerdict.Amount"/>}.</summary>
    Give,

    /// <summary>GameAction 0x001B DropItem {item}.</summary>
    Drop,

    /// <summary>GameAction 0x0056 StackableSplitTo3D {item, <see cref="PlaceVerdict.Amount"/>}.</summary>
    SplitTo3D,

    /// <summary>The whole stack is offered to the vendor <see cref="PlaceVerdict.Target"/> (<c>ClientUISystem::AttemptSellToVendor</c>, 11.6096 0x00564DB0; the vendor window's hook).</summary>
    Sell,

    /// <summary>The item is offered in a trade with <see cref="PlaceVerdict.Target"/> (<c>ClientTradeSystem::AttemptToTradeItem</c>, 0x0056ED30; the trade window's hook).</summary>
    Trade,

    /// <summary>The item goes into the pack (<c>CPlayerSystem::PlaceInBackpack</c>, 0x0055E5E0): <see cref="GamePlaceRules.PlaceInBackpack"/> decides.</summary>
    Backpack,
}

/// <summary>An object's place as retail's weenie keeps it (<see cref="GamePlaceRules.PositionStateOf"/>; <c>ACCWeenieObject::current_state</c>).</summary>
public enum PositionState
{
    /// <summary>Neither in a container nor worn (0).</summary>
    Free,

    /// <summary>Worn or wielded at a location (1).</summary>
    Worn,

    /// <summary>In a container (2).</summary>
    Contained,
}

/// <summary>
/// A placement decision: <see cref="Kind"/>, its target and amount, the chat line retail prints (notice 0x1A; with a ground drop after a refused merge or a full open chest, both), and whether a ghosted pending cell shows where the
/// pointer was (<see cref="Pending"/>, at <see cref="PendingIndex"/>) until the server answers.
/// </summary>
public readonly record struct PlaceVerdict(PlaceKind Kind, uint Target = 0, int Placement = 0, int Amount = 0, string? Line = null, bool Pending = false, int PendingIndex = -1)
{
    /// <summary>A refusal with <paramref name="line"/> (null: silent).</summary>
    public static PlaceVerdict Refused(string? line = null) => new(PlaceKind.Refuse, Line: line);

    /// <summary>True when something is sent.</summary>
    public bool Sends => Kind != PlaceKind.Refuse;
}

/// <summary>
/// Retail's placement rules (retail-gap S10, docs/retail-ui.md section 23.10), pure over the session's state: <c>ItemHolder</c> (11.6096 0x00587D30 to 0x00589430: <c>GetObjectSplitSize</c>, <c>IsMergeAttemptLegal</c> 0x00587D60,
/// <c>AttemptMerge</c> 0x00588720, <c>AttemptAutoMerge</c> 0x00588A70, <c>WillItemFitInContainer</c> 0x00588B90, <c>IsDragIntoContainerAttemptLegal</c> 0x00588CC0, <c>AttemptToPlaceInContainer</c> 0x00588F70,
/// <c>AttemptPlaceIn3D</c> 0x00589430, <c>_IsItemLegal</c> 0x00587EF0, <c>_IsContainerLegal</c> 0x005887E0), <c>UIElement_ItemList::AcceptDragObject</c> (0x004E4EE0), <c>CPlayerSystem::PlaceInBackpack</c> (0x0055E5E0) and
/// <c>ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest</c> (0x0058DE80). Every rule reads the live object table and inventory model; no game number is typed here.
/// </summary>
/// <remarks>
/// <para><b>Quiet and loud.</b> The hover highlight runs every pointer move and must be quiet: its callers ignore <see cref="PlaceVerdict.Line"/>. The lines go to chat only from a release.</para>
/// <para><b>Names.</b> A line names an object through <see cref="RetailObjectName"/>; each rule that writes one takes the caller's material lookup (<c>materialName</c>, the shell's <see cref="UiServices.MaterialName"/>; null names no
/// material).</para>
/// <para><b>A merge onto a stack she does not hold</b> (a ground stack, the open chest's): retail's <c>IsMergeAttemptLegal</c> tests no ownership, and ACE merges into any stack in <c>LocationsICanMove</c>
/// (<c>Player_Inventory.cs</c> 499; a corpse's stack it refuses), so <see cref="MergeTargetReachable"/> takes the stacks the player holds or sees.</para>
/// </remarks>
public static class GamePlaceRules
{
    /// <summary>ItemType Container (0x200): a pack, a chest, a corpse.</summary>
    public const uint ContainerType = 0x200;

    /// <summary>ItemType Creature (0x10) exactly: a creature or a character.</summary>
    public const uint CreatureType = ItemTypeIds.Creature;

    /// <summary>ObjectDescriptionFlag Openable (0x1).</summary>
    public const uint OpenableFlag = 0x1;

    /// <summary>ObjectDescriptionFlag Stuck (0x4).</summary>
    public const uint StuckFlag = 0x4;

    /// <summary>ObjectDescriptionFlag Vendor (0x200).</summary>
    public const uint VendorFlag = 0x200;

    // The player's ItemsCapacity and ContainersCapacity (ACE PropertyInt 6 and 7), read from the PlayerDescription when her own object sent neither field.
    private const uint ItemsCapacityProperty = 6;
    private const uint ContainersCapacityProperty = 7;

    /// <summary>An object's stack facts: its stack (1 for none), maximum stack (1: not stackable) and weenie class; <c>Known</c> false for an object not in the table.</summary>
    public readonly record struct StackFacts(int Stack, int MaxStack, uint WeenieClass, bool Known);

    /// <summary>The stack facts of <paramref name="guid"/>.</summary>
    public static StackFacts StackOf(GameState state, uint guid)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (guid == 0 || !state.Objects.TryGet(guid, out var obj))
        {
            return new StackFacts(1, 1, 0, false);
        }

        var (stack, max, wcid) = obj.StackFields();
        return new StackFacts(Math.Max(1, stack), Math.Max(1, max), wcid, true);
    }

    /// <summary>True when <paramref name="amount"/> is a part of <paramref name="item"/>'s stack (<c>splitSize &lt; maxSplitSize</c>).</summary>
    public static bool IsSplitting(GameState state, uint item, int amount) => amount > 0 && amount < StackOf(state, item).Stack;

    /// <summary>The player's guid (the main pack's container).</summary>
    public static uint PlayerOf(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var self = state.Self;
        return self.Inventory.Owner != 0 ? self.Inventory.Owner : self.Guid;
    }

    /// <summary>The appropriate name of <paramref name="guid"/>, or an empty string for an unknown object.</summary>
    public static string NameOf(GameState state, uint guid, Func<uint, string?>? materialName, bool playerIsBackpack = false) =>
        state.Objects.TryGet(guid, out var obj) ? RetailObjectName.Of(obj, RetailNameType.Appropriate, materialName, playerIsBackpack) : string.Empty;

    /// <summary>
    /// <c>ItemHolder::IsMergeAttemptLegal</c> (0x00587D60): both known stackables, not the same object, neither traded, the same weenie class and the target below its maximum. <paramref name="line"/> is retail's (null when the two
    /// are not both stackables: no merge is attempted).
    /// </summary>
    public static bool MergeLegal(GameState state, uint from, uint to, Func<uint, bool>? traded, out string? line)
    {
        line = null;
        var a = StackOf(state, from);
        var b = StackOf(state, to);
        if (from == to || !a.Known || !b.Known || a.MaxStack <= 1 || b.MaxStack <= 1)
        {
            return false;
        }

        if (traded is not null && (traded(from) || traded(to)))
        {
            line = "You cannot merge items while they are being traded.";
            return false;
        }

        if (a.WeenieClass != b.WeenieClass)
        {
            line = "You cannot merge different types of items.";
            return false;
        }

        if (b.Stack >= b.MaxStack)
        {
            line = "The destination stack is already full.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// True when a merge onto <paramref name="to"/> can be sent: the player holds the target stack or sees it (an entry of the open container, a stack on the ground), the places ACE looks in
    /// (<c>SearchLocations.LocationsICanMove</c>, <c>Player_Inventory.cs</c> 499). Retail's <c>IsMergeAttemptLegal</c> (0x00587D60) tests no ownership at all; a stack the client does not see cannot be under the pointer.
    /// </summary>
    public static bool MergeTargetReachable(GameState state, uint to) => GameDrops.HeldOrVisible(state, to);

    /// <summary>The merge amount (<c>AttemptMerge</c>): the smaller of the split and the target's room.</summary>
    public static int MergeAmount(GameState state, int split, uint to)
    {
        var b = StackOf(state, to);
        return Math.Max(1, Math.Min(split, b.MaxStack - b.Stack));
    }

    /// <summary>
    /// <c>ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest</c> (11.6096 0x0058DE80), the one readiness rule of the UI's uses, wears and drags (<see cref="GameItemUse"/>, <see cref="GameDrops.ReadyToWield"/>, the drop targets):
    /// no UI move outstanding ("You can only move or use one item at a time"; <paramref name="last"/> is <see cref="GameDropState.LastMove"/>, retail's <c>prevRequest</c>, which the <c>UIAttempt*</c> sends set and the server's answer
    /// for that object clears; a use sets none) and no attack in progress ("You cannot move or use an item while attacking": <c>ClientCombatSystem::HandleCommenceAttackEvent</c> 0x0056BA60 sets it, <c>HandleAttackDoneEvent</c>
    /// 0x0056D250 clears it on any code: the session's <see cref="AttackSequence.Commenced"/>, which the own swing and a launch leave clear). Retail's flag never times out; the Action API's handles do (its policy).
    /// </summary>
    public static bool ReadyForUiMove(IGameSessionView session, ActionHandle? last, out string? line)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (last is not null && !last.IsCompleted)
        {
            line = TradeLockText.OneAtATime;
            return false;
        }

        if (session.Attack.Commenced)
        {
            line = TradeLockText.WhileAttacking;
            return false;
        }

        line = null;
        return true;
    }

    /// <summary><c>ItemHolder::_IsItemLegal</c> (0x00587EF0): why <paramref name="item"/> cannot be placed, or null.</summary>
    public static string? ItemLegalLine(GameState state, uint item, Func<uint, string?>? materialName = null)
    {
        if (!state.Objects.TryGet(item, out var obj))
        {
            return "That item is not valid!";
        }

        var player = PlayerOf(state);
        if (item == player)
        {
            return "You cannot place yourself within a container!";
        }

        if (obj.ItemType == CreatureType)
        {
            return "You cannot pick up creatures!";
        }

        var held = state.Self.Inventory.Find(item).Held;
        if ((obj.DescriptionFlags & StuckFlag) != 0 && obj.ContainerId is null or 0 && obj.WielderId is null or 0)
        {
            return "The " + RetailObjectName.Appropriate(obj, materialName) + " cannot be picked up!";
        }

        if (!held && obj.WielderId is { } wielder && wielder != 0 && wielder != player)
        {
            return "The " + RetailObjectName.Appropriate(obj, materialName) + " is being wielded by someone else!";
        }

        if ((obj.ItemType & ContainerType) != 0 && (obj.Capacities().Containers ?? 0) > 0)
        {
            return "The " + RetailObjectName.Appropriate(obj, materialName) + " can't be picked up!";
        }

        return null;
    }

    /// <summary><c>ItemHolder::_IsContainerLegal</c> (0x005887E0): why <paramref name="container"/> cannot take <paramref name="item"/>, or null.</summary>
    public static string? ContainerLegalLine(GameState state, uint item, uint container, Func<uint, bool>? traded, Func<uint, string?>? materialName = null)
    {
        if (!state.Objects.TryGet(container, out var obj))
        {
            return "The destination container is not valid!";
        }

        if (container == item)
        {
            return "You cannot place an object within itself!";
        }

        if (!OpenOrOwn(state, container, obj))
        {
            return "The " + RetailObjectName.Appropriate(obj, materialName) + " is locked";
        }

        if (traded?.Invoke(container) == true)
        {
            return "The " + RetailObjectName.Appropriate(obj, materialName) + " is being traded";
        }

        if (!HookAllows(state, item, obj, out var notOwner))
        {
            return notOwner ? HookRefusedText + HookNotOwnerText : HookRefusedText;
        }

        return null;
    }

    /// <summary>The line of a hook that does not take the item (<c>_IsContainerLegal</c>).</summary>
    public const string HookRefusedText = "That item cannot be placed on the hook.";

    /// <summary>The sentence appended to <see cref="HookRefusedText"/> when the hook's house has no owner (<c>_IsContainerLegal</c>).</summary>
    public const string HookNotOwnerText = " You must own the house to manipulate the hook.";

    /// <summary>
    /// <c>ItemHolder::CheckHookStatus</c> (11.6096 0x00587CC0): a container with no hook type or no hook item types takes anything; a hook takes nothing while its house has no owner (<paramref name="notOwner"/>), and else
    /// an item whose own hook type shares a bit with the hook's and whose item type shares a bit with the hook's item types. An item the table does not hold is refused, as retail's test of a null object is.
    /// The fields are the CreateObjects' (ACE sends HookType, HookItemTypes and the linked house's owner, <c>WorldObject_Networking.cs</c> 162-200).
    /// </summary>
    public static bool HookAllows(GameState state, uint item, WorldObject container, out bool notOwner)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(container);
        notOwner = false;
        if (!state.Objects.TryGet(item, out var moved))
        {
            return false;
        }

        var (hookType, hookItems, houseOwner) = container.HookFields();
        if (hookType == 0 || hookItems == 0)
        {
            return true;
        }

        if (houseOwner == 0)
        {
            notOwner = true;
            return false;
        }

        var itemHook = moved.HookFields().HookType;
        return (itemHook & hookType) != 0 && (hookItems & moved.ItemType) != 0;
    }

    /// <summary>
    /// <c>ItemHolder::WillItemFitInContainer</c> (0x00588B90): not the item itself, the container openable or the player (or a held pack), not traded, the hook test passed (<see cref="HookAllows"/>); for a container item the
    /// containers capacity (-1 no limit) above what it holds, or the item already in it; for an item the items capacity above what it holds, or (a whole move) the item already in it. A container the model does not hold
    /// takes nothing (retail's <c>GetWeenieObject</c> is null).
    /// </summary>
    public static bool Fits(GameState state, uint item, uint container, bool splitting, Func<uint, bool>? traded = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (item == container || container == 0 || !state.Objects.TryGet(container, out var obj))
        {
            return false;
        }

        var player = PlayerOf(state);
        var inventory = state.Self.Inventory;
        if (!OpenOrOwn(state, container, obj))
        {
            return false;
        }

        if (traded?.Invoke(container) == true || !HookAllows(state, item, obj, out _))
        {
            return false;
        }

        var isContainer = state.Objects.TryGet(item, out var moved) && (moved.ItemType & ContainerType) != 0;
        if (isContainer)
        {
            var held = container == player ? inventory.SidePacks.Count : 0;
            var already = container == player && Contains(inventory.SidePacks, item);
            var most = CapacityOf(state, container, obj, containers: true);
            return Unlimited(most) || most > held || already;
        }

        var count = ItemsIn(state, container, out var inIt, item);
        var capacity = CapacityOf(state, container, obj, containers: false);
        return Unlimited(capacity) || capacity > count || (!splitting && inIt);
    }

    /// <summary>
    /// <c>ACCWeenieObject::GetNumEmptyItemSlots</c> (11.6096 0x0058CD00) is not 0: the items capacity <see cref="Fits"/> reads above what the container holds, or no limit. The drag hover asks it, so the highlight and
    /// the release read one capacity. Retail subtracts and tests the difference against 0, which differs from this only for a container holding more than its capacity, and ACE never fills one past it
    /// (<c>Container.TryAddToInventory</c>: a capacity at or below the count refuses). A container the model does not hold has none.
    /// </summary>
    public static bool HasEmptyItemSlot(GameState state, uint container)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (container == 0 || !state.Objects.TryGet(container, out var obj))
        {
            return false;
        }

        var capacity = CapacityOf(state, container, obj, containers: false);
        return Unlimited(capacity) || capacity > ItemsIn(state, container, out _, 0);
    }

    // The capacity WillItemFitInContainer reads from the container's description. An absent field is 0 (PublicWeenieDesc::Clear zeroes both), so such a container holds none; ACE sends ItemsCapacity for every container
    // that has one (WorldObject_Networking: the ItemsCapacity header flag whenever ItemCapacity is set; chests and corpses 120, the player 102). The player's own object may come without the fields in a test or a stand-in;
    // then her PropertyInt 6 or 7 from the PlayerDescription, and with neither retail's cleared field: 0, nothing fits.
    private static int CapacityOf(GameState state, uint container, WorldObject obj, bool containers)
    {
        var (items, packs) = obj.Capacities();
        if ((containers ? packs : items) is { } sent)
        {
            return sent;
        }

        if (container != PlayerOf(state))
        {
            return 0;
        }

        return state.Self.Qualities.TryGetInt(containers ? ContainersCapacityProperty : ItemsCapacityProperty, out var quality) ? quality : 0;
    }

    // Retail compares the capacity with -1 for no limit; the description carries it as a byte (255).
    private static bool Unlimited(int capacity) => capacity < 0 || capacity == byte.MaxValue;

    /// <summary>The items <paramref name="container"/> holds as the model has it (the main pack for the player, a side pack's, the viewed container's entries), and whether <paramref name="item"/> is one.</summary>
    public static int ItemsIn(GameState state, uint container, out bool holdsItem, uint item)
    {
        var inventory = state.Self.Inventory;
        IReadOnlyList<InventoryEntry>? list = container == PlayerOf(state) ? inventory.Pack : inventory.Find(container).Held ? inventory.ItemsIn(container) : null;
        if (list is not null)
        {
            holdsItem = Contains(list, item);
            return list.Count;
        }

        if (state.Containers.Viewed is { } view && view.Guid == container)
        {
            holdsItem = false;
            for (var i = 0; i < view.Entries.Count; i++)
            {
                holdsItem |= view.Entries[i].Guid == item;
            }

            return view.Entries.Count;
        }

        holdsItem = false;
        return 0;
    }

    /// <summary>
    /// <c>ItemHolder::AttemptToPlaceInContainer</c> (0x00588F70): the legality lines, then with <paramref name="autoMerge"/> the first stack in <paramref name="top"/>'s contents a merge is legal with and whose room takes the whole
    /// split (<c>AttemptAutoMerge</c>), then the container: <paramref name="preferred"/> when it fits, else <paramref name="top"/>, else the first of the player's side packs that fits; none fits: retail's "completely full" lines.
    /// A part of a stack is a split (0x0055), anything else a put (0x0019).
    /// </summary>
    public static PlaceVerdict ChooseContainer(GameState state, uint item, uint top, uint preferred, bool autoMerge, int placement, int split, Func<uint, bool>? traded = null, Func<uint, string?>? materialName = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (ItemLegalLine(state, item, materialName) is { } itemLine)
        {
            return PlaceVerdict.Refused(itemLine);
        }

        if (ContainerLegalLine(state, item, top, traded, materialName) is { } containerLine)
        {
            return PlaceVerdict.Refused(containerLine);
        }

        if (preferred != 0 && (preferred == item || ContainerLegalLine(state, item, preferred, traded, materialName) is not null))
        {
            preferred = 0; // the preferred container is validated first and dropped when it fails
        }

        var splitting = IsSplitting(state, item, split);
        var amount = splitting ? split : StackOf(state, item).Stack;
        if (autoMerge && AutoMergeTarget(state, item, top, amount, traded) is var to && to != 0)
        {
            return new PlaceVerdict(PlaceKind.Merge, to, 0, MergeAmount(state, amount, to));
        }

        var player = PlayerOf(state);
        uint chosen = 0;
        if (preferred != 0 && Fits(state, item, preferred, splitting, traded))
        {
            chosen = preferred;
        }
        else if (Fits(state, item, top, splitting, traded))
        {
            chosen = top;
        }
        else if (top == player)
        {
            var packs = state.Self.Inventory.SidePacks;
            for (var i = 0; i < packs.Count && chosen == 0; i++)
            {
                if (Fits(state, item, packs[i].Guid, splitting, traded))
                {
                    chosen = packs[i].Guid;
                }
            }
        }

        if (chosen == 0)
        {
            var isContainer = state.Objects.TryGet(item, out var moved) && (moved.ItemType & ContainerType) != 0;
            if (top == player)
            {
                return PlaceVerdict.Refused(isContainer ? NameOf(state, top, materialName) + " can carry no more containers!" : NameOf(state, top, materialName, playerIsBackpack: true) + " is completely full!");
            }

            return PlaceVerdict.Refused(isContainer ? "The " + NameOf(state, top, materialName) + " can fit no more containers!" : "The " + NameOf(state, top, materialName) + " is completely full!");
        }

        var at = Math.Max(0, placement); // AttemptToPlaceInContainer passes i_place to whichever container it chose; ACE inserts at it, an index past the items landing last (Container.TryAddToInventory)
        return splitting ? new PlaceVerdict(PlaceKind.Split, chosen, at, split) : new PlaceVerdict(PlaceKind.Place, chosen, at, amount);
    }

    /// <summary>
    /// <c>ItemHolder::AttemptAutoMerge</c> (0x00588A70): the first stack in <paramref name="top"/>'s whole contents a merge is legal with and whose room is at least the amount; 0 for none. The order is
    /// <c>ACCWeenieObject::GetExhaustiveContainedItemsList</c>'s (0x0058CD40): the container's own items in order, then each container it holds, in order, with its items in order; for the player the main pack, then
    /// each side pack. The open chest's contents are its entries as the server listed them.
    /// </summary>
    public static uint AutoMergeTarget(GameState state, uint item, uint top, int amount, Func<uint, bool>? traded)
    {
        ArgumentNullException.ThrowIfNull(state);
        var inventory = state.Self.Inventory;
        var player = PlayerOf(state);
        if (top == player)
        {
            if (FirstMerge(state, inventory.Pack, item, amount, traded) is var main && main != 0)
            {
                return main;
            }

            var packs = inventory.SidePacks;
            for (var i = 0; i < packs.Count; i++)
            {
                if (FirstMerge(state, inventory.ItemsIn(packs[i].Guid), item, amount, traded) is var inPack && inPack != 0)
                {
                    return inPack;
                }
            }

            return 0;
        }

        if (inventory.Find(top).Held)
        {
            return FirstMerge(state, inventory.ItemsIn(top), item, amount, traded);
        }

        if (state.Containers.Viewed is { } view && view.Guid == top)
        {
            var entries = view.Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                if (MergeFits(state, item, entries[i].Guid, amount, traded))
                {
                    return entries[i].Guid;
                }
            }
        }

        return 0;
    }

    private static uint FirstMerge(GameState state, IReadOnlyList<InventoryEntry> list, uint item, int amount, Func<uint, bool>? traded)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (MergeFits(state, item, list[i].Guid, amount, traded))
            {
                return list[i].Guid;
            }
        }

        return 0;
    }

    // AttemptAutoMerge's test of one stack: a quiet legal merge and room for the whole amount.
    private static bool MergeFits(GameState state, uint item, uint guid, int amount, Func<uint, bool>? traded)
    {
        if (!MergeLegal(state, item, guid, traded, out _))
        {
            return false;
        }

        var b = StackOf(state, guid);
        return b.MaxStack - b.Stack >= amount;
    }

    /// <summary>
    /// <c>UIElement_ItemList::AcceptDragObject</c> (0x004E4EE0): a drop on a cell of an item list or a container list. <paramref name="cellIndex"/> is the cell's index (-1 for no cell), <paramref name="cellItem"/> its object (0
    /// for an empty slot), <paramref name="listParent"/> the container the list shows, <paramref name="listCount"/> how many items it shows, <paramref name="pendingItem"/> the item a placement already waits for in this list (0 for
    /// none). The merge, the no-move cases, the pending cell and the index adjustment are retail's. <paramref name="retailCrossListNoMove"/> restores retail's glitch: the no-move comparison also runs when the target is the cell's
    /// own container, so the cell's index is compared with the item's place in another list (<c>--retail-drop-cross-list-no-move</c>).
    /// </summary>
    public static PlaceVerdict ListDrop(GameState state, uint item, uint cellItem, int cellIndex, uint listParent, bool containerList, int listCount, int split, uint pendingItem, Func<uint, bool>? traded = null, bool retailCrossListNoMove = false, Func<uint, string?>? materialName = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (cellIndex < 0)
        {
            return PlaceVerdict.Refused(); // no cell under the pointer: refused, no message
        }

        var player = PlayerOf(state);
        var isContainer = state.Objects.TryGet(item, out var moved) && (moved.ItemType & ContainerType) != 0;
        WorldObject? cellObj = null;
        var cellIsContainer = cellItem != 0 && state.Objects.TryGet(cellItem, out cellObj) && ((cellObj.ItemType & ContainerType) != 0 || cellItem == player);
        if (listParent == item && item == player)
        {
            return PlaceVerdict.Refused("You cannot place yourself in your inventory!");
        }

        if (containerList && !isContainer && !cellIsContainer)
        {
            return PlaceVerdict.Refused("Cannot place item in container list");
        }

        if (!containerList && isContainer)
        {
            return PlaceVerdict.Refused("Cannot place container in item list");
        }

        if (pendingItem != 0)
        {
            return PlaceVerdict.Refused("Already attempting to place " + NameOf(state, pendingItem, materialName) + " here");
        }

        var splitting = IsSplitting(state, item, split);
        var amount = splitting ? split : StackOf(state, item).Stack;
        if (cellItem != 0 && MergeLegal(state, item, cellItem, traded, out _) && MergeTargetReachable(state, cellItem))
        {
            return new PlaceVerdict(PlaceKind.Merge, cellItem, 0, MergeAmount(state, amount, cellItem)); // quiet on a list drop: no "different types" line
        }

        var index = Math.Min(cellIndex, listCount);
        var target = listParent;
        var autoMerge = false;
        if (cellIsContainer && cellObj is not null)
        {
            if (isContainer && (cellItem == player || (cellObj.Capacities().Containers ?? 0) > 0))
            {
                target = cellItem;
            }
            else if (!isContainer)
            {
                if (cellItem != player && cellObj.Capacities().Items is 0)
                {
                    return PlaceVerdict.Refused("The " + RetailObjectName.Appropriate(cellObj, materialName) + " cannot accept items");
                }

                target = cellItem;
                autoMerge = true;
            }
        }

        var place = PlaceIn(state, target, item);
        if ((target == listParent || retailCrossListNoMove) && place >= 0)
        {
            if (index == place || (index == place + 1 && !splitting))
            {
                return PlaceVerdict.Refused(); // its own slot, or the slot just after it: nothing moves
            }
        }

        if (splitting && traded?.Invoke(item) == true)
        {
            return PlaceVerdict.Refused();
        }

        var pending = target == listParent && DragIntoLegal(state, item, target, splitting, traded, materialName);
        var pendingIndex = index; // the pending cell shows where the pointer was, before the adjustment
        if (place >= 0 && place < index && !splitting && target == listParent)
        {
            index--; // the server takes the item out first, then inserts
        }

        var verdict = ChooseContainer(state, item, target, 0, autoMerge, target == listParent ? index : 0, split, traded, materialName);
        return verdict.Kind is PlaceKind.Place or PlaceKind.Split && verdict.Target == listParent ? verdict with { Pending = pending, PendingIndex = pendingIndex } : verdict;
    }

    /// <summary><c>ItemHolder::IsDragIntoContainerAttemptLegal</c> (0x00588CC0), quiet: the item and the container legal and the item fits.</summary>
    public static bool DragIntoLegal(GameState state, uint item, uint container, bool splitting, Func<uint, bool>? traded, Func<uint, string?>? materialName = null) =>
        ItemLegalLine(state, item, materialName) is null && ContainerLegalLine(state, item, container, traded, materialName) is null && Fits(state, item, container, splitting, traded);

    /// <summary>
    /// <c>ItemHolder::AttemptPlaceIn3D</c> (0x00589430): an item released on the world over <paramref name="under"/> (0 for no object). The player: into the pack. Not held: "You must first pick up the %s". On an object a merge first,
    /// then a vendor (sell the whole stack), a trading partner (the trade hook), a creature (give the split), an open container (into it); with <paramref name="dropIfGiveFails"/> every other outcome drops it at the player's feet
    /// (a refused merge's and a full chest's lines kept: retail's fall-through; a whole item only when <see cref="PositionStateOf"/> is not free, else "Move cancelled"), in the air "You cannot do that in mid air".
    /// </summary>
    public static PlaceVerdict WorldDrop(GameState state, uint item, uint under, bool onGround, int split, Func<uint, bool>? traded, Func<uint, bool>? tradesWith, bool dropIfGiveFails = true, Func<uint, string?>? materialName = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var player = PlayerOf(state);
        if (under != 0 && under == player)
        {
            return new PlaceVerdict(PlaceKind.Backpack, player);
        }

        var inventory = state.Self.Inventory;
        if (!inventory.Find(item).Held)
        {
            return PlaceVerdict.Refused("You must first pick up the " + NameOf(state, item, materialName));
        }

        if (traded?.Invoke(item) == true)
        {
            return PlaceVerdict.Refused("You are trading the " + NameOf(state, item, materialName) + ", it cannot be dropped");
        }

        var splitting = IsSplitting(state, item, split);
        var amount = splitting ? split : StackOf(state, item).Stack;
        string? line = null;
        if (under != 0 && state.Objects.TryGet(under, out var obj))
        {
            if (MergeLegal(state, item, under, traded, out var mergeLine) && MergeTargetReachable(state, under))
            {
                return new PlaceVerdict(PlaceKind.Merge, under, 0, MergeAmount(state, amount, under));
            }

            line = mergeLine;
            if (line is null)
            {
                if ((obj.DescriptionFlags & VendorFlag) != 0)
                {
                    return splitting ? PlaceVerdict.Refused("You must split the stack before selling it.") : new PlaceVerdict(PlaceKind.Sell, under, 0, amount);
                }

                if (tradesWith?.Invoke(under) == true)
                {
                    return new PlaceVerdict(PlaceKind.Trade, under, 0, amount);
                }

                if (obj.ItemType == CreatureType)
                {
                    return new PlaceVerdict(PlaceKind.Give, under, 0, amount);
                }

                if ((obj.ItemType & ContainerType) != 0)
                {
                    if ((obj.DescriptionFlags & OpenableFlag) == 0)
                    {
                        return PlaceVerdict.Refused("The " + RetailObjectName.Appropriate(obj, materialName) + " is locked");
                    }

                    if (state.Containers.ViewedGuid != under)
                    {
                        return PlaceVerdict.Refused("You must open the " + RetailObjectName.Appropriate(obj, materialName) + " first");
                    }

                    var placed = ChooseContainer(state, item, under, 0, autoMerge: true, 0, split, traded, materialName);
                    if (placed.Sends)
                    {
                        return placed;
                    }

                    line = placed.Line; // a full chest: its line, then the ground
                }
                else if (!dropIfGiveFails)
                {
                    return PlaceVerdict.Refused("Cannot give " + NameOf(state, item, materialName) + " to " + RetailObjectName.Appropriate(obj, materialName));
                }
            }
        }

        if (!dropIfGiveFails)
        {
            return PlaceVerdict.Refused(line); // retail's test follows the target's branches, so a give with no object (or one the table does not hold) ends here too
        }

        if (!onGround)
        {
            return PlaceVerdict.Refused(line is null ? "You cannot do that in mid air" : line + "\n" + "You cannot do that in mid air");
        }

        if (splitting)
        {
            return new PlaceVerdict(PlaceKind.SplitTo3D, 0, 0, split, line);
        }

        // AttemptPlaceIn3D's whole drop sends only for an item whose position state is not 0 (the weenie field at offset 100), else "Move cancelled".
        return PositionStateOf(state, item) != PositionState.Free
            ? new PlaceVerdict(PlaceKind.Drop, 0, 0, amount, line)
            : PlaceVerdict.Refused(line is null ? MoveCancelledText : line + "\n" + MoveCancelledText);
    }

    /// <summary>The line of a whole ground drop of an item that is neither contained nor worn (<c>AttemptPlaceIn3D</c>).</summary>
    public const string MoveCancelledText = "Move cancelled";

    /// <summary>
    /// <c>ACCWeenieObject::DeterminePositionState</c> (11.6096 0x0058CCA0), the weenie's <c>current_state</c> at offset 100 (<c>VividTargetIndicator::SetSelected</c>, 0x004F6980, reads 2 there as "contained"): contained when a
    /// container holds it, worn when it has a wield location, else free. Retail's fourth state, being removed, is the object's last moment in the table, which the model does not keep. The inventory model answers first, then the
    /// object's description.
    /// </summary>
    public static PositionState PositionStateOf(GameState state, uint item)
    {
        ArgumentNullException.ThrowIfNull(state);
        var place = state.Self.Inventory.Find(item);
        if (place.Kind is InventoryPlaceKind.MainPack or InventoryPlaceKind.SidePack or InventoryPlaceKind.InSidePack)
        {
            return PositionState.Contained;
        }

        if (place.Kind == InventoryPlaceKind.Equipped)
        {
            return place.Location != 0 ? PositionState.Worn : PositionState.Free;
        }

        if (!state.Objects.TryGet(item, out var obj))
        {
            return PositionState.Free;
        }

        return obj.ContainerId is { } container && container != 0 ? PositionState.Contained : obj.WieldedLocationOf() != 0 ? PositionState.Worn : PositionState.Free;
    }

    /// <summary>
    /// <c>CPlayerSystem::PlaceInBackpack</c> (0x0055E5E0): into the pack, the preferred container the inventory page's open one (<paramref name="openContainer"/>) unless <paramref name="mainPack"/> or the MainPackPreferred option
    /// asks for the main pack; with auto-merge. A non-container item that sends anything (an auto-merge too: retail shows it before it tries) shows a pending cell at the pack list's first cell, whichever container the list shows
    /// (<c>gmInventoryUI::RecvNotice_ShowPendingInPlayer</c>, 0x004A6EC0); a refusal shows none (retail's <c>EndPendingInPlayer</c>). <paramref name="mainPackPreferred"/> is the options model's MainPackPreferred
    /// (<c>PlayerModule::MainPackPreferred</c>), which holds a change still on its way to the server; null reads the model's option word.
    /// </summary>
    public static PlaceVerdict PlaceInBackpack(GameState state, uint item, uint openContainer, bool mainPack, int split, Func<uint, bool>? traded = null, bool? mainPackPreferred = null, Func<uint, string?>? materialName = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var player = PlayerOf(state);
        var preferMain = mainPackPreferred ?? (state.Self.Qualities.CharacterOptions2 & PlayerOptionTable.MainPackPreferred.Mask) != 0;
        var preferred = mainPack || preferMain ? player : openContainer;
        var verdict = ChooseContainer(state, item, player, preferred, autoMerge: true, 0, split, traded, materialName);
        var isContainer = state.Objects.TryGet(item, out var moved) && (moved.ItemType & ContainerType) != 0;
        return verdict.Sends && !isContainer ? verdict with { Pending = true, PendingIndex = 0 } : verdict;
    }

    /// <summary>
    /// The place of <paramref name="item"/> in <paramref name="container"/>'s list as the model has it, or -1: for a container item in the player her side packs (<c>ACCWeenieObject::GetPlaceInContainersList</c>, 0x0058CEE0), for
    /// anything else the items (<c>GetPlaceInItemsList</c>, 0x0058CEC0).
    /// </summary>
    public static int PlaceIn(GameState state, uint container, uint item)
    {
        var inventory = state.Self.Inventory;
        var isContainer = state.Objects.TryGet(item, out var obj) && (obj.ItemType & ContainerType) != 0;
        var list = container == PlayerOf(state) ? (isContainer ? inventory.SidePacks : inventory.Pack) : inventory.ItemsIn(container);
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Guid == item)
            {
                return i;
            }
        }

        if (state.Containers.Viewed is { } view && view.Guid == container)
        {
            for (var i = 0; i < view.Entries.Count; i++)
            {
                if (view.Entries[i].Guid == item)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    // The container test of _IsContainerLegal and WillItemFitInContainer: openable (description bit 0x1) or the player. A pack the player holds and the container the server has opened for her count as open too (a stand-in or test
    // object may lack the bit; ACE sets it on its containers, and a container that is not openable is never opened).
    private static bool OpenOrOwn(GameState state, uint container, WorldObject obj) =>
        (obj.DescriptionFlags & OpenableFlag) != 0 || container == PlayerOf(state) || state.Self.Inventory.Find(container).Held || state.Containers.ViewedGuid == container;

    private static bool Contains(IReadOnlyList<InventoryEntry> list, uint guid)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i].Guid == guid)
            {
                return true;
            }
        }

        return false;
    }
}

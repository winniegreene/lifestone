using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.Wield"/> of an item the player does not hold but sees (retail-gap S10): GameAction 0x001A GetAndWieldItem, as retail's paperdoll sends it for a corpse's or a chest's item (<c>gmPaperDollUI::AcceptDragObject</c>,
/// 11.6096 0x004A3E80, tests no ownership; <c>ACCWeenieObject::UIAttemptWield</c> 0x0058E3C0). ACE answers an item that is not the player's (on the landblock or in a container) by walking to it and playing the pickup motion, then
/// wielding: 02DA Wielder, 02CE location, GameEvent 0x0023 {item, location} and the wield sound (<c>Player.HandleActionGetAndWieldItem</c> and <c>DoHandleActionGetAndWieldItem</c>, Player_Inventory.cs 1524-1866 @95ef426d;
/// <c>TryEquipObjectWithNetworking</c> 297-306). It refuses in a combat mode with 02EB "Cannot pick that up and wield it while not at peace!" and 0x00A0, an unknown item "Item not found!", a stuck or creature item WeenieError
/// Stuck, a load too heavy "You are too encumbered to carry that!": each ends the action as a server refusal with the line as detail (<see cref="ItemMoveTracker"/>). Confirmed by the 0x0023 that wields the item; an item seen when
/// asked and gone since (a corpse that rotted) is <see cref="ActionReason.TargetGone"/>, as the pick-up's rule.
/// </summary>
internal sealed class WieldFromWorldTracker(ActionHandle handle, uint item, EquipMask location) : ItemMoveTracker(handle, item, ActionPolicy.PickUpSeconds)
{
    private bool _seen;

    /// <inheritdoc/>
    internal override void Accepted(ActionApi api) => _seen = ItemMoveVisibility.Visible(api, Item);

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x001A GetAndWieldItem (from the world) " + ActionText.Hex(Item) + " at " + ActionText.Hex((uint)location);

    /// <inheritdoc/>
    protected override string? Precondition(ActionApi api) =>
        _seen && !ItemMoveVisibility.Visible(api, Item)
            ? Refuse(ActionReason.TargetGone, "the item " + ActionText.Hex(Item) + " is gone: it was in the object table or the viewed container when the wield was asked and is in neither now")
            : null;

    /// <inheritdoc/>
    protected override void SendMessage(IAcSession session, ActionApi api)
    {
        ChainSeconds = ItemMoveVisibility.InViewedContainer(api, Item) ? ActionPolicy.BusyChainContainerSeconds : ActionPolicy.BusyChainGroundSeconds; // the pick-up's chain: ACE picks the item up first
        session.SendGetAndWieldItem(Item, (uint)location);
    }

    /// <inheritdoc/>
    internal override void OnInventory(in InventoryChanged e, ActionApi api)
    {
        if (e.Kind == InventoryChangeKind.Wielded && e.Guid == Item)
        {
            Confirm(api, "picked up and wielded at " + ActionText.Hex(e.Location));
        }
    }

    /// <inheritdoc/>
    protected override bool OwnsUnnamedFailure(uint error) => error is 0x043E or 0x043F; // a quest-gated item, as the pick-up's (ACE VerifyQuest)
}

/// <summary>Whether an item the player does not hold is in sight: in the object table or the viewed container (the pick-up's rule, M5 7 D141).</summary>
internal static class ItemMoveVisibility
{
    /// <summary>ItemType Creature (0x10) exactly: a creature or a character, never wielded from the world.</summary>
    private const uint CreatureType = ItemTypeIds.Creature;

    /// <summary>True when <paramref name="item"/> is in the object table or among the viewed container's entries.</summary>
    internal static bool Visible(ActionApi api, uint item) => api.State.Objects.TryGet(item, out _) || InViewedContainer(api, item);

    /// <summary>
    /// True when <paramref name="item"/> is one a wield from the world may take: an entry of the viewed container, or an object on the ground (in the world, in no container and wielded by no one). A creature's or another player's
    /// wielded item, a creature or a door is not.
    /// </summary>
    internal static bool InSight(ActionApi api, uint item)
    {
        if (InViewedContainer(api, item))
        {
            return true;
        }

        return api.State.Objects.TryGet(item, out var obj) && obj.ContainerId is null or 0 && obj.WielderId is null or 0 && obj.InWorld && obj.ItemType != CreatureType;
    }

    /// <summary>True when <paramref name="item"/> is among the viewed container's entries.</summary>
    internal static bool InViewedContainer(ActionApi api, uint item)
    {
        if (api.State.Containers.Viewed is not { } view)
        {
            return false;
        }

        var entries = view.Entries;
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Guid == item)
            {
                return true;
            }
        }

        return false;
    }
}

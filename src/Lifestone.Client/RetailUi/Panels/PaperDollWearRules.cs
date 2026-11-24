using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What <see cref="PaperDollWearRules.AutoWearIsLegal"/> answers for an item to be worn.</summary>
public enum WearVerdict
{
    /// <summary>The item may be worn (no worn item's clothing priority overlaps its own; also an item worn already without an overlap, which the server is asked to wear again).</summary>
    Legal,

    /// <summary>The item is not clothing, armour or a cloak (valid locations within 0x8007FFF are none): "You can't put that item there" on a release over the body.</summary>
    NotWearable,

    /// <summary>The player wears this very item and its priority overlaps the worn ones: "The %s is already being worn".</summary>
    BlockedBySelf,

    /// <summary>Another worn item at the item's locations holds an overlapping priority: "You must remove your %s to wear that".</summary>
    Covered,

    /// <summary>An overlapping priority with no worn item at the item's locations: refused without a word (retail returns false and says nothing).</summary>
    RefusedSilently,
}

/// <summary>
/// Retail's wear legality on the paperdoll (retail-gap slice S16, docs/retail-ui.md section 23.5): <c>CPlayerSystem::AutoWearIsLegal</c> (11.6096 0x0055FCB0), which a release on the figure
/// (<c>gmPaperDollUI::AcceptPaperDollDragObject</c> 0x004A4DE0) and on the head, shirt, hand, pants, foot or cloak slot (<c>AcceptDragObject</c> 0x004A3E80, slot mask within 0x80001FF; the six body-armour slots wield through <c>AutoWield</c>, with no priority test) asks through <c>CPlayerSystem::AutoWear</c> (0x00560F30)
/// before it wields, and the figure's drag-over asks quietly (<c>HandlePaperDollDragOver</c> 0x004A3DE0).
/// </summary>
/// <remarks>
/// <para>
/// <b>The rule, re-expressed.</b> Not wearable (valid locations &amp; 0x8007FFF is 0) is false, not blocked by self. With no overlap of the item's clothing priority and the OR of the worn items' priorities the item is legal, even when it is
/// worn already. An overlap is blocked by self when the player wears the item (<c>ACCWeenieObject::GetLocationOnObject</c> 0x0058DC00), else the worn object at the item's locations that holds that priority is named
/// (<c>ACCWeenieObject::GetObjectAtLocation</c> 0x0058DC30); with none found, false without a word. <c>gmPaperDollUI::ServerSaysMoveItem</c> (0x004A6810) keeps the worn mask as each worn wearable's valid locations and
/// the priority mask as the OR of their priorities; <c>RemakeCharacterInventory</c> (0x004A6930) rebuilds both. The item's own priority is its description's (<c>WeenieDesc.Priority</c>), the worn items' the description's
/// or else the wield's.
/// </para>
/// <para>
/// Retail asks <c>ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest</c> (0x0058DE80) first; that test is <see cref="GamePlaceRules.ReadyForUiMove"/>, which the drop targets ask before these rules
/// (<see cref="GameDrops.ReadyToWield"/> on a release, the figure's drag-over for its refuse mark). Retail asks it without its quiet flag even from the quiet drag-over, so its line would print on every pointer move over
/// the figure while a request waits: Lifestone's drag-over stays quiet, and <see cref="Core.UiRetailGlitches.PaperDollReadyLine"/> (<c>--retail-paperdoll-ready-line</c>) restores the line.
/// </para>
/// </remarks>
public static class PaperDollWearRules
{
    /// <summary>The wearable locations (clothing, armour, the cloak).</summary>
    public const uint WearLocations = 0x8007FFF;

    /// <summary>The slots whose release asks <c>AutoWear</c> (head 0x1, shirt 0x2, hand 0x20, pants 0x40, foot 0x100, cloak 0x8000000); the others <c>AutoWield</c> (<c>AcceptDragObject</c> 0x004A3E80).</summary>
    public const uint AutoWearSlots = 0x80001FF;

    /// <summary>Retail's line for an item the player wears already (<c>AutoWearIsLegal</c>).</summary>
    public const string AlreadyWornFormat = "The {0} is already being worn";

    /// <summary>Retail's line for an item a worn one covers (<c>AutoWearIsLegal</c>).</summary>
    public const string RemoveFirstFormat = "You must remove your {0} to wear that";

    /// <summary><c>CPlayerSystem::AutoWearIsLegal</c> for <paramref name="item"/>; <paramref name="blocker"/> is the worn item named (the item itself when blocked by self), else 0.</summary>
    public static WearVerdict AutoWearIsLegal(GameState state, uint item, out uint blocker)
    {
        ArgumentNullException.ThrowIfNull(state);
        blocker = 0;
        if (!state.Objects.TryGet(item, out var obj))
        {
            return WearVerdict.NotWearable;
        }

        var valid = obj.WearFields().ValidLocations;
        if ((valid & WearLocations) == 0)
        {
            return WearVerdict.NotWearable;
        }

        var equipped = state.Self.Inventory.Equipped;
        uint wornLocations = 0;
        uint wornPriority = 0;
        for (var i = 0; i < equipped.Count; i++)
        {
            var e = equipped[i];
            var known = state.Objects.TryGet(e.Guid, out var worn);
            var wornValid = known ? worn!.WearFields().ValidLocations : 0;
            var locations = (wornValid & WearLocations) != 0 ? wornValid : e.Location;
            if ((locations & WearLocations) == 0)
            {
                continue; // a weapon, a ring, a sigil: no clothing priority of the body
            }

            wornLocations |= locations;
            wornPriority |= PriorityOf(known ? worn : null, e);
        }

        var own = obj.WearFields().Priority;
        if ((wornPriority & own) == 0)
        {
            return WearVerdict.Legal;
        }

        if (state.Self.Inventory.TryGetEquipped(item, out _))
        {
            blocker = item;
            return WearVerdict.BlockedBySelf;
        }

        var at = valid & wornLocations;
        for (var i = 0; i < equipped.Count; i++)
        {
            var e = equipped[i];
            var known = state.Objects.TryGet(e.Guid, out var worn);
            if ((e.Location & at) != 0 && (PriorityOf(known ? worn : null, e) & own) != 0)
            {
                blocker = e.Guid;
                return WearVerdict.Covered;
            }
        }

        return WearVerdict.RefusedSilently;
    }

    /// <summary>Retail's line for <paramref name="verdict"/>, naming <paramref name="name"/> (NAME_APPROPRIATE), or null for a verdict that says nothing here.</summary>
    public static string? Notice(WearVerdict verdict, string? name) => verdict switch
    {
        WearVerdict.BlockedBySelf => string.Format(System.Globalization.CultureInfo.InvariantCulture, AlreadyWornFormat, name),
        WearVerdict.Covered => string.Format(System.Globalization.CultureInfo.InvariantCulture, RemoveFirstFormat, name),
        _ => null,
    };

    private static uint PriorityOf(WorldObject? obj, in EquippedItem item) => obj?.WearFields().Priority is { } p and not 0 ? p : item.Priority;
}

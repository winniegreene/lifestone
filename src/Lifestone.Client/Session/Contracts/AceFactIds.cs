namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The weenie class ids that more than one rule names and that no kit owns (ACE's world database; docs/automation-engine.md section 8).
/// A rule that needs one of these reads it here and keeps no number of its own. The kits own theirs: <c>FighterKit</c> the Handy Healing Kit and the Potion of Healing, <c>GearKit</c> the Prismatic Taper.
/// </summary>
public static class WeenieIds
{
    /// <summary>
    /// ACE's <c>coinstack</c>, the Pyreal (a stack of at most 25,000: <c>weenie_properties_int</c> type 11 on the pinned world SQL v0.9.296; ACE's <c>HousePayment.GetConsumeItems</c> pays a house's money line in it).
    /// <c>HousePayment.PyrealWcid</c> is the wire layer's own copy, held equal by <c>FoldedFactOwnersTests</c>.
    /// </summary>
    public const uint Pyreal = 273;

}

/// <summary>ACE's <c>ItemType</c> bits that more than one rule tests, each held once.</summary>
public static class ItemTypeIds
{
    /// <summary>ACE's <c>ItemType.Creature</c>: the bit a creature's (and a player's) <c>WorldObject.ItemType</c> carries.</summary>
    public const uint Creature = 0x10;
}

/// <summary>ACE's <c>ChatMessageType</c> values that more than one rule reads, each held once.</summary>
public static class ChatTypeIds
{
    /// <summary>ACE's <c>ChatMessageType.Magic</c> (ACE.Entity <c>ChatMessageType.cs</c> line 98): the type of the cast, damage, boost, transfer, lifestone and expiry lines. Retail passes the same 7 to <c>AddTextToScroll</c>.</summary>
    public const uint Magic = 7;
}

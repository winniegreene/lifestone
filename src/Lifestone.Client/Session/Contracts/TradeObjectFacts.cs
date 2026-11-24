namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The weenie facts the secure trade window's use rule reads (<c>ItemHolder::DetermineUseResult</c>, 11.6096 0x00589290), without the net layer's types: the retail UI reaches the session only through the
/// contract.
/// </summary>
public static class TradeObjectFacts
{
    /// <summary>The object's ItemUseable word as the weenie header carried it, or null when the header had none (retail's <c>ItemUses::IsUseable</c> reads a missing word as useable).</summary>
    public static uint? UsableOf(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return obj.Weenie.Usable;
    }

    /// <summary>
    /// The hand slots of the wielded location (0x3F00000: melee, shield, missile, ammunition, held and two-handed; ACE's <c>EquipMask</c>): retail keeps a partner's offered item at a flush only when its location has one
    /// (<c>gmSecureTradeUI::FlushTradeLists</c>, 11.6096 0x004CA6B0).
    /// </summary>
    public const uint HandSlots = 0x3F00000;

    /// <summary>True when the object's CurrentlyWieldedLocation, as its weenie header carried it, has a bit of <see cref="HandSlots"/>.</summary>
    public static bool InHandSlot(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return ((obj.Weenie.CurrentlyWieldedLocation ?? 0) & HandSlots) != 0;
    }

    /// <summary>True when the object has a non-zero items or containers capacity (the branch of <c>DetermineUseResult</c> that can answer 5).</summary>
    public static bool HasCapacity(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return (obj.Weenie.ItemsCapacity ?? 0) != 0 || (obj.Weenie.ContainersCapacity ?? 0) != 0;
    }
}

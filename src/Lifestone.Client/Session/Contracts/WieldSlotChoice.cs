namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The location a double-click wield asks for. Retail's <c>CPlayerSystem::AutoWield</c> (11.6096 0x005617D0) tests the item's valid locations against its
/// <c>inventoryMask</c> (the locations already occupied) and asks for the first free one; for a ring or a bracelet it takes the preferred side (the right, as
/// the double click's slot side is) and, when that is taken and the second choice is allowed, the other side. When both are taken it names the preferred side,
/// and ACE refuses a wield into a taken location: "You must remove your ... to wield ..." (<c>DoHandleActionGetAndWieldItem</c>, <c>Player_Inventory.cs</c> 1801-1810
/// @95ef426d), so the piece on that side comes off first. Every other mask (armour coverage, weapons) goes out whole, as ACE stores the mask as given
/// (<c>Player_Inventory.cs</c> 1651-1730). The retail double click passes no second choice; the general auto-wield path passes one, and the
/// brief for this fix asks for the free-slot rule, so both sides are tried (<c>TODO(m3-wield-second-choice)</c> if the double click proves to differ live).
/// <para>A pinned side (docs/instructions.md section 4, "Pins and keeps") counts as taken, and with both sides taken the side not pinned is named, so the piece that comes off is never the pinned one while
/// the other side can be freed. The wear plan reads the same rule (<see cref="Pick"/>), so the side it takes off is the side the wield names.</para>
/// <para>The left side is preferred for a WieldLeft use result (<c>CPlayerSystem::UsingItem</c> 0x00563D10 passes <c>SLOT_SIDE_LEFT</c>).</para>
/// </summary>
public static class WieldSlotChoice
{
    private const uint Wrists = (uint)(EquipMask.WristWearLeft | EquipMask.WristWearRight);
    private const uint Fingers = (uint)(EquipMask.FingerWearLeft | EquipMask.FingerWearRight);

    /// <summary>The mask to send for an item whose valid locations are <paramref name="valid"/>, given what <paramref name="inventory"/> has equipped.</summary>
    /// <param name="inventory">What she holds and wears.</param>
    /// <param name="valid">The item's valid locations.</param>
    /// <param name="blocked">The locations a pinned piece holds, which count as taken, or 0.</param>
    /// <param name="preferLeft">True for the left side first.</param>
    public static uint Choose(PlayerInventory inventory, uint valid, uint blocked = 0, bool preferLeft = false)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        return Pick(valid, side => inventory.EquippedAt(side) is not null, blocked, preferLeft);
    }

    /// <summary>
    /// The one rule over any reading of the worn set: for each pair of sides both valid (the wrists, then the fingers), the preferred side (the right, or the left when
    /// <paramref name="preferLeft"/>) when it is free, else the other when it is free, else the side not pinned, else the preferred side. Any other mask comes back whole.
    /// </summary>
    /// <param name="valid">The item's valid locations.</param>
    /// <param name="taken">True when a piece is worn at the one location given.</param>
    /// <param name="blocked">The locations a pinned piece holds, which count as taken, or 0.</param>
    /// <param name="preferLeft">True for the left side first.</param>
    public static uint Pick(uint valid, Func<uint, bool> taken, uint blocked = 0, bool preferLeft = false)
    {
        ArgumentNullException.ThrowIfNull(taken);
        valid = preferLeft
            ? Pair(valid, taken, blocked, EquipMask.WristWearLeft, EquipMask.WristWearRight, Wrists)
            : Pair(valid, taken, blocked, EquipMask.WristWearRight, EquipMask.WristWearLeft, Wrists);
        return preferLeft
            ? Pair(valid, taken, blocked, EquipMask.FingerWearLeft, EquipMask.FingerWearRight, Fingers)
            : Pair(valid, taken, blocked, EquipMask.FingerWearRight, EquipMask.FingerWearLeft, Fingers);
    }

    private static uint Pair(uint valid, Func<uint, bool> taken, uint blocked, EquipMask preferred, EquipMask other, uint both)
    {
        if ((valid & both) != both)
        {
            return valid;
        }

        var rest = valid & ~both;
        bool Pinned(EquipMask side) => (blocked & (uint)side) != 0;
        bool Taken(EquipMask side) => Pinned(side) || taken((uint)side);
        if (!Taken(preferred))
        {
            return rest | (uint)preferred;
        }

        if (!Taken(other))
        {
            return rest | (uint)other;
        }

        return rest | (Pinned(preferred) && !Pinned(other) ? (uint)other : (uint)preferred);
    }
}

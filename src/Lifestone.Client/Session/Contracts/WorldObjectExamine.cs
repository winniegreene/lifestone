namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// What the examine window reads of an object's CreateObject besides its appraisal (<c>ItemExamineUI::SetAppraiseInfo</c>, 11.6096 0x004B7ED0, reads the weenie's <c>pwd</c>), as plain values the retail UI may take.
/// </summary>
/// <param name="ValidLocations">The <c>EquipMask</c> bits the item fits, 0 for none.</param>
/// <param name="Priority">The clothing priority, 0 for none.</param>
/// <param name="AmmoType">The ammunition type (a launcher's or an ammunition's), 0 for none.</param>
/// <param name="ItemsCapacity">The items a container holds, 0 for none.</param>
/// <param name="ContainersCapacity">The containers a container holds, 0 for none.</param>
/// <param name="Translucency">The physics description's translucency, 0 when it sent none.</param>
public readonly record struct ExamineObjectFields(uint ValidLocations, uint Priority, int AmmoType, int ItemsCapacity, int ContainersCapacity, float Translucency);

/// <summary>The examine fields of a world object or a vendor's row, and the player's shared cooldowns (additive; the types themselves are unchanged).</summary>
public static class WorldObjectExamine
{
    /// <summary>The examine fields of <paramref name="obj"/>.</summary>
    public static ExamineObjectFields ExamineFields(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var w = obj.Weenie;
        return new ExamineObjectFields(w.ValidLocations ?? 0, w.Priority ?? 0, w.AmmoType ?? 0, w.ItemsCapacity ?? 0, w.ContainersCapacity ?? 0, obj.Physics.Translucency ?? 0f);
    }

    /// <summary>The examine fields of a vendor's row (its description; a row has no physics).</summary>
    public static ExamineObjectFields ExamineFields(this VendorStockEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var w = entry.Desc;
        return new ExamineObjectFields(w.ValidLocations ?? 0, w.Priority ?? 0, w.AmmoType ?? 0, w.ItemsCapacity ?? 0, w.ContainersCapacity ?? 0, 0f);
    }

    /// <summary>
    /// <c>CEnchantmentRegistry::OnCooldown</c> (11.6096 0x00595230) for a shared cooldown: the seconds left at <paramref name="now"/> (session clock) on the registry's cooldown spell 0x8000 + <paramref name="sharedId"/>, or null when none runs.
    /// </summary>
    public static double? SharedCooldownLeft(this PlayerQualities q, int sharedId, double now)
    {
        ArgumentNullException.ThrowIfNull(q);
        foreach (var e in q.ActiveEnchantments)
        {
            if ((e.Enchantment.StatModType & EnchantmentRules.CooldownKind) != 0 && e.SpellId == 0x8000 + sharedId)
            {
                var left = e.RemainingSeconds(now);
                return left > 0.0 ? left : null;
            }
        }

        return null;
    }
}

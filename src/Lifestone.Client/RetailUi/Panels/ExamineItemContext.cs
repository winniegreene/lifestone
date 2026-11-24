namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// What the item window's lines read besides the appraisal (<c>ItemExamineUI::SetAppraiseInfo</c>, 11.6096 0x004B7ED0, reads them from the object and the player): the object's slots, clothing priority, ammunition and capacities
/// (a hooked item's slots and ammunition from its hook profile), the dat's skill names, the material names, the player's Shield skill and the cooldowns running on the player. <see cref="Empty"/> is a test's or a missing
/// object's: with unknown slots the window draws no weapon or armour lines, as retail does without the weenie.
/// </summary>
/// <param name="ValidLocations">The <c>EquipMask</c> the item fits, or null when not known.</param>
/// <param name="Priority">The CreateObject's clothing priority, 0 for none.</param>
/// <param name="AmmoType">The CreateObject's (or the hook's) ammunition type, 0 for none.</param>
/// <param name="ItemsCapacity">The CreateObject's item capacity, 0 for none.</param>
/// <param name="ContainersCapacity">The CreateObject's container capacity, 0 for none.</param>
/// <param name="SkillTableName">A skill's name from the dat's SkillTable (<c>SkillSystem::InqSkillName</c>, 11.6096 0x005C96C0), or null without the table.</param>
/// <param name="MaterialName">A material's name (<c>AppraisalSystem::InqMaterialName</c>, 0x005B5690), or null when it cannot be named.</param>
/// <param name="ShieldSkill">The player's current Shield skill (skill 0x30, with enchantments), or null when not known.</param>
/// <param name="ShieldClass">The Shield skill's advancement class (3 specialised).</param>
/// <param name="CooldownRemaining">The seconds left on the player's shared cooldown of an id (the registry's spell 0x8000 + id), or null when none runs.</param>
public sealed record ExamineItemContext(
    uint? ValidLocations,
    uint Priority,
    int AmmoType,
    int ItemsCapacity,
    int ContainersCapacity,
    Func<uint, string?>? SkillTableName,
    Func<int, string?>? MaterialName,
    int? ShieldSkill,
    int ShieldClass,
    Func<int, double?>? CooldownRemaining)
{
    /// <summary>Nothing known beyond the appraisal.</summary>
    public static ExamineItemContext Empty { get; } = new(null, 0, 0, 0, 0, null, null, null, 0, null);
}

using System.Globalization;
using System.Text;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The item window's word tables and number formats, pure (docs/retail-ui.md section 23, "The re-ask, the creature view and the words"). Each member names the 11.6096 function it re-expresses, and the literals are that
/// function's own.
/// </summary>
public static class ExamineItemWords
{
    /// <summary>
    /// <c>MISSILE_RANGE_CAP</c>, yards: <c>Appraisal_ShowWeaponAndArmorData</c> (0x004B1780) shows a launcher's range as this when the computed range is above 85.0 (the client's constant, the decompile's
    /// <c>const long double MISSILE_RANGE_CAP = 85.0</c>).
    /// </summary>
    public const double MissileRangeCap = 85.0;

    /// <summary>
    /// <c>AppraisalSystem::SkillToString</c> (0x005B5AE0): the weapon skill's name the "Skill: " line uses, a table of the client's own distinct from the dat's SkillTable (it spells 0x13 "Person Appraisal" and 0x29 "Two Handed Combat");
    /// null for an id it lacks (Shield, 0x30, among them), and then retail writes no line.
    /// </summary>
    public static string? SkillToString(int skill) => skill switch
    {
        0x01 => "Axe", 0x02 => "Bow", 0x03 => "Crossbow", 0x04 => "Dagger", 0x05 => "Mace", 0x06 => "Melee Defense", 0x07 => "Missile Defense", 0x08 => "Sling", 0x09 => "Spear", 0x0A => "Staff",
        0x0B => "Sword", 0x0C => "Thrown Weapon", 0x0D => "Unarmed Combat", 0x0E => "Arcane Lore", 0x0F => "Magic Defense", 0x10 => "Mana Conversion", 0x11 => "Spellcraft", 0x12 => "Item Tinkering",
        0x13 => "Person Appraisal", 0x14 => "Deception", 0x15 => "Healing", 0x16 => "Jump", 0x17 => "Lockpick", 0x18 => "Run", 0x19 => "Awareness", 0x1A => "Armor Repair", 0x1B => "Creature Appraisal",
        0x1C => "Weapon Tinkering", 0x1D => "Armor Tinkering", 0x1E => "Magic Item Tinkering", 0x1F => "Creature Enchantment", 0x20 => "Item Enchantment", 0x21 => "Life Magic", 0x22 => "War Magic",
        0x23 => "Leadership", 0x24 => "Loyalty", 0x25 => "Fletching", 0x26 => "Alchemy", 0x27 => "Cooking", 0x28 => "Salvaging", 0x29 => "Two Handed Combat", 0x2A => "Gearcraft", 0x2B => "Void Magic",
        0x2C => "Heavy Weapons", 0x2D => "Light Weapons", 0x2E => "Finesse Weapons", 0x2F => "Missile Weapons", 0x31 => "Dual Wield", 0x32 => "Recklessness", 0x33 => "Sneak Attack", 0x34 => "Dirty Fighting",
        0x35 => "Challenge", 0x36 => "Summoning",
        _ => null,
    };

    /// <summary><c>Appraisal_ShowWeaponAndArmorData</c>: the weapon type's suffix after the skill (PropertyInt 353 WeaponType); empty for a type it lacks.</summary>
    public static string WeaponTypeSuffix(int weaponType) => weaponType switch
    {
        1 => " (Unarmed Weapon)", 2 => " (Sword)", 3 => " (Axe)", 4 => " (Mace)", 5 => " (Spear)", 6 => " (Dagger)", 7 => " (Staff)", 8 => " (Bow)", 9 => " (Crossbow)", 10 => " (Thrown)",
        _ => string.Empty,
    };

    /// <summary>
    /// <c>AppraisalSystem::ClothingPriorityToString</c> (0x005B5FE0): "Covers " and the parts the clothing priority covers, in retail's order, joined by ", " (the outer and the under layer of a part both name it); null when no part is
    /// covered (retail then writes no line).
    /// </summary>
    public static string? CoverageText(uint priority)
    {
        ReadOnlySpan<(uint Mask, string Part)> parts =
        [
            (0x4000, "Head"), (0x8 | 0x400, "Chest"), (0x10 | 0x800, "Abdomen"), (0x20 | 0x1000, "Upper Arms"), (0x40 | 0x2000, "Lower Arms"), (0x8000, "Hands"), (0x2 | 0x100, "Upper Legs"),
            (0x4 | 0x200, "Lower Legs"), (0x10000, "Feet"),
        ];
        StringBuilder? text = null;
        foreach (var (mask, part) in parts)
        {
            if ((priority & mask) != 0)
            {
                text = text is null ? new StringBuilder("Covers ") : text.Append(", ");
                text.Append(part);
            }
        }

        return text?.ToString();
    }

    /// <summary><c>AppraisalSystem::LockpickSuccessPercentToString</c> (0x005B56B0): the word for a lockpick chance (PropertyInt 173); null below 0.</summary>
    public static string? LockpickWord(int percent) => percent switch
    {
        < 0 => null,
        0 => "impossible",
        < 5 => "ridiculously difficult",
        < 15 => "extremely difficult",
        < 35 => "quite difficult",
        < 50 => "difficult",
        < 70 => "challenging",
        < 85 => "mildly challenging",
        < 95 => "easy",
        _ => "trivial",
    };

    /// <summary><c>AppraisalSystem::AttunedStatusToString</c> (0x005B5900): PropertyInt 114's word; null for none.</summary>
    public static string? AttunedWord(int attuned) => attuned is 1 or 2 ? "Attuned" : null;

    /// <summary><c>AppraisalSystem::BondedStatusToString</c> (0x005B5930): PropertyInt 33's word; null for none.</summary>
    public static string? BondedWord(int bonded) => bonded switch
    {
        -2 => "Destroyed on Death",
        -1 => "Dropped on Death",
        1 => "Bonded",
        _ => null,
    };

    /// <summary><c>Appraisal_ShowSpecialProperties</c> (0x004B07E0): the imbue words of the OR of PropertyInt 179 and 303-306, in retail's order (Nether Rending's 0x4000 before Cold's 0x80).</summary>
    public static void ImbueWords(uint mask, List<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        ReadOnlySpan<(uint Bit, string Word)> table =
        [
            (0x1, "Critical Strike"), (0x2, "Crippling Blow"), (0x4, "Armor Rending"), (0x8, "Slash Rending"), (0x10, "Pierce Rending"), (0x20, "Bludgeon Rending"), (0x40, "Acid Rending"), (0x4000, "Nether Rending"),
            (0x80, "Cold Rending"), (0x100, "Lightning Rending"), (0x200, "Fire Rending"), (0x400, "+1 Melee Defense"), (0x800, "+1 Missile Defense"), (0x1000, "+1 Magic Defense"), (0x80000000, "Phantasmal"),
        ];
        foreach (var (bit, word) in table)
        {
            if ((mask & bit) != 0)
            {
                words.Add(word);
            }
        }
    }

    /// <summary>
    /// The window's material names (<c>AppraisalSystem::InqMaterialName</c>, 11.6096 0x005B5690) over the UI's one lookup <paramref name="materialName"/> (<c>UiServices.MaterialName</c>, docs/retail-ui.md section 23.5): a
    /// material above 0 is looked up, anything else is null (the window then writes nothing).
    /// </summary>
    public static Func<int, string?> MaterialLookup(Func<uint, string?> materialName)
    {
        ArgumentNullException.ThrowIfNull(materialName);
        return material => material > 0 ? materialName((uint)material) : null;
    }

    /// <summary>
    /// <c>AppraisalSystem::InqPluralizedGemName</c> (0x005B68B0): a gem's plural from its material name (<paramref name="name"/>): 38 "Rubies"; 11, 24, 27, 29, 32, 36, 37, 40, 45 and 46 "pieces of" the name; 26 and 49 the name and
    /// "es"; any other the name and "s".
    /// </summary>
    public static string PluralGemName(int type, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return type switch
        {
            38 => "Rubies",
            11 or 24 or 27 or 29 or 32 or 36 or 37 or 40 or 45 or 46 => "pieces of " + name,
            26 or 49 => name + "es",
            _ => name + "s",
        };
    }

    /// <summary>
    /// <c>ExperienceSystem::ItemTotalXPToLevel</c> (0x005C9190): an item's level from its total XP: scheme 1 linear (each level costs the base), 2 doubling (each level twice the last), 3 rising (each level the base more than the
    /// last); capped at the item's maximum. Another scheme gives 0.
    /// </summary>
    public static int ItemTotalXpToLevel(ulong xp, ulong baseXp, int maxLevel, int scheme)
    {
        var level = 0;
        if (baseXp == 0)
        {
            return 0;
        }

        switch (scheme)
        {
            case 1:
                level = (int)Math.Min(xp / baseXp, int.MaxValue);
                break;
            case 2:
            case 3:
                var left = xp;
                var cost = baseXp;
                while (left >= cost && level < int.MaxValue)
                {
                    level++;
                    left -= cost;
                    cost = scheme == 2 ? cost * 2 : cost + baseXp;
                }

                break;
        }

        return level <= maxLevel ? level : maxLevel;
    }

    /// <summary>
    /// <c>ExperienceSystem::ItemLevelToTotalXP</c> (0x005C90E0): the total XP that reaches <paramref name="level"/> (capped at the maximum) in the scheme; 0 below level 1 or for another scheme. The decompile types the sum as 32 bits while
    /// its caller reads the 64-bit pair; the sum is kept in 64 bits here.
    /// </summary>
    public static ulong ItemLevelToTotalXp(int level, ulong baseXp, int maxLevel, int scheme)
    {
        if (level < 1)
        {
            return 0;
        }

        var reached = Math.Min(level, maxLevel);
        switch (scheme)
        {
            case 1:
                return (ulong)reached * baseXp;
            case 2:
            case 3:
                ulong total = 0, cost = baseXp;
                for (var i = 0; i < reached; i++)
                {
                    total += cost;
                    cost = scheme == 2 ? cost * 2 : cost + baseXp;
                }

                return total;
            default:
                return 0;
        }
    }

    /// <summary><c>ExperienceSystem::XPToString</c> (0x005C92B0): <c>GetNumberFormat</c> with no decimals, groups of 3 and ',' between them.</summary>
    public static string XpText(ulong xp) => xp.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>
    /// <c>Appraisal_ShowDescription</c> (0x004B75B0): the time an item has left (PropertyInt 268): "This item expires in " with the years, days, hours and minutes each only when the time is over that unit, then the seconds; a
    /// time below 0 is "This item is in the act of disintegrating.".
    /// </summary>
    public static string ExpiryText(int remaining)
    {
        if (remaining < 0)
        {
            return "This item is in the act of disintegrating.";
        }

        var text = new StringBuilder("This item expires in ");
        var left = remaining;
        ReadOnlySpan<(int Seconds, string Unit)> units = [(31_536_000, "years"), (86_400, "days"), (3_600, "hours"), (60, "minutes")];
        foreach (var (seconds, unit) in units)
        {
            if (left > seconds)
            {
                text.Append(CultureInfo.InvariantCulture, $"{left / seconds} {unit}, ");
                left %= seconds;
            }
        }

        return text.Append(CultureInfo.InvariantCulture, $"{left} seconds.").ToString();
    }

    /// <summary><c>Appraisal_ShowWeaponAndArmorData</c>: a launcher's ammunition (its CreateObject AmmoType or its hook's): 1 arrows, 2 quarrels, 4 atlatl darts; null for another.</summary>
    public static string? AmmoUsesText(int ammo) => ammo switch
    {
        1 => "Uses arrows as ammunition.",
        2 => "Uses quarrels as ammunition.",
        4 => "Uses atlatl darts as ammunition.",
        _ => null,
    };

    /// <summary><c>Appraisal_ShowWeaponAndArmorData</c>: what fires an item of the ammunition slot; null for another type.</summary>
    public static string? AmmoUsedByText(int ammo) => ammo switch
    {
        1 => "Used as ammunition by bows.",
        2 => "Used as ammunition by crossbows.",
        4 => "Used as ammunition by atlatls.",
        _ => null,
    };

    /// <summary>
    /// <c>Appraisal_ShowWeaponAndArmorData</c>: a launcher's range line. Yards are the weapon profile's max velocity squared × 0.1020408163265306 × 1.094, at most <paramref name="cap"/>; at 10 or more the whole yards less their
    /// remainder of 5, below 10 rounded up; " (based on STRENGTH 100)" when the velocity is an estimate.
    /// </summary>
    public static string MissileRangeText(double maxVelocity, bool estimated, double cap = MissileRangeCap)
    {
        var yards = Math.Pow(maxVelocity, 2.0) * 0.1020408163265306 * 1.094;
        if (yards > cap)
        {
            yards = cap;
        }

        long shown;
        if (yards >= 10.0)
        {
            var whole = (long)yards;
            shown = whole - (whole % 5);
        }
        else
        {
            shown = (long)Math.Ceiling(yards);
        }

        return string.Create(CultureInfo.InvariantCulture, $"Range: {shown} yds.{(estimated ? " (based on STRENGTH 100)" : string.Empty)}");
    }

    /// <summary>
    /// <c>Appraisal_ShowWeaponAndArmorData</c>: the damage's numbers: the low end (1 - variance) × damage, written "%.4g" when it is 10 or more and "%.3g" below, " - " and the damage; the damage alone when the two are within
    /// 0.0002. C's "%.Ng" matches .NET's "GN" here: no exponent is reached below 10,000 at four digits or below 10 at three.
    /// </summary>
    public static string DamageRangeText(int damage, double variance)
    {
        var low = (1.0 - variance) * damage;
        if (damage - low <= 0.00019999999)
        {
            return damage.ToString(CultureInfo.InvariantCulture);
        }

        var lowText = low.ToString(low >= 10.0 ? "G4" : "G3", CultureInfo.InvariantCulture);
        return lowText + " - " + damage.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary><c>Appraisal_ShowWeaponAndArmorData</c>: "Bonus to Attack Skill: " with the sign and |1 - offense| × 100 rounded half up (retail adds 0.5 and truncates), then "%.".</summary>
    public static string AttackBonusText(double offense) =>
        string.Create(CultureInfo.InvariantCulture, $"Bonus to Attack Skill: {(offense < 1.0 ? "-" : "+")}{(ulong)((Math.Abs(1.0 - offense) * 100.0) + 0.5)}%.");
}

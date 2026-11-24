using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>One line of the character information's augmentation section: its <c>ID_CharacterInfo_*</c> token (table 0x10000001) and its one variable, if any.</summary>
/// <param name="Token">The string's token.</param>
/// <param name="Variable">The variable's name (<c>NUM_AUGMENTATIONS</c>, <c>MASTERY</c> or <c>ADDITIONAL_LOAD</c>), or null for none.</param>
/// <param name="Number">The variable's number (NUM_AUGMENTATIONS, ADDITIONAL_LOAD).</param>
/// <param name="Text">The variable's text (MASTERY).</param>
public readonly record struct AugmentationLine(string Token, string? Variable = null, long Number = 0, string? Text = null);

/// <summary>
/// The augmentation lines of the character information page (retail-gap S15, docs/retail-ui.md section 21.8): <c>gmCharacterInfoUI::UpdateAugmentations</c> (11.6096 0x004B9C90, read in 11.4186 at
/// 0x004B9000) and the carrying line of <c>UpdateLoad</c> (0x004B9640), as data. Each line shows only when its PropertyInt is above 0, except the luminance header, which is always appended.
/// </summary>
/// <remarks>
/// The masteries' names are the client's literals passed as text (<c>AddVariable_String</c>); the counts go in as integers (<c>AddVariable_Int</c>). The four capped luminance ratings show a base line
/// of at most 5 and, past 5, a specialisation line of the rest. Retail skips PropertyInt 337 (LumAugSurgeEffectRating) and 341 (LumAugVitality). ACE sends every one of these properties at login
/// (<c>[SendOnLogin]</c>, <c>ACE.Entity/Enum/Properties/PropertyInt.cs</c> @95ef426d) except 293 (AugmentationSpecializeGearcraft), whose line shows only after a live update.
/// </remarks>
public static class CharacterInfoAugmentations
{
    /// <summary>The variable that carries a count.</summary>
    public const string NumAugmentations = "NUM_AUGMENTATIONS";

    /// <summary>The variable that carries a mastery's name.</summary>
    public const string Mastery = "MASTERY";

    /// <summary>The variable that carries the carrying augmentations' extra load.</summary>
    public const string AdditionalLoad = "ADDITIONAL_LOAD";

    /// <summary>PropertyInt 230 AugmentationIncreasedCarryingCapacity (<c>UpdateLoad</c>'s augmentation line).</summary>
    public const uint CarryingProperty = 0xE6;

    /// <summary>The load each carrying augmentation adds in <c>UpdateLoad</c>'s line (20 x the count; the capacity itself is <c>EncumbranceSystem::EncumbranceCapacity</c>, 11.6096 0x004FD7A0).</summary>
    public const int LoadPerCarryingAugmentation = 20;

    private enum Value
    {
        None,
        Count,
        Times5,
        Times2,
        Capped,
    }

    private static readonly (uint Property, string Token, Value Value, string? SpecToken)[] Table =
    [
        (0x14D, "ID_CharacterInfo_Luminance_Base_Damage", Value.Capped, "ID_CharacterInfo_Luminance_Spec_Damage"),
        (0x14E, "ID_CharacterInfo_Luminance_Base_Reduction", Value.Capped, "ID_CharacterInfo_Luminance_Spec_Reduction"),
        (0x14F, "ID_CharacterInfo_Luminance_Base_Crit_Damage", Value.Capped, "ID_CharacterInfo_Luminance_Spec_Crit_Damage"),
        (0x150, "ID_CharacterInfo_Luminance_Base_Crit_Reduction", Value.Capped, "ID_CharacterInfo_Luminance_Spec_Crit_Reduction"),
        (0x152, "ID_CharacterInfo_Luminance_Base_Surge_Chance", Value.Count, null),
        (0x153, "ID_CharacterInfo_Luminance_Base_Mana_Use", Value.Times5, null),
        (0x154, "ID_CharacterInfo_Luminance_Base_Mana_Gain", Value.Times5, null),
        (0x156, "ID_CharacterInfo_Luminance_Base_Healing", Value.Count, null),
        (0x157, "ID_CharacterInfo_Luminance_Base_Skilled_Craft", Value.Count, null),
        (0x158, "ID_CharacterInfo_Luminance_Spec_Skilled_Spec", Value.Times2, null),
        (0x16D, "ID_CharacterInfo_Luminance_Base_All_Skills", Value.Count, null),
        (0xDA, "ID_CharacterInfo_Augmentation_Attribute_Strength", Value.Count, null),
        (0xDB, "ID_CharacterInfo_Augmentation_Attribute_Endurance", Value.Count, null),
        (0xDC, "ID_CharacterInfo_Augmentation_Attribute_Coordination", Value.Count, null),
        (0xDD, "ID_CharacterInfo_Augmentation_Attribute_Quickness", Value.Count, null),
        (0xDE, "ID_CharacterInfo_Augmentation_Attribute_Focus", Value.Count, null),
        (0xDF, "ID_CharacterInfo_Augmentation_Attribute_Self", Value.Count, null),
        (0xF0, "ID_CharacterInfo_Augmentation_Resist_Slash", Value.Count, null),
        (0xF1, "ID_CharacterInfo_Augmentation_Resist_Pierce", Value.Count, null),
        (0xF2, "ID_CharacterInfo_Augmentation_Resist_Blunt", Value.Count, null),
        (0xF3, "ID_CharacterInfo_Augmentation_Resist_Acid", Value.Count, null),
        (0x147, "ID_CharacterInfo_Augmentation_Resist_Nether", Value.Count, null),
        (0xF4, "ID_CharacterInfo_Augmentation_Resist_Fire", Value.Count, null),
        (0xF5, "ID_CharacterInfo_Augmentation_Resist_Frost", Value.Count, null),
        (0xF6, "ID_CharacterInfo_Augmentation_Resist_Lightning", Value.Count, null),
        (0xE0, "ID_CharacterInfo_Augmentation_Spec_Salvaging", Value.None, null),
        (0xE1, "ID_CharacterInfo_Augmentation_Spec_ItemTinkering", Value.None, null),
        (0xE2, "ID_CharacterInfo_Augmentation_Spec_ArmorTinkering", Value.None, null),
        (0xE3, "ID_CharacterInfo_Augmentation_Spec_MagicItemTinkering", Value.None, null),
        (0xE4, "ID_CharacterInfo_Augmentation_Spec_WeaponTinkering", Value.None, null),
        (0x125, "ID_CharacterInfo_Augmentation_Spec_Gearcraft", Value.None, null),
        (0xE5, "ID_CharacterInfo_Augmentation_ExtraPackSlot", Value.None, null),
        (0xE6, "ID_CharacterInfo_Augmentation_IncreasedCarryingCapacity", Value.Count, null),
        (0xE7, "ID_CharacterInfo_Augmentation_LessDeathItemLoss", Value.Count, null),
        (0xE8, "ID_CharacterInfo_Augmentation_SpellsRemainPastDeath", Value.None, null),
        (0xE9, "ID_CharacterInfo_Augmentation_CriticalDefense", Value.None, null),
        (0xEA, "ID_CharacterInfo_Augmentation_BonusXP", Value.None, null),
        (0xEB, "ID_CharacterInfo_Augmentation_BonusSalvage", Value.Count, null),
        (0xEC, "ID_CharacterInfo_Augmentation_BonusImbueChance", Value.None, null),
        (0xED, "ID_CharacterInfo_Augmentation_FasterRegen", Value.Count, null),
        (0xEE, "ID_CharacterInfo_Augmentation_IncreasedSpellDuration", Value.Count, null),
        (0x126, "ID_CharacterInfo_Augmentation_Infused_CreatureMagic", Value.Count, null),
        (0x127, "ID_CharacterInfo_Augmentation_Infused_ItemMagic", Value.Count, null),
        (0x128, "ID_CharacterInfo_Augmentation_Infused_LifeMagic", Value.Count, null),
        (0x129, "ID_CharacterInfo_Augmentation_Infused_WarMagic", Value.Count, null),
        (0x148, "ID_CharacterInfo_Augmentation_Infused_VoidMagic", Value.Count, null),
        (0x12C, "ID_CharacterInfo_Augmentation_SkilledMelee", Value.Count, null),
        (0x12D, "ID_CharacterInfo_Augmentation_SkilledMissile", Value.Count, null),
        (0x12E, "ID_CharacterInfo_Augmentation_SkilledMagic", Value.Count, null),
        (0x135, "ID_CharacterInfo_Augmentation_DamageBonus", Value.Count, null),
        (0x136, "ID_CharacterInfo_Augmentation_DamageResist", Value.Count, null),
        (0x12A, "ID_CharacterInfo_Augmentation_CriticalExpertise", Value.None, null),
        (0x12B, "ID_CharacterInfo_Augmentation_CriticalPower", Value.None, null),
        (0x146, "ID_CharacterInfo_Augmentation_JackOfAllTrades", Value.None, null),
    ];

    /// <summary>The section's lines for <paramref name="q"/>, in retail's order: the three masteries, the luminance header, the luminance lines, then the augmentation lines.</summary>
    public static IEnumerable<AugmentationLine> Lines(PlayerQualities q)
    {
        ArgumentNullException.ThrowIfNull(q);
        if (Int(q, 0x162) > 0)
        {
            yield return new AugmentationLine("ID_CharacterInfo_Mastery_Melee", Mastery, Text: MeleeMastery(Int(q, 0x162)));
        }

        if (Int(q, 0x163) > 0)
        {
            yield return new AugmentationLine("ID_CharacterInfo_Mastery_Ranged", Mastery, Text: RangedMastery(Int(q, 0x163)));
        }

        if (Int(q, 0x16A) > 0)
        {
            yield return new AugmentationLine("ID_CharacterInfo_Mastery_Summoning", Mastery, Text: SummoningMastery(Int(q, 0x16A)));
        }

        yield return new AugmentationLine("ID_CharacterInfo_Luminance_Header"); // appended whatever the luminance lines (11.4186 0x004B9000)
        foreach (var (property, token, value, spec) in Table)
        {
            var count = Int(q, property);
            if (count <= 0)
            {
                continue;
            }

            switch (value)
            {
                case Value.None:
                    yield return new AugmentationLine(token);
                    break;
                case Value.Count:
                    yield return new AugmentationLine(token, NumAugmentations, count);
                    break;
                case Value.Times5:
                    yield return new AugmentationLine(token, NumAugmentations, 5L * count);
                    break;
                case Value.Times2:
                    yield return new AugmentationLine(token, NumAugmentations, 2L * count);
                    break;
                case Value.Capped:
                    yield return new AugmentationLine(token, NumAugmentations, Math.Min(count, 5));
                    if (count > 5)
                    {
                        yield return new AugmentationLine(spec!, NumAugmentations, count - 5);
                    }

                    break;
            }
        }
    }

    /// <summary><c>UpdateLoad</c>'s augmentation line (after the burdened or unburdened line): with PropertyInt 230 above 0, the count and 20 x the count; else none.</summary>
    public static (int Count, int AdditionalLoad)? LoadAugmentation(PlayerQualities q)
    {
        ArgumentNullException.ThrowIfNull(q);
        var count = Int(q, CarryingProperty);
        return count > 0 ? (count, LoadPerCarryingAugmentation * count) : null;
    }

    /// <summary>PropertyInt 354 MeleeMastery's name (the client's literals).</summary>
    public static string MeleeMastery(int mastery) => mastery switch
    {
        1 => "Unarmed Weapons",
        2 => "Swords",
        3 => "Axes",
        4 => "Maces",
        5 => "Spears",
        6 => "Daggers",
        7 => "Staves",
        11 => "Two Handed Weapons",
        _ => "Unknown",
    };

    /// <summary>PropertyInt 355 RangedMastery's name (the client's literals).</summary>
    public static string RangedMastery(int mastery) => mastery switch
    {
        8 => "Bows",
        9 => "Crossbows",
        10 => "Thrown Weapons",
        12 => "Magical Spells",
        _ => "Unknown",
    };

    /// <summary>PropertyInt 362 SummoningMastery's name (the client's literals).</summary>
    public static string SummoningMastery(int mastery) => mastery switch
    {
        1 => "Primalist",
        2 => "Necromancer",
        3 => "Naturalist",
        _ => "Unknown",
    };

    private static int Int(PlayerQualities q, uint property) => q.TryGetInt(property, out var value) ? value : 0;
}

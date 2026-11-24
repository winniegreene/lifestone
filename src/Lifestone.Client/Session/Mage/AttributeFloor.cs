using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Motion;

namespace Lifestone.Client.Session.Mage;

/// <summary>One skill or vital whose formula reads an attribute: what a point of the attribute gives her through it.</summary>
/// <param name="Kind">Skill or vital.</param>
/// <param name="Id">The skill id, or the vital's maximum id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Formula">Its formula: the dats' SkillTable row for a skill, the SecondaryAttributeTable's for a vital (<c>AttributeFormulaDatTests</c> checks each against the dats).</param>
/// <param name="MinLevel">For a skill, the lowest advancement class at which the formula counts (the SkillTable's <c>_min_level</c>: 1 usable untrained, 2 from trained; ACE <c>CreatureSkill.IsUsable</c>); 0 for a vital.</param>
public sealed record AttributeReader(MageStatKind Kind, uint Id, string Name, SkillTableFormula Formula, uint MinLevel)
{
    /// <summary>The points of this skill or vital one point of <paramref name="attribute"/> gives: its multiplier over the formula's divisor (0 when the formula does not read it).</summary>
    /// <param name="attribute">The attribute id.</param>
    public double PerPoint(uint attribute) =>
        Formula.Divisor == 0 ? 0 : ((attribute == Formula.Attribute1 ? Formula.Attribute1Multiplier : 0) + (attribute == Formula.Attribute2 ? Formula.Attribute2Multiplier : 0)) / (double)Formula.Divisor;

    /// <summary>The slope as a fraction, "1/3" or "1".</summary>
    /// <param name="attribute">The attribute id.</param>
    public string Slope(uint attribute)
    {
        var m = (attribute == Formula.Attribute1 ? Formula.Attribute1Multiplier : 0) + (attribute == Formula.Attribute2 ? Formula.Attribute2Multiplier : 0);
        return Formula.Divisor == 1 ? m.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{m}/{Formula.Divisor}");
    }
}

/// <summary>
/// The every-attribute floor (the owner's ruling of 2026-11-23: she spends experience on every attribute, none of them is worthless) and each attribute's worth: what a point of it gives her, read from the
/// formulas ACE applies. docs/session.md section 67, "Every attribute".
/// </summary>
public static class AttributeFloor
{
    /// <summary>
    /// The floor is the attribute cap (<see cref="StatCap.MaxPercent"/>, 10%) over this: a quarter, 2.5% of the experience earned for each attribute. A policy that stands for the owner's ruling, not a game fact:
    /// the owner may change it. What a rank of Coordination buys against her grounds is small (docs/session.md section 67 has the simulator's figures), so the floor is a share, not a worth-weighted one.
    /// </summary>
    public const int CapDivisor = 4;

    /// <summary>The six attributes in the order the spend's lines name them.</summary>
    public static IReadOnlyList<(uint Id, string Name)> Attributes { get; } =
    [
        (MageTemplate.Strength, "Strength"), (MageTemplate.Endurance, "Endurance"), (MageTemplate.Coordination, "Coordination"),
        (MageTemplate.Quickness, "Quickness"), (MageTemplate.Focus, "Focus"), (MageTemplate.Self, "Self"),
    ];

    private const uint MissileDefense = 7, Alchemy = 38;

    /// <summary>Alchemy's SkillTable formula: (Coordination + Focus) / 3, from trained (<c>AttributeFormulaDatTests</c> reads it from the dats).</summary>
    /// <summary>A player's stamina and mana maxima: Endurance over 1 and Self over 1 (the VitalTable; ACE's AttributeFormula.cs:34-49 @95ef426d).</summary>
    internal static readonly SkillTableFormula MaxStaminaFormula = new(0, 1, 0, 1, MageTemplate.Endurance, 0), MaxManaFormula = new(0, 1, 0, 1, MageTemplate.Self, 0);

    internal static readonly SkillTableFormula AlchemyFormula = new(0, 1, 1, 3, MageTemplate.Coordination, MageTemplate.Focus);

    /// <summary>
    /// Every skill and vital of hers whose formula reads an attribute. ACE adds the formula to a skill's base only while the skill is usable (<c>CreatureSkill.Base</c> and <c>Current</c>, through
    /// <c>AttributeFormula.GetFormula</c>, CreatureSkill.cs:136-163 and AttributeFormula.cs:20-71 @95ef426d), and to a vital's maximum always (<c>CreatureVital.Base</c>, CreatureVital.cs:104-117). Jump is left out: no rule of hers jumps.
    /// </summary>
    public static IReadOnlyList<AttributeReader> Readers { get; } = BuildReaders();

    private static AttributeReader[] BuildReaders()
    {
        AttributeReader Skill(uint id, string name)
        {
            var (formula, minLevel) = QualitiesSkills.Formula(id) ?? throw new InvalidOperationException($"no formula for skill {id}");
            return new AttributeReader(MageStatKind.Skill, id, name, formula, minLevel);
        }

        return
        [
            Skill(MageTemplate.WarMagic, "War Magic"), Skill(MageTemplate.LifeMagic, "Life Magic"), Skill(MageTemplate.CreatureEnchantment, "Creature Enchantment"), Skill(MageTemplate.ItemEnchantment, "Item Enchantment"),
            Skill(MageTemplate.ManaConversion, "Mana Conversion"),
            new(MageStatKind.Skill, MageTemplate.ArcaneLore, "Arcane Lore", Fighter.FighterGearCheck.ArcaneLoreFormula, SkillRules.UntrainedClass), // the SkillTable's min_level 1: usable untrained

            new(MageStatKind.Skill, MageTemplate.MagicDefense, "Magic Defense", Grounds.GroundDraft.MagicDefenseFormula, SkillRules.UntrainedClass),
            Skill(MageTemplate.MeleeDefense, "Melee Defense"), Skill(MissileDefense, "Missile Defense"),
            new(MageStatKind.Skill, MageTemplate.Run, "Run", Vitals.CreaturePace.RunFormula, SkillRules.UntrainedClass),
            new(MageStatKind.Skill, Alchemy, "Alchemy", AlchemyFormula, SkillRules.TrainedClass),
            new(MageStatKind.Vital, MageTemplate.MaxHealth, "Max Health", Grounds.GroundDraft.MaxHealthFormula, 0),
            new(MageStatKind.Vital, MageTemplate.MaxStamina, "Max Stamina", MaxStaminaFormula, 0),
            new(MageStatKind.Vital, MageTemplate.MaxMana, "Max Mana", MaxManaFormula, 0),
        ];
    }

    /// <summary>The experience the floor asks of each attribute at <paramref name="earned"/>: <see cref="StatCap.MaxPercent"/> over <see cref="CapDivisor"/> percent of it.</summary>
    /// <param name="cap">The owner's cap.</param>
    /// <param name="earned">The experience earned.</param>
    public static ulong FloorXp(StatCap cap, ulong earned)
    {
        ArgumentNullException.ThrowIfNull(cap);
        const ulong whole = 100 * CapDivisor;
        return (earned / whole * (ulong)cap.MaxPercent) + (earned % whole * (ulong)cap.MaxPercent / whole);
    }

    /// <summary>The floor's percent as the lines print it ("2.5%").</summary>
    /// <param name="cap">The owner's cap.</param>
    public static string PercentText(StatCap cap)
    {
        ArgumentNullException.ThrowIfNull(cap);
        return (cap.MaxPercent / (double)CapDivisor).ToString("0.##", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>
    /// What a point of <paramref name="attribute"/> gives her: each reader of it with its slope and whether it counts for her now (a skill held below its <see cref="AttributeReader.MinLevel"/> gets nothing from it), and for
    /// Strength and Endurance their parts outside the formulas: the burden capacity (<see cref="EncumbranceSystem.EncumbranceCapacity"/>; ACE <c>Player.GetEncumbranceCapacity</c>, Player_Inventory.cs:46-51 @95ef426d) and the health
    /// regeneration's attribute modifier, 1 + (Strength + 2 x Endurance - 200) / 600 between 1 and 2.1 over the base attributes (ACE <c>Creature.GetAttributeMod</c>, Creature_Vitals.cs:174-199).
    /// </summary>
    /// <param name="attribute">The attribute id.</param>
    /// <param name="q">Her qualities, or null: no reader is judged usable or not.</param>
    public static string Worth(uint attribute, PlayerQualities? q)
    {
        var c = CultureInfo.InvariantCulture;
        var parts = new List<string>();
        foreach (var r in Readers.Where(r => r.PerPoint(attribute) > 0))
        {
            var state = string.Empty;
            if (q is not null && r.Kind == MageStatKind.Skill)
            {
                var cls = q.TryGetSkill(r.Id, out var s) ? s.AdvancementClass : 0u;
                state = cls == 0 ? " (not held)" : cls < r.MinLevel ? " (untrained: not counted)" : cls < SkillRules.TrainedClass ? " (untrained, counted)" : string.Empty;
            }

            parts.Add(string.Create(c, $"{r.Name} +{r.Slope(attribute)}{state}"));
        }

        if (attribute == MageTemplate.Strength)
        {
            parts.Add(string.Create(c, $"burden capacity +{Fighter.FighterKit.Capacity(2) - Fighter.FighterKit.Capacity(1)}"));
        }

        if (attribute is MageTemplate.Strength or MageTemplate.Endurance)
        {
            parts.Add(string.Create(c, $"health regeneration +{(attribute == MageTemplate.Endurance ? 2 : 1)}/600 of the rate{(RegenCapped(q) ? " (at its 2.1 cap: not counted)" : string.Empty)}"));
        }

        return parts.Count == 0 ? "nothing" : string.Join(", ", parts) + " a point";
    }

    /// <summary>True when her base Strength + 2 x Endurance is at or past 860, where ACE's health regeneration modifier stops at 2.1 (<c>Creature.GetAttributeMod</c>).</summary>
    private static bool RegenCapped(PlayerQualities? q) =>
        q is not null && q.TryGetAttribute(MageTemplate.Strength, out var s) && q.TryGetAttribute(MageTemplate.Endurance, out var e) && (s.Start + s.Ranks) + (2 * (e.Start + e.Ranks)) >= 860;
}

using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What another appraisal of the weapon in his hand would add.</summary>
public enum WeaponReading
{
    /// <summary>Nothing: its figures are known, or every appraisal says the same of them.</summary>
    Enough,

    /// <summary>Its own time, which the auras he had at the last one hid.</summary>
    Better,

    /// <summary>All of it: without one there is no swing.</summary>
    Needed,
}

/// <summary>What the live state says of him for a swing.</summary>
/// <param name="Sheet">Him, or null when a figure every swing needs is not known.</param>
/// <param name="Unknown">What the state does not hold, each a named TODO for the log.</param>
public sealed record SwingSheetRead(SwingSheet? Sheet, IReadOnlyList<string> Unknown)
{
    /// <summary>His stamina, or null when his qualities do not hold it.</summary>
    public SwingStamina? Stamina { get; init; }

    /// <summary>Whether to appraise the weapon in his hand.</summary>
    public WeaponReading Reading { get; init; }
}

/// <summary>
/// Him as a swing reads him, from the live state: the one place that reads it. Nothing is filled in: what the state does not hold is named. The formulas are <see cref="SwingMath"/>'s. docs/hazzard.md, "How he fights".
/// </summary>
public static class SwingSheetLive
{
    /// <summary>His PropertyInts (ACE.Entity/Enum/Properties/PropertyInt.cs @95ef426d), each sent at the login: his ratings, and the augmentations that count in them.</summary>
    private const uint DamageRating = 307, WeaknessRating = 329, AugmentationDamage = 309, LuminanceDamage = 333,
        CriticalDamageRating = 314, AugmentationCriticalDamage = 299, LuminanceCriticalDamage = 335, CriticalRating = 313, AugmentationCritical = 298;

    /// <summary>The ratings of a piece he wears (<c>Creature.GetEquippedItemsRatingSum</c>).</summary>
    private const uint GearDamage = 370, GearCritical = 372, GearCriticalDamage = 374;

    /// <summary>The weapon's own properties, all sent in its appraisal.</summary>
    private const uint AttackType = 47, SlayerCreatureType = 166, ImbuedEffect = 179, CriticalMultiplier = 136, CriticalFrequency = 147, IgnoreArmor = 155;

    /// <summary>The melee skills ACE retired: a weapon of one swings with the highest of Light, Heavy and Finesse Weapons (<c>SkillExtensions.RetiredMelee</c>, <c>Player_Combat.GetHighestMeleeSkill</c>).</summary>
    internal static readonly IReadOnlyList<uint> RetiredMelee = [1, 4, 5, 9, 10, 11, 13], InTheirPlace = [45, 44, FinesseWeapons];

    private const uint FinesseWeapons = 46, SneakAttack = 51, Recklessness = 50;

    /// <summary>PropertyDataId 55, the spell a weapon casts on a strike (<c>WorldObject.TryProcItem</c>). Its rate, PropertyFloat 156, is in no appraisal.</summary>
    private const uint ProcSpell = 55;

    /// <summary>PropertyFloat 4, which Rejuvenation multiplies (<c>EnchantmentManager.GetRegenerationMod</c>).</summary>
    private const uint StaminaRate = 4;

    /// <summary>The time ACE swings a weapon at that states none (<c>WorldObject_Weapon.defaultSpeed</c>): 34 melee weapons of the world, and 59 state 0 (SELECT weenie_properties_int type 49).</summary>
    private const int DefaultTime = 40;

    /// <summary>ACE's WeaponType.Unarmed.</summary>
    private const int FistWeapon = 1;

    /// <summary>What a mastered weapon adds to his damage rating (<c>DamageEvent</c>'s HeritageMod): every weapon but the ones that say they are tough to master, by the server's universal_masteries.</summary>
    private const int Mastery = 5;

    /// <summary>Him in <paramref name="state"/>, by the dats' SkillTable.</summary>
    public static SwingSheetRead Of(GameState state, SkillTableData? skills)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (stance, burden) = (CombatStances.Of(state), 0);
        WorldObject? main = null;
        foreach (var held in state.Self.Inventory.Equipped)
        {
            if ((held.Location & (uint)(EquipMask.MeleeWeapon | EquipMask.TwoHanded | EquipMask.Shield)) == 0)
            {
                continue;
            }

            if (!state.Objects.TryGet(held.Guid, out var item))
            {
                return new(null, ["TODO(swing-hands-unread): the server has not described what is in his hands: his swing is not known"]);
            }

            burden += item.Weenie.Burden ?? 0; // ACE sends none for a burden of 0
            main = (held.Location & (uint)EquipMask.Shield) == 0 ? item : main;
        }

        if (main is null || stance is not (CombatStances.SwordCombat or CombatStances.SwordShieldCombat or CombatStances.TwoHandedSwordCombat))
        {
            return new(null, [$"TODO(swing-hands): he stands in {CombatStances.Name(stance)}, not with one melee weapon in his hands: his swing is not known"]);
        }

        if (!state.Appraisals.TryGet(main.Guid, out var a) || a.Weapon is not { } w)
        {
            return new(null, [$"TODO(swing-weapon-unread): the {main.Name} has not been appraised: its damage, speed and offence are not known"]) { Reading = WeaponReading.Needed };
        }

        if (a.Int(AppraisalIds.WeaponType) == FistWeapon)
        {
            stance = CombatStances.HandCombat; // with a shield too (Creature.GetWeaponStance, AddShieldStance); ACE sends a weapon's kind, not its combat style
        }

        var q = state.Self.Qualities;
        var me = new QualitiesSkills(q);
        var skill = Skill(q, skills, w.WeaponSkill);
        var strength = me.CurrentAttribute(w.WeaponSkill == FinesseWeapons ? FighterTemplate.Coordination : FighterTemplate.Strength);
        if (skill is not { } attack || strength is not { } attribute || me.CurrentAttribute(FighterTemplate.Quickness) is not { } quickness || me.Attribute(FighterTemplate.Endurance) is not { } endurance)
        {
            return new(null, [$"TODO(swing-skill-unread): his weapon skill {w.WeaponSkill} or an attribute is not in his qualities, or the SkillTable is not loaded"]);
        }

        // a weapon that takes no enchantment takes none of his auras but the one on its speed (WorldObject_Weapon.IsEnchantable, GetWeaponSpeed)
        var enchantable = a.Int(AppraisalIds.ResistMagic) is not >= 9999;
        Auras In(Appraisal answer) => enchantable && answer.WielderEnchantments is { } then ? Auras.Of(then) : default; // none in the figures of a weapon he did not hold
        var (shown, now) = (In(a), Auras.Of(q.Enchantments));
        var (unknown, reading) = (new List<string>(), WeaponReading.Enough);
        var own = (int)w.WeaponTime - shown.Time;
        if (w.WeaponTime == 0)
        {
            if (a.Timed is { Weapon: { } earlier } timed && (int)earlier.WeaponTime - In(timed).Time is var told && told <= own)
            {
                own = told;
            }
            else if (shown.Time < 0 && own + now.Time > 0)
            {
                // it is anything from 0 to what the aura took: the most is taken, his slowest swing
                reading = WeaponReading.Better;
                unknown.Add($"TODO(swing-weapon-time): the {main.Name} was shown with a time of 0 under an aura that hid its own: {own}, the most it may be, is taken until it is appraised under the auras he has now");
            }
            else if (shown.Time >= 0 && DefaultTime + now.Time > 0)
            {
                own = DefaultTime;
                unknown.Add($"TODO(swing-weapon-no-time): the {main.Name} shows a time of 0 with no aura on it, as ACE shows a weapon that states 0 and one that states none: it is taken to state none, his slower swing");
            }
        }

        if (a.DataId(ProcSpell) is not null)
        {
            unknown.Add($"TODO(swing-cast-on-strike): the {main.Name} casts a spell on some strikes, and no message says on how many: it is not counted");
        }

        foreach (var unseen in state.Self.Inventory.Equipped.Where(e => !state.Objects.TryGet(e.Guid, out _)))
        {
            unknown.Add($"TODO(swing-worn-undescribed): the server has not described what he wears at {(EquipMask)unseen.Location}: what it adds to his ratings is not counted");
        }

        var (gearDamage, gearCritical, gearCriticalDamage) = (0, 0, 0);
        foreach (var piece in SelfEquipJudge.Worn(state))
        {
            if (piece.Appraisal is not { IsNotFound: false } worn)
            {
                unknown.Add($"TODO(swing-worn-unread): the {piece.Name} he wears has not been appraised: what it adds to his ratings is not counted");
                continue;
            }

            gearDamage += worn.Int(GearDamage) ?? 0;
            gearCritical += worn.Int(GearCritical) ?? 0;
            gearCriticalDamage += worn.Int(GearCriticalDamage) ?? 0;
        }

        if (a.Int(SlayerCreatureType) is { } slays)
        {
            unknown.Add($"TODO(swing-slayer-bonus): the {main.Name} hits creatures of type {slays} harder, and no message says by how much: it is not counted");
        }

        if (a.Float(IgnoreArmor) is not null)
        {
            unknown.Add($"TODO(swing-armour-cleaving): the {main.Name} passes some armour, by the levels of its spells: it is not counted");
        }

        if (me.AdvancementClass(Recklessness) >= SkillRules.TrainedClass || me.AdvancementClass(SneakAttack) >= SkillRules.TrainedClass)
        {
            unknown.Add("TODO(swing-reckless): he has trained Recklessness or Sneak Attack: what they add to a hit is not counted");
        }

        SwingStamina? stamina = null;
        if (q.TryGetVitalLevels(FighterTemplate.MaxStamina, out var has, out var most))
        {
            stamina = new SwingStamina((int)has, (int)most, SwingMath.StaminaPerBeat(Vitals.FightLines.ResistanceMod(q.Enchantments, StaminaRate)));
        }
        else
        {
            unknown.Add("TODO(swing-stamina-unread): his stamina is not in his qualities: his swings and his kill are worked out as if he had enough");
        }

        var imbued = unchecked((uint)(a.Int(ImbuedEffect) ?? 0));
        bool Has(uint effect) => (imbued & effect) != 0;
        var cuts = new Dictionary<uint, double>();
        foreach (var (_, bit) in ArmourSheet.DamageTypes)
        {
            var cleaves = a.Int(AppraisalIds.ResistanceModifierType) == (int)bit ? 1 + (a.Float(AppraisalIds.ResistanceModifier) ?? 1) : 1;
            cuts[bit] = Math.Max(cleaves, Has(SwingMath.RendingOf(bit)) ? SwingMath.Rending(attack.Base) : 1);
        }

        var criticalRating = Own(q, CriticalRating) + Enchanted(q, CriticalRating) + Own(q, AugmentationCritical) + gearCritical;
        var weapon = new SwingWeapon(
            main.Name,
            w.DamageType,
            unchecked((uint)(a.Int(AttackType) ?? 0)),
            Math.Max(0, (int)w.Damage - shown.Damage + (enchantable ? now.Damage : 0)) * w.DamageMod,
            w.DamageVariance)
        {
            CriticalChance = Math.Max(a.Float(CriticalFrequency) ?? SwingWeapon.DefaultCriticalChance, Has(SwingMath.CriticalStrikeEffect) ? SwingMath.CriticalStrike(attack.Base) : 0) + (criticalRating * 0.01),
            CriticalMultiplier = Math.Max(a.Float(CriticalMultiplier) ?? 1, Has(SwingMath.CripplingBlowEffect) ? SwingMath.CripplingBlow(attack.Base) : 0),
            ArmourLeft = Has(CreatureArms.IgnoreAllArmour) ? 0 : Has(CreatureArms.ArmourRending) ? SwingMath.ArmourRending(attack.Base) : 1,
            Cuts = cuts,
        };
        return new(
            new SwingSheet(
                weapon,
                stance,
                SwingMath.AttackSkill(attack.Current, w.WeaponOffense - shown.Offence + (enchantable ? now.Offence : 0)),
                SwingMath.AttributeFactor((uint)attribute),
                SwingMath.AnimationSpeed((uint)quickness, (uint)Math.Max(0, own + now.Time)),
                burden,
                SwingMath.StaminaShare((uint)endurance))
            {
                DamageRating = Own(q, DamageRating) + Enchanted(q, DamageRating) - Enchanted(q, WeaknessRating) + (3 * Own(q, AugmentationDamage)) + Own(q, LuminanceDamage) + gearDamage + (CasterWar.IsTough(a) ? 0 : Mastery),
                CriticalDamageRating = Own(q, CriticalDamageRating) + Enchanted(q, CriticalDamageRating) + (3 * Own(q, AugmentationCriticalDamage)) + Own(q, LuminanceCriticalDamage) + gearCriticalDamage,
            },
            unknown) { Stamina = stamina, Reading = reading };
    }

    /// <summary>The skill ACE swings a weapon with (<c>Player_Combat.GetCurrentWeaponSkill</c>): its value now and its value without enchantments, which the imbues read; null when it cannot be read.</summary>
    private static (uint Current, uint Base)? Skill(PlayerQualities q, SkillTableData? skills, uint weaponSkill)
    {
        (uint Current, uint Base)? best = null;
        foreach (var id in RetiredMelee.Contains(weaponSkill) ? InTheirPlace : [weaponSkill])
        {
            if (skills is not null && skills.TryGetSkill(id, out var entry) && SkillRules.TryCurrentOver(q, id, entry.Formula, entry.MinLevel, q.Enchantments, out var current)
                && SkillRules.TryBase(q, id, entry.Formula, entry.MinLevel, out var own) && (best is not { } held || current > held.Current))
            {
                best = (current, own);
            }
        }

        return best;
    }

    private static int Own(PlayerQualities q, uint id) => q.TryGetInt(id, out var value) ? value : 0;

    /// <summary>What the enchantments on him add to a rating (<c>EnchantmentManager.GetRating</c>).</summary>
    private static int Enchanted(PlayerQualities q, uint id) => (int)Math.Round(EnchantmentRules.Adds(q.Enchantments, EnchantmentRules.IntKind, id));

    /// <summary>
    /// What his auras add to a weapon's damage, time and offence (<c>EnchantmentManager.GetDamageBonus</c>, <c>GetWeaponSpeedMod</c>, <c>GetAttackMod</c>). ACE reads each from two properties, and the spell table uses
    /// both. No spell changes a weapon's variance (SELECT name FROM spell WHERE stat_Mod_Key=22: all on the Jump skill).
    /// </summary>
    private readonly record struct Auras(int Damage, int Time, double Offence)
    {
        public static Auras Of(ImmutableArray<EnchantmentDesc> on) => new(
            (int)(EnchantmentRules.Adds(on, EnchantmentRules.IntKind, 44) + EnchantmentRules.Adds(on, EnchantmentRules.IntKind, 360)), // Damage, WeaponAuraDamage
            (int)(EnchantmentRules.Adds(on, EnchantmentRules.IntKind, 49) + EnchantmentRules.Adds(on, EnchantmentRules.IntKind, 361)), // WeaponTime, WeaponAuraSpeed
            EnchantmentRules.Adds(on, Vitals.FightLines.FloatKind, 62) + EnchantmentRules.Adds(on, Vitals.FightLines.FloatKind, 168)); // WeaponOffense, WeaponAuraOffense
    }
}

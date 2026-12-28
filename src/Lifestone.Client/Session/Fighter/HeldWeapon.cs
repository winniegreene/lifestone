using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// The weapon in his main hand in ACE's own figures: what is enchanted on it counted, his auras not. The live state (<see cref="SwingSheetLive"/>) and a saved sheet's rows (<see cref="Rating.HerSheetFile"/>) each fill one, and
/// <see cref="Sheet"/> makes him out of it.
/// </summary>
/// <param name="Name">Its name, for a line.</param>
/// <param name="Stance">The stance of the places his weapon and his shield are in.</param>
/// <param name="Burden">The burden of what is in his two hands.</param>
internal sealed record HeldWeapon(string Name, uint Stance, int Burden)
{
    /// <summary>The time ACE swings a weapon at that states none (<c>WorldObject_Weapon.defaultSpeed</c>): 34 melee weapons of the world, and 59 state 0 (SELECT weenie_properties_int type 49).</summary>
    public const int DefaultTime = 40;

    /// <summary>A weapon of this ResistMagic takes no aura but the one on its speed (<c>WorldObject_Weapon.IsEnchantable</c>, <c>GetWeaponSpeed</c>).</summary>
    public const int TakesNoSpell = 9999;

    /// <summary>Its properties that no profile of an appraisal holds (ACE.Entity/Enum/Properties @95ef426d): PropertyInt 47, 166 and 179, PropertyFloat 136, 147 and 155, PropertyDataId 55.</summary>
    public const uint AttackTypeInt = 47, SlayerCreatureTypeInt = 166, ImbuedEffectInt = 179, CriticalMultiplierFloat = 136, CriticalFrequencyFloat = 147, IgnoreArmorFloat = 155, ProcSpellDid = 55;

    /// <summary>The melee skills ACE retired: a weapon of one swings with the highest of Light, Heavy and Finesse Weapons (<c>SkillExtensions.RetiredMelee</c>, <c>Player_Combat.GetHighestMeleeSkill</c>).</summary>
    public static readonly IReadOnlyList<uint> RetiredMelee = [1, 4, 5, 9, 10, 11, 13], InTheirPlace = [45, 44, FinesseWeapons];

    private const uint FinesseWeapons = 46;

    /// <summary>ACE's AttackType.Unarmed. Every weapon of the fists states one of its bits, and of the other melee weapons one does (SELECT weenie_properties_int types 46 and 47).</summary>
    private const uint Fists = 0x1 | 0x8 | 0x10;

    /// <summary>What a mastered weapon adds to his damage rating (<c>DamageEvent</c>'s HeritageMod): every weapon but the ones that say they are tough to master, by the server's universal_masteries.</summary>
    private const int Mastery = 5;

    /// <summary>The skill it names.</summary>
    public uint Skill { get; init; }

    public uint DamageType { get; init; }

    public uint AttackType { get; init; }

    public int Damage { get; init; }

    public double DamageMod { get; init; } = 1;

    public double Variance { get; init; }

    public double Offence { get; init; } = 1;

    /// <summary>What it multiplies his Melee Defense by (PropertyFloat WeaponDefense).</summary>
    public double Defence { get; init; } = 1;

    public int Time { get; init; }

    public uint Imbued { get; init; }

    public double? CriticalFrequency { get; init; }

    public double? CriticalMultiplier { get; init; }

    /// <summary>The damage type its ResistanceModifier cleaves, or 0, and what it multiplies the resistance by.</summary>
    public (uint Type, double By) Cleaves { get; init; } = (0, 1);

    public bool Tough { get; init; }

    public bool Enchantable { get; init; } = true;

    /// <summary>What it does that no figure here counts, each a named TODO.</summary>
    public ImmutableArray<string> NotCounted { get; init; } = [];

    /// <summary>The stance he swings it in: for a weapon of the fists that of bare hands, with a shield too (<c>Creature.GetWeaponStance</c>, <c>AddShieldStance</c>).</summary>
    private uint SwungIn => (AttackType & Fists) != 0 ? CombatStances.HandCombat : Stance;

    /// <summary>The attribute behind its damage (<c>Creature.GetAttributeMod</c>).</summary>
    public uint Attribute => Skill == FinesseWeapons ? FighterTemplate.Coordination : FighterTemplate.Strength;

    /// <summary>The skills it may be swung with: its own, or the three that stand for a retired one.</summary>
    public IReadOnlyList<uint> Skills => RetiredMelee.Contains(Skill) ? InTheirPlace : [Skill];

    /// <summary>What it multiplies his Melee Defense by in a fight, the auras of <paramref name="on"/> counted (<c>WorldObject_Weapon.GetWeaponMeleeDefenseModifier</c>).</summary>
    public double DefenceFactor(ImmutableArray<EnchantmentDesc> on) => Enchantable ? Defence + SwingAuras.DefenceOf(on) : Defence;

    /// <summary>What it multiplies his attack skill by, with <paramref name="auras"/> on him (<c>WorldObject_Weapon.GetWeaponOffenseModifier</c>).</summary>
    public double OffenceFactor(in SwingAuras auras) => Offence + (Enchantable ? auras.Offence : 0);

    /// <summary>Him with it in his hand.</summary>
    /// <param name="attack">His skill with it now, and without enchantments, which its imbues read.</param>
    /// <param name="attribute">His <see cref="Attribute"/> now.</param>
    /// <param name="quickness">His Quickness now.</param>
    /// <param name="endurance">His Endurance without enchantments.</param>
    /// <param name="on">The enchantments on him: his auras.</param>
    /// <param name="ratings">His ratings.</param>
    public SwingSheet Sheet((uint Current, uint Base) attack, uint attribute, uint quickness, uint endurance, ImmutableArray<EnchantmentDesc> on, SwingRatings ratings)
    {
        var auras = SwingAuras.Of(on);
        bool Has(uint effect) => (Imbued & effect) != 0;
        var cuts = new Dictionary<uint, double>();
        foreach (var (_, bit) in ArmourSheet.DamageTypes)
        {
            cuts[bit] = Math.Max(Cleaves.Type == bit ? Cleaves.By : 1, Has(SwingMath.RendingOf(bit)) ? SwingMath.Rending(attack.Base) : 1);
        }

        var weapon = new SwingWeapon(Name, DamageType, AttackType, Math.Max(0, Damage + (Enchantable ? auras.Damage : 0)) * DamageMod, Variance)
        {
            CriticalChance = Math.Max(CriticalFrequency ?? SwingWeapon.DefaultCriticalChance, Has(SwingMath.CriticalStrikeEffect) ? SwingMath.CriticalStrike(attack.Base) : 0) + (ratings.Critical * 0.01),
            CriticalMultiplier = Math.Max(CriticalMultiplier ?? 1, Has(SwingMath.CripplingBlowEffect) ? SwingMath.CripplingBlow(attack.Base) : 0),
            ArmourLeft = Has(CreatureArms.IgnoreAllArmour) ? 0 : Has(CreatureArms.ArmourRending) ? SwingMath.ArmourRending(attack.Base) : 1,
            Cuts = cuts,
        };
        return new SwingSheet(
            weapon,
            SwungIn,
            SwingMath.AttackSkill(attack.Current, OffenceFactor(in auras)),
            SwingMath.AttributeFactor(attribute),
            SwingMath.AnimationSpeed(quickness, (uint)Math.Max(0, Time + auras.Time)),
            Burden,
            SwingMath.StaminaShare(endurance))
        {
            DamageRating = ratings.Damage + (Tough ? 0 : Mastery),
            CriticalDamageRating = ratings.CriticalDamage,
        };
    }

    public static string CastsOnStrike(string name) => $"TODO(swing-cast-on-strike): the {name} casts a spell on some strikes, and no message says on how many: it is not counted";

    public static string Slays(string name, int creatureType) => $"TODO(swing-slayer-bonus): the {name} hits creatures of type {creatureType} harder, and no message says by how much: it is not counted";

    public static string PassesSomeArmour(string name) => $"TODO(swing-armour-cleaving): the {name} passes some armour, by the levels of its spells: it is not counted";
}

/// <summary>
/// What a registry adds to a weapon's damage, time and offence (<c>EnchantmentManager.GetDamageBonus</c>, <c>GetWeaponSpeedMod</c>, <c>GetAttackMod</c>): the auras on him, or the enchantments on the weapon itself. ACE reads
/// each from two properties, and the spell table uses both. No spell changes a weapon's variance (SELECT name FROM spell WHERE stat_Mod_Key=22: all on the Jump skill).
/// </summary>
internal readonly record struct SwingAuras(int Damage, int Time, double Offence)
{
    public static SwingAuras Of(ImmutableArray<EnchantmentDesc> on) => new(
        (int)(EnchantmentRules.Adds(on, EnchantmentRules.IntKind, 44) + EnchantmentRules.Adds(on, EnchantmentRules.IntKind, 360)), // Damage, WeaponAuraDamage
        (int)(EnchantmentRules.Adds(on, EnchantmentRules.IntKind, 49) + EnchantmentRules.Adds(on, EnchantmentRules.IntKind, 361)), // WeaponTime, WeaponAuraSpeed
        EnchantmentRules.Adds(on, Vitals.FightLines.FloatKind, 62) + EnchantmentRules.Adds(on, Vitals.FightLines.FloatKind, 168)); // WeaponOffense, WeaponAuraOffense

    /// <summary>The same for a weapon's defence (<c>EnchantmentManager.GetDefenseMod</c>), which a reader asks alone.</summary>
    public static double DefenceOf(ImmutableArray<EnchantmentDesc> on) =>
        EnchantmentRules.Adds(on, Vitals.FightLines.FloatKind, GearScore.WeaponDefenseFloat) + EnchantmentRules.Adds(on, Vitals.FightLines.FloatKind, CasterFold.DefenceKey);
}

/// <summary>His ratings as a blow reads them, a mastered weapon's not in (<c>Creature.GetDamageRating</c>, <c>GetCritDamageRating</c>, <c>GetCritRating</c>).</summary>
internal readonly record struct SwingRatings(int Damage, int CriticalDamage, int Critical)
{
    /// <summary>His PropertyInts (ACE.Entity/Enum/Properties/PropertyInt.cs @95ef426d), each sent at the login: his ratings, and the augmentations that count in them.</summary>
    private const uint DamageRating = 307, WeaknessRating = 329, AugmentationDamage = 309, LuminanceDamage = 333,
        CriticalDamageRating = 314, AugmentationCriticalDamage = 299, LuminanceCriticalDamage = 335, CriticalRating = 313, AugmentationCritical = 298;

    /// <summary>The ratings of a piece he wears (<c>Creature.GetEquippedItemsRatingSum</c>).</summary>
    private const uint GearDamage = 370, GearCritical = 372, GearCriticalDamage = 374;

    /// <summary>His.</summary>
    /// <param name="own">His PropertyInt of an id, 0 for none.</param>
    /// <param name="on">The enchantments on him (<c>EnchantmentManager.GetRating</c>).</param>
    /// <param name="worn">The sum of a PropertyInt over the pieces he wears.</param>
    public static SwingRatings Of(Func<uint, int> own, ImmutableArray<EnchantmentDesc> on, Func<uint, int> worn)
    {
        int Enchanted(uint id) => (int)Math.Round(EnchantmentRules.Adds(on, EnchantmentRules.IntKind, id));
        return new(
            own(DamageRating) + Enchanted(DamageRating) - Enchanted(WeaknessRating) + (3 * own(AugmentationDamage)) + own(LuminanceDamage) + worn(GearDamage),
            own(CriticalDamageRating) + Enchanted(CriticalDamageRating) + (3 * own(AugmentationCriticalDamage)) + own(LuminanceCriticalDamage) + worn(GearCriticalDamage),
            own(CriticalRating) + Enchanted(CriticalRating) + own(AugmentationCritical) + worn(GearCritical));
    }
}

using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Creatures;

/// <summary>One outcome of what a creature holds once ACE has built it: the weenie class in each place, 0 for none.</summary>
/// <param name="Chance">The share of its spawns that hold this.</param>
/// <param name="Melee">The melee weapon in its right hand.</param>
/// <param name="Missile">The launcher or thrown weapon.</param>
/// <param name="Ammunition">The launcher's ammunition.</param>
/// <param name="OffHand">The second weapon of a dual wield.</param>
/// <param name="Shield">The shield.</param>
public readonly record struct ArmsOutcome(double Chance, uint Melee, uint Missile, uint Ammunition, uint OffHand, uint Shield)
{
    /// <summary>
    /// The spells its items cast on it as ACE builds it, those that stand (<c>creature-arms.json</c>, <c>worn</c>); empty for a spawn nothing is cast on. ACE casts a piece of clothing's as the creature puts it on
    /// and a weapon's a tenth of a second after it is wielded (<c>Creature.TryActivateItemSpells</c>, Creature_Equipment.cs:282-309 @95ef426d).
    /// </summary>
    public IReadOnlyList<int> Spells { get; init; } = [];

    /// <summary>How many of its wielded items hold the Magic Defense imbue: ACE adds one to its Magic Defense for each (<c>Creature.GetEffectiveMagicDefense</c>, Creature_Magic.cs:172-183 @95ef426d).</summary>
    public int MagicWards { get; init; }
}

/// <summary>The creature-arms table as parsed.</summary>
internal sealed record ArmsTable(
    FrozenDictionary<uint, ArmsOutcome[]> Arms,
    FrozenDictionary<uint, ArmsWeapon> Weapons,
    FrozenDictionary<uint, (int DVal, double DVar)> Untyped,
    FrozenDictionary<uint, CreatureRatings> Ratings,
    FrozenDictionary<uint, SpellFact> Spells,
    FrozenDictionary<uint, ArmsOutcome[]> Worn,
    FrozenDictionary<int, SpellFact> WornSpells);

/// <summary>What ACE's monster damage and its attack loop read of a weapon or of ammunition; a property the weenie does not state is -1.</summary>
public sealed record ArmsWeapon(uint Wcid, int Kind, int Damage, double DamageMod, double Variance, int DamageType, double CriticalMultiplier, double CriticalFrequency, int CombatStyle, int AttackType)
{
    /// <summary>Its hits pass her life magic (ACE's IgnoreMagicResist on the weapon, read beside its wielder's: <c>Creature.GetResistanceMod</c>, Creature_Properties.cs:102 @95ef426d).</summary>
    public bool IgnoresMagicResist { get; init; }

    /// <summary>Its hits pass her armour's magic (IgnoreMagicArmor on the weapon: <c>Creature.GetArmorMod</c>, Monster_Melee.cs:427).</summary>
    public bool IgnoresMagicArmour { get; init; }

    /// <summary>Its imbued effects, ACE's ImbuedEffectType bits (<see cref="CreatureArms.ArmourRending"/> and the others).</summary>
    public uint Imbued { get; init; }

    /// <summary>True when it states an IgnoreArmor: it cleaves armour, by the level of its spells (<see cref="SpellLevel"/>).</summary>
    public bool CleavesArmour { get; init; }

    /// <summary>Its ResistanceModifier against <see cref="ResistanceModifierType"/>, -1 when it states none.</summary>
    public double ResistanceModifier { get; init; } = -1;

    /// <summary>The DamageType its ResistanceModifier answers, 0 when it states none.</summary>
    public uint ResistanceModifierType { get; init; }

    /// <summary>The highest level of the spells of its book, 0 with none.</summary>
    public int SpellLevel { get; init; }

    /// <summary>False for a weapon no spell is laid on (ACE's <c>IsEnchantable</c>: a ResistMagic of 9999 or more): its wielder's auras do not reach it (BaseDamageMod.cs:54-61 @95ef426d).</summary>
    public bool Enchantable { get; init; } = true;

    /// <summary>Its WeaponOffense, ACE's 1 when it states none: a melee weapon's multiplies its wielder's attack skill (<c>Creature.GetEffectiveAttackSkill</c>, Creature_Combat.cs:464-475 @95ef426d).</summary>
    public double Offence { get; init; } = 1;

    /// <summary>The share of a shield's level its hits pass (<c>GetIgnoreShieldMod</c>, WorldObject_Weapon.cs:804-810 @95ef426d).</summary>
    public double IgnoresShield { get; init; }
}

/// <summary>What ACE's damage reads of the attacker itself, beside its weapon (<c>creature-arms.json</c>, <c>ratings</c>).</summary>
/// <param name="Damage">Its DamageRating: its hits and its spells are multiplied by (100 + it) / 100 (DamageEvent.cs:231, SpellProjectile.cs:738-739 @95ef426d).</param>
/// <param name="Crit">Its CritRating: a hundredth of it is added to its chance of a critical (WorldObject_Weapon.cs:307-308).</param>
/// <param name="CritDamage">Its CritDamageRating, added to its DamageRating for a critical (DamageEvent.cs:277-280).</param>
/// <param name="CleavesArmour">It states an IgnoreArmor of its own: it cleaves armour by the level of its spells.</param>
/// <param name="SpellLevel">The highest level of the spells of its book, 0 with none.</param>
/// <param name="IgnoresShield">The share of a shield's level its hits pass, with any weapon (<c>GetIgnoreShieldMod</c>, WorldObject_Weapon.cs:804-810).</param>
public readonly record struct CreatureRatings(int Damage, int Crit, int CritDamage, bool CleavesArmour, int SpellLevel, double IgnoresShield);

/// <summary>What a spell of a creature's book changes (<c>creature-arms.json</c>, <c>spell_facts</c>), beside its damage columns in the creature table.</summary>
/// <param name="StatModType">An enchantment's ACE EnchantmentTypeFlags, 0 for a spell that is none.</param>
/// <param name="StatModKey">The property, skill or attribute it changes.</param>
/// <param name="StatModValue">By how much: a multiplier or an addend, as the flags say.</param>
/// <param name="Proportion">A transfer's share of the source vital, 0 for a spell that is none.</param>
/// <param name="TransferCap">The most a transfer takes, 0 or less for no cap.</param>
public readonly record struct SpellFact(uint StatModType, uint StatModKey, double StatModValue, double Proportion, int TransferCap)
{
    /// <summary>ACE's EnchantmentTypeFlags (ACE.Entity/Enum/EnchantmentTypeFlags.cs @95ef426d).</summary>
    public const uint Attribute = 0x1, Vital = 0x2, Int = 0x4, Float = 0x8, Skill = 0x10, BodyArmour = 0x80, Multiplicative = 0x4000, Additive = 0x8000;

    /// <summary>True for a spell ACE casts on its caster (the dats' SpellFlags.SelfTargeted).</summary>
    public bool Self { get; init; }

    /// <summary>Its school in the dats (ACE's MagicSchool: 1 war, 2 life, 3 item, 4 creature, 5 void), 0 when not read.</summary>
    public int School { get; init; }

    /// <summary>Its category in the dats: of two enchantments of one category the one of more <see cref="Power"/> stands.</summary>
    public int Category { get; init; }

    public int Power { get; init; }

    /// <summary>Its base mana in the dats.</summary>
    public int Mana { get; init; }

    /// <summary>False for a spell that always lands: the dats do not mark it Resistable, and ACE makes no roll on its target's Magic Defense (<c>WorldObject.TryResistSpell</c>, WorldObject_Magic.cs:119-124 @95ef426d).</summary>
    public bool Resistable { get; init; } = true;

    /// <summary>
    /// A transfer's ACE TransferFlags (ACE.Entity/Enum/TransferFlags.cs @95ef426d): 1 the caster is the source, 2 the target is the source, 4 the caster is the destination, 8 the target is the
    /// destination (<c>HandleCastSpell_Transfer</c>, WorldObject_Magic.cs:697-732). A drain is 2 with 4: its source's drain resistance answers it, and no other transfer's.
    /// </summary>
    public uint TransferFlags { get; init; }

    public const uint CasterSource = 1, TargetSource = 2, CasterDestination = 4, TargetDestination = 8;

    /// <summary>True for a transfer that takes from its target (ACE reads the source as the target unless the flags name the caster): her health, when the source vital is health.</summary>
    public bool TakesFromTarget => (TransferFlags & CasterSource) == 0;

    /// <summary>True for a transfer that gives to its caster.</summary>
    public bool GivesToCaster => (TransferFlags & CasterDestination) != 0;

    /// <summary>True for a drain: it takes from its target and gives to its caster.</summary>
    public bool IsDrain => (TransferFlags & (TargetSource | CasterDestination)) == (TargetSource | CasterDestination);

    /// <summary>The share of what a transfer takes that is lost on the way.</summary>
    public double LossPercent { get; init; }

    /// <summary>A life projectile's share of its caster's health and what the projectile carries of it (ACE's DrainPercentage and DamageRatio), 0 for a spell that is none.</summary>
    public double DrainPercentage { get; init; }

    public double DamageRatio { get; init; }

    /// <summary>A transfer's share of what it takes that its source loses, and the vital it gives to (ACE's PropertyAttribute2nd: 2 health), 0 or less for none.</summary>
    public double SourceLoss { get; init; }

    public int Destination { get; init; }

    /// <summary>True for an enchantment that adds <see cref="StatModValue"/> to <paramref name="key"/> of the kind <paramref name="kind"/> (<see cref="Attribute"/>, <see cref="Vital"/>, <see cref="Int"/>, <see cref="Float"/>, <see cref="Skill"/>).</summary>
    public bool Adds(uint kind, uint key) => (StatModType & kind) != 0 && (StatModType & Additive) != 0 && StatModKey == key;

    /// <summary>True for an enchantment that multiplies float <paramref name="key"/> by <see cref="StatModValue"/>.</summary>
    public bool Multiplies(uint key) => (StatModType & (Float | Multiplicative)) == (Float | Multiplicative) && StatModKey == key;

    /// <summary>The first and last of ACE's PropertyFloat resistances a vulnerability multiplies: ResistSlash 64 to ResistElectric 70 (<see cref="DamageBitOf"/>).</summary>
    public const uint ResistSlash = 64, ResistElectric = 70;

    /// <summary>The DamageType bit of one of ACE's seven resistances, PropertyFloat ResistSlash 64 to ResistElectric 70 (ACE.Entity/Enum/Properties/PropertyFloat.cs: slash, pierce, bludgeon, fire, cold, acid, electric); 0 for any other key.</summary>
    /// <param name="resist">The PropertyFloat key.</param>
    public static uint DamageBitOf(uint resist) => resist switch
    {
        64 => 0x1,
        65 => 0x2,
        66 => 0x4,
        67 => 0x10,
        68 => 0x8,
        69 => 0x20,
        70 => 0x40,
        _ => 0,
    };

    /// <summary>The DamageType bit a vulnerability opens her to, 0 for a spell that is none.</summary>
    public uint VulnerableBit => IsVulnerability ? DamageBitOf(StatModKey) : 0;

    /// <summary>A vulnerability: it multiplies her resistance to one of the seven damage types by more than 1 (<c>EnchantmentManager.GetVulnerabilityResistanceMod</c>).</summary>
    public bool IsVulnerability => (StatModType & (Float | Multiplicative)) == (Float | Multiplicative) && StatModKey is >= ResistSlash and <= ResistElectric && StatModValue > 1;

    /// <summary>An imperil: it takes from the body armour (<c>EnchantmentManager.GetBodyArmorMod</c>).</summary>
    public bool IsImperil => (StatModType & (BodyArmour | Additive)) == (BodyArmour | Additive) && StatModValue < 0;

    /// <summary>A debuff of skill <paramref name="skill"/>: it takes from it.</summary>
    public bool Lowers(uint skill) => (StatModType & (Skill | Additive)) == (Skill | Additive) && StatModKey == skill && StatModValue < 0;
}

/// <summary>A creature's physical attack with one outcome of its arms.</summary>
/// <param name="Chance">The share of its spawns that hold these arms.</param>
/// <param name="Attack">The attack ACE makes with them, or null when it holds nothing and no body part of it attacks.</param>
/// <param name="Facts">What ACE times that attack by: the kind's own facts with these arms in place of the create list's.</param>
public sealed record ArmedAttack(double Chance, CreatureAttack? Attack, CreatureTimingFacts Facts)
{
    /// <summary>True when the spawn holds a weapon: its strikes are the weapon's, of the weapon's damage type. False: a body part's.</summary>
    public bool Armed { get; init; }

    /// <summary>
    /// The weapon ACE's damage reads the hit's modifiers of (<c>DamageEvent.Weapon</c>, DamageEvent.cs:178 @95ef426d): the melee weapon, the launcher of a shot, the thrown weapon itself; null with a body part.
    /// </summary>
    public ArmsWeapon? Weapon { get; init; }
}

/// <summary>
/// The arms a creature kind holds, each outcome with its chance (<c>creature-arms.json</c>, written by <c>tools/fight-sim bestiary</c> from the create lists and the wielded treasure tables; docs/rating.md, section 3).
/// ACE attacks with the launcher or thrown weapon when the creature holds one (<c>Monster_Combat.GetNextAttackType</c>), else with the melee weapon's damage for every swing, else with a body part
/// (<c>Creature.GetBaseDamage</c>, Monster_Melee.cs @95ef426d).
/// </summary>
public static class CreatureArms
{
    /// <summary>The embedded resource's logical name.</summary>
    public const string ResourceName = "Lifestone.Client.Session.Grounds.creature-arms.json";

    private const int MissileLauncher = 3; // ACE WeenieType.MissileLauncher

    /// <summary>ACE's CombatStyle.DualWield: the stance of a creature with a weapon in each hand (<c>Creature_Combat.GetCombatStance</c>).</summary>
    private const int DualWieldStyle = 0x100;

    private static readonly Lazy<ArmsTable> Table = new(Load);

    /// <summary>ACE's property numbers an item's aura changes on its wielder (ACE.Entity/Enum/Properties @95ef426d): PropertyInt Damage 44, WeaponAuraDamage 360 and WeaponAuraSpeed 361; PropertyFloat WeaponOffense 62 and WeaponAuraOffense 168.</summary>
    public const uint DamageInt = 44, AuraDamageInt = 360, AuraSpeedInt = 361, OffenceFloat = 62, AuraOffenceFloat = 168;

    /// <summary>What an item's spell <paramref name="id"/> changes on the creature it is cast on (<c>worn_spells</c>), or null for a spell no item casts on a creature.</summary>
    public static SpellFact? WornSpellOf(int id) => Table.Value.WornSpells.TryGetValue(id, out var fact) ? fact : null;

    /// <summary>What <paramref name="spells"/> add to <paramref name="key"/> of the kind <paramref name="kind"/> (<see cref="SpellFact.Adds"/>): ACE's <c>EnchantmentManager.GetAdditiveMod</c> over the spells that stand.</summary>
    public static double WornAdd(IReadOnlyList<int>? spells, uint kind, uint key)
    {
        var sum = 0.0;
        for (var i = 0; spells is not null && i < spells.Count; i++)
        {
            sum += WornSpellOf(spells[i]) is { } fact && fact.Adds(kind, key) ? fact.StatModValue : 0;
        }

        return sum;
    }

    /// <summary>
    /// What <paramref name="spells"/> leave of a hit of the damage type whose resistance is PropertyFloat <paramref name="resist"/> (64 to 70): the protections' product, never over 1, times the vulnerabilities'
    /// (<c>Creature.GetResistanceMod</c>, Creature_Properties.cs:100-152 @95ef426d, on a creature, whose natural resistance there is 1).
    /// </summary>
    public static double WornResist(IReadOnlyList<int>? spells, uint resist)
    {
        var (protection, vulnerability) = (1.0, 1.0);
        for (var i = 0; spells is not null && i < spells.Count; i++)
        {
            if (WornSpellOf(spells[i]) is { } fact && fact.Multiplies(resist))
            {
                (protection, vulnerability) = fact.StatModValue < 1 ? (protection * fact.StatModValue, vulnerability) : (protection, vulnerability * fact.StatModValue);
            }
        }

        return protection * vulnerability;
    }

    /// <summary>The outcomes of <paramref name="wcid"/>'s build that carry a spell on it; empty for a kind no item casts anything on.</summary>
    public static IReadOnlyList<ArmsOutcome> WornOf(uint wcid) => Table.Value.Worn.TryGetValue(wcid, out var outcomes) ? outcomes : [];

    /// <summary>The mean over the outcomes of <paramref name="wcid"/>'s build, each at its chance, of <paramref name="of"/> of the spells on it; <paramref name="of"/> of none for a kind with no row.</summary>
    public static double WornMean(uint wcid, Func<ArmsOutcome, double> of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (WornOf(wcid) is not { Count: > 0 } outcomes)
        {
            return of(default(ArmsOutcome) with { Spells = [] });
        }

        var (sum, chance) = (0.0, 0.0);
        foreach (var o in outcomes)
        {
            sum += o.Chance * of(o);
            chance += o.Chance;
        }

        return chance > 0 ? sum / chance : of(default(ArmsOutcome) with { Spells = [] });
    }

    /// <summary>What spell <paramref name="id"/> changes, or null for a spell of no creature's book.</summary>
    public static SpellFact? SpellFactOf(uint id) => Table.Value.Spells.TryGetValue(id, out var fact) ? fact : null;

    /// <summary>ACE's ImbuedEffectType bits the rating reads (ACE.Entity/Enum/ImbuedEffectType.cs @95ef426d).</summary>
    public const uint ArmourRending = 0x4, SlashRending = 0x8, PierceRending = 0x10, BludgeonRending = 0x20, AcidRending = 0x40, ColdRending = 0x80, ElectricRending = 0x100, FireRending = 0x200, IgnoreAllArmour = 0x80000000;

    /// <summary>The ratings and the armour cleaving weenie class <paramref name="wcid"/> states of its own; all 0 for a creature that states none.</summary>
    public static CreatureRatings RatingsOf(uint wcid) => Table.Value.Ratings.TryGetValue(wcid, out var ratings) ? ratings : default;

    /// <summary>How many creature weenies hold anything in some outcome.</summary>
    public static int Count => Table.Value.Arms.Count;

    /// <summary>The outcomes of <paramref name="wcid"/>'s arms, the likeliest first; empty for a kind that never holds anything.</summary>
    public static IReadOnlyList<ArmsOutcome> OutcomesOf(uint wcid) => Table.Value.Worn.TryGetValue(wcid, out var worn) ? worn : Table.Value.Arms.TryGetValue(wcid, out var outcomes) ? outcomes : [];

    /// <summary>The weapon or ammunition of weenie class <paramref name="wcid"/>, or null when no outcome holds it.</summary>
    public static ArmsWeapon? WeaponOf(uint wcid) => Table.Value.Weapons.TryGetValue(wcid, out var weapon) ? weapon : null;

    /// <summary>
    /// The attacking body part of <paramref name="wcid"/> that states no damage type, the one that hits hardest: its DVal and DVar; null when every attacking part of it states one. ACE resolves such a hit as
    /// DamageType.Undef, which none of her pieces and none of her protections answers (<see cref="Rating.Incoming"/>).
    /// </summary>
    public static (int DVal, double DVar)? UntypedPartOf(uint wcid) => Table.Value.Untyped.TryGetValue(wcid, out var part) ? part : null;

    /// <summary>The attacks of <paramref name="row"/>, one an outcome of its arms; empty for a kind with no arms row or no timing facts (its attack is the kind's own).</summary>
    public static IReadOnlyList<ArmedAttack> AttacksOf(CreatureCapabilities row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Timing is not { } facts || OutcomesOf(row.Wcid) is not { Count: > 0 } outcomes)
        {
            return [];
        }

        var attacks = new ArmedAttack[outcomes.Count];
        for (var i = 0; i < outcomes.Count; i++)
        {
            attacks[i] = Armed(row, facts, outcomes[i]);
        }

        return attacks;
    }

    /// <summary>Parses the table's JSON (<c>weapons</c> and <c>arms</c> rows).</summary>
    internal static ArmsTable Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var columns = doc.RootElement.GetProperty("weapon_columns").EnumerateArray().Select(c => c.GetString()).ToArray();
        string[] expected =
        [
            "wcid", "kind", "damage", "damage_mod", "variance", "dtype", "crit_multiplier", "crit_frequency", "combat_style", "attack_type", "ignore_magic_resist", "ignore_magic_armor",
            "imbued", "ignore_armor", "resistance_modifier", "resistance_modifier_type", "spell_level", "resist_magic", "offence", "ignore_shield",
        ];
        if (!columns.SequenceEqual(expected))
        {
            throw new InvalidDataException($"creature-arms.json: the weapon columns are [{string.Join(", ", columns)}], not [{string.Join(", ", expected)}]");
        }

        var weapons = new Dictionary<uint, ArmsWeapon>();
        foreach (var r in doc.RootElement.GetProperty("weapons").EnumerateArray())
        {
            var wcid = r[0].GetUInt32();
            weapons[wcid] = new ArmsWeapon(wcid, r[1].GetInt32(), r[2].GetInt32(), r[3].GetDouble(), r[4].GetDouble(), r[5].GetInt32(), r[6].GetDouble(), r[7].GetDouble(), r[8].GetInt32(), r[9].GetInt32())
            {
                IgnoresMagicResist = r[10].GetInt32() != 0,
                IgnoresMagicArmour = r[11].GetInt32() != 0,
                Imbued = r[12].GetUInt32(),
                CleavesArmour = r[13].GetDouble() >= 0,
                ResistanceModifier = r[14].GetDouble(),
                ResistanceModifierType = (uint)Math.Max(0, r[15].GetInt32()),
                SpellLevel = r[16].GetInt32(),
                Enchantable = r[17].GetInt32() < 9999,
                Offence = r[18].GetDouble(),
                IgnoresShield = r[19].GetDouble(),
            };
        }

        var arms = new Dictionary<uint, ArmsOutcome[]>();
        foreach (var r in doc.RootElement.GetProperty("arms").EnumerateArray())
        {
            arms[r[0].GetUInt32()] = [.. r[1].EnumerateArray().Select(o => new ArmsOutcome(o[0].GetDouble(), o[1].GetUInt32(), o[2].GetUInt32(), o[3].GetUInt32(), o[4].GetUInt32(), o[5].GetUInt32()))];
        }

        var untyped = new Dictionary<uint, (int, double)>();
        foreach (var r in doc.RootElement.GetProperty("untyped_parts").EnumerateArray())
        {
            untyped[r[0].GetUInt32()] = (r[1].GetInt32(), r[2].GetDouble());
        }

        var ratings = new Dictionary<uint, CreatureRatings>();
        foreach (var r in doc.RootElement.GetProperty("ratings").EnumerateArray())
        {
            ratings[r[0].GetUInt32()] = new CreatureRatings(r[1].GetInt32(), r[2].GetInt32(), r[3].GetInt32(), r[4].GetDouble() >= 0, r[5].GetInt32(), r[6].GetDouble());
        }

        var spells = new Dictionary<uint, SpellFact>();
        foreach (var r in doc.RootElement.GetProperty("spell_facts").EnumerateArray())
        {
            spells[r[0].GetUInt32()] = new SpellFact((uint)Math.Max(0, r[1].GetInt64()), (uint)Math.Max(0, r[2].GetInt64()), r[3].GetDouble(), r[4].GetDouble(), r[5].GetInt32())
            {
                Self = r[6].GetInt32() != 0,
                School = r[7].GetInt32(),
                Category = r[8].GetInt32(),
                Power = r[9].GetInt32(),
                Mana = r[10].GetInt32(),
                SourceLoss = r[11].GetDouble(),
                Destination = r[12].GetInt32(),
                DrainPercentage = r[13].GetDouble(),
                DamageRatio = r[14].GetDouble(),
                Resistable = r[15].GetInt32() != 0,
                TransferFlags = (uint)Math.Max(0, r[16].GetInt64()),
                LossPercent = r[17].GetDouble(),
            };
        }

        var wornSpells = new Dictionary<int, SpellFact>();
        foreach (var r in doc.RootElement.GetProperty("worn_spells").EnumerateArray())
        {
            wornSpells[r[0].GetInt32()] = new SpellFact((uint)Math.Max(0, r[1].GetInt64()), (uint)Math.Max(0, r[2].GetInt64()), r[3].GetDouble(), 0, 0);
        }

        var worn = new Dictionary<uint, ArmsOutcome[]>();
        foreach (var r in doc.RootElement.GetProperty("worn").EnumerateArray())
        {
            worn[r[0].GetUInt32()] =
            [
                .. r[1].EnumerateArray().Select(o => new ArmsOutcome(o[0].GetDouble(), o[1].GetUInt32(), o[2].GetUInt32(), o[3].GetUInt32(), o[4].GetUInt32(), o[5].GetUInt32())
                {
                    Spells = [.. o[6].EnumerateArray().Select(s => s.GetInt32())],
                    MagicWards = o[7].GetInt32(),
                }),
            ];
        }

        return new ArmsTable(arms.ToFrozenDictionary(), weapons.ToFrozenDictionary(), untyped.ToFrozenDictionary(), ratings.ToFrozenDictionary(), spells.ToFrozenDictionary(), worn.ToFrozenDictionary(), wornSpells.ToFrozenDictionary());
    }

    /// <summary>
    /// The attack with one outcome, by the creature table's own rules for a wielded weapon (<see cref="CreatureTable"/>): a launcher's shot is its ammunition's damage times the launcher's DamageMod on Coordination;
    /// a thrown or a melee weapon its own Damage times its DamageMod on Strength; with nothing held, the body part that hits hardest.
    /// </summary>
    private static ArmedAttack Armed(CreatureCapabilities kind, CreatureTimingFacts facts, ArmsOutcome arms)
    {
        var row = (kind.Identity.Name, kind.Wcid, kind.Offence.BodyAttack, kind.Offence.BodyDamageTypes);

        // the spells its items cast on this spawn: its attributes as ACE's formulas then read them, and the weapon's damage with its wielder's aura (BaseDamageMod.cs:42-62 @95ef426d)
        int Raised(int value, uint attribute) => (int)Math.Round(value + WornAdd(arms.Spells, SpellFact.Attribute, attribute));
        if (arms.Spells.Count > 0)
        {
            var a = facts.Attributes;
            facts = facts with
            {
                Attributes = new CreatureAttributes(Raised(a.Strength, 1), Raised(a.Endurance, 2), Raised(a.Quickness, 3), Raised(a.Coordination, 4), Raised(a.Focus, 5), Raised(a.Self, 6)),
                Quickness = Raised(facts.Quickness, 3),
                WornSpells = arms.Spells,
            };
        }

        var aura = (int)Math.Round(WornAdd(arms.Spells, SpellFact.Int, DamageInt) + WornAdd(arms.Spells, SpellFact.Int, AuraDamageInt));
        int Bonus(ArmsWeapon weapon) => weapon.Enchantable ? aura : 0;
        var bare = facts with { WeaponCombatStyle = 0, WeaponAttackType = 0, LauncherCombatStyle = 0, MeleeWeapons = 0, Shields = arms.Shield != 0 ? 1 : 0, WieldedTreasure = 0, Thrown = false, Launcher = false, MeleeWeapon = false, AttackWeapon = 0 };
        var c = CultureInfo.InvariantCulture;
        if (arms.Missile != 0 && WeaponOf(arms.Missile) is { } missile)
        {
            var launcher = missile.Kind == MissileLauncher;
            var shot = launcher && arms.Ammunition != 0 ? WeaponOf(arms.Ammunition) : null;
            var hitter = new LadderHitter(row.Name, row.Wcid, Hit((shot?.Damage ?? missile.Damage) + Bonus(shot ?? missile), missile.DamageMod), Math.Max(0, shot?.Variance ?? missile.Variance), launcher ? facts.Attributes.Coordination : facts.Attributes.Strength)
            {
                AttributeFactor = launcher ? LadderHitter.BowAttributeFactor : LadderHitter.MeleeAttributeFactor,
                CriticalMultiplier = Or(missile.CriticalMultiplier, LadderHitter.DefaultCriticalMultiplier),
                CriticalChance = Or(missile.CriticalFrequency, LadderHitter.DefaultCriticalChance),
            };
            var timed = launcher
                ? bare with { Launcher = true, LauncherCombatStyle = Math.Max(0, missile.CombatStyle), AttackWeapon = arms.Missile }
                : bare with { Thrown = true, WeaponCombatStyle = Math.Max(0, missile.CombatStyle), WeaponAttackType = Math.Max(0, missile.AttackType), AttackWeapon = arms.Missile };
            var what = launcher ? string.Create(c, $"its launcher {arms.Missile} with ammunition {arms.Ammunition}") : string.Create(c, $"its thrown weapon {arms.Missile}");
            return new ArmedAttack(arms.Chance, new CreatureAttack(what, hitter, (uint)Math.Max(0, shot?.DamageType ?? missile.DamageType)), timed)
            {
                Armed = true,
                Weapon = missile,
            };
        }

        if (arms.Melee != 0 && WeaponOf(arms.Melee) is { } melee)
        {
            var hitter = new LadderHitter(row.Name, row.Wcid, Hit(melee.Damage + Bonus(melee), melee.DamageMod), Math.Max(0, melee.Variance), facts.Attributes.Strength)
            {
                CriticalMultiplier = Or(melee.CriticalMultiplier, LadderHitter.DefaultCriticalMultiplier),
                CriticalChance = Or(melee.CriticalFrequency, LadderHitter.DefaultCriticalChance),
            };
            var timed = bare with
            {
                MeleeWeapon = true,
                MeleeWeapons = arms.OffHand != 0 ? 2 : 1,
                WeaponCombatStyle = arms.OffHand != 0 ? DualWieldStyle : Math.Max(0, melee.CombatStyle),
                WeaponAttackType = Math.Max(0, melee.AttackType),
                AttackWeapon = arms.Melee,
            };
            return new ArmedAttack(arms.Chance, new CreatureAttack(string.Create(c, $"its melee weapon {arms.Melee}"), hitter, (uint)Math.Max(0, melee.DamageType)), timed)
            {
                Armed = true,
                Weapon = melee,
            };
        }

        // a body part's hit is on the spawn's own Strength (the row's hitter holds the kind's)
        var part = row.BodyAttack is { } body ? body with { DamageType = row.BodyDamageTypes, Hitter = body.Hitter with { Strength = facts.Attributes.Strength } } : null;
        return new ArmedAttack(arms.Chance, arms.Spells.Count > 0 ? part : row.BodyAttack is { } plain ? plain with { DamageType = row.BodyDamageTypes } : null, bare);
    }

    private static int Hit(int damage, double mod) => (int)Math.Round(Math.Max(0, damage) * Or(mod, 1.0));

    private static double Or(double value, double absent) => value < 0 ? absent : value;

    private static ArmsTable Load()
    {
        using var stream = typeof(CreatureArms).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"the embedded {ResourceName} is missing from the client assembly");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }
}

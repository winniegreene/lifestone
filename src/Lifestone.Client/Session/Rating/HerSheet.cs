using System.Collections.Immutable;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Rating;

/// <summary>One war spell of a single projectile she can cast (a bolt, a streak, an arc or a named spell of their shapes), with everything about it that does not depend on the target.</summary>
/// <param name="Element">The element's index (<see cref="RatingElements"/>).</param>
/// <param name="Level">The level on its line, 1 to 8 (<see cref="HerSheet.LevelOf"/>).</param>
/// <param name="SpellId">The spell.</param>
/// <param name="Name">Its name in the SpellTable.</param>
/// <param name="MinDamage">ACE's <c>Spell.MinDamage</c> (<see cref="WarProjectileRow.MinDamage"/>).</param>
/// <param name="MaxDamage">ACE's <c>Spell.MaxDamage</c> (<see cref="WarProjectileRow.MaxDamage"/>).</param>
/// <param name="Power">The spell's power (the dat).</param>
/// <param name="CastChance">The chance the cast does not fizzle (<see cref="GearCasts.Chance"/>).</param>
/// <param name="Mana">The mean mana a cast costs after her Mana Conversion (<see cref="ManaConversionModel.ExpectedCost"/>).</param>
/// <param name="CastSeconds">The server's seconds for one cast.</param>
public readonly record struct BoltLine(int Element, int Level, uint SpellId, string Name, int MinDamage, int MaxDamage, uint Power, double CastChance, double Mana, double CastSeconds)
{
    /// <summary>The spell's base mana, the most a cast costs: the vitals policy's budget reads it (<see cref="VitalsPolicyFacts.BoltBaseMana"/>). 0 on a line built without the SpellTable.</summary>
    public uint BaseMana { get; init; }
}

/// <summary>One vulnerability she can cast.</summary>
/// <param name="Element">The element's index.</param>
/// <param name="Level">Its level.</param>
/// <param name="SpellId">The spell.</param>
/// <param name="Name">Its name.</param>
/// <param name="Magnitude">The enchantment's multiplier on the target's resistance (<see cref="DebuffSpell.Magnitude"/>).</param>
/// <param name="Power">The spell's power.</param>
/// <param name="CastChance">The chance the cast does not fizzle on her Life Magic.</param>
/// <param name="Mana">The mean mana a cast costs.</param>
/// <param name="CastSeconds">The server's seconds for one cast.</param>
public readonly record struct VulnerabilityLine(int Element, int Level, uint SpellId, string Name, double Magnitude, uint Power, double CastChance, double Mana, double CastSeconds);

/// <summary>Her Heal Self.</summary>
/// <param name="Name">The spell's name.</param>
/// <param name="Level">Its level, 1 to 7.</param>
/// <param name="Heal">The mean health one cast gives (<see cref="MeasuredHeals.SelfSeed"/>).</param>
/// <param name="CastChance">The chance the cast does not fizzle.</param>
/// <param name="Mana">The mean mana a cast costs.</param>
/// <param name="CastSeconds">The server's seconds for one cast.</param>
public readonly record struct HealLine(string Name, int Level, double Heal, double CastChance, double Mana, double CastSeconds)
{
    /// <summary>The health a second it sustains (<see cref="HealPick.Sustained(in HealCandidate)"/>).</summary>
    public double PerSecond => Heal > 0 ? HealPick.Sustained(new HealCandidate(Name, 0, Heal, 0, CastChance, Mana, CastSeconds)) : 0;

    /// <summary>The mana a point of health costs, the fizzles paid for.</summary>
    public double ManaPerHealth => Heal > 0 && CastChance > 0 ? Mana / (Heal * CastChance) : double.PositiveInfinity;
}

/// <summary>The tables a sheet is built with: the dats' SpellTable and the server's seconds for a cast. None of them is a game number typed here.</summary>
/// <param name="Spell">The SpellTable's spell of an id, or null.</param>
/// <param name="CastSeconds">
/// The server's seconds for one cast of a spell id (<see cref="ServerCastSeconds"/>), or null when the dats are not at hand; a spell with none takes <see cref="HerTables.BoltSeconds"/> and the sheet says so
/// (<see cref="HerSheet.CastSecondsTodo"/>).
/// </param>
public sealed record HerTables(Func<uint, SpellInfo?> Spell, Func<uint, double?>? CastSeconds = null)
{
    internal string? Account { get; init; }
    /// <summary>Level thresholds for estimating the frequency of ACE's vital refills.</summary>
    public Lifestone.Data.CharacterCreation.XpTableData? Experience { get; init; }

    /// <summary>The swings of a player's body and the skill table, for one who swings (<see cref="SheetSwing"/>); null without the dats.</summary>
    internal Fighter.SwingMotions? Motions { get; init; }

    internal Lifestone.Data.CharacterCreation.SkillTableData? Skills { get; init; }

    /// <summary>
    /// A bolt's seconds where the server's are not read: the cast cycle meter's seed (<see cref="CastCycleMeter.BoltSeed"/>), the answer offline; <see cref="WithBoltCycle"/> gives a session's measured cycle.
    /// </summary>
    public double BoltSeconds { get; init; } = CastCycleMeter.BoltSeed;

    /// <summary>These tables with <see cref="BoltSeconds"/> read from the session's cast cycle meter for her War Magic (<see cref="CastCycleMeter.BoltSecondsOf"/>: measured once measured, else its seed).</summary>
    /// <param name="state">The session's read model.</param>
    public HerTables WithBoltCycle(GameState state) =>
        this with { BoltSeconds = CastCycleMeter.BoltSecondsOf(state ?? throw new ArgumentNullException(nameof(state)), id => Spell(id) is { School: DatReaderWriter.Enums.MagicSchool.WarMagic }, out _) };

    /// <summary>The vulnerabilities' rows by level. Levels I to V are resolved from the SpellTable (<see cref="DebuffRows.FromSpellTable"/>); with no table at hand only VI and VII are held.</summary>
    public DebuffRows Debuffs { get; init; } = DebuffRows.Standard;

    /// <summary>
    /// The chance her fight casts at, and so the bar of her opener, her dance, her refill and her heal: the level up job's, her settings file's plan chance (<c>AutopilotScenario.FightCastChance</c>). A caller whose fight casts at another chance (a command line's
    /// <c>--buff-cast-chance</c>) gives it.
    /// </summary>
    public double FightCastChance { get; init; } = Autopilot.AutopilotSettings.DefaultPlanCastChance;

    /// <summary>
    /// The server's seconds for one cast: the windup gestures and the cast gesture at ACE's cast speed (<c>SpellFormula.GetCastTime</c>, SpellFormula.cs:319-338 @95ef426d; <see cref="CastGesturePlanner.Plan"/>), then the
    /// recoil, after which she is free again. ACE frees a player who is not a PK type after a fixed 1.0 s (<c>Player.FinishCast</c>, Player_Magic.cs:982 @95ef426d: <c>FastTick</c> is <c>IsPKType</c>,
    /// Player_Tick.cs:154), not at the motion table's return to Ready (0.567 s from MagicClap): <see cref="CastGesturePlanner.RecoilSeconds"/>.
    /// </summary>
    public static double ServerCastSeconds(SpellInfo spell, SpellComponentTableData components, MotionTableData table, IAnimationSource animations, string accountName) =>
        CastGesturePlanner.Plan(spell, components, table, animations, accountName).EffectTime + CastGesturePlanner.RecoilSeconds;

    /// <summary>The tables from the dats, the casts timed for <paramref name="accountName"/> (her formulas' tapers are hashed from it: <c>SpellFormula.GetPlayerFormula</c>).</summary>
    public static HerTables FromDats(Lifestone.Data.Dat.DatSet dats, string accountName)
    {
        ArgumentNullException.ThrowIfNull(dats);
        var spells = SpellTableData.Load(dats).Spells;
        var components = SpellComponentTableData.Load(dats);
        var animations = new DatAnimationSource(dats);
        var table = animations.GetMotionTable(StandIn.StandInVisit.HumanMotionTable);
        var kept = new System.Collections.Concurrent.ConcurrentDictionary<uint, double>();
        return new HerTables(
            id => spells.TryGetValue(id, out var info) ? info : null,
            table is null ? null : id => spells.TryGetValue(id, out var info) ? kept.GetOrAdd(id, _ => ServerCastSeconds(info, components, table, animations, accountName)) : null)
        {
            Debuffs = DebuffRows.FromSpellTable(spells, out _),
            Account = accountName,
            Experience = Lifestone.Data.CharacterCreation.XpTableData.Load(dats),
            Motions = Fighter.SwingMotions.For(dats),
            Skills = Lifestone.Data.CharacterCreation.SkillTableData.Load(dats),
        };
    }
}

/// <summary>
/// Her numbers as the rating reads them, built once from the live state (<see cref="HerSheetLive"/>) or from a saved sheet (<see cref="HerSheetFile"/>) and then only read: rating a creature against it allocates nothing.
/// Every number comes from her state, the dats or a client table that names its source; what is not read is named in <see cref="Todos"/>. docs/rating.md, "Her sheet".
/// </summary>
public sealed record HerSheet
{
    /// <summary>The cast seconds are the client's derived estimate, not the server's (no dats at hand for <see cref="HerTables.CastSeconds"/>).</summary>
    public const string CastSecondsTodo = "TODO(rating-cast-seconds): no server cast seconds read; a bolt's seconds (HerTables.BoltSeconds: the cast cycle meter's) stand in";

    /// <summary>Where her health drains are not read.</summary>
    public const string DrainHealsTodo = "TODO(rating-drain-heals): her health drains are played only in the fight with her heals (HealedFight): the heals her mana pays and a fight one hit can end do not read them";

    /// <summary>The seconds her client's loop adds to a cast are not in the sheet.</summary>
    public const string LoopSecondsTodo = "TODO(rating-loop-seconds): the client loop's seconds a cast are 0 until the calibration measures them";

    /// <summary>She holds no Stamina to Mana Self she can cast, so her rest is her regeneration: what she drinks is not counted.</summary>
    public const string ManaDrinksTodo = "TODO(rating-mana-drinks): she holds no Stamina to Mana Self she can cast; her mana back at rest is her regeneration alone, and her mana drinks are not counted";

    /// <summary>ACE's natural resistance on her resistance to a damage type, when the registry holds both a protection weaker than it and a vulnerability.</summary>
    public const string NaturalResistTodo = "TODO(rating-natural-resist-split): a protection weaker than her natural resistance under a vulnerability is read as their product";

    public required string Name { get; init; }

    public int Level { get; init; }

    public uint WarMagic { get; init; }

    public uint LifeMagic { get; init; }

    public uint CreatureEnchantment { get; init; }

    /// <summary>
    /// Her Mana Conversion as ACE's cost roll reads it: the skill times the modifier of the caster in her hands (<c>Creature_Magic.CalculateManaUsage</c>, Creature_Magic.cs:48 @95ef426d, with
    /// <c>GetWeaponManaConversionModifier</c>, WorldObject_Weapon.cs:235-263), rounded as ACE rounds it.
    /// </summary>
    public uint ManaConversion { get; init; }

    /// <summary>Her three defences, buffs in (<see cref="DefenceRead.Of(PlayerQualities)"/>).</summary>
    public DefenceRead Defence { get; init; }

    /// <summary>
    /// What ACE multiplies her Melee Defense by for the weapon in her hands: its WeaponDefense plus the enchantments on it and her aura (<c>WorldObject_Weapon.GetWeaponMeleeDefenseModifier</c>, WorldObject_Weapon.cs:86-108
    /// @95ef426d; <c>Creature.GetEffectiveDefenseSkill</c>, Creature_Combat.cs:481). 1 with nothing held or unread.
    /// </summary>
    public double MeleeDefenceMod { get; init; } = 1.0;

    public uint HealthMax { get; init; }

    public uint StaminaMax { get; init; }

    public uint ManaMax { get; init; }

    public uint StrengthBase { get; init; }

    public uint EnduranceBase { get; init; }

    /// <summary>Her regeneration a second in a fight (<see cref="VitalsPolicy.Regen"/> at <see cref="VitalsPolicy.CombatStance"/>).</summary>
    public double HealthRegen { get; init; }

    public double StaminaRegen { get; init; }

    public double ManaRegen { get; init; }

    /// <summary>
    /// Every War Magic spell of one projectile her book holds that she can cast at all (<see cref="WarProjectileRows"/>: the bolts, the streaks, the arcs), by element, then by projectile speed (a shape), then by level. They
    /// are the spells the simulator's kill chooses from (<c>Strikes.BoltsOf</c>); a blast, a volley or a ring is in neither.
    /// </summary>
    public ImmutableArray<BoltLine> Bolts { get; init; } = [];

    /// <summary>
    /// The highest known tier per element under the cap at <see cref="HerTables.FightCastChance"/> for comparing damage lines.
    /// The hunt picker can prefer a lower tier or skip the opener.
    /// </summary>
    public ImmutableArray<VulnerabilityLine> Vulnerabilities { get; init; } = [];

    // Combat analysis retains its highest-level lines. Hunting must price every usable level.
    internal ImmutableArray<VulnerabilityLine> HuntLevels { get; init; }
    internal uint? PickerConversion { get; init; }
    internal ImmutableDictionary<uint, double> CastCycles { get; init; } = ImmutableDictionary<uint, double>.Empty;

    /// <summary>The Stamina to Mana Self levels she holds and can cast, lowest first, each with the server's seconds (<see cref="RestMana"/>).</summary>
    public ImmutableArray<FillLevel> Presses { get; init; } = [];

    /// <summary>
    /// Her Drain Health Other levels, lowest first: every level of <see cref="DrainPicker.Ids"/> in her book, with ACE's transfer row, her cast chance and the server's seconds. The source's resist and
    /// drain resistance are the fight's to fill (<see cref="HealedFight"/>).
    /// </summary>
    public ImmutableArray<FillLevel> HealthDrains { get; init; } = [];

    /// <summary>The Revitalize Self levels she holds and can cast, lowest first, each with the server's seconds.</summary>
    public ImmutableArray<BoostLevel> Revitalizes { get; init; } = [];

    /// <summary>ACE's <c>elementalDamageMod</c> of the caster in her hands by element (<c>GetCasterElementalDamageModifier</c>, WorldObject_Weapon.cs:382-401), 1 where it has none.</summary>
    public ImmutableArray<double> Elemental { get; init; } = Ones;

    /// <summary>The caster's resistance cleaving by element (<see cref="WarFactor.Cleave"/>; ACE's <c>weaponResistanceMod</c>, WorldObject_Weapon.cs:461-486), 1 where it does not cleave.</summary>
    public ImmutableArray<double> Cleave { get; init; } = Ones;

    /// <summary>
    /// ACE's damage rating factor on her war spells: the mastery bonus (<see cref="GearScore.MasteryBonus"/>, SpellProjectile.cs:735-739 <c>heritageMod</c>) with a caster she has mastered in her hands, else 1. Her damage rating itself is
    /// not read (<c>TODO(rating-damage-rating)</c>: 0 for a character with no augmentation or luminance aura).
    /// </summary>
    public double DamageRating { get; init; } = 1.0;

    /// <summary>ACE's chance of a magic critical (<see cref="VitalsPolicy.CritChance"/>; the caster's own CriticalFrequency is not read: <c>TODO(rating-caster-crit)</c>).</summary>
    public double CritChance { get; init; } = VitalsPolicy.CritChance;

    /// <summary>What her armour leaves of a hit, by damage type and part of the body (<see cref="ArmorReport.PartArmour"/>): <see cref="ArmourOn(int, int)"/>.</summary>
    public ImmutableArray<double> Armour { get; init; } = [];

    /// <summary>
    /// Her armour as ACE's armour level on a part of her body, in four tables of damage type by body part (<see cref="ArmourOn(int, int, bool, bool, double, double)"/>): as she stands; with no Impenetrability and no bane
    /// on her pieces, for an attack that passes her armour's magic; with no body armour of her life magic (Armor Self, an Imperil), for one that passes her life magic; with neither. Empty when not read.
    /// </summary>
    public ImmutableArray<double> ArmourLevels { get; init; } = [];

    /// <summary>The body armour her life magic adds to every part of her (<see cref="FightLines.BodyArmour"/>: Armor Self's, less an Imperil's); 0 when not read.</summary>
    public double BodyArmour { get; init; }

    /// <summary>
    /// What her armour leaves of a hit of no damage type (ACE's DamageType.Undef: a body part or a weapon that states none). None of her pieces answers it: a piece's armour is its level times its protection
    /// against the type, and ACE reads 0 for a type it does not name (<c>Creature.GetResistance</c>, Monster_Melee.cs:535-560 @95ef426d). Her body armour alone stands, unless the attack passes her life magic.
    /// </summary>
    public double UntypedArmour(bool passLife, double bodyAdd = 0, double keep = 1.0) => ArmorReport.FactorOf(passLife ? 0 : BodyArmour + bodyAdd > 0 ? (BodyArmour + bodyAdd) * keep : BodyArmour + bodyAdd);

    /// <summary>ACE's resistance factor on her by damage type: her protections and vulnerabilities (<see cref="FightLines.ResistanceMod"/>) under her natural resistance (<see cref="NaturalResistance"/>).</summary>
    public ImmutableArray<double> Resistance { get; init; } = Ones;

    public HealLine Heal { get; init; }

    /// <summary>What a role that swings has in place of her spells; null for one who casts.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] // the file text and the memo key of a caster's sheet hold no word of it
    public SheetSwing? Swing { get; init; }

    /// <summary>This sheet with what <paramref name="tables"/> hold of the dats: a sheet read from its file has none of them (<see cref="HerSheetJson"/>).</summary>
    internal HerSheet Over(HerTables tables) => Swing is { } swing ? this with { Swing = swing.Over(tables, HealthMax, StaminaMax) } : this;

    /// <summary>Her run speed in metres a second (<see cref="CreaturePace.Her"/>), or null when her Run is not read.</summary>
    public double? RunSpeed { get; init; }

    /// <summary>The seconds her client's loop adds to every cast, over the server's (<see cref="LoopSecondsTodo"/>).</summary>
    public double LoopSeconds { get; init; }

    /// <summary>Her experience modifier (ACE <c>GetXPAndLuminanceModifier</c> times the server's <c>xp_modifier</c>; a saved sheet records it), 1 when not read.</summary>
    public double XpModifier { get; init; } = 1.0;

    /// <summary>
    /// The mana a second her own buffs cost her to keep up (docs/rating.md, "Her upkeep"): each enchantment she cast herself, on her or on a piece she wears, at its mean cost after her Mana Conversion
    /// over its duration. The fight recasts a line as it comes due, so a session owes this every second.
    /// </summary>
    public double UpkeepManaPerSecond { get; init; }

    /// <summary>Her mana a second from her regeneration, her upkeep paid: under 0 when her buffs cost more than she regenerates.</summary>
    public double ManaNetRegen => ManaRegen - UpkeepManaPerSecond;

    /// <summary>What the sheet could not read, each a named TODO.</summary>
    public ImmutableArray<string> Todos { get; init; } = [];

    private static readonly ImmutableArray<double> Ones = [1, 1, 1, 1, 1, 1, 1];

    // kept with the sheet it reads: a copy made by `with` carries the field, and must not answer with the first sheet's resistances
    private (HerSheet Of, Func<uint, double> Read)? _spellResistance;

    private (HerSheet Of, RestMana Mana)? _rest;

    /// <summary>Her mana back at rest: her regeneration and her stamina-to-mana presses (<see cref="RestMana.Of"/>). Worked out once a sheet.</summary>
    public RestMana Rest
    {
        get
        {
            if (_rest is not { } kept || !ReferenceEquals(kept.Of, this))
            {
                _rest = kept = (this, RestMana.Of(this));
            }

            return kept.Mana;
        }
    }

    /// <summary>Her mana back a second at rest (<see cref="Rest"/>), her upkeep paid (<see cref="UpkeepManaPerSecond"/>); never under 0.</summary>
    public double RestManaPerSecond => Math.Max(0, Rest.PerSecond - UpkeepManaPerSecond);

    /// <summary>Her resistance to a creature spell's DamageType bits, as <see cref="AttackTiming.SpellPerSecond(Func{uint, double}?, double?, Func{uint, double}?)"/> asks it. One delegate a sheet.</summary>
    public Func<uint, double> SpellResistance
    {
        get
        {
            if (_spellResistance is not { } kept || !ReferenceEquals(kept.Of, this))
            {
                _spellResistance = kept = (this, bits => RatingElements.IndexOfBits(bits) is var i and >= 0 ? Resistance[i] : 1.0);
            }

            return kept.Read;
        }
    }

    /// <summary>Her Melee Defense as ACE's evade roll reads it: the skill times the weapon's modifier.</summary>
    public double? EffectiveMeleeDefence => Defence.Melee is { } melee ? melee * MeleeDefenceMod + MeleeDefenceImbues : null;

    /// <summary>ACE Creature.GetEffectiveDefenseSkill adds one per melee imbue after weapon modifiers.</summary>
    public int MeleeDefenceImbues { get; init; }

    /// <summary>What her armour leaves of a hit of damage type <paramref name="element"/> on part <paramref name="part"/> of <see cref="ArmorReport.HitShares"/>; 1 when her armour is not read.</summary>
    public double ArmourOn(int element, int part)
    {
        var at = (element * ArmorReport.HitShares.Count) + part;
        return at < Armour.Length ? Armour[at] : 1.0;
    }

    /// <summary>
    /// What her armour leaves of a hit of damage type <paramref name="element"/> on part <paramref name="part"/> from an attack that passes her armour's magic (<paramref name="passArmour"/>: ACE's
    /// IgnoreMagicArmor takes the Impenetrability and the banes off her pieces, Monster_Melee.cs:501-516 @95ef426d) or her life magic (<paramref name="passLife"/>: IgnoreMagicResist takes her body armour off,
    /// Monster_Melee.cs:428-439), with <paramref name="bodyAdd"/> added to her body armour (an Imperil a creature lays on her: negative). With no <see cref="ArmourLevels"/> read, an attack that passes her
    /// armour's magic meets no armour and another meets <see cref="ArmourOn(int, int)"/>: the safe side. <paramref name="keep"/> is the share of her armour level a rending or cleaving weapon leaves
    /// (ACE multiplies a positive level by it, Monster_Melee.cs:448-450); it is not applied when the levels are not read.
    /// </summary>
    public double ArmourOn(int element, int part, bool passArmour, bool passLife, double bodyAdd = 0, double keep = 1.0)
    {
        var parts = ArmorReport.HitShares.Count;
        var at = (((passArmour ? 1 : 0) + (passLife ? 2 : 0)) * RatingElements.Count * parts) + (element * parts) + part;
        if (at >= ArmourLevels.Length)
        {
            return passArmour ? 1.0 : ArmourOn(element, part);
        }

        var level = ArmourLevels[at] + (passLife ? 0 : bodyAdd);
        return ArmorReport.FactorOf(level > 0 ? level * keep : level);
    }

    /// <summary>ACE's CoverageMask bits of the underwear (ACE.Entity/Enum/CoverageMask.cs @95ef426d: upper legs 0x2 to lower arms 0x40); each is its outerwear part's bit seven places down.</summary>
    public const uint UnderwearCoverage = 0x7E;

    /// <summary>
    /// A worn piece's coverage with its underwear parts counted as the outerwear parts they lie under: ACE's armour of a part of her body is every layer over it, underwear too (<c>Creature.GetArmorLayers</c>,
    /// Monster_Melee.cs:409, with <c>BodyParts.GetCoverageMask</c>, BodyPart.cs:115-140). A shirt with Impenetrability on it is armour on her chest.
    /// </summary>
    public static uint LayerCoverage(uint coverage) => coverage | ((coverage & UnderwearCoverage) << 7);

    /// <summary>
    /// ACE's natural resistance of a player (<c>Player.GetNaturalResistance</c>, Player_Combat.cs:935-960 @95ef426d): <c>1 - (Strength + Endurance - 200) / 300 x 0.5</c> on the base attributes, never under 0.5, 1 at 200 or less.
    /// </summary>
    public static double NaturalResistance(uint strengthBase, uint enduranceBase)
    {
        var sum = strengthBase + enduranceBase;
        return sum <= 200 ? 1.0 : Math.Max(0.5, 1.0 - ((sum - 200) / 300.0 * 0.5));
    }

    /// <summary>
    /// ACE's resistance factor on her (<c>Creature.GetResistanceMod</c>, Creature_Properties.cs:100-152): the stronger of her protection and her natural resistance, times her vulnerability. <paramref name="registry"/> is
    /// the product of both (<see cref="FightLines.ResistanceMod"/>), so the split is exact with a protection alone or a vulnerability alone (<see cref="NaturalResistTodo"/> otherwise).
    /// </summary>
    public static double ResistanceOn(double registry, double natural) => registry > 1.0 ? natural * registry : Math.Min(registry, natural);

    /// <summary>ACE's level of a spell: the level of its formula's first component, a scarab (<c>SpellFormula.Level</c> and <c>ScarabLevel</c>, SpellFormula.cs:40-52, 177-190 @95ef426d); 0 when it is none.</summary>
    public static int LevelOf(SpellInfo spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        return spell.Components.FirstOrDefault() switch
        {
            1 => 1, // Lead
            2 => 2, // Iron
            3 => 3, // Copper
            4 => 4, // Silver
            5 => 5, // Gold
            6 or 110 => 6, // Pyreal, Diamond
            112 or 192 => 7, // Platinum, Dark
            193 => 8, // Mana
            _ => 0,
        };
    }

    /// <summary>The sheet from what a reader read of her; the derivations both readers share.</summary>
    internal static HerSheet Build(in HerRead r, HerTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        var todos = ImmutableArray.CreateBuilder<string>();
        todos.AddRange(r.Todos.IsDefault ? [] : r.Todos);
        if (r.Swing is null)
        {
            todos.Add(DrainHealsTodo);
        }
        else if (!r.Swing.Shield.IsDefaultOrEmpty)
        {
            todos.Add(SheetSwing.BehindTodo);
        }

        todos.Add(LoopSecondsTodo);
        var timed = true;
        double Seconds(uint spell, double fallback)
        {
            if (tables.CastSeconds?.Invoke(spell) is { } seconds and > 0)
            {
                return seconds;
            }

            timed = false;
            return fallback;
        }

        var manaConversion = (uint)Math.Round(r.ManaConversion * r.ManaConversionMod);
        var bolts = new List<(double Speed, BoltLine Line)>();
        foreach (var row in WarProjectileRows.All)
        {
            if (row.Element < 0 || !r.Knows(row.Id) || tables.Spell(row.Id) is not { School: DatReaderWriter.Enums.MagicSchool.WarMagic } info || GearCasts.Chance(r.WarMagic, info.Power) is not (> 0 and var chance))
            {
                continue;
            }

            bolts.Add((row.SpeedMetresPerSecond, new BoltLine(row.Element, LevelOf(info), row.Id, info.Name, row.MinDamage, row.MaxDamage, info.Power, chance, ManaConversionModel.ExpectedCost(info.BaseMana, info.Power, manaConversion), Seconds(row.Id, tables.BoltSeconds)) { BaseMana = info.BaseMana }));
        }

        bolts.Sort(static (a, b) => (a.Line.Element, a.Speed, a.Line.Level, a.Line.SpellId).CompareTo((b.Line.Element, b.Speed, b.Line.Level, b.Line.SpellId)));

        // Apply the live war cap to the vulnerability book, then keep each usable tier for the hunt picker.
        var vulnerabilities = ImmutableArray.CreateBuilder<VulnerabilityLine>();
        var huntLevels = ImmutableArray.CreateBuilder<VulnerabilityLine>();
        var fightCap = Math.Min(SpellPlan.LevelAt(r.WarMagic, tables.FightCastChance), FightScenario.Levels);
        foreach (var kind in FightDebuffs.ElementVulnerabilities)
        {
            var element = RatingElements.IndexOf(FightDebuffs.ElementOf(kind)!);
            var highest = true;
            for (var level = fightCap; level >= 1 && element >= 0; level--)
            {
                if (tables.Debuffs.Find(kind, level) is { } v && r.Knows(v.Id) && GearCasts.Chance(r.LifeMagic, v.Power) is var chance && chance >= tables.FightCastChance)
                {
                    var line = new VulnerabilityLine(element, v.Level, v.Id, v.Name, v.Magnitude, v.Power, chance,
                        ManaConversionModel.ExpectedCost(v.BaseMana, v.Power, manaConversion), Seconds(v.Id, tables.BoltSeconds));
                    if (highest)
                    {
                        vulnerabilities.Add(line);
                        highest = false;
                    }

                    if (r.LifeComponents is null || (tables.Spell(v.Id) is { } spell && !LevelFloor.ShortOf(r.LifeComponents, spell, out _, tables.Account)))
                    {
                        huntLevels.Add(line);
                    }
                }
            }
        }

        // her rest's casts and her heal: the levels she holds whose cast chance reaches the fight's own bar, as the fight fills its dance and its refill under its cap (FightScenario.FillDanceLevels,
        // FightRefill.Fill) and its heal (FightDrain.Fill's VitalsMeans.Pick), all at the fight's chance. The fight takes the highest level it is offered, so a level under that bar is none of hers
        var presses = ImmutableArray.CreateBuilder<FillLevel>();
        for (var i = 0; i < BuffStatMods.StaminaToMana.Count && i < fightCap; i++)
        {
            var row = BuffStatMods.StaminaToMana[i];
            if (r.Knows(row.Id) && tables.Spell(row.Id) is { } info && GearCasts.Chance(r.LifeMagic, info.Power) is var chance && chance >= tables.FightCastChance)
            {
                presses.Add(new FillLevel(presses.Count, i + 1, info.BaseMana, info.Power, Seconds(row.Id, MeasuredHeals.SelfSecondsSeedOf(i + 1)), row, chance));
            }
        }

        var revitalizes = ImmutableArray.CreateBuilder<BoostLevel>();
        for (var i = 0; i < BuffStatMods.Revitalize.Count && i < fightCap; i++)
        {
            var row = BuffStatMods.Revitalize[i];
            if (r.Knows(row.Id) && tables.Spell(row.Id) is { } info && GearCasts.Chance(r.LifeMagic, info.Power) is var chance && chance >= tables.FightCastChance)
            {
                revitalizes.Add(new BoostLevel(revitalizes.Count, i + 1, info.BaseMana, info.Power, Seconds(row.Id, MeasuredHeals.SelfSecondsSeedOf(i + 1)), row, chance));
            }
        }

        if (presses.Count == 0 && r.Swing is null)
        {
            todos.Add(ManaDrinksTodo);
        }

        // her health drains: every level her book holds, as the fight's drain rule offers them (FightDrain.Fill); the pick weighs each level's chance at the moment of the cast
        var drains = ImmutableArray.CreateBuilder<FillLevel>();
        for (var i = 0; i < DrainPicker.Ids.Count; i++)
        {
            var id = DrainPicker.Ids[i];
            if (r.Knows(id) && tables.Spell(id) is { } info && DrainPicker.RowOf(id) is { } row && GearCasts.Chance(r.LifeMagic, info.Power) is > 0 and var chance)
            {
                drains.Add(new FillLevel(drains.Count, i + 1, info.BaseMana, info.Power, Seconds(id, tables.BoltSeconds), row, chance));
            }
        }

        var heal = default(HealLine);
        for (var i = VitalsMeans.HealSelf.Count - 1; i >= 0 && heal.Heal <= 0; i--)
        {
            var id = VitalsMeans.HealSelf[i];
            if (r.Knows(id) && tables.Spell(id) is { } info && GearCasts.Chance(r.LifeMagic, info.Power) is var chance && chance >= tables.FightCastChance)
            {
                heal = new HealLine(info.Name, i + 1, MeasuredHeals.SelfSeed(i + 1), chance, ManaConversionModel.ExpectedCost(info.BaseMana, info.Power, manaConversion), Seconds(id, MeasuredHeals.SelfSecondsSeedOf(i + 1)));
            }
        }

        if (!timed)
        {
            todos.Add(CastSecondsTodo);
        }

        var natural = NaturalResistance(r.StrengthBase, r.EnduranceBase);
        var resistance = ImmutableArray.CreateBuilder<double>(RatingElements.Count);
        for (var e = 0; e < RatingElements.Count; e++)
        {
            resistance.Add(ResistanceOn(r.RegistryResistance.IsDefault ? 1.0 : r.RegistryResistance[e], natural));
        }

        // her upkeep: every enchantment she keeps up herself, a cast's mean mana over the seconds it lasts
        var upkeep = 0.0;
        foreach (var kept in r.Upkept.IsDefault ? [] : r.Upkept)
        {
            if (kept.DurationSeconds > 0 && tables.Spell(kept.SpellId) is { } info)
            {
                upkeep += ManaConversionModel.ExpectedCost(info.BaseMana, info.Power, manaConversion) / kept.DurationSeconds;
            }
        }

        var caster = r.Caster.IsDefault ? [] : r.Caster;
        return new HerSheet
        {
            Name = r.Name,
            Level = r.Level,
            WarMagic = r.WarMagic,
            LifeMagic = r.LifeMagic,
            CreatureEnchantment = r.CreatureEnchantment,
            ManaConversion = manaConversion,
            PickerConversion = r.ManaConversion,
            HuntLevels = huntLevels.ToImmutable(),
            CastCycles = r.CastCycles ?? ImmutableDictionary<uint, double>.Empty,
            Defence = r.Defence,
            MeleeDefenceMod = r.MeleeDefenceMod,
            MeleeDefenceImbues = r.MeleeDefenceImbues,
            HealthMax = r.HealthMax,
            StaminaMax = r.StaminaMax,
            ManaMax = r.ManaMax,
            StrengthBase = r.StrengthBase,
            EnduranceBase = r.EnduranceBase,
            HealthRegen = VitalsPolicy.Regen(VitalsPolicy.HealthAtOne, VitalsPolicy.CombatStance, r.RegenHealth, r.StrengthBase, r.EnduranceBase),
            StaminaRegen = VitalsPolicy.Regen(VitalsPolicy.StaminaAtOne, VitalsPolicy.CombatStance, r.RegenStamina),
            ManaRegen = VitalsPolicy.Regen(VitalsPolicy.ManaAtOne, 1.0, r.RegenMana),
            Bolts = [.. bolts.Select(static b => b.Line)],
            Vulnerabilities = vulnerabilities.ToImmutable(),
            Presses = presses.ToImmutable(),
            HealthDrains = drains.ToImmutable(),
            Revitalizes = revitalizes.ToImmutable(),
            // the elemental term alone, by WarFactor's own arithmetic with the cleaving and the mastery taken out
            Elemental = caster.Length == RatingElements.Count ? [.. caster.Select(f => (f with { Cleaves = false, Cleave = 1.0, Tough = false }).Value)] : Ones,
            Cleave = caster.Length == RatingElements.Count ? [.. caster.Select(f => f.Cleave)] : Ones,
            DamageRating = r.CasterMastered ? GearScore.MasteryBonus : 1.0,
            Armour = r.Armour.IsDefault ? [] : r.Armour,
            ArmourLevels = r.ArmourLevels.IsDefault ? [] : r.ArmourLevels,
            BodyArmour = r.BodyArmour,
            Resistance = resistance.MoveToImmutable(),
            Heal = heal,
            Swing = r.Swing?.Over(tables, r.HealthMax, r.StaminaMax),
            RunSpeed = r.RunSkill is { } run ? CreaturePace.RunRate((int)run) * Lifestone.Data.Motion.MotionInterpreter.RunAnimSpeed : null,
            XpModifier = r.XpModifier,
            UpkeepManaPerSecond = upkeep,
            Todos = todos.ToImmutable(),
        };
    }
}

/// <summary>What a reader reads of her before <see cref="HerSheet.Build"/> derives the rest.</summary>
internal readonly record struct HerRead(string Name, int Level)
{
    public IReadOnlyDictionary<uint, int>? LifeComponents { get; init; }
    public ImmutableDictionary<uint, double>? CastCycles { get; init; }
    public uint WarMagic { get; init; }

    public uint LifeMagic { get; init; }

    public uint CreatureEnchantment { get; init; }

    /// <summary>Her Mana Conversion skill, before the caster's modifier.</summary>
    public uint ManaConversion { get; init; }

    /// <summary>ACE's <c>GetWeaponManaConversionModifier</c>: 1 plus the caster's own ManaConversionMod times the enchantments' multipliers on it and her aura's; 1 with no caster.</summary>
    public double ManaConversionMod { get; init; } = 1.0;

    public DefenceRead Defence { get; init; }

    public double MeleeDefenceMod { get; init; } = 1.0;

    public int MeleeDefenceImbues { get; init; }

    public uint HealthMax { get; init; }

    public uint StaminaMax { get; init; }

    public uint ManaMax { get; init; }

    public uint StrengthBase { get; init; }

    public uint EnduranceBase { get; init; }

    /// <summary>Her regeneration enchantments' multipliers (<see cref="VitalsPolicy.RegenMultipliers"/>).</summary>
    public double RegenHealth { get; init; } = 1.0;

    public double RegenStamina { get; init; } = 1.0;

    public double RegenMana { get; init; } = 1.0;

    /// <summary>Her current Run skill, or null when not read.</summary>
    public uint? RunSkill { get; init; }

    public Func<uint, bool> Knows { get; init; } = static _ => false;

    /// <summary>The caster in her hands on each element (<see cref="WarFactor"/>), or default with none.</summary>
    public ImmutableArray<WarFactor> Caster { get; init; }

    /// <summary>True with a caster in her hands that is not tough to master.</summary>
    public bool CasterMastered { get; init; }

    /// <summary>By damage type and body part, as <see cref="HerSheet.Armour"/>.</summary>
    public ImmutableArray<double> Armour { get; init; }

    /// <summary>As <see cref="HerSheet.ArmourLevels"/>.</summary>
    public ImmutableArray<double> ArmourLevels { get; init; }

    /// <summary>As <see cref="HerSheet.BodyArmour"/>.</summary>
    public double BodyArmour { get; init; }

    /// <summary>Her registry's factor on each damage type (<see cref="FightLines.ResistanceMod"/>).</summary>
    public ImmutableArray<double> RegistryResistance { get; init; }

    public double XpModifier { get; init; } = 1.0;

    /// <summary>The enchantments she cast herself that still stand, on her and on the pieces she wears, one a line and object (<see cref="HerSheet.UpkeepManaPerSecond"/>).</summary>
    public ImmutableArray<UpkeptSpell> Upkept { get; init; }

    /// <summary>What one who swings has in place of spells, or null. He casts nothing in the field, so his reader says that he <see cref="Knows"/> none.</summary>
    public SheetSwing? Swing { get; init; }

    public ImmutableArray<string> Todos { get; init; }
}

/// <summary>One enchantment she keeps up herself: its spell, and the seconds a cast of it lasts (the enchantment's own duration as the server set it).</summary>
internal readonly record struct UpkeptSpell(uint SpellId, double DurationSeconds)
{
    /// <summary>
    /// The enchantments of <paramref name="standing"/> that <paramref name="her"/> cast herself and that run out (a duration over 0; an item's own spell has none), the strongest layer of each
    /// category: a weaker layer under it is not recast.
    /// </summary>
    public static IEnumerable<UpkeptSpell> Of(IEnumerable<EnchantmentDesc> standing, uint her)
    {
        ArgumentNullException.ThrowIfNull(standing);
        return standing.Where(e => e.Caster == her && e.Duration > 0)
            .GroupBy(e => e.SpellCategory)
            .Select(g => g.OrderByDescending(e => e.PowerLevel).ThenByDescending(e => e.Duration).First())
            .Select(e => new UpkeptSpell(e.SpellId, e.Duration));
    }
}

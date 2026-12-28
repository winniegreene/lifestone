// The bestiary's tables (BestiaryModel.cs): THE ONE PLACE that lists what each tracked creature table holds. A column is its name, its source table, the property by its name and number in ACE's enum
// (ACEmulator/ACE@95ef426d, Source/ACE.Entity/Enum; BestiaryWorld.VerifyNames checks every pair against the ACE build at each run) and what it prints where the world database has no row. A new column is one line
// here; a new table is a column list and a TableFile. No ACE type; also compiled into Lifestone.Client.Tests.

namespace Lifestone.FightSim;

/// <summary>The tracked creature tables: their columns and their layout.</summary>
internal static class BestiaryTables
{
    /// <summary>Where the tracked tables are, from the checkout's root.</summary>
    public const string TrackedFolder = "src/Lifestone.Client/Session/Grounds";

    /// <summary>creatures.json, <c>creatures</c>: one row a creature weenie (a weenie of a type of <see cref="AceIds.CreatureTypes"/>).</summary>
    public static readonly IReadOnlyList<Column> Creatures =
    [
        // Identity, health and what it resists a spell with.
        Col.Key("wcid"),
        Col.String("name", "Name", 1),
        Col.Int("level", "Level", 25, absent: 0),
        Col.Vital("health_start", "MaxHealth", 1, Field.Start),
        Col.Vital("health_ranks", "MaxHealth", 1, Field.Ranks),
        Col.Attribute("endurance", "Endurance", 2),
        Col.Float("resist_health_drain", "ResistHealthDrain", 125, absent: 1),
        Col.Rule("damage_types", "the OR of the attacking body parts' d_Type (d_Val not 0); 0 when none attacks", Bestiary.DamageTypes),
        Col.Skill("defence_start", "MagicDefense", 15, Field.Start),
        Col.Skill("defence_ranks", "MagicDefense", 15, Field.Ranks),
        Col.Skill("defence_sac", "MagicDefense", 15, Field.Sac),
        Col.Attribute("focus", "Focus", 5),
        Col.Attribute("self", "Self", 6),

        // Its attack, as ACE's monster damage reads it.
        Col.Attribute("strength", "Strength", 1),
        Col.Attribute("coordination", "Coordination", 4),
        Col.Part("part_dval", Field.DVal),
        Col.Part("part_dvar", Field.DVar),
        Col.Part("part_dtype", Field.DType),
        Col.Key("weapon_wcid", Subject.Weapon),
        Col.Type("weapon_kind", Subject.Weapon),
        Col.Int("weapon_damage", "Damage", 44, of: Subject.Weapon),
        Col.Float("weapon_damage_mod", "DamageMod", 63, of: Subject.Weapon),
        Col.Float("weapon_variance", "DamageVariance", 22, of: Subject.Weapon),
        Col.Int("weapon_dtype", "DamageType", 45, of: Subject.Weapon),
        Col.Float("weapon_crit_multiplier", "CriticalMultiplier", 136, of: Subject.Weapon),
        Col.Float("weapon_crit_frequency", "CriticalFrequency", 147, of: Subject.Weapon),
        Col.Key("launcher_wcid", Subject.Launcher),
        Col.Float("launcher_damage_mod", "DamageMod", 63, of: Subject.Launcher),
        Col.Float("launcher_crit_multiplier", "CriticalMultiplier", 136, of: Subject.Launcher),
        Col.Float("launcher_crit_frequency", "CriticalFrequency", 147, of: Subject.Launcher),
        Col.Int("ammo_damage", "Damage", 44, of: Subject.Ammunition),
        Col.Float("ammo_variance", "DamageVariance", 22, of: Subject.Ammunition),
        Col.Int("ammo_dtype", "DamageType", 45, of: Subject.Ammunition),

        // Its attack timing, as ACE's monster AI reads it.
        Col.DataId("motion_table", "MotionTable", 2),
        Col.DataId("combat_table", "CombatTable", 4),
        Col.Float("powerup_time", "PowerupTime", 34),
        Col.Float("magic_delay", "AiUseMagicDelay", 80),
        Col.Attribute("quickness", "Quickness", 3),
        Col.Bool("human_magic", "AiUseHumanMagicAnimations", 7),
        Col.Int("weapon_combat_style", "DefaultCombatStyle", 46, of: Subject.Weapon),
        Col.Int("weapon_attack_type", "AttackType", 47, of: Subject.Weapon),
        Col.Int("launcher_combat_style", "DefaultCombatStyle", 46, of: Subject.Launcher),
        Col.Rule("melee_weapons", "how many wielded rows of its create list are a MeleeWeapon", Bestiary.MeleeWeapons),
        Col.Rule("shields", "how many wielded rows of its create list are a shield (PropertyInt.CombatUse is CombatUse.Shield)", Bestiary.Shields),
        Col.DataId("wielded_treasure", "WieldedTreasureType", 32),
        Col.Rule("spells", "its spell book in id order, [spell, probability] a row", Bestiary.SpellBook),
    ];

    /// <summary>creatures.json, <c>spells</c>: one row a spell of any creature's book, from the spell table.</summary>
    public static readonly IReadOnlyList<Column> Spells =
    [
        Col.Key("id"),
        Col.Spell("name", "Name", string.Empty),
        Col.Spell("element", "EType", -1),
        Col.Spell("base_intensity", "BaseIntensity", -1),
        Col.Spell("variance", "Variance", -1),
        Col.Spell("projectiles", "NumProjectiles", -1),
        Col.Spell("boost", "Boost", 0),
        Col.Spell("boost_variance", "BoostVariance", 0),
        Col.Spell("damage_type", "DamageType", -1),
        Col.Spell("transfer_source", "Source", -1),
        Col.Spell("transfer_cap", "TransferCap", -1),
        Col.Spell("spread_angle", "SpreadAngle", 0),
        Col.Spell("rows", "DimsOriginY", 1),
        Col.Spell("layers", "DimsOriginZ", 1),
        Col.Spell("gap", "PaddingOriginX", 0),
    ];

    /// <summary>creature-resists.json: one row a creature weenie that records any of the seven; 1 is ACE's default (Creature.GetResistanceMod reads <c>ResistX ?? 1.0</c>).</summary>
    public static readonly IReadOnlyList<Column> Resists =
    [
        Col.Key("wcid"),
        Col.Float("slash", "ResistSlash", 64, absent: 1),
        Col.Float("pierce", "ResistPierce", 65, absent: 1),
        Col.Float("bludgeon", "ResistBludgeon", 66, absent: 1),
        Col.Float("fire", "ResistFire", 67, absent: 1),
        Col.Float("cold", "ResistCold", 68, absent: 1),
        Col.Float("acid", "ResistAcid", 69, absent: 1),
        Col.Float("electric", "ResistElectric", 70, absent: 1),
    ];

    /// <summary>creature-skills.json, <c>skills</c>: the skills ACE's two defence rolls read of a creature (its magic schools and its weapon skills, the retired ones included).</summary>
    public static readonly IReadOnlyList<Column> Skills =
    [
        Col.Skill("axe", "Axe", 1, Field.Row),
        Col.Skill("bow", "Bow", 2, Field.Row),
        Col.Skill("crossbow", "Crossbow", 3, Field.Row),
        Col.Skill("dagger", "Dagger", 4, Field.Row),
        Col.Skill("mace", "Mace", 5, Field.Row),
        Col.Skill("sling", "Sling", 8, Field.Row),
        Col.Skill("spear", "Spear", 9, Field.Row),
        Col.Skill("staff", "Staff", 10, Field.Row),
        Col.Skill("sword", "Sword", 11, Field.Row),
        Col.Skill("thrown_weapon", "ThrownWeapon", 12, Field.Row),
        Col.Skill("unarmed_combat", "UnarmedCombat", 13, Field.Row),
        Col.Skill("creature_enchantment", "CreatureEnchantment", 31, Field.Row),
        Col.Skill("item_enchantment", "ItemEnchantment", 32, Field.Row),
        Col.Skill("life_magic", "LifeMagic", 33, Field.Row),
        Col.Skill("war_magic", "WarMagic", 34, Field.Row),
        Col.Skill("two_handed_combat", "TwoHandedCombat", 41, Field.Row),
        Col.Skill("void_magic", "VoidMagic", 43, Field.Row),
        Col.Skill("heavy_weapons", "HeavyWeapons", 44, Field.Row),
        Col.Skill("light_weapons", "LightWeapons", 45, Field.Row),
        Col.Skill("finesse_weapons", "FinesseWeapons", 46, Field.Row),
        Col.Skill("missile_weapons", "MissileWeapons", 47, Field.Row),
    ];

    /// <summary>creature-skills.json, <c>weapons</c>: the WeaponSkill of every weapon and launcher a creature of creatures.json wields, where the weapon records one.</summary>
    public static readonly IReadOnlyList<Column> Weapons =
    [
        Col.Key("wcid"),
        Col.Int("weapon_skill", "WeaponSkill", 48),
    ];

    /// <summary>
    /// creature-behaviour.json, <c>behaviour</c> (M6 item 16 E1d): one row a creature weenie, the facts of its behaviour the first three tables do not hold. A weenie without a property gets what ACE gives it, and
    /// the column's line says where ACE's source states that (a file is under Source/ACE.Server/WorldObjects at ACEmulator/ACE@95ef426d). Where ACE has no value for a weenie without the property (a kind of
    /// creature, a friend, a foe, a hearing range of its own) the column prints -1. A value ACE computes from several rows is not stored: the table holds the stated terms (a vital's and a skill's start and ranks) and
    /// the client's reader computes it with the attributes creatures.json holds (Endurance, Self, Quickness). M6 item 16 E1e: the heartbeat's seconds are beside the three rates, which are vital points a heartbeat.
    /// </summary>
    public static readonly IReadOnlyList<Column> Behaviour =
    [
        Col.Key("wcid"),

        // What it is, and its body.
        Col.Int("creature_type", "CreatureType", 2).Ace("ACE holds none: WorldObject_Properties.cs:2231"),
        Col.DataId("setup", "Setup", 1, absent: 0).Ace("WorldObject_Properties.cs:909"),
        Col.Float("scale", "DefaultScale", 39, absent: 1).Ace("Monster_Navigation.cs:334"),

        // How near it notices, whom it attacks and whom it calls.
        Col.Float("visual_awareness", "VisualAwarenessRange", 31, absent: 18).Ace("VisualAwarenessRange_Default: Monster_Awareness.cs:377, read at 404"),
        Col.Float("aural_awareness", "AuralAwarenessRange", 32).Ace("ACE then hears as far as it sees: Monster_Awareness.cs:421"),
        Col.Int("tolerance", "Tolerance", 67, absent: 0).Ace("Monster_Awareness.cs:66"),
        Col.Int("targeting_tactic", "TargetingTactic", 68, absent: 0).Ace("Monster_Awareness.cs:75; with none ACE picks Random or TopDamager, 99-101"),
        Col.Int("friend_type", "FriendType", 72).Ace("ACE holds none: WorldObject_Properties.cs:2237"),
        Col.Int("foe_type", "FoeType", 73).Ace("ACE holds none: WorldObject_Properties.cs:2243"),

        // Its stamina and mana, how fast its vitals come back, and what a drain takes of them.
        Col.Vital("stamina_start", "MaxStamina", 3, Field.Start, absent: 0).Ace("a vital with no row is made empty: Entity/CreatureVital.cs:29-33"),
        Col.Vital("stamina_ranks", "MaxStamina", 3, Field.Ranks, absent: 0).Ace("Entity/CreatureVital.cs:29-33"),
        Col.Vital("mana_start", "MaxMana", 5, Field.Start, absent: 0).Ace("Entity/CreatureVital.cs:29-33"),
        Col.Vital("mana_ranks", "MaxMana", 5, Field.Ranks, absent: 0).Ace("Entity/CreatureVital.cs:29-33"),
        Col.Float("health_rate", "HealthRate", 3, absent: 0).Ace("Entity/CreatureVital.cs:38; a rate of 0 never ticks, Creature_Vitals.cs:117"),
        Col.Float("stamina_rate", "StaminaRate", 4, absent: 0).Ace("Entity/CreatureVital.cs:41"),
        Col.Float("mana_rate", "ManaRate", 5, absent: 0).Ace("Entity/CreatureVital.cs:44"),
        Col.Float("heartbeat_interval", "HeartbeatInterval", 1, absent: 5).Ace("WorldObject_Tick.cs:47-48; an interval of 0 or less never beats: 56-68"),
        Col.Bool("uses_mana", "AiUsesMana", 6, absent: 1).Ace("Monster_Magic.cs:23"),
        Col.Float("resist_stamina_drain", "ResistStaminaDrain", 72, absent: 1).Ace("Creature_Properties.cs:212"),
        Col.Float("resist_mana_drain", "ResistManaDrain", 74, absent: 1).Ace("Creature_Properties.cs:216"),

        // How fast it runs: its Run skill's terms (its speed needs the dats' motion table, read at run time).
        Col.Skill("run_start", "Run", 24, Field.Start, absent: 0).Ace("a skill with no row is added untrained and empty: Creature_Skills.cs:27-35"),
        Col.Skill("run_ranks", "Run", 24, Field.Ranks, absent: 0).Ace("Creature_Skills.cs:27-35"),
        Col.Skill("run_sac", "Run", 24, Field.Sac, absent: 1).Ace("SkillAdvancementClass.Untrained: Creature_Skills.cs:31"),

        // What its kill gives.
        Col.Int("xp", "XpOverride", 146, absent: 0).Ace("Creature_Death.cs:193"),

        // Whether ACE lets it be attacked at all.
        Col.Bool("attackable", "Attackable", 19, absent: 1).Ace("WorldObject_Properties.cs:1777"),

        // Whether its attacks pass her life magic (her protections and Armor Self) and her armour's magic (Impenetrability and the banes).
        Col.Bool("ignore_magic_resist", "IgnoreMagicResist", 65, absent: 0).Ace("../Entity/DamageEvent.cs:115; Creature_Properties.cs:100-107, Monster_Melee.cs:428-439"),
        Col.Bool("ignore_magic_armor", "IgnoreMagicArmor", 66, absent: 0).Ace("../Entity/DamageEvent.cs:113; Monster_Melee.cs:427, 501-516"),
    ];

    /// <summary>
    /// creature-arms.json, <c>arms</c>: one row a creature weenie that holds anything, with every outcome of what it holds once ACE has built it and each one's chance (<see cref="Arms.Of"/>).
    /// </summary>
    public static readonly IReadOnlyList<Column> ArmsOf =
    [
        Col.Key("wcid"),
        Col.Rule("outcomes", "each outcome of its arms, the likeliest first: [chance, melee weapon, launcher or thrown weapon, ammunition, off-hand weapon, shield], a weenie class or 0", Arms.Outcomes),
    ];

    /// <summary>creature-arms.json, <c>weapons</c>: one row a weapon or ammunition of any outcome, with what ACE's monster damage and its attack loop read of it.</summary>
    public static readonly IReadOnlyList<Column> ArmsWeapons =
    [
        Col.Key("wcid"),
        Col.Type("kind", Subject.Row),
        Col.Int("damage", "Damage", 44),
        Col.Float("damage_mod", "DamageMod", 63),
        Col.Float("variance", "DamageVariance", 22),
        Col.Int("dtype", "DamageType", 45),
        Col.Float("crit_multiplier", "CriticalMultiplier", 136),
        Col.Float("crit_frequency", "CriticalFrequency", 147),
        Col.Int("combat_style", "DefaultCombatStyle", 46),
        Col.Int("attack_type", "AttackType", 47),
        Col.Bool("ignore_magic_resist", "IgnoreMagicResist", 65, absent: 0).Ace("a weapon's passes her life magic as its wielder's does: Creature_Properties.cs:102, Monster_Melee.cs:428"),
        Col.Bool("ignore_magic_armor", "IgnoreMagicArmor", 66, absent: 0).Ace("Monster_Melee.cs:427"),
        Col.Rule("imbued", "the OR of PropertyInt 179 ImbuedEffect and 303 to 306 ImbuedEffect2 to ImbuedEffect5, unsigned (WorldObject.GetImbuedEffects)", Arms.Imbued),
        Col.Float("ignore_armor", "IgnoreArmor", 155).Ace("no armour cleaving: WorldObject_Weapon.cs:786-789"),
        Col.Float("resistance_modifier", "ResistanceModifier", 157).Ace("WorldObject_Weapon.cs:466-467"),
        Col.Int("resistance_modifier_type", "ResistanceModifierType", 263).Ace("WorldObject_Weapon.cs:466"),
        Col.Rule("spell_level", "the highest level of the spells of its book, 0 with none (WorldObject.GetMaxSpellLevel, WorldObject_Magic.cs:1950-1958; a level is the dats' spell formula's)", Arms.SpellLevel),
        Col.Int("resist_magic", "ResistMagic", 36).Ace("a weapon is enchantable under 9999: WorldObject.IsEnchantable; its wielder's auras reach an enchantable weapon, ../Entity/BaseDamageMod.cs:54-61"),
        Col.Float("offence", "WeaponOffense", 62, absent: 1).Ace("ACE's 1: WorldObject_Weapon.cs:224; a melee weapon's multiplies its wielder's attack skill, Creature_Combat.cs:464-475"),
        Col.Float("ignore_shield", "IgnoreShield", 151, absent: 0).Ace("WorldObject_Weapon.cs:804-810; the share of a shield's level its hits pass, Creature_Combat.cs:710-713"),
    ];

    /// <summary>creature-arms.json, <c>ratings</c>: one row a creature weenie that states a rating, an armour cleaving or a passing of shields of its own, which ACE's damage reads of the attacker.</summary>
    public static readonly IReadOnlyList<Column> Ratings =
    [
        Col.Key("wcid"),
        Col.Int("damage_rating", "DamageRating", 307, absent: 0).Ace("Creature_Rating.cs:205"),
        Col.Int("crit_rating", "CritRating", 313, absent: 0).Ace("Creature_Rating.cs:300"),
        Col.Int("crit_damage_rating", "CritDamageRating", 314, absent: 0).Ace("Creature_Rating.cs:320"),
        Col.Float("ignore_armor", "IgnoreArmor", 155).Ace("no armour cleaving: WorldObject_Weapon.cs:786-789"),
        Col.Rule("spell_level", "the highest level of the spells of its book, 0 with none (WorldObject.GetMaxSpellLevel)", Arms.SpellLevel),
        Col.Float("ignore_shield", "IgnoreShield", 151, absent: 0).Ace("WorldObject_Weapon.cs:804-810; ACE reads the larger of its own and its weapon's"),
    ];

    /// <summary>
    /// creature-arms.json, <c>spell_facts</c>: one row a spell of any creature's book, with what an enchantment changes and what a transfer takes; the spell's damage columns are creatures.json's own.
    /// </summary>
    public static readonly IReadOnlyList<Column> SpellFacts =
    [
        Col.Key("id"),
        Col.Spell("stat_mod_type", "StatModType", 0),
        Col.Spell("stat_mod_key", "StatModKey", 0),
        Col.Spell("stat_mod_val", "StatModVal", 0),
        Col.Spell("proportion", "Proportion", 0),
        Col.Spell("transfer_cap", "TransferCap", -1),
        Col.Rule("self", "1 for a spell ACE casts on its caster (the dats' SpellFlags.SelfTargeted: Creature.CastSpell, Monster_Magic.cs:277-286), 0 for another", Arms.SelfCast),
        Col.Rule("school", "its school in the dats (ACE's MagicSchool: 1 war, 2 life, 3 item, 4 creature, 5 void), 0 for a spell the dats do not hold", Arms.School),
        Col.Rule("category", "its category in the dats (ACE's SpellCategory): of two enchantments of one category the one of more power stands", Arms.Category),
        Col.Rule("power", "its power in the dats", Arms.Power),
        Col.Rule("mana", "its base mana in the dats (Creature.CalculateManaUsage, Creature_Magic.cs:15-48)", Arms.BaseMana),
        Col.Spell("source_loss", "SourceLoss", 0),
        Col.Spell("destination", "Destination", -1),
        Col.Spell("drain_percentage", "DrainPercentage", 0),
        Col.Spell("damage_ratio", "DamageRatio", 0),
        Col.Rule("resistable", "1 for a spell its target's Magic Defense may resist (the dats' SpellFlags.Resistable: WorldObject.TryResistSpell, WorldObject_Magic.cs:119-124), 0 for one that always lands", Arms.Resistable),
        Col.Spell("transfer_flags", "TransferBitfield", 0),
        Col.Spell("loss_percent", "LossPercent", 0),
    ];

    /// <summary>
    /// creature-arms.json, <c>worn</c>: one row a creature weenie some item of its build casts a spell on, with every outcome of its arms and of the spells that then stand on it (<see cref="Arms.Built"/>).
    /// </summary>
    public static readonly IReadOnlyList<Column> WornOf =
    [
        Col.Key("wcid"),
        Col.Rule("outcomes", "each outcome of its build, the likeliest first: [chance, melee weapon, launcher or thrown weapon, ammunition, off-hand weapon, shield, [the spells its items cast on it that stand], how many of its wielded items hold the Magic Defense imbue (ACE adds one to its Magic Defense for each: Creature.GetDefenseImbues, Creature_Combat.cs:1291-1294)]", Arms.BuiltOutcomes),
    ];

    /// <summary>creature-arms.json, <c>worn_spells</c>: one row a spell of any outcome of <c>worn</c>, with what the enchantment changes.</summary>
    public static readonly IReadOnlyList<Column> WornSpells =
    [
        Col.Key("id"),
        Col.Spell("stat_mod_type", "StatModType", 0),
        Col.Spell("stat_mod_key", "StatModKey", 0),
        Col.Spell("stat_mod_val", "StatModVal", 0),
    ];

    /// <summary>creature-arms.json, <c>untyped_parts</c>: one row a creature weenie with an attacking body part of no damage type (<see cref="Arms.UntypedPart"/>).</summary>
    public static readonly IReadOnlyList<Column> UntypedParts =
    [
        Col.Key("wcid"),
        Col.Rule("part_dval", "the d_Val of its attacking body part of d_Type 0 that hits hardest", e => (long)(Arms.UntypedPart(e)?.DVal ?? -1)),
        Col.Rule("part_dvar", "that part's d_Var", e => Arms.UntypedPart(e)?.DVar ?? -1f),
    ];

    /// <summary>creature-armour.json, <c>creatures</c>: one row a creature weenie, with what ACE reads of it when a player's strike lands or is evaded. Where ACE states each default is in the table's own header.</summary>
    public static readonly IReadOnlyList<Column> ArmourOf =
    [
        Col.Key("wcid"),
        Col.Rule("body", "the number of its row of bodies, -1 for a creature with no body part: ACE finds nothing to strike and counts the strike as evaded (BodyPartTable.RollBodyPart, DamageEvent.GetBodyPart)", e => Armour.NumbersOf(e).Body),
        Col.Rule("versus", "the number of its row of versus", e => Armour.NumbersOf(e).Versus),
        Col.Skill("defence_start", "MeleeDefense", 6, Field.Start, absent: 0),
        Col.Skill("defence_ranks", "MeleeDefense", 6, Field.Ranks, absent: 0),
        Col.Skill("defence_sac", "MeleeDefense", 6, Field.Sac, absent: 1),
        Col.Int("damage_resist", "DamageResistRating", 308, absent: 0),
        Col.Int("crit_resist", "CritResistRating", 315, absent: 0),
        Col.Int("crit_damage_resist", "CritDamageResistRating", 316, absent: 0),
        Col.Rule("gear", "what its build may hold or wear that a strike on it also reads and this table does not hold, as bits: 1 a piece of armour, 2 a shield, 4 an item with a melee defence, 8 an item that casts a spell on it that a strike on it may read", Armour.Gear),
    ];

    /// <summary>creature-armour.json, <c>held</c>: one row a creature weenie whose build may hold what a strike on it reads, where that is told (<see cref="Armour.Held"/>).</summary>
    public static readonly IReadOnlyList<Column> HeldOf =
    [
        Col.Key("wcid"),
        Col.Rule("shield", "the most the level of a shield it may hold is against each damage type of versus, in its order: ArmorLevel times the shield's own armour-versus-type, its own enchantments in, 0 with no shield (Creature.GetShieldMod, Creature_Combat.cs:643-719). The creature's Shield skill may count it for less", e => Cell.List([.. Armour.Held(e)!.Value.Shield.Select(l => l == Math.Floor(l) ? (Cell)(long)l : l)])),
        Col.Rule("defence_add", "the most the items it may hold add to its Melee Defense by their spells, one more for each imbued with it", e => Armour.Held(e)!.Value.DefenceAdd),
        Col.Rule("defence_times", "the most its weapon may multiply its Melee Defense by, WeaponDefense and the Defender auras its items cast (WorldObject.GetWeaponMeleeDefenseModifier)", e => Armour.Held(e)!.Value.DefenceTimes),
    ];

    /// <summary>creature-armour.json, <c>bodies</c>: one row a distinct body (<see cref="Armour.SetsOf"/>).</summary>
    public static readonly IReadOnlyList<Column> Bodies =
    [
        Col.Rule("body", "its number", _ => -1L),
        Col.Rule("parts", "its body parts by key, each [key, base_Armor, its weights]: three weights, high, medium and low, where its four sides hold the same three, else twelve, h_l_f, m_l_f, l_l_f, h_r_f, m_r_f, l_r_f, h_l_b, m_l_b, l_l_b, h_r_b, m_r_b, l_r_b", _ => -1L),
    ];

    /// <summary>creature-armour.json, <c>versus</c>: one row a distinct set of what a creature's armour is multiplied by, a damage type each, in the order of creature-resists.json's elements.</summary>
    public static readonly IReadOnlyList<Column> Versus =
    [
        Col.Rule("versus", "its number", _ => -1L),
        Col.Float("slash", "ArmorModVsSlash", 13, absent: 1),
        Col.Float("pierce", "ArmorModVsPierce", 14, absent: 1),
        Col.Float("bludgeon", "ArmorModVsBludgeon", 15, absent: 1),
        Col.Float("fire", "ArmorModVsFire", 17, absent: 1),
        Col.Float("cold", "ArmorModVsCold", 16, absent: 1),
        Col.Float("acid", "ArmorModVsAcid", 18, absent: 1),
        Col.Float("electric", "ArmorModVsElectric", 19, absent: 1),
    ];

    /// <summary>The date the arms table was last written from the world database (UTC); a lead moves it at each refresh.</summary>
    public const string ArmsRead = "2026-12-24";

    /// <summary>creature-arms.json's <c>sources</c> header.</summary>
    public static readonly string ArmsSources = BestiaryWriter.Sources(
        ("arms",
            "every creature weenie of the world database that holds a weapon, ammunition or a shield in some outcome of its build, with each outcome's chance. ACE builds a creature's arms in four steps "
            + "(Creature.cs:120-128 at ACEmulator/ACE@95ef426d): the wielded rows of its create list go into its pack (weenie_properties_create_list, destination_Type & 2); it wields a pick of them; its "
            + "wielded treasure is rolled into its pack (treasure_wielded by its PropertyDataId 32 WieldedTreasureType: WorldObject.GenerateWieldedTreasureSets, WorldObject_Equipment.cs:42-109); it wields a "
            + "second pick, each item where its place is still free (Creature.EquipInventoryItems and SelectWieldedWeapons, Monster_Inventory.cs:200-340; Creature.WieldedLocationIsAvailable, "
            + "Creature_Equipment.cs:50-107). The generator works the rolls out as their distribution, with no draw (tools/fight-sim/BestiaryArms.cs), and pwsh -File tools/fight-sim.ps1 bestiary "
            + "--arms-check builds the creatures with ACE and compares. A chance is rounded to " + Arms.ChanceDigits.ToString(System.Globalization.CultureInfo.InvariantCulture) + " digits. Written on " + ArmsRead + "."),
        ("columns", string.Join(". ", ArmsOf.Select(c => c.Describe())) + "."),
        ("weapons",
            "every weapon and ammunition of an outcome, by weenie class: " + string.Join(". ", ArmsWeapons.Select(c => c.Describe())) + "."),
        ("ratings",
            "every creature weenie that states a DamageRating, a CritRating, a CritDamageRating, an IgnoreArmor or an IgnoreShield of its own: ACE multiplies its hits and its spells by (100 + DamageRating) / 100 "
            + "(DamageEvent.cs:231, SpellProjectile.cs:738-739), adds CritRating / 100 to its chance of a critical (WorldObject_Weapon.cs:307-308) and CritDamageRating to the rating of a critical "
            + "(DamageEvent.cs:277-280). " + string.Join(". ", Ratings.Select(c => c.Describe())) + "."),
        ("spell_facts",
            "every spell of a creature's book, from the spell table: an enchantment's StatModType (ACE's EnchantmentTypeFlags), the property, skill or attribute it changes and by how much (a "
            + "vulnerability multiplies ResistSlash 64 to ResistElectric 70; an imperil adds to the body armour; a defence debuff adds to skill 6, 7 or 15), and a transfer's share of the source vital "
            + "with its cap (a health drain: Player_Magic and WorldObject_Magic.HandleCastSpell_Transfer). " + string.Join(". ", SpellFacts.Select(c => c.Describe())) + "."),
        ("worn",
            "every creature weenie that ACE lets be attacked and that some item of its build casts a spell on or wards: ACE casts the spells of a piece of clothing or armour as the creature puts it on "
            + "(Creature.TryWieldObjectWithBroadcasting, Creature_Equipment.cs:339-348) and those of a weapon, its ammunition or a shield a tenth of a second after it is wielded (TryWieldObject, 282-296; "
            + "TryActivateItemSpells, 301-309). The clothing is put on as Creature.SelectWieldedClothing and SelectWieldedArmor put it on (Monster_Inventory.cs:36-139). A spell is counted when ACE turns it to the "
            + "wielder: a creature or life enchantment, or an item enchantment of a category Spell.HasItemCategory names (Creature.CreateItemSpell, Creature_Magic.cs:98-128); of two of one category the one of "
            + "more power stands. An outcome's first six cells are a row of arms; a creature with a row here has its arms' chances as the sums over its rows. " + string.Join(". ", WornOf.Select(c => c.Describe())) + "."),
        ("worn_spells",
            "every spell of an outcome of worn, from the spell table (ACE's EnchantmentTypeFlags; a property, attribute, vital or skill and by how much): " + string.Join(". ", WornSpells.Select(c => c.Describe())) + "."),
        ("untyped_parts",
            "every creature weenie with an attacking body part that states no damage type (weenie_properties_body_part: d_Val <> 0 AND d_Type = 0): ACE resolves its hit as DamageType.Undef, which no piece "
            + "of armour and no protection answers (Monster_Melee.cs:535-560, EnchantmentManager.GetResistanceKey). " + string.Join(". ", UntypedParts.Select(c => c.Describe())) + "."),
        ("use",
            "the rating's read of a creature's physical attack (Session/Bestiary/CreatureArms.cs; docs/rating.md, section 3): ACE attacks with the launcher or thrown weapon when it holds one, else with the "
            + "melee weapon's damage for every swing, else with a body part (Creature.GetBaseDamage and Monster_Combat.GetNextAttackType)."));

    /// <summary>The date the behaviour table was last written from the world database (UTC); a lead moves it at each refresh.</summary>
    public const string BehaviourRead = "2026-11-30";

    /// <summary>
    /// creature-behaviour.json's <c>sources</c> header, stated here (the first three tables carry theirs from the tracked file): what was read, from which world database, by which command and when; then every
    /// column's own line, so a default and its place in ACE's source are written once, in the column list.
    /// </summary>
    public static readonly string BehaviourSources = BestiaryWriter.Sources(
        ("behaviour",
            "every creature weenie of the world database, one row each, by weenie class: weenie.type 10 (WeenieType.Creature) and, from M6 item 16 E1e, weenie.type 15 (WeenieType.Cow), which ACE builds as a "
            + "Creature subclass (Cow.cs:7; the other types it builds so, Vendor, GamePiece, Pet and CombatPet, are left out, each with why in tools/fight-sim/BestiaryRows.cs, AceIds.LeftOut). The rows are "
            + "the server's own copy of ACE's open world database, loaded from the pinned world SQL "
            + "(ACE-World-16PY-Patches v0.9.296, server/versions.json). Read through ACE's own models, queries only, and written by the generator: pwsh -File tools/fight-sim.ps1 bestiary "
            + "(the columns are listed in tools/fight-sim/BestiaryTables.cs; bestiary --check writes the table again and compares it with this file). Written on " + BehaviourRead + "."),
        ("columns",
            "each column, its table and property in ACE's enums and what it holds for a weenie without the property, which is what ACE gives such a creature, with the place in ACE's source that says so "
            + "(a file is under Source/ACE.Server/WorldObjects at ACEmulator/ACE@95ef426d); -1 where ACE holds no value. " + string.Join(". ", Behaviour.Select(c => c.Describe())) + "."),
        ("computed",
            "three values ACE computes are not stored; the reader (Session/Grounds/CreatureBehaviour.cs) computes them from this table's terms and the attributes creatures.json holds: maximum stamina is "
            + "stamina_start + stamina_ranks + Endurance and maximum mana is mana_start + mana_ranks + Self, each never under 1 (ACE's CreatureVital.MaxValue, Entity/CreatureVital.cs:126-174, with the dats' vital "
            + "formulas); the Run skill is run_start + run_ranks, plus Quickness when the skill is usable: trained, specialized, or untrained, the dats' skill table letting Run be used untrained (ACE's "
            + "CreatureSkill.Current and IsUsable, Entity/CreatureSkill.cs:48-63 and 154-163). An attribute in these formulas is never under 1, an unstated one included (ACE's CreatureAttribute.Current, "
            + "Entity/CreatureAttribute.cs:149-160). The hearing range of a row with -1 is its visual range. The three rates are vital points a heartbeat of the creature, and heartbeat_interval is the "
            + "heartbeat's seconds (M6 item 16 E1e; ACE's 5 where the weenie states none, WorldObject_Tick.cs:47-48): a creature's heartbeat runs its vital tick (Creature_Tick.cs:14-49, "
            + "Creature_Vitals.cs:81-95) and sets the next one that many seconds on (WorldObject_Tick.cs:98-108), so a rate over the interval is vital points a second, which the reader gives; with an "
            + "interval of 0 or less ACE never beats (WorldObject_Tick.cs:56-68) and a vital never comes back."),
        ("use",
            "M6 item 16 E1d (docs/automation-engine.md section 2.1): the bestiary's record of a creature kind holds these beside what the automation reads today (the pinned awareness ranges, the ground profiles' "
            + "pace and experience). The walker's creature feed reads the visual range beside the pinned one (E1f, --walk-awareness, default pinned); no other reader of the automation reads this table "
            + "yet; the next slices move them one at a time."));

    /// <summary>The tracked tables, each with its layout as it stands in the repository.</summary>
    public static readonly IReadOnlyList<TableFile> Files =
    [
        new("creatures.json", MemberLines: false,
        [
            new("columns", Shape.Names, new WeenieRows(Scope.Creatures, Creatures)),
            new("spell_columns", Shape.Names, new SpellRows(Spells)),
            new("spells", Shape.Inline, new SpellRows(Spells)),
            new("creatures", Shape.Tight, new WeenieRows(Scope.Creatures, Creatures)),
        ]),
        new("creature-resists.json", MemberLines: true,
        [
            new("columns", Shape.Names, new WeenieRows(Scope.Creatures, Resists, OnlyStated: true)),
            new("resists", Shape.Block, new WeenieRows(Scope.Creatures, Resists, OnlyStated: true)),
        ]),
        new("creature-skills.json", MemberLines: true,
        [
            new("skills", Shape.Block, new SkillRows(Skills)),
            new("weapons", Shape.Block, new WeenieRows(Scope.WieldedWeapons, Weapons, OnlyStated: true)),
        ]),
        new("creature-behaviour.json", MemberLines: true,
        [
            new("columns", Shape.Names, new WeenieRows(Scope.Creatures, Behaviour)),
            new("behaviour", Shape.Block, new WeenieRows(Scope.Creatures, Behaviour)),
        ])
        { StatedSources = BehaviourSources },
        new("creature-arms.json", MemberLines: true,
        [
            new("columns", Shape.Names, new ArmsRows(ArmsOf)),
            new("weapon_columns", Shape.Names, new WeenieRows(Scope.Arms, ArmsWeapons)),
            new("weapons", Shape.Block, new WeenieRows(Scope.Arms, ArmsWeapons)),
            new("arms", Shape.Block, new ArmsRows(ArmsOf)),
            new("untyped_parts", Shape.Block, new UntypedPartRows(UntypedParts)),
            new("ratings", Shape.Block, new WeenieRows(Scope.Creatures, Ratings, OnlyStated: true)),
            new("spell_facts", Shape.Block, new SpellRows(SpellFacts)),
            new("worn_spells", Shape.Block, new SpellRows(WornSpells, Worn: true)),
            new("worn", Shape.Block, new WornRows(WornOf)),
        ])
        { StatedSources = ArmsSources },
        new("creature-armour.json", MemberLines: true,
        [
            new("columns", Shape.Names, new WeenieRows(Scope.Creatures, ArmourOf)),
            new("versus_columns", Shape.Names, new VersusRows(Versus)),
            new("bodies", Shape.Block, new BodyRows(Bodies)),
            new("versus", Shape.Block, new VersusRows(Versus)),
            new("creatures", Shape.Block, new WeenieRows(Scope.Creatures, ArmourOf)),
            new("held", Shape.Block, new HeldRows(HeldOf)),
        ]),
    ];
}

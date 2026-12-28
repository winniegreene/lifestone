using System.Collections.Immutable;
using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Rating;

/// <summary>
/// Her sheet from a saved <c>sheet.json</c>, the file <c>tools\fight-sim.ps1 sheet --sheet-file</c> writes and <c>--her-sheet</c> fights on (docs/fight-sim.md, "Her sheet as a file"): her figures as ACE holds them, and her
/// save's rows for what the figures leave out (an untrained defence, what each worn piece is). So the rating and the simulator can be asked about exactly the same her. docs/rating.md, "Her sheet".
/// </summary>
public static class HerSheetFile
{
    /// <summary>A stand-in of fight-sim (<c>--wield</c>) puts another weapon in his hand than his save's rows describe.</summary>
    public const string StandInTodo = "TODO(rating-sheet-stand-in): the sheet was written with another weapon or shield in his hands than his save holds: the save's are read";

    public const string NoSaveTodo = "TODO(rating-sheet-no-save): the sheet records no save (written before fight-sim kept one): her armour, her caster and her untrained defences are not read";

    // ACE's property ids of the save's rows (ACE.Entity/Enum/Properties/PropertyInt.cs, PropertyFloat.cs and PropertyString.cs @95ef426d).
    private const uint ItemTypeInt = 1, ClothingPriorityInt = 4, ArmorLevelInt = 28;
    private const uint ArmorModVsSlashFloat = 13; // through ArmorModVsElectric 19, in the order of the DamageType bits
    private const uint NameString = 1, LongDescString = 16;

    /// <summary>ACE's Skill.MissileDefense (ACE.Entity/Enum/Skill.cs).</summary>
    private const uint MissileDefenseSkill = 7;

    // what a weapon, a shield, a kit and a drink state, by the same files; HeldWeapon names the rest
    private const uint DamageInt = 44, WeaponTimeInt = 49, CombatUseInt = 51;
    private const uint DamageVarianceFloat = 22, WeaponOffenseFloat = 62, DamageModFloat = 63, HealkitModFloat = 100;
    private const int MeleeWeaponType = 0x1, ShieldUse = 4, TwoHandedUse = 5; // ItemType.MeleeWeapon; CombatUse.Shield and TwoHanded
    private const uint FoodWeenie = 18, HealerWeenie = 28; // ACE.Entity/Enum/WeenieType.cs

    /// <summary>The skills one who swings is read by, as the sheet names them (ACE.Entity/Enum/Skill.cs).</summary>
    private static readonly Dictionary<uint, string> SwingSkills = new() { [41] = "TwoHandedCombat", [44] = "HeavyWeapons", [45] = "LightWeapons", [46] = "FinesseWeapons" };

    /// <summary>ACE's EnchantmentTypeFlags (ACE.Entity/Enum/EnchantmentTypeFlags.cs): the kinds of a stat mod's key.</summary>
    private const uint IntKind = 0x4, FloatKind = FightLines.FloatKind;

    private const ushort RateKeyHealth = 3, RateKeyStamina = 4, RateKeyMana = 5; // PropertyFloat HealthRate, StaminaRate, ManaRate, as VitalsPolicy.RegenMultipliers reads them

    /// <summary>Her sheet from the text of a <c>sheet.json</c>.</summary>
    public static HerSheet FromJson(string json, HerTables tables)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(tables);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var todos = ImmutableArray.CreateBuilder<string>();
        todos.Add(DefenceRead.ModsTodo);
        var attributes = root.GetProperty("attributes").EnumerateArray().ToDictionary(a => a.GetProperty("name").GetString()!, a => (Base: a.GetProperty("base").GetUInt32(), Current: a.GetProperty("current").GetUInt32()), StringComparer.Ordinal);
        var vitals = root.GetProperty("vitals").EnumerateArray().ToDictionary(v => v.GetProperty("name").GetString()!, v => v.GetProperty("max").GetUInt32(), StringComparer.Ordinal);
        var skills = root.GetProperty("skills").EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!, s => s.GetProperty("current").GetUInt32(), StringComparer.Ordinal);
        var book = root.GetProperty("spells").EnumerateArray().Select(s => s.GetUInt32()).ToHashSet();
        var registry = Enchantments(root.GetProperty("enchantments"), "spell", "category", "power", "stat_type", "stat_key", "stat_value");
        var save = root.TryGetProperty("save", out var s) && s.ValueKind == JsonValueKind.Object ? Save.Read(s) : null;
        if (save is null)
        {
            todos.Add(NoSaveTodo);
        }

        uint Attribute(uint id) => attributes.TryGetValue(AttributeNames[id - 1], out var a) ? a.Current : 0;
        double? Defence(string name, uint skill, SkillTableFormula? formula)
        {
            if (skills.TryGetValue(name, out var current))
            {
                return current;
            }

            // a skill the figures leave out (they list the trained ones): ACE's CreatureSkill.Current from the save's row, the formula over her current attributes and her registry (SkillRules.Compose and Modifiers)
            if (save is null || formula is not { } f || !f.TryCalculate(Attribute(f.Attribute1), Attribute(f.Attribute2), out var part))
            {
                return null;
            }

            SkillRules.Modifiers(registry, skill, out var product, out var additive);
            return SkillRules.Compose(part, save.SkillInitPlusRanks(skill), product, null, additive) + (save.HerInt(SkillRules.JackOfAllTradesProperty) * 5u); // CreatureSkill.GetAugBonus_Current, as SkillRules.AugBonusCurrent
        }

        var regen = (Health: TopMultiplier(registry, RateKeyHealth), Stamina: TopMultiplier(registry, RateKeyStamina), Mana: TopMultiplier(registry, RateKeyMana));
        var resistance = ImmutableArray.CreateBuilder<double>(RatingElements.Count);
        for (var e = 0; e < RatingElements.Count; e++)
        {
            resistance.Add(FightLines.ResistanceMod(registry, FightLines.ResistanceKey(RatingElements.BitOf(e))));
        }

        var baseWar = root.GetProperty("skills").EnumerateArray()
            .Where(s => s.GetProperty("name").GetString() == "WarMagic")
            .Select(s => s.TryGetProperty("base", out var raw) && raw.TryGetInt32(out var value) ? value : 0).FirstOrDefault();
        var (caster, mastered, defenceMod, manaMod) = save?.Caster(registry, baseWar) ?? (default, false, 1.0, 1.0);
        var weapon = save?.Weapon();
        var swing = weapon is null ? null : Swing(root, save!, weapon, attributes, registry, todos);
        return HerSheet.Build(
            new HerRead(root.GetProperty("character").GetString() ?? string.Empty, root.GetProperty("level").GetInt32())
            {
                WarMagic = skills.GetValueOrDefault("WarMagic"),
                LifeMagic = skills.GetValueOrDefault("LifeMagic"),
                CreatureEnchantment = skills.GetValueOrDefault("CreatureEnchantment"),
                ManaConversion = skills.GetValueOrDefault("ManaConversion"),
                ManaConversionMod = manaMod,
                Defence = new DefenceRead(
                    Defence("MeleeDefense", MageTemplate.MeleeDefense, QualitiesSkills.Formula(MageTemplate.MeleeDefense)?.Formula),
                    Defence("MissileDefense", MissileDefenseSkill, QualitiesSkills.Formula(MissileDefenseSkill)?.Formula),
                    Defence("MagicDefense", MageTemplate.MagicDefense, GroundDraft.MagicDefenseFormula)),
                MeleeDefenceMod = weapon?.DefenceFactor(registry) ?? defenceMod,
                MeleeDefenceImbues = save?.MeleeImbues ?? 0,
                HealthMax = vitals.GetValueOrDefault("health"),
                StaminaMax = vitals.GetValueOrDefault("stamina"),
                ManaMax = vitals.GetValueOrDefault("mana"),
                StrengthBase = attributes.TryGetValue("Strength", out var strength) ? strength.Base : 0,
                EnduranceBase = attributes.TryGetValue("Endurance", out var endurance) ? endurance.Base : 0,
                RegenHealth = regen.Health,
                RegenStamina = regen.Stamina,
                RegenMana = regen.Mana,
                RunSkill = skills.TryGetValue("Run", out var run) ? run : null,
                Knows = swing is null ? book.Contains : static _ => false,
                LifeComponents = save?.LifeComponents(tables.Account),
                Caster = caster,
                CasterMastered = mastered,
                Armour = save?.Armour(FightLines.BodyArmour(registry)) ?? default,
                ArmourLevels = save?.ArmourLevels(FightLines.BodyArmour(registry)) ?? default,
                BodyArmour = save is null ? 0 : FightLines.BodyArmour(registry),
                RegistryResistance = resistance.MoveToImmutable(),
                XpModifier = root.TryGetProperty("xp_modifier", out var xp) && xp.ValueKind == JsonValueKind.Number ? xp.GetDouble() : 1.0,
                Upkept = save is null ? default : [.. save.Upkept],
                Swing = swing,
                Todos = todos.ToImmutable(),
            },
            tables);
    }

    /// <summary>One who swings, from the sheet's figures and his save's rows. A saved sheet holds no settings file: the figures of a swing and of his rest are the role's own.</summary>
    private static SheetSwing Swing(JsonElement root, Save save, HeldWeapon weapon, Dictionary<string, (uint Base, uint Current)> attributes, ImmutableArray<EnchantmentDesc> registry, ImmutableArray<string>.Builder todos)
    {
        // the figures list the skills he has trained
        var trained = root.GetProperty("skills").EnumerateArray().ToDictionary(
            s => s.GetProperty("name").GetString()!,
            s => (Current: s.GetProperty("current").GetUInt32(), Base: s.TryGetProperty("base", out var own) ? own.GetUInt32() : 0, Specialised: s.TryGetProperty("advancement", out var a) && a.GetString() == "Specialized"),
            StringComparer.Ordinal);
        (uint Base, uint Current) Attribute(uint id) => attributes.GetValueOrDefault(AttributeNames[id - 1]);
        var attack = weapon.Skills.Where(id => SwingSkills.TryGetValue(id, out var name) && trained.ContainsKey(name)).Select(id => trained[SwingSkills[id]]).OrderByDescending(s => s.Current).FirstOrDefault();
        todos.AddRange(weapon.NotCounted);
        if (trained.ContainsKey("Recklessness") || trained.ContainsKey("SneakAttack"))
        {
            todos.Add(SwingSheetLive.RecklessTodo);
        }

        var hands = root.TryGetProperty("wielded", out var wielded) ? wielded.EnumerateArray().Select(w => w.GetProperty("wcid").GetUInt32()).ToHashSet() : null;
        if (hands is not null && !save.HandClasses.All(hands.Contains))
        {
            todos.Add(StandInTodo);
        }

        SwingSheet? sheet = null;
        if (attack.Current > 0)
        {
            var ratings = SwingRatings.Of(id => (int)save.HerInt(id), registry, save.WornSum);
            sheet = weapon.Sheet((attack.Current, attack.Base), Attribute(weapon.Attribute).Current, Attribute(MageTemplate.Quickness).Current, Attribute(MageTemplate.Endurance).Base, registry, ratings);
        }
        else
        {
            todos.Add($"TODO(swing-skill-unread): the sheet lists none of the skills his {weapon.Name} is swung with");
        }

        var shield = trained.GetValueOrDefault("Shield");
        var healing = trained.GetValueOrDefault("Healing");
        var endurance = (int)Attribute(MageTemplate.Endurance).Base;
        return new SheetSwing(sheet)
        {
            Shield = save.Shield(SwingDefence.Most(shield.Current, shield.Specialised)),
            SparedMelee = SwingDefence.Spared(endurance, trained.ContainsKey("MeleeDefense")),
            SparedMissile = SwingDefence.Spared(endurance, trained.ContainsKey("MissileDefense")),
            Healing = (int)healing.Current,
            HealingSpecialised = healing.Specialised,
            Remedies = save.Remedies(),
            Rest = CharacterRole.Fighter.PullRest,
        };
    }

    /// <summary>ACE's attribute names in the order of their ids (PropertyAttribute 1 to 6), as the sheet writes them.</summary>
    private static readonly string[] AttributeNames = ["Strength", "Endurance", "Quickness", "Coordination", "Focus", "Self"];

    /// <summary>Enchantment rows as the registry's descriptors: the effect only, as the sheet keeps it (no layer, caster or time).</summary>
    private static ImmutableArray<EnchantmentDesc> Enchantments(JsonElement rows, string spell, string category, string power, string type, string key, string value)
    {
        var list = ImmutableArray.CreateBuilder<EnchantmentDesc>();
        foreach (var r in rows.EnumerateArray())
        {
            var e = new EnchantmentDesc((ushort)r.GetProperty(spell).GetUInt32(), 0, (ushort)r.GetProperty(category).GetUInt32(), 0, r.GetProperty(power).GetUInt32(), 0, -1, 0, 0, 0, 0, r.GetProperty(type).GetUInt32(), r.GetProperty(key).GetUInt32(), (float)r.GetProperty(value).GetDouble(), 0, default);
            list.Add(EnchantmentRules.TryClassify(in e, out var bucket) ? e with { Bucket = bucket } : e);
        }

        return list.ToImmutable();
    }

    /// <summary>The strongest multiplier over 1 on a float key, as <see cref="VitalsPolicy.RegenMultipliers"/> takes it of her live registry.</summary>
    private static double TopMultiplier(ImmutableArray<EnchantmentDesc> registry, uint key)
    {
        var top = 1.0;
        foreach (var e in registry)
        {
            if ((e.StatModType & FloatKind) != 0 && (e.StatModType & EnchantmentRules.Multiplicative) != 0 && e.StatModKey == key && e.StatModValue > top)
            {
                top = e.StatModValue;
            }
        }

        return top;
    }

    /// <summary>The top additive value of a key of one kind in each spell category, summed: how ACE's EnchantmentManager adds a property's enchantments (<c>GetAdditiveMod</c> over <c>GetEnchantments_TopLayer</c>).</summary>
    private static double TopSum(ImmutableArray<EnchantmentDesc> list, uint kind, uint key)
    {
        var sum = 0.0;
        for (var i = 0; i < list.Length; i++)
        {
            var e = list[i];
            if ((e.StatModType & kind) == 0 || (e.StatModType & EnchantmentRules.Additive) == 0 || e.StatModKey != key)
            {
                continue;
            }

            var top = true;
            for (var j = 0; j < list.Length && top; j++)
            {
                var o = list[j];
                top = j == i || o.SpellCategory != e.SpellCategory || (o.StatModType & kind) == 0 || o.StatModKey != key || o.PowerLevel < e.PowerLevel || (o.PowerLevel == e.PowerLevel && j > i);
            }

            sum += top ? e.StatModValue : 0;
        }

        return sum;
    }

    /// <summary>The top multiplier of a float key in each spell category, multiplied: ACE's <c>GetMultiplicativeMod</c> over the top layers.</summary>
    private static double TopProduct(ImmutableArray<EnchantmentDesc> list, uint key)
    {
        var product = 1.0;
        for (var i = 0; i < list.Length; i++)
        {
            var e = list[i];
            if ((e.StatModType & FloatKind) == 0 || (e.StatModType & EnchantmentRules.Multiplicative) == 0 || e.StatModKey != key)
            {
                continue;
            }

            var top = true;
            for (var j = 0; j < list.Length && top; j++)
            {
                var o = list[j];
                top = j == i || o.SpellCategory != e.SpellCategory || (o.StatModType & FloatKind) == 0 || o.StatModKey != key || o.PowerLevel < e.PowerLevel || (o.PowerLevel == e.PowerLevel && j > i);
            }

            product *= top ? e.StatModValue : 1.0;
        }

        return product;
    }

    /// <summary>The rows of her save the sheet reads: her skills, and each item she wields with its properties and the enchantments on it.</summary>
    private sealed class Save
    {
        private readonly Dictionary<uint, (int Init, int Ranks)> _skills = [];
        private readonly List<Item> _wielded = [];
        private readonly Dictionary<uint, Item> _healing = [];
        private readonly Dictionary<uint, int> _herInts = [];
        private readonly Dictionary<uint, int> _held = [];

        public int MeleeImbues => _wielded.Count(i => WornPiece.HasPeridot(i.Ints));

        public IReadOnlyDictionary<uint, int>? LifeComponents(string? account) =>
            _held.Count > 0 && (!string.IsNullOrEmpty(account) || _held.ContainsKey(LevelFloor.FocusOf(DatReaderWriter.Enums.MagicSchool.LifeMagic)))
                ? _held : null;

        private sealed class Item
        {
            public uint Wcid { get; set; }

            public Dictionary<uint, int> Ints { get; } = [];

            public Dictionary<uint, double> Floats { get; } = [];

            public Dictionary<uint, string> Strings { get; } = [];

            public ImmutableArray<EnchantmentDesc> Enchantments { get; set; } = [];

            public bool CastsOnStrike { get; set; }

            public bool IsShield => Ints.GetValueOrDefault(CombatUseInt) == ShieldUse;

            public bool IsMeleeWeapon => (Ints.GetValueOrDefault(ItemTypeInt) & MeleeWeaponType) != 0;
        }

        /// <summary>The enchantments she cast herself that still stand, on her and on what she wears.</summary>
        public List<UpkeptSpell> Upkept { get; } = [];

        /// <summary>A registry row's spell, category, power, duration and caster: what <see cref="UpkeptSpell.Of"/> reads. A row with no duration or no caster is nobody's to keep up.</summary>
        private static EnchantmentDesc Standing(JsonElement row) => new(
            (ushort)row.GetProperty("spell_Id").GetUInt32(), 0, (ushort)row.GetProperty("spell_Category").GetUInt32(), 0, row.GetProperty("power_Level").GetUInt32(), 0,
            row.TryGetProperty("duration", out var duration) ? duration.GetDouble() : 0, row.TryGetProperty("caster_Object_Id", out var caster) ? caster.GetUInt32() : 0, 0, 0, 0, 0, 0, 0, 0, default);

        public static Save Read(JsonElement save)
        {
            var read = new Save();
            var tables = save.GetProperty("tables");
            var her = save.GetProperty("character_id").GetUInt32();
            var stacks = Rows(tables, "biota_properties_int").Where(row => row.GetProperty("type").GetUInt32() == AppraisalIds.StackSize)
                .ToDictionary(row => row.GetProperty("object_Id").GetUInt32(), row => row.GetProperty("value").GetInt32());
            foreach (var row in Rows(tables, "biota"))
            {
                var id = row.GetProperty("id").GetUInt32();
                if (id != her && row.TryGetProperty("weenie_Class_Id", out var kind))
                {
                    var wcid = kind.GetUInt32();
                    read._held[wcid] = read._held.GetValueOrDefault(wcid) + stacks.GetValueOrDefault(id, 1);
                }
            }

            var items = save.GetProperty("wielded").EnumerateArray().Select(w => w.GetUInt32()).ToDictionary(id => id, _ => new Item());
            foreach (var row in Rows(tables, "biota"))
            {
                var (id, wcid) = (row.GetProperty("id").GetUInt32(), row.TryGetProperty("weenie_Class_Id", out var kind) ? kind.GetUInt32() : 0);
                if (items.TryGetValue(id, out var item))
                {
                    item.Wcid = wcid;
                }
                else if (id != her && row.TryGetProperty("weenie_Type", out var type) && type.GetUInt32() is FoodWeenie or HealerWeenie)
                {
                    read._healing[id] = new Item { Wcid = type.GetUInt32() };
                }
            }

            Item? Kept(uint id) => items.TryGetValue(id, out var worn) || read._healing.TryGetValue(id, out worn) ? worn : null;
            foreach (var row in Rows(tables, "biota_properties_skill"))
            {
                if (row.GetProperty("object_Id").GetUInt32() == her)
                {
                    read._skills[row.GetProperty("type").GetUInt32()] = (row.GetProperty("init_Level").GetInt32(), row.GetProperty("level_From_P_P").GetInt32());
                }
            }

            foreach (var row in Rows(tables, "biota_properties_int"))
            {
                var owner = row.GetProperty("object_Id").GetUInt32();
                if (owner == her)
                {
                    read._herInts[row.GetProperty("type").GetUInt32()] = row.GetProperty("value").GetInt32();
                }
                else if (Kept(owner) is { } item)
                {
                    item.Ints[row.GetProperty("type").GetUInt32()] = row.GetProperty("value").GetInt32();
                }
            }

            foreach (var row in Rows(tables, "biota_properties_float"))
            {
                if (Kept(row.GetProperty("object_Id").GetUInt32()) is { } item)
                {
                    item.Floats[row.GetProperty("type").GetUInt32()] = row.GetProperty("value").GetDouble();
                }
            }

            foreach (var row in Rows(tables, "biota_properties_string"))
            {
                if (Kept(row.GetProperty("object_Id").GetUInt32()) is { } item)
                {
                    item.Strings[row.GetProperty("type").GetUInt32()] = row.GetProperty("value").GetString() ?? string.Empty;
                }
            }

            foreach (var row in Rows(tables, "biota_properties_d_i_d"))
            {
                if (row.GetProperty("type").GetUInt32() == HeldWeapon.ProcSpellDid && items.TryGetValue(row.GetProperty("object_Id").GetUInt32(), out var item))
                {
                    item.CastsOnStrike = true;
                }
            }

            if (tables.TryGetProperty("biota_properties_enchantment_registry", out var registry))
            {
                foreach (var group in registry.EnumerateArray().GroupBy(r => r.GetProperty("object_Id").GetUInt32()))
                {
                    // her own casts that still stand, on her and on what she wears: what she keeps up (HerSheet.UpkeepManaPerSecond)
                    if (group.Key == her || items.ContainsKey(group.Key))
                    {
                        read.Upkept.AddRange(UpkeptSpell.Of(group.Select(Standing), her));
                    }

                    if (items.TryGetValue(group.Key, out var item))
                    {
                        using var rows = JsonDocument.Parse("[" + string.Join(",", group.Select(g => g.GetRawText())) + "]");
                        item.Enchantments = Enchantments(rows.RootElement, "spell_Id", "spell_Category", "power_Level", "stat_Mod_Type", "stat_Mod_Key", "stat_Mod_Value");
                    }
                }
            }

            read._wielded.AddRange(items.Values);
            return read;
        }

        private static IEnumerable<JsonElement> Rows(JsonElement tables, string name) => tables.TryGetProperty(name, out var rows) ? rows.EnumerateArray() : [];

        /// <summary>An int property of hers, 0 when absent or negative.</summary>
        public uint HerInt(uint property) => _herInts.TryGetValue(property, out var v) && v > 0 ? (uint)v : 0;

        public uint SkillInitPlusRanks(uint skill) => _skills.TryGetValue(skill, out var row) ? (uint)Math.Max(0, row.Init + row.Ranks) : 0;

        /// <summary>The classes of what is in his two hands.</summary>
        public IEnumerable<uint> HandClasses => _wielded.Where(i => i.IsShield || i.IsMeleeWeapon).Select(i => i.Wcid);

        /// <summary>The sum of a PropertyInt over what he wears and wields.</summary>
        public int WornSum(uint property) => _wielded.Sum(i => i.Ints.GetValueOrDefault(property));

        /// <summary>The melee weapon he wields as a swing reads it, or null for one who holds a caster or none: the simulator gives such a one no swings either (<c>tools/fight-sim/Swings.cs</c>).</summary>
        public HeldWeapon? Weapon()
        {
            if (_wielded.Any(i => ((uint)i.Ints.GetValueOrDefault(ItemTypeInt) & SelfEquipJudge.CasterType) != 0) || _wielded.Find(i => i.IsMeleeWeapon) is not { } held)
            {
                return null;
            }

            var (name, shield, on) = (held.Strings.GetValueOrDefault(NameString, string.Empty), _wielded.Find(i => i.IsShield), SwingAuras.Of(held.Enchantments));
            int? Int(uint id) => held.Ints.TryGetValue(id, out var value) ? value : null;
            double? Float(uint id) => held.Floats.TryGetValue(id, out var value) ? value : null;
            var stance = Int(CombatUseInt) == TwoHandedUse ? CombatStances.TwoHandedSwordCombat : shield is null ? CombatStances.SwordCombat : CombatStances.SwordShieldCombat;
            return new HeldWeapon(name, stance, (Int(AppraisalIds.Burden) ?? 0) + (shield?.Ints.GetValueOrDefault(AppraisalIds.Burden) ?? 0))
            {
                Skill = (uint)(Int(AppraisalIds.WeaponSkill) ?? 0),
                DamageType = (uint)(Int(AppraisalIds.DamageType) ?? 0),
                AttackType = (uint)(Int(HeldWeapon.AttackTypeInt) ?? 0),
                Damage = (Int(DamageInt) ?? 0) + on.Damage,
                DamageMod = Float(DamageModFloat) ?? 1,
                Variance = Float(DamageVarianceFloat) ?? 0,
                Offence = (Float(WeaponOffenseFloat) ?? 1) + on.Offence,
                Defence = (Float(GearScore.WeaponDefenseFloat) ?? 1) + SwingAuras.DefenceOf(held.Enchantments),
                Time = (Int(WeaponTimeInt) ?? HeldWeapon.DefaultTime) + on.Time,
                Imbued = unchecked((uint)(Int(HeldWeapon.ImbuedEffectInt) ?? 0)),
                CriticalFrequency = Float(HeldWeapon.CriticalFrequencyFloat),
                CriticalMultiplier = Float(HeldWeapon.CriticalMultiplierFloat),
                Cleaves = Int(AppraisalIds.ResistanceModifierType) is { } type ? ((uint)type, 1 + (Float(AppraisalIds.ResistanceModifier) ?? 1)) : (0, 1),
                Tough = held.Strings.GetValueOrDefault(LongDescString, string.Empty).Contains(GearScore.ToughToMaster, StringComparison.OrdinalIgnoreCase),
                Enchantable = Int(AppraisalIds.ResistMagic) is not >= HeldWeapon.TakesNoSpell,
                NotCounted =
                [
                    .. held.CastsOnStrike ? [HeldWeapon.CastsOnStrike(name)] : (string[])[],
                    .. Int(HeldWeapon.SlayerCreatureTypeInt) is { } slays ? [HeldWeapon.Slays(name, slays)] : (string[])[],
                    .. Float(HeldWeapon.IgnoreArmorFloat) is not null ? [HeldWeapon.PassesSomeArmour(name)] : (string[])[],
                ],
            };
        }

        /// <summary>His shield's levels as <see cref="SheetSwing.Shield"/> holds them, no more of each than <paramref name="most"/>; empty with none.</summary>
        public ImmutableArray<double> Shield(double most)
        {
            if (_wielded.Find(i => i.IsShield) is not { } shield)
            {
                return [];
            }

            double Level(int element, bool bare)
            {
                var modKey = ArmorModVsSlashFloat + (uint)element;
                var piece = new ArmorPiece(string.Empty, 1, shield.Ints.GetValueOrDefault(ArmorLevelInt),
                    shield.Floats.GetValueOrDefault(modKey, 1.0) + (bare ? 0 : TopSum(shield.Enchantments, FloatKind, modKey)), bare ? 0 : (int)TopSum(shield.Enchantments, IntKind, ArmorLevelInt));
                return SwingDefence.LevelOf(piece, (0, 0), most);
            }

            var elements = Enumerable.Range(0, RatingElements.Count);
            return [.. elements.Select(e => Level(e, bare: false)), .. elements.Select(e => Level(e, bare: true))];
        }

        /// <summary>The kits and the drinks for his health among what he carries, as <see cref="Vitals.Remedies.Held"/> finds them in the live pack.</summary>
        public ImmutableArray<Remedy> Remedies() =>
        [
            .. from held in _healing
               let item = held.Value
               let kit = item.Wcid == HealerWeenie
               let boost = item.Ints.GetValueOrDefault(AppraisalIds.HealingBoost)
               let left = kit ? item.Ints.GetValueOrDefault(AppraisalIds.Structure, 1) : item.Ints.GetValueOrDefault(AppraisalIds.StackSize, 1)
               where item.Ints.GetValueOrDefault(AppraisalIds.BoosterVital) == Vitals.Remedies.Health && left > 0 && (kit || boost > 0)
               select new Remedy(held.Key, item.Strings.GetValueOrDefault(NameString, string.Empty), kit, Vitals.Remedies.Health, boost, kit ? item.Floats.GetValueOrDefault(HealkitModFloat, 1) : 1, left),
        ];

        /// <summary>Her armour by damage type and body part: each worn piece's level and protection with the Impenetrability and the bane on it, under her body armour (<see cref="ArmorReport.PartArmour"/>).</summary>
        public ImmutableArray<double> Armour(double bodyArmour) => [.. Levels(bodyArmour, enchanted: true).Select(ArmorReport.FactorOf)];

        /// <summary>
        /// Her armour levels as <see cref="HerSheet.ArmourLevels"/> holds them: as she stands; her pieces' own level and protection alone (ACE's IgnoreMagicArmor, Monster_Melee.cs:501-516 @95ef426d); with no
        /// body armour (IgnoreMagicResist, Monster_Melee.cs:428-439); with neither.
        /// </summary>
        public ImmutableArray<double> ArmourLevels(double bodyArmour) =>
            [.. Levels(bodyArmour, enchanted: true), .. Levels(bodyArmour, enchanted: false), .. Levels(0, enchanted: true), .. Levels(0, enchanted: false)];

        private List<double> Levels(double bodyArmour, bool enchanted)
        {
            var parts = ArmorReport.HitShares;
            var armour = new List<double>(RatingElements.Count * parts.Count);
            for (var e = 0; e < RatingElements.Count; e++)
            {
                var modKey = ArmorModVsSlashFloat + (uint)e;
                var pieces = new List<ArmorPiece>();
                foreach (var item in _wielded)
                {
                    // every layer over a part is armour on it, underwear too (HerSheet.LayerCoverage); jewellery and what she holds have no ClothingPriority
                    var coverage = HerSheet.LayerCoverage((uint)item.Ints.GetValueOrDefault(ClothingPriorityInt)) & GearCoverage.Body;
                    if (coverage == 0)
                    {
                        continue;
                    }

                    // the piece's own protection plus the bane on it; the Impenetrability on it as the piece's own (PartArmourLevel clamps the protection and adds the level)
                    var protection = item.Floats.GetValueOrDefault(modKey, 1.0) + (enchanted ? TopSum(item.Enchantments, FloatKind, modKey) : 0);
                    var impenetrability = enchanted ? (int)TopSum(item.Enchantments, IntKind, ArmorLevelInt) : 0;
                    pieces.Add(new ArmorPiece(item.Strings.GetValueOrDefault(NameString, string.Empty), coverage, item.Ints.GetValueOrDefault(ArmorLevelInt), protection, impenetrability));
                }

                foreach (var (_, coverage, _) in parts)
                {
                    armour.Add(ArmorReport.PartArmourLevel(pieces, coverage, bodyArmour, 0, 0));
                }
            }

            return armour;
        }

        /// <summary>The caster among what she wields on each element, and its melee defence modifier with her aura: the terms <see cref="WarFactor.Of"/> reads of a live appraisal, from the item's own rows.</summary>
        public (ImmutableArray<WarFactor> Factors, bool Mastered, double DefenceMod, double ManaMod) Caster(ImmutableArray<EnchantmentDesc> registry, int baseWar)
        {
            foreach (var item in _wielded)
            {
                if (((uint)item.Ints.GetValueOrDefault(ItemTypeInt) & SelfEquipJudge.CasterType) == 0)
                {
                    continue;
                }

                var tough = item.Strings.GetValueOrDefault(LongDescString, string.Empty).Contains(GearScore.ToughToMaster, StringComparison.OrdinalIgnoreCase);
                var elementalAdd = TopSum(registry, FloatKind, CasterFold.ElementalKey) + TopSum(item.Enchantments, FloatKind, CasterFold.ElementalKey);
                var factors = ImmutableArray.CreateBuilder<WarFactor>(RatingElements.Count);
                for (var e = 0; e < RatingElements.Count; e++)
                {
                    var bit = RatingElements.BitOf(e);
                    var onElement = item.Ints.TryGetValue(SelfEquipJudge.DamageTypeInt, out var type) && (uint)type == bit;
                    var cleaves = item.Ints.TryGetValue(AppraisalIds.ResistanceModifierType, out var cleaveType) && (uint)cleaveType == bit;
                    var cleave = cleaves ? 1.0 + item.Floats.GetValueOrDefault(AppraisalIds.ResistanceModifier, 1.0) : 1.0;
                    factors.Add(WarFactor.WithRending(onElement, item.Floats.GetValueOrDefault(AppraisalIds.ElementalDamageMod, 1.0),
                        elementalAdd, cleaves, cleave, tough, bit, item.Ints.GetValueOrDefault(179u), baseWar));
                }

                var defence = item.Floats.GetValueOrDefault(GearScore.WeaponDefenseFloat, 1.0) + TopSum(registry, FloatKind, CasterFold.DefenceKey) + TopSum(item.Enchantments, FloatKind, CasterFold.DefenceKey);
                var mana = 1.0 + (item.Floats.GetValueOrDefault(SelfEquipJudge.ManaConversionModFloat, 0.0) * TopProduct(registry, CasterFold.ManaKey) * TopProduct(item.Enchantments, CasterFold.ManaKey));
                return (factors.MoveToImmutable(), !tough, defence, mana);
            }

            return (default, false, 1.0, 1.0);
        }
    }
}

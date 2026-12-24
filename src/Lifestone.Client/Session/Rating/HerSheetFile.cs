using System.Collections.Immutable;
using System.Text.Json;
using Lifestone.Client.Session.Contracts;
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
    public const string NoSaveTodo = "TODO(rating-sheet-no-save): the sheet records no save (written before fight-sim kept one): her armour, her caster and her untrained defences are not read";

    // ACE's property ids of the save's rows (ACE.Entity/Enum/Properties/PropertyInt.cs, PropertyFloat.cs and PropertyString.cs @95ef426d).
    private const uint ItemTypeInt = 1, ClothingPriorityInt = 4, ArmorLevelInt = 28;
    private const uint ArmorModVsSlashFloat = 13; // through ArmorModVsElectric 19, in the order of the DamageType bits
    private const uint NameString = 1, LongDescString = 16;

    /// <summary>ACE's Skill.MissileDefense (ACE.Entity/Enum/Skill.cs).</summary>
    private const uint MissileDefenseSkill = 7;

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
                MeleeDefenceMod = defenceMod,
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
                Knows = book.Contains,
                LifeComponents = save?.LifeComponents(tables.Account),
                Caster = caster,
                CasterMastered = mastered,
                Armour = save?.Armour(FightLines.BodyArmour(registry)) ?? default,
                ArmourLevels = save?.ArmourLevels(FightLines.BodyArmour(registry)) ?? default,
                BodyArmour = save is null ? 0 : FightLines.BodyArmour(registry),
                RegistryResistance = resistance.MoveToImmutable(),
                XpModifier = root.TryGetProperty("xp_modifier", out var xp) && xp.ValueKind == JsonValueKind.Number ? xp.GetDouble() : 1.0,
                Upkept = save is null ? default : [.. save.Upkept],
                Todos = todos.ToImmutable(),
            },
            tables);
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
        public int MeleeImbues => _wielded.Count(i => WornPiece.HasPeridot(i.Ints));
        private readonly Dictionary<uint, int> _herInts = [];
        private readonly Dictionary<uint, int> _held = [];

        public IReadOnlyDictionary<uint, int>? LifeComponents(string? account) =>
            _held.Count > 0 && (!string.IsNullOrEmpty(account) || _held.ContainsKey(LevelFloor.FocusOf(DatReaderWriter.Enums.MagicSchool.LifeMagic)))
                ? _held : null;

        private sealed class Item
        {
            public Dictionary<uint, int> Ints { get; } = [];

            public Dictionary<uint, double> Floats { get; } = [];

            public Dictionary<uint, string> Strings { get; } = [];

            public ImmutableArray<EnchantmentDesc> Enchantments { get; set; } = [];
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
                else if (items.TryGetValue(owner, out var item))
                {
                    item.Ints[row.GetProperty("type").GetUInt32()] = row.GetProperty("value").GetInt32();
                }
            }

            foreach (var row in Rows(tables, "biota_properties_float"))
            {
                if (items.TryGetValue(row.GetProperty("object_Id").GetUInt32(), out var item))
                {
                    item.Floats[row.GetProperty("type").GetUInt32()] = row.GetProperty("value").GetDouble();
                }
            }

            foreach (var row in Rows(tables, "biota_properties_string"))
            {
                if (items.TryGetValue(row.GetProperty("object_Id").GetUInt32(), out var item))
                {
                    item.Strings[row.GetProperty("type").GetUInt32()] = row.GetProperty("value").GetString() ?? string.Empty;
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

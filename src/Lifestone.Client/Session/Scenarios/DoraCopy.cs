using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>One stat of a copy sheet, as ACE saves it.</summary>
/// <param name="Id">The attribute, vital (its maximum's id) or skill id.</param>
/// <param name="Init">The innate value: an attribute's starting value, a skill's starting level; 0 for a vital.</param>
/// <param name="Ranks">The ranks raised.</param>
/// <param name="Spent">The experience spent on them.</param>
/// <param name="Class">A skill's SkillAdvancementClass (1 untrained, 2 trained, 3 specialised); 0 for an attribute or a vital.</param>
public readonly record struct DoraCopyStat(uint Id, uint Init, int Ranks, uint Spent, uint Class = 0);

/// <summary>One item a character wears or wields.</summary>
/// <param name="Guid">The item.</param>
/// <param name="Wcid">Its weenie.</param>
/// <param name="Name">Its name.</param>
/// <param name="Slot">Where it is worn or wielded (ACE's CurrentWieldedLocation, an <see cref="EquipMask"/>).</param>
public sealed record DoraCopyItem(uint Guid, uint Wcid, string Name, uint Slot);

/// <summary>One supply line: a weenie and how many she holds of it across her packs.</summary>
/// <param name="Wcid">The weenie.</param>
/// <param name="Name">Its name.</param>
/// <param name="Count">How many, every stack added.</param>
public sealed record DoraCopySupply(uint Wcid, string Name, int Count);

/// <summary>
/// A character's sheet as the copy compares it (docs/session.md section 219, "A copy of a climber"): the source's as last saved in the shard (tools\lib\DoraCopy.psm1 reads it with SELECTs and writes it as
/// JSON), or Dora's as the read model holds her (<see cref="DoraCopy.SheetOf"/>).
/// </summary>
/// <param name="Name">The character's name.</param>
/// <param name="Guid">Its guid.</param>
/// <param name="Level">Its level (PropertyInt 25).</param>
/// <param name="TotalXp">Its total experience (PropertyInt64 1).</param>
/// <param name="AvailableXp">Its unspent experience (PropertyInt64 2).</param>
/// <param name="SkillCredits">Its unspent skill credits (PropertyInt 24).</param>
public sealed record DoraCopySheet(string Name, uint Guid, int Level, long TotalXp, long AvailableXp, int SkillCredits)
{
    /// <summary>The six attributes.</summary>
    public IReadOnlyList<DoraCopyStat> Attributes { get; init; } = [];

    /// <summary>The three vitals, by their maximums' ids.</summary>
    public IReadOnlyList<DoraCopyStat> Vitals { get; init; } = [];

    /// <summary>Every skill the sheet holds, untrained ones included.</summary>
    public IReadOnlyList<DoraCopyStat> Skills { get; init; } = [];

    /// <summary>The spellbook.</summary>
    public IReadOnlyList<uint> Spells { get; init; } = [];

    /// <summary>What she wears and wields.</summary>
    public IReadOnlyList<DoraCopyItem> Worn { get; init; } = [];

    /// <summary>Her supply lines: tapers, scarabs, peas, healing kits and potions (ACE's weenie types SpellComponent, Healer and Food).</summary>
    public IReadOnlyList<DoraCopySupply> Supplies { get; init; } = [];

    /// <summary>The source was created in the buff bot's skill order (<see cref="MageTemplate.PlanClimberCreation"/>): its settings file does not turn the bot off. The copy is created the same way.</summary>
    public bool CreatedWithBuffBot { get; init; }

    /// <summary>Her augmentations and luminance that are not zero, by <c>int &lt;id&gt;</c> or <c>int64 &lt;id&gt;</c>; null when the sheet cannot read them (the read model).</summary>
    public IReadOnlyDictionary<string, long>? Augmentations { get; init; }

    /// <summary>
    /// Reads the sheet tools\lib\DoraCopy.psm1 writes: <c>{"name", "guid", "level", "totalXp", "availableXp", "skillCredits", "attributes": [{"id", "init", "ranks", "spent"}], "vitals": [...],
    /// "skills": [{"id", "class", "init", "ranks", "spent"}], "spells": [...], "worn": [{"guid", "wcid", "name", "slot"}], "supplies": [{"wcid", "name", "count"}], "augmentations": {"int 218": 1}}</c>.
    /// Other fields (the items' property rows, which the launcher's own check compares) are ignored. A field that is missing throws by name.
    /// </summary>
    /// <param name="json">The file's text.</param>
    public static DoraCopySheet Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        JsonElement Need(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v : throw new FormatException($"the copy sheet has no \"{name}\"");
        IEnumerable<JsonElement> Each(string name) => Need(root, name).EnumerateArray();
        DoraCopyStat Stat(JsonElement e) => new(
            Need(e, "id").GetUInt32(), e.TryGetProperty("init", out var i) ? i.GetUInt32() : 0, Need(e, "ranks").GetInt32(), Need(e, "spent").GetUInt32(), e.TryGetProperty("class", out var k) ? k.GetUInt32() : 0);
        return new DoraCopySheet(
            Need(root, "name").GetString() ?? string.Empty, Need(root, "guid").GetUInt32(), Need(root, "level").GetInt32(), Need(root, "totalXp").GetInt64(), Need(root, "availableXp").GetInt64(), Need(root, "skillCredits").GetInt32())
        {
            Attributes = [.. Each("attributes").Select(Stat)],
            Vitals = [.. Each("vitals").Select(Stat)],
            Skills = [.. Each("skills").Select(Stat)],
            Spells = [.. Each("spells").Select(s => s.GetUInt32())],
            Worn = [.. Each("worn").Select(e => new DoraCopyItem(Need(e, "guid").GetUInt32(), Need(e, "wcid").GetUInt32(), Need(e, "name").GetString() ?? string.Empty, Need(e, "slot").GetUInt32()))],
            Supplies = [.. Each("supplies").Select(e => new DoraCopySupply(Need(e, "wcid").GetUInt32(), Need(e, "name").GetString() ?? string.Empty, Need(e, "count").GetInt32()))],
            Augmentations = Need(root, "augmentations").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt64()),
            CreatedWithBuffBot = root.TryGetProperty("createdWithBuffBot", out var bot) && bot.GetBoolean(),
        };
    }
}

/// <summary>One field on which Dora is not her source.</summary>
/// <param name="Field">The field, by name: <c>skill War Magic spent</c>.</param>
/// <param name="Source">The source's value.</param>
/// <param name="Her">Dora's.</param>
public sealed record DoraCopyDifference(string Field, string Source, string Her)
{
    /// <summary>The line for the log.</summary>
    public string Text => $"{Field}: source {Source}, Dora {Her}";
}

/// <summary>
/// Dora as an exact copy of a climber (the owner, 2026-12-10; docs/session.md section 219, "A copy of a climber"): the plan built from the source's sheet, and the field-by-field check her build's Done step
/// runs. The plan is her ordinary build's (<see cref="DoraBuildSteps"/>, one rule for both) with the source's values in place of the climber's growth: her innate attributes, the experience each stat
/// was raised with to the point, the skills the source trained, the source's spellbook and none more, a clone of each worn item, and the source's supply lines by count.
/// </summary>
public static class DoraCopy
{
    /// <summary>
    /// What a copy does not copy, and why; the build logs it beside the check. The first four are the owner's (2026-12-10); the last two are what the copy's scope leaves: only the hunt's sheet,
    /// worn items and supply lines are copied, and an item's clocks move on their own.
    /// </summary>
    public static IReadOnlyList<string> Allowed { get; } =
    [
        "her enchantments and her items': each spell runs on its own clock",
        "her name, guid and account",
        "her quest flags: only the hunt matters",
        "house ownership",
        "the rest of the source's packs (loot, spare gear, coin, keys): only her worn items and her supply lines are copied",
        "an item's save time (PropertyFloat 96 CheckpointTimestamp) and the mana it holds now (PropertyInt 107 ItemCurMana): ACE moves both while it is worn",
    ];

    /// <summary>
    /// The augmentation ACE gives at creation to her heritage, Aluvian: AugmentationJackOfAllTrades, PropertyInt 326 = 1 (PlayerFactory.SetInnateAugmentations @95ef426d, also for Gharundim, Sho and Viamontian).
    /// A copy has it from her own creation, so the plan does not ask for it; the launcher's shard check compares it.
    /// </summary>
    public static IReadOnlyDictionary<string, long> InnateAugmentations { get; } = new Dictionary<string, long>(StringComparer.Ordinal) { ["int 326"] = 1 };

    /// <summary>The names of the three vitals by their maximums' ids (<see cref="MageTemplate.MaxHealth"/> and the others).</summary>
    public static string VitalName(uint id) => id switch
    {
        MageTemplate.MaxHealth => "Max Health",
        MageTemplate.MaxStamina => "Max Stamina",
        MageTemplate.MaxMana => "Max Mana",
        _ => string.Create(CultureInfo.InvariantCulture, $"vital {id}"),
    };

    /// <summary>A skill's name by id, any skill of the sheet: the retail examine panel's names (the mage template names only its own).</summary>
    public static string SkillName(uint id) => RetailUi.Panels.GameExaminePanel.SkillName((int)id);

    /// <summary>An attribute's name by id.</summary>
    public static string AttributeName(uint id) =>
        CharacterBuild.AttributeNames.FirstOrDefault(a => a.Id == id).Name ?? string.Create(CultureInfo.InvariantCulture, $"attribute {id}");

    /// <summary>The build file a copy is created with: the source's six innate attributes.</summary>
    /// <param name="sheet">The source's sheet.</param>
    public static CharacterBuild BuildOf(DoraCopySheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var missing = CharacterBuild.AttributeNames.Where(a => sheet.Attributes.All(s => s.Id != a.Id)).Select(a => a.Name).ToArray();
        if (missing.Length > 0)
        {
            throw new ArgumentException("the copy sheet of " + sheet.Name + " lacks " + string.Join(", ", missing));
        }

        return new CharacterBuild("a copy of " + sheet.Name, sheet.Name, sheet.Attributes.ToDictionary(a => a.Id, a => a.Init));
    }

    /// <summary>
    /// The plan of a copy of <paramref name="sheet"/>. Throws by name for a source no build of hers can copy: an attribute ACE would not create, an augmentation or luminance (no verb grants one:
    /// TODO(dora-copy-augmentations)), or a skill's class her creation cannot match (a specialisation is bought only at creation, and her creation is the climber's).
    /// </summary>
    /// <param name="sheet">The source's sheet as last saved.</param>
    /// <param name="creation">Her creation: the climber's (<see cref="DoraBuild.Intent"/> creates her with it).</param>
    /// <param name="attributeCredits">The heritage's attribute credits (the CharGen dat's).</param>
    /// <param name="groundKey">The ground of her run: its home town is her bind.</param>
    public static DoraBuildPlan Plan(DoraCopySheet sheet, MageTemplate.ClimberCreationPlan creation, uint attributeCredits, string groundKey)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(creation);
        var c = CultureInfo.InvariantCulture;
        var build = BuildOf(sheet);
        if (build.Invalid(attributeCredits) is { } why)
        {
            throw new ArgumentException($"{sheet.Name}'s innate attributes are not ones ACE would create: {why}");
        }

        var augs = (sheet.Augmentations ?? new Dictionary<string, long>()).Where(a => !(InnateAugmentations.TryGetValue(a.Key, out var innate) && innate == a.Value)).ToArray();
        if (augs.Length > 0)
        {
            throw new ArgumentException($"TODO(dora-copy-augmentations): {sheet.Name} holds {string.Join(", ", augs.Select(a => string.Create(c, $"{a.Key} = {a.Value}")))}, and no verb grants an augmentation or luminance");
        }

        foreach (var skill in sheet.Skills)
        {
            var created = creation.ClassOf(skill.Id);
            if (skill.Class == HeadlessCharacter.SpecializedSkill && created != HeadlessCharacter.SpecializedSkill)
            {
                throw new ArgumentException($"TODO(dora-copy-specialise): {sheet.Name} has {SkillName(skill.Id)} specialised, and her creation does not specialise it (a specialisation is bought only at creation)");
            }

            if (created is { } cls && skill.Class < cls)
            {
                throw new ArgumentException($"her creation {(cls == HeadlessCharacter.SpecializedSkill ? "specialises" : "trains")} {SkillName(skill.Id)}, which {sheet.Name} has {(skill.Class == HeadlessCharacter.TrainedSkill ? "trained" : "untrained")}");
            }
        }

        var trained = sheet.Skills.Where(s => s.Class >= HeadlessCharacter.TrainedSkill).ToArray();
        var costs = creation.Unpaid.Where(u => u.WantedClass == HeadlessCharacter.TrainedSkill).Select(u => new CreditLine(u.Skill, u.Cost)).Concat(creation.Last ?? []).GroupBy(l => l.Skill).ToDictionary(g => g.Key, g => g.First().Cost);
        // A skill the creation does not buy is trained with credits at the SkillTable's cost the creation read; one with no cost read stays untrained and its raise fails by name.
        var train = trained.Where(s => creation.ClassOf(s.Id) is null && costs.ContainsKey(s.Id)).Select(s => new CreditLine(s.Id, costs[s.Id])).ToArray();
        var raises = new List<StatTarget>();
        var spent = new Dictionary<(MageStatKind Kind, uint Id), uint>();
        void Add(MageStatKind kind, DoraCopyStat stat, string name, bool specialised = false)
        {
            raises.Add(new StatTarget(kind, stat.Id, name, specialised, stat.Ranks));
            spent[(kind, stat.Id)] = stat.Spent;
        }

        foreach (var a in sheet.Attributes)
        {
            Add(MageStatKind.Attribute, a, AttributeName(a.Id));
        }

        foreach (var v in sheet.Vitals)
        {
            Add(MageStatKind.Vital, v, VitalName(v.Id));
        }

        foreach (var s in trained)
        {
            Add(MageStatKind.Skill, s, SkillName(s.Id), s.Class == HeadlessCharacter.SpecializedSkill);
        }

        var supplies = sheet.Supplies.Select(s => new DoraGrant(s.Wcid, s.Count, s.Name + ": " + sheet.Name + "'s supply line")).ToArray();
        return new DoraBuildPlan(build, sheet.Level, sheet.TotalXp, raises, train, [.. sheet.Skills.Where(s => s.Class < HeadlessCharacter.TrainedSkill).Select(s => s.Id)], supplies, 0, groundKey)
        {
            Spells = [.. sheet.Spells.Distinct()],
            Copy = sheet,
            Spent = spent,
        };
    }

    /// <summary>
    /// The experience a raise still asks for. For a copy it is what the source spent on the stat less what she has spent, so she ends at the source's experience to the point, not only at its ranks (ACE takes any amount up
    /// to the stat's top, Player_Skills.cs SpendSkillXp @95ef426d); for her own build it is the XpTable's price of the target ranks. 0 when the raise is done.
    /// </summary>
    /// <param name="plan">The build.</param>
    /// <param name="xp">The dat's XpTable.</param>
    /// <param name="r">The raise.</param>
    /// <param name="stat">Her stat now.</param>
    public static long Remaining(DoraBuildPlan plan, XpTableData xp, StatTarget r, DoraStat stat)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(r);
        if (plan.Spent is { } spent)
        {
            return spent.TryGetValue((r.Kind, r.Id), out var target) ? Math.Max(0, (long)target - stat.Spent) : 0;
        }

        return stat.Ranks >= r.Ranks ? 0 : (long)r.XpRemaining(xp, stat.Spent);
    }

    /// <summary>
    /// Every field on which <paramref name="her"/> is not <paramref name="source"/>: level, experience and credits; each attribute's innate value, ranks and experience; each vital's ranks and experience;
    /// each skill's class, and a trained skill's starting level, ranks and experience; the spells either lacks; what is worn, by weenie and slot; each supply line's count; and the augmentations when
    /// both sheets read them. Empty when she is a copy. <see cref="Allowed"/> lists what is not compared.
    /// </summary>
    /// <param name="source">The source's sheet.</param>
    /// <param name="her">Dora's sheet.</param>
    public static IReadOnlyList<DoraCopyDifference> Compare(DoraCopySheet source, DoraCopySheet her)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(her);
        var c = CultureInfo.InvariantCulture;
        var diffs = new List<DoraCopyDifference>();
        void Check<T>(string field, T a, T b)
        {
            if (!EqualityComparer<T>.Default.Equals(a, b))
            {
                diffs.Add(new DoraCopyDifference(field, string.Create(c, $"{a}"), string.Create(c, $"{b}")));
            }
        }

        // Her own casts after the build earn experience by use (ACE Proficiency.OnSuccessUse: the skill gets the use's points and her
        // total gets 1.1 times them, the tenth as unspent). So experience may stand above the source's, never below, and every gain
        // must be accounted for: her total's gain is her stat experience's gain plus her unspent gain. Ranks stay strict.
        long statGain = 0;
        void Gain(string field, long a, long b)
        {
            if (b < a)
            {
                diffs.Add(new DoraCopyDifference(field, string.Create(c, $"{a}"), string.Create(c, $"{b}")));
            }
        }

        Check("level", source.Level, her.Level);
        Gain("total experience", source.TotalXp, her.TotalXp);
        Gain("unspent experience", source.AvailableXp, her.AvailableXp);
        Check("skill credits", source.SkillCredits, her.SkillCredits);
        void Stats(string kind, IReadOnlyList<DoraCopyStat> a, IReadOnlyList<DoraCopyStat> b, Func<uint, string> name, bool skills)
        {
            foreach (var id in a.Select(s => s.Id).Union(b.Select(s => s.Id)).Order())
            {
                var x = a.FirstOrDefault(s => s.Id == id);
                var y = b.FirstOrDefault(s => s.Id == id);
                var field = kind + " " + name(id);
                if (skills)
                {
                    // A skill one sheet lacks is untrained there.
                    var xc = Math.Max(x.Class, 1u);
                    var yc = Math.Max(y.Class, 1u);
                    Check(field + " class", xc, yc);
                    if (xc < HeadlessCharacter.TrainedSkill || yc < HeadlessCharacter.TrainedSkill)
                    {
                        continue;
                    }
                }

                if (kind != "vital")
                {
                    Check(field + " innate", x.Init, y.Init);
                }

                Check(field + " ranks", x.Ranks, y.Ranks);
                Gain(field + " experience", (long)x.Spent, (long)y.Spent);
                statGain += Math.Max(0, (long)y.Spent - (long)x.Spent);
            }
        }

        Stats("attribute", source.Attributes, her.Attributes, AttributeName, false);
        Stats("vital", source.Vitals, her.Vitals, VitalName, false);
        Stats("skill", source.Skills, her.Skills, SkillName, true);
        var totalGain = (long)her.TotalXp - (long)source.TotalXp;
        var unspentGain = (long)her.AvailableXp - (long)source.AvailableXp;
        if (totalGain >= 0 && unspentGain >= 0 && totalGain != statGain + unspentGain)
        {
            diffs.Add(new DoraCopyDifference("experience gained by use", string.Create(c, $"{statGain + unspentGain} in her stats and unspent"), string.Create(c, $"{totalGain} in her total")));
        }

        var lacks = source.Spells.Except(her.Spells).Order().ToArray();
        var extra = her.Spells.Except(source.Spells).Order().ToArray();
        if (lacks.Length > 0)
        {
            diffs.Add(new DoraCopyDifference("spells", string.Create(c, $"{lacks.Length} she lacks ({string.Join(", ", lacks.Take(10))}{(lacks.Length > 10 ? ", ..." : string.Empty)})"), "lacks them"));
        }

        if (extra.Length > 0)
        {
            diffs.Add(new DoraCopyDifference("spells", "lacks them", string.Create(c, $"{extra.Length} more ({string.Join(", ", extra.Take(10))}{(extra.Length > 10 ? ", ..." : string.Empty)})")));
        }

        static string Worn(IEnumerable<DoraCopyItem> items) => string.Join(", ", items.Select(i => string.Create(CultureInfo.InvariantCulture, $"{i.Name} ({i.Wcid}) at 0x{i.Slot:X}")));
        var wornA = source.Worn.OrderBy(i => i.Slot).ThenBy(i => i.Wcid).ToArray();
        var wornB = her.Worn.OrderBy(i => i.Slot).ThenBy(i => i.Wcid).ToArray();
        var onlyA = wornA.Where(i => !wornB.Any(j => j.Wcid == i.Wcid && j.Slot == i.Slot)).ToArray();
        var onlyB = wornB.Where(i => !wornA.Any(j => j.Wcid == i.Wcid && j.Slot == i.Slot)).ToArray();
        if (onlyA.Length > 0 || onlyB.Length > 0 || wornA.Length != wornB.Length)
        {
            diffs.Add(new DoraCopyDifference("worn", Worn(onlyA.Length > 0 ? onlyA : wornA), Worn(onlyB.Length > 0 ? onlyB : wornB)));
        }

        foreach (var line in source.Supplies.OrderBy(s => s.Wcid))
        {
            Check(string.Create(c, $"supply {line.Name} ({line.Wcid})"), line.Count, her.Supplies.Where(s => s.Wcid == line.Wcid).Sum(s => s.Count));
        }

        if (source.Augmentations is { } augA && her.Augmentations is { } augB)
        {
            foreach (var key in augA.Keys.Union(augB.Keys).Order(StringComparer.Ordinal))
            {
                Check("augmentation " + key, augA.GetValueOrDefault(key), augB.GetValueOrDefault(key));
            }
        }

        return diffs;
    }

    /// <summary>Dora as the read model holds her, on the copy's sheet; her supply lines are counted for the weenies <paramref name="lines"/> names (the source's), across her main pack and side packs.</summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="lines">The supply lines to count.</param>
    public static DoraCopySheet SheetOf(GameState state, IReadOnlyList<DoraCopySupply> lines)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(lines);
        var self = state.Self;
        var q = self.Qualities;
        var attributes = CharacterBuild.AttributeNames.Select(a => q.TryGetAttribute(a.Id, out var d) ? new DoraCopyStat(a.Id, d.Start, (int)d.Ranks, d.Experience) : new DoraCopyStat(a.Id, 0, 0, 0)).ToArray();
        var vitals = new[] { MageTemplate.MaxHealth, MageTemplate.MaxStamina, MageTemplate.MaxMana }.Select(id => q.TryGetVital(id, out var v) ? new DoraCopyStat(id, 0, (int)v.Ranks, v.Experience) : new DoraCopyStat(id, 0, 0, 0)).ToArray();
        var skills = q.Skills.Values.Select(s => new DoraCopyStat(s.Id, s.Init, s.Ranks, s.Experience, s.AdvancementClass)).ToArray();
        var inv = self.Inventory;
        var worn = inv.Equipped.Select(e => state.Objects.TryGet(e.Guid, out var o) ? new DoraCopyItem(e.Guid, o.Weenie.WeenieClassId, o.Weenie.Name ?? string.Empty, e.Location) : new DoraCopyItem(e.Guid, 0, string.Empty, e.Location)).ToArray();
        var counts = new Dictionary<uint, int>();
        foreach (var e in inv.Carried)
        {
            if (state.Objects.TryGet(e.Guid, out var o))
            {
                // An item whose weenie id the client does not hold (0) is known by its line's name: the copy check counted the four foci the mod
                // created as 0 each (cache/dora/b40-ast-copy).
                var wcid = o.Weenie.WeenieClassId is not 0 ? o.Weenie.WeenieClassId : lines.FirstOrDefault(l => string.Equals(l.Name, o.Weenie.Name, StringComparison.Ordinal))?.Wcid ?? 0;
                counts[wcid] = counts.GetValueOrDefault(wcid) + (o.Weenie.StackSize is { } st and > 0 ? st : 1);
            }
        }

        return new DoraCopySheet(self.Name ?? string.Empty, self.Guid, q.Level, q.TotalExperience, q.AvailableExperience, q.AvailableSkillCredits)
        {
            Attributes = attributes,
            Vitals = vitals,
            Skills = skills,
            Spells = [.. self.Spellbook.Spells.Keys],
            Worn = worn,
            Supplies = [.. lines.Select(l => new DoraCopySupply(l.Wcid, l.Name, counts.GetValueOrDefault(l.Wcid)))],
        };
    }
}

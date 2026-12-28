using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;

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

/// <summary>Where an item of a character file was: worn or wielded, in the main pack, or in a side pack.</summary>
public enum CharacterItemPlace
{
    /// <summary>Worn or wielded (its slot is <see cref="CharacterItem.Slot"/>).</summary>
    Worn,

    /// <summary>In the main pack (a side pack is an item of the main pack).</summary>
    Main,

    /// <summary>In a side pack (<see cref="CharacterItem.Container"/> is the pack's guid in the file).</summary>
    Pack,
}

/// <summary>One item of a character file: what it is, where it was, and every property row and spell it had (docs/character-file.md).</summary>
/// <param name="Guid">The item's guid in the file; the loaded item has a new one.</param>
/// <param name="Wcid">Its weenie.</param>
/// <param name="WeenieType">Its ACE WeenieType.</param>
/// <param name="Name">Its name.</param>
/// <param name="Place">Where it was.</param>
/// <param name="Container">For an item in a side pack, that pack's guid in the file; the character's own guid for the main pack; 0 for a worn item.</param>
/// <param name="Slot">Where a worn item is worn or wielded; 0 otherwise.</param>
/// <param name="IsPack">True for a side pack.</param>
/// <param name="Order">The item's index among its container's items of its kind.</param>
/// <param name="Rows">Every property row and spell the item had.</param>
public sealed record CharacterItem(uint Guid, uint Wcid, int WeenieType, string Name, CharacterItemPlace Place, uint Container, uint Slot, bool IsPack, int Order, IReadOnlyList<ItemRow> Rows)
{
    /// <summary>
    /// The rows a load does not send, because the pack sets them when it takes the item: PropertyInstanceId 1 Owner, 2 Container and 3 Wielder, PropertyInt 10 CurrentWieldedLocation and 53 PlacementPosition.
    /// The server mod refuses a build that carries one (<c>ItemBuildRules.PackSets</c>); tools\lib\CharacterFile.psm1 lists the same five, and a test pins that the three agree.
    /// </summary>
    public static IReadOnlySet<(ItemRowKind Kind, ushort Id)> NotSent { get; } = new HashSet<(ItemRowKind, ushort)> { (ItemRowKind.Iid, 1), (ItemRowKind.Iid, 2), (ItemRowKind.Iid, 3), (ItemRowKind.Int, 10), (ItemRowKind.Int, 53) };

    /// <summary>PropertyInt 12 StackSize (PropertyInt.cs @95ef426d).</summary>
    public const ushort StackSizeInt = 12;

    /// <summary>The rows the build sends: every row but <see cref="NotSent"/>, an instance id that names the source character re-pointed to <paramref name="self"/>.</summary>
    /// <param name="sourceGuid">The source character's guid.</param>
    /// <param name="self">The new character's guid.</param>
    public IReadOnlyList<ItemRow> SentRows(uint sourceGuid, uint self) =>
        [.. Rows.Where(r => !NotSent.Contains((r.Kind, r.Id))).Select(r => r.Kind == ItemRowKind.Iid && r.Whole == sourceGuid ? r with { Whole = self } : r)];

    /// <summary>
    /// True for an item that lies in one of the seven pack slots and takes none of the main pack's item slots: a side pack, and an item with PropertyBool 81 RequiresBackpackSlot, a focus
    /// (WorldObject.UseBackpackSlot, WorldObject_Properties.cs:2056 @95ef426d).
    /// </summary>
    public bool TakesPackSlot => IsPack || Rows.Any(r => r is { Kind: ItemRowKind.Bool, Id: 81, Whole: not 0 });

    /// <summary>The item's stack size (1 for an item that does not stack).</summary>
    public int Stack => Math.Max(1, Int(StackSizeInt));

    /// <summary>The value of the item's PropertyInt row <paramref name="id"/>, 0 when it has none.</summary>
    /// <param name="id">The property.</param>
    public int Int(ushort id) => (int)Rows.FirstOrDefault(r => r.Kind == ItemRowKind.Int && r.Id == id).Whole;
}

/// <summary>
/// A character's sheet as the load builds and compares it (docs/character-file.md; docs/session.md section 219, "A copy of a climber"): the source's as last saved in the shard (tools\lib\CharacterFile.psm1 reads it with
/// SELECTs and writes it as a character file), or Dora's as the read model holds her (<see cref="DoraCopy.SheetOf"/>).
/// </summary>
/// <param name="Name">The character's name.</param>
/// <param name="Guid">Its guid.</param>
/// <param name="Level">Its level (PropertyInt 25).</param>
/// <param name="TotalXp">Its total experience (PropertyInt64 1).</param>
/// <param name="AvailableXp">Its unspent experience (PropertyInt64 2).</param>
/// <param name="SkillCredits">Its unspent skill credits (PropertyInt 24).</param>
public sealed record DoraCopySheet(string Name, uint Guid, int Level, long TotalXp, long AvailableXp, int SkillCredits)
{
    /// <summary>The file format's name and the version this reader takes (<c>format</c> and <c>version</c> of the file).</summary>
    public const string FileFormat = "lifestone-character";

    /// <summary>The version of the file format this reader takes.</summary>
    public const int FileVersion = 1;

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

    /// <summary>Every item of a character file, in the order a load builds them: the main pack's items and side packs in order, each side pack's items, then what is worn. Empty for a sheet read from the read model.</summary>
    public IReadOnlyList<CharacterItem> Items { get; init; } = [];

    /// <summary>Her supply lines: tapers, scarabs, peas, healing kits and potions (ACE's weenie types SpellComponent, Healer and Food).</summary>
    public IReadOnlyList<DoraCopySupply> Supplies { get; init; } = [];

    /// <summary>
    /// What she carries, not worn: per weenie, every stack's size added, in her main pack, in her side packs and the side packs themselves. Null when the sheet has no such list (a file's, before it is read).
    /// </summary>
    public IReadOnlyDictionary<uint, int>? Carried { get; init; }

    /// <summary>The source was created in the buff bot's skill order (<see cref="MageTemplate.PlanClimberCreation"/>): its settings file does not turn the bot off. The copy is created the same way.</summary>
    public bool CreatedWithBuffBot { get; init; }

    /// <summary>When the file was saved (UTC, as the file writes it); empty for a sheet read from the read model.</summary>
    public string Saved { get; init; } = string.Empty;

    /// <summary>The level the character was saved at (<c>source.level</c>): the sheet of a grown file is of another. 0 for a sheet read from the read model.</summary>
    public int SavedLevel { get; init; }

    /// <summary>For a grown file, the name of the file its character was saved in; empty for a file as saved.</summary>
    public string SavedFile { get; init; } = string.Empty;

    /// <summary>The kind the file names for its character (<c>source.playsAs</c>, the settings file's word); empty when it names none.</summary>
    public string PlaysAs { get; init; } = string.Empty;

    /// <summary>The repository commit that wrote the file; empty for a sheet read from the read model.</summary>
    public string Commit { get; init; } = string.Empty;

    /// <summary>Her augmentations and luminance that are not zero, by <c>int &lt;id&gt;</c> or <c>int64 &lt;id&gt;</c>; null when the sheet cannot read them (the read model).</summary>
    public IReadOnlyDictionary<string, long>? Augmentations { get; init; }

    /// <summary>
    /// Reads a character file (docs/character-file.md): <c>{"format", "version", "saved", "source": {"name", "guid", "level", "commit"}, "notCarried": [...], "sheet": {"level", "totalXp", "availableXp", "skillCredits",
    /// "attributes": [{"id", "init", "ranks", "spent"}], "vitals": [...], "skills": [{"id", "class", "init", "ranks", "spent"}], "spells": [...], "augmentations": {"int 326": 1}}, "items": [{"guid", "wcid", "type", "name", "where",
    /// "container", "slot", "pack", "order", "spells": ["id probability"], "rows": {"int 5": "150"}}]}</c>, and the load's own <c>load.createdWithBuffBot</c> when the launcher has added it. A field that is missing throws by name.
    /// </summary>
    /// <param name="json">The file's text.</param>
    public static DoraCopySheet Parse(string json)
    {
        try
        {
            return Read(json);
        }
        catch (InvalidOperationException e)
        {
            throw new FormatException("the character file has a value of another kind than its format has there: " + e.Message, e);
        }
    }

    private static DoraCopySheet Read(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        JsonElement Need(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v : throw new FormatException($"the character file has no \"{name}\"");
        IEnumerable<JsonElement> Each(JsonElement e, string name) => Need(e, name).EnumerateArray();
        if (Need(root, "format").GetString() != FileFormat)
        {
            throw new FormatException($"the file is not a {FileFormat} file");
        }

        if (Need(root, "version").GetInt32() != FileVersion)
        {
            throw new FormatException($"the character file is version {Need(root, "version").GetInt32()}; this reader takes version {FileVersion}");
        }

        var source = Need(root, "source");
        var sheet = Need(root, "sheet");
        DoraCopyStat Stat(JsonElement e) => new(
            Need(e, "id").GetUInt32(), e.TryGetProperty("init", out var i) ? i.GetUInt32() : 0, Need(e, "ranks").GetInt32(), Need(e, "spent").GetUInt32(), e.TryGetProperty("class", out var k) ? k.GetUInt32() : 0);
        var items = Each(root, "items").Select(ParseItem).ToArray();
        return new DoraCopySheet(
            Need(source, "name").GetString() ?? string.Empty, Need(source, "guid").GetUInt32(), Need(sheet, "level").GetInt32(), Need(sheet, "totalXp").GetInt64(), Need(sheet, "availableXp").GetInt64(), Need(sheet, "skillCredits").GetInt32())
        {
            Attributes = [.. Each(sheet, "attributes").Select(Stat)],
            Vitals = [.. Each(sheet, "vitals").Select(Stat)],
            Skills = [.. Each(sheet, "skills").Select(Stat)],
            Spells = [.. Each(sheet, "spells").Select(s => s.GetUInt32())],
            Items = items,
            Worn = [.. items.Where(i => i.Place == CharacterItemPlace.Worn).Select(i => new DoraCopyItem(i.Guid, i.Wcid, i.Name, i.Slot))],
            Supplies = SuppliesOf(items),
            Carried = CarriedOf(items.Where(i => i.Place != CharacterItemPlace.Worn).Select(i => (i.Wcid, i.Stack))),
            Augmentations = Need(sheet, "augmentations").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt64()),
            Saved = Need(root, "saved").GetString() ?? string.Empty,
            Commit = source.TryGetProperty("commit", out var commit) ? commit.GetString() ?? string.Empty : string.Empty,
            PlaysAs = source.TryGetProperty(DoraGrow.PlaysAs, out var kind) ? kind.GetString() ?? string.Empty : string.Empty,
            SavedLevel = Need(source, "level").GetInt32(),
            SavedFile = root.TryGetProperty(DoraGrow.Block, out var grown) && grown.TryGetProperty(DoraGrow.SavedFile, out var first) ? first.GetString() ?? string.Empty : string.Empty,
            CreatedWithBuffBot = root.TryGetProperty("load", out var load) && load.TryGetProperty("createdWithBuffBot", out var bot) && bot.GetBoolean(),
        };

        CharacterItem ParseItem(JsonElement e)
        {
            var rows = new List<ItemRow>();
            foreach (var p in Need(e, "rows").EnumerateObject())
            {
                var key = p.Name.Split(' ');
                var text = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? string.Empty : p.Value.GetRawText();
                if (key.Length != 2 || !TryKind(key[0], out var kind) || !ushort.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                {
                    throw new FormatException($"an item row of the character file is named '{p.Name}', not '<int|int64|float|bool|string|did|iid> <id>'");
                }

                rows.Add(RowOf(kind, id, text, p.Name));
            }

            foreach (var spell in Need(e, "spells").EnumerateArray())
            {
                var parts = (spell.GetString() ?? string.Empty).Split(' ');
                if (parts.Length != 2 || !ushort.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var probability))
                {
                    throw new FormatException($"an item spell of the character file is '{spell.GetString()}', not '<id> <probability>'");
                }

                rows.Add(new ItemRow(ItemRowKind.Spell, id, Real: probability));
            }

            var where = Need(e, "where").GetString();
            var place = where switch { "worn" => CharacterItemPlace.Worn, "main" => CharacterItemPlace.Main, "pack" => CharacterItemPlace.Pack, _ => throw new FormatException($"an item of the character file is '{where}', not worn, main or pack") };
            return new CharacterItem(
                Need(e, "guid").GetUInt32(), Need(e, "wcid").GetUInt32(), Need(e, "type").GetInt32(), Need(e, "name").GetString() ?? string.Empty, place, Need(e, "container").GetUInt32(), Need(e, "slot").GetUInt32(),
                Need(e, "pack").GetBoolean(), Need(e, "order").GetInt32(), rows);
        }
    }

    private static bool TryKind(string word, out ItemRowKind kind)
    {
        (var found, kind) = word switch
        {
            "int" => (true, ItemRowKind.Int),
            "int64" => (true, ItemRowKind.Int64),
            "float" => (true, ItemRowKind.Float),
            "bool" => (true, ItemRowKind.Bool),
            "string" => (true, ItemRowKind.String),
            "did" => (true, ItemRowKind.Did),
            "iid" => (true, ItemRowKind.Iid),
            _ => (false, ItemRowKind.Int),
        };
        return found;
    }

    private static ItemRow RowOf(ItemRowKind kind, ushort id, string text, string name)
    {
        var c = CultureInfo.InvariantCulture;
        var bad = new FormatException($"the value '{(text.Length > 40 ? text[..40] + "..." : text)}' of the item row '{name}' is not a {kind} value");
        return kind switch
        {
            ItemRowKind.Int => int.TryParse(text, NumberStyles.AllowLeadingSign, c, out var i) ? new ItemRow(kind, id, i) : throw bad,
            ItemRowKind.Int64 => long.TryParse(text, NumberStyles.AllowLeadingSign, c, out var l) ? new ItemRow(kind, id, l) : throw bad,
            ItemRowKind.Bool => text is "0" or "1" ? new ItemRow(kind, id, text == "1" ? 1 : 0) : throw bad,
            ItemRowKind.Did or ItemRowKind.Iid => uint.TryParse(text, NumberStyles.None, c, out var u) ? new ItemRow(kind, id, u) : throw bad,
            ItemRowKind.Float => double.TryParse(text, NumberStyles.Float, c, out var d) && double.IsFinite(d) ? new ItemRow(kind, id, Real: d) : throw bad,
            _ => new ItemRow(kind, id, Text: text),
        };
    }

    /// <summary>
    /// The supply lines of a file's items: the Food (18), Healer (28) and SpellComponent (32) weenie types and a focus (Generic, named 'Foci of ...') she carries, not worn, every stack added; the same rule
    /// tools\lib\CharacterFile.psm1 applies (Get-CharacterFileSupplies; ACE's WeenieType.cs @95ef426d).
    /// </summary>
    /// <param name="items">The file's items.</param>
    public static IReadOnlyList<DoraCopySupply> SuppliesOf(IEnumerable<CharacterItem> items) =>
        [.. items.Where(i => i.Place != CharacterItemPlace.Worn && (i.WeenieType is 18 or 28 or 32 || (i.WeenieType == 1 && i.Name.StartsWith("Foci of ", StringComparison.Ordinal))))
            .GroupBy(i => i.Wcid).OrderBy(g => g.Key).Select(g => new DoraCopySupply(g.Key, g.First().Name, g.Sum(i => i.Stack)))];

    /// <summary>What a list of (weenie, stack) pairs adds up to, per weenie.</summary>
    /// <param name="lines">The pairs.</param>
    public static IReadOnlyDictionary<uint, int> CarriedOf(IEnumerable<(uint Wcid, int Stack)> lines) =>
        lines.GroupBy(l => l.Wcid).ToDictionary(g => g.Key, g => g.Sum(l => l.Stack));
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
    /// What a load does not carry, and why; the build logs it beside the check (the file's own <c>notCarried</c> list says the same, with how much the source held of each). The check compares everything else:
    /// the sheet, the spellbook, every item and its rows.
    /// </summary>
    public static IReadOnlyList<string> Allowed { get; } =
    [
        "her enchantments and her items': each spell runs on its own clock",
        "her name, guid and account",
        "her quest flags and titles: no verb sets either exactly",
        "house ownership, allegiance, friends and options",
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

    /// <summary>The sheet as the rules that read a character take it (<see cref="SkillRules"/>), known and with no enchantment standing.</summary>
    /// <param name="sheet">The sheet.</param>
    internal static PlayerQualities QualitiesOf(DoraCopySheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var q = new PlayerQualities();
        q.Ints[PlayerQualities.LevelProperty] = sheet.Level;
        q.Int64s[PlayerQualities.TotalExperienceProperty] = sheet.TotalXp;
        q.Int64s[PlayerQualities.AvailableExperienceProperty] = sheet.AvailableXp;
        foreach (var a in sheet.Attributes)
        {
            q.Attributes[a.Id] = new AttributeDesc(a.Id, (uint)a.Ranks, a.Init, a.Spent);
        }

        foreach (var v in sheet.Vitals)
        {
            q.Vitals[v.Id] = new VitalDesc(v.Id, (uint)v.Ranks, 0, v.Spent, 0);
        }

        foreach (var s in sheet.Skills)
        {
            q.Skills[s.Id] = new SkillDesc(s.Id, (ushort)s.Ranks, 1, s.Class, s.Spent, s.Init, 0, 0);
        }

        return BuildGrowth.Known(q);
    }

    private static readonly uint[] Maximums = [MageTemplate.MaxHealth, MageTemplate.MaxStamina, MageTemplate.MaxMana];

    /// <summary>The build file a copy is created with: the source's six innate attributes.</summary>
    /// <param name="sheet">The source's sheet.</param>
    /// <param name="role">The source's role, or null for a war mage.</param>
    public static CharacterBuild BuildOf(DoraCopySheet sheet, CharacterRole? role = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        string[] missing = [.. CharacterBuild.AttributeNames.Where(a => sheet.Attributes.All(s => s.Id != a.Id)).Select(a => a.Name), .. Maximums.Where(v => sheet.Vitals.All(s => s.Id != v)).Select(VitalName)];
        if (missing.Length > 0)
        {
            throw new ArgumentException("the copy sheet of " + sheet.Name + " lacks " + string.Join(", ", missing));
        }

        return new CharacterBuild("a copy of " + sheet.Name, sheet.Name, sheet.Attributes.ToDictionary(a => a.Id, a => a.Init)) { Role = role ?? CharacterRole.WarMage };
    }

    /// <summary>
    /// The plan of a copy of <paramref name="sheet"/>. Throws by name for a source no build of hers can copy: an attribute ACE would not create, an augmentation or luminance (no verb grants one:
    /// TODO(dora-copy-augmentations)), or a skill's class the source's role cannot give her: a specialisation is bought at creation, or later by the gems the role names (<see cref="DoraBuildPlan.Gems"/>).
    /// </summary>
    /// <param name="sheet">The source's sheet as last saved.</param>
    /// <param name="creation">Her creation: the one of the source's role (<see cref="DoraBuild.Intent"/> creates her with it).</param>
    /// <param name="attributeCredits">The heritage's attribute credits (the CharGen dat's).</param>
    /// <param name="groundKey">The ground of her run: its home town is her bind.</param>
    /// <param name="role">The source's role, or null for a war mage.</param>
    /// <param name="trainedCost">The heritage's training price for skills learned outside the climber's ordinary credit plan.</param>
    public static DoraBuildPlan Plan(DoraCopySheet sheet, MageTemplate.ClimberCreationPlan creation, uint attributeCredits, string groundKey, CharacterRole? role = null, Func<uint, int>? trainedCost = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(creation);
        var c = CultureInfo.InvariantCulture;
        var build = BuildOf(sheet, role);
        if (build.Invalid(attributeCredits) is { } why)
        {
            throw new ArgumentException($"{sheet.Name}'s innate attributes are not ones ACE would create: {why}");
        }

        var augs = (sheet.Augmentations ?? new Dictionary<string, long>()).Where(a => !(InnateAugmentations.TryGetValue(a.Key, out var innate) && innate == a.Value)).ToArray();
        if (augs.Length > 0)
        {
            throw new ArgumentException($"TODO(dora-copy-augmentations): {sheet.Name} holds {string.Join(", ", augs.Select(a => string.Create(c, $"{a.Key} = {a.Value}")))}, and no verb grants an augmentation or luminance");
        }

        if (creation.Paid.Where(p => sheet.Skills.All(s => s.Id != p.Skill)).Select(p => SkillName(p.Skill)).ToArray() is { Length: > 0 } lacks)
        {
            throw new ArgumentException($"the copy sheet of {sheet.Name} lacks {string.Join(", ", lacks)}, which her creation buys (a saved sheet holds every skill, the untrained ones too)");
        }

        // The kind decides the creation, so a file that names none may only have been read as the wrong kind's.
        var unnamed = sheet.PlaysAs.Length > 0 ? string.Empty : $"; the file does not say what kind of character {sheet.Name} is (source.{DoraGrow.PlaysAs}), and it is read as {(role ?? CharacterRole.WarMage).Title}'s";
        var gems = creation.ByGem.Where(g => creation.ClassOf(g.Skill) != HeadlessCharacter.SpecializedSkill && sheet.Skills.Any(s => s.Id == g.Skill && s.Class == HeadlessCharacter.SpecializedSkill)).ToArray();
        foreach (var skill in sheet.Skills)
        {
            var created = creation.ClassOf(skill.Id);
            if (skill.Class == HeadlessCharacter.SpecializedSkill && created != HeadlessCharacter.SpecializedSkill && gems.All(g => g.Skill != skill.Id))
            {
                var byGem = creation.ByGem.Count == 0 ? string.Empty : $", but {string.Join(", ", creation.ByGem.Select(g => SkillName(g.Skill)))} by a warden's gem";
                throw new ArgumentException($"TODO(dora-copy-specialise): {sheet.Name} has {SkillName(skill.Id)} specialised, and her creation does not specialise it (a specialisation is bought only at creation{byGem}){unnamed}");
            }

            if (created is { } cls && skill.Class < cls)
            {
                throw new ArgumentException($"her creation {(cls == HeadlessCharacter.SpecializedSkill ? "specialises" : "trains")} {SkillName(skill.Id)}, which {sheet.Name} has {(skill.Class == HeadlessCharacter.TrainedSkill ? "trained" : "untrained")}{unnamed}");
            }
        }

        var trained = sheet.Skills.Where(s => s.Class >= HeadlessCharacter.TrainedSkill).ToArray();
        var costs = creation.Unpaid.Where(u => u.WantedClass == HeadlessCharacter.TrainedSkill).Select(u => new CreditLine(u.Skill, u.Cost)).Concat(creation.Last ?? []).GroupBy(l => l.Skill).ToDictionary(g => g.Key, g => g.First().Cost);
        // A saved climber can have trained extra skills after creation, such as Melee Defense following an Alchemy reset.
        // DoraBuildSteps checks each line against the live character before spending any credits.
        var train = new List<CreditLine>();
        foreach (var skill in trained)
        {
            if (creation.ClassOf(skill.Id) is not null)
            {
                continue;
            }

            var price = costs.TryGetValue(skill.Id, out var planned) ? planned : trainedCost?.Invoke(skill.Id);
            if (price is > 0)
            {
                train.Add(new CreditLine(skill.Id, price.Value));
            }
        }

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

        // Her supplies are the file's items, built from their rows (DoraBuildSteps.Next): no line is granted by count.
        return new DoraBuildPlan(build, sheet.Level, sheet.TotalXp, raises, train, [.. sheet.Skills.Where(s => s.Class < HeadlessCharacter.TrainedSkill).Select(s => s.Id)], [], 0, groundKey)
        {
            Spells = [.. sheet.Spells.Distinct()],
            Copy = sheet,
            Spent = spent,
            Gems = gems,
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

        // Everything she carries but wears, by weenie, every stack added (the shard check after the run compares each pack's items in order, with their rows).
        if (source.Carried is { } carriedA && her.Carried is { } carriedB)
        {
            var names = source.Items.GroupBy(i => i.Wcid).ToDictionary(g => g.Key, g => g.First().Name);
            foreach (var wcid in carriedA.Keys.Union(carriedB.Keys).Order())
            {
                Check(string.Create(c, $"carried {names.GetValueOrDefault(wcid, "weenie")} ({wcid})"), carriedA.GetValueOrDefault(wcid), carriedB.GetValueOrDefault(wcid));
            }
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

    /// <summary>Dora as the read model holds her, on the copy's sheet; what she carries is counted by weenie, across her main pack and side packs and the side packs themselves.</summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="items">The file's items: an item whose weenie id the client does not hold (0) is known by its name here.</param>
    public static DoraCopySheet SheetOf(GameState state, IReadOnlyList<CharacterItem> items)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(items);
        var self = state.Self;
        var q = self.Qualities;
        var attributes = CharacterBuild.AttributeNames.Select(a => q.TryGetAttribute(a.Id, out var d) ? new DoraCopyStat(a.Id, d.Start, (int)d.Ranks, d.Experience) : new DoraCopyStat(a.Id, 0, 0, 0)).ToArray();
        var vitals = new[] { MageTemplate.MaxHealth, MageTemplate.MaxStamina, MageTemplate.MaxMana }.Select(id => q.TryGetVital(id, out var v) ? new DoraCopyStat(id, 0, (int)v.Ranks, v.Experience) : new DoraCopyStat(id, 0, 0, 0)).ToArray();
        var skills = q.Skills.Values.Select(s => new DoraCopyStat(s.Id, s.Init, s.Ranks, s.Experience, s.AdvancementClass)).ToArray();
        var inv = self.Inventory;
        var worn = inv.Equipped.Select(e => state.Objects.TryGet(e.Guid, out var o) ? new DoraCopyItem(e.Guid, o.Weenie.WeenieClassId, o.Weenie.Name ?? string.Empty, e.Location) : new DoraCopyItem(e.Guid, 0, string.Empty, e.Location)).ToArray();
        var byName = items.GroupBy(i => i.Name, StringComparer.Ordinal).Where(g => g.Select(i => i.Wcid).Distinct().Count() == 1).ToDictionary(g => g.Key, g => g.First().Wcid, StringComparer.Ordinal);
        var carried = new List<(uint, int)>();
        foreach (var e in inv.Carried)
        {
            if (state.Objects.TryGet(e.Guid, out var o))
            {
                // An item whose weenie id the client does not hold (0) is known by its name: the copy check counted the four foci the mod created as 0 each (cache/dora/b40-ast-copy).
                var wcid = o.Weenie.WeenieClassId is not 0 ? o.Weenie.WeenieClassId : byName.GetValueOrDefault(o.Weenie.Name ?? string.Empty);
                carried.Add((wcid, o.Weenie.StackSize is { } st and > 0 ? st : 1));
            }
        }

        return new DoraCopySheet(self.Name ?? string.Empty, self.Guid, q.Level, q.TotalExperience, q.AvailableExperience, q.AvailableSkillCredits)
        {
            Attributes = attributes,
            Vitals = vitals,
            Skills = skills,
            Spells = [.. self.Spellbook.Spells.Keys],
            Worn = worn,
            Carried = DoraCopySheet.CarriedOf(carried),
        };
    }
}

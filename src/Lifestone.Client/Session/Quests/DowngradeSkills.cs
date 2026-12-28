using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Lifestone.Client.Session.Quests;

/// <summary>What a downgrade quest lowers (<see cref="Quest.Downgrades"/>).</summary>
/// <param name="Skill">ACE's skill id.</param>
/// <param name="Name">The skill's name.</param>
/// <param name="Gem">The Gem of Forgetfulness the warden gives.</param>
/// <param name="Source">Where the warden and the gem come from.</param>
/// <param name="Way">The way into the temple and to the warden.</param>
public sealed record QuestDowngrade(uint Skill, string Name, QuestThing Gem, string Source, DowngradeWay Way) : QuestSkillGem(Skill, Name, Gem, Source)
{
    /// <inheritdoc/>
    public override string Question => DowngradeSkills.Question(Name);

    /// <inheritdoc/>
    public override string Word => "downgrade";
}

/// <summary>One herb the Guardian may ask for: the essence his line names and the herb it is (his category 23 line and the stamp it sets, his category 6 Give of the herb asking that stamp).</summary>
/// <param name="Essence">The word his line names: "Bring me the essence of Yanoi".</param>
/// <param name="Herb">The herb.</param>
public sealed record DowngradeHerb(string Essence, QuestThing Herb);

/// <summary>
/// The way into the Temple of Forgetfulness, which no portal enters (docs/session.md section 80, "Downgrading a skill"): the herbs bought at a vendor; the Guardian, whose use names one of them at random and whose give of
/// that herb casts the teleport into the temple; the Inner Sanctum portal from that drop to the wardens' rooms.
/// </summary>
/// <param name="Vendor">The vendor who sells every herb.</param>
/// <param name="VendorStop">Where she stands at his counter.</param>
/// <param name="HerbPrice">One herb's price at that vendor, in pyreals.</param>
/// <param name="Guardian">The Guardian of the Temple of Forgetfulness.</param>
/// <param name="GuardianAt">Where he stands.</param>
/// <param name="MinLevel">The lowest level he lets through.</param>
/// <param name="Ask">The start of his line naming the herb.</param>
/// <param name="TooYoung">The start of his line under <paramref name="MinLevel"/>.</param>
/// <param name="Wrong">The start of his line for a herb he did not ask for.</param>
/// <param name="Accepted">The start of his line before the teleport.</param>
/// <param name="Drop">Where his teleport puts her.</param>
/// <param name="Sanctum">The Inner Sanctum portal.</param>
/// <param name="SanctumAt">Where it stands.</param>
/// <param name="SanctumDrop">Where it puts her.</param>
/// <param name="Herbs">The herbs he may ask for.</param>
/// <param name="Source">Where these facts come from.</param>
public sealed record DowngradeWay(QuestThing Vendor, QuestPlace VendorStop, int HerbPrice, QuestThing Guardian, QuestPlace GuardianAt, int MinLevel, string Ask, string TooYoung, string Wrong, string Accepted, QuestPlace Drop,
    QuestThing Sanctum, QuestPlace SanctumAt, QuestPlace SanctumDrop, IReadOnlyList<DowngradeHerb> Herbs, string Source)
{
    /// <summary>The herb his line names, or null when the line names none of <see cref="Herbs"/>.</summary>
    /// <param name="line">His line.</param>
    public DowngradeHerb? Named(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var at = line.IndexOf(Ask, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var word = line[(at + Ask.Length)..].Split(' ', 2)[0];
        return Herbs.FirstOrDefault(h => string.Equals(h.Essence, word, StringComparison.Ordinal));
    }
}

/// <summary>One skill's warden and gem in the Temple of Forgetfulness.</summary>
/// <param name="Skill">ACE's skill id (the gem's SkillToBeAltered, PropertyInt 186).</param>
/// <param name="Warden">The warden.</param>
/// <param name="At">Where he stands.</param>
/// <param name="Gem">The gem his use gives.</param>
public sealed record DowngradeRow(uint Skill, QuestThing Warden, QuestPlace At, QuestThing Gem);

/// <summary>
/// The on-demand quests that lower one skill one step each, <c>downgrade-&lt;skill&gt;</c>, made from one template over the embedded <c>downgrade-skills.json</c> (a read-only SELECT of the wardens, their cells and the gems they
/// give; docs/session.md section 80, "Downgrading a skill"). The steps are kinds the station already runs: the way into the temple (<see cref="DowngradeWay"/>), then go to the warden, talk to him (his use gives the gem, his category 7
/// and 12 emotes; his weekly limit answers "It has not yet been ..."), use the gem, answer its question yes. ACE: <c>SkillAlterationDevice.ActOnUse</c> asks <c>Confirmation_AlterSkill</c>; then a specialised skill goes to trained (<c>Player.UnspecializeSkill</c>, the SkillTable's
/// specialised less trained cost back) and a trained one to untrained (<c>Player.UntrainSkill</c>, its trained cost back); either refunds all the experience spent on it and sets its ranks to 0 (<c>Player_Skills.cs</c>).
/// </summary>
public static class DowngradeSkills
{
    /// <summary>The key prefix of the downgrade quests.</summary>
    public const string KeyPrefix = "downgrade-";

    /// <summary>ACE's <c>Player.AlwaysTrained</c> (<c>Player_Skills.cs</c>): Arcane Lore, Jump, Loyalty, Magic Defense, Run and Salvaging. A gem keeps them trained and only refunds their experience.</summary>
    public static IReadOnlyList<uint> AlwaysTrained { get; } = [14, 22, 36, 15, 24, 40];

    /// <summary>
    /// ACE's <c>Player.AugSpecSkills</c> with their augmentation's PropertyInt (<c>IsSkillSpecializedViaAugmentation</c>; <c>PropertyInt.cs</c> 224 to 228): specialised by the augmentation, a gem refunds only the experience and the skill
    /// stays specialised.
    /// </summary>
    public static IReadOnlyDictionary<uint, uint> AugmentationOf { get; } = new Dictionary<uint, uint> { [40] = 224, [18] = 225, [29] = 226, [30] = 227, [28] = 228 };

    private static readonly Lazy<(IReadOnlyList<DowngradeRow> Rows, string Source, string Offer, string Wait, string Temple, DowngradeWay Way)> Loaded = new(Load);

    private static readonly Lazy<IReadOnlyList<Quest>> QuestsLazy = new(() => [.. Rows.Select(Of)]);

    /// <summary>Every warden and gem, by skill id.</summary>
    public static IReadOnlyList<DowngradeRow> Rows => Loaded.Value.Rows;

    /// <summary>Where the table comes from.</summary>
    public static string Source => Loaded.Value.Source;

    /// <summary>The start of a warden's line when he gives a gem.</summary>
    public static string Offer => Loaded.Value.Offer;

    /// <summary>The start of a warden's line when his weekly limit refuses her.</summary>
    public static string Wait => Loaded.Value.Wait;

    /// <summary>The temple's name.</summary>
    public static string Temple => Loaded.Value.Temple;

    /// <summary>The way into the temple.</summary>
    public static DowngradeWay Way => Loaded.Value.Way;

    /// <summary>The downgrade quests, one per skill of the table, in skill order.</summary>
    public static IReadOnlyList<Quest> Quests => QuestsLazy.Value;

    /// <summary>A skill's name as the character panel writes it (and ACE's <c>Skill.ToSentence</c>, the same for every skill of the table).</summary>
    /// <param name="skill">ACE's skill id.</param>
    public static string SkillName(uint skill) => RetailUi.Panels.GameExaminePanel.SkillName((int)skill);

    /// <summary>The downgrade quest's key for <paramref name="skill"/>: <c>downgrade-item-enchantment</c>.</summary>
    /// <param name="skill">ACE's skill id.</param>
    public static string KeyOf(uint skill) => KeyPrefix + SkillName(skill).ToLowerInvariant().Replace(' ', '-');

    /// <summary>The start of the gem's question the confirm step answers (<c>SkillAlterationDevice.ActOnUse</c>: "This action will lower your X skill from specialized to trained" or "from trained to untrained").</summary>
    /// <param name="name">The skill's name.</param>
    public static string Question(string name) => $"lower your {name} skill from ";

    /// <summary>The downgrade quest of one row, by the temple's way (<see cref="Way"/>).</summary>
    /// <param name="row">The row.</param>
    public static Quest Of(DowngradeRow row) => Of(row, Way);

    /// <summary>
    /// The downgrade quest of one row by <paramref name="way"/>: go to the herb vendor and buy each herb the Guardian may ask for that she does not hold (a held herb is not bought, and the go is not made when she holds them all);
    /// go to the Guardian and talk (his line names the herb); give him that herb (his teleport puts her in the temple); walk to the Inner Sanctum and use it; then the warden's steps: go, talk (the gem), use the gem, confirm.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="way">The way into the temple.</param>
    public static Quest Of(DowngradeRow row, DowngradeWay way)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(way);
        var name = SkillName(row.Skill);
        var none = new QuestExpect(null, null, null);
        var steps = new List<QuestStep>
        {
            new() { Index = 0, Kind = QuestStepKind.Go, What = $"to {way.Vendor.Name} for the herbs", Place = way.VendorStop, Target = way.Vendor, Item = null, Expect = none, Source = way.Source, Todo = null },
        };
        foreach (var herb in way.Herbs)
        {
            steps.Add(new() { Index = steps.Count, Kind = QuestStepKind.Buy, What = $"{herb.Herb.Name}, in case the Guardian asks for it", Place = null, Target = way.Vendor, Item = herb.Herb, Expect = none, Source = way.Source, Todo = null, Count = 1 });
        }

        steps.Add(new() { Index = steps.Count, Kind = QuestStepKind.Go, What = $"to the {way.Guardian.Name}", Place = way.GuardianAt, Target = way.Guardian, Item = null, Expect = none, Source = way.Source, Todo = null });
        steps.Add(new() { Index = steps.Count, Kind = QuestStepKind.Talk, What = $"the {way.Guardian.Name} names his herb", Place = null, Target = way.Guardian, Item = null, Expect = new QuestExpect(way.Ask, null, null), Source = way.Source, Todo = null, WaitReply = way.TooYoung });
        steps.Add(new() { Index = steps.Count, Kind = QuestStepKind.Give, What = $"the herb he named, for his way into {Temple}", Place = way.Drop, Target = way.Guardian, Item = null, Expect = new QuestExpect(way.Accepted, null, null), Source = way.Source, Todo = null, FailReply = way.Wrong });
        steps.Add(new() { Index = steps.Count, Kind = QuestStepKind.Go, What = $"to the {way.Sanctum.Name}", Place = way.SanctumAt, Target = way.Sanctum, Item = null, Expect = none, Source = way.Source, Todo = null });
        steps.Add(new() { Index = steps.Count, Kind = QuestStepKind.Use, What = $"the {way.Sanctum.Name}", Place = way.SanctumDrop, Target = way.Sanctum, Item = null, Expect = none, Source = way.Source, Todo = null });
        steps.Add(new() { Index = steps.Count, Kind = QuestStepKind.Go, What = $"to the {row.Warden.Name}", Place = row.At, Target = row.Warden, Item = null, Expect = none, Source = Source, Todo = null });
        steps.Add(new()
        {
            Index = steps.Count, Kind = QuestStepKind.Talk, What = $"the {row.Warden.Name} gives the gem", Place = null, Target = row.Warden, Item = null, Expect = new QuestExpect(Offer, null, row.Gem), Source = Source, Todo = null,
            WaitReply = Wait,
        });
        steps.Add(new() { Index = steps.Count, Kind = QuestStepKind.Use, What = $"the {row.Gem.Name}", Place = null, Target = row.Gem, Item = null, Expect = none, Source = Source, Todo = null });
        steps.Add(new() { Index = steps.Count, Kind = QuestStepKind.Confirm, What = $"yes to lowering {name} one step", Place = null, Target = null, Item = null, Expect = new QuestExpect(Question(name), null, null), Source = Source, Todo = null, Answer = true });
        return new Quest
        {
            Key = KeyOf(row.Skill), Name = "Downgrade " + name, Giver = row.Warden, Start = row.At, Steps = steps, Done = new QuestDone(null, null, null), TimerSeconds = null, Sources = [Source, way.Source],
            Downgrades = new QuestDowngrade(row.Skill, name, row.Gem, Source, way),
        };
    }

    private static (IReadOnlyList<DowngradeRow>, string, string, string, string, DowngradeWay) Load()
    {
        const string resource = "Lifestone.Client.Session.Quests.downgrade-skills.json";
        using var stream = typeof(DowngradeSkills).Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"the downgrade table {resource} is not embedded (Lifestone.Client.csproj)");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var rows = WardenRows(root, static (skill, warden, at, gem) => new DowngradeRow(skill, warden, at, gem));
        var temple = root.GetProperty("temple").GetProperty("name").GetString()!;
        return (rows, root.GetProperty("source").GetString()!, root.GetProperty("offer").GetString()!, root.GetProperty("wait").GetString()!, temple, WayOf(root.GetProperty("way"), temple));
    }

    /// <summary>The wardens of a table's <c>skills</c>, each with the place he stands at and the gem he gives.</summary>
    /// <typeparam name="T">The table's row.</typeparam>
    /// <param name="root">The table.</param>
    /// <param name="row">A row from its skill, warden, place and gem.</param>
    internal static IReadOnlyList<T> WardenRows<T>(JsonElement root, Func<uint, QuestThing, QuestPlace, QuestThing, T> row) =>
    [
        .. root.GetProperty("skills").EnumerateArray().Select(s =>
        {
            var warden = ThingOf(s.GetProperty("warden"));
            return row(s.GetProperty("skill").GetUInt32(), warden, PlaceOf(s.GetProperty("warden"), "beside the " + warden.Name), ThingOf(s.GetProperty("gem")));
        }),
    ];

    private static uint Hex(JsonElement e) => uint.Parse(e.GetString()!.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

    private static QuestPlace PlaceOf(JsonElement e, string name)
    {
        var p = e.GetProperty("point").EnumerateArray().Select(v => (float)v.GetDouble()).ToArray();
        return new QuestPlace(Hex(e.GetProperty("cell")), new Vector3(p[0], p[1], p[2]), name);
    }

    private static QuestThing ThingOf(JsonElement e) => new(e.GetProperty("wcid").GetUInt32(), e.GetProperty("name").GetString()!);

    private static DowngradeWay WayOf(JsonElement w, string temple)
    {
        var vendor = w.GetProperty("vendor");
        var guardian = w.GetProperty("guardian");
        var sanctum = w.GetProperty("sanctum");
        var (v, g, gate) = (ThingOf(vendor), ThingOf(guardian), ThingOf(sanctum));
        return new DowngradeWay(
            v, PlaceOf(vendor, "at " + v.Name + "'s counter"), w.GetProperty("herb_price").GetInt32(),
            g, PlaceOf(guardian, "beside the " + g.Name), guardian.GetProperty("min_level").GetInt32(),
            guardian.GetProperty("ask").GetString()!, guardian.GetProperty("too_young").GetString()!, guardian.GetProperty("wrong").GetString()!, guardian.GetProperty("accepted").GetString()!,
            PlaceOf(w.GetProperty("drop"), "inside " + temple),
            gate, PlaceOf(sanctum, "at the " + gate.Name), PlaceOf(sanctum.GetProperty("drop"), "past the " + gate.Name),
            [.. w.GetProperty("herbs").EnumerateArray().Select(h => new DowngradeHerb(h.GetProperty("essence").GetString()!, ThingOf(h)))],
            w.GetProperty("source").GetString()!);
    }
}

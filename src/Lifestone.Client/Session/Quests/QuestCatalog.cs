using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Quests;

/// <summary>A quest file that cannot load: the file and the field's JSON path are named (M6 DoD 7, D26; the loudness of D43's grounds).</summary>
public sealed class QuestFileException : Exception
{
    /// <summary>A quest file error.</summary>
    /// <param name="file">The quest's file name.</param>
    /// <param name="path">The field's JSON path (for example <c>$.steps[2].item.wcid</c>).</param>
    /// <param name="problem">What is wrong.</param>
    public QuestFileException(string file, string path, string problem)
        : base($"quest file {file}: {path} {problem}")
    {
        File = file;
        JsonPath = path;
    }

    /// <summary>The quest's file name.</summary>
    public string File { get; }

    /// <summary>The field's JSON path.</summary>
    public string JsonPath { get; }
}

/// <summary>
/// The quests (M6 DoD 7, D26: a shape is code, a quest is a file): every file embedded under <c>Session/Quests/quests/</c>, read once
/// with <c>System.Text.Json</c> (the BCL; no package), as strictly as <see cref="Grounds.GroundCatalog"/>. A missing field, a field the
/// quest shape does not have, a duplicated field, a wrong type or an out-of-range value fails at load with a <see cref="QuestFileException"/>
/// naming the file and the field's JSON path; so does a step kind of the vocabulary not yet implemented (<c>not yet (item n)</c>, <see cref="QuestStepKinds"/>)
/// and a step whose kind's fields are not there. <see cref="Get"/> of an unknown key throws, naming it.
/// </summary>
/// <remarks>
/// The format: every field is required and appears once, except the optional ones named here; <c>null</c> is a value where the record allows it (a
/// step's <c>place</c>, <c>target</c>, <c>item</c>, <c>todo</c>, an expectation's fields, a thing's <c>wcid</c>, a place's <c>point</c>, the quest's
/// <c>giver</c> and <c>timer_seconds</c>). Cells are hex strings (<c>"0x86020169"</c>); weenie class ids are numbers; a point is
/// <c>[x, y, z]</c>. A null wcid, or a talk, use or give without a check, needs the step's <c>todo</c>, a <c>TODO(name): ...</c>.
/// Optional (item 5, Q1): a step's <c>count</c> (a whole number above 0: kill, hunt-until, buy), <c>ground</c> (a key <see cref="Grounds.GroundCatalog"/>
/// knows: kill, hunt-until; a kill step with none carries a todo naming why), <c>counts</c> (a kill step's other counted kinds, <c>[{wcid, name}]</c>), <c>spell</c> (a spell id above 0: recall) and <c>answer</c> (<c>"yes"</c> or <c>"no"</c>: confirm), each refused by its path
/// on a kind that does not use it and never null when present; the quest's <c>level</c> <c>{min, max}</c> (max null for no top) and <c>experience</c>
/// <c>{amount, kind, max, percent, source}</c> (<see cref="QuestExperience"/>), null when absent. Optional (M6 5 F1): a talk step's <c>armed_reply</c> (a task already armed: accepted as the arm) and
/// <c>wait_reply</c> (a task on its timer: the station stops <c>talk:on-timer</c>), refused on the other kinds. Optional (item 8): a combine's or an apply's <c>count</c> (the repeats), <c>fail_item</c> (<c>{wcid, name}</c>, never null when present) and
/// <c>fail_reply</c> (the recipe row's whole fail line), the last two refused on the other kinds; an apply needs <c>fail_reply</c>, and a <c>fail_item</c> needs it too (the field rules are on <see cref="QuestStep"/>). Optional (item 8, D118): the quest's <c>ladder</c> <c>{from_level, before_level, once}</c> (<see cref="QuestLadder"/>: all three required, <c>before_level</c> above <c>from_level</c>), null when absent. Optional: the quest's <c>hunt</c> <c>{landblock, hold_before_step, idle_seconds, source}</c> (<see cref="QuestHunt"/>: a hold needs the
/// quest's <c>ladder</c> and <c>experience</c> and its <c>idle_seconds</c>; no hold, no <c>idle_seconds</c>), null when absent. M6 0's optional <c>carry</c> and M6 2's <c>returns</c> stay.
/// Optional: the quest's <c>needs_skill</c> <c>{skill, at_least, source}</c> (<see cref="QuestSkillNeed"/>) and <c>timed_part</c> <c>{from_step, to_step, seconds, source}</c> (<see cref="QuestTimedPart"/>); a use step's <c>opens</c>
/// <c>{door, seconds, source}</c> (<see cref="QuestOpens"/>; never on the last step). The <c>unlock</c> kind needs its target by wcid and names no item. A thing's optional <c>guid</c> (<c>"0x701F50E4"</c>, beside its wcid) is
/// the placed object's landblock_instance guid, which ACE keeps as its world guid (<c>WorldObjectFactory.CreateNewWorldObjects</c>): the step acts on that object, never on the nearest of its class.
/// Optional: the done's <c>reward_line</c> (true or false; true needs a fixed <c>experience</c>, <see cref="QuestDone.RewardLine"/>), a done reply's <see cref="QuestDone.Her"/>, and the quest's <c>route</c>, the route
/// check's leg list, kept as data.
/// Optional: the quest's <c>for</c> <c>{attack, skills, source}</c> (<see cref="QuestFor"/>: whom the quest is for; <c>attack</c>, <c>skills</c> or both), and the ladder's <c>wield</c> <c>{wcid, skill, base, level}</c>
/// (<see cref="QuestWield"/>: <c>skill</c> with <c>base</c>, <c>level</c>, or all of them).
/// An entry of <c>steps</c> may be <c>{steps_of, from_step, to_step}</c> in place of a step: the steps of another quest's file, both ends in, counted from 0 (<c>atlan-sword.json</c> shares the wand's walks and combines).
/// Optional: a recall step's <c>home</c> (<c>true</c> alone, <see cref="QuestStep.Home"/>).
/// </remarks>
public static class QuestCatalog
{
    /// <summary>The logical-name prefix of the embedded quest files (Lifestone.Client.csproj).</summary>
    internal const string ResourcePrefix = "Lifestone.Client.Session.Quests.quests.";

    private static readonly Lazy<IReadOnlyList<Quest>> Loaded = new(LoadAll);

    private static readonly ConditionalWeakTable<CharacterRole, Lazy<QuestList>> Lists = [];

    /// <summary>
    /// Every quest, in key order, whoever it is for. Read it for what the files know of things and places. What a character may run, be told or be shown is <see cref="For"/>.
    /// </summary>
    public static IReadOnlyList<Quest> All => Loaded.Value;

    private static readonly Lazy<IReadOnlyList<Quest>> InCitedOrder = new(() => [.. All.OrderBy(q => q.SharesSteps)]);

    /// <summary><see cref="All"/> for a line that cites a quest file: a file that shares another's steps (<c>steps_of</c>) comes after the rest, so what two files share is cited where it is written.</summary>
    public static IReadOnlyList<Quest> AllCited => InCitedOrder.Value;

    /// <summary>The quests a character of <paramref name="role"/> is given (<see cref="QuestOffer"/>), in <see cref="All"/>'s order.</summary>
    public static IReadOnlyList<Quest> For(CharacterRole role) => ListOf(role).Offered;

    /// <summary>The quests a character of <paramref name="role"/> is not given, each with its reason (<see cref="QuestOffer.WhyNot"/>).</summary>
    public static IReadOnlyList<(Quest Quest, string Why)> NotFor(CharacterRole role) => ListOf(role).LeftOut;

    /// <summary>Why the quest <paramref name="key"/> is refused to a character of <paramref name="role"/> whoever asks for it, or null: it is one of the character's, or no quest has the key.</summary>
    public static string? WhyNotFor(string key, CharacterRole role) =>
        NotFor(role).FirstOrDefault(n => string.Equals(n.Quest.Key, key, StringComparison.Ordinal)) is { Why: { } why } ? $"{NotOfferedToken}: {key} is no quest for {role.Title}: {why}" : null;

    /// <summary>The token that begins <see cref="WhyNotFor"/>.</summary>
    public const string NotOfferedToken = "not-offered";

    /// <summary>
    /// Why a character of <paramref name="role"/> does not start its quest <paramref name="key"/> by itself, or null: the quest only fetches what others take (<see cref="QuestOffer.TakersOf"/>), and the character is given none of
    /// those. An order and the villa still run it.
    /// </summary>
    public static string? NoUseFor(string key, CharacterRole role)
    {
        ArgumentNullException.ThrowIfNull(key);
        return ListOf(role).NoUse.GetValueOrDefault(key);
    }

    /// <summary>The token that begins <see cref="NoUseFor"/>.</summary>
    public const string NoUseToken = "no-use";


    /// <summary>The locked doors the quests of <paramref name="role"/> name (<see cref="Quest.LockedDoors"/>), by the door's id.</summary>
    public static IReadOnlyDictionary<uint, LockedDoor> LockedDoors(CharacterRole role) => ListOf(role).LockedDoors;

    private static QuestList ListOf(CharacterRole role)
    {
        ArgumentNullException.ThrowIfNull(role);
        return Lists.GetValue(role, static r => new Lazy<QuestList>(() =>
        {
            var judged = All.Select(q => (Quest: q, Why: QuestOffer.WhyNot(q, r))).ToList();
            var offered = judged.Where(j => j.Why is null).Select(j => j.Quest).ToList();
            var leftOut = judged.Where(j => j.Why is not null).Select(j => (j.Quest, Why: j.Why!)).ToList();
            var noUse = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var quest in offered)
            {
                var takers = QuestOffer.TakersOf(quest, All);
                if (takers.Count > 0 && takers.All(t => leftOut.Exists(n => n.Quest.Key == t.Key)))
                {
                    noUse[quest.Key] = $"{NoUseToken}: {quest.Key} only fetches the {quest.Done.Item!.Name}, and {r.Title} is given no quest that takes it ({string.Join(", ", takers.Select(t => t.Key))})";
                }
            }

            return new QuestList(offered, leftOut, noUse);
        })).Value;
    }

    private sealed record QuestList(IReadOnlyList<Quest> Offered, IReadOnlyList<(Quest Quest, string Why)> LeftOut, IReadOnlyDictionary<string, string> NoUse)
    {
        public IReadOnlyDictionary<uint, LockedDoor> LockedDoors { get; } = Offered.SelectMany(q => q.LockedDoors).GroupBy(d => d.Guid).ToDictionary(g => g.Key, g => g.First());
    }

    /// <summary>The quest of <paramref name="key"/>: one of <see cref="All"/>, or an errand of the credit plan's (<see cref="SpecializeSkills.Find"/>).</summary>
    /// <param name="key">The quest's key (its file name without <c>.json</c>).</param>
    /// <exception cref="KeyNotFoundException">No quest has the key.</exception>
    public static Quest Get(string key)
    {
        foreach (var q in All)
        {
            if (string.Equals(q.Key, key, StringComparison.Ordinal))
            {
                return q;
            }
        }

        if (SpecializeSkills.Find(key) is { } errand)
        {
            return errand;
        }

        throw new KeyNotFoundException($"no quest file '{key}' (known: {string.Join(", ", All.Select(q => q.Key))})");
    }

    /// <summary>The embedded text of a quest file (the key plus <c>.json</c>), or null.</summary>
    /// <param name="file">The file name.</param>
    internal static string? ResourceText(string file)
    {
        using var stream = typeof(QuestCatalog).Assembly.GetManifestResourceStream(ResourcePrefix + file);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Reads one quest file; throws <see cref="QuestFileException"/> on any error.</summary>
    /// <param name="file">The file name (the key plus <c>.json</c>), for the messages and the key check.</param>
    /// <param name="json">The file's text.</param>
    internal static Quest Parse(string file, string json) => Parse(file, json, shared: false);

    private static Quest Parse(string file, string json, bool shared)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        }
        catch (JsonException e)
        {
            throw new QuestFileException(file, "$", $"is not JSON: {e.Message}");
        }

        using (doc)
        {
            return new Reader(file, shared).Quest(doc.RootElement);
        }
    }

    private static IReadOnlyList<Quest> LoadAll()
    {
        var assembly = typeof(QuestCatalog).Assembly;
        var quests = new List<Quest>();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            var file = name[ResourcePrefix.Length..];
            quests.Add(Parse(file, ResourceText(file)!));
        }

        if (quests.Count == 0)
        {
            throw new InvalidOperationException($"no quest file is embedded (resource prefix {ResourcePrefix}; Lifestone.Client.csproj)");
        }

        foreach (var downgrade in DowngradeSkills.Quests)
        {
            if (quests.Any(q => q.Key == downgrade.Key))
            {
                throw new InvalidOperationException($"the quest file {downgrade.Key}.json takes a key the downgrade template makes (DowngradeSkills)");
            }

            quests.Add(downgrade); // one on-demand quest per skill, from the template over downgrade-skills.json
        }

        return quests.AsReadOnly();
    }

    /// <summary>A JSON object being read: takes fields by name and, at <see cref="End"/>, fails on a field it did not take.</summary>
    private sealed class Section
    {
        private readonly Reader _reader;
        private readonly JsonElement _element;
        private readonly HashSet<string> _taken = new(StringComparer.Ordinal);

        public Section(Reader reader, JsonElement element, string path)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw reader.Fail(path, $"is {element.ValueKind}, not an object");
            }

            _reader = reader;
            _element = element;
            Path = path;
        }

        public string Path { get; }

        public JsonElement Take(string name)
        {
            _taken.Add(name);
            var found = false;
            var value = default(JsonElement);
            foreach (var p in _element.EnumerateObject())
            {
                if (p.NameEquals(name))
                {
                    if (found)
                    {
                        throw _reader.Fail($"{Path}.{name}", "appears twice");
                    }

                    found = true;
                    value = p.Value;
                }
            }

            if (!found)
            {
                throw _reader.Fail($"{Path}.{name}", "is missing (a required field)");
            }

            return value;
        }

        public bool IsNull(string name) => Take(name).ValueKind == JsonValueKind.Null;

        /// <summary>The field when the file has it, else null (an optional field, M6 0 F8: a file written before it need not name it).</summary>
        public JsonElement? TakeOptional(string name)
        {
            foreach (var p in _element.EnumerateObject())
            {
                if (p.NameEquals(name))
                {
                    return Take(name);
                }
            }

            return null;
        }

        public void End()
        {
            foreach (var p in _element.EnumerateObject())
            {
                if (!_taken.Contains(p.Name))
                {
                    throw _reader.Fail($"{Path}.{p.Name}", "is not a field of the quest file (unknown field)");
                }
            }
        }

        public string Text(string name) => _reader.Text(Take(name), $"{Path}.{name}");

        public string? OptionalText(string name) => IsNull(name) ? null : Text(name);

        public Section Object(string name) => new(_reader, Take(name), $"{Path}.{name}");

        public Section? OptionalObject(string name) => IsNull(name) ? null : Object(name);
    }

    /// <param name="file">The file's name, for the messages.</param>
    /// <param name="shared">True while another file reads this one for its steps.</param>
    private sealed class Reader(string file, bool shared)
    {
        public QuestFileException Fail(string path, string problem) => new(file, path, problem);

        public string Text(JsonElement e, string path)
        {
            if (e.ValueKind != JsonValueKind.String)
            {
                throw Fail(path, $"is {e.ValueKind}, not a string");
            }

            var s = e.GetString()!;
            if (s.Trim().Length == 0)
            {
                throw Fail(path, "is empty");
            }

            return s;
        }

        public Quest Quest(JsonElement root)
        {
            var q = new Section(this, root, "$");
            var key = q.Text("key");
            var stem = file.EndsWith(".json", StringComparison.Ordinal) ? file[..^5] : file;
            if (!string.Equals(key, stem, StringComparison.Ordinal))
            {
                throw Fail("$.key", $"is '{key}', not the file's name '{stem}'");
            }

            var name = q.Text("name");
            var giver = Thing(q, "giver", nullable: true, todo: null);
            var start = Place(q.Object("start"));
            var stepsElement = q.Take("steps");
            if (stepsElement.ValueKind != JsonValueKind.Array || stepsElement.GetArrayLength() == 0)
            {
                throw Fail("$.steps", "is not a non-empty array");
            }

            var steps = Steps(stepsElement, out var shares);

            var done = Done(q.Object("done"));
            var timer = TimerSeconds(q.Take("timer_seconds"));
            var timerFrom = TimerFrom(q.TakeOptional("timer_from")); // M6 audit: where the timer starts (the tusks: at the pickup)
            var sources = Sources(q.Take("sources"));
            var carry = Carry(q.TakeOptional("carry"));
            _ = q.TakeOptional("returns"); // M6 2 d: the pieces an NPC takes back, read as data by GearReturnTable (Mage/GearReturn.cs), not part of the quest's shape
            _ = q.TakeOptional("armour"); // M6 item 14: the chest's armour set worn in place of the robe, read as data by ArmourSet (Mage/ArmourSet.cs), not part of the quest's shape
            _ = q.TakeOptional("armour_plate_off"); // the plate set, worn by a role that names this block (CharacterRole.ArmourBlock): read as data by ArmourSet
            _ = q.TakeOptional("leather"); // M6 item 14: the leather set bought in the giver's town and worn in the robe's place, read as data by LeatherSet (Mage/LeatherSet.cs)
            _ = q.TakeOptional("route"); // the route check's leg list, read by the world walk's spots --route (docs/dungeon-fit.md, "Routes"); QuestRouteFileTests holds it to the steps
            var level = Level(q.TakeOptional("level"));
            var experience = Experience(q.TakeOptional("experience"));
            var ladder = Ladder(q.TakeOptional("ladder"));
            var hunt = Hunt(q.TakeOptional("hunt"), steps.Count, ladder, experience);
            var needsSkill = NeedsSkill(q.TakeOptional("needs_skill"));
            var whom = For(q.TakeOptional("for"));
            var timedPart = TimedPart(q.TakeOptional("timed_part"), steps.Count);
            var needsExit = NeedsExit(q.TakeOptional("needs_exit"));
            var supply = Supply(q.TakeOptional("supply"), steps);
            var lockedDoors = LockedDoors(q.TakeOptional("locked_doors"));
            var travel = q.TakeOptional("travel")?.GetRawText(); // places and portals only this quest needs, in the travel file's own format: read by TravelRoutes.For
            q.End();
            Require(!done.RewardLine || experience is { Kind: QuestExperienceKind.Fixed }, "$.done.reward_line", "is true with no fixed experience: the reward line is read against the file's fixed amount");
            return new Quest
            {
                Key = key, Name = name, Giver = giver, Start = start, Steps = steps.AsReadOnly(), Done = done, TimerSeconds = timer, Sources = sources, Carry = carry,
                Level = level, Experience = experience, Ladder = ladder, TimerFrom = timerFrom, Hunt = hunt, NeedsSkill = needsSkill, TimedPart = timedPart, Supply = supply, NeedsExit = needsExit, For = whom, SharesSteps = shares,
                LockedDoors = lockedDoors, Travel = travel,
            };
        }

        /// <summary>The file's steps in order, each entry that stands for another file's steps (<c>steps_of</c>) read out into them.</summary>
        private List<QuestStep> Steps(JsonElement array, out bool shares)
        {
            var entries = array.EnumerateArray().Select((e, i) => new Section(this, e, string.Create(CultureInfo.InvariantCulture, $"$.steps[{i}]"))).Select(s => (Section: s, Shared: SharedSteps(s))).ToList();
            shares = entries.Exists(e => e.Shared is not null);
            var total = entries.Sum(e => e.Shared?.Count ?? 1);
            var steps = new List<QuestStep>(total);
            foreach (var (section, shared) in entries)
            {
                if (shared is null)
                {
                    steps.Add(Step(section, steps.Count, total));
                    continue;
                }

                steps.AddRange(shared.Select((step, i) => step with { Index = steps.Count + i }).ToList());
            }

            return steps;
        }

        /// <summary>The steps an entry shares with another quest's file, or null for an entry that is a step of its own. One link only: the other file writes its steps itself.</summary>
        private List<QuestStep>? SharedSteps(Section s)
        {
            if (s.TakeOptional("steps_of") is not { } other)
            {
                return null;
            }

            var key = Text(other, s.Path + ".steps_of");
            Require(!shared, s.Path + ".steps_of", $"is set in a file whose own steps another file shares: {file} writes them itself");
            var text = ResourceText(key + ".json") ?? throw Fail(s.Path + ".steps_of", $"is '{key}', and no quest file has that key");
            var theirs = Parse(key + ".json", text, shared: true).Steps;
            var (from, to) = StepRange(s, theirs.Count);
            s.End();
            return [.. theirs.Skip(from).Take(to - from + 1)];
        }

        /// <summary>An entry's <c>from_step</c> and <c>to_step</c>, both of a file with <paramref name="count"/> steps, counted from 0, the last one in.</summary>
        private (int From, int To) StepRange(Section s, int count)
        {
            var (fromElement, toElement) = (s.Take("from_step"), s.Take("to_step"));
            if (fromElement.ValueKind != JsonValueKind.Number || !fromElement.TryGetInt32(out var from) || from < 0 || from >= count)
            {
                throw Fail(s.Path + ".from_step", string.Create(CultureInfo.InvariantCulture, $"is not a step index of the file (0 to {count - 1})"));
            }

            if (toElement.ValueKind != JsonValueKind.Number || !toElement.TryGetInt32(out var to) || to < from || to >= count)
            {
                throw Fail(s.Path + ".to_step", string.Create(CultureInfo.InvariantCulture, $"is not a step index from {from} (the from_step) to {count - 1}"));
            }

            return (from, to);
        }

        private QuestStep Step(Section s, int index, int stepsTotal)
        {
            var word = s.Text("kind");
            var kind = QuestStepKinds.Parse(word)
                ?? throw Fail($"{s.Path}.kind", $"is '{word}', not a word of the step vocabulary ({string.Join(", ", QuestStepKinds.Words)})");
            if (!QuestStepKinds.IsImplemented(kind))
            {
                throw Fail($"{s.Path}.kind", $"is '{word}': not yet (item {QuestStepKinds.BuiltBy(kind)}); M6 implements only {string.Join(", ", QuestStepKinds.Implemented.Select(QuestStepKinds.Word))} (TODO(m6-quest-step-{word}))");
            }

            var what = s.Text("what");
            var todo = s.OptionalText("todo");
            if (todo is not null && !todo.StartsWith("TODO(", StringComparison.Ordinal))
            {
                throw Fail($"{s.Path}.todo", "is not a named TODO (TODO(name): ...)");
            }

            var placeSection = s.OptionalObject("place");
            var place = placeSection is null ? null : Place(placeSection);
            var target = Thing(s, "target", nullable: true, todo);
            var item = Thing(s, "item", nullable: true, todo);
            var expect = Expect(s.Object("expect"), todo);
            var source = s.Text("source");
            var count = Count(s.TakeOptional("count"), s.Path + ".count");
            var groundFrom = s.TakeOptional("ground_from") is { } fromElement ? Text(fromElement, s.Path + ".ground_from") : null;
            var ground = GroundKey(s.TakeOptional("ground"), s.Path + ".ground", groundFrom, s.Path + ".ground_from");
            var alternate = GroundKey(s.TakeOptional("alternate_ground"), s.Path + ".alternate_ground", null, s.Path + ".ground_from");
            Unused(alternate, kind == QuestStepKind.Kill && ground is not null && ground != alternate, word, s.Path + ".alternate_ground", "alternate_ground", "kill with a different primary ground");
            var huntDepth = Count(s.TakeOptional("hunt_depth"), s.Path + ".hunt_depth");
            var spell = Spell(s.TakeOptional("spell"), s.Path + ".spell");
            var home = s.TakeOptional("home") is { } homeElement ? homeElement.ValueKind == JsonValueKind.True ? true : throw Fail(s.Path + ".home", "is not true: a recall that goes elsewhere names no home") : (bool?)null;
            var answer = Answer(s.TakeOptional("answer"), s.Path + ".answer");
            var armedReply = s.TakeOptional("armed_reply") is { } armedElement ? Text(armedElement, s.Path + ".armed_reply") : null;
            var waitReply = s.TakeOptional("wait_reply") is { } waitElement ? Text(waitElement, s.Path + ".wait_reply") : null;
            var failItem = s.TakeOptional("fail_item") is { } failItemElement ? ThingOf(new Section(this, failItemElement, s.Path + ".fail_item"), todo) : null;
            var failReply = s.TakeOptional("fail_reply") is { } failReplyElement ? Text(failReplyElement, s.Path + ".fail_reply") : null;
            var recipeSkill = Count(s.TakeOptional("skill"), s.Path + ".skill"); // M6 14 (D136): the recipe row's skill and difficulty, both or neither, on a combine or an apply with a roll
            var recipeDifficulty = Count(s.TakeOptional("difficulty"), s.Path + ".difficulty");
            var carriers = Carriers(s.TakeOptional("carriers"), s.Path + ".carriers"); // M6 14 want loot: the creatures whose create list can hold the hunted item, each with its row's shade
            var killRate = KillRate(s.TakeOptional("kill_rate"), s.Path + ".kill_rate");
            var counts = Counted(s.TakeOptional("counts"), s.Path + ".counts", todo);
            var way = Way(s, kind, place);
            var opens = Opens(s.TakeOptional("opens"), s.Path + ".opens", todo);
            var chest = Chest(s.TakeOptional("chest"), s.Path + ".chest");
            var burden = s.TakeOptional("burden") is { } burdenElement ? (burdenElement.ValueKind == JsonValueKind.Number && burdenElement.TryGetInt32(out var b) && b >= 0 ? b : throw Fail(s.Path + ".burden", "is not a burden (a whole number, 0 or more)")) : (int?)null;
            var traps = Traps(s.TakeOptional("traps"), s.Path + ".traps");
            var respawn = Count(s.TakeOptional("respawn_seconds"), s.Path + ".respawn_seconds");
            var round = Count(s.TakeOptional("round_seconds"), s.Path + ".round_seconds");
            s.End();

            // Item 5 (Q1): the new fields only on the kinds that use them (the contract between the slices, cache/m6/5/notes.md).
            Unused(count, kind is QuestStepKind.Kill or QuestStepKind.HuntUntil or QuestStepKind.Buy or QuestStepKind.Combine or QuestStepKind.Apply, word, s.Path + ".count", "count", "kill, hunt-until, buy, combine and apply");
            Unused(ground, kind is QuestStepKind.Kill or QuestStepKind.HuntUntil, word, s.Path + ".ground", "ground", "kill and hunt-until");
            Unused(spell, kind is QuestStepKind.Recall, word, s.Path + ".spell", "spell", "recall");
            Unused(home, kind is QuestStepKind.Recall, word, s.Path + ".home", "home", "recall");
            Unused(answer, kind is QuestStepKind.Confirm, word, s.Path + ".answer", "answer", "confirm");
            Unused(armedReply, kind is QuestStepKind.Talk, word, s.Path + ".armed_reply", "armed_reply", "talk");
            Unused(waitReply, kind is QuestStepKind.Talk, word, s.Path + ".wait_reply", "wait_reply", "talk");
            Unused(failItem, kind is QuestStepKind.Combine or QuestStepKind.Apply, word, s.Path + ".fail_item", "fail_item", "combine and apply");
            Unused(failReply, kind is QuestStepKind.Combine or QuestStepKind.Apply, word, s.Path + ".fail_reply", "fail_reply", "combine and apply");
            Unused(recipeSkill, kind is QuestStepKind.Combine or QuestStepKind.Apply, word, s.Path + ".skill", "skill", "combine and apply");
            Unused(recipeDifficulty, kind is QuestStepKind.Combine or QuestStepKind.Apply, word, s.Path + ".difficulty", "difficulty", "combine and apply");
            Unused(carriers, kind is QuestStepKind.HuntUntil, word, s.Path + ".carriers", "carriers", "hunt-until");
            Unused(killRate, kind is QuestStepKind.HuntUntil, word, s.Path + ".kill_rate", "kill_rate", "hunt-until");
            Unused(counts, kind is QuestStepKind.Kill, word, s.Path + ".counts", "counts", "kill");
            Unused(groundFrom, kind is QuestStepKind.Kill or QuestStepKind.HuntUntil, word, s.Path + ".ground_from", "ground_from", "kill and hunt-until");
            Unused(huntDepth, kind == QuestStepKind.Kill && groundFrom == Grounds.GeneratedGrounds.AutoGroundFrom, word, s.Path + ".hunt_depth", "hunt_depth", "kill on a generated dungeon");
            Unused(opens, kind is QuestStepKind.Use, word, s.Path + ".opens", "opens", "use");
            Unused(chest, kind is QuestStepKind.Use && item is not null, word, s.Path + ".chest", "chest", "a use with a key");
            Unused(burden, kind is QuestStepKind.PickUp && target is not null, word, s.Path + ".burden", "burden", "a pick-up from a container");
            Unused(traps, kind is QuestStepKind.Go or QuestStepKind.Unlock, word, s.Path + ".traps", "traps", "go and unlock");
            Unused(respawn, kind is QuestStepKind.PickUp && target is not null, word, s.Path + ".respawn_seconds", "respawn_seconds", "a pick-up from a creature");
            Unused(round, kind is QuestStepKind.Go && place is not null, word, s.Path + ".round_seconds", "round_seconds", "a go to a place");
            Require(killRate is null || (carriers is not null && carriers.Exists(c => c.Wcid == killRate.Wcid)), s.Path + ".kill_rate.wcid", "names no carrier of the step: the rate is of a creature whose create list gives the item");
            Require((recipeSkill is null) == (recipeDifficulty is null), s.Path + ".skill", "and difficulty come together: a recipe with a roll names both (RecipeManager.HasDifficulty), one with none names neither");

            switch (kind)
            {
                case QuestStepKind.Go:
                    Require(place is not null || target is not null, s.Path, "a go step needs a place or a target");
                    Forbid(item, s.Path + ".item", "a go step carries no item");
                    break;
                case QuestStepKind.Talk:
                    Require(target is not null, s.Path + ".target", "is null: a talk step needs the NPC");
                    Forbid(item, s.Path + ".item", "a talk step carries no item (a give step gives one)");
                    Require(!expect.IsEmpty || todo is not null, s.Path + ".expect", "is empty: a talk step needs a reply or stamp to check, or a todo naming why not");
                    break;
                case QuestStepKind.Use:
                    Require(target is not null, s.Path + ".target", "is null: a use step needs the object used");
                    Require(!expect.IsEmpty || place is not null || opens is not null || todo is not null, s.Path + ".expect", "is empty: a use step needs a check (a reply, stamp, item, arrival place or the door it opens), or a todo naming why not");
                    Require(opens is null || index + 1 < stepsTotal, s.Path + ".opens", "is on the last step: the step after a lever goes through its door");
                    break;
                case QuestStepKind.Give:
                    Require(target is not null, s.Path + ".target", "is null: a give step needs the NPC");
                    Require(item is not null, s.Path + ".item", "is null: a give step needs the item given");
                    Require(!expect.IsEmpty || todo is not null, s.Path + ".expect", "is empty: a give step needs a reply, stamp or item to check, or a todo naming why not");
                    break;
                case QuestStepKind.PickUp:
                    Require(item is not null, s.Path + ".item", "is null: a pick-up step needs the item taken");
                    Forbid(place, s.Path + ".place", "a pick-up step has no place (a go step reaches it)");
                    break;
                case QuestStepKind.Kill:
                    Require(target is not null, s.Path + ".target", "is null: a kill step needs the creature");
                    Require(count is not null, s.Path + ".count", "is missing: a kill step needs how many");
                    Require(ground is not null || todo is not null, s.Path + ".ground", "is missing: a kill step needs the ground profile it hunts, or a todo naming why it has none");
                    Require(counts is null || target is null || counts.TrueForAll(c => c.Wcid != target.Wcid), s.Path + ".counts", "names the step's target: counts lists the other kinds only");
                    Require(expect.Reply is not null, s.Path + ".expect.reply", "is null: a kill step's check is the kill counter's complete text (Your task is complete!)");
                    Forbid(item, s.Path + ".item", "a kill step carries no item (a hunt-until step hunts for one)");
                    Forbid(place, s.Path + ".place", "a kill step hunts its ground (the ground field), not a place");
                    break;
                case QuestStepKind.HuntUntil:
                    Require(item is not null, s.Path + ".item", "is null: a hunt-until step needs the item hunted for");
                    Require(count is not null, s.Path + ".count", "is missing: a hunt-until step needs how many of the item");
                    Require(ground is not null, s.Path + ".ground", "is missing: a hunt-until step needs the ground profile it hunts");
                    Forbid(place, s.Path + ".place", "a hunt-until step hunts its ground (the ground field), not a place");
                    break;
                case QuestStepKind.Buy:
                    Require(target is not null, s.Path + ".target", "is null: a buy step needs the vendor");
                    Require(item is not null, s.Path + ".item", "is null: a buy step needs the item bought");
                    Require(count is not null, s.Path + ".count", "is missing: a buy step needs how many");
                    Forbid(place, s.Path + ".place", "a buy step has no place (a go step reaches the vendor)");
                    break;
                case QuestStepKind.Recall:
                    Require(spell is not null, s.Path + ".spell", "is missing: a recall step needs the spell id");
                    Require(home is null || spell == Fighter.RecallHome.LifestoneRecallSpell, s.Path + ".home", $"is true, and the spell is not Lifestone Recall ({Fighter.RecallHome.LifestoneRecallSpell}): no other goes to the lifestone");
                    Require(place is not null, s.Path + ".place", "is null: a recall step needs the arrival place");
                    Forbid(target, s.Path + ".target", "a recall step acts on no object");
                    Forbid(item, s.Path + ".item", "a recall step carries no item");
                    break;
                case QuestStepKind.Confirm:
                    Require(expect.Reply is not null, s.Path + ".expect.reply", "is null: a confirm step needs the question's text");
                    Require(answer is not null, s.Path + ".answer", "is missing: a confirm step needs its answer (yes or no)");
                    Forbid(target, s.Path + ".target", "a confirm step acts on no object (the step before it asks the question)");
                    Forbid(item, s.Path + ".item", "a confirm step carries no item");
                    Forbid(place, s.Path + ".place", "a confirm step has no place");
                    break;
                case QuestStepKind.Wear:
                    Require(item is not null, s.Path + ".item", "is null: a wear step needs the item worn");
                    Forbid(target, s.Path + ".target", "a wear step acts on no object");
                    Forbid(place, s.Path + ".place", "a wear step has no place");
                    break;
                case QuestStepKind.Unlock:
                    Require(target is not null && target.Wcid is not null, s.Path + ".target", "is null: an unlock step needs the door or chest by wcid");
                    Forbid(item, s.Path + ".item", "an unlock step names no pick: she uses the best she holds (lockpicks.json)");
                    Forbid(expect.Item, s.Path + ".expect.item", "an unlock step's check is the lock, not an item");
                    break;
                case QuestStepKind.Combine:
                case QuestStepKind.Apply:
                    Require(item is not null, s.Path + ".item", $"is null: a {word} step needs the source item");
                    Require(target is not null, s.Path + ".target", $"is null: a {word} step needs the target item");
                    Require(expect.Item is not null, s.Path + ".expect.item", $"is null: a {word} step's check is the result arriving (the items decide: a recipe's two lines can be one text)");
                    Require(expect.Reply is not null, s.Path + ".expect.reply", $"is null: a {word} step needs the recipe's whole success line");
                    Forbid(expect.Stamp, s.Path + ".expect.stamp", $"a {word} step's check is the items, not a stamp");
                    Forbid(place, s.Path + ".place", $"a {word} step has no place (both items are held)");
                    Require(kind != QuestStepKind.Apply || failReply is not null, s.Path + ".fail_reply", "is missing: an apply step may roll, so it names the recipe's whole fail line");
                    Require(failItem is null || failReply is not null, s.Path + ".fail_reply", $"is missing: a {word} step that names a fail result names the fail line too");
                    break;
                default:
                    throw new InvalidOperationException($"TODO(m6-quest-step-{word}): the kind passed the implemented check but has no field rules");
            }

            return new QuestStep
            {
                HuntDepth = huntDepth,
                Index = index, Kind = kind, What = what, Place = place, Target = target, Item = item, Expect = expect, Source = source, Todo = todo,
                Way = way, Opens = opens, Chest = chest, Burden = burden, RespawnSeconds = respawn, RoundSeconds = round, Traps = traps, Count = count, Ground = ground, AlternateGround = alternate, Spell = spell, Home = home == true, Answer = answer, ArmedReply = armedReply, WaitReply = waitReply, FailItem = failItem, FailReply = failReply,
                RecipeSkill = (uint?)recipeSkill, RecipeDifficulty = (uint?)recipeDifficulty, Carriers = carriers, KillRate = killRate, Counts = counts ?? [], GroundFrom = groundFrom,
            };
        }

        /// <summary>M6 8 B2c: a go step's optional <c>way</c>: at least two points, the last one the step's place.</summary>
        private List<QuestPlace>? Way(Section s, QuestStepKind kind, QuestPlace? place)
        {
            if (s.TakeOptional("way") is not { } e)
            {
                return null;
            }

            var path = s.Path + ".way";
            Require(kind == QuestStepKind.Go, path, "is set: only a go step has a way");
            Require(e.ValueKind == JsonValueKind.Array, path, "is not an array");
            var way = new List<QuestPlace>();
            foreach (var point in e.EnumerateArray())
            {
                var section = new Section(this, point, $"{path}[{way.Count}]");
                way.Add(Place(section));
            }

            Require(way.Count >= 2 && place is not null && way[^1].Cell == place.Cell && way[^1].Point == place.Point && way.All(w => w.Point is not null), path, "needs at least two points with a point each, the last the step's place");
            return way;
        }

        /// <summary>A use step's <c>opens</c>: <c>{"door": {wcid, name}, "seconds", "source"}</c>, the seconds above 0.</summary>
        private QuestChest? Chest(JsonElement? e, string path)
        {
            if (e is not { } element)
            {
                return null;
            }

            var section = new Section(this, element, path);
            var seconds = Seconds(section.Take("reset_seconds"), path + ".reset_seconds");
            var source = section.Text("source");
            section.End();
            return new QuestChest(seconds, source);
        }

        private List<QuestTrap>? Traps(JsonElement? e, string path)
        {
            if (e is not { } element)
            {
                return null;
            }

            if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() == 0)
            {
                throw Fail(path, "is not a list of trap plates (at least one)");
            }

            var traps = new List<QuestTrap>();
            var i = 0;
            foreach (var t in element.EnumerateArray())
            {
                var at = $"{path}[{i++}]";
                var section = new Section(this, t, at);
                var plateText = section.Text("plate");
                if (!plateText.StartsWith("0x", StringComparison.Ordinal) || plateText.Length != 10 || !uint.TryParse(plateText.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var plate))
                {
                    throw Fail(at + ".plate", $"is '{plateText}', not a plate's guid (0xXXXXXXXX)");
                }

                var name = section.Text("name");
                var stopText = section.Text("stop");
                var stop = stopText switch
                {
                    "heal" => QuestTrapStop.Heal,
                    "mana" => QuestTrapStop.Mana,
                    "rebuff" => QuestTrapStop.Rebuff,
                    _ => throw Fail(at + ".stop", $"is '{stopText}', not heal, mana or rebuff"),
                };
                var seconds = section.TakeOptional("seconds") is { } se ? Seconds(se, at + ".seconds") : 0;
                var source = section.Text("source");
                section.End();
                traps.Add(new QuestTrap(plate, name, stop, seconds, source));
            }

            return traps;
        }

        private QuestOpens? Opens(JsonElement? e, string path, string? todo)
        {
            if (e is not { } element)
            {
                return null;
            }

            var section = new Section(this, element, path);
            var door = ThingOf(section.Object("door"), todo);
            var seconds = Seconds(section.Take("seconds"), path + ".seconds");
            var source = section.Text("source");
            section.End();
            return new QuestOpens(door, seconds, source);
        }

        /// <summary>The quest's <c>needs_skill</c>: <c>{"skill", "at_least", "source"}</c>, the skill by its name (ids 1 to 54, the examine panel's names) and a required level above 0.</summary>
        private QuestSkillNeed? NeedsSkill(JsonElement? e)
        {
            if (e is not { } element)
            {
                return null;
            }

            var section = new Section(this, element, "$.needs_skill");
            var name = section.Text("skill");
            var atLeast = Count(section.Take("at_least"), "$.needs_skill.at_least")!.Value;
            var source = section.Text("source");
            section.End();
            return new QuestSkillNeed(SkillNamed(name, "$.needs_skill.skill"), name, (uint)atLeast, source);
        }

        private uint SkillNamed(string? name, string path)
        {
            for (var id = 1; id < 55; id++)
            {
                if (string.Equals(RetailUi.Panels.GameExaminePanel.SkillName(id), name, StringComparison.Ordinal))
                {
                    return (uint)id;
                }
            }

            throw Fail(path, $"is '{name}', not a skill's name (as the character panel writes it: Lockpick, Alchemy, ...)");
        }

        /// <summary>The quest's <c>for</c>: <c>{"attack", "skills", "source"}</c>, the attack by its word (<see cref="QuestOffer.AttackWords"/>) and a list of skills by their names, at least one of the two.</summary>
        private QuestFor? For(JsonElement? e)
        {
            if (e is not { } element)
            {
                return null;
            }

            var section = new Section(this, element, "$.for");
            var attackElement = section.TakeOptional("attack");
            var skillsElement = section.TakeOptional("skills");
            var source = section.Text("source");
            section.End();
            Mage.RoleAttack? attack = null;
            if (attackElement is { } word)
            {
                attack = word.ValueKind == JsonValueKind.String && QuestOffer.AttackOf(word.GetString()!) is { } named
                    ? named
                    : throw Fail("$.for.attack", $"is not one of {string.Join(", ", QuestOffer.AttackWords)}");
            }

            var skills = new List<uint>();
            if (skillsElement is { } list)
            {
                Require(list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0, "$.for.skills", "is not a non-empty array");
                foreach (var s in list.EnumerateArray())
                {
                    var path = $"$.for.skills[{skills.Count}]";
                    skills.Add(SkillNamed(s.ValueKind == JsonValueKind.String ? s.GetString() : null, path));
                }
            }

            Require(attack is not null || skills.Count > 0, "$.for", "names no attack and no skill");
            return new QuestFor(attack, skills.AsReadOnly(), source);
        }

        /// <summary>The quest's <c>timed_part</c>: <c>{"from_step", "to_step", "seconds", "source"}</c>, two step indexes in order and the seconds above 0.</summary>
        private QuestTimedPart? TimedPart(JsonElement? e, int stepCount)
        {
            if (e is not { } element)
            {
                return null;
            }

            var section = new Section(this, element, "$.timed_part");
            var (from, to) = StepRange(section, stepCount);
            var seconds = Seconds(section.Take("seconds"), "$.timed_part.seconds");
            var source = section.Text("source");
            section.End();
            return new QuestTimedPart(from, to, seconds, source);
        }

        private double Seconds(JsonElement e, string path) =>
            e.ValueKind == JsonValueKind.Number && double.IsFinite(e.GetDouble()) && e.GetDouble() > 0 ? e.GetDouble() : throw Fail(path, "is not a number of seconds above 0");

        private void Unused(object? value, bool used, string word, string path, string field, string users)
        {
            if (value is not null && !used)
            {
                throw Fail(path, $"is set: a {word} step has no {field} (only {users} use it)");
            }
        }

        private int? Count(JsonElement? e, string path)
        {
            if (e is not { } element)
            {
                return null;
            }

            if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out var count) || count <= 0)
            {
                throw Fail(path, "is not a whole number above 0 (leave the field out on a step without one)");
            }

            return count;
        }

        /// <summary>A kill step's <c>counts</c>: each <c>{"wcid", "name"}</c>, another kind whose kills the task's counter counts, each named once.</summary>
        private List<QuestThing>? Counted(JsonElement? e, string path, string? todo)
        {
            if (e is not { } element)
            {
                return null;
            }

            Require(element.ValueKind == JsonValueKind.Array && element.GetArrayLength() > 0, path, "is not a non-empty array");
            var list = new List<QuestThing>();
            var i = 0;
            foreach (var c in element.EnumerateArray())
            {
                var cp = string.Create(CultureInfo.InvariantCulture, $"{path}[{i++}]");
                var thing = ThingOf(new Section(this, c, cp), todo);
                Require(thing.Wcid is not null && !list.Exists(x => x.Wcid == thing.Wcid), cp + ".wcid", "is null or named twice");
                list.Add(thing);
            }

            return list;
        }

        /// <summary>M6 14 want loot: a hunt-until's <c>carriers</c>: each <c>{"wcid", "shade", "row"}</c>, a creature of the creature table (its name from there), the row's shade in (0, 1] and the create-list row's id.</summary>
        private List<QuestCarrier>? Carriers(JsonElement? e, string path)
        {
            if (e is not { } element)
            {
                return null;
            }

            Require(element.ValueKind == JsonValueKind.Array && element.GetArrayLength() > 0, path, "is not a non-empty array");
            var list = new List<QuestCarrier>();
            var i = 0;
            foreach (var c in element.EnumerateArray())
            {
                var cp = string.Create(CultureInfo.InvariantCulture, $"{path}[{i++}]");
                var section = new Section(this, c, cp);
                var wcidElement = section.Take("wcid");
                var shadeElement = section.Take("shade");
                var rowElement = section.Take("row");
                section.End();
                if (wcidElement.ValueKind != JsonValueKind.Number || !wcidElement.TryGetUInt32(out var wcid) || wcid == 0)
                {
                    throw Fail(cp + ".wcid", "is not a weenie class id (a whole number above 0)");
                }

                var creature = Bestiary.Find(wcid) ?? throw Fail(cp + ".wcid", string.Create(CultureInfo.InvariantCulture, $"{wcid} is no creature weenie of the creature table (creatures.json)"));
                if (shadeElement.ValueKind != JsonValueKind.Number || !shadeElement.TryGetDouble(out var shade) || shade is <= 0 or > 1)
                {
                    throw Fail(cp + ".shade", "is not a create-list shade in (0, 1]");
                }

                if (rowElement.ValueKind != JsonValueKind.Number || !rowElement.TryGetInt32(out var row) || row <= 0)
                {
                    throw Fail(cp + ".row", "is not a create-list row id (a whole number above 0)");
                }

                Require(!list.Exists(x => x.Wcid == wcid), cp + ".wcid", string.Create(CultureInfo.InvariantCulture, $"names {wcid} twice"));
                list.Add(new QuestCarrier(wcid, creature.Identity.Name, shade, row));
            }

            return list;
        }

        /// <summary>M6 14 want loot: a hunt-until's <c>kill_rate</c>: <c>{"wcid", "kills", "minutes", "source"}</c>, the kills of one carrier measured live over the minutes, with where it was measured.</summary>
        private QuestKillRate? KillRate(JsonElement? e, string path)
        {
            if (e is not { } element)
            {
                return null;
            }

            var section = new Section(this, element, path);
            var wcidElement = section.Take("wcid");
            var kills = Count(section.Take("kills"), path + ".kills")!.Value;
            var minutesElement = section.Take("minutes");
            var source = section.Text("source");
            section.End();
            if (wcidElement.ValueKind != JsonValueKind.Number || !wcidElement.TryGetUInt32(out var wcid) || wcid == 0)
            {
                throw Fail(path + ".wcid", "is not a weenie class id (a whole number above 0)");
            }

            if (minutesElement.ValueKind != JsonValueKind.Number || !minutesElement.TryGetDouble(out var minutes) || minutes <= 0)
            {
                throw Fail(path + ".minutes", "is not a number of minutes above 0");
            }

            return new QuestKillRate(wcid, kills, minutes, source);
        }

        private string? GroundKey(JsonElement? e, string path, string? from, string fromPath)
        {
            if (e is not { } element)
            {
                return from is null ? null : throw Fail(fromPath, "is given with no ground");
            }

            var key = Text(element, path);
            if (from is not null && from != Grounds.GeneratedGrounds.AutoGroundFrom)
            {
                throw Fail(fromPath, $"is '{from}', not '{Grounds.GeneratedGrounds.AutoGroundFrom}' (the one maker of a ground outside the catalog)");
            }

            if (Grounds.GroundCatalog.TryGet(key) is null && (from is null || !Grounds.GeneratedGrounds.IsDungeonKey(key)))
            {
                throw Fail(path, from is null
                    ? $"is '{key}', not a ground profile key (known: {string.Join(", ", Grounds.GroundCatalog.All.Select(g => g.Key))}); a ground auto-ground makes names ground_from \"{Grounds.GeneratedGrounds.AutoGroundFrom}\""
                    : $"is '{key}', not a dungeon map's key (<name>-<landblock in four hex digits>) as auto-ground names the grounds it makes");
            }

            return key;
        }

        private uint? Spell(JsonElement? e, string path)
        {
            if (e is not { } element)
            {
                return null;
            }

            if (element.ValueKind != JsonValueKind.Number || !element.TryGetUInt32(out var spell) || spell == 0)
            {
                throw Fail(path, "is not a spell id (a whole number above 0)");
            }

            return spell;
        }

        private bool? Answer(JsonElement? e, string path)
        {
            if (e is not { } element)
            {
                return null;
            }

            var text = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
            return text switch
            {
                "yes" => true,
                "no" => false,
                _ => throw Fail(path, $"is {(text is null ? element.ValueKind.ToString() : $"'{text}'")}, not \"yes\" or \"no\""),
            };
        }

        private QuestLevel? Level(JsonElement? e)
        {
            if (e is not { } element || element.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            var section = new Section(this, element, "$.level");
            var minElement = section.Take("min");
            var maxElement = section.Take("max");
            var early = section.TakeOptional("early_hunt");
            section.End();
            if (minElement.ValueKind != JsonValueKind.Number || !minElement.TryGetInt32(out var min) || min < 1)
            {
                throw Fail("$.level.min", "is not a whole level of 1 or more");
            }

            int? max = null;
            if (maxElement.ValueKind != JsonValueKind.Null)
            {
                if (maxElement.ValueKind != JsonValueKind.Number || !maxElement.TryGetInt32(out var m) || m < min)
                {
                    throw Fail("$.level.max", $"is not a whole level of {min} (the min) or more, or null (no top)");
                }

                max = m;
            }

            var band = new QuestLevel(min, max);
            if (early is not { } rule)
            {
                return band;
            }

            var gate = new Section(this, rule, "$.level.early_hunt");
            int Required(string key) => Count(gate.Take(key), gate.Path + "." + key)!.Value;
            var hunt = new EarlyHunt(Required("before_level"), Required("health"), gate.Text("bolt_element"), Required("spell_level"), Required("protection_seconds"))
            {
                CompanionWcid = (uint?)Count(gate.TakeOptional("companion_wcid"), gate.Path + ".companion_wcid"),
            };
            gate.End();
            if (hunt.BeforeLevel <= min || !band.Fits(hunt.BeforeLevel))
            {
                throw Fail(gate.Path + ".before_level", "must be above the minimum and within the quest's band");
            }

            if (!Mage.WarSpellData.BoltLineIds.TryGetValue(hunt.BoltElement, out var bolts))
            {
                throw Fail(gate.Path + ".bolt_element", "is not a bolt element");
            }

            if (hunt.SpellLevel > Math.Min(bolts.Count, Vitals.VitalsMeans.HealSelf.Count))
            {
                throw Fail(gate.Path + ".spell_level", "is above the bolt or heal line");
            }

            return band with { EarlyHunt = hunt };
        }

        private QuestLadder? Ladder(JsonElement? e)
        {
            if (e is not { } element || element.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            var section = new Section(this, element, "$.ladder");
            var fromElement = section.Take("from_level");
            var beforeElement = section.Take("before_level");
            var onceElement = section.Take("once");
            var wieldElement = section.TakeOptional("wield");
            section.End();
            if (fromElement.ValueKind != JsonValueKind.Number || !fromElement.TryGetInt32(out var from) || from < 1)
            {
                throw Fail("$.ladder.from_level", "is not a whole level of 1 or more");
            }

            if (beforeElement.ValueKind != JsonValueKind.Number || !beforeElement.TryGetInt32(out var before) || before <= from)
            {
                throw Fail("$.ladder.before_level", $"is not a whole level above {from} (the from_level)");
            }

            if (onceElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw Fail("$.ladder.once", $"is {onceElement.ValueKind}, not true or false");
            }

            return new QuestLadder(from, before, onceElement.GetBoolean()) { Wield = Wield(wieldElement) };
        }

        /// <summary>The ladder's <c>wield</c>: <c>{"wcid", "skill", "base", "level"}</c>, each a whole number over 0; <c>skill</c> with <c>base</c>, <c>level</c>, or all three. Null when absent or null.</summary>
        private QuestWield? Wield(JsonElement? e)
        {
            if (e is not { } element || element.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            var section = new Section(this, element, "$.ladder.wield");
            uint Read(string name, JsonElement value) =>
                value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out var n) && n > 0 ? n : throw Fail("$.ladder.wield." + name, "is not a whole number over 0");
            uint Positive(string name) => Read(name, section.Take(name));
            var level = section.TakeOptional("level") is { } levelElement ? (int?)Read("level", levelElement) : null;
            var wcid = Positive("wcid");
            var skill = level is null ? section.Take("skill") : section.TakeOptional("skill");
            var wield = new QuestWield(wcid, skill is { } s ? Read("skill", s) : 0, skill is null ? 0 : Positive("base")) { Level = level };
            section.End();
            return wield;
        }

        /// <summary>
        /// The quest's <c>supply</c>: <c>{"wcid", "name", "under", "source"}</c>, the ware's weenie class and the line above 0. It gates a hunt, so the quest needs a hunt-until step whose item is not the ware itself.
        /// </summary>
        private QuestSupply? Supply(JsonElement? e, IReadOnlyList<QuestStep> steps)
        {
            if (e is not { } element || element.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            var section = new Section(this, element, "$.supply");
            var wcidElement = section.Take("wcid");
            var name = section.Text("name");
            var under = Count(section.Take("under"), "$.supply.under")!.Value;
            var source = section.Text("source");
            section.End();
            if (wcidElement.ValueKind != JsonValueKind.Number || !wcidElement.TryGetUInt32(out var wcid) || wcid == 0)
            {
                throw Fail("$.supply.wcid", "is not a weenie class id above 0");
            }

            Require(
                steps.Any(s => s.Kind == QuestStepKind.HuntUntil && s.Item?.Wcid is { } item && item != wcid),
                "$.supply",
                "needs a hunt-until step whose item is not the ware: the line gates that hunt");
            return new QuestSupply(wcid, name, under, source);
        }

        private QuestHunt? Hunt(JsonElement? e, int stepCount, QuestLadder? ladder, QuestExperience? experience)
        {
            if (e is not { } element || element.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            var section = new Section(this, element, "$.hunt");
            var landblockText = section.Text("landblock");
            var holdElement = section.Take("hold_before_step");
            var idleElement = section.Take("idle_seconds");
            var source = section.Text("source");
            section.End();
            if (!landblockText.StartsWith("0x", StringComparison.Ordinal) || landblockText.Length != 6
                || !uint.TryParse(landblockText.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var landblock) || landblock == 0)
            {
                throw Fail("$.hunt.landblock", $"is '{landblockText}', not a landblock id (0xLLLL, not 0)");
            }

            if (holdElement.ValueKind == JsonValueKind.Null)
            {
                Require(idleElement.ValueKind == JsonValueKind.Null, "$.hunt.idle_seconds", "is set with no hold: it bounds the hold only");
                return new QuestHunt(landblock, null, null, source);
            }

            if (holdElement.ValueKind != JsonValueKind.Number || !holdElement.TryGetInt32(out var hold) || hold < 0 || hold >= stepCount)
            {
                throw Fail("$.hunt.hold_before_step", string.Create(CultureInfo.InvariantCulture, $"is not a step index of the file (0 to {stepCount - 1}), or null"));
            }

            Require(ladder is not null, "$.hunt.hold_before_step", "needs the quest's ladder: its before_level is the level the hand-in is to reach");
            Require(experience is not null, "$.hunt.hold_before_step", "needs the quest's experience: the hand-in's award is counted toward the level");
            if (idleElement.ValueKind != JsonValueKind.Number || !double.IsFinite(idleElement.GetDouble()) || idleElement.GetDouble() <= 0)
            {
                throw Fail("$.hunt.idle_seconds", "is not a number of seconds above 0: a hold needs its bound");
            }

            return new QuestHunt(landblock, hold, idleElement.GetDouble(), source);
        }

        private QuestExperience? Experience(JsonElement? e)
        {
            if (e is not { } element || element.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            var section = new Section(this, element, "$.experience");
            var amount = OptionalLong(section.Take("amount"), "$.experience.amount");
            var kindText = section.Text("kind");
            var max = OptionalLong(section.Take("max"), "$.experience.max");
            var percentElement = section.Take("percent");
            var source = section.Text("source");
            section.End();
            double? percent = null;
            if (percentElement.ValueKind != JsonValueKind.Null)
            {
                if (percentElement.ValueKind != JsonValueKind.Number || !double.IsFinite(percentElement.GetDouble()) || percentElement.GetDouble() <= 0)
                {
                    throw Fail("$.experience.percent", "is not a share above 0 (1.33 is 133% of the next level's experience), or null");
                }

                percent = percentElement.GetDouble();
            }

            switch (kindText)
            {
                case "fixed":
                    Require(amount is > 0, "$.experience.amount", "is not above 0: a fixed award needs its amount");
                    Forbid(max, "$.experience.max", "a fixed award has no cap");
                    Forbid(percent, "$.experience.percent", "a fixed award has no share");
                    return new QuestExperience(amount, QuestExperienceKind.Fixed, null, null, source);
                case "proportional":
                    Require(percent is not null, "$.experience.percent", "is null: a proportional award needs its share of the next level's experience");
                    Require(max is null or > 0, "$.experience.max", "is not above 0: a proportional award's cap is above 0, or null for none");
                    return new QuestExperience(amount, QuestExperienceKind.Proportional, max, percent, source);
                default:
                    throw Fail("$.experience.kind", $"is '{kindText}', not \"fixed\" or \"proportional\"");
            }
        }

        private long? OptionalLong(JsonElement e, string path)
        {
            if (e.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt64(out var value) || value < 0)
            {
                throw Fail(path, "is not a whole amount of 0 or more, or null");
            }

            return value;
        }

        private void Require(bool ok, string path, string problem)
        {
            if (!ok)
            {
                throw Fail(path, problem);
            }
        }

        private void Forbid(object? value, string path, string problem)
        {
            if (value is not null)
            {
                throw Fail(path, $"is set: {problem}");
            }
        }

        private QuestThing? Thing(Section parent, string name, bool nullable, string? todo)
        {
            var section = nullable ? parent.OptionalObject(name) : parent.Object(name);
            return section is null ? null : ThingOf(section, todo);
        }

        private QuestThing ThingOf(Section section, string? todo)
        {
            var wcidElement = section.Take("wcid");
            uint? wcid = null;
            if (wcidElement.ValueKind == JsonValueKind.Null)
            {
                if (todo is null)
                {
                    throw Fail($"{section.Path}.wcid", "is null without a todo naming why it is not established");
                }
            }
            else if (wcidElement.ValueKind != JsonValueKind.Number || !wcidElement.TryGetUInt32(out var w) || w == 0)
            {
                throw Fail($"{section.Path}.wcid", "is not a weenie class id (a whole number above 0)");
            }
            else
            {
                wcid = w;
            }

            var label = section.Text("name");
            uint? guid = null;
            if (section.TakeOptional("guid") is { } guidElement)
            {
                var text = guidElement.ValueKind == JsonValueKind.String ? guidElement.GetString()! : string.Empty;
                if (!text.StartsWith("0x", StringComparison.Ordinal) || text.Length != 10 || !uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var g) || g == 0 || wcid is null)
                {
                    throw Fail($"{section.Path}.guid", $"is '{text}', not a placed object's guid (0xXXXXXXXX) beside a weenie class id");
                }

                guid = g;
            }

            section.End();
            return new QuestThing(wcid, label) { Guid = guid };
        }

        private QuestPlace Place(Section p)
        {
            var cellText = p.Text("cell");
            if (!cellText.StartsWith("0x", StringComparison.Ordinal)
                || !uint.TryParse(cellText.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var cell)
                || cellText.Length != 10)
            {
                throw Fail($"{p.Path}.cell", $"is '{cellText}', not a cell id (0xLLLLCCCC)");
            }

            Vector3? point = null;
            var pe = p.Take("point");
            if (pe.ValueKind != JsonValueKind.Null)
            {
                if (pe.ValueKind != JsonValueKind.Array || pe.GetArrayLength() != 3 || pe.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.Number))
                {
                    throw Fail($"{p.Path}.point", "is not [x, y, z] or null");
                }

                var v = pe.EnumerateArray().Select(x => (float)x.GetDouble()).ToArray();
                point = new Vector3(v[0], v[1], v[2]);
            }

            var name = p.Text("name");
            p.End();
            return new QuestPlace(cell, point, name);
        }

        /// <summary>The locked doors of the quest's dungeons (docs/session.md section 58): one row a lock, with the key that fits it or null, and where each door of it stands.</summary>
        private IReadOnlyList<LockedDoor> LockedDoors(JsonElement? e)
        {
            if (e is not { } rows)
            {
                return [];
            }

            if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() == 0)
            {
                throw Fail("$.locked_doors", "is not a non-empty array");
            }

            var doors = new List<LockedDoor>();
            var i = 0;
            foreach (var element in rows.EnumerateArray())
            {
                var row = new Section(this, element, $"$.locked_doors[{i++}]");
                var door = Thing(row, "door", nullable: false, todo: null)!;
                var key = Thing(row, "key", nullable: true, todo: null);
                _ = row.Text("source");
                var at = row.Take("at");
                if (at.ValueKind != JsonValueKind.Array || at.GetArrayLength() == 0)
                {
                    throw Fail($"{row.Path}.at", "is not a non-empty array");
                }

                var j = 0;
                foreach (var stands in at.EnumerateArray())
                {
                    var one = new Section(this, stands, $"{row.Path}.at[{j++}]");
                    var guid = HexId(one, "guid");
                    var cell = HexId(one, "cell");
                    var point = Numbers(one, "point", 3);
                    var facing = Numbers(one, "facing", 2);
                    one.End();
                    Require(doors.All(d => d.Guid != guid), one.Path + ".guid", $"names the door 0x{guid:X8} twice");
                    doors.Add(new LockedDoor(guid, door.Wcid!.Value, door.Name, new CellFrame(cell, new AcFrame(new Vector3(point[0], point[1], point[2]), new Quaternion(0f, 0f, facing[1], facing[0]))), key is null ? null : new DoorKey(key.Wcid!.Value, key.Name)));
                }

                row.End();
            }

            return doors.AsReadOnly();
        }

        private uint HexId(Section s, string name) =>
            s.Text(name) is var text && text.Length == 10 && text.StartsWith("0x", StringComparison.Ordinal) && uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var id) && id != 0
                ? id
                : throw Fail($"{s.Path}.{name}", $"is '{text}', not an id (0xXXXXXXXX)");

        private float[] Numbers(Section s, string name, int count) =>
            s.Take(name) is { ValueKind: JsonValueKind.Array } e && e.GetArrayLength() == count && e.EnumerateArray().All(v => v.ValueKind == JsonValueKind.Number)
                ? [.. e.EnumerateArray().Select(v => (float)v.GetDouble())]
                : throw Fail($"{s.Path}.{name}", $"is not {count} numbers");

        private QuestExpect Expect(Section e, string? todo)
        {
            var reply = e.OptionalText("reply");
            var stamp = e.OptionalText("stamp");
            var item = Thing(e, "item", nullable: true, todo);
            e.End();
            return new QuestExpect(reply, stamp, item);
        }

        private QuestDone Done(Section d)
        {
            var stamp = d.OptionalText("stamp");
            var reply = d.OptionalText("reply");
            var item = Thing(d, "item", nullable: true, todo: null);
            var rewardLine = d.TakeOptional("reward_line") is { } rewardElement
                ? rewardElement.ValueKind is JsonValueKind.True or JsonValueKind.False ? rewardElement.GetBoolean() : throw Fail(d.Path + ".reward_line", $"is {rewardElement.ValueKind}, not true or false")
                : false;
            d.End();
            if (stamp is null && reply is null && item is null)
            {
                throw Fail(d.Path, "names no stamp, reply or item: a quest needs a done condition");
            }

            return new QuestDone(stamp, reply, item) { RewardLine = rewardLine };
        }

        private QuestCarry? Carry(JsonElement? e)
        {
            if (e is not { } element || element.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            var section = new Section(this, element, "$.carry");
            var line = section.Take("line_percent");
            var reserve = section.Take("reserve_burden");
            var always = section.TakeOptional("always");
            section.End();
            if (line.ValueKind != JsonValueKind.Number || !line.TryGetInt32(out var linePercent) || linePercent is < 1 or > 100)
            {
                throw Fail("$.carry.line_percent", "is not a whole percent of the capacity from 1 to 100");
            }

            if (reserve.ValueKind != JsonValueKind.Number || !reserve.TryGetInt32(out var reserveBurden) || reserveBurden < 0)
            {
                throw Fail("$.carry.reserve_burden", "is not a whole burden of 0 or more");
            }

            List<uint>? alwaysWcids = null;
            if (always is { ValueKind: not JsonValueKind.Null } list)
            {
                if (list.ValueKind != JsonValueKind.Array)
                {
                    throw Fail("$.carry.always", "is not a list of wcids");
                }

                alwaysWcids = [];
                foreach (var w in list.EnumerateArray())
                {
                    if (w.ValueKind != JsonValueKind.Number || !w.TryGetUInt32(out var wcid) || wcid == 0)
                    {
                        throw Fail("$.carry.always", "holds an entry that is not a wcid");
                    }

                    alwaysWcids.Add(wcid);
                }
            }

            return new QuestCarry(linePercent, reserveBurden, alwaysWcids);
        }

        /// <summary>The optional <c>needs_exit</c>: true when the quest's way out of the dungeon must be the dungeon's own exit (false when absent).</summary>
        private bool NeedsExit(JsonElement? e) => e is not { } element
            ? false
            : element.ValueKind is JsonValueKind.True or JsonValueKind.False ? element.GetBoolean() : throw Fail("$.needs_exit", "is not true or false");

        /// <summary>M6 audit: the optional <c>timer_from</c>: <c>"turn-in"</c> (the default when absent) or <c>"pickup"</c>.</summary>
        private QuestTimerFrom TimerFrom(JsonElement? e)
        {
            if (e is not { } element)
            {
                return QuestTimerFrom.TurnIn;
            }

            return element.ValueKind == JsonValueKind.String ? element.GetString() switch
            {
                "turn-in" => QuestTimerFrom.TurnIn,
                "pickup" => QuestTimerFrom.Pickup,
                _ => throw Fail("$.timer_from", "is not \"turn-in\" or \"pickup\""),
            } : throw Fail("$.timer_from", "is not \"turn-in\" or \"pickup\"");
        }

        private int? TimerSeconds(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            // 0: the giver keeps no timer, so the quest is due again as soon as it is done (a trade, gated by its supply line)
            if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out var seconds) || seconds < 0)
            {
                throw Fail("$.timer_seconds", "is not a whole number of seconds, 0 or above (0: no timer, due again at once), or null (done once)");
            }

            return seconds;
        }

        private IReadOnlyList<string> Sources(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() == 0)
            {
                throw Fail("$.sources", "is not a non-empty array of strings");
            }

            var list = new List<string>();
            var i = 0;
            foreach (var s in e.EnumerateArray())
            {
                list.Add(Text(s, $"$.sources[{i}]"));
                i++;
            }

            return list.AsReadOnly();
        }
    }
}

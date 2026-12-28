using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>
/// M7 S5 (docs/instructions.md section 3, "How it is compiled"): an order's fused errand items become one quest, written as quest-file text in memory and read through the one strict loader (<see cref="QuestCatalog"/>'s parse), then
/// marked <see cref="Quest.Compiled"/> with each step's pinned guid and kept coin. The compiled quest lives in the journey's order quest book, never in the catalog. Nothing here reads a file or the clock: the text is built in memory
/// and the compile time is the caller's (the session's time provider).
/// <para>Three rules bind every compiled quest (section C2 of the S5 plan): its steps are go, buy, use, give and wear only; an item already true at the take plans no step; and one go per place: a go is dropped when the steps before it
/// already stand her at the same place and target (a buy, a give or a wear does not move her; a use that names a place, a portal, does), and its item then owns the step that stood her there.</para>
/// </summary>
public static class ErrandCompiler
{
    /// <summary>Every compiled key starts with this; no quest file's key does.</summary>
    public const string KeyPrefix = "order.";

    /// <summary>The compiled quest's done reply: a sentinel the compiled branch never reads (it is done when every step's check passed).</summary>
    public const string DoneSentinel = "(an order's compiled errand: done when every step's check passed)";

    /// <summary>The step kinds a compiled quest may hold (section C2).</summary>
    public static IReadOnlyList<QuestStepKind> Kinds { get; } = [QuestStepKind.Go, QuestStepKind.Buy, QuestStepKind.Use, QuestStepKind.Give, QuestStepKind.Wear];

    private static readonly JsonWriterOptions Writing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Indented = false }; // the text is read back in memory, never put in a page

    /// <summary>The compiled key of a fused segment: <c>order.&lt;group&gt;.&lt;n&gt;</c>, or for a chat line <c>order.&lt;entry id&gt;.1</c>.</summary>
    /// <param name="groupOrEntryId">The group's id, or the entry's for a chat line.</param>
    /// <param name="leadItem">The segment's lead item (1 is the first).</param>
    public static string KeyOf(string groupOrEntryId, int leadItem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupOrEntryId);
        ArgumentOutOfRangeException.ThrowIfLessThan(leadItem, 1);
        return string.Create(CultureInfo.InvariantCulture, $"{KeyPrefix}{groupOrEntryId}.{leadItem}");
    }

    /// <summary>The full quest-file writer: <paramref name="quest"/> as the text the loader reads back to an equal quest (every field the loader reads; the compiled marks, which no file holds, are not written).</summary>
    /// <param name="quest">The quest.</param>
    public static string Json(Quest quest)
    {
        ArgumentNullException.ThrowIfNull(quest);
        var buffer = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer, Writing))
        {
            w.WriteStartObject();
            w.WriteString("key", quest.Key);
            w.WriteString("name", quest.Name);
            Thing(w, "giver", quest.Giver);
            w.WritePropertyName("start");
            Place(w, quest.Start);
            w.WriteStartArray("steps");
            foreach (var step in quest.Steps)
            {
                Step(w, step);
            }

            w.WriteEndArray();
            w.WriteStartObject("done");
            w.WriteString("stamp", quest.Done.Stamp);
            w.WriteString("reply", quest.Done.Reply);
            Thing(w, "item", quest.Done.Item);
            if (quest.Done.RewardLine)
            {
                w.WriteBoolean("reward_line", true);
            }

            w.WriteEndObject();
            Number(w, "timer_seconds", quest.TimerSeconds);
            if (quest.TimerFrom != QuestTimerFrom.TurnIn)
            {
                w.WriteString("timer_from", "pickup");
            }

            w.WriteStartArray("sources");
            foreach (var source in quest.Sources)
            {
                w.WriteStringValue(source);
            }

            w.WriteEndArray();
            if (quest.Carry is { } carry)
            {
                w.WriteStartObject("carry");
                w.WriteNumber("line_percent", carry.LinePercent);
                w.WriteNumber("reserve_burden", carry.ReserveBurden);
                if (carry.Always is { } always)
                {
                    w.WriteStartArray("always");
                    foreach (var wcid in always)
                    {
                        w.WriteNumberValue(wcid);
                    }

                    w.WriteEndArray();
                }

                w.WriteEndObject();
            }

            if (quest.Level is { } level)
            {
                w.WriteStartObject("level");
                w.WriteNumber("min", level.Min);
                Number(w, "max", level.Max);
                if (level.EarlyHunt is { } early)
                {
                    w.WriteStartObject("early_hunt");
                    w.WriteNumber("before_level", early.BeforeLevel);
                    w.WriteNumber("health", early.Health);
                    w.WriteString("bolt_element", early.BoltElement);
                    w.WriteNumber("spell_level", early.SpellLevel);
                    w.WriteNumber("protection_seconds", early.ProtectionSeconds);
                    if (early.CompanionWcid is { } companion)
                    {
                        w.WriteNumber("companion_wcid", companion);
                    }
                    w.WriteEndObject();
                }

                w.WriteEndObject();
            }

            if (quest.Experience is { } xp)
            {
                w.WriteStartObject("experience");
                Number(w, "amount", xp.Amount);
                w.WriteString("kind", xp.Kind == QuestExperienceKind.Fixed ? "fixed" : "proportional");
                Number(w, "max", xp.Max);
                Number(w, "percent", xp.Percent);
                w.WriteString("source", xp.Source);
                w.WriteEndObject();
            }

            if (quest.Ladder is { } ladder)
            {
                w.WriteStartObject("ladder");
                w.WriteNumber("from_level", ladder.FromLevel);
                w.WriteNumber("before_level", ladder.BeforeLevel);
                w.WriteBoolean("once", ladder.Once);
                if (ladder.Wield is { } wield)
                {
                    w.WriteStartObject("wield");
                    w.WriteNumber("wcid", wield.Wcid);
                    if (wield.Skill > 0)
                    {
                        w.WriteNumber("skill", wield.Skill);
                        w.WriteNumber("base", wield.Base);
                    }

                    if (wield.Level is { } asked)
                    {
                        w.WriteNumber("level", asked);
                    }

                    w.WriteEndObject();
                }

                w.WriteEndObject();
            }

            if (quest.Hunt is { } hunt)
            {
                w.WriteStartObject("hunt");
                w.WriteString("landblock", string.Create(CultureInfo.InvariantCulture, $"0x{hunt.Landblock:X4}"));
                Number(w, "hold_before_step", hunt.HoldBeforeStep);
                Number(w, "idle_seconds", hunt.IdleSeconds);
                w.WriteString("source", hunt.Source);
                w.WriteEndObject();
            }

            if (quest.NeedsSkill is { } need)
            {
                w.WriteStartObject("needs_skill");
                w.WriteString("skill", need.Name);
                w.WriteNumber("at_least", need.AtLeast);
                w.WriteString("source", need.Source);
                w.WriteEndObject();
            }

            if (quest.For is { } whom)
            {
                w.WriteStartObject("for");
                if (whom.Attack is { } attack)
                {
                    w.WriteString("attack", QuestOffer.WordOf(attack));
                }

                if (whom.Skills.Count > 0)
                {
                    w.WriteStartArray("skills");
                    foreach (var skill in whom.Skills)
                    {
                        w.WriteStringValue(RetailUi.Panels.GameExaminePanel.SkillName((int)skill));
                    }

                    w.WriteEndArray();
                }

                w.WriteString("source", whom.Source);
                w.WriteEndObject();
            }

            if (quest.TimedPart is { } part)
            {
                w.WriteStartObject("timed_part");
                w.WriteNumber("from_step", part.FromStep);
                w.WriteNumber("to_step", part.ToStep);
                w.WriteNumber("seconds", part.Seconds);
                w.WriteString("source", part.Source);
                w.WriteEndObject();
            }

            if (quest.Supply is { } supply)
            {
                w.WriteStartObject("supply");
                w.WriteNumber("wcid", supply.Wcid);
                w.WriteString("name", supply.Name);
                w.WriteNumber("under", supply.Under);
                w.WriteString("source", supply.Source);
                w.WriteEndObject();
            }

            if (quest.LockedDoors.Count > 0)
            {
                w.WriteStartArray("locked_doors");
                foreach (var door in quest.LockedDoors)
                {
                    LockedDoor(w, door);
                }

                w.WriteEndArray();
            }

            if (quest.Travel is { } travel)
            {
                w.WritePropertyName("travel");
                w.WriteRawValue(travel);
            }

            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// Compiles one fused segment: the quest-file text, read by the loader under <paramref name="key"/>, then marked compiled with each step's pinned guid and kept coin; and which steps each item owns. Throws the loader's
    /// <see cref="QuestFileException"/> (naming the JSON path) for a plan it refuses: the game thread calls <see cref="TryCompile"/>, which never throws for one.
    /// </summary>
    /// <param name="key">The compiled key (<see cref="KeyOf"/>).</param>
    /// <param name="name">The quest's name.</param>
    /// <param name="start">Where the errand starts (home).</param>
    /// <param name="items">Each item with its planned steps, in item order (an item already true has none).</param>
    /// <param name="at">When it was compiled (the session's time provider), for the quest's sources line.</param>
    /// <exception cref="ArgumentException">The key lacks <see cref="KeyPrefix"/>, or there is no item.</exception>
    /// <exception cref="QuestFileException">The loader refused the text (a step kind outside <see cref="Kinds"/> is refused as <c>$.steps[n].kind</c>).</exception>
    public static CompiledErrand Compile(string key, string name, QuestPlace start, IReadOnlyList<(ErrandItem Item, IReadOnlyList<ErrandStepPlan> Steps)> items, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(items);
        if (!key.StartsWith(KeyPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException($"a compiled key starts with '{KeyPrefix}': '{key}'", nameof(key));
        }

        if (items.Count == 0)
        {
            throw new ArgumentException("a compiled errand has at least one item", nameof(items));
        }

        var file = key + ".json";
        var steps = new List<QuestStep>();
        var plans = new List<ErrandStepPlan>();
        var persons = new List<bool>(); // each step's item is a person's line (ErrandItem.Person)
        var map =new List<(string ItemId, int First, int Last)>(items.Count);
        (uint Cell, Vector3? Point, uint? Target)? standing = null; // where the steps so far stand her: a go sets it, a use that names a place (a portal) clears it
        foreach (var (item, planned) in items)
        {
            ArgumentNullException.ThrowIfNull(item);
            ArgumentNullException.ThrowIfNull(planned);
            var first = steps.Count;
            int? reached = null;
            foreach (var plan in planned)
            {
                if (!Kinds.Contains(plan.Kind))
                {
                    throw new QuestFileException(file, string.Create(CultureInfo.InvariantCulture, $"$.steps[{steps.Count}].kind"), $"is '{QuestStepKinds.Word(plan.Kind)}' for the order item {item.Id}: a compiled errand holds go, buy, use, give and wear steps only");
                }

                if (plan.Kind == QuestStepKind.Go && plan.Place is { } goal && standing == (goal.Cell, goal.Point, plan.Target?.Wcid))
                {
                    reached ??= steps.Count - 1; // one go per place: the steps before already stand her there
                    continue;
                }

                var n = steps.Count + 1;
                steps.Add(new QuestStep
                {
                    Index = steps.Count,
                    Kind = plan.Kind,
                    What = $"order {item.Id}: {plan.What}",
                    Place = plan.Place,
                    Target = plan.Target,
                    Item = plan.Item,
                    Expect = plan.Expect,
                    Source = string.Create(CultureInfo.InvariantCulture, $"order {item.Id} step {n}: {plan.Fact}"),
                    Todo = plan.Todo,
                    Count = plan.Count,
                });
                plans.Add(plan);
                persons.Add(item.Person);
                standing = plan.Kind switch
                {
                    QuestStepKind.Go => plan.Place is { } p ? (p.Cell, p.Point, plan.Target?.Wcid) : null,
                    QuestStepKind.Use when plan.Place is not null => null,
                    _ => standing,
                };
            }

            map.Add(steps.Count > first ? (item.Id, first, steps.Count - 1) : reached is { } r ? (item.Id, r, r) : (item.Id, first, first - 1));
        }

        var written = new Quest
        {
            Key = key,
            Name = name,
            Giver = null,
            Start = start,
            Steps = steps,
            Done = new QuestDone(null, DoneSentinel, null),
            TimerSeconds = null,
            Sources = [string.Create(CultureInfo.InvariantCulture, $"order {key[KeyPrefix.Length..]} items {items[0].Item.Id} to {items[^1].Item.Id}, compiled at {at.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fffZ} from the instruction's items (docs/instructions.md section 3)")],
        };
        var read = QuestCatalog.Parse(file, Json(written));
        var pinned = read.Steps.Select((s, i) => s with { ItemGuid = plans[i].ItemGuid, KeepCoin = plans[i].KeepCoin, PersonWear = persons[i] && s.Kind == QuestStepKind.Wear }).ToList();
        return new CompiledErrand(read with { Compiled = true, Steps = pinned.AsReadOnly() }, map.AsReadOnly());
    }

    /// <summary>
    /// <see cref="Compile"/>, with a refused plan as a named failure instead of a throw (the game thread's call): <c>compile:&lt;json path&gt;</c> (the loader's path, <c>$.steps[2].item.wcid</c>), or <c>compile:args</c> for a key or a
    /// segment the compiler refuses; the detail carries the loader's words and the key.
    /// </summary>
    /// <param name="key">The compiled key.</param>
    /// <param name="name">The quest's name.</param>
    /// <param name="start">Where the errand starts.</param>
    /// <param name="items">Each item with its planned steps.</param>
    /// <param name="at">When it was compiled.</param>
    /// <param name="compiled">The compiled errand, or null.</param>
    /// <param name="failure">The failure by name, or null.</param>
    public static bool TryCompile(string key, string name, QuestPlace start, IReadOnlyList<(ErrandItem Item, IReadOnlyList<ErrandStepPlan> Steps)> items, DateTimeOffset at, [NotNullWhen(true)] out CompiledErrand? compiled, [NotNullWhen(false)] out ErrandRefusal? failure)
    {
        try
        {
            compiled = Compile(key, name, start, items, at);
            failure = null;
            return true;
        }
        catch (QuestFileException e)
        {
            compiled = null;
            failure = new ErrandRefusal("compile:" + e.JsonPath, $"the errand {key} did not compile: {e.Message}");
            return false;
        }
        catch (ArgumentException e)
        {
            compiled = null;
            failure = new ErrandRefusal("compile:args", $"the errand {key} did not compile: {e.Message}");
            return false;
        }
    }

    /// <summary>A locked door as a row of its own: the loader keeps no row's source, so the row says only whose it is.</summary>
    private static void LockedDoor(Utf8JsonWriter w, Movement.Wayfinding.LockedDoor door)
    {
        var (at, turn) = (door.At.Origin, door.At.Orientation);
        w.WriteStartObject();
        Thing(w, "door", new QuestThing(door.Wcid, door.Name));
        Thing(w, "key", door.Key is { } key ? new QuestThing(key.Wcid, key.Name) : null);
        w.WriteString("source", "the quest's file");
        w.WriteStartArray("at");
        w.WriteStartObject();
        w.WriteString("guid", string.Create(CultureInfo.InvariantCulture, $"0x{door.Guid:X8}"));
        w.WriteString("cell", string.Create(CultureInfo.InvariantCulture, $"0x{door.At.CellId:X8}"));
        w.WriteStartArray("point");
        foreach (var value in (ReadOnlySpan<float>)[at.X, at.Y, at.Z])
        {
            w.WriteNumberValue(value);
        }

        w.WriteEndArray();
        w.WriteStartArray("facing");
        w.WriteNumberValue(turn.W);
        w.WriteNumberValue(turn.Z);
        w.WriteEndArray();
        w.WriteEndObject();
        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void Step(Utf8JsonWriter w, QuestStep step)
    {
        w.WriteStartObject();
        w.WriteString("kind", QuestStepKinds.Word(step.Kind));
        w.WriteString("what", step.What);
        if (step.Place is { } place)
        {
            w.WritePropertyName("place");
            Place(w, place);
        }
        else
        {
            w.WriteNull("place");
        }

        Thing(w, "target", step.Target);
        Thing(w, "item", step.Item);
        w.WriteStartObject("expect");
        w.WriteString("reply", step.Expect.Reply);
        w.WriteString("stamp", step.Expect.Stamp);
        Thing(w, "item", step.Expect.Item);
        w.WriteEndObject();
        w.WriteString("source", step.Source);
        w.WriteString("todo", step.Todo);

        // The optional fields only when set: the loader refuses an optional field a kind does not use, and a null where a value is due.
        Optional(w, "count", step.Count);
        if (step.Ground is { } ground)
        {
            w.WriteString("ground", ground);
        }

        if (step.AlternateGround is { } alternate)
        {
            w.WriteString("alternate_ground", alternate);
        }

        if (step.GroundFrom is { } from)
        {
            w.WriteString("ground_from", from);
        }

        Optional(w, "hunt_depth", step.HuntDepth);
        Optional(w, "spell", step.Spell);
        if (step.Home)
        {
            w.WriteBoolean("home", true);
        }

        if (step.Answer is { } answer)
        {
            w.WriteString("answer", answer ? "yes" : "no");
        }

        OptionalText(w, "armed_reply", step.ArmedReply);
        OptionalText(w, "wait_reply", step.WaitReply);
        if (step.FailItem is { } failItem)
        {
            Thing(w, "fail_item", failItem);
        }

        OptionalText(w, "fail_reply", step.FailReply);
        Optional(w, "skill", step.RecipeSkill);
        Optional(w, "difficulty", step.RecipeDifficulty);
        if (step.Carriers is { } carriers)
        {
            w.WriteStartArray("carriers");
            foreach (var c in carriers)
            {
                w.WriteStartObject();
                w.WriteNumber("wcid", c.Wcid);
                w.WriteNumber("shade", c.Shade);
                w.WriteNumber("row", c.Row);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (step.Counts.Count > 0)
        {
            w.WriteStartArray("counts");
            foreach (var c in step.Counts)
            {
                w.WriteStartObject();
                Number(w, "wcid", c.Wcid);
                w.WriteString("name", c.Name);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (step.KillRate is { } rate)
        {
            w.WriteStartObject("kill_rate");
            w.WriteNumber("wcid", rate.Wcid);
            w.WriteNumber("kills", rate.Kills);
            w.WriteNumber("minutes", rate.Minutes);
            w.WriteString("source", rate.Source);
            w.WriteEndObject();
        }

        if (step.Opens is { } opens)
        {
            w.WriteStartObject("opens");
            Thing(w, "door", opens.Door);
            w.WriteNumber("seconds", opens.Seconds);
            w.WriteString("source", opens.Source);
            w.WriteEndObject();
        }

        if (step.Chest is { } chest)
        {
            w.WriteStartObject("chest");
            w.WriteNumber("reset_seconds", chest.ResetSeconds);
            w.WriteString("source", chest.Source);
            w.WriteEndObject();
        }

        if (step.Burden is { } burden)
        {
            w.WriteNumber("burden", burden);
        }

        Optional(w, "respawn_seconds", step.RespawnSeconds);
        Optional(w, "round_seconds", step.RoundSeconds);

        if (step.Traps is { } traps)
        {
            w.WriteStartArray("traps");
            foreach (var t in traps)
            {
                w.WriteStartObject();
                w.WriteString("plate", string.Create(CultureInfo.InvariantCulture, $"0x{t.Plate:X8}"));
                w.WriteString("name", t.Name);
                w.WriteString("stop", t.Stop.ToString().ToLowerInvariant());
                if (t.Seconds > 0)
                {
                    w.WriteNumber("seconds", t.Seconds);
                }

                w.WriteString("source", t.Source);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        if (step.Way is { } way)
        {
            w.WriteStartArray("way");
            foreach (var point in way)
            {
                Place(w, point);
            }

            w.WriteEndArray();
        }

        w.WriteEndObject();
    }

    private static void Thing(Utf8JsonWriter w, string name, QuestThing? thing)
    {
        if (thing is null)
        {
            w.WriteNull(name);
            return;
        }

        w.WriteStartObject(name);
        Number(w, "wcid", thing.Wcid);
        w.WriteString("name", thing.Name);
        if (thing.Guid is { } guid)
        {
            w.WriteString("guid", string.Create(CultureInfo.InvariantCulture, $"0x{guid:X8}"));
        }

        w.WriteEndObject();
    }

    private static void Place(Utf8JsonWriter w, QuestPlace place)
    {
        w.WriteStartObject();
        w.WriteString("cell", string.Create(CultureInfo.InvariantCulture, $"0x{place.Cell:X8}"));
        if (place.Point is { } p)
        {
            // Each float as its exact double: the loader reads a double and casts it to a float, so the same float comes back.
            w.WriteStartArray("point");
            w.WriteNumberValue((double)p.X);
            w.WriteNumberValue((double)p.Y);
            w.WriteNumberValue((double)p.Z);
            w.WriteEndArray();
        }
        else
        {
            w.WriteNull("point");
        }

        w.WriteString("name", place.Name);
        w.WriteEndObject();
    }

    private static void Number(Utf8JsonWriter w, string name, long? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    private static void Number(Utf8JsonWriter w, string name, double? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
        else
        {
            w.WriteNull(name);
        }
    }

    private static void Optional(Utf8JsonWriter w, string name, long? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(name, v);
        }
    }

    private static void OptionalText(Utf8JsonWriter w, string name, string? value)
    {
        if (value is not null)
        {
            w.WriteString(name, value);
        }
    }
}

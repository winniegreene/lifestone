using System.Text.Json;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>
/// What the run lends the live picture's quest and goal fields (docs/instructions.md section 6, "Her goals and her quests"): the launch's stop level, finish goals and quest selection, the quest running now, the materials the storage
/// rule keeps and the run's key-to-quest read. Null on a sheet or status written with no run.
/// </summary>
/// <param name="StopLevel">The level the run stops at (<c>--autopilot-level</c>), or 0 for none.</param>
/// <param name="Finish">The end goals the level stop waits for (<c>--autopilot-finish</c>).</param>
/// <param name="Quests">The ladder's quest selection (<c>--autopilot-ladder-quests</c>).</param>
/// <param name="KillTasks">The keys of the kill tasks the selection names: a kill task runs only when named.</param>
/// <param name="Running">The quest the Trip state runs now, or null.</param>
/// <param name="Materials">The quest materials the storage rule keeps (<see cref="AutopilotScenario.QuestMaterialsKept"/>), or null before the scenario is made.</param>
/// <param name="QuestOf">The run's key-to-quest read (an order's compiled errand first, then the catalog), or null for the catalog alone.</param>
/// <param name="PicksAt">The settings file's picks at a level when the file decides her quests (<see cref="AutopilotOptions.QuestsByFile"/>), else null: the selection decides.</param>
public sealed record SteerRun(int StopLevel, FinishGoals Finish, LadderQuestSelection Quests, IReadOnlySet<string> KillTasks, QuestRunningNow? Running, QuestMaterials? Materials, Func<string, Quest?>? QuestOf = null, Func<int, AutopilotQuestPicks>? PicksAt = null)
{
    /// <summary>The run's picture from its dial, or null with none.</summary>
    /// <param name="logic">The dial.</param>
    public static SteerRun? Of(AutopilotHostLogic? logic)
    {
        if (logic is null)
        {
            return null;
        }

        var options = logic.Options;
        var scenario = logic.Scenario;
        return new SteerRun(options.Level, options.Finish, options.Quests, options.KillTasks.Select(t => t.Key).ToHashSet(StringComparer.Ordinal), scenario?.QuestRunning, scenario?.QuestMaterialsKept, scenario is null ? null : scenario.QuestOf, options.QuestsByFile ? level => options.QuestPicks(level, scenario is null ? null : scenario.QuestCompletions) : null);
    }

    /// <summary>
    /// True when this run runs <paramref name="quest"/> by herself at <paramref name="level"/>: by the settings file's word when it decides (<see cref="PicksAt"/>), else a kill task when the selection names it and any other quest when
    /// the selection allows it (<see cref="LadderQuestSelection.Allows"/>).
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="level">Her level.</param>
    public bool Selects(Quest quest, int level = 0)
    {
        ArgumentNullException.ThrowIfNull(quest);
        if (PicksAt is { } picks)
        {
            return picks(level).Selects(quest);
        }

        return quest.Steps.Any(s => s.Kind == QuestStepKind.Kill) ? KillTasks.Contains(quest.Key) : Quests.Allows(quest.Key);
    }

    /// <summary>The quest of <paramref name="key"/> by the run's read, else that of <paramref name="hers"/>, else null.</summary>
    /// <param name="key">The quest's key.</param>
    /// <param name="hers">The quests the character is given.</param>
    public Quest? Find(string key, IReadOnlyList<Quest> hers) => QuestOf?.Invoke(key) ?? hers.FirstOrDefault(q => q.Key == key);
}

/// <summary>
/// Her quests, her goals and the villa chests' memory in the live picture (docs/instructions.md section 6): what a model knows of her current state comes from these fields, never from a file on disk. Every count is the one the
/// autopilot reads itself: a hunt-until's held count is <see cref="QuestCombineChain.HuntHeld"/> over <see cref="GearInventory.CountOf"/> (the fight's own "hunt-until: n of m" count), the resume point is <see cref="QuestResume.From"/>.
/// </summary>
public static partial class SteerPicture
{
    /// <summary>A chest's note while this session has not seen it open.</summary>
    public const string ChestUnseenNote = "not seen this session: a chest's contents are read only with it open";

    /// <summary>A chest's note while only an earlier session has seen it open (the checkpoint's view).</summary>
    /// <param name="lastSeenUtc">When that session last saw it, as the sheet writes it, or null.</param>
    public static string ChestEarlierNote(string? lastSeenUtc) =>
        $"not seen this session: these are its contents when an earlier session last saw it open{(lastSeenUtc is null ? string.Empty : " at " + lastSeenUtc)}; a chest's contents are read only with it open";

    // ------------------------------------------------------------------------------------------------ quests

    private static void WriteQuests(Utf8JsonWriter w, IGameSessionView session, QuestTimers? timers, SteerRun? run, DateTimeOffset utc)
    {
        var state = session.State;
        var level = AutopilotHostLogic.LevelOf(session);
        var packKnown = state.Self.Inventory.IsKnown;
        var held = HeldCounter(state);
        var hers = QuestCatalog.For(state.Policy.Role);

        w.WriteBoolean("timers_known", timers is not null);
        w.WriteBoolean("run", run is not null);
        w.WriteString("selection", run?.Quests.Text);
        WriteNullable(w, "level", level > 0 ? level : null);
        w.WriteBoolean("pack_known", packKnown);
        if (run?.Running is { } now)
        {
            var quest = run.Find(now.Key, hers);
            w.WriteStartObject("running");
            w.WriteString("key", now.Key);
            w.WriteBoolean("in_catalog", hers.Any(q => q.Key == now.Key));
            if (quest is null)
            {
                w.WriteNull("progress");
            }
            else
            {
                WriteProgress(w, session.State, quest, now, timers, packKnown, held);
            }

            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("running");
        }

        w.WriteStartArray("quests");
        foreach (var quest in hers.OrderBy(q => q.Key, StringComparer.Ordinal))
        {
            var entry = timers?.Get(quest.Key);
            w.WriteStartObject();
            w.WriteString("key", quest.Key);
            w.WriteString("name", quest.Name);
            WriteNullable(w, "timer_s", quest.TimerSeconds);
            w.WriteNumber("completions", entry?.Completions ?? 0);
            w.WriteString("last_completed_utc", entry is null ? null : SteerJson.Utc(entry.LastCompleted));
            w.WriteString("next_due_utc", entry?.NextDue is { } due ? SteerJson.Utc(due) : null);
            w.WriteString("how", entry?.How);
            w.WriteBoolean("done_once_only", entry is { NextDue: null });
            w.WriteBoolean("due_now", entry is null || entry.NextDue is { } next && utc >= next);

            if (run is null)
            {
                w.WriteNull("selected");
            }
            else
            {
                w.WriteBoolean("selected", run.Selects(quest, AutopilotHostLogic.LevelOf(session)));
            }

            if (quest.Ladder is { } band)
            {
                w.WriteStartObject("ladder");
                w.WriteNumber("from", band.FromLevel);
                w.WriteNumber("before", band.BeforeLevel);
                w.WriteBoolean("once", band.Once);
                w.WriteEndObject();
                if (level > 0)
                {
                    w.WriteBoolean("in_band", band.Fits(level));
                }
                else
                {
                    w.WriteNull("in_band");
                }
            }
            else
            {
                w.WriteNull("ladder");
                w.WriteNull("in_band");
            }

            var running = run?.Running is { } r && r.Key == quest.Key ? r : (QuestRunningNow?)null;
            w.WriteBoolean("running", running is not null);
            WriteProgress(w, session.State, quest, running, timers, packKnown, held);
            WriteMaterialsHeld(w, quest, packKnown, held, running is not null);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>
    /// <c>progress</c>: for the quest running, the step its run is at (<c>at</c> <c>running</c>), or, between its steps and for a quest not running, the step a run would start at from what she holds (<c>at</c> <c>resume</c>,
    /// <see cref="QuestResume.From"/>) when that is past the file's start and the quest is not done for good. Null otherwise. A hunt-until step adds <c>hunt</c>: the held count and the target.
    /// </summary>
    private static void WriteProgress(Utf8JsonWriter w, GameState state, Quest quest, QuestRunningNow? running, QuestTimers? timers, bool packKnown, Func<uint, int> held)
    {
        int index;
        string at;
        string? why = null;
        if (running is { Step: { } live })
        {
            (index, at) = (live, "running");
        }
        else if (packKnown && (running is not null || timers is null || QuestMaterials.StillToRun(quest, timers)) && QuestResume.From(quest, held) is { Step: > 0 } resume)
        {
            (index, at, why) = (resume.Step, "resume", resume.Why);
        }
        else
        {
            w.WriteNull("progress");
            return;
        }

        var steps = quest.Steps;
        var step = index >= 0 && index < steps.Count ? steps[index] : null;
        w.WriteStartObject("progress");
        w.WriteString("at", at);
        w.WriteNumber("step", index);
        w.WriteNumber("of", steps.Count);
        w.WriteString("kind", step is null ? null : QuestStepKinds.Word(step.Kind));
        WriteSentence(w, state, "what", step?.What);
        WriteSentence(w, state, "why", why);
        if (step is { Kind: QuestStepKind.HuntUntil, Item.Wcid: { } item })
        {
            w.WriteStartObject("hunt");
            w.WriteNumber("item_wcid", item);
            w.WriteString("item", step.Item.Name);
            if (packKnown)
            {
                w.WriteNumber("held", QuestCombineChain.HuntHeld(quest, step, held));
            }
            else
            {
                w.WriteNull("held");
            }

            WriteNullable(w, "target", step.Count);
            w.WriteBoolean("equivalents", QuestCombineChain.Of(quest, item).Count > 1);
            w.WriteEndObject();
        }
        else
        {
            w.WriteNull("hunt");
        }

        w.WriteEndObject();
    }

    /// <summary><c>materials_held</c>: each weenie class the quest uses (<see cref="QuestResume.Uses"/>, the storage rule's own read) that she holds, with its count; null while the pack is unread.</summary>
    private static void WriteMaterialsHeld(Utf8JsonWriter w, Quest quest, bool packKnown, Func<uint, int> held, bool running)
    {
        if (!packKnown)
        {
            w.WriteNull("materials_held");
            return;
        }

        w.WriteStartArray("materials_held");
        foreach (var wcid in QuestResume.Uses(quest, running).Order())
        {
            var n = held(wcid);
            if (n <= 0)
            {
                continue;
            }

            w.WriteStartObject();
            w.WriteNumber("wcid", wcid);
            w.WriteString("name", NameIn(quest, wcid));
            w.WriteNumber("held", n);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    /// <summary>The pack's count of a weenie class (<see cref="GearInventory.CountOf"/>, the fight's own count), each class read once per sheet.</summary>
    private static Func<uint, int> HeldCounter(GameState state)
    {
        var scratch = new List<uint>();
        var counted = new Dictionary<uint, int>();
        return wcid =>
        {
            if (!counted.TryGetValue(wcid, out var n))
            {
                counted[wcid] = n = GearInventory.CountOf(state, scratch, wcid);
            }

            return n;
        };
    }

    /// <summary>The name the quest file gives <paramref name="wcid"/> in its steps, or null.</summary>
    private static string? NameIn(Quest quest, uint wcid)
    {
        foreach (var step in quest.Steps)
        {
            foreach (var thing in (ReadOnlySpan<QuestThing?>)[step.Item, step.Target, step.Expect.Item])
            {
                if (thing is { Wcid: { } w } && w == wcid)
                {
                    return thing.Name;
                }
            }
        }

        return null;
    }

    // ------------------------------------------------------------------------------------------------ villa chests

    /// <summary>
    /// <c>house_id</c> and <c>chests</c>: the owned house this repository's villa facts know, and each of its chests as last seen (<see cref="VillaChestMemory"/>): seen this session, from an earlier session, or not at all, when last seen, and each item by name, weenie
    /// class and count with the quest that uses it (the storage rule's materials with a run, else every catalog quest not done for good: <c>materials_from</c>). Null with no such house.
    /// </summary>
    private static void WriteChests(Utf8JsonWriter w, IGameSessionView session, DateTimeOffset utc, QuestTimers? timers, SteerRun? run)
    {
        var state = session.State;
        var house = state.HouseStatus == HouseOwnership.Owned && state.House is { } owned ? VillaFacts.HouseAt(owned.Position.CellId >> 16) : null;
        WriteNullable(w, "house_id", house?.HouseId);
        if (house is null)
        {
            w.WriteNull("chests");
            w.WriteNull("materials_from");
            return;
        }

        var materials = run?.Materials ?? QuestMaterials.Of(QuestCatalog.For(state.Policy.Role).Where(q => timers is null || QuestMaterials.StillToRun(q, timers)));
        w.WriteString("materials_from", run?.Materials is null ? "catalog" : "run");
        var memory = VillaChestMemory.For(state);
        var now = session.Clock.Now;
        var recorded = VillaArmourBook.For(state).Pieces(memory).ToDictionary(p => p.Piece.Guid, p => p.Piece);
        var ledger = ArmourBuffLedger.For(state);
        ArmourSheet.PieceLines lines = (piece, type) => LiveFightLine.PieceLines(ledger, piece, type, now);
        w.WriteStartArray("chests");
        foreach (var chest in house.Chests)
        {
            var seen = memory.Read(chest.Guid);
            var at = memory.SeenAt(chest.Guid);
            var earlier = seen ? null : memory.Earlier(chest.Guid);
            var lastSeen = seen ? (double.IsNaN(at) ? null : SteerJson.Utc(utc.AddSeconds(-(now - at)))) : earlier?.SeenUtc is { } then ? SteerJson.Utc(then) : null;
            w.WriteStartObject();
            w.WriteString("guid", SteerJson.Guid(chest.Guid));
            w.WriteBoolean("seen", seen);
            w.WriteBoolean("from_earlier_session", earlier is not null);
            w.WriteString("last_seen_utc", lastSeen);
            w.WriteString("note", seen ? null : earlier is not null ? ChestEarlierNote(lastSeen) : ChestUnseenNote);
            if (seen || earlier is not null)
            {
                w.WriteStartArray("items");
                foreach (var thing in earlier?.Things ?? memory.Holding(chest.Guid))
                {
                    w.WriteStartObject();
                    w.WriteString("guid", SteerJson.Guid(thing.Guid));
                    w.WriteString("name", thing.Name);
                    w.WriteNumber("wcid", thing.Wcid);
                    w.WriteNumber("count", thing.Stack);
                    w.WriteString("quest", materials.QuestOf(thing.Wcid));
                    if (StoredPiece(state, recorded, thing.Guid) is { } piece)
                    {
                        w.WriteStartObject("piece");
                        WriteItemFacts(w, session, piece, lines);
                        w.WriteEndObject();
                    }
                    else
                    {
                        w.WriteNull("piece");
                    }

                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }
            else
            {
                w.WriteNull("items");
            }

            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    // A chest item's piece for its facts: the storage trip's record of it, else the object and her appraisal of it this session. Null when her game has neither.
    private static WornPiece? StoredPiece(GameState state, Dictionary<uint, GearCandidate> recorded, uint guid)
    {
        var appraisal = state.Appraisals.TryGet(guid, out var a) ? a : null;
        if (recorded.TryGetValue(guid, out var c))
        {
            return new WornPiece(c.Guid, c.Name, c.ItemType, c.ValidLocations, c.Coverage, c.Appraisal ?? appraisal);
        }

        return appraisal is not null && state.Objects.TryGet(guid, out var item)
            ? new WornPiece(guid, item.Name, item.ItemType, item.Weenie.ValidLocations ?? 0, item.Weenie.Priority ?? 0, appraisal)
            : null;
    }

    // ------------------------------------------------------------------------------------------------ goals

    /// <summary>The <c>goals</c> block alone, as status.json writes it (a test reads it).</summary>
    /// <param name="session">The session.</param>
    /// <param name="run">The run's picture, or null.</param>
    /// <param name="timers">The quest timers, or null.</param>
    internal static string Goals(IGameSessionView session, SteerRun? run, QuestTimers? timers) => SteerJson.Text(w =>
    {
        w.WriteStartObject();
        WriteGoals(w, session, run, timers);
        w.WriteEndObject();
    });

    /// <summary>
    /// <c>goals</c>: the run's target level, its finish goals, and where the villa and the Atlan weapon of her ladder stand (<c>wand</c>, a swordsman's <c>sword</c>). The villa reads the house status (<c>owned</c>, <c>not-owned</c>, <c>unknown</c> before an answer); the wand reads her quest
    /// timers (<c>done</c>), the quest running now (<c>running</c> at its step), her pack (<c>resumable</c> at the step a run would start at) or <c>not-started</c>; <c>unknown</c> while neither the timers nor the pack can say.
    /// </summary>
    private static void WriteGoals(Utf8JsonWriter w, IGameSessionView session, SteerRun? run, QuestTimers? timers)
    {
        var state = session.State;
        w.WriteStartObject("goals");
        var role = state.Policy.Role;
        FinishGoals? asked = run is null ? null : FinishRule.For(run.Finish, role);
        WriteNullable(w, "target_level", run is { StopLevel: > 0 } ? run.StopLevel : null);
        w.WriteString("finish", run is null ? null : FinishRule.Text(run.Finish));

        w.WriteStartObject("villa");
        WriteAsked(w, asked, FinishGoals.Villa);
        w.WriteString("state", state.HouseStatus switch
        {
            HouseOwnership.Owned => "owned",
            HouseOwnership.None => "not-owned",
            _ => "unknown",
        });
        WriteNullable(w, "house_id", state.HouseStatus == HouseOwnership.Owned && state.House is { } owned ? VillaFacts.HouseAt(owned.Position.CellId >> 16)?.HouseId : null);
        w.WriteEndObject();

        var weapon = FinishRule.WeaponOf(role);
        w.WriteStartObject(FinishRule.Name(weapon));
        WriteAsked(w, asked, weapon);
        var hers = QuestCatalog.For(role);
        var errand = FinishRule.ErrandOf(weapon, hers);
        var wand = errand is null ? null : run?.Find(errand.Key, hers) ?? errand;
        var held = HeldCounter(state);
        var running = run?.Running is { } r && r.Key == wand?.Key ? r : (QuestRunningNow?)null;
        var packKnown = state.Self.Inventory.IsKnown;
        var resumeAt = wand is not null && packKnown ? QuestResume.From(wand, held).Step : (int?)null;
        (string word, int? step) = wand switch
        {
            null => ("unknown", null),
            _ when timers?.Get(wand.Key) is { Completions: > 0 } => ("done", null), // a once-only ladder errand: done for good
            _ when running is { } now => ("running", now.Step ?? resumeAt),
            _ when resumeAt is > 0 => ("resumable", resumeAt),
            _ when timers is not null && packKnown => ("not-started", null),
            _ => ("unknown", null),
        };
        w.WriteString("state", word);
        WriteNullable(w, "step", step);
        WriteNullable(w, "of", wand?.Steps.Count);
        var at = step is { } i && wand is not null && i < wand.Steps.Count ? wand.Steps[i] : null;
        w.WriteString("kind", at is null ? null : QuestStepKinds.Word(at.Kind));
        WriteSentence(w, state, "what", at?.What);
        w.WriteEndObject();

        w.WriteStartObject("turn_ins");
        WriteAsked(w, asked, FinishGoals.TurnIns);
        w.WriteEndObject();
        w.WriteEndObject();
    }

    private static void WriteAsked(Utf8JsonWriter w, FinishGoals? asked, FinishGoals goal)
    {
        if (asked is not { } goals)
        {
            w.WriteNull("asked");
        }
        else
        {
            w.WriteBoolean("asked", goals.HasFlag(goal));
        }
    }
}

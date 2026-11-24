using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// M7 S5 item B1 (docs/instructions.md section 3, "Compiled"): an order's compiled errand carries no timer. <see cref="JourneyContext.CompleteQuest"/> answers a compiled quest with an entry it never records: no timer is
/// written, nothing is saved through the host's store, and the one-time no-store note is not spent on it. A file quest's completion is unchanged. The quests here are a catalog file's, re-keyed and marked compiled by
/// <c>with</c>, as the errand compiler marks its own (the base commit's <see cref="OrderQuestBook"/> tests do the same).
/// </summary>
public sealed class CompiledQuestTests
{
    private const string NoStoreTodo = "TODO(m6-quest-timers-no-store)";

    /// <summary>A placeholder moment (no game fact): the completion's time.</summary>
    private static readonly DateTimeOffset At = new(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);

    private static Quest Compiled(string key) => QuestCatalog.Get("pathwarden") with { Key = key, Compiled = true };

    private static JourneyContext Context(RecordingLogSink log, MemoryCheckpointStore? store = null) =>
        JourneyScenario.NewContext(JourneyPlans.Mage, log, new Dictionary<uint, SpellInfo>(), questStore: store);

    [Fact]
    public void Completing_a_compiled_quest_writes_no_timer()
    {
        var log = new RecordingLogSink();
        var store = new MemoryCheckpointStore();
        var context = Context(log, store);
        var quest = Compiled(ErrandCompiler.KeyPrefix + "g1.1");

        var entry = context.CompleteQuest(quest, At, QuestTimers.HowReply);

        Assert.Equal((quest.Key, At, (DateTimeOffset?)null, 1, QuestTimers.HowReply), (entry.Key, entry.LastCompleted, entry.NextDue, entry.Completions, entry.How));
        Assert.Null(context.QuestTimersInUse.Get(quest.Key)); // never recorded
        Assert.Empty(context.QuestTimersInUse.Entries);
        Assert.Equal(0, store.Writes); // nothing saved
        Assert.DoesNotContain(log.Lines, l => l.Contains(NoStoreTodo, StringComparison.Ordinal));
        var line = Assert.Single(log.Entries, e => e.Message.Contains(quest.Key, StringComparison.Ordinal));
        Assert.Equal((LogSeverity.Info, "quests", $"quest {quest.Key}: compiled order errand: no timer"), (line.Severity, line.Category, line.Message));
    }

    [Fact]
    public void A_compiled_completion_leaves_the_no_store_note_to_the_first_file_quest()
    {
        var log = new RecordingLogSink();
        var context = Context(log); // the host keeps no timers file
        var compiled = Compiled(ErrandCompiler.KeyPrefix + "g3.1");

        context.CompleteQuest(compiled, At, QuestTimers.HowItem);
        Assert.DoesNotContain(log.Lines, l => l.Contains(NoStoreTodo, StringComparison.Ordinal));
        Assert.Empty(context.QuestTimersInUse.Entries);

        var file = QuestCatalog.Get("pathwarden");
        var entry = context.CompleteQuest(file, At, QuestTimers.HowReply); // a file quest's completion is unchanged
        Assert.Single(log.Lines, l => l.Contains(NoStoreTodo, StringComparison.Ordinal)); // the note is said once, at the file quest
        Assert.Same(entry, context.QuestTimersInUse.Get(file.Key));
        Assert.Null(context.QuestTimersInUse.Get(compiled.Key));
    }

    [Fact]
    public void A_file_quest_still_records_and_saves_its_timer_beside_a_compiled_one()
    {
        var log = new RecordingLogSink();
        var store = new MemoryCheckpointStore();
        var context = Context(log, store);

        context.CompleteQuest(Compiled(ErrandCompiler.KeyPrefix + "g4.1"), At, QuestTimers.HowReply);
        var file = QuestCatalog.Get("pathwarden");
        context.CompleteQuest(file, At, QuestTimers.HowReply);

        Assert.Equal(1, store.Writes); // the file quest's save only
        Assert.NotNull(context.QuestTimersInUse.Get(file.Key));
        Assert.Single(context.QuestTimersInUse.Entries);
    }
}

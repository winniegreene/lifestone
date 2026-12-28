using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Her settings file's word for each repeatable quest and the villa's figures (docs/autopilot-rules.md, "Quests by word or by level" and "Repeats by level window"): the word <c>once</c>, the lines of the dailies and of the villa's
/// four stone fetches, the levels Qwinnie's file gives each repeatable kill task, and <c>villa_from_level</c> and <c>villa_stone_hours</c>. The kill task's and the daily's arm by the file are proved over the scripted climb in
/// <c>KillTaskLadderTests</c> and <c>DailyQuestsTests</c>.
/// </summary>
public sealed class QuestWordsTests(ITestOutputHelper output)
{
    private const string File = "Autopilot-Test.ini";
    private const string KillTask = "tusker-guard-kill-task";
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private static IReadOnlySet<string> Quests => AutopilotSettingsFile.QuestKeys();

    [Fact]
    public void The_word_once_reads_writes_and_is_auto_until_the_quest_was_completed_then_command_for_her_own_pick_only()
    {
        var read = AutopilotSettingsFile.Parse($"[Quests]\ntusk-male = once\n{KillTask} = once   ; the owner\n", null, Quests);
        Assert.Empty(read.Problems);
        Assert.Equal(AutopilotQuestUse.Once, read.Settings.Quests["tusk-male"]);
        var again = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, read.Settings), null, Quests);
        Assert.Empty(again.Problems);
        Assert.Equal(AutopilotQuestUse.Once, again.Settings.Quests[KillTask]);
        Assert.Contains($"{KillTask} = once\r\n", AutopilotSettingsFile.Write(null, read.Settings), StringComparison.Ordinal);

        var rules = AutopilotGroundRules.Of(File, read.Settings);
        Assert.Null(rules.QuestRefusal("tusk-male", QuestTaker.Self, 60, completions: 0)); // never completed: as auto
        Assert.Null(rules.QuestRefusal("tusk-male", QuestTaker.Order, 60, completions: 3));
        var refusal = rules.QuestRefusal("tusk-male", QuestTaker.Self, 60, completions: 1);
        Assert.StartsWith(AutopilotGroundRules.QuestOnceToken + ": tusk-male is once in", refusal, StringComparison.Ordinal);
        Assert.Contains("only an order from the keyboard or the MCP runs it again", refusal, StringComparison.Ordinal);

        var done = 0;
        var picks = AutopilotQuestPicks.OfFile(rules, 60, _ => done);
        Assert.True(picks.Allows("tusk-male"));
        Assert.True(picks.Keeps("tusk-male")); // what a wield or a hunt keeps for, until it is done
        done = 1;
        Assert.False(picks.Allows("tusk-male"));
        Assert.False(picks.Names(KillTask));
        Assert.False(picks.Keeps("tusk-male"));
    }

    [Fact]
    public void Each_daily_and_each_villa_stone_fetch_has_a_quest_line_that_plays_as_before_when_none_is_written()
    {
        var defaults = AutopilotSettingsFile.QuestDefaults().ToDictionary(q => q.Key, q => q.Value, StringComparer.Ordinal);
        foreach (var key in DailyQuests.Keys.Concat(WritFacts.Caves.Select(c => c.QuestKey)))
        {
            Assert.Equal(AutopilotQuestUse.Auto, defaults[key]); // the daily switch and the villa's own schedule ran them: auto keeps that
        }

        Assert.Equal(AutopilotQuestUse.Command, defaults["lady-aerfalle-easy"]); // an on-demand quest stays command

        var rules = AutopilotGroundRules.Of(File, AutopilotSettingsFile.Parse("[Quests]\nmassein-mosswart-kill-task = off\nminor-stinging-stone = command\nzahir-elemental-kill-task = 77-80\n", null, Quests).Settings);
        Assert.NotNull(rules.QuestRefusal("massein-mosswart-kill-task", QuestTaker.Self, 80));
        Assert.NotNull(rules.QuestRefusal("minor-stinging-stone", QuestTaker.Self, 80));
        Assert.NotNull(rules.QuestRefusal("zahir-elemental-kill-task", QuestTaker.Self, 76));
        Assert.Null(rules.QuestRefusal("zahir-elemental-kill-task", QuestTaker.Self, 77));
        Assert.Null(rules.QuestRefusal("zahir-elemental-kill-task", QuestTaker.Self, 80));
        Assert.NotNull(rules.QuestRefusal("zahir-elemental-kill-task", QuestTaker.Self, 81));
        Assert.Null(rules.QuestRefusal("rothe-tumerok-kill-task", QuestTaker.Self, 80)); // not named: today's word, auto
        const string aidene = "aidene-iron-spined-chittick-kill-task";
        Assert.Null(rules.QuestRefusal(aidene, QuestTaker.Self, 90));
        Assert.Null(rules.QuestRefusal(aidene, QuestTaker.Order, 90));
        var trial = AutopilotGroundRules.Of(File, AutopilotSettingsFile.Parse($"[Quests]\n{aidene} = 90-126\n", null, Quests).Settings);
        Assert.NotNull(trial.QuestRefusal(aidene, QuestTaker.Self, 89));
        Assert.Null(trial.QuestRefusal(aidene, QuestTaker.Self, 90));
    }

    [Fact]
    public void The_villas_two_figures_read_write_and_default_to_the_level_and_the_hour_it_had()
    {
        var fresh = new AutopilotSettings();
        Assert.Equal((50, 1), (fresh.VillaFromLevel, fresh.VillaStoneHours));
        Assert.Equal((VillaSchedule.FromLevel, VillaSchedule.StoneHours), (fresh.VillaFromLevel, fresh.VillaStoneHours)); // one home for each: the schedule's

        var read = AutopilotSettingsFile.Parse("[Settings]\nvilla_from_level = 65\nvilla_stone_hours = 4\n");
        Assert.Empty(read.Problems);
        Assert.Equal((65, 4), (read.Settings.VillaFromLevel, read.Settings.VillaStoneHours));
        var text = AutopilotSettingsFile.Write(null, read.Settings);
        Assert.Contains("villa_from_level = 65\r\n", text, StringComparison.Ordinal);
        Assert.Contains("villa_stone_hours = 4\r\n", text, StringComparison.Ordinal);
        Assert.Contains("; villa_stone_hours: 1 to 168.", AutopilotSettingsFile.Template, StringComparison.Ordinal);

        foreach (var bad in new[] { "villa_stone_hours = 0", "villa_stone_hours = 169", "villa_stone_hours = often", "villa_from_level = 0", "villa_from_level = 9999" })
        {
            Assert.NotEmpty(AutopilotSettingsFile.Parse($"[Settings]\n{bad}\n").Problems);
        }
    }

    [Fact]
    public void A_cave_waits_the_hours_the_file_says_after_its_last_stone_and_never_less_than_its_own_timer()
    {
        var cave = WritFacts.Caves.First(c => c.RouteTodo is null);
        var quest = QuestCatalog.Get(cave.QuestKey);
        Assert.Equal(3600, quest.TimerSeconds); // the server's own hour, the floor
        var timers = new QuestTimers("Test");

        Assert.Same(cave, WritRule.NextFetch([cave], timers, Now, out _, 4)); // never fetched: due, whatever the hours
        timers.Complete(quest, Now, QuestTimers.HowItem);

        Assert.Null(WritRule.NextFetch([cave], timers, Now.AddMinutes(59), out _, 1)); // under its own hour
        Assert.Same(cave, WritRule.NextFetch([cave], timers, Now.AddMinutes(61), out _, 1)); // the hour of today: as it was
        Assert.Same(cave, WritRule.NextFetch([cave], timers, Now.AddMinutes(61), out _)); // no figure given: the timer alone
        Assert.Null(WritRule.NextFetch([cave], timers, Now.AddHours(3), out var why, 4)); // the file says 4 hours
        output.WriteLine(why);
        Assert.Contains($"{cave.QuestKey} due {Now.AddHours(4):yyyy-MM-ddTHH:mm:ssZ}", why, StringComparison.Ordinal);
        Assert.Same(cave, WritRule.NextFetch([cave], timers, Now.AddHours(4), out _, 4));
    }

    [Fact]
    public void Qwinnies_repeat_windows_respect_the_quest_floors_and_include_Menhir_through_150()
    {
        Assert.Equal(
            [
                ("tusk-male", 5, 39),
                ("tusk-female", 1, 41),
                ("tusk-crimsonback", 12, 60),
                ("tusker-guard-kill-task", 40, 57),
                ("massein-mosswart-kill-task", 35, AutopilotSettingsFile.SprintTopLevel),
                ("menhir-research", 50, 150),
                ("zahir-elemental-kill-task", 45, AutopilotSettingsFile.SprintTopLevel),
                ("rothe-tumerok-kill-task", 40, AutopilotSettingsFile.SprintTopLevel),
            ],
            AutopilotSettingsFile.SprintWindows);
        foreach (var (quest, from, _) in AutopilotSettingsFile.SprintWindows)
        {
            var band = QuestCatalog.Get(quest).Level;
            Assert.True(band is null || band.Min <= from, $"{quest}: its own band {band} opens at or under the window's first level {from}"); // the file never asks for a level the quest's own band refuses
        }
    }
}

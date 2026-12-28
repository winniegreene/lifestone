using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The settings file's <c>[Quests]</c> (docs/session.md section 220, "Quests"): each quest, kill task or trophy turn-in by its catalog key, <c>off | command | auto | level | from-to</c>, read and written as the other sections
/// are; the one owner of her own picks and of an order (<see cref="AutopilotGroundRules.QuestRefusal"/>), read by the menu and by her picks; the first file, which changes no pick at any level; and Qwinnie's two lines.
/// </summary>
public sealed class AutopilotSettingsQuestsTests
{
    private const string File = "Autopilot-Test.ini";
    private const string Wand = "atlan-wand";
    private const string KillTask = "tusker-guard-kill-task";
    private const string Tusk = "tusk-female";
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private static IReadOnlySet<string> Quests => AutopilotSettingsFile.QuestKeys();

    private static IReadOnlyList<Quest> Hers => QuestCatalog.For(CharacterRole.WarMage);

    private static AutopilotGroundRules Rules(string quests) => AutopilotGroundRules.Of(File, AutopilotSettingsFile.Parse("[Quests]\n" + quests, null, Quests).Settings);

    [Theory]
    [InlineData("off", AutopilotQuestUse.Off, null)]
    [InlineData("Command", AutopilotQuestUse.Command, null)]
    [InlineData("AUTO", AutopilotQuestUse.Auto, null)]
    [InlineData("65", AutopilotQuestUse.Auto, "65")]
    [InlineData("60 - 80", AutopilotQuestUse.Auto, "60-80")]
    public void Each_word_a_level_and_a_range_read_and_write_back(string value, AutopilotQuestUse use, string? levels)
    {
        var read = AutopilotSettingsFile.Parse($"[Quests]\n{Wand} = {value}   ; the owner\n", null, Quests);

        Assert.Empty(read.Problems);
        Assert.Equal(use, read.Settings.Quests[Wand]);
        Assert.Equal(levels, read.Settings.QuestLevelsOf(Wand)?.ToString());
        var written = AutopilotSettingsFile.Write(null, read.Settings);
        var again = AutopilotSettingsFile.Parse(written, null, Quests);
        Assert.Empty(again.Problems);
        Assert.Equal((use, levels), (again.Settings.Quests[Wand], again.Settings.QuestLevelsOf(Wand)?.ToString()));
        Assert.Contains($"[Quests]\r\n", written, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("atlan-wand = sometimes", AutopilotSettingsProblemKind.NotAWord)]
    [InlineData("atlan-wand = 0", AutopilotSettingsProblemKind.BadBand)]
    [InlineData("atlan-wand = 80-60", AutopilotSettingsProblemKind.BadBand)]
    [InlineData("Atlan Wand = auto", AutopilotSettingsProblemKind.BadQuestName)]
    [InlineData("no-such-quest = auto", AutopilotSettingsProblemKind.UnknownQuest)]
    [InlineData("academy-skip = off", AutopilotSettingsProblemKind.UnknownQuest)] // the first levels' quests are the ladder's
    [InlineData("atlan-wand = auto\natlan-wand = off", AutopilotSettingsProblemKind.Duplicate)]
    public void A_bad_quest_line_is_named_and_kept_out(string lines, AutopilotSettingsProblemKind kind)
    {
        var read = AutopilotSettingsFile.Parse("[Quests]\n" + lines + "\n", null, Quests);

        var problem = Assert.Single(read.Problems);
        Assert.Equal(kind, problem.Kind);
        Assert.Equal(lines.Contains('\n', StringComparison.Ordinal) ? AutopilotQuestUse.Auto : (AutopilotQuestUse?)null, read.Settings.Quests.TryGetValue(Wand, out var use) ? use : null);
    }

    [Fact]
    public void One_quest_line_changes_in_place_and_a_bad_one_is_refused_by_name()
    {
        var text = "[Settings]\ngates = check\nrestock = trip\n\n[Quests]\natlan-wand = auto   ; the wand\ntusk-female = auto\n";

        var edit = AutopilotSettingsFile.Edit(text, "quests", Wand, "65", null, Quests);
        Assert.Null(edit.Refusal);
        Assert.Contains("atlan-wand = 65   ; the wand\ntusk-female = auto\n", edit.Text, StringComparison.Ordinal);
        Assert.Contains("tusker-guard-kill-task = auto\n", AutopilotSettingsFile.Edit(text, "Quests", KillTask, "auto", null, Quests).Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Tusk, AutopilotSettingsFile.Edit(text, "Quests", Tusk, "", null, Quests).Text, StringComparison.Ordinal);

        Assert.Equal("settings:not-a-word", AutopilotSettingsFile.Edit(text, "Quests", Wand, "often", null, Quests).Name);
        Assert.Equal("settings:bad-band", AutopilotSettingsFile.Edit(text, "Quests", Wand, "0", null, Quests).Name);
        Assert.Equal("settings:unknown-quest", AutopilotSettingsFile.Edit(text, "Quests", "pathwarden", "off", null, Quests).Name);
        Assert.Null(AutopilotSettingsFile.Edit(text, "Quests", "pathwarden", "off", null, null).Refusal); // the MCP reads the line without the catalog: the game refuses it
    }

    /// <summary>Each word against her own pick, a menu row and an order; a level and a range at their edges.</summary>
    [Theory]
    [InlineData("off", 70, false, false)]
    [InlineData("command", 70, false, true)]
    [InlineData("auto", 70, true, true)]
    [InlineData("65", 64, false, true)]
    [InlineData("65", 65, true, true)]
    [InlineData("65", 126, true, true)]
    [InlineData("60-80", 59, false, true)]
    [InlineData("60-80", 60, true, true)]
    [InlineData("60-80", 80, true, true)]
    [InlineData("60-80", 81, false, true)]
    public void Each_word_against_her_pick_the_menu_and_an_order(string word, int level, bool herself, bool ordered)
    {
        var rules = Rules($"{Tusk} = {word}\n");
        var quest = QuestCatalog.Get(Tusk) with { Level = new QuestLevel(1, null) };

        Assert.Equal(herself, rules.QuestRefusal(Tusk, QuestTaker.Self, level) is null);
        Assert.Equal(herself, AutopilotQuestPicks.OfFile(rules, level).Allows(Tusk));
        Assert.Equal(herself, AutopilotQuestPicks.OfFile(rules, level).Selects(quest));
        Assert.Equal(ordered, rules.QuestRefusal(Tusk, QuestTaker.Order, level) is null);
        var menu = JobMenu.Build(new JobMenuInput(AutopilotJob.LevelUp, level, 1_000_000, [quest], new QuestTimers("Test"), Now, [], rules));
        Assert.Equal(ordered, menu.Jobs.Any(j => j.Task.QuestKey == Tusk));
        if (!ordered)
        {
            Assert.Equal(AutopilotGroundRules.QuestOffToken, Assert.Single(menu.Refused).Refusal);
            Assert.StartsWith("settings:off: tusk-female is off in Autopilot-Test.ini", rules.QuestRefusal(Tusk, QuestTaker.Order, level), StringComparison.Ordinal);
        }
        else if (!herself)
        {
            Assert.StartsWith(AutopilotGroundRules.QuestCommandToken + ": tusk-female is ", rules.QuestRefusal(Tusk, QuestTaker.Self, level), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_kill_task_is_command_and_every_other_quest_auto_in_the_first_file_and_the_ladders_first_quests_are_not_listed()
    {
        var first = AutopilotSettingsFile.First();
        var rungs = AutopilotJobSource.LadderQuestKeys(LadderLoader.WarMage);

        Assert.NotEmpty(rungs);
        Assert.Equal(Hers.Select(q => q.Key).Where(k => !rungs.Contains(k)), first.Quests.Keys); // the dailies and the villa's stone fetches have a line too; --daily-quests stays the dailies' master switch
        Assert.All(Hers.Where(q => !rungs.Contains(q.Key)), q => Assert.Equal(AutopilotSettingsFile.PickedByHerself(q) ? AutopilotQuestUse.Auto : AutopilotQuestUse.Command, first.Quests[q.Key]));
        Assert.Equal((AutopilotQuestUse.Command, AutopilotQuestUse.Auto, AutopilotQuestUse.Auto), (first.Quests[KillTask], first.Quests[Wand], first.Quests[Tusk]));
        Assert.Equal(AutopilotQuestUse.Command, first.Quests["downgrade-war-magic"]); // an on-demand quest: only an order runs it, today and with the file
        Assert.Empty(first.QuestLevels);
        var read = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, first), GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal), Quests);
        Assert.Empty(read.Problems);
        Assert.Equal(first.Quests, read.Settings.Quests);
    }

    /// <summary>
    /// The first file changes nothing: at every level 1 to 126, for every quest a rule of hers reads (a ladder errand, a trophy turn-in, a kill task), her own pick and what she keeps materials for are the default selection's
    /// (every quest but a kill task, which none names); an on-demand quest, which no rule of hers reads, is command; no order is refused; and the menu is the menu without the file.
    /// </summary>
    [Fact]
    public void The_first_file_changes_no_pick_at_levels_1_to_126()
    {
        var rules = AutopilotGroundRules.Of(File, AutopilotSettingsFile.First());
        var today = AutopilotQuestPicks.OfSelection(LadderQuestSelection.On);
        var timers = new QuestTimers("Test");
        var ladder = AutopilotJobSource.LadderQuestKeys(LadderLoader.WarMage);
        for (var level = 1; level <= 126; level++)
        {
            var picks = AutopilotQuestPicks.OfFile(rules, level);
            foreach (var quest in Hers)
            {
                if (DailyQuests.Is(quest.Key))
                {
                    Assert.Equal(AutopilotQuestUse.Auto, rules.QuestUse(quest.Key, level)); // its own line, auto as before: --daily-quests still decides whether the dailies are read at all
                }
                else if (AutopilotSettingsFile.PickedByHerself(quest) || AutopilotSettingsFile.IsKillTask(quest))
                {
                    // a kill task is read only through Names (the selection's kill tasks): Allows and Keeps are never asked of one
                    Assert.True(today.Selects(quest) == picks.Selects(quest), $"{quest.Key} at {level}");
                    Assert.True(AutopilotSettingsFile.IsKillTask(quest) || (today.Allows(quest.Key), today.Keeps(quest.Key)) == (picks.Allows(quest.Key), picks.Keeps(quest.Key)), $"{quest.Key} at {level}");
                }
                else if (!ladder.Contains(quest.Key))
                {
                    Assert.Equal(AutopilotQuestUse.Command, rules.QuestUse(quest.Key, level));
                }

                Assert.Null(rules.QuestRefusal(quest.Key, QuestTaker.Order, level));
            }

            var without = JobMenu.Build(new JobMenuInput(AutopilotJob.LevelUp, level, 1_000_000, Hers, timers, Now, ladder));
            var with = JobMenu.Build(new JobMenuInput(AutopilotJob.LevelUp, level, 1_000_000, Hers, timers, Now, ladder, rules));
            Assert.Equal(JobMenu.SummaryLine(without, 1_000_000, Hers.Count), JobMenu.SummaryLine(with, 1_000_000, Hers.Count));
        }
    }

    /// <summary>Qwinnie's file holds the wand from 65, each repeatable kill task at its levels (the dailies to the run's top level), Rothe's daily by an order only, the two quests off, and every other quest at today's word.</summary>
    [Fact]
    public void Qwinnies_file_runs_the_wand_from_65_and_each_repeatable_kill_task_at_its_levels()
    {
        var read = AutopilotSettingsFile.Parse(AutopilotSettingsFile.SprintText(), GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal), Quests);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal((AutopilotQuestUse.Auto, new AutopilotQuestLevels(40, 57)), (s.Quests[KillTask], s.QuestLevelsOf(KillTask)));
        Assert.Equal(new AutopilotQuestLevels(65, null), s.QuestLevelsOf(Wand));
        Assert.Contains("\r\ntusker-guard-kill-task = 40-57\r\n", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
        Assert.Contains("\r\nmassein-mosswart-kill-task = 35-126\r\n", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
        Assert.Contains("\r\nzahir-elemental-kill-task = 45-126\r\n", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
        Assert.Contains("\r\nrothe-tumerok-kill-task = 40-126\r\n", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
        Assert.Contains("\r\natlan-wand = 65\r\n", AutopilotSettingsFile.SprintText(), StringComparison.Ordinal);
        Assert.All(AutopilotSettingsFile.SprintWindows, w => Assert.Equal(new AutopilotQuestLevels(w.From, w.To), s.QuestLevelsOf(w.Quest)));
        var first = AutopilotSettingsFile.First();
        string[] byOrder = ["burun-history", "diamond-heart-trade", "oorjit-crystalline-wisp-kill-task", "aidene-iron-spined-chittick-kill-task"];
        foreach (var key in byOrder)
        {
            Assert.Equal(AutopilotQuestUse.Command, s.Quests[key]);
            Assert.Null(s.QuestLevelsOf(key));
        }
        Assert.Equal(new AutopilotQuestLevels(79, null), s.QuestLevelsOf(AutopilotSettingsFile.AlchemyDowngrade));
        Assert.Equal(80, s.MeleeDefenseFromLevel);
        Assert.Equal(AutopilotQuestUse.Command, first.Quests[WhisperingBlade.Key]);
        Assert.Equal(AutopilotQuestUse.Command, s.Quests[WhisperingBlade.Key]);
        Assert.All(first.Quests.Where(q => q.Key != WhisperingBlade.Key && q.Key != Wand && q.Key != AutopilotSettingsFile.AlchemyDowngrade && !byOrder.Contains(q.Key) && !AutopilotSettingsFile.SprintQuestsOff.Contains(q.Key) && AutopilotSettingsFile.SprintWindows.All(w => w.Quest != q.Key)), q => Assert.Equal(q.Value, s.Quests[q.Key]));
        Assert.All(AutopilotSettingsFile.SprintQuestsOff, q => Assert.Equal(AutopilotQuestUse.Off, s.Quests[q]));

        var rules = AutopilotGroundRules.Of("Autopilot-Qwinnie.ini", s);
        Assert.StartsWith("settings:command: atlan-wand is 65 in Autopilot-Qwinnie.ini, so at level 64 it is command", rules.QuestRefusal(Wand, QuestTaker.Self, 64), StringComparison.Ordinal);
        Assert.Null(rules.QuestRefusal(Wand, QuestTaker.Self, 65));
        Assert.Null(rules.QuestRefusal(Wand, QuestTaker.Order, 64));
        Assert.All(Enumerable.Range(1, 126), level => Assert.Equal(level is >= 40 and <= 57, AutopilotQuestPicks.OfFile(rules, level).Names(KillTask)));
        Assert.All(Enumerable.Range(1, 126), level => Assert.Equal(level >= 35, AutopilotQuestPicks.OfFile(rules, level).Allows("massein-mosswart-kill-task")));
        Assert.All(Enumerable.Range(1, 126), level => Assert.Equal(level >= 45, AutopilotQuestPicks.OfFile(rules, level).Allows("zahir-elemental-kill-task")));
        Assert.All(Enumerable.Range(1, 126), level => Assert.Equal(level >= 40, AutopilotQuestPicks.OfFile(rules, level).Allows("rothe-tumerok-kill-task")));
        Assert.True(AutopilotQuestPicks.OfFile(rules, 20).Keeps(Wand)); // its materials and its wield spend are kept below 65: she climbs into it
    }

    /// <summary>A file written before <c>[Quests]</c> gains every quest at today's word at the start's save, and the owner's lines stay as written.</summary>
    [Fact]
    public void A_file_without_quests_gains_them_at_todays_word_at_the_save()
    {
        var text = "[Grounds]\ntusker-armory = auto\n\n[Quests]\natlan-wand = off\n";
        var settings = AutopilotSettingsFile.Parse(text, null, Quests).Settings;

        var written = AutopilotSettingsFile.WithCatalog(text, settings, ["tusker-armory"], AutopilotSettingsFile.QuestDefaults());

        Assert.NotNull(written);
        var read = AutopilotSettingsFile.Parse(written, null, Quests).Settings;
        Assert.Equal(AutopilotQuestUse.Off, read.Quests[Wand]);
        Assert.Equal(AutopilotQuestUse.Command, read.Quests[KillTask]);
        Assert.Equal(AutopilotQuestUse.Auto, read.Quests["aidene-iron-spined-chittick-kill-task"]);
        Assert.Equal(Hers.Select(q => q.Key).Where(Quests.Contains).Order(StringComparer.Ordinal), read.Quests.Keys.Order(StringComparer.Ordinal));
        Assert.Null(AutopilotSettingsFile.WithCatalog(written, read, ["tusker-armory"], AutopilotSettingsFile.QuestDefaults()));

        var rules = AutopilotGroundRules.Of(File, AutopilotSettingsFile.Parse("[Quests]\n", null, Quests).Settings);
        Assert.Null(rules.QuestRefusal(Tusk, QuestTaker.Self, 10)); // a quest not listed keeps today's word until the save writes it
        Assert.NotNull(rules.QuestRefusal(KillTask, QuestTaker.Self, 10));
        Assert.Null(rules.QuestRefusal("academy-skip", QuestTaker.Self, 1)); // not the file's: the ladder's first rung
    }

    /// <summary>The file decides her picks unless the option is given, which overrides it for the run and says so; the file's kill tasks are carried only when it decides.</summary>
    [Fact]
    public void The_option_overrides_the_file_for_her_picks_and_says_so_and_the_file_carries_every_kill_task()
    {
        var settings = AutopilotSettingsFile.Parse("[Quests]\ntusk-female = command\ntusker-guard-kill-task = auto\n", null, Quests).Settings;
        var live = new AutopilotSettingsLive(File, () => null, _ => { }, new HashSet<string>(StringComparer.Ordinal), s => AutopilotGroundRules.Of(File, s), AutopilotGroundRules.Of(File, settings));
        var levelUp = new AutopilotOptions { Job = AutopilotJob.LevelUp };

        var byFile = levelUp.WithSettings(live);
        Assert.True(byFile.QuestsByFile);
        Assert.False(byFile.QuestPicks(30).Allows(Tusk));
        Assert.True(byFile.QuestPicks(30).Names(KillTask));
        Assert.Equal(QuestCatalog.All.Where(AutopilotSettingsFile.IsKillTask).Select(q => q.Key), byFile.KillTasks.Select(t => t.Key));

        var parsed = AutopilotOptions.FromArguments(Lifestone.Client.Options.CommandLineArgument.ParseAll(["--autopilot-job=level-up", "--autopilot-ladder-quests=tusks"]));
        Assert.Empty(parsed.Errors);
        Assert.True(parsed.QuestsGiven);
        var overridden = parsed.WithSettings(live);
        Assert.False(overridden.QuestsByFile);
        Assert.True(overridden.QuestPicks(30).Allows(Tusk));
        Assert.Empty(overridden.KillTasks);
        Assert.Contains(AutopilotGroundRules.Of(File, settings, questOverride: "tusks").Notes, n => n.StartsWith("--autopilot-ladder-quests=tusks overrides the settings file Autopilot-Test.ini", StringComparison.Ordinal));
        Assert.False(new AutopilotOptions { Job = AutopilotJob.LevelUp }.QuestsByFile); // no file read: the selection decides, as before
    }
}

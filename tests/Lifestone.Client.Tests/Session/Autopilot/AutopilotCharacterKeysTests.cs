using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The keys that say who the character is (docs/session.md section 220, "Who she is"): <c>plays_as</c>, <c>cheat_free</c>, <c>banks_with_buff_bot</c>, <c>endurance_for_coordination</c> and <c>look</c>. Each reads, is written back as it was read,
/// has the default a file without it gives, and refuses a word it does not know by name; together they make the character's policy (<see cref="CharacterPolicy.Of"/>), and the first files the launchers copy are what the code writes.
/// </summary>
public sealed class AutopilotCharacterKeysTests
{
    /// <summary>One key: its default, a word that is not the default, and the words the file refuses.</summary>
    private sealed record Key(string Name, string Default, string Other, string[] Bad);

    private static readonly Key[] Keys =
    [
        new("plays_as", "other", "climber", ["war-mage", "yes", ""]),
        new("cheat_free", "on", "off", ["true", "report"]),
        new("banks_with_buff_bot", "on", "off", ["true", "report"]),
        new("endurance_for_coordination", "off", "on", ["yes", "report"]),
        new("look", "none", "auburn-pigtails", ["blonde", "on"]),
    ];

    public static TheoryData<string> Names() => [.. Keys.Select(k => k.Name)];

    public static TheoryData<string, string> BadWords()
    {
        var data = new TheoryData<string, string>();
        foreach (var k in Keys)
        {
            foreach (var bad in k.Bad)
            {
                data.Add(k.Name, bad);
            }
        }

        return data;
    }

    private static Key Of(string name) => Keys.Single(k => k.Name == name);

    [Fact]
    public void The_keys_are_the_first_rows_of_Settings_each_read_at_the_start_with_no_option_of_its_own()
    {
        Assert.Equal(Keys.Select(k => k.Name), AutopilotSettingsFile.SettingKeys.Take(Keys.Length));
        foreach (var k in Keys)
        {
            var row = AutopilotSettingsFile.SettingRows.Single(r => r.Key == k.Name);
            Assert.True(row.AtStart);
            Assert.Null(row.Run); // nothing on the command line overrides who she is
            Assert.StartsWith($"; {k.Name}: ", row.Help, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_file_without_the_key_gives_the_keys_default(string name)
    {
        var k = Of(name);
        Assert.Empty(AutopilotSettingsFile.Parse("[Settings]\n").Problems);
        Assert.Equal(k.Default, AutopilotSettingsFile.SettingText(AutopilotSettingsFile.Parse("[Settings]\n").Settings, name));
        Assert.Equal(k.Default, AutopilotSettingsFile.SettingText(new AutopilotSettings(), name));
        Assert.Contains($"\r\n{name} = {k.Default}\r\n", AutopilotSettingsFile.Write(null, new AutopilotSettings()), StringComparison.Ordinal); // a new file holds every key
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_value_is_read_whatever_its_case_and_written_back_as_it_was_read(string name)
    {
        var k = Of(name);
        var text = $"[Settings]\n{name} = {k.Other}\n";
        var read = AutopilotSettingsFile.Parse(text);
        Assert.Empty(read.Problems);
        Assert.Equal(k.Other, AutopilotSettingsFile.SettingText(read.Settings, name));
        Assert.Contains($"\n{name} = {k.Other}\n", AutopilotSettingsFile.Write(text, read.Settings), StringComparison.Ordinal);
        Assert.Equal(k.Other, AutopilotSettingsFile.SettingText(AutopilotSettingsFile.Parse($"[Settings]\n{name} = {k.Other.ToUpperInvariant()}\n").Settings, name));
        Assert.NotEqual(k.Default, k.Other);
    }

    [Theory]
    [MemberData(nameof(BadWords))]
    public void A_bad_word_is_a_problem_by_name_and_the_default_stays(string name, string value)
    {
        var read = AutopilotSettingsFile.Parse($"[Settings]\n{name} = {value}\n");
        var problem = Assert.Single(read.Problems);
        Assert.Equal((2, AutopilotSettingsProblemKind.NotAWord), (problem.Line, problem.Kind));
        Assert.Contains(name, problem.Text, StringComparison.Ordinal);
        Assert.Equal(Of(name).Default, AutopilotSettingsFile.SettingText(read.Settings, name));
    }

    [Fact]
    public void Edit_sets_and_refuses_each_key_as_any_other_and_the_look_names_the_words_it_takes()
    {
        var set = AutopilotSettingsFile.Edit("[Settings]\r\n", "Settings", "plays_as", "climber", null);
        Assert.Null(set.Refusal);
        Assert.Contains("plays_as = climber", set.Text, StringComparison.Ordinal);
        var refused = AutopilotSettingsFile.Edit(set.Text, "Settings", "look", "blonde", null);
        Assert.Equal(AutopilotSettingsProblemKind.NotAWord, refused.Refusal);
        Assert.Contains("none | auburn-pigtails", refused.Detail, StringComparison.Ordinal);
        Assert.Equal(AutopilotSettingsProblemKind.NotAWord, AutopilotSettingsFile.Edit(set.Text, "Settings", "plays_as", "war-mage", null).Refusal);
    }

    [Fact]
    public void The_look_words_are_the_creation_looks_and_a_look_is_written_by_its_word()
    {
        Assert.Equal([ClimberLooks.AuburnPigtailsWord], ClimberLooks.All.Select(l => l.Word));
        Assert.Same(ClimberLooks.AuburnPigtails, ClimberLooks.Named("Auburn-Pigtails", out var known));
        Assert.True(known);
        Assert.Null(ClimberLooks.Named("none", out known));
        Assert.True(known);
        Assert.Null(ClimberLooks.Named("curly", out known));
        Assert.False(known);
        Assert.Equal("auburn-pigtails", ClimberLooks.WordOf(ClimberLooks.AuburnPigtails));
        Assert.Equal("none", ClimberLooks.WordOf(null));
        Assert.Equal("none", ClimberLooks.WordOf(new ClimberLooks.ClimberLook(1, ClimberLooks.AuburnPigtails.Look))); // a look the file has no word for reads as none
    }

    [Fact]
    public void The_keys_make_the_policy_and_the_policy_reads_nothing_else()
    {
        var settings = new AutopilotSettings { PlaysAs = AutopilotPlaysAs.Climber, CheatFree = false, BanksWithBuffBot = false, EnduranceForCoordination = true, Look = ClimberLooks.AuburnPigtails };
        var policy = CharacterPolicy.Of(settings);
        Assert.True(policy.WarLadder);
        Assert.Equal((false, false, true), (policy.CheatFree, policy.BanksWithBuffBot, policy.EnduranceForCoordination));
        Assert.Same(ClimberLooks.AuburnPigtails, policy.Look);
        Assert.Throws<ArgumentNullException>(() => CharacterPolicy.Of(null!));
    }

    [Fact]
    public void A_file_written_before_the_keys_reads_as_a_character_that_does_not_play_the_ladder_and_the_level_up_job_refuses_it_by_name()
    {
        // The first file of before the keys, and Qwinnie's of the sprint: every line it has stands, and none says plays_as.
        var old = AutopilotSettingsFile.Write("[Settings]\r\ngates = check\r\nloot = on\r\n", new AutopilotSettings());
        var withoutKeys = string.Join("\r\n", old.Split("\r\n").Where(l => !Keys.Any(k => l.StartsWith(k.Name + " ", StringComparison.Ordinal))));
        var read = AutopilotSettingsFile.Parse(withoutKeys);
        Assert.Empty(read.Problems);
        Assert.Equal(AutopilotPlaysAs.Other, read.Settings.PlaysAs);

        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, Climber = "Qwinnie" }.WithSettings(AutopilotLive(read.Settings, "Autopilot-Qwinnie.ini"));
        var refusal = AutopilotHostLogic.PolicyRefusal(options);
        Assert.NotNull(refusal);
        Assert.Contains("Autopilot-Qwinnie.ini", refusal, StringComparison.Ordinal);
        Assert.Contains("plays_as = climber", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void The_level_up_job_stops_at_once_by_name_with_no_file_read_and_with_a_file_that_does_not_say_climber_and_runs_with_one_that_does()
    {
        var job = new AutopilotOptions { Job = AutopilotJob.LevelUp, Climber = "Mary Jane" };
        var noFile = AutopilotHostLogic.PolicyRefusal(job);
        Assert.NotNull(noFile);
        Assert.Contains("no settings file was read for Mary Jane (Autopilot-Mary Jane.ini)", noFile, StringComparison.Ordinal);
        Assert.Contains("plays_as = climber", noFile, StringComparison.Ordinal);

        var other = job.WithSettings(AutopilotLive(AutopilotSettingsFile.Parse("[Settings]\nplays_as = other\n").Settings, "Autopilot-Mary Jane.ini"));
        Assert.Contains("Autopilot-Mary Jane.ini does not say plays_as = climber", AutopilotHostLogic.PolicyRefusal(other), StringComparison.Ordinal);

        var climber = job.WithSettings(AutopilotLive(AutopilotSettingsFile.Parse("[Settings]\nplays_as = climber\n").Settings, "Autopilot-Mary Jane.ini"));
        Assert.Null(AutopilotHostLogic.PolicyRefusal(climber));
        Assert.Null(AutopilotHostLogic.PolicyRefusal(job with { CharacterPolicy = Policies.Climber() })); // a host with no store, given the file's policy (--settings-file)

        // No other job is a ladder job: the den job plays BSD Mage as before.
        Assert.Null(AutopilotHostLogic.PolicyRefusal(new AutopilotOptions()));
    }

    /// <summary>One line makes a war mage's file a climber's. It does not make one a swordsman's: every line the file leaves out reads as hers, so his refusal names his first file.</summary>
    [Fact]
    public void A_file_with_no_role_is_mended_by_one_line_for_a_war_mage_and_by_his_first_file_for_the_swordsman()
    {
        static string Refused(string climber) => AutopilotHostLogic.PolicyRefusal(
            new AutopilotOptions { Job = AutopilotJob.LevelUp, Climber = climber }.WithSettings(AutopilotLive(new AutopilotSettings(), AutopilotSettingsFile.FileName(climber))))!;

        Assert.EndsWith("; add plays_as = climber to it (a first file from tools/templates has it)", Refused("Qwinnie"), StringComparison.Ordinal);
        foreach (var typed in new[] { "Hazzard", "hazzard" })
        {
            Assert.EndsWith("; set it aside and start from tools/templates/Autopilot-Hazzard.ini, which has it and the rest of his values", HisWords.Of(Refused(typed)), StringComparison.Ordinal);
            Assert.DoesNotContain("add plays_as", Refused(typed), StringComparison.Ordinal);
        }

        Assert.True(File.Exists(Path.Combine(RepositoryFiles.Root, "tools", "templates", "Autopilot-Hazzard.ini")));
    }

    /// <summary>A line a swordsman's file leaves out has his value, wherever the role's line stands, and a line it has wins. The same lines left out of the war mage's file, or of a file with no role, keep the settings' own defaults.</summary>
    [Fact]
    public void A_line_a_swordsmans_file_leaves_out_has_his_value_and_not_the_war_mages()
    {
        static (bool Bank, bool Loot, string Round, bool Every, object Cutover, bool Villa) Values(AutopilotSettings s) => (s.BanksWithBuffBot, s.Loot, CharacterPolicy.Of(s).BuffBotRound.Key, s.EverySpell, s.SelfBuffCutover, s.Villa);
        static AutopilotSettings Read(params string[] lines) => AutopilotSettingsFile.Parse("[Settings]\n" + string.Join('\n', lines) + "\n").Settings;

        var his = AutopilotSettingsFile.FirstSwordsman();
        Assert.Equal(Values(his), Values(Read("plays_as = fighter")));
        Assert.False(his.BanksWithBuffBot);
        Assert.Equal(Values(his) with { Bank = true, Villa = false }, Values(Read("banks_with_buff_bot = on", "plays_as = fighter", "villa = off")));

        var defaults = Values(new AutopilotSettings());
        Assert.NotEqual(Values(his), defaults);
        Assert.Equal(defaults, Values(Read("plays_as = climber")));
        Assert.Equal(defaults, Values(Read("plays_as = other")));
        Assert.Equal(defaults, Values(Read("; plays_as = fighter")));
    }

    /// <summary>
    /// A climber of the game's table plays its row's role and no other, whichever file its run was given and in whatever case its name was typed. The refusal says the word the file has and the word it must have. A character outside the table plays what
    /// its file says.
    /// </summary>
    [Fact]
    public void A_climber_of_the_table_is_refused_under_the_other_roles_file()
    {
        AutopilotOptions Job(string climber, string word, string file) =>
            new AutopilotOptions { Job = AutopilotJob.LevelUp, Climber = climber }.WithSettings(AutopilotLive(AutopilotSettingsFile.Parse($"[Settings]\nplays_as = {word}\n").Settings, file));

        Assert.Equal(
            "the level-up job plays the swordsman's ladder for Hazzard, and Autopilot-other.ini says plays_as = climber, which is the war mage's: Hazzard's file must say plays_as = fighter (set it aside and start from tools/templates/Autopilot-Hazzard.ini, which has it and the rest of his values)",
            HisWords.Of(AutopilotHostLogic.PolicyRefusal(Job("Hazzard", "climber", "Autopilot-other.ini"))!));
        foreach (var her in new[] { "Winnie", "Qwinnie", "qwinnie" })
        {
            Assert.Equal(
                $"the level-up job plays the war mage's ladder for {her}, and Autopilot-Hazzard.ini says plays_as = fighter, which is the swordsman's: {her}'s file must say plays_as = climber (a first file from tools/templates has it)",
                AutopilotHostLogic.PolicyRefusal(Job(her, "fighter", "Autopilot-Hazzard.ini")));
            Assert.Null(AutopilotHostLogic.PolicyRefusal(Job(her, "climber", "Autopilot-Qwinnie.ini")));
        }

        Assert.Null(AutopilotHostLogic.PolicyRefusal(Job("Hazzard", "fighter", "Autopilot-Hazzard.ini")));
        Assert.Null(AutopilotHostLogic.PolicyRefusal(Job("Dora", "fighter", "Autopilot-Dora.ini")));

        // With no role in the file, and with no file, the word asked for is the row's.
        Assert.Contains("the swordsman's ladder, and Autopilot-Hazzard.ini does not say plays_as = fighter: ", AutopilotHostLogic.PolicyRefusal(Job("Hazzard", "other", "Autopilot-Hazzard.ini")), StringComparison.Ordinal);
        var bare = new AutopilotOptions { Job = AutopilotJob.LevelUp, Climber = "Hazzard" };
        Assert.Contains("no settings file was read for Hazzard (Autopilot-Hazzard.ini)", AutopilotHostLogic.PolicyRefusal(bare), StringComparison.Ordinal);
        Assert.Contains("plays_as = fighter in that file", AutopilotHostLogic.PolicyRefusal(bare), StringComparison.Ordinal);
        Assert.Contains("the settings file given says plays_as = climber", AutopilotHostLogic.PolicyRefusal(bare with { CharacterPolicy = Policies.Climber() }), StringComparison.Ordinal); // a host with no store (--settings-file)
    }

    [Fact]
    public void The_rules_of_a_file_carry_its_policy_from_the_start_and_a_line_changed_in_play_does_not_move_it()
    {
        var climbing = AutopilotSettingsFile.Parse("[Settings]\nplays_as = climber\n").Settings;
        var live = AutopilotLive(climbing, "Autopilot-Test.ini");
        Assert.True(live.Rules.Policy.WarLadder);
        var rules = live.Rules;
        Assert.Same(rules.Policy, new AutopilotOptions().WithSettings(live).CharacterPolicy); // the options carry the rules' policy

        var edited = AutopilotSettingsFile.Parse("[Settings]\nplays_as = other\n").Settings;
        var later = AutopilotGroundRules.Of("Autopilot-Test.ini", edited, null, rules.Policy, null); // what the host's closure builds: the start's policy over the new values
        Assert.True(later.Policy.WarLadder);
        Assert.Equal(AutopilotPlaysAs.Other, later.Settings.PlaysAs);
    }

    [Fact]
    public void The_rules_read_the_policy_from_the_file_unless_given_one_and_it_decides_whether_grant_is_refused()
    {
        var grant = (string plays) => AutopilotSettingsFile.Parse($"[Settings]\nplays_as = {plays}\nrestock = grant\n").Settings;

        var climber = AutopilotGroundRules.Of("Autopilot-Test.ini", grant("climber"));
        Assert.Equal(AutopilotRestock.Trip, climber.Restock); // a cheat-free climber's grant is a trip
        Assert.Contains(AutopilotRestockRule.GrantRefusedLine("Autopilot-Test.ini"), climber.Notes);

        var other = AutopilotGroundRules.Of("Autopilot-Test.ini", grant("other"));
        Assert.Equal(AutopilotRestock.Grant, other.Restock); // any other character may be granted
        Assert.DoesNotContain(AutopilotRestockRule.GrantRefusedLine("Autopilot-Test.ini"), other.Notes);

        var given = AutopilotGroundRules.Of("Autopilot-Test.ini", grant("other"), null, Policies.Climber()); // the policy of the start, whatever the values now say
        Assert.Equal(AutopilotRestock.Trip, given.Restock);
        Assert.Same(Policies.Climber().KeepAsideDefault, given.Policy.KeepAsideDefault);
    }

    [Fact]
    public void The_options_carry_the_rules_policy_before_the_one_a_host_gave_and_none_without_either()
    {
        var bare = new AutopilotOptions();
        Assert.Null(bare.CharacterPolicy);
        var given = bare with { CharacterPolicy = Policies.TestClimber() };
        Assert.False(given.CharacterPolicy!.CheatFree);
        var live = AutopilotLive(AutopilotSettingsFile.Parse("[Settings]\nplays_as = climber\n").Settings, "Autopilot-Test.ini");
        Assert.True(given.WithSettings(live).CharacterPolicy!.CheatFree); // the file's rules win: the policy is the character's file's
    }

    [Fact]
    public void A_state_carries_the_policy_and_starts_with_none_of_the_climbers()
    {
        var state = new GameState();
        Assert.Same(CharacterPolicy.Other, state.Policy);
        state.Policy = Policies.Climber();
        Assert.True(state.Policy.CheatFree);
    }

    private static AutopilotSettingsLive AutopilotLive(AutopilotSettings settings, string file)
    {
        var rules = AutopilotGroundRules.Of(file, settings);
        return new AutopilotSettingsLive(file, () => null, _ => { }, new HashSet<string>(), s => rules, rules);
    }

    /// <summary>The three files a launcher copies are exactly what the code writes (the first file of a climber and of the live test character; Qwinnie's is the sprint's, in <c>AutopilotGroundRulesTests</c>), and each reads with no problem.</summary>
    [Theory]
    [InlineData("Autopilot-Winnie.ini", "climber")]
    [InlineData("Autopilot-Dora.ini", "test")]
    public void The_first_files_the_launchers_copy_are_what_the_code_writes(string file, string which)
    {
        var read = Template(file, which == "climber" ? AutopilotSettingsFile.FirstClimberText() : AutopilotSettingsFile.FirstTestClimberText());
        Assert.Equal(AutopilotPlaysAs.Climber, read.Settings.PlaysAs);
        var first = AutopilotSettingsFile.First();
        Assert.Equal(first.Ladder.Select(b => (b.From, b.To, string.Join(",", b.Grounds))), read.Settings.Ladder.Select(b => (b.From, b.To, string.Join(",", b.Grounds)))); // the same ladder and grounds as the first file the game writes: her play is the same
        Assert.Equal((first.Loot, first.Finish, first.TimerToLevel), (read.Settings.Loot, read.Settings.Finish, read.Settings.TimerToLevel));
    }

    /// <summary>What the swordsman's file says, key by key, whatever the defaults of a new file become.</summary>
    private static readonly (string Key, string Word)[] SwordsmansWords =
    [
        ("plays_as", "fighter"), ("cheat_free", "on"), ("banks_with_buff_bot", "off"), ("endurance_for_coordination", "off"), ("look", "none"), ("loot", "on"), ("buff_bot", "on"), ("buff_bot_word", "sword"),
        ("stop_at_level", "none"), ("stop_after_minutes", "none"), ("finish", "none"), ("timer_to_level", "none"), ("loyalty_from_level", "none"), ("koji_portals", "off"), ("daily_quests", "off"), ("villa", "on"),
        ("every_spell", "off"), ("salvage", "off"), ("self_buff_cutover", "off"), ("pc_window", "1920x1080"),
    ];

    /// <summary>The swordsman's file is what the code writes over his own ladder: its rungs' grounds at their levels, every other ground and every quest by an order only, and the rest of the first file as every climber's.</summary>
    [Fact]
    public void The_swordsmans_first_file_is_what_the_code_writes_over_his_own_ladder()
    {
        const string file = "Autopilot-Hazzard.ini";
        var settings = Template(file, AutopilotSettingsFile.FirstSwordsmanText()).Settings;
        Assert.Equal(SwordsmansWords, SwordsmansWords.Select(w => (w.Key, AutopilotSettingsFile.SettingText(settings, w.Key))));

        var ladder = LadderLoader.For(CharacterRole.Fighter);
        Assert.Equal(
            ladder.Rungs.Where(r => r.Kind == LadderRungKind.Ground).Select(r => (r.Band.From, r.Band.To, string.Join(",", r.Alternates.Where(a => !a.Pending).Select(a => a.GroundKey).Prepend(r.GroundKey)))),
            settings.Ladder.Select(b => (b.From, b.To, string.Join(",", b.Grounds))));
        Assert.Equal(GroundCatalog.All.Select(g => g.Key).Order(StringComparer.Ordinal), settings.Grounds.Keys.Order(StringComparer.Ordinal));
        Assert.All(settings.Grounds.Where(g => settings.RangeOf(g.Key) is null), g => Assert.Equal(AutopilotGroundUse.Command, g.Value));

        var first = AutopilotSettingsFile.First();
        Assert.Equal(first.LootLines, settings.LootLines);
        Assert.Equal(first.Items, settings.Items);

        var rules = AutopilotGroundRules.Of(file, settings);
        Assert.Same(ladder, rules.Ladder);
        Assert.Empty(rules.LadderHeld);
        Assert.Empty(rules.Notes);
    }

    /// <summary>
    /// A file's quests are those its character is given, a quest starting out with the same word for each who has it. One that is not the character's is refused by name to its own pick and to an order, whatever word a line
    /// has for it, and such a line is no problem of the file's.
    /// </summary>
    [Fact]
    public void A_file_holds_the_quests_of_its_character_and_refuses_the_others_by_name()
    {
        var hers = AutopilotSettingsFile.QuestDefaults(CharacterRole.WarMage).ToDictionary(q => q.Key, q => q.Value, StringComparer.Ordinal);
        var his = AutopilotSettingsFile.QuestDefaults(CharacterRole.Fighter);
        Assert.Equal(AutopilotSettingsFile.QuestDefaults(), AutopilotSettingsFile.QuestDefaults(CharacterRole.WarMage));
        Assert.Contains(his, q => q.Value == AutopilotQuestUse.Auto);
        Assert.All(his, q => Assert.True(!hers.TryGetValue(q.Key, out var word) || word == q.Value, q.Key));

        var left = QuestCatalog.NotFor(CharacterRole.Fighter);
        Assert.NotEmpty(left);
        var named = "[Settings]\nplays_as = fighter\n[Quests]\n" + string.Concat(left.Select(n => n.Quest.Key + " = auto\n"));
        var read = AutopilotSettingsFile.Parse(named, null, AutopilotSettingsFile.QuestKeys());
        Assert.Empty(read.Problems);
        foreach (var rules in new[] { AutopilotGroundRules.Of("bare", AutopilotSettingsFile.Parse("[Settings]\nplays_as = fighter\n").Settings), AutopilotGroundRules.Of("named", read.Settings), AutopilotGroundRules.Of("his", AutopilotSettingsFile.FirstSwordsman()) })
        {
            Assert.All(left, n => Assert.All(new[] { QuestTaker.Self, QuestTaker.Order }, taker =>
                Assert.Equal($"not-offered: {n.Quest.Key} is no quest for the swordsman: {n.Why}", rules.QuestRefusal(n.Quest.Key, taker, 90))));
            Assert.All(his, q => Assert.Null(rules.QuestRefusal(q.Key, QuestTaker.Order, 20)));
        }

        Assert.Empty(left.Select(n => n.Quest.Key).Intersect(AutopilotSettingsFile.FirstSwordsman().Quests.Keys));
    }

    /// <summary>The start says once which quests are left out for the character, each with its reason. With none left out there is no line.</summary>
    [Fact]
    public void The_start_names_each_quest_left_out_and_why()
    {
        const string Recall = "one of its steps is a recall by spell, and no spell is cast in the field";
        Assert.Equal(
            "quests left out for the swordsman, whoever asks for them: atlan-wand: it asks for War Magic, a skill that is never trained; "
            + $"burun-history: {Recall}; diamond-heart-trade: {Recall}; lady-aerfalle-easy: {Recall}; repaired-shadow-stone: {Recall}",
            AutopilotGroundRules.Of("Autopilot-Hazzard.ini", AutopilotSettingsFile.FirstSwordsman()).QuestsLeftOut);
        Assert.All(new[] { AutopilotSettingsFile.First(), AutopilotSettingsFile.FirstClimber(), AutopilotSettingsFile.Sprint(), AutopilotSettingsFile.FirstTestClimber() }, hers =>
            Assert.Equal(QuestCatalog.NotFor(CharacterRole.WarMage).Count > 0, AutopilotGroundRules.Of("hers", hers).QuestsLeftOut is not null));

        var host = System.IO.File.ReadAllText(RepositoryFiles.PathOf("src", "Lifestone.Game", "scripts", "Preferences", "AutopilotSettingsHost.cs"));
        Assert.Contains("if (rules.QuestsLeftOut is { } leftOut)\n        {\n            Log.Info(\"autopilot\", \"autopilot settings: \" + leftOut, ", host, StringComparison.Ordinal);
    }

    /// <summary>A file's quest keys are checked before it has said its role, so they hold every role's quests, and every role's ladder leaves the same first quests out.</summary>
    [Fact]
    public void The_keys_a_file_may_hold_are_every_roles_quests()
    {
        var roles = new[] { CharacterRole.WarMage, CharacterRole.Fighter };
        Assert.All(roles, role => Assert.Subset(AutopilotSettingsFile.QuestKeys().ToHashSet(), AutopilotSettingsFile.QuestDefaults(role).Select(q => q.Key).ToHashSet()));
        Assert.All(roles, role => Assert.Equal(AutopilotSettingsFile.AllQuestKeys().Except(AutopilotSettingsFile.QuestKeys()).Order(StringComparer.Ordinal),
            LadderLoader.For(role).Rungs.Where(r => r.Kind == LadderRungKind.Quest).SelectMany(r => r.QuestKeys).Order(StringComparer.Ordinal)));
    }

    /// <summary>A launcher's template read with no problem, after its text is held to what the code writes.</summary>
    private static AutopilotSettingsRead Template(string file, string written)
    {
        var path = RepositoryFiles.PathOf("tools", "templates", file);
        var expected = written.Replace("\r\n", "\n", StringComparison.Ordinal);
        var text = System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal) : string.Empty;
        if (text != expected)
        {
            var fresh = RepositoryFiles.PathOf("cache", "autopilot-settings", file);
            Directory.CreateDirectory(Path.GetDirectoryName(fresh)!);
            System.IO.File.WriteAllText(fresh, expected);
            Assert.Fail($"tools/templates/{file} is not what AutopilotSettingsFile writes; the expected text is in {fresh}: copy it over the template");
        }

        var read = AutopilotSettingsFile.Parse(text, GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal));
        Assert.Empty(read.Problems);
        return read;
    }
}

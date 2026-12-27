using Lifestone.Client.Diagnostics;
using Lifestone.Client.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The keys that hold a rule of play of the fight, the death handler, the gear judges, the planner's gem, the walks, the ground checks and the player's rules (docs/session.md section 220, "Read at the start"): each key reads,
/// is written back as it was read, has the option's own default when the file lacks it, reaches the parsed option, and gives way to an option given on the command line, which the run says it overrides. The keys the session
/// and the ground checks read are also laid on the live session and as the run's ground switches, which are process-wide: the tests run alone and leave the defaults laid.
/// </summary>
[Collection(GroundSwitchesCollection.Name)]
public sealed class AutopilotSettingsPlayKeysTests : IDisposable
{
    public void Dispose() => GroundSwitches.Lay(GroundSwitches.Defaults);

    /// <summary>One key: its option, the option's own default as its catalog says it, a file word that is not the default, a word given on the command line, the words the file refuses, and the parser that reads the option.</summary>
    private sealed record PlayKey(string Key, string Option, string Default, string FileWord, string Given, string[] Bad, Func<IReadOnlyList<CommandLineArgument>, (string Word, IReadOnlyList<string> Errors)> Read);

    private static string OnOff(bool on) => on ? "on" : "off";

    private static string Word<T>(T value)
        where T : struct, Enum => AutopilotSettingsFile.Word(value);

    private static (string Word, IReadOnlyList<string> Errors) FightOf(IReadOnlyList<CommandLineArgument> a, Func<FightOptions, string> get)
    {
        var o = FightOptions.FromArguments(a);
        return (get(o), o.Errors);
    }

    private static (string Word, IReadOnlyList<string> Errors) DeathOf(IReadOnlyList<CommandLineArgument> a, Func<DeathOptions, string> get)
    {
        var o = DeathOptions.FromArguments(a);
        return (get(o), o.Errors);
    }

    private static (string Word, IReadOnlyList<string> Errors) AutopilotOf(IReadOnlyList<CommandLineArgument> a, Func<AutopilotOptions, string> get)
    {
        var o = AutopilotOptions.FromArguments(a);
        return (get(o), o.Errors);
    }

    private static (string Word, IReadOnlyList<string> Errors) VitalsOf(IReadOnlyList<CommandLineArgument> a, Func<VitalsOptions, string> get)
    {
        var o = VitalsOptions.FromArguments(a);
        return (get(o), o.Errors);
    }

    private static (string Word, IReadOnlyList<string> Errors) SessionOf(IReadOnlyList<CommandLineArgument> a, Func<SessionOptions, string> get)
    {
        var o = SessionOptions.FromArguments(a);
        return (get(o), o.Errors);
    }

    private static readonly PlayKey[] Keys =
    [
        new("fight_hold_spot", FightOptions.HoldSpotOption, "report", "on", "off", ["maybe"], a => FightOf(a, o => Word(o.HoldSpot))),
        new("fight_walk_worth", FightOptions.WalkWorthOption, "on", "report", "off", ["maybe"], a => FightOf(a, o => Word(o.WalkWorth))),
        new("fight_life_through", FightOptions.LifeThroughOption, "on", "off", "on", ["yes", "report"], a => FightOf(a, o => OnOff(o.LifeThrough))),
        new("fight_survival_mana", FightOptions.SurvivalManaOption, "off", "on", "off", ["1", "report"], a => FightOf(a, o => OnOff(o.SurvivalMana))),
        new("fight_ignore_line", FightOptions.IgnoreLineOption, "off", "on", "off", ["true"], a => FightOf(a, o => OnOff(o.IgnoreLine))),
        new("death_rebuff", DeathOptions.RebuffOption, "on", "off", "on", ["yes"], a => DeathOf(a, o => OnOff(o.Rebuff))),
        new("death_recover_corpse", DeathOptions.RecoverCorpseOption, "on", "off", "on", ["no"], a => DeathOf(a, o => OnOff(o.RecoverCorpse))),
        new("gear_spares", AutopilotOptions.GearSparesOption, "report", "on", "off", ["maybe"], a => AutopilotOf(a, o => Word(o.GearSpares))),
        new("outfit_score", AutopilotOptions.OutfitScoreOption, "on", "off", "report", ["maybe"], a => AutopilotOf(a, o => Word(o.OutfitScore))),
        new("outfit_search", AutopilotOptions.OutfitSearchOption, "on", "report", "off", ["maybe"], a => AutopilotOf(a, o => Word(o.OutfitSearch))),
        new("outfit_field", AutopilotOptions.OutfitFieldOption, "off", "on", "report", ["maybe"], a => AutopilotOf(a, o => Word(o.OutfitField))),
        new("hub_gem", AutopilotOptions.HubGemOption, "on", "off", "on", ["yes"], a => AutopilotOf(a, o => OnOff(o.HubGem))),
        new("travel_aggro", SessionOptions.TravelAggroOption, "pull", "report", "off", ["maybe", "on"], a => SessionOf(a, o => Word(o.TravelAggro))),
        new("walk_portal_run", SessionOptions.WalkPortalRunOption, "on", "off", "report", ["maybe"], a => SessionOf(a, o => Word(o.WalkPortalRun))),
        new("hop_use_reach", SessionOptions.HopUseReachOption, "on", "report", "off", ["maybe", "pull"], a => SessionOf(a, o => Word(o.HopUseReach))),
        new("walk_losing_group", SessionOptions.WalkLosingGroupOption, "cost", "wall", "cost", ["maybe", "on"], a => SessionOf(a, o => Word(o.LosingGroup))),
        new("lever_doors", SessionOptions.LeverDoorsOption, "on", "off", "on", ["yes", "report"], a => SessionOf(a, o => OnOff(o.LeverDoors))),
        new("building_legs", SessionOptions.BuildingLegsOption, "off", "on", "off", ["true", "report"], a => SessionOf(a, o => OnOff(o.BuildingLegs))),
        new("walk_awareness", SessionOptions.WalkAwarenessOption, "own", "pinned", "own", ["maybe", "on"], a => SessionOf(a, o => Word(o.WalkAwareness))),
        new("player_rules", SessionOptions.PlayerRulesOption, "on", "off", "on", ["yes", "report"], a => SessionOf(a, o => OnOff(o.PlayerRules))),
        new("leave_by_recall", LeaveByRecall.Option, "off", "on", "off", ["yes", "report"], a => SessionOf(a, o => OnOff(o.LeaveByRecall))),
        new("exit_portal_cells", ExitPortalCells.Option, "closed", "clearance", "closed", ["no-go", "on"], a => SessionOf(a, o => Word(o.ExitPortalCells))),
        new("plate_crossing", PlateCrossingPrice.Option, "off", "priced", "off", ["maybe", "on"], a => SessionOf(a, o => Word(o.PlateCrossing))),
        new("vitals_infight_potion", VitalsOptions.InFightPotionOption, "on", "off", "on", ["yes", "report"], a => VitalsOf(a, o => OnOff(o.InFightPotion))),
    ];

    public static TheoryData<string> Names()
    {
        var data = new TheoryData<string>();
        foreach (var k in Keys)
        {
            data.Add(k.Key);
        }

        return data;
    }

    public static TheoryData<string, string> BadWords()
    {
        var data = new TheoryData<string, string>();
        foreach (var k in Keys)
        {
            foreach (var bad in k.Bad)
            {
                data.Add(k.Key, bad);
            }
        }

        return data;
    }

    private static PlayKey Of(string key) => Keys.Single(k => k.Key == key);

    private static IReadOnlyList<CommandLineArgument> Parse(IEnumerable<string> args) => CommandLineArgument.ParseAll(args);

    private sealed class Lines(List<string> said) : ILogSink
    {
        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) => said.Add(message);
    }

    [Fact]
    public void Every_key_is_a_row_of_the_table_that_hands_its_value_to_a_registered_option_at_a_turn_of_its_own()
    {
        foreach (var k in Keys)
        {
            var row = AutopilotSettingsFile.SettingRows.Single(r => r.Key == k.Key);
            Assert.Equal(k.Key is not ("fight_survival_mana" or "gear_spares" or "outfit_score" or "outfit_search" or "outfit_field" or "vitals_infight_potion"), row.AtStart);
            Assert.Equal(k.Option, row.Run!.Option);
            Assert.True(OptionCatalog.Registry.IsKnown(k.Option), k.Option);
        }

        var runs = AutopilotSettingsFile.SettingRows.Where(r => r.Run is not null).Select(r => r.Run!).ToList();
        Assert.Equal(runs.Count, runs.Select(r => r.Place).Distinct().Count()); // each row has its own turn among the options added
        Assert.Equal(runs.Count, runs.Select(r => r.Option).Distinct(StringComparer.Ordinal).Count()); // and each option has one row
    }

    /// <summary>A file without the key hands the option the value it holds when nothing is given: the key's default is the option's own, as the catalog says it.</summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void A_file_without_the_key_plays_as_the_option_does_alone(string key)
    {
        var k = Of(key);
        var (args, notes) = AutopilotDisplay.Switches([], AutopilotSettingsFile.Parse("[Settings]\n").Settings, "f");
        Assert.Empty(notes);
        Assert.Single(args, a => a.StartsWith(k.Option + "=", StringComparison.Ordinal));
        var alone = k.Read([]);
        var withFile = k.Read(Parse(args));
        Assert.Empty(alone.Errors);
        Assert.Empty(withFile.Errors);
        Assert.Equal(k.Default, alone.Word);
        Assert.Equal(alone.Word, withFile.Word);
        Assert.Equal(alone.Word, AutopilotSettingsFile.SettingText(new AutopilotSettings(), key));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_value_is_read_whatever_its_case_written_back_as_read_and_reaches_the_option(string key)
    {
        var k = Of(key);
        var text = $"[Settings]\n{key} = {k.FileWord}\n";
        var read = AutopilotSettingsFile.Parse(text);
        Assert.Empty(read.Problems);
        Assert.Equal(k.FileWord, AutopilotSettingsFile.SettingText(read.Settings, key));
        Assert.Contains($"\n{key} = {k.FileWord}\n", AutopilotSettingsFile.Write(text, read.Settings), StringComparison.Ordinal);
        Assert.Equal(k.FileWord, AutopilotSettingsFile.SettingText(AutopilotSettingsFile.Parse($"[Settings]\n{key} = {k.FileWord.ToUpperInvariant()}\n").Settings, key));

        var (args, notes) = AutopilotDisplay.Switches([], read.Settings, "f");
        Assert.Empty(notes);
        var parsed = k.Read(Parse(args));
        Assert.Empty(parsed.Errors);
        Assert.Equal(k.FileWord, parsed.Word);
        Assert.NotEqual(k.Read([]).Word, parsed.Word); // the row's example is not the default
    }

    [Theory]
    [MemberData(nameof(BadWords))]
    public void A_bad_word_is_a_problem_by_name_and_the_default_stays(string key, string value)
    {
        var read = AutopilotSettingsFile.Parse($"[Settings]\n{key} = {value}\n");
        var problem = Assert.Single(read.Problems);
        Assert.Equal((2, AutopilotSettingsProblemKind.NotAWord), (problem.Line, problem.Kind));
        Assert.Equal(Of(key).Default, AutopilotSettingsFile.SettingText(read.Settings, key));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void An_option_given_wins_for_the_run_and_the_game_says_it_overrides_the_file(string key)
    {
        var k = Of(key);
        var read = AutopilotSettingsFile.Parse($"[Settings]\n{key} = {k.FileWord}\n");
        var given = $"{k.Option}={k.Given}";
        var (args, notes) = AutopilotDisplay.Switches([given], read.Settings, "f");
        Assert.Single(args, a => a.StartsWith(k.Option + "=", StringComparison.Ordinal));
        var parsed = k.Read(Parse(args));
        Assert.Empty(parsed.Errors);
        Assert.Equal(k.Given, parsed.Word);
        Assert.Contains(notes, n => n.StartsWith($"{given} overrides the settings file: f says {key} = {k.FileWord}", StringComparison.Ordinal));
    }

    /// <summary>The sprint opts into field upgrades. Other play keys in this table keep their defaults.</summary>
    [Fact]
    public void Qwinnies_template_enables_field_upgrades_and_keeps_the_other_play_defaults()
    {
        var read = AutopilotSettingsFile.Parse(File.ReadAllText(RepositoryFiles.PathOf("tools", "templates", "Autopilot-Qwinnie.ini")));
        Assert.Empty(read.Problems);
        Assert.All(Keys, k => Assert.Equal(k.Key == "outfit_field" ? "on" : k.Default, AutopilotSettingsFile.SettingText(read.Settings, k.Key)));
    }

    /// <summary>The options that need another judge read off without it and say so by their named TODO: the key hands the word over and leaves that to the option, and its note names what it needs.</summary>
    [Fact]
    public void A_key_that_needs_another_judge_leaves_the_option_to_read_off_and_says_what_it_needs()
    {
        var read = AutopilotSettingsFile.Parse("[Settings]\noutfit_score = off\noutfit_search = on\noutfit_field = on\ngear_spares = on\n");
        Assert.Empty(read.Problems);
        var (args, _) = AutopilotDisplay.Switches([], read.Settings, "f");
        var lines = AutopilotOptions.FromArguments(Parse(args)).GearJudgeLines();
        Assert.Contains(OutfitScoreDesk.SearchNeedsScoreTodo, lines);
        Assert.Contains(OutfitScoreDesk.FieldNeedsSearchTodo, lines);
        Assert.DoesNotContain(lines, l => l.Contains("the spare rule", StringComparison.Ordinal)); // the spare rule logs nothing without the judges it needs

        string Help(string key) => AutopilotSettingsFile.SettingRows.Single(r => r.Key == key).Help;
        Assert.Contains("needs outfit_score", Help("outfit_search"), StringComparison.Ordinal);
        Assert.Contains("needs outfit_search on and outfit_score", Help("outfit_field"), StringComparison.Ordinal);
        Assert.Contains("needs gear_keep, outfit_search and outfit_score", Help("gear_spares"), StringComparison.Ordinal);
    }

    /// <summary>The keys the session reads, which the game lays on the live session at its start.</summary>
    private static readonly string[] SessionKeys = ["travel_aggro", "walk_portal_run", "hop_use_reach", "walk_losing_group", "lever_doors", "building_legs", "walk_awareness", "player_rules", "plate_crossing", "leave_by_recall", "exit_portal_cells"];

    public static TheoryData<string> SessionNames()
    {
        var data = new TheoryData<string>();
        foreach (var key in SessionKeys)
        {
            data.Add(key);
        }

        return data;
    }

    /// <summary>The word the live session holds for a session key, read where its walks and casts read it.</summary>
    private static string Held(string key, GameSession session)
    {
        var walks = session.State.Objects.WalkAwareness;
        return key switch
        {
            "travel_aggro" => Word(walks.TravelAggro),
            "walk_portal_run" => Word(walks.WalkPortalRun),
            "hop_use_reach" => Word(walks.HopUseReach),
            "walk_losing_group" => Word(walks.LosingGroup),
            "walk_awareness" => Word(walks.Mode),
            "lever_doors" => OnOff(walks.LeverDoors),
            "building_legs" => OnOff(walks.BuildingLegs),
            "player_rules" => OnOff(session.PlayerRules),
            "plate_crossing" => Word(walks.PlateCrossing),
            "leave_by_recall" => OnOff(GroundSwitches.Laid.LeaveByRecallOn),
            "exit_portal_cells" => Word(GroundSwitches.Laid.ExitCells),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "not a key the session reads"),
        };
    }

    /// <summary>A live session as the bootstrap makes it from the launch's arguments.</summary>
    private static LiveHarness SessionMadeFrom(IEnumerable<string> launch) => new(record: false, options: SessionOptions.FromArguments(Parse(["--account=test", .. launch])));

    /// <summary>The session is made before the file is read, so the file's keys that the session reads are laid on the live session: the file's value, or the given option's, with one line when a value changes.</summary>
    [Theory]
    [InlineData("travel_aggro", "pull", null, "pull", false)]
    [InlineData("travel_aggro", "report", null, "report", true)]
    [InlineData("travel_aggro", "off", null, "off", true)]
    [InlineData("travel_aggro", "off", "report", "report", false)]
    [InlineData("walk_portal_run", "on", null, "on", false)]
    [InlineData("walk_portal_run", "report", null, "report", true)]
    [InlineData("walk_portal_run", "off", null, "off", true)]
    [InlineData("walk_portal_run", "off", "report", "report", false)]
    [InlineData("hop_use_reach", "on", null, "on", false)]
    [InlineData("hop_use_reach", "report", null, "report", true)]
    [InlineData("hop_use_reach", "off", null, "off", true)]
    [InlineData("hop_use_reach", "off", "report", "report", false)]
    [InlineData("walk_losing_group", "cost", null, "cost", false)]
    [InlineData("walk_losing_group", "wall", null, "wall", true)]
    [InlineData("walk_losing_group", "wall", "cost", "cost", false)]
    [InlineData("lever_doors", "on", null, "on", false)]
    [InlineData("lever_doors", "off", null, "off", true)]
    [InlineData("lever_doors", "on", "off", "off", false)]
    [InlineData("building_legs", "off", null, "off", false)]
    [InlineData("building_legs", "on", null, "on", true)]
    [InlineData("building_legs", "on", "off", "off", false)]
    [InlineData("walk_awareness", "own", null, "own", false)]
    [InlineData("walk_awareness", "pinned", null, "pinned", true)]
    [InlineData("walk_awareness", "pinned", "own", "own", false)]
    [InlineData("player_rules", "on", null, "on", false)]
    [InlineData("player_rules", "off", null, "off", true)]
    [InlineData("player_rules", "on", "off", "off", false)]
    [InlineData("plate_crossing", "off", null, "off", false)]
    [InlineData("plate_crossing", "priced", null, "priced", true)]
    [InlineData("plate_crossing", "priced", "off", "off", false)]
    [InlineData("leave_by_recall", "off", null, "off", false)]
    [InlineData("leave_by_recall", "on", null, "on", true)]
    [InlineData("leave_by_recall", "on", "off", "off", false)]
    [InlineData("exit_portal_cells", "closed", null, "closed", false)]
    [InlineData("exit_portal_cells", "clearance", null, "clearance", true)]
    [InlineData("exit_portal_cells", "clearance", "closed", "closed", false)]
    public void The_files_session_keys_are_laid_on_the_session_already_made(string key, string fileWord, string? given, string expected, bool said)
    {
        var option = Of(key).Option;
        string[] launch = given is null ? [] : [$"{option}={given}"];
        using var live = SessionMadeFrom(launch);
        var (args, _) = AutopilotDisplay.Switches(launch, AutopilotSettingsFile.Parse($"[Settings]\n{key} = {fileWord}\n").Settings, "f");
        var lines = new List<string>();

        AutopilotDisplay.ApplyToSession(args, live.Session, new Lines(lines));

        Assert.Equal(expected, Held(key, live.Session));
        Assert.Equal(said ? 1 : 0, lines.Count);
        Assert.Equal(said, lines.Count == 1 && lines[0].Contains($"{option}={expected}", StringComparison.Ordinal));
    }

    /// <summary>A value laid back to the option's default says so: the line names the value laid, not the one it replaced.</summary>
    [Theory]
    [MemberData(nameof(SessionNames))]
    public void A_key_laid_back_to_its_default_says_the_default(string key)
    {
        var k = Of(key);
        using var live = SessionMadeFrom([]);
        var lines = new List<string>();
        var away = AutopilotDisplay.Switches([], AutopilotSettingsFile.Parse($"[Settings]\n{key} = {k.FileWord}\n").Settings, "f").Arguments;
        AutopilotDisplay.ApplyToSession(away, live.Session, new Lines(lines));
        Assert.Equal(k.FileWord, Held(key, live.Session));
        Assert.Single(lines);

        var back = AutopilotDisplay.Switches([], AutopilotSettingsFile.Parse("[Settings]\n").Settings, "f").Arguments;
        AutopilotDisplay.ApplyToSession(back, live.Session, new Lines(lines));

        Assert.Equal(k.Default, Held(key, live.Session));
        Assert.Equal(2, lines.Count);
        Assert.Contains($"{k.Option}={k.Default}", lines[1], StringComparison.Ordinal);
    }

    /// <summary>A file with none of the session's keys leaves a session made with no option as it was: the session's own defaults are the options' defaults.</summary>
    [Fact]
    public void A_file_without_the_session_keys_leaves_the_session_as_it_was_made()
    {
        using var live = SessionMadeFrom([]);
        var (args, _) = AutopilotDisplay.Switches([], AutopilotSettingsFile.Parse("[Settings]\n").Settings, "f");
        var lines = new List<string>();

        AutopilotDisplay.ApplyToSession(args, live.Session, new Lines(lines));

        Assert.Empty(lines);
        Assert.All(SessionKeys, key => Assert.Equal(Of(key).Default, Held(key, live.Session)));
    }

    /// <summary>The session's own non-default values are said at its start by the bootstrap, and the walk-losing-group key needs the pull plan, which its help names.</summary>
    [Fact]
    public void The_bootstrap_says_each_session_key_not_at_its_default_and_losing_group_names_the_plan_it_needs()
    {
        using var live = SessionMadeFrom(["--hop-use-reach=off", "--walk-losing-group=wall", "--lever-doors=off", "--building-legs=on", "--walk-awareness=pinned"]);
        foreach (var option in new[] { SessionOptions.HopUseReachOption, SessionOptions.WalkLosingGroupOption, SessionOptions.LeverDoorsOption, SessionOptions.BuildingLegsOption, SessionOptions.WalkAwarenessOption })
        {
            Assert.Single(live.Log.Entries, e => e.Message.Contains($"{option}=", StringComparison.Ordinal) && e.Message.Contains("the default is", StringComparison.Ordinal));
        }

        using var plain = SessionMadeFrom([]);
        Assert.DoesNotContain(plain.Log.Entries, e => e.Message.Contains("the default is", StringComparison.Ordinal));
        Assert.Contains("only with travel_aggro = pull", AutopilotSettingsFile.SettingRows.Single(r => r.Key == "walk_losing_group").Help, StringComparison.Ordinal);
    }
}

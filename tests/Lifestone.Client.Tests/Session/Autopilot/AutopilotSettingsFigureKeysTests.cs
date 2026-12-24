using System.Globalization;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The keys that hold a figure of her play which was only an option's default (docs/session.md section 220, "Read at the start"): each key reads, is written back as it was read, keeps the option's own default when
/// the file lacks it, reaches the parsed option, and gives way to an option given on the command line, which the run says it overrides.
/// </summary>
public sealed class AutopilotSettingsFigureKeysTests
{
    /// <summary>One key: its option, a file value that is not the default and what the option then holds, a value given on the command line, and the values the file refuses.</summary>
    private sealed record Figure(string Key, string Option, string Text, string Parsed, string Given, string GivenParsed, string[] Bad, Func<IReadOnlyList<CommandLineArgument>, (string Value, IReadOnlyList<string> Errors)> Read);

    private static string Text(double value) => value.ToString(CultureInfo.InvariantCulture);

    private static (string Value, IReadOnlyList<string> Errors) Buff(IReadOnlyList<CommandLineArgument> a, Func<BuffOptions, double> get)
    {
        var o = BuffOptions.FromArguments(a);
        return (Text(get(o)), o.Errors);
    }

    private static (string Value, IReadOnlyList<string> Errors) Fight(IReadOnlyList<CommandLineArgument> a, Func<FightOptions, double> get)
    {
        var o = FightOptions.FromArguments(a);
        return (Text(get(o)), o.Errors);
    }

    private static (string Value, IReadOnlyList<string> Errors) Heal(IReadOnlyList<CommandLineArgument> a, Func<RecoveryOptions, double> get)
    {
        var o = RecoveryOptions.FromArguments(a);
        return (Text(get(o)), o.Errors);
    }

    private static (string Value, IReadOnlyList<string> Errors) Watchdog(IReadOnlyList<CommandLineArgument> a)
    {
        var o = AutopilotOptions.FromArguments(a);
        return (Text(o.WatchdogRecoveries), o.Errors);
    }

    private static readonly Figure[] Figures =
    [
        new("rebuff_margin_seconds", BuffOptions.RebuffMarginOption, "240", "240", "100", "100", ["-1", "3601", "five"], a => Buff(a, o => o.RebuffMarginSeconds)),
        new("buff_hard_margin_seconds", BuffOptions.HardMarginOption, "45", "45", "10", "10", ["3601"], a => Buff(a, o => o.HardMarginSeconds)),
        new("buff_lookahead_margin_seconds", BuffOptions.LookaheadMarginOption, "90", "90", "20", "20", ["3601"], a => Buff(a, o => o.LookaheadMarginSeconds)),
        new("buff_mana_wait_seconds", BuffOptions.ManaWaitOption, "120", "120", "60", "60", ["0", "3601"], a => Buff(a, o => o.ManaWaitSeconds)),
        new("buff_transfer_tries", BuffOptions.TransferTriesOption, "5", "5", "2", "2", ["0", "51"], a => Buff(a, o => o.TransferTries)),
        new("defend_forget_seconds", FightOptions.DefendForgetOption, "25", "25", "10", "10", ["601"], a => Fight(a, o => o.DefendForgetSeconds)),
        new("defend_hold_seconds", FightOptions.DefendHoldOption, "40", "40", "15", "15", ["601"], a => Fight(a, o => o.DefendHoldSeconds)),
        new("loot_walk_seconds", FightOptions.LootWalkOption, "30", "30", "10", "10", ["0", "201"], a => Fight(a, o => o.LootWalkSeconds)),
        new("loot_aggro_metres", FightOptions.LootAggroOption, "8", "8", "3", "3", ["201"], a => Fight(a, o => o.LootAggroMetres)),
        new("drain_until_percent", FightOptions.DrainUntilOption, "80", "80", "60", "60", ["101"], a => Fight(a, o => o.DrainUntilPercent)),
        new("heal_below_percent", RecoveryOptions.BelowOption, "60", "60", "50", "50", ["0", "101"], a => Heal(a, o => o.BelowPercent)),
        new("heal_until_percent", RecoveryOptions.UntilOption, "95", "95", "80", "80", ["0", "101"], a => Heal(a, o => o.UntilPercent)),
        new("heal_kit_chance_percent", RecoveryOptions.ChanceOption, "55", "0.55", "0.5", "0.5", ["101"], a => Heal(a, o => o.Chance)),
        new("watchdog_recoveries", AutopilotOptions.WatchdogRecoveriesOption, "3", "3", "1", "1", ["21"], Watchdog),
    ];

    public static TheoryData<string> Keys()
    {
        var data = new TheoryData<string>();
        foreach (var f in Figures)
        {
            data.Add(f.Key);
        }

        return data;
    }

    public static TheoryData<string, string> BadValues()
    {
        var data = new TheoryData<string, string>();
        foreach (var f in Figures)
        {
            foreach (var bad in f.Bad)
            {
                data.Add(f.Key, bad);
            }
        }

        return data;
    }

    private static Figure Of(string key) => Figures.Single(f => f.Key == key);

    private static IReadOnlyList<CommandLineArgument> Parse(IEnumerable<string> args) => CommandLineArgument.ParseAll(args);

    [Fact]
    public void Every_figure_is_a_row_of_the_table_that_hands_its_value_to_a_registered_option()
    {
        foreach (var f in Figures)
        {
            var row = AutopilotSettingsFile.SettingRows.Single(r => r.Key == f.Key);
            Assert.Equal(f.Key == "watchdog_recoveries", row.AtStart);
            Assert.Equal(f.Option, row.Run!.Option);
            Assert.True(OptionCatalog.Registry.IsKnown(f.Option), f.Option);
        }

        Assert.Equal(Figures.Length, Figures.Select(f => AutopilotSettingsFile.SettingRows.Single(r => r.Key == f.Key).Run!.Place).Distinct().Count()); // each key has its own turn among the options added
    }

    /// <summary>A file without the key hands the option the value it holds when nothing is given: the key's default is the option's own.</summary>
    [Theory]
    [MemberData(nameof(Keys))]
    public void A_file_without_the_key_plays_as_the_option_does_alone(string key)
    {
        var f = Of(key);
        var (args, notes) = AutopilotDisplay.Switches([], AutopilotSettingsFile.Parse("[Settings]\n").Settings, "f");
        Assert.Empty(notes);
        Assert.Single(args, a => a.StartsWith(f.Option + "=", StringComparison.Ordinal));
        var alone = f.Read([]);
        var withFile = f.Read(Parse(args));
        Assert.Empty(alone.Errors);
        Assert.Empty(withFile.Errors);
        Assert.Equal(alone.Value, withFile.Value);
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void A_value_is_read_written_back_as_read_and_reaches_the_option(string key)
    {
        var f = Of(key);
        var text = $"[Settings]\n{key} = {f.Text}\n";
        var read = AutopilotSettingsFile.Parse(text);
        Assert.Empty(read.Problems);
        Assert.Equal(f.Text, AutopilotSettingsFile.SettingText(read.Settings, key));
        Assert.Contains($"\n{key} = {f.Text}\n", AutopilotSettingsFile.Write(text, read.Settings), StringComparison.Ordinal);

        var (args, notes) = AutopilotDisplay.Switches([], read.Settings, "f");
        Assert.Empty(notes);
        var parsed = f.Read(Parse(args));
        Assert.Empty(parsed.Errors);
        Assert.Equal(f.Parsed, parsed.Value);
        Assert.NotEqual(f.Read([]).Value, parsed.Value); // the row's example is not the default
    }

    [Theory]
    [MemberData(nameof(BadValues))]
    public void A_bad_value_is_a_problem_by_name_and_the_default_stays(string key, string value)
    {
        var read = AutopilotSettingsFile.Parse($"[Settings]\n{key} = {value}\n");
        var problem = Assert.Single(read.Problems);
        Assert.Equal((2, AutopilotSettingsProblemKind.NotACount), (problem.Line, problem.Kind));
        Assert.Equal(AutopilotSettingsFile.SettingText(new AutopilotSettings(), key), AutopilotSettingsFile.SettingText(read.Settings, key));
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void An_option_given_wins_for_the_run_and_the_game_says_it_overrides_the_file(string key)
    {
        var f = Of(key);
        var read = AutopilotSettingsFile.Parse($"[Settings]\n{key} = {f.Text}\n");
        var given = $"{f.Option}={f.Given}";
        var (args, notes) = AutopilotDisplay.Switches([given], read.Settings, "f");
        Assert.Single(args, a => a.StartsWith(f.Option + "=", StringComparison.Ordinal));
        var parsed = f.Read(Parse(args));
        Assert.Empty(parsed.Errors);
        Assert.Equal(f.GivenParsed, parsed.Value);
        Assert.Contains(notes, n => n.StartsWith($"{given} overrides the settings file: f says {key} = {f.Text}", StringComparison.Ordinal));
    }

    /// <summary>The option refuses an until under its below, so the file's until is raised to the file's below: an until typed under it plays as the below.</summary>
    [Fact]
    public void The_heal_until_is_raised_to_the_heal_below_so_the_option_takes_both()
    {
        var read = AutopilotSettingsFile.Parse("[Settings]\nheal_below_percent = 95\nheal_until_percent = 90\n");
        Assert.Empty(read.Problems);
        Assert.Equal("90", AutopilotSettingsFile.SettingText(read.Settings, "heal_until_percent")); // the file is not rewritten
        var (args, _) = AutopilotDisplay.Switches([], read.Settings, "f");
        var heal = RecoveryOptions.FromArguments(Parse(args));
        Assert.Empty(heal.Errors);
        Assert.Equal((95, 95), (heal.BelowPercent, heal.UntilPercent));
    }

    /// <summary>The drain's until is never under the line the drain starts at: the option holds the larger, and the file's key leaves that to it.</summary>
    [Fact]
    public void The_drain_until_stays_over_the_drain_under_an_option_given()
    {
        var read = AutopilotSettingsFile.Parse("[Settings]\ndrain_until_percent = 60\n");
        var (args, _) = AutopilotDisplay.Switches(["--fight-drain-under=70"], read.Settings, "f");
        var fight = FightOptions.FromArguments(Parse(args));
        Assert.Empty(fight.Errors);
        Assert.Equal((70, 70), (fight.DrainUnderPercent, fight.DrainUntilPercent));
    }

    /// <summary>Her sprint's file is unchanged by these keys: each is at its default, so she plays as she did.</summary>
    [Fact]
    public void Qwinnie_s_template_holds_every_figure_at_its_default()
    {
        var read = AutopilotSettingsFile.Parse(File.ReadAllText(RepositoryFiles.PathOf("tools", "templates", "Autopilot-Qwinnie.ini")));
        Assert.Empty(read.Problems);
        var defaults = new AutopilotSettings();
        Assert.All(Figures, f => Assert.Equal(AutopilotSettingsFile.SettingText(defaults, f.Key), AutopilotSettingsFile.SettingText(read.Settings, f.Key)));
    }

    /// <summary>The host parses the fight's, the buff and the autopilot's options again after the file's switches are added; a parse made before them would not see a key.</summary>
    [Fact]
    public void The_play_host_parses_the_options_after_it_adds_the_files_switches()
    {
        var source = File.ReadAllText(RepositoryFiles.PathOf("src", "Lifestone.Game", "scripts", "Session", "AutopilotHost.cs"));
        var laid = source.IndexOf("AutopilotDisplay.Switches(arguments,", StringComparison.Ordinal);
        Assert.True(laid > 0);
        Assert.True(source.IndexOf("arguments = withFile;", laid, StringComparison.Ordinal) > laid);
        Assert.True(source.IndexOf("options = AutopilotOptions.FromArguments(parsed) with { Buff = BuffOptions.FromArguments(parsed) };", laid, StringComparison.Ordinal) > laid);
        Assert.True(source.IndexOf("JourneyLimits.FightOf(arguments)", laid, StringComparison.Ordinal) > laid);
    }
}

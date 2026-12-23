using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The round a character asks the buff bot for: its role's (<see cref="CharacterRole.BuffBotRound"/>), its settings file's <c>buff_bot_word</c> over it, <c>--autopilot-buff-bot-word</c> over both. The level up job and the first journey of
/// both hosts give one answer. The option alone is proved in <c>AutopilotBuffBotTests</c>.
/// </summary>
public sealed class BuffBotWordTests
{
    [Theory]
    [InlineData("climber", null, null, "all")]
    [InlineData("fighter", null, null, "sword")]
    [InlineData("other", null, null, "all")]
    [InlineData("climber", "own", null, "all")]
    [InlineData("fighter", "own", null, "sword")]
    [InlineData("climber", "tusker", null, "tusker")]
    [InlineData("climber", "sword", null, "sword")]
    [InlineData("fighter", "wasps", null, "wasp")]
    [InlineData("other", "tusker", null, "tusker")]
    [InlineData("climber", null, "tusker", "tusker")]
    [InlineData("fighter", null, "all", "all")]
    [InlineData("fighter", "tusker", "wasp", "wasp")]
    [InlineData("climber", "tusker", "all", "all")]
    public void Every_reader_gives_the_command_lines_word_then_the_files_then_the_roles(string playsAs, string? file, string? option, string round)
    {
        var read = AutopilotSettingsFile.Parse($"[Settings]\nplays_as = {playsAs}\n{(file is null ? string.Empty : $"buff_bot_word = {file}\n")}");
        Assert.Empty(read.Problems);
        var policy = CharacterPolicy.Of(read.Settings);
        string[] arguments = option is null ? [] : ["--autopilot-buff-bot-word=" + option];
        var options = AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(arguments));

        Assert.Equal(round, (options with { CharacterPolicy = policy }).BuffBotProfile.Key); // a host given the file's policy
        Assert.Equal(round, options.WithSettings(Live(read.Settings)).BuffBotProfile.Key); // a host with a store: the file's rules carry it
        Assert.Equal(round, HeadlessJourneyScenario.BotProfileOf(arguments, policy).Key);
        foreach (var plan in JourneyPlans.Climbers)
        {
            Assert.Equal(round, RoundOf(plan, arguments, policy)); // the file decides, not the plan
        }
    }

    [Fact]
    public void With_no_file_read_the_first_journey_asks_for_the_round_of_its_plans_character()
    {
        Assert.Equal(["all", "all", "sword"], JourneyPlans.Climbers.Select(p => RoundOf(p, [], CharacterPolicy.Other)));
        Assert.All(JourneyPlans.Climbers, p => Assert.Equal("tusker", RoundOf(p, ["--autopilot-buff-bot-word=tusker"], CharacterPolicy.Other)));
        Assert.Equal("all", RoundOf(JourneyPlans.Mage, [], CharacterPolicy.Other)); // a journey that is no climber's
    }

    [Fact]
    public void The_key_reads_own_or_any_word_the_bot_knows_and_refuses_another_by_name()
    {
        foreach (var profile in BuffBotWire.Profiles)
        {
            Assert.All(profile.Words, w => Assert.Same(profile, Read(w.ToUpperInvariant()).Settings.BuffBotWord));
        }

        Assert.Null(Read("Own").Settings.BuffBotWord);
        var bad = Read("olthoi");
        var problem = Assert.Single(bad.Problems);
        Assert.Equal((3, AutopilotSettingsProblemKind.NotAWord), (problem.Line, problem.Kind));
        Assert.Contains("buff_bot_word is one of own | tusker | tuskers | all | wasp", problem.Text, StringComparison.Ordinal);
        Assert.Null(bad.Settings.BuffBotWord);
    }

    [Fact]
    public void The_line_is_written_where_it_says_something_and_kept_where_a_file_has_it()
    {
        const string Without = "[Settings]\nplays_as = climber\n";
        Assert.DoesNotContain("\nbuff_bot_word", Rewritten(Without), StringComparison.Ordinal); // her file gains no line
        Assert.DoesNotContain("\r\nbuff_bot_word", AutopilotSettingsFile.Write(null, new AutopilotSettings()), StringComparison.Ordinal);
        Assert.Contains("\r\n; buff_bot_word: own | ", AutopilotSettingsFile.Write(null, new AutopilotSettings()), StringComparison.Ordinal); // a new file has the note
        Assert.Contains("\r\nbuff_bot_word = sword\r\n", AutopilotSettingsFile.Write(null, new AutopilotSettings { BuffBotWord = BuffBotWire.Sword }), StringComparison.Ordinal);
        Assert.Contains("\nbuff_bot_word = own\n", Rewritten(Without + "buff_bot_word = own\n"), StringComparison.Ordinal);
        Assert.Contains("\nbuff_bot_word = melee\n", Rewritten(Without + "buff_bot_word = melee\n"), StringComparison.Ordinal); // the owner's own word for the same round

        var edited = AutopilotSettingsFile.Edit(Without, "Settings", "buff_bot_word", "tusker", null);
        Assert.Null(edited.Refusal);
        Assert.Contains("buff_bot_word = tusker", edited.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Both_hosts_lay_the_characters_round_on_the_first_journey_and_the_window_says_it_after()
    {
        static string Source(params string[] path) => File.ReadAllText(RepositoryFiles.PathOf(path));

        Assert.Contains("JourneyBotFacts.ApplyRound(context.Facts, plan, arguments, session.State.Policy);", Source("src", "Lifestone.Game", "scripts", "Session", "JourneyLegRunner.cs"), StringComparison.Ordinal);
        Assert.Contains("JourneyBotFacts.ApplyRound(context.Facts, Plan, arguments, session.State.Policy);", Source("src", "Lifestone.Client", "Session", "Scenarios", "Journey", "HeadlessJourneyRunnerHost.cs"), StringComparison.Ordinal);
        var start = Source("src", "Lifestone.Game", "scripts", "Session", "ClimberStartRunner.cs");
        var laid = start.IndexOf("JourneyBotFacts.ApplyRound(context.Facts, _plan, _arguments, _policy);", StringComparison.Ordinal);
        Assert.InRange(laid, 0, start.IndexOf("word '{context.Facts.BuffBotProfile.Key}'", StringComparison.Ordinal));
    }

    private static AutopilotSettingsRead Read(string word) => AutopilotSettingsFile.Parse($"[Settings]\nplays_as = fighter\nbuff_bot_word = {word}\n");

    private static string Rewritten(string text) => AutopilotSettingsFile.Write(text, AutopilotSettingsFile.Parse(text).Settings);

    private static string RoundOf(JourneyPlan plan, IReadOnlyList<string> arguments, CharacterPolicy policy)
    {
        var facts = new JourneyFacts();
        JourneyBotFacts.Apply(facts, plan, arguments);
        JourneyBotFacts.ApplyRound(facts, plan, arguments, policy);
        return facts.BuffBotProfile.Key;
    }

    private static AutopilotSettingsLive Live(AutopilotSettings settings)
    {
        var rules = AutopilotGroundRules.Of("Autopilot-Test.ini", settings);
        return new AutopilotSettingsLive("Autopilot-Test.ini", () => null, _ => { }, new HashSet<string>(), _ => rules, rules);
    }
}

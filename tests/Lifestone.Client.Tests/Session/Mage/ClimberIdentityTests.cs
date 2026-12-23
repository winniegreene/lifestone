using System.Text.RegularExpressions;
using Lifestone.Client.Options;
using Lifestone.Client.Play;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>The second climber (the local model's own): one predicate for every gate, her own journey and account, and Winnie unchanged.</summary>
public sealed partial class ClimberIdentityTests
{
    private static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));

    [Theory]
    [InlineData("Winnie")]
    [InlineData("Qwinnie")]
    [InlineData("qwinnie")]
    [InlineData("dora")]
    [InlineData("BSD Mage")]
    [InlineData("Winnie2")]
    [InlineData("Anyone At All")]
    public void The_option_names_any_character_and_its_file_says_whether_she_plays_the_ladder(string name)
    {
        var options = Parse("--autopilot-job=level-up", "--autopilot-climber=" + name);
        Assert.Empty(options.Errors);
        Assert.Equal(name, options.Climber); // as typed: the character in the world is that name, the settings file is Autopilot-<name>.ini
        Assert.Equal(name, AutopilotHostLogic.RequiredCharacter(options));
        Assert.NotNull(AutopilotHostLogic.PolicyRefusal(options)); // no file was read: the level up job does not start on a guessed policy
        Assert.Null(AutopilotHostLogic.PolicyRefusal(options with { CharacterPolicy = Policies.Climber() })); // the same name with a file that says plays_as = climber starts
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void The_option_refuses_an_empty_name(string name)
    {
        var error = Assert.Single(Parse("--autopilot-job=level-up", "--autopilot-climber=" + name).Errors);
        Assert.StartsWith("--autopilot-climber:", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Her_journey_is_her_own_and_cheat_free_and_winnies_is_unchanged()
    {
        var plan = JourneyPlans.ClimberFor("Qwinnie");
        Assert.Equal(("qwinnie", "Qwinnie", "qwinnie", true), (plan.Name, plan.Character, plan.Account, plan.CheatFree));
        Assert.Same(plan, JourneyPlans.ForName("qwinnie"));
        Assert.Equal(JourneyPlans.Climber.Stations, plan.Stations);

        var winnie = JourneyPlans.ClimberFor("Winnie");
        Assert.Same(JourneyPlans.Climber, winnie);
        Assert.Equal(("climber", "Winnie", "test"), (winnie.Name, winnie.Character, winnie.Account));
    }

    [Fact]
    public void Every_climber_plan_is_its_own_character_on_its_own_account_and_any_other_name_gets_the_ladders()
    {
        foreach (var name in new[] { MageTemplate.ClimberName, MageTemplate.ModelClimberName, TestAccounts.DoraCharacter })
        {
            var plan = JourneyPlans.ClimberFor(name.ToUpperInvariant());
            Assert.Equal(name, plan.Character);
            Assert.Equal(TestAccounts.AccountOf(name), plan.Account);
        }

        Assert.Same(JourneyPlans.TestClimber, JourneyPlans.ClimberFor("dora"));
        Assert.Same(JourneyPlans.Climber, JourneyPlans.ClimberFor(""));

        // Any other name is a climber if its file says so: the ladder's plan, made for that character (its checkpoint, quest timers and order book are named for it, never Winnie's).
        var mary = JourneyPlans.ClimberFor(" Mary Jane ");
        Assert.Equal(("climber", "Mary Jane", "test"), (mary.Name, mary.Character, mary.Account));
        Assert.Equal(JourneyPlans.Climber.Stations, mary.Stations);
        Assert.True(mary.CheatFree);
    }

    [Fact]
    public void Hazzards_journey_is_the_climbers_on_his_own_account_and_his_file_and_start_are_a_fighters()
    {
        var plan = JourneyPlans.ClimberFor("hazzard");
        Assert.Same(JourneyPlans.Swordsman, plan);
        Assert.Same(plan, JourneyPlans.ForName("Hazzard"));
        Assert.Equal(("hazzard", "Hazzard", "hazzard", true), (plan.Name, plan.Character, plan.Account, plan.CheatFree));
        Assert.Equal(JourneyPlans.Climber.Stations, plan.Stations);
        Assert.Equal((AutopilotPlaysAs.Fighter, true), (plan.PlaysAs, plan.KeepsLiving));
        Assert.All([JourneyPlans.Climber, JourneyPlans.ModelClimber, JourneyPlans.TestClimber], p => Assert.Equal((AutopilotPlaysAs.Climber, false), (p.PlaysAs, p.KeepsLiving)));
        Assert.All(JourneyPlans.All.Concat(JourneyPlans.Hero).Concat(JourneyPlans.Tools), p => Assert.Equal((AutopilotPlaysAs.Other, false), (p.PlaysAs, p.KeepsLiving)));
    }

    [Fact]
    public void An_account_or_a_name_the_table_does_not_know_has_no_climber_to_make_or_delete()
    {
        Assert.Equal(["Winnie", "Qwinnie", "Hazzard"], JourneyPlans.Climbers.Select(p => p.Character));
        foreach (var plan in JourneyPlans.Climbers)
        {
            Assert.Same(plan, JourneyPlans.ClimberAt(plan.Account));
            Assert.Same(plan, JourneyPlans.ClimberByName(plan.Character.ToUpperInvariant()));
            Assert.Equal(plan.Account, TestAccounts.AccountOf(plan.Character));
            Assert.True(AutomatedAccountRule.TryLoginCheck(plan.Account, LoginCheckKind.ClimberStart, out _));
            Assert.Empty(PlayOptions.Parse(["--login-check=climber-start", "--account=" + plan.Account]).Errors);
        }

        Assert.Same(JourneyPlans.Climber, JourneyPlans.ClimberAt(null)); // none named is the test account
        foreach (var account in TestAccounts.Keys.Except(JourneyPlans.Climbers.Select(p => p.Account)).Concat(["play", "TEST", "Hazzard"]))
        {
            Assert.Null(JourneyPlans.ClimberAt(account));
            Assert.False(AutomatedAccountRule.TryLoginCheck(account, LoginCheckKind.ClimberStart, out var refusal), account);
            Assert.Contains(JourneyPlans.ClimberAccounts, refusal, StringComparison.Ordinal);
            Assert.Contains(PlayOptions.Parse(["--login-check=climber-start", "--account=" + account]).Errors, e => e.Contains(JourneyPlans.ClimberAccounts, StringComparison.Ordinal));
        }

        Assert.All([null, "", "Dora", "Mary Jane", "BSD Mage"], name => Assert.Null(JourneyPlans.ClimberByName(name)));
    }

    [Fact]
    public void Only_the_playing_path_falls_back_to_the_ladders_climber()
    {
        // ClimberOn and ClimberFor answer Winnie, or her plan under another name, for what they do not know: right for a run that plays, and a deletion of the wrong character for one that makes or deletes.
        var calls = RepositorySource().Where(x => x.Line.Contains("JourneyPlans.ClimberOn(", StringComparison.Ordinal) || x.Line.Contains("JourneyPlans.ClimberFor(", StringComparison.Ordinal)).Select(x => x.File).Distinct();
        Assert.Equal(["AutopilotHostLogic.cs"], calls);
    }

    [Theory]
    [InlineData(TestAccounts.Test, "Winnie")]
    [InlineData(TestAccounts.Qwinnie, "Qwinnie")]
    [InlineData(TestAccounts.BuffBot, "Winnie")] // no climber's journey is on the account: the ladder's, as before
    [InlineData(null, "Winnie")]
    public void The_climber_a_creation_run_makes_is_the_one_whose_journey_is_on_its_account(string? account, string expected)
    {
        var climber = JourneyPlans.ClimberOn(account).Character;
        Assert.Equal(expected, climber);
        Assert.Equal(expected, new ClimberCreateScenario(HeadlessCharacterTests.StandInClasses(), CreationPlan, new RecordingLogSink(), climber, Policies.Climber()).Climber);
    }

    [Fact]
    public void A_creation_run_is_told_which_climber_it_makes()
    {
        Assert.Throws<ArgumentNullException>(() => new ClimberCreateScenario(HeadlessCharacterTests.StandInClasses(), CreationPlan, new RecordingLogSink(), null!, Policies.Climber()));
        Assert.Throws<ArgumentNullException>(() => new ClimberCreateScenario(HeadlessCharacterTests.StandInClasses(), CreationPlan, new RecordingLogSink(), "Winnie", null!));
    }

    private static MageTemplate.ClimberCreationPlan CreationPlan => MageTemplate.PlanClimberCreation(52, _ => 8, id => id == MageTemplate.WarMagic ? 28 : 20);

    [Fact]
    public void The_level_up_job_plays_the_climber_named_and_refuses_any_other()
    {
        Assert.Equal("Winnie", Parse("--autopilot-job=level-up").Climber);

        var options = Parse("--autopilot-job=level-up", "--autopilot-climber=Qwinnie");
        Assert.Empty(options.Errors);
        Assert.Equal("Qwinnie", AutopilotHostLogic.RequiredCharacter(options));
        Assert.Null(AutopilotHostLogic.StartRefusal(options, "Qwinnie"));
        Assert.Contains("plays Qwinnie only", AutopilotHostLogic.StartRefusal(options, "Winnie"), StringComparison.Ordinal);

        var plan = AutopilotHostLogic.PlanFor(options);
        Assert.Equal(("Qwinnie", "qwinnie"), (plan.Character, plan.Account));
        var dungeon = AutopilotHostLogic.PlanFor(options, GroundCatalog.TryGet("tusker-cave"));
        Assert.Equal(("Qwinnie", StationWhere.Den), (dungeon.Character, dungeon.Ground));

        Assert.Empty(Parse("--autopilot-climber=BSD Mage").Errors); // any name: the file she plays by says whether she plays the ladder (PolicyRefusal)
    }

    [Fact]
    public void Her_account_enters_and_creates_only_her()
    {
        Assert.Equal("qwinnie", TestAccounts.AccountOf("Qwinnie"));
        Assert.True(AutomatedAccountRule.TryCharacters(TestAccounts.Qwinnie, "Qwinnie", "Qwinnie", out _));
        Assert.False(AutomatedAccountRule.TryCharacters(TestAccounts.Qwinnie, "Winnie", null, out var enter));
        Assert.Contains("only Qwinnie", enter, StringComparison.Ordinal);
        Assert.False(AutomatedAccountRule.TryCharacters(TestAccounts.Qwinnie, null, "Someone Else", out _));
    }

    [GeneratedRegex(@"(Equals\([^;]*\bClimberName\b|[=!]=\s*[\w.]*\bClimberName\b|\bClimberName\b\s*[=!]=|\bis\s+(not\s+)?[\w.]*\bClimberName\b|\bClimberName\.(Equals|StartsWith|Contains)\b|Contains\([\w.]*\bClimberName\b)")]
    private static partial Regex NameComparison();

    /// <summary>Every line of the client's source that is no doc comment, with its file's name.</summary>
    private static IEnumerable<(string File, string Line)> RepositorySource() =>
        Directory.EnumerateFiles(RepositoryFiles.PathOf("src"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(p => File.ReadLines(p).Select(l => (File: Path.GetFileName(p), Line: l)))
            .Where(x => !x.Line.TrimStart().StartsWith("///", StringComparison.Ordinal));

    [Fact]
    public void No_gate_compares_a_name_to_the_climber_but_the_one_predicate()
    {
        var found = RepositorySource().Where(x => NameComparison().IsMatch(x.Line)).Select(x => $"{x.File}: {x.Line.Trim()}").ToList();
        Assert.True(found.Count == 0, "read the character's policy (GameState.Policy), never its name:\n" + string.Join("\n", found));
    }

    [Fact]
    public void Her_twin_is_named_as_a_literal_only_where_the_lists_of_names_live()
    {
        string[] allowed = ["AutopilotOptions.cs", "TestAccounts.cs", "MageTemplate.cs", "StandInCharPurge.cs"];
        var found = Directory.EnumerateFiles(RepositoryFiles.PathOf("src"), "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(p => !allowed.Contains(Path.GetFileName(p), StringComparer.Ordinal) && File.ReadAllText(p).Contains("\"Winnie\"", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();
        Assert.True(found.Count == 0, "a comparison with this literal would silently skip the other climber: " + string.Join(", ", found));
    }

    [Fact]
    public void The_rules_read_by_policy_treat_every_climber_alike()
    {
        foreach (var policy in new[] { Policies.Climber(), Policies.ModelClimber(), Policies.TestClimber() })
        {
            Assert.True(policy.ManaBySum); // M6 16 Q9: ManaOrder.PicksByNet became the policy's ManaBySum
            Assert.Same(BuffProfiles.Climber, BuffProfiles.For("any name", policy));
            Assert.All(BuffProfiles.For("any name", policy)!.Lines, l => Assert.True(l.ByPlay));
        }
    }
}

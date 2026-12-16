using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>How a character plays is a policy on <see cref="CharacterPolicy"/>, made from the character's own settings file (<see cref="CharacterPolicy.Of"/>): the one word <c>plays_as</c> gives a climber every climber policy, and its name decides nothing.</summary>
public sealed class CharacterPolicyTests
{
    /// <summary>The boolean policies, by name: the test reads them by reflection so a policy added later is held to the same rule without a new line here.</summary>
    private static IEnumerable<System.Reflection.PropertyInfo> BooleanPolicies() =>
        typeof(CharacterPolicy).GetProperties().Where(p => p.PropertyType == typeof(bool) && p.GetMethod?.IsStatic == false && p.Name is not (nameof(CharacterPolicy.EnduranceForCoordination) or nameof(CharacterPolicy.CheatFree) or nameof(CharacterPolicy.BanksWithBuffBot))); // the three keys beside plays_as have their own rows

    private static string Template(string name) => File.ReadAllText(RepositoryFiles.PathOf("tools", "templates", name));

    /// <summary>
    /// The three characters the old role table named, and a character with no such file, as literal expectations: what each gets from its file. Winnie's is the first file of a climber (<see cref="AutopilotSettingsFile.FirstClimber"/>),
    /// Qwinnie's the sprint's template, Dora's the live test character's first file (<see cref="AutopilotSettingsFile.FirstTestClimber"/>).
    /// </summary>
    public static TheoryData<string, bool, bool, bool, bool, bool, bool> What_a_file_gives() => new()
    {
        // file, climber policies, cheat-free, banks with the buff bot, Endurance for Coordination, a look, the keep-aside default
        { "winnie", true, true, true, false, false, true },
        { "qwinnie", true, true, true, true, true, true },
        { "dora", true, false, false, true, false, true },
        { "empty", false, false, false, false, false, false },
        { "plays_as = other", false, false, false, false, false, false },
        { "keys beside a non-climber's", false, false, false, true, true, false },
    };

    private static string FileFor(string key) => key switch
    {
        "winnie" => AutopilotSettingsFile.FirstClimberText(),
        "qwinnie" => Template("Autopilot-Qwinnie.ini"),
        "dora" => AutopilotSettingsFile.FirstTestClimberText(),
        "empty" => string.Empty,
        "plays_as = other" => "[Settings]\nplays_as = other\n",
        _ => "[Settings]\ncheat_free = off\nbanks_with_buff_bot = off\nendurance_for_coordination = on\nlook = auburn-pigtails\n", // the first two say nothing for a character that does not play the ladder, but creation reads the last two
    };

    [Theory]
    [MemberData(nameof(What_a_file_gives))]
    public void What_each_file_gives_is_what_the_old_table_gave_its_character_and_an_empty_file_gives_Other(string key, bool climber, bool cheatFree, bool banks, bool enduranceForCoordination, bool look, bool keepAside)
    {
        var policy = CharacterPolicy.Of(AutopilotSettingsFile.Parse(FileFor(key)).Settings);
        Assert.All(BooleanPolicies(), p => Assert.Equal(climber, (bool)p.GetValue(policy)!));
        Assert.Equal((cheatFree, banks), (policy.CheatFree, policy.BanksWithBuffBot));
        Assert.Equal(keepAside ? KeepAsideRule.ClimberDefault : null, policy.KeepAsideDefault);
        Assert.Equal((enduranceForCoordination, look), (policy.EnduranceForCoordination, policy.Look is not null)); // read whatever the character plays: nothing but a climber's creation asks them
        if (key == "qwinnie")
        {
            Assert.Same(Lifestone.Client.Session.Scenarios.ClimberLooks.AuburnPigtails, policy.Look);
        }
    }

    [Fact]
    public void A_file_with_no_line_gives_the_policy_of_a_character_with_no_file()
    {
        var policy = CharacterPolicy.Of(AutopilotSettingsFile.Parse(string.Empty).Settings);
        Assert.All(BooleanPolicies(), p => Assert.False((bool)p.GetValue(policy)!, p.Name));
        Assert.Equal((false, false, false, null), (policy.CheatFree, policy.BanksWithBuffBot, policy.EnduranceForCoordination, policy.Look));
        Assert.Null(policy.KeepAsideDefault);
        Assert.Equal(BooleanPolicies().Select(p => (p.Name, (bool)p.GetValue(CharacterPolicy.Other)!)), BooleanPolicies().Select(p => (p.Name, (bool)p.GetValue(policy)!)));
    }

    [Fact]
    public void The_cheat_free_and_bank_keys_say_nothing_for_a_character_that_does_not_play_the_ladder()
    {
        // cheat_free = on and banks_with_buff_bot = on are the keys' defaults: a file that does not say plays_as = climber never makes a character cheat-free or a banker.
        var other = CharacterPolicy.Of(AutopilotSettingsFile.Parse("[Settings]\ncheat_free = on\nbanks_with_buff_bot = on\n").Settings);
        Assert.False(other.CheatFree);
        Assert.False(other.BanksWithBuffBot);
        var climber = CharacterPolicy.Of(AutopilotSettingsFile.Parse("[Settings]\nplays_as = climber\n").Settings);
        Assert.True(climber.CheatFree);
        Assert.True(climber.BanksWithBuffBot);
    }

    [Fact]
    public void A_climber_gets_the_climbers_keep_aside_default_and_names_the_same_rule_as_the_ground_lookup()
    {
        var ground = Lifestone.Client.Session.Grounds.GroundCatalog.Get("tusker-barracks");
        Assert.Same(KeepAsideRule.ClimberDefault, Policies.Climber().KeepAsideDefault);
        Assert.Same(KeepAsideRule.ClimberDefault, KeepAsideRule.SettingFor(ground, Policies.Climber()));
        Assert.Null(KeepAsideRule.SettingFor(ground, CharacterPolicy.Other));
    }

    [Fact]
    public void The_test_helper_policies_are_the_files_the_launchers_write()
    {
        Assert.Equal(CharacterPolicy.Of(AutopilotSettingsFile.Parse(Template("Autopilot-Qwinnie.ini")).Settings).Look, Policies.ModelClimber().Look);
        Assert.Equal((true, true, false), (Policies.Climber().CheatFree, Policies.Climber().BanksWithBuffBot, Policies.Climber().EnduranceForCoordination));
        Assert.Equal((false, false, true), (Policies.TestClimber().CheatFree, Policies.TestClimber().BanksWithBuffBot, Policies.TestClimber().EnduranceForCoordination));
    }
}

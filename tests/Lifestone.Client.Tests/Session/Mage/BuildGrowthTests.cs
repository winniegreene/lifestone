using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// dungeon-fit, "A build at any level" (docs/dungeon-fit.md): a build file's six starting attributes, checked as ACE's character creation checks them (PlayerFactory.ValidateAttributeCredits @95ef426d), and grown to a level by the
/// climber's own spending rules (<see cref="BuildGrowth"/>).
/// </summary>
public sealed class BuildGrowthTests
{
    private const string Qwinnie = """{"name": "as created", "base": "Qwinnie", "start": {"Strength": 10, "Endurance": 100, "Coordination": 10, "Quickness": 10, "Focus": 100, "Self": 100}}""";

    [Fact]
    public void A_build_file_names_all_six_starting_attributes_and_ACE_bounds_each_and_their_sum()
    {
        var build = CharacterBuild.Parse(Qwinnie);
        Assert.Equal("Qwinnie", build.Base);
        Assert.Equal(100u, build.Start[MageTemplate.Endurance]);
        Assert.Null(build.Invalid(330)); // the Aluvian heritage's 330 (CharGenData's AttributeCredits)

        Assert.Equal(100u, CharacterBuild.Parse(Qwinnie.Replace("\"Self\": 100", "\"Willpower\": 100", StringComparison.Ordinal)).Start[MageTemplate.Self]); // Self by its retail name
        Assert.Contains("outside ACE's 10 to 100", CharacterBuild.Parse(Qwinnie.Replace("\"Strength\": 10", "\"Strength\": 5", StringComparison.Ordinal)).Invalid(330), StringComparison.Ordinal);
        Assert.Contains("sum to 331, over the heritage's 330", CharacterBuild.Parse(Qwinnie.Replace("\"Strength\": 10", "\"Strength\": 11", StringComparison.Ordinal)).Invalid(330), StringComparison.Ordinal);
        Assert.Same(CharacterRole.WarMage, build.Role);
        Assert.Same(CharacterRole.Fighter, CharacterBuild.Parse(Qwinnie.Replace("\"base\"", "\"plays_as\": \"fighter\", \"base\"", StringComparison.Ordinal)).Role);
        Assert.Throws<FormatException>(() => CharacterBuild.Parse(Qwinnie.Replace("\"base\"", "\"plays_as\": \"other\", \"base\"", StringComparison.Ordinal)));
        Assert.Throws<FormatException>(() => CharacterBuild.Parse("""{"start": {"Strength": 10}}"""));
        Assert.Throws<FormatException>(() => CharacterBuild.Parse("""{"start": {"Strength": 10, "Endurance": 100, "Coordination": 10, "Quickness": 10, "Focus": 100, "Self": 100, "Luck": 1}}"""));
    }
}

/// <summary>The growth on the retail XpTable and creation (skipped without the dats).</summary>
public sealed class BuildGrowthDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static CharacterBuild Build(uint endurance, uint coordination, uint self) => new("test", null, new Dictionary<uint, uint>
    {
        [MageTemplate.Strength] = 10, [MageTemplate.Endurance] = endurance, [MageTemplate.Coordination] = coordination, [MageTemplate.Quickness] = 10, [MageTemplate.Focus] = 100, [MageTemplate.Self] = self,
    });

    private GrownBuild Grow(CharacterBuild build, int level)
    {
        var table = XpTableData.Load(fixture.Dats);
        var creation = ClimberCreateScenario.PlanFromDats(fixture.Dats, buffBot: false);
        return BuildGrowth.Grow(table, LadderLoader.WarMage, build, level, creation, strengthWant: 139, (_, _) => true);
    }

    [RequiresDatsFact]
    public void A_build_spends_no_more_than_its_level_earned_and_trains_its_later_skills_as_the_credits_come()
    {
        var table = XpTableData.Load(fixture.Dats);
        foreach (var level in new[] { 10, 40, 73, 100 })
        {
            var grown = Grow(Build(100, 10, 100), level);
            output.WriteLine($"level {level}: {grown.TotalXp:N0} earned, {grown.Plan.Spent:N0} spent; credits {grown.Credits}; trained {string.Join(", ", grown.Trained.Select(MageTemplate.SkillName))}; War Magic ranks {grown.RanksOf(MageStatKind.Skill, MageTemplate.WarMagic)}");
            Assert.Equal(table.XpForLevel(level), grown.TotalXp);
            Assert.True(grown.Plan.Spent <= grown.TotalXp);
            Assert.Equal(grown.TotalXp - grown.Plan.Spent, grown.Plan.Remainder);
            Assert.Empty(grown.Untrained.Intersect(grown.Trained));
            Assert.StartsWith("TODO(dungeon-fit-build-floors): ", grown.Open, StringComparison.Ordinal);
        }

        // More levels, more credits: what a lower level trains, a higher one has trained too.
        Assert.Superset(Grow(Build(100, 10, 100), 40).Trained.ToHashSet(), Grow(Build(100, 10, 100), 73).Trained.ToHashSet());
    }

    [RequiresDatsFact]
    public void The_starting_attributes_move_the_figures_and_the_rules_not_the_shares()
    {
        // The climber's shares are of the experience, so two builds of one level buy the same magic ranks. The health floor is a figure (base health), so the build that starts at 10 Endurance wants more to reach it, and the
        // owner's cap on Max Health and Endurance (D112) holds what it can buy: her base health reaches less.
        var high = Grow(Build(100, 10, 100), 73);
        var low = Grow(Build(10, 100, 100), 73);
        output.WriteLine($"Endurance 100: health floor {high.Health.Health} ({high.Health.HealthRanks} + {high.Health.EnduranceRanks}); Endurance 10: {low.Health.Health} ({low.Health.HealthRanks} + {low.Health.EnduranceRanks})");
        Assert.Equal(high.RanksOf(MageStatKind.Skill, MageTemplate.WarMagic), low.RanksOf(MageStatKind.Skill, MageTemplate.WarMagic));
        Assert.True(low.Health.Health <= high.Health.Health);
    }
}

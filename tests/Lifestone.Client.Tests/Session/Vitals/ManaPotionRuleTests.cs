using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>The Mana Potion rule (<see cref="ManaPotionRule"/>): the two settings alone decide it; no other potion number exists.</summary>
public sealed class ManaPotionRuleTests
{
    [Theory]
    [InlineData(14, 20, 1, true)]
    [InlineData(14, 20, 14, true)]
    [InlineData(14, 20, 15, false)]
    [InlineData(14, 20, 80, false)]
    [InlineData(20, 5, 1, true)]
    [InlineData(20, 5, 15, true)]
    [InlineData(20, 5, 20, true)]
    [InlineData(20, 5, 21, false)]
    [InlineData(20, 5, 80, false)]
    public void The_two_settings_alone_decide_whether_and_how_many(int maxLevel, int carry, int level, bool carried)
    {
        var figures = new PotionFigures(maxLevel, carry);
        var state = new GameState { OwnerFigures = OwnerFigures.Defaults with { Potions = figures } };
        state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = level;

        Assert.Equal(carried, ManaPotionRule.Carries(level, figures));
        Assert.Equal(carried, ManaPotionRule.Carries(state));
        Assert.Equal(carried ? carry : 0, ManaPotionRule.ToCarry(state));
    }

    [Fact]
    public void The_defaults_are_the_owners_figures_and_the_settings_reach_the_rule()
    {
        Assert.Equal((14, 20), (AutopilotSettings.DefaultPotionsMaxLevel, AutopilotSettings.DefaultPotionsToCarry));
        var read = AutopilotSettingsFile.Parse("[Settings]\npotions_max_level = 20\npotions_to_carry = 5", new HashSet<string>());
        Assert.Equal(new PotionFigures(20, 5), OwnerFigures.Of(read.Settings).Potions);
    }

    [Fact]
    public void A_fighters_kit_drinks_them_at_any_level()
    {
        var state = new GameState { KitHoldsManaPotions = true };
        state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 80;
        Assert.True(ManaPotionRule.Carries(state));
    }
}

using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Motion;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>F-1134: a run speed is <see cref="CreaturePace.RunSpeed"/> of a Run skill (ACE MovementSystem.GetRunRate times the 4 m/s run animation); no site types one.</summary>
public sealed class RunSpeedOwnerTests
{
    [Theory]
    [InlineData(15)]
    [InlineData(278)]
    [InlineData(400)]
    public void A_run_skill_gives_the_run_rate_times_the_run_animation(int skill)
    {
        // GetRunRate(0, skill, 1) = ((skill / (skill + 200) * 11) + 4) / 4; the animation runs 4 m/s at rate 1.
        var rate = (((double)skill / (skill + 200) * 11.0) + 4.0) / 4.0;
        Assert.Equal(4.0 * rate, CreaturePace.RunSpeed(skill), 9);
    }

    [Fact]
    public void The_sites_read_the_owner()
    {
        Assert.Equal(CreaturePace.RunSpeed(WayfindScenario.AssumedRunSkill), WayfindScenario.AssumedSpeedMetresPerSecond);
        Assert.Equal(CreaturePace.RunSpeed(0), GroundTour.UnreadRunMetresPerSecond);
        Assert.Equal(WayfindScenario.AssumedSpeedMetresPerSecond / WayfindScenario.RouteFactor, DeathHandler.LegCorpseMinMetresPerSecond);
        Assert.Equal(4.7674, WayfindScenario.AssumedSpeedMetresPerSecond, 4); // the old typed 4.8 was not the formula's value
    }
}

using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Tests.Session.Autopilot;

public sealed class ActivityDirectorTests
{
    [Fact]
    public void A_station_has_one_owner_through_interrupt_and_resume()
    {
        Assert.Equal(StationActivity.GroundCombat, ActivityDirector.Select(AutopilotState.Fight, false, false, false));
        Assert.Equal(StationActivity.GuardedStation, ActivityDirector.Select(AutopilotState.Travel, false, false, false));
        Assert.Equal(StationActivity.QuestCombat, ActivityDirector.Select(AutopilotState.Trip, false, true, false));
        Assert.Equal(StationActivity.GuardedStation, ActivityDirector.Select(AutopilotState.Trip, false, true, true));
        Assert.Equal(StationActivity.Death, ActivityDirector.Select(AutopilotState.Trip, true, true, true));
        Assert.Equal(StationActivity.GuardedStation, ActivityDirector.Select(AutopilotState.Death, true, false, false));
    }

    [Fact]
    public void Sprint_uses_the_same_shot_harm_and_attacker_rules_on_every_ground()
    {
        Assert.Equal(SharedFightAnswersMode.On, AutopilotSettingsFile.Sprint().SharedFightAnswers);
    }
}

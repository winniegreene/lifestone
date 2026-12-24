using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Autopilot;

public sealed class SkillChangeTests
{
    [Fact]
    public void Only_an_explicit_level_schedules_the_temple_after_the_wand_and_only_once()
    {
        var settings = AutopilotSettingsFile.Parse(AutopilotSettingsFile.SprintText()).Settings;
        var figures = OwnerFigures.Of(settings);
        var quest = QuestCatalog.Get(AutopilotSettingsFile.AlchemyDowngrade);
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.Alchemy] = new(MageTemplate.Alchemy, 111, 1, SkillRules.TrainedClass, 0, 0, 0, 0);
        var timers = new QuestTimers("Qwinnie");
        var now = DateTimeOffset.UnixEpoch;
        var routes = TravelRoutes.Default;
        var input = new TrophyQuestInput(null, [quest], timers, now, _ => 0, 79, true,
            routes.StartLifestone.Cell, GroundCatalog.All, routes);
        bool Due(int level, OwnerFigures owner)
        {
            var scheduled = AutopilotScenario.ScheduleAlchemy(input with { Level = level }, owner, q);
            return AutopilotQuestRule.LadderCalls(scheduled, new Dictionary<string, string>(), beforeOut: true).Any(c => c.Runs);
        }

        Assert.False(Due(79, figures));
        timers.Complete(QuestCatalog.Get(FinishRule.WandKey), now, "done-item");
        Assert.False(Due(78, figures));
        Assert.False(Due(79, OwnerFigures.Defaults));
        Assert.True(Due(79, figures));
        Assert.True(Due(82, figures));
        Assert.False(figures.BankForMeleeDefense(78));
        Assert.True(figures.BankForMeleeDefense(79));
        Assert.False(figures.BankForMeleeDefense(80));
        Assert.Equal("temple-guardian", routes.PlaceAt(0x7FEE)?.Key);
        Assert.Equal("eastham", routes.PlaceAt(0xCC95)?.Key);
        Assert.Equal("temple-guardian", routes.Edge("eastham-to-temple-guardian").To);
        Assert.Null(quest.Ladder);
        q.Skills.Remove(MageTemplate.Alchemy);
        Assert.False(Due(79, figures));
        q.Skills[MageTemplate.Alchemy] = new(MageTemplate.Alchemy, 0, 1, SkillRules.TrainedClass, 0, 0, 0, 0);
        timers.Complete(quest, now, QuestTimers.HowReply);
        Assert.False(Due(80, figures));
    }
}

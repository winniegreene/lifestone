using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The autopilot publishes the quest materials of the quests she may still run for the sale (<see cref="QuestUseHolds"/>). Over the scripted ACE of <see cref="AutopilotRig"/> on the den.</summary>
public sealed class AutopilotQuestMaterialsTests(ITestOutputHelper output)
{
    private ApWorld World()
    {
        var w = new ApWorld(Den, output) { Prime = c => { c.Facts.LifestoneTied = true; c.Facts.SetPortalTie(Den, PortalTie.Tied); } };
        w.OwnKit();
        return w;
    }

    private static void RunToTheFightAndStop(ApWorld w, AutopilotScenario autopilot)
    {
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        autopilot.RequestStop("test");
        w.Run(autopilot);
    }

    [Fact]
    public void The_autopilot_publishes_the_quest_materials_of_the_quests_she_may_still_run_for_the_sale()
    {
        var w = World();
        var autopilot = w.Autopilot(new AutopilotOptions(), new MemoryCheckpointStore());
        Assert.Null(QuestUseHolds.For(w.Trip.Vendor.State).Published);
        RunToTheFightAndStop(w, autopilot);

        var published = QuestUseHolds.For(w.Trip.Vendor.State).Published;
        Assert.NotNull(published);
        Assert.Equal("lubziklan-stolen-goods", published!.QuestOf(30543)); // the Cove Apple Baking Pan: a pick-up and a give of the one-time errand, not done on her yet
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quests: the sale keeps ", StringComparison.Ordinal) && l.Contains("30543:lubziklan-stolen-goods", StringComparison.Ordinal));
    }
}

using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>His end goals through the job itself: the stop at a level waits for the errand whose reward is his sword, and a wand asked of him holds nothing.</summary>
public sealed partial class AutopilotSwordsmanTests
{
    private const int HisLevel = 6;

    /// <summary>
    /// The same stop with the sword asked for by its word and by <c>all</c>. The errand runs, its completion is recorded, and the stop comes. The hunt for the motes is the wand's own step: of a mage it asks a bolt line and
    /// a stock of tapers, and of him neither.
    /// </summary>
    [Theory]
    [InlineData(FinishGoals.Sword, "sword=done villa=not-asked turn-ins=not-asked")]
    [InlineData(FinishGoals.All, "sword=done villa=off turn-ins=done")]
    public void The_stop_at_his_level_waits_for_the_errand_that_makes_his_sword(FinishGoals asked, string over)
    {
        var motes = QuestCatalog.Get(FinishRule.WandKey).Steps.Single(s => s.Kind == QuestStepKind.HuntUntil);
        var sword = FinishRuleTests.SwordErrand(from: 5, before: 30);
        sword = sword with { Steps = [.. sword.Steps, motes with { Index = 1 }] };
        Assert.NotEmpty(JobBolt.Needs([sword]));
        Assert.NotEmpty(motes.Carriers!);
        var (w, hands) = AfterHisFirstJourney();
        var timers = w.Quests = new QuestTimers("Hazzard");
        w.Factory.Script = spec => spec.Kind != StationKinds.Quest ? null : new ScriptedRun(
            spec.Name,
            _ =>
            {
                timers.Complete(sword, DateTimeOffset.UnixEpoch, QuestTimers.HowReply);
                return ScenarioStatus.Succeeded;
            },
            () => "done");
        var autopilot = w.Autopilot(Climb with { Level = HisLevel, LadderQuests = true, Finish = asked, Villa = false });
        autopilot.TrophyQuests = [sword];
        var held = new HashSet<string>();

        w.Run(autopilot, _ => autopilot.StopName is not null, 20000, _ =>
        {
            hands.Pump();
            if (autopilot.FinishHoldPlain is { } plain)
            {
                held.Add(plain);
            }
        });

        Assert.Equal("level", autopilot.StopName);
        Assert.Equal(["Reached level 6. Staying out to finish: the Atlan sword."], held);
        Assert.Single(w.Factory.Made, m => m.Kind == StationKinds.Quest);
        Assert.DoesNotContain(w.Factory.Made, m => m.Kind == StationKinds.Logistics);
        Assert.DoesNotContain(w.Lines, l => l.Contains("errand stock", StringComparison.Ordinal) || l.Contains(" needs ", StringComparison.Ordinal) && l.Contains(" Bolt", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: ", StringComparison.Ordinal) && l.Contains($": {over}: ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_wand_asked_of_him_holds_nothing_and_is_named_at_the_start()
    {
        var (w, hands) = AfterHisFirstJourney();
        var autopilot = w.Autopilot(Climb with { Level = HisLevel, LadderQuests = true, Finish = FinishGoals.Wand, Villa = false });

        w.Run(autopilot, frames: 6000, perFrame: _ => hands.Pump());

        Assert.Equal("level", autopilot.StopName);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: start: level 6", StringComparison.Ordinal) && l.Contains("this run cannot finish wand", StringComparison.Ordinal) && l.Contains("wand: off (no-quest): no quest of hers makes the Atlan wand", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("the level stop is held", StringComparison.Ordinal));
    }
}

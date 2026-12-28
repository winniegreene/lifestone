using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The quests he starts by himself, through the job itself: which errand of its band he picks, and how the line of a turn-in names his way home.</summary>
public sealed partial class AutopilotSwordsmanTests
{
    /// <summary>Two errands alike but for the quest they are. The stone's only fetches what the wand's quest takes, which he is not given: he leaves it alone, and the line says why once.</summary>
    [Theory]
    [InlineData("nen-ai-pet-drudge", true)]
    [InlineData("minor-smoldering-stone", false)]
    public void He_starts_an_errand_of_its_band_but_none_that_only_fetches_for_a_quest_he_is_not_given(string key, bool runs)
    {
        var errand = LadderErrandTests.Errand(from: 5, before: 30, key: key);
        var (w, hands) = AfterHisFirstJourney();
        var timers = w.Quests = new QuestTimers("Hazzard");
        var station = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind != StationKinds.Quest ? station(spec) : new ScriptedRun(
            spec.Name,
            _ =>
            {
                timers.Complete(errand, DateTimeOffset.UnixEpoch, QuestTimers.HowReply);
                return ScenarioStatus.Succeeded;
            },
            () => "done");
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false });
        autopilot.TrophyQuests = [errand];

        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000, _ => hands.Pump());

        Assert.Equal(runs ? [key] : [], w.Factory.Made.Where(m => m.Kind == StationKinds.Quest).Select(m => m.Arguments[JourneyPlans.QuestArgument]));
        Assert.Equal(runs ? 0 : 1, w.Lines.Count(l => l.StartsWith($"autopilot quest: key={key}: skipped: {QuestCatalog.NoUseToken}: ", StringComparison.Ordinal)));
    }

    /// <summary>On his ground with a trophy due: the trip is the one a recall makes possible, and the line names the command that takes him home.</summary>
    [Fact]
    public void A_trophy_due_on_his_ground_goes_in_from_home_and_the_line_names_the_lifestone_command()
    {
        var tusk = TrophyQuestTests.TuskFemale(ground: Redoubt);
        var (w, hands) = AfterHisFirstJourney();
        w.Quests = new QuestTimers("Hazzard");
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false });
        autopilot.TrophyQuests = [tusk];
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000, _ => hands.Pump());
        w.Trip.Own("Female Tusker Tusk", 22423, 1, 0);

        bool Called(string line) => line.StartsWith("autopilot quest: key=tusk-female due=yes held=1 from=", StringComparison.Ordinal);
        w.Run(autopilot, _ => w.Lines.Any(Called), 20000, _ => hands.Pump());

        Assert.StartsWith($"autopilot quest: key=tusk-female due=yes held=1 from=home why=she goes home by /lifestone, so the way home from {Redoubt} does not pass ", w.Lines.First(Called), StringComparison.Ordinal);
    }
}

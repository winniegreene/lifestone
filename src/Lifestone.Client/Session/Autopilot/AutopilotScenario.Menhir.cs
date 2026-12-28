using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

public sealed partial class AutopilotScenario
{
    // Only a profile with an explicit level window schedules this costly trip.
    // The shared quest catalog stays command-only for other characters.
    internal static TrophyQuestInput ScheduleMenhir(TrophyQuestInput input, AutopilotSettings settings)
    {
        if (settings.QuestLevelsOf(QuestRun.Menhir) is not { } window || !window.Holds(input.Level) ||
            input.Level < 50)
            return input;

        var band = new QuestLadder(Math.Max(50, window.From), (window.To ?? AutopilotSettingsFile.MaxStopLevel) + 1, Once: false);
        return input with
        {
            Quests = [.. input.Quests.Select(q => q.Key == QuestRun.Menhir ? q with { Ladder = band } : q)]
        };
    }
}

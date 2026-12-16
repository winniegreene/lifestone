using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>
/// A quest step's ground as a test reads it. A ground missing from the profiles is accepted in one case only: a generated ground (<c>ground_from</c> auto-ground,
/// docs/session.md section 222) whose quest, called as a ladder errand with nothing held, is refused <see cref="AutopilotQuestRule.NoGroundRefusal"/> naming that ground.
/// Every other missing ground fails here by name, so a mistyped ground in a quest file cannot pass.
/// </summary>
internal static class QuestGroundCheck
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlyDictionary<string, string> NoFailures = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>The step's ground profile, or null when the ground is the refused generated case; fails otherwise.</summary>
    public static HuntingGround? ProfileOrRefused(Quest quest, QuestStep step)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(step);
        var key = step.Ground ?? throw new ArgumentException($"{quest.Key}: step {step.Index} names no ground", nameof(step));
        if (GroundCatalog.TryGet(key) is { } profile)
        {
            return profile;
        }

        Assert.True(step.GroundFrom == GeneratedGrounds.AutoGroundFrom, $"{quest.Key}: step {step.Index}: the ground '{key}' is no profile and not a generated ground");
        Assert.True(quest.Ladder is not null, $"{quest.Key}: step {step.Index}: the generated ground '{key}' is missing and the quest is no ladder errand that could refuse it");
        var input = new TrophyQuestInput(null, [quest], new QuestTimers("Qwinnie"), Now, _ => 0, quest.Ladder!.FromLevel, true, GroundCatalog.Get("tusker-burrow").Home.LifestoneCell, GroundCatalog.All, TravelRoutes.Default);
        var call = Assert.Single(AutopilotQuestRule.LadderCalls(input, NoFailures));
        Assert.True(call.Refusal == AutopilotQuestRule.NoGroundRefusal && call.Why.Contains(key, StringComparison.Ordinal), $"{quest.Key}: the generated ground '{key}' is missing and the errand is not refused no-ground for it: {call.Refusal} {call.Why}");
        return null;
    }
}

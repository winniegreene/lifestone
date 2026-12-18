namespace Lifestone.Client.Session.Autopilot;

/// <summary>Exclusive owner of the running station's next decision. A guard pass already in flight
/// must finish before a nested combat takes over. An interrupted station retains its own progress.</summary>
internal enum StationActivity { Death, GroundCombat, QuestCombat, GuardedStation }

internal static class ActivityDirector
{
    internal static StationActivity Select(AutopilotState state, bool died, bool nestedCombat, bool guardPending)
    {
        if (died && state != AutopilotState.Death)
        {
            return StationActivity.Death;
        }

        return state switch
        {
            AutopilotState.Fight => StationActivity.GroundCombat,
            AutopilotState.Trip when nestedCombat && !guardPending => StationActivity.QuestCombat,
            _ => StationActivity.GuardedStation,
        };
    }

    // Use the server's counters across restarts of the ladder. A held ground still owns its
    // round, but yields navigation to the ladder until the gate can be tried again.
    internal static LadderKillTask? Steering(IReadOnlyList<LadderKillTask>? tasks) =>
        tasks?.FirstOrDefault(t => t.Steers);

    internal static bool HasRound(IReadOnlyList<LadderKillTask> tasks) =>
        tasks.Any(t => t.InRound);

    internal static bool CanSchedule(LadderKillTask task, bool hasRound) =>
        !hasRound || task.TurnInDue;
}

using System.Globalization;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The player's sentences for the daily kill tasks' moves (<c>--daily-quests</c>, <see cref="DailyQuests"/>). The giver, the count and the creatures are the quest file's; the rates and the times are read live by the caller.</summary>
public static partial class AutopilotPlain
{
    /// <summary>The sentence for a daily's read at a home pass under <c>--daily-quests=on</c>.</summary>
    /// <param name="read">The read.</param>
    /// <param name="level">Her level.</param>
    /// <param name="now">The time (UTC).</param>
    /// <param name="groundXpPerHour">Her own ground's experience an hour, or null when it is not read.</param>
    public static string Daily(DailyRead read, int level, DateTimeOffset now, double? groundXpPerHour)
    {
        ArgumentNullException.ThrowIfNull(read);
        var c = CultureInfo.InvariantCulture;
        var giver = read.Quest.Giver?.Name ?? read.Quest.Name;
        var task = DailyTask(read.Quest);
        return read.Call switch
        {
            DailyCall.Take => groundXpPerHour is { } g
                ? string.Create(c, $"Taking {giver}'s daily task, {task}: it is ready again, and its pay is worth more than the {g:N0} experience an hour she earns here.")
                : $"Taking {giver}'s daily task, {task}: it is ready again, and she has not measured her hunting here yet.",
            DailyCall.Slower => string.Create(c, $"Skipped {giver}'s daily task: her last round of it paid less an hour than the {groundXpPerHour ?? 0:N0} she earns here."),
            DailyCall.NotDue => read.DueAt is { } due && due > now
                ? string.Create(c, $"{giver}'s daily task is not ready again for {Math.Ceiling((due - now).TotalHours):0} hours: she hunts meanwhile.")
                : $"{giver}'s daily task is not ready again: she hunts meanwhile.",
            DailyCall.OutOfBand => string.Create(c, $"Skipped {giver}'s daily task: it suits levels {read.Quest.Level}, and she is level {level}."),
            _ => $"Skipped {giver}'s daily task: she has no hunting plan yet for where its {DailyCreatures(read.Quest)} live.",
        };
    }

    /// <summary>The task's kills in words: <c>25 Tumerok Gladiators</c>, <c>25 of Caustics, Infernos, Hyems or Synnasts</c>.</summary>
    private static string DailyTask(Quest quest)
    {
        var kill = quest.Steps.First(s => s.Kind == QuestStepKind.Kill);
        var count = (kill.Count ?? 0).ToString(CultureInfo.InvariantCulture);
        return kill.Counts.Count > 0 ? $"{count} of {DailyCreatures(quest)}" : $"{count} {DailyCreatures(quest)}";
    }

    /// <summary>The counted creatures in words, each in the plural.</summary>
    private static string DailyCreatures(Quest quest)
    {
        var names = quest.Steps.First(s => s.Kind == QuestStepKind.Kill).CountedNames.Select(Plural).ToList();
        return names.Count <= 1 ? string.Concat(names) : string.Join(", ", names.Take(names.Count - 1)) + " or " + names[^1];
    }
}

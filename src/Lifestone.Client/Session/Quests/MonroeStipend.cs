using System.Text.RegularExpressions;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Quests;

/// <summary>Monroe's two clocks, from ACE World v0.9.296 quest rows 4798-4800 and emotes 62445-62449, 62458-62461 and 62470.</summary>
internal static partial class MonroeStipend
{
    internal const string Key = "monroe-stipend";
    internal const int Limit = 4;
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(2332800);

    // ACE checks the monthly timer only after the fourth payment. The next payment then starts a new period.
    // Zero payments records a server refusal with no new item, e.g. after manual collection.
    internal sealed record Window(int Paid, DateTimeOffset Until);

    internal static Window Collect(Window? previous, DateTimeOffset now) =>
        previous is { Paid: > 0 and < Limit } ? previous with { Paid = previous.Paid + 1 } : new(1, now + Period);

    internal static TimeSpan? Wait(ChatLog chat, long mark, uint npc)
    {
        // Only Monroe's reply to this Use can put the errand on hold. The weekly refusal gives no exact time.
        // Check again the next day in that case, or if the monthly countdown was absent.
        TimeSpan? retry = null;
        foreach (var line in QuestReads.Since(chat, mark))
        {
            if (line.Kind == ChatKind.Tell && (line.SenderGuid == 0 ? line.Sender == "Monroe" : line.SenderGuid == npc)
                && (line.Text.Contains("already given you a stipend this week", StringComparison.Ordinal)
                    || line.Text.Contains("received all you can for this month", StringComparison.Ordinal)))
                retry = TimeSpan.FromDays(1);
            if (retry is not null && line.Kind == ChatKind.System && DailyQuests.Duration(Countdown().Match(line.Text)) is { } left)
                return left + TimeSpan.FromSeconds(1);
        }

        return retry;
    }

    [GeneratedRegex(@"You must wait (?:(?<d>\d{1,2})d ?)?(?:(?<h>\d{1,2})h ?)?(?:(?<m>\d{1,2})m ?)?(?:(?<s>\d{1,2})s)? to receive stipends again\.", RegexOptions.CultureInvariant)]
    private static partial Regex Countdown();
}

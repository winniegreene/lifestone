using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What <c>--daily-quests</c> asks of the climb (<see cref="DailyQuests"/>).</summary>
public enum DailyQuestMode
{
    /// <summary>The default: nothing of the dailies is read or done.</summary>
    Off,

    /// <summary>At each home pass, one line a daily says whether it is due and what she would do; nothing is done.</summary>
    Report,

    /// <summary>At each home pass, a daily the rule takes is armed by the kill task's errand.</summary>
    On,
}

/// <summary>What the rule says of one daily at a home pass (<see cref="DailyQuests.Judge"/>).</summary>
public enum DailyCall
{
    /// <summary>Its timer runs: set aside until <see cref="DailyRead.DueAt"/>.</summary>
    NotDue,

    /// <summary>Her level is out of the quest's band.</summary>
    OutOfBand,

    /// <summary>The hunt has no ground profile yet: the kill step's todo names why.</summary>
    NoGround,

    /// <summary>Its last round paid less an hour than her own ground pays now.</summary>
    Slower,

    /// <summary>Due, in its band, its hunt built and not slower: taken.</summary>
    Take,
}

/// <summary>One daily's read at a home pass.</summary>
/// <param name="Quest">The daily.</param>
/// <param name="Call">The call.</param>
/// <param name="Why">The call in words, with the numbers it read.</param>
/// <param name="DueAt">When its timer allows the next round, for <see cref="DailyCall.NotDue"/>; null otherwise.</param>
public sealed record DailyRead(Quest Quest, DailyCall Call, string Why, DateTimeOffset? DueAt)
{
    /// <summary>True when the rule takes it.</summary>
    public bool Takes => Call == DailyCall.Take;

    /// <summary>The call's log word.</summary>
    public string Word => Call switch
    {
        DailyCall.NotDue => "not-due",
        DailyCall.OutOfBand => "out-of-band",
        DailyCall.NoGround => "no-ground",
        DailyCall.Slower => "slower",
        _ => "take",
    };

    /// <summary>The pass's line: <c>daily: mode=report key=... call=take would=arm: ...</c>.</summary>
    /// <param name="mode">The option's mode.</param>
    /// <param name="level">Her level.</param>
    public string Line(DailyQuestMode mode, int level)
    {
        var act = Takes ? "arm" : "skip";
        var verb = mode == DailyQuestMode.On ? "does" : "would";
        return string.Create(CultureInfo.InvariantCulture, $"{DailyQuests.LinePrefix}mode={DailyQuests.Word(mode)} key={Quest.Key} level={level} call={Word} {verb}={act}: {Why}");
    }
}

/// <summary>
/// The three repeatable daily kill tasks of the climb (<c>--daily-quests</c>; docs/session.md section 115, "The daily kill tasks"): Zahir's elementals, Corporal Massein's Mosswart Townsfolk and Lieutenant Rothe's
/// Tumerok Gladiators. Each is a kill-task quest file; this class judges, at a home pass, whether one is due and taken. Pure.
/// </summary>
public static partial class DailyQuests
{
    /// <summary>The option.</summary>
    public const string Option = "--daily-quests";

    /// <summary>The prefix of every line.</summary>
    public const string LinePrefix = "daily: ";

    /// <summary>The dailies' quest catalog keys.</summary>
    public static IReadOnlyList<string> Keys { get; } = ["zahir-elemental-kill-task", "massein-mosswart-kill-task", "rothe-tumerok-kill-task"];

    /// <summary>True for a daily's key.</summary>
    /// <param name="key">A quest's key.</param>
    public static bool Is(string key) => Keys.Contains(key, StringComparer.Ordinal);

    /// <summary>The dailies, from the quest catalog.</summary>
    public static IReadOnlyList<Quest> All => [.. Keys.Select(QuestCatalog.Get)];

    /// <summary>The mode of the option's value (<c>off</c>, <c>report</c>, <c>on</c>), or null.</summary>
    /// <param name="value">The value.</param>
    public static DailyQuestMode? ModeOf(string? value) => value switch
    {
        "off" => DailyQuestMode.Off,
        "report" => DailyQuestMode.Report,
        "on" or "" => DailyQuestMode.On,
        _ => null,
    };

    /// <summary>The mode's word.</summary>
    /// <param name="mode">The mode.</param>
    public static string Word(DailyQuestMode mode) => mode switch
    {
        DailyQuestMode.Report => "report",
        DailyQuestMode.On => "on",
        _ => "off",
    };

    /// <summary>
    /// The rule for one daily at a home pass, read in order: its timer (the client's quest timers, which a done reply, the giver's wait reply and his time left record); her level against the quest's band (the file's
    /// <c>level</c>, from the simulator's matchups); its hunt's ground; then its experience an hour against her own ground's. A daily whose last round was not measured is taken (the round measures it), and so is one
    /// whose ground's rate is not read (<paramref name="groundUnread"/> names why).
    /// </summary>
    /// <param name="quest">The daily.</param>
    /// <param name="level">Her level.</param>
    /// <param name="timers">Her quest timers.</param>
    /// <param name="now">The time (UTC).</param>
    /// <param name="roundXpPerHour">The daily's last whole round's experience an hour, or null when none was measured.</param>
    /// <param name="groundXpPerHour">Her own ground's experience an hour this run, or null when it is not read.</param>
    /// <param name="groundUnread">Why the ground's rate is not read, for the line.</param>
    public static DailyRead Judge(Quest quest, int level, QuestTimers timers, DateTimeOffset now, double? roundXpPerHour, double? groundXpPerHour, string groundUnread = "no fight on her ground was measured this run")
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(timers);
        var c = CultureInfo.InvariantCulture;
        if (!timers.IsDue(quest, now))
        {
            var due = timers.NextDue(quest);
            var how = timers.Get(quest.Key)?.How ?? "unknown";
            return new DailyRead(quest, DailyCall.NotDue, due is { } d ? string.Create(c, $"its timer runs until {d:yyyy-MM-ddTHH:mm:ssZ} (recorded by {how})") : "done once and never again", due);
        }

        if (quest.Level is { } band && !band.Fits(level))
        {
            return new DailyRead(quest, DailyCall.OutOfBand, string.Create(c, $"level {level} is out of its band {band}"), null);
        }

        var kill = quest.Steps.First(s => s.Kind == QuestStepKind.Kill);
        if (kill.Ground is null)
        {
            return new DailyRead(quest, DailyCall.NoGround, $"due, but its hunt has no ground yet: {kill.Todo}", null);
        }

        if (RungOwner.UnusableGround(kill.Ground) is { } unusable)
        {
            return new DailyRead(quest, DailyCall.NoGround, $"due, but its ground may not be hunted by this run: {unusable}", null);
        }

        if (roundXpPerHour is { } round && groundXpPerHour is { } ground && round < ground)
        {
            return new DailyRead(quest, DailyCall.Slower, string.Create(c, $"due, but its last round paid {round:0} an hour, under the {ground:0} an hour of her ground"), null);
        }

        var rate = roundXpPerHour is { } r
            ? groundXpPerHour is { } g ? string.Create(c, $"its last round paid {r:0} an hour, over the {g:0} an hour of her ground") : string.Create(c, $"its last round paid {r:0} an hour; her ground's rate is not read ({groundUnread}), so it is taken at each home pass")
            : groundXpPerHour is { } g2 ? string.Create(c, $"its rate is not measured before its first round, which measures it; her ground pays {g2:0} an hour") : $"neither its rate (no round measured) nor her ground's ({groundUnread}) is read, so it is taken at each home pass";
        return new DailyRead(quest, DailyCall.Take, string.Create(c, $"due, level {level} in its band {quest.Level}, the hunt on {kill.Ground}: {rate}"), null);
    }

    /// <summary>
    /// The time left in a giver's line <c>You may complete this quest again in 19h 59m 3s.</c> (ACE's <c>%tqt</c>, <c>EmoteManager.Replace</c> over <c>QuestManager.GetNextSolveTime</c> and
    /// <c>TimeSpanExtensions.GetFriendlyString</c>: days, hours, minutes and seconds, each left out at 0), or null when the line is no such line.
    /// </summary>
    /// <param name="text">The line.</param>
    public static TimeSpan? TimeLeft(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var m = TimeLeftPattern().Match(text);
        if (!m.Success)
        {
            return null;
        }

        int Part(string name) => m.Groups[name].Success ? int.Parse(m.Groups[name].Value, NumberStyles.None, CultureInfo.InvariantCulture) : 0;
        var left = new TimeSpan(Part("d"), Part("h"), Part("m"), Part("s"));
        return left > TimeSpan.Zero ? left : null;
    }

    [GeneratedRegex(@"You may complete this quest again in (?:(?<d>\d+)d ?)?(?:(?<h>\d+)h ?)?(?:(?<m>\d+)m ?)?(?:(?<s>\d+)s)?\.", RegexOptions.CultureInvariant)]
    private static partial Regex TimeLeftPattern();
}

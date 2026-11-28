using System.Globalization;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.LifestonePanels;

/// <summary>The HUD's text, a section a field (docs/session.md section 212).</summary>
/// <param name="Title">The title line.</param>
/// <param name="Now">What she is doing now.</param>
/// <param name="Why">Why.</param>
/// <param name="Next">What comes next.</param>
/// <param name="Goal">Her goals.</param>
/// <param name="Character">Her level, experience, pack, purse and Prismatic Tapers.</param>
/// <param name="Story">The story's lines, newest first.</param>
/// <param name="NowHeading">The first section's heading, with how long she has been at the current move (hh:mm:ss) when its start is known.</param>
public sealed record AutopilotHudView(string Title, string Now, string Why, string Next, string Goal, string Character, IReadOnlyList<string> Story, string NowHeading = AutopilotHudModel.NowHeading);

/// <summary>The autopilot HUD's words, formatted from its input with no engine (<see cref="Format"/>).</summary>
public static class AutopilotHudModel
{
    /// <summary>The first section's heading.</summary>
    public const string NowHeading = "Right now";

    /// <summary>The HUD's text for <paramref name="input"/>.</summary>
    /// <param name="input">The input.</param>
    public static AutopilotHudView Format(AutopilotHudInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var now = input.Plain.Doing;
        var heading = input.PlainSince is { } since ? NowHeading + "  " + Clock(input.Now - since) : NowHeading;

        if (input.TargetName is { } name)
        {
            now += "\n" + (input.TargetHealth is { } health
                ? string.Create(CultureInfo.InvariantCulture, $"Fighting {Article(name)} ({health * 100:0}%).")
                : $"Fighting {Article(name)}.");
        }

        var why = input.Mode switch
        {
            AutopilotMode.Interrupted => "You have the controls. It waits until you hand them back.",
            AutopilotMode.Halted => "The safety switch is on. It sends nothing until it is off.",
            AutopilotMode.Off => "The autopilot is off.",
            _ => input.Plain.Why,
        };

        var next = input.Next.Count > 0 ? string.Join("\n", input.Next) : "Nothing planned yet.";
        var goal = new List<string>(2);
        if (input.StopLevel > 0)
        {
            goal.Add(input.Level > input.StopLevel ? string.Create(CultureInfo.InvariantCulture, $"Reached level {input.StopLevel} (now {input.Level}).")
                : input.Level == input.StopLevel ? string.Create(CultureInfo.InvariantCulture, $"Reached level {input.StopLevel}.")
                : input.Level > 0 ? string.Create(CultureInfo.InvariantCulture, $"Reach level {input.StopLevel} (now {input.Level}).")
                : string.Create(CultureInfo.InvariantCulture, $"Reach level {input.StopLevel}."));
        }

        if (input.MoveOnLevel is { } moveOn && (input.StopLevel <= 0 || moveOn < input.StopLevel))
        {
            goal.Add(string.Create(CultureInfo.InvariantCulture, $"Hunting here until level {moveOn}."));
        }

        if (goal.Count == 0)
        {
            goal.Add("Keep hunting.");
        }

        var her = new List<string>(4);
        if (input.Level > 0)
        {
            her.Add(input.XpToNext is { } xp
                ? string.Create(CultureInfo.InvariantCulture, $"Level {input.Level}: {PlainNumbers.Short(xp)} xp to the next.")
                : string.Create(CultureInfo.InvariantCulture, $"Level {input.Level}."));
        }

        her.Add(string.Create(CultureInfo.InvariantCulture, $"{input.PackFree} free pack slots."));
        her.Add(string.Create(CultureInfo.InvariantCulture, $"{input.Pyreals:N0} pyreals."));
        if (input.Tapers is { } tapers)
        {
            her.Add(string.Create(CultureInfo.InvariantCulture, $"{tapers.Held:N0} {tapers.Name}."));
        }

        var story = new string[input.Story.Count];
        for (var i = 0; i < story.Length; i++)
        {
            var entry = input.Story[i];
            story[i] = PlainNumbers.Ago(input.Now - entry.At) + "  " + entry.Text;
        }

        return new AutopilotHudView(
            "Autopilot: " + ModeWord(input.Mode),
            now,
            why,
            next,
            string.Join("\n", goal),
            string.Join("\n", her),
            story.Length > 0 ? story : ["Nothing yet."],
            heading);
    }

    /// <summary>A span as hh:mm:ss; hours past 99 keep their digits, and a negative span reads 00:00:00.</summary>
    /// <param name="seconds">The span in seconds.</param>
    public static string Clock(double seconds)
    {
        var s = seconds > 0 && double.IsFinite(seconds) ? (long)seconds : 0;
        return string.Create(CultureInfo.InvariantCulture, $"{s / 3600:00}:{s / 60 % 60:00}:{s % 60:00}");
    }

    /// <summary>The dial's mode in a word or two.</summary>
    /// <param name="mode">The mode.</param>
    public static string ModeWord(AutopilotMode mode) => mode switch
    {
        AutopilotMode.Running => "on",
        AutopilotMode.Stopping => "stopping",
        AutopilotMode.Interrupted => "paused",
        AutopilotMode.Halted => "halted",
        AutopilotMode.Done => "finished",
        _ => "off",
    };

    private static string Article(string name) =>
        name.Length > 0 && "AEIOUaeiou".Contains(name[0], StringComparison.Ordinal) ? "an " + name : "a " + name;
}

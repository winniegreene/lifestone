using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.LifestonePanels;

/// <summary>
/// The HUD's text (docs/session.md section 212): each section as its lines, the line to keep longest first, so <see cref="AutopilotHudFit"/> can drop the last ones on a short panel. The joined members are the
/// sections as they read with every line.
/// </summary>
/// <param name="Title">The title line.</param>
/// <param name="NowHeading">The first section's heading, with how long she has been at the current move (hh:mm:ss) when its start is known.</param>
/// <param name="NowLines">What she is doing now, then the fight and who attacks her.</param>
/// <param name="WhyLines">Why.</param>
/// <param name="NextLines">What comes next, nearest first.</param>
/// <param name="ProgressLines">How the run is going.</param>
/// <param name="SuppliesLines">What she carries and by what rule.</param>
/// <param name="Story">The story's lines, newest first.</param>
public sealed record AutopilotHudView(
    string Title,
    string NowHeading,
    IReadOnlyList<string> NowLines,
    IReadOnlyList<string> WhyLines,
    IReadOnlyList<string> NextLines,
    IReadOnlyList<string> ProgressLines,
    IReadOnlyList<string> SuppliesLines,
    IReadOnlyList<string> Story)
{
    /// <summary>The rare notice at the right of the title line; empty when there is none.</summary>
    public string Notice { get; init; } = string.Empty;

    /// <summary>The notice where the full one does not fit.</summary>
    public string ShortNotice { get; init; } = string.Empty;

    /// <summary>What she is doing now, every line.</summary>
    public string Now => string.Join("\n", NowLines);

    /// <summary>Why, every line.</summary>
    public string Why => string.Join("\n", WhyLines);

    /// <summary>What comes next, every line.</summary>
    public string Next => string.Join("\n", NextLines);

    /// <summary>How the run is going, every line.</summary>
    public string Progress => string.Join("\n", ProgressLines);

    /// <summary>What she carries, every line.</summary>
    public string Supplies => string.Join("\n", SuppliesLines);

    /// <summary>A section's lines by its index in <see cref="AutopilotHudFit"/>'s order.</summary>
    /// <param name="section">0 for right now through 5 for the story.</param>
    public IReadOnlyList<string> Lines(int section) => section switch
    {
        AutopilotHudFit.Now => NowLines,
        AutopilotHudFit.Why => WhyLines,
        AutopilotHudFit.Next => NextLines,
        AutopilotHudFit.Progress => ProgressLines,
        AutopilotHudFit.Supplies => SuppliesLines,
        AutopilotHudFit.Story => Story,
        _ => throw new ArgumentOutOfRangeException(nameof(section), section, "the HUD has six sections"),
    };
}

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
        var active = input.Mode is AutopilotMode.Running or AutopilotMode.Stopping;
        var heading = active && input.PlainSince is { } since ? NowHeading + "  " + Clock(input.Now - since) : NowHeading;
        var (doing, why) = input.Mode switch
        {
            AutopilotMode.Interrupted => ("Autopilot paused.", "You have the controls. Type /auto to resume."),
            AutopilotMode.Halted => ("Autopilot halted.", "Turn off the safety switch, then type /auto to resume."),
            AutopilotMode.Off => ("Autopilot off.", string.Empty),
            _ => (input.Plain.Doing, input.Plain.Why),
        };

        var story = new string[input.Story.Count];
        for (var i = 0; i < story.Length; i++)
        {
            var entry = input.Story[i];
            story[i] = PlainNumbers.Ago(input.Now - entry.At) + "  " + AutopilotVoice.Of(entry.Text, input.Gender); // turned before the age is joined: a "She" after it is no longer a sentence's first word
        }

        var view = new AutopilotHudView(
            "Autopilot: " + ModeWord(input.Mode),
            heading,
            active ? NowLines(input) : [doing],
            why.Length > 0 ? [why] : [],
            input.Mode switch
            {
                AutopilotMode.Stopping => ["Stopping at the next safe point."],
                AutopilotMode.Running => input.Next,
                _ => [],
            },
            ProgressLines(input),
            input.Mode == AutopilotMode.Running ? input.Supplies ?? [] : [],
            story)
        {
            Notice = RareNotice(input.Rares, brief: false),
            ShortNotice = RareNotice(input.Rares, brief: true),
        };
        return input.Gender != AutopilotVoice.Man ? view : view with
        {
            NowLines = Voiced(view.NowLines, input.Gender),
            WhyLines = Voiced(view.WhyLines, input.Gender),
            NextLines = Voiced(view.NextLines, input.Gender),
            ProgressLines = Voiced(view.ProgressLines, input.Gender),
            SuppliesLines = Voiced(view.SuppliesLines, input.Gender),
        };
    }

    private static IReadOnlyList<string> Voiced(IReadOnlyList<string> lines, int gender) => [.. lines.Select(line => AutopilotVoice.Of(line, gender))];

    /// <summary>The notice of the rare finds not yet clicked away: the one's name, or how many.</summary>
    private static string RareNotice(IReadOnlyList<string>? rares, bool brief) => rares switch
    {
        null or { Count: 0 } => string.Empty,
        { Count: 1 } => brief ? "Rare found!" : "Rare: " + rares[0],
        _ => string.Create(CultureInfo.InvariantCulture, $"{rares.Count} rares found"),
    };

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

    private static List<string> NowLines(AutopilotHudInput input)
    {
        var lines = new List<string>(3) { input.Plain.Doing };
        var name = input.TargetName;
        if (!string.IsNullOrWhiteSpace(name))
        {
            var health = input.TargetHealth is > 0 and <= 1 and var share
                ? string.Create(CultureInfo.InvariantCulture, $" ({Math.Max(1, Math.Round(share * 100))}%)") : string.Empty;
            var spell = input.SpellName is { Length: > 0 } cast ? " with " + cast : string.Empty;
            lines.Add(input.ClosesIn ? AutopilotPlain.WalksUpTo(Article(name) + health) : $"Fighting {Article(name)}{health}{spell}.");
        }

        if (input.Attackers >= 2)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{input.Attackers} creatures are attacking her."));
        }
        else if (input.Attackers == 1 && string.IsNullOrWhiteSpace(name))
        {
            lines.Add("1 creature is attacking her.");
        }

        return lines;
    }

    private static List<string> ProgressLines(AutopilotHudInput input)
    {
        var lines = new List<string>(5);
        var p = input.Progress;
        if (input.Level > 0)
        {
            // The share is floored, so a level nearly done never reads 100%.
            var share = p?.LevelShare is { } s && double.IsFinite(s) ? string.Create(CultureInfo.InvariantCulture, $" ({Math.Floor(Math.Clamp(s, 0, 1) * 100):0}%)") : string.Empty;
            lines.Add(input.XpToNext is { } toGo
                ? string.Create(CultureInfo.InvariantCulture, $"Level {input.Level}{share}: {PlainNumbers.Short(toGo)} XP left.")
                : string.Create(CultureInfo.InvariantCulture, $"Level {input.Level}{share}."));
        }

        if (p is { } progress)
        {
            if (Pace(input, progress) is { } pace)
            {
                lines.Add(pace);
            }

            if (progress.VitaePercent is > 0 and var vitae)
            {
                lines.Add(progress.VitaeXpOwed is { } owed
                    ? string.Create(CultureInfo.InvariantCulture, $"Vitae {vitae}%: {PlainNumbers.Short(owed)} XP to clear.")
                    : string.Create(CultureInfo.InvariantCulture, $"Vitae {vitae}%."));
            }

            lines.Add(Kills(progress, input.Mode == AutopilotMode.Running));
        }

        var on = p is { } run ? "Run time " + PlainNumbers.Elapsed(run.RunSeconds) + "." : null;
        var goal = input.StopLevel <= 0 ? null
            : input.Level >= input.StopLevel ? string.Create(CultureInfo.InvariantCulture, $"Reached her goal: level {input.StopLevel}.")
            : string.Create(CultureInfo.InvariantCulture, $"Goal: level {input.StopLevel}.");
        if (on is not null || goal is not null)
        {
            lines.Add(on is not null && goal is not null ? on + " " + goal : on ?? goal!);
        }

        return lines;
    }

    private static string? Pace(AutopilotHudInput input, HudProgress p)
    {
        if (input.Mode != AutopilotMode.Running || p.XpPerHour is not { } rate || !double.IsFinite(rate) || rate <= 0)
        {
            return null;
        }

        var perHour = PlainNumbers.Short((long)Math.Round(rate)) + " XP/hr";
        if (input.XpToNext is not > 0 || (input.StopLevel > 0 && input.Level >= input.StopLevel))
        {
            return perHour + ".";
        }

        // A projection at the measured rate; a span past what the clock words can say is left out rather than wrapped.
        var seconds = input.XpToNext.Value * 3600.0 / rate;
        if (seconds >= int.MaxValue)
        {
            return perHour + ".";
        }

        var next = input.Level > 0 ? string.Create(CultureInfo.InvariantCulture, $"level {input.Level + 1}") : "the next level";
        return $"{perHour}. Est. {PlainNumbers.Span(seconds)} to {next}.";
    }

    private static string Kills(HudProgress p, bool running)
    {
        var kills = p.Kills switch
        {
            0 => "No kills yet",
            1 => "1 kill",
            _ => string.Create(CultureInfo.InvariantCulture, $"{p.Kills:N0} kills"),
        };
        if (running && p.KillsPerHour is { } rate && double.IsFinite(rate) && rate > 0)
        {
            kills += string.Create(CultureInfo.InvariantCulture, $" ({Math.Round(rate):N0} an hour)");
        }

        var deaths = p.Deaths switch
        {
            <= 0 => "no deaths",
            1 => "1 death",
            _ => string.Create(CultureInfo.InvariantCulture, $"{p.Deaths:N0} deaths"),
        };
        return kills + ", " + deaths + ".";
    }

    private static string Article(string name) =>
        name.Length > 0 && "AEIOUaeiou".Contains(name[0], StringComparison.Ordinal) ? "an " + name : "a " + name;
}

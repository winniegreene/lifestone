using System.Globalization;

namespace Lifestone.Client.Session.Contracts;

/// <summary>What the autopilot is doing and why, in a player's words (docs/session.md section 212).</summary>
/// <param name="Doing">One short sentence: what she is doing now.</param>
/// <param name="Why">Why she is doing it.</param>
/// <param name="Story">The line the run's story gets for this move, or null when the move is not worth a line.</param>
public readonly record struct PlainNow(string Doing, string Why, string? Story);

/// <summary>One line of the run's story.</summary>
/// <param name="At">The session clock, in seconds, when it happened.</param>
/// <param name="Text">The line, in a player's words.</param>
public readonly record struct StoryEntry(double At, string Text);

/// <summary>What the autopilot HUD is drawn from, read once a refresh (docs/session.md section 212).</summary>
/// <param name="Mode">The dial's mode.</param>
/// <param name="Plain">What she is doing and why, as of the last move.</param>
/// <param name="TargetName">The creature the fight has picked, or null outside a fight.</param>
/// <param name="TargetHealth">That creature's health share, 0-1, or null when not read.</param>
/// <param name="Next">What comes next, nearest first.</param>
/// <param name="StopLevel">The level the run stops at, or 0 for none.</param>
/// <param name="MoveOnLevel">The level at which she leaves this hunting ground for the next, or null.</param>
/// <param name="Level">Her level, or 0 when not read.</param>
/// <param name="XpToNext">The experience still needed for the next level, or null when not known.</param>
/// <param name="PackFree">The free slots of her main pack.</param>
/// <param name="Pyreals">The pyreals she carries.</param>
/// <param name="Story">The run's story, newest first.</param>
/// <param name="Now">The session clock the story's times are read against.</param>
/// <param name="PlainSince">The session clock when what she is doing last changed, or null when not known.</param>
/// <param name="Tapers">Her Prismatic Tapers as the supply line's read counts them, or null when her stock has no taper line or the counts are not read.</param>
public sealed record AutopilotHudInput(
    AutopilotMode Mode,
    PlainNow Plain,
    string? TargetName,
    float? TargetHealth,
    IReadOnlyList<string> Next,
    int StopLevel,
    int? MoveOnLevel,
    int Level,
    long? XpToNext,
    int PackFree,
    long Pyreals,
    IReadOnlyList<StoryEntry> Story,
    double Now,
    double? PlainSince = null,
    SupplyCount? Tapers = null);

/// <summary>A supply she holds, by its stock line's name.</summary>
/// <param name="Name">The name as the count reads it: singular for one, plural otherwise.</param>
/// <param name="Held">The count held.</param>
public readonly record struct SupplyCount(string Name, int Held);

/// <summary>What the autopilot HUD reads: the dial's mode, a story version that moves with each new line, the input of a refresh, and a change notice.</summary>
public interface IAutopilotHudFeed
{
    /// <summary>The dial's mode; the HUD hides while it is <see cref="AutopilotMode.Off"/>.</summary>
    AutopilotMode Mode { get; }

    /// <summary>Moves when the story gains a line.</summary>
    long StoryVersion { get; }

    /// <summary>Raised when the mode, the state or a decision changed.</summary>
    event Action? Changed;

    /// <summary>The input of one refresh. Allocates: the HUD calls it at most once a second and on a change.</summary>
    AutopilotHudInput Read();
}

/// <summary>Counts and spans as the HUD prints them.</summary>
public static class PlainNumbers
{
    /// <summary>A count: 950, 1.2k, 12k, 1.2M.</summary>
    /// <param name="value">The count.</param>
    public static string Short(long value) => value switch
    {
        >= 10_000_000 => string.Create(CultureInfo.InvariantCulture, $"{value / 1_000_000.0:0}M"),
        >= 1_000_000 => string.Create(CultureInfo.InvariantCulture, $"{value / 1_000_000.0:0.0}M"),
        >= 10_000 => string.Create(CultureInfo.InvariantCulture, $"{value / 1_000.0:0}k"),
        >= 1_000 => string.Create(CultureInfo.InvariantCulture, $"{value / 1_000.0:0.0}k"),
        _ => value.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>A span: now (under a minute), 12m, 1h 05m.</summary>
    /// <param name="seconds">The seconds.</param>
    public static string Ago(double seconds)
    {
        var s = Math.Max(0, (int)seconds);
        return s switch
        {
            < 60 => "now",
            < 3600 => string.Create(CultureInfo.InvariantCulture, $"{s / 60}m"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{s / 3600}h {s % 3600 / 60:00}m"),
        };
    }
}

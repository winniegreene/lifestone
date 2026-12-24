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
/// <param name="Level">Her level, or 0 when not read.</param>
/// <param name="XpToNext">The experience still needed for the next level, or null when not known.</param>
/// <param name="Story">The run's story, newest first.</param>
/// <param name="Now">The session clock the story's times are read against.</param>
/// <param name="PlainSince">The session clock when what she is doing last changed, or null when not known.</param>
/// <param name="Supplies">What she carries and by what rule, a line each, the line to keep longest first; null when not read.</param>
/// <param name="Progress">How the run is going, or null when not read.</param>
/// <param name="SpellName">The spell the fight is casting at its target, or its swings in words, or null.</param>
/// <param name="Attackers">The creatures attacking her now.</param>
/// <param name="Rares">The rare finds not yet clicked away, oldest first; null or empty when there are none.</param>
/// <param name="ClosesIn">True while the fight walks up to its target to swing at it.</param>
/// <param name="Gender">The character's gender (<see cref="PlayerQualities.Gender"/>): it decides the pronoun of every sentence.</param>
public sealed record AutopilotHudInput(
    AutopilotMode Mode,
    PlainNow Plain,
    string? TargetName,
    float? TargetHealth,
    IReadOnlyList<string> Next,
    int StopLevel,
    int Level,
    long? XpToNext,
    IReadOnlyList<StoryEntry> Story,
    double Now,
    double? PlainSince = null,
    IReadOnlyList<string>? Supplies = null,
    HudProgress? Progress = null,
    string? SpellName = null,
    int Attackers = 0,
    IReadOnlyList<string>? Rares = null,
    bool ClosesIn = false,
    int Gender = 0);

/// <summary>How the run is going, as the HUD's progress section reads it.</summary>
/// <param name="LevelShare">The share of the current level's experience earned, 0-1, or null when not known.</param>
/// <param name="XpPerHour">Experience an hour over the last minutes of play, or null while too little is measured.</param>
/// <param name="KillsPerHour">Kills an hour over the same minutes, or null.</param>
/// <param name="Kills">Kills since the dial first ran in the world this game process (the run tally's kill notices).</param>
/// <param name="Deaths">Deaths over the same time (the run tally's).</param>
/// <param name="VitaePercent">The vitae penalty in percent, or null when she has none.</param>
/// <param name="VitaeXpOwed">The experience that clears the vitae, or null when not known.</param>
/// <param name="RunSeconds">Seconds the run has used over all its starts and rung moves.</param>
public readonly record struct HudProgress(double? LevelShare, double? XpPerHour, double? KillsPerHour, long Kills, int Deaths, int? VitaePercent, long? VitaeXpOwed, double RunSeconds);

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

    /// <summary>The player clicked the rare notice away.</summary>
    void DismissRares();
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

    /// <summary>Age of a story entry. Only the current second reads as "now".</summary>
    public static string Ago(double seconds) => seconds < 1 ? "now" : Elapsed(seconds);

    /// <summary>Show completed seconds in the first minute, then completed minutes.</summary>
    public static string Elapsed(double seconds) => Span(seconds < 60 ? Math.Floor(seconds) : Math.Floor(seconds / 60) * 60);

    /// <summary>Round a countdown up to its displayed unit. Elapsed times are floored by their callers.</summary>
    public static string Span(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            return "0s";
        }

        var s = (long)Math.Ceiling(seconds);
        if (s < 3600)
        {
            return s switch
            {
                < 60 => string.Create(CultureInfo.InvariantCulture, $"{s}s"),
                _ when s % 60 == 0 => string.Create(CultureInfo.InvariantCulture, $"{s / 60}m"),
                _ => string.Create(CultureInfo.InvariantCulture, $"{s / 60}m {s % 60:00}s"),
            };
        }

        var minutes = (s + 59) / 60;
        return string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}h {minutes % 60:00}m");
    }
}

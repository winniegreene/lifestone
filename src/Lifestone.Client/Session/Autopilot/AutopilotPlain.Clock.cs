using System.Globalization;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The clock to a level's words (<see cref="RetailUi.LifestonePanels.LevelClock"/>, docs/hero-video.md section 10).</summary>
public static partial class AutopilotPlain
{
    /// <summary>The caption before the time, which names the level it stops at (the owner's ruling of 2026-11-18): <c>Time to Lvl 80: </c>.</summary>
    public static string ClockCaption(int stopLevel) => string.Create(CultureInfo.InvariantCulture, $"Time to Lvl {stopLevel}: ");

    /// <summary>A time in seconds as HH:MM:SS, the hours unbounded; a negative time reads 00:00:00.</summary>
    public static string ClockTime(long seconds)
    {
        seconds = Math.Max(0, seconds);
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}");
    }

    /// <summary>
    /// The clock's line. Under <paramref name="stopLevel"/> it counts: <c>Time to Lvl 80: 12:04:31</c>. From it the time is the one she reached it in, with her level beside it once she is past it:
    /// <c>Time to Lvl 80: 49:55:39 (now Lvl 82)</c>. A stop time that is not known says so.
    /// </summary>
    /// <param name="stopLevel">The level the clock stops at.</param>
    /// <param name="seconds">The seconds since her creation, or to <paramref name="stopLevel"/> once she has reached it; null when that time is not known.</param>
    /// <param name="level">Her level now.</param>
    public static string Clock(int stopLevel, long? seconds, int level)
    {
        var time = seconds is { } s ? ClockTime(s) : "not known";
        var now = level > stopLevel ? string.Create(CultureInfo.InvariantCulture, $" (now Lvl {level})") : string.Empty;
        return ClockCaption(stopLevel) + time + now;
    }
}

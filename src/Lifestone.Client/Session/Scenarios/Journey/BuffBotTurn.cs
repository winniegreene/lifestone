using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The character's turn at the buff bot in a test run beside another climber (<see cref="AutopilotOptions.BuffBotTurnFileOption"/>; docs/hazzard.md, "Starting him"). The bot serves one character at a time, so a visit says nothing to him until this file is
/// written. Whoever watches the other climber writes it right after that climber's own round. Every visit of the run waits by this one rule (<see cref="BuffBotStation"/>).
/// </summary>
/// <param name="path">The file as the option names it, for the log.</param>
/// <param name="writtenUtc">When the file was last written, or null while there is none.</param>
/// <param name="utcNow">The time that is measured against.</param>
public sealed class BuffBotTurn(string path, Func<DateTime?> writtenUtc, Func<DateTime> utcNow)
{
    /// <summary>The failure's name of a visit whose turn did not come.</summary>
    public const string NoTurnToken = "no-turn";

    /// <summary>The seconds after a writing in which the bot counts as free.</summary>
    public const double FreshSeconds = 60;

    /// <summary>The longest one visit waits, in seconds: over the hour a bot's spell lasts, so the other climber's next round falls inside it.</summary>
    public const double MostSeconds = 75 * 60;

    /// <summary>The seconds between two looks at the file.</summary>
    public const double PollSeconds = 1;

    /// <summary>The seconds between two lines of the log while a visit waits.</summary>
    public const double SayEverySeconds = 60;

    /// <summary>True when the file was written less than <see cref="FreshSeconds"/> ago. A time as far ahead of the clock is no fresh one either.</summary>
    public bool Free => Written is { } at && (utcNow() - at).Duration().TotalSeconds < FreshSeconds;

    /// <summary>When the file was last written, or null while there is none.</summary>
    public DateTime? Written => writtenUtc();

    /// <summary>The session time of the last frame a visit waited in: a watch over a stuck state counts it as work, since the wait has its own bound.</summary>
    public double WaitedAt { get; private set; } = double.NegativeInfinity;

    /// <summary>The seconds the run's visits have waited, which no limit of a station or a journey counts.</summary>
    public double WaitedSeconds { get; private set; }

    /// <summary>The turn a host's command line names, or null without the option. The host reads the file.</summary>
    /// <param name="arguments">The host's command line.</param>
    /// <param name="repositoryRoot">The folder a relative path is taken from.</param>
    /// <param name="writtenUtc">When the file of a full path was last written, or null while there is none.</param>
    /// <param name="clock">The clock that stamps the files.</param>
    /// <exception cref="ArgumentException">The path is refused (<see cref="Refusal"/>).</exception>
    public static BuffBotTurn? Of(IReadOnlyList<string> arguments, string repositoryRoot, Func<string, DateTime?> writtenUtc, TimeProvider clock)
    {
        if (AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(arguments)).BuffBotTurnFile is not { } file)
        {
            return null;
        }

        if (!OutputPaths.TryResolve(file, repositoryRoot, out var full, out var problem))
        {
            throw new ArgumentException($"{AutopilotOptions.BuffBotTurnFileOption} {problem}", nameof(arguments));
        }

        return new BuffBotTurn(file, () => writtenUtc(full), () => clock.GetUtcNow().UtcDateTime);
    }

    /// <summary>Why the option's path cannot be used, by the rule of every path a run is given (<see cref="OutputPaths"/>), or null.</summary>
    /// <param name="file">The option's value, or null.</param>
    /// <param name="repositoryRoot">The folder a relative path is taken from.</param>
    public static string? Refusal(string? file, string repositoryRoot) =>
        file is null || OutputPaths.TryResolve(file, repositoryRoot, out _, out var problem) ? null : $"{AutopilotOptions.BuffBotTurnFileOption} {problem}";

    /// <summary>One frame of a visit's wait.</summary>
    /// <param name="now">The session clock's time.</param>
    /// <param name="last">The time of the frame before.</param>
    public void Waited(double now, double last) => (WaitedAt, WaitedSeconds) = (now, WaitedSeconds + Math.Max(0, now - last));

    /// <summary>What the file says now, for the log.</summary>
    public string Words() => Written is { } at
        ? string.Create(CultureInfo.InvariantCulture, $"{path} was written {(utcNow() - at).TotalSeconds:0} s ago")
        : $"{path} does not exist";
}

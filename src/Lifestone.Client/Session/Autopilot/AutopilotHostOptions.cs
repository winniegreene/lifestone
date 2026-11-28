using System.Globalization;
using System.Text;
using Lifestone.Client.Options;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The hosts' own autopilot options (M5 item 4 h3, D58): the gate's scripted hand-off (<c>--autopilot-test-interrupt-at</c>, <c>--autopilot-test-handback-after</c>; the game's play host and <c>--login-check=autopilot</c> only) and where the headless
/// host keeps the checkpoint (<c>--autopilot-checkpoint-dir</c>). Parsed apart from <see cref="AutopilotOptions"/> (the loop's own options, which a hand-back re-reads) because nothing here changes what the loop does. Immutable; bad values are
/// named in <see cref="Errors"/> and never silently replaced.
/// </summary>
public sealed record AutopilotHostOptions
{
    /// <summary>The longest wait either test option accepts, in seconds: a day (Lifestone's own).</summary>
    public const double MaxTestSeconds = 86_400;

    /// <summary>Seconds after the first fight at which /stop is typed into the chat (<c>--autopilot-test-interrupt-at</c>; a movement key before M5 7 D145); null: none.</summary>
    public double? InterruptAtSeconds { get; init; }

    /// <summary>Seconds after the scripted /stop at which /auto is typed (<c>--autopilot-test-handback-after</c>; Num Lock before M5 7 D145); null: never.</summary>
    public double? HandBackAfterSeconds { get; init; }

    /// <summary>M5 7 D145: <c>--autopilot-control-drill=DIR</c>, the control drill's frame folder (<see cref="ControlDrill"/>; the play host only); null: no drill.</summary>
    public string? ControlDrillDirectory { get; init; }

    /// <summary>The headless host's checkpoint folder (<c>--autopilot-checkpoint-dir</c>); null: the default under the run's output folder.</summary>
    public string? CheckpointDirectory { get; init; }

    /// <summary>
    /// <c>--autopilot-start</c> (M5 item 7 s1, <c>m5-autopilot-start</c>; the play host only): the dial starts once by itself when the character is in the world and the host's own rule allows it (BSD Mage), and the game logs off and quits
    /// when the dial ends by its own stop rule or a failure (<see cref="AutopilotUnattendedEnd"/>). Default off.
    /// </summary>
    public bool StartAtLogin { get; init; }

    /// <summary>
    /// <c>--autopilot-stop-file=PATH</c> (M5 7 F18; the play host only): a clean stop for the soak from outside. The host looks for the file every <see cref="StopFileWatch.PollSeconds"/> s; when it exists the dial is asked to stop
    /// (<see cref="AutopilotHostLogic.StopFileReason"/>), which with <c>--autopilot-start</c> ends the run as the unattended end does. The path is the output-path rule's (relative to the repository; never under src/ or tests/). Null: none.
    /// </summary>
    public string? StopFile { get; init; }

    /// <summary>
    /// <c>--autopilot-steer-dir=PATH</c> (the play host only): the run folder of the steer desk, the file-based way an outside process asks the autopilot for something (the steer contract). The path is the output-path rule's; null: no desk, and every hook falls through.
    /// </summary>
    public string? SteerDirectory { get; init; }

    /// <summary><c>--autopilot-grounds-dir=PATH</c>: the folder of generated grounds a run may hunt, which the host reads and hands to <see cref="Grounds.GeneratedGrounds.Supply"/> (docs/session.md section 217.6); null: only the embedded profiles.</summary>
    public string? GroundsDirectory { get; init; }

    /// <summary><c>--autopilot-land-graph=FILE</c>: the world routes file the host loads at its start (<see cref="Movement.Wayfinding.LandGraph"/>); null: none.</summary>
    public string? LandGraphFile { get; init; }

    /// <summary>
    /// <c>--autopilot-stats-dir=PATH</c> (the play host only): the stats root, one folder per character (docs/autopilot-steer-contract.md, "The stats record"). The path is the output-path rule's; null: <c>stats</c> beside the steer
    /// desk's run folder. No desk: no record, whatever this says.
    /// </summary>
    public string? StatsDirectory { get; init; }

    /// <summary><c>--autopilot-steer-observe</c> (the play host only): the desk answers only the probes (ping, sheet, capture); every other order is refused by name (<c>observe-only</c>) and logged.</summary>
    public bool SteerObserveOnly { get; init; }

    /// <summary>
    /// <c>--autopilot-steer-orders</c> (the play host only, 2026-11-17): the desk takes the command orders (<c>command</c> with a <c>line</c>, <c>trip</c>, <c>run_quest</c>) and hands them to the same command runner the chat's <c>/trip</c>,
    /// <c>/rebuff</c>, <c>/quest</c> and <c>/ladder</c> use, observe-only or not; off, they are refused by name (<c>orders-off</c>, or <c>observe-only</c>). The controls stay under <see cref="SteerObserveOnly"/>.
    /// </summary>
    public bool SteerOrders { get; init; }

    /// <summary>The parse errors (empty when every option parsed).</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>True when the scripted hand-off is asked for.</summary>
    public bool HasHandOff => InterruptAtSeconds is not null;

    /// <summary>The options of the command line.</summary>
    /// <param name="args">The parsed arguments.</param>
    public static AutopilotHostOptions FromArguments(IEnumerable<CommandLineArgument> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var o = new AutopilotHostOptions();
        var errors = new List<string>();
        foreach (var argument in args)
        {
            var known = errors.Count;
            switch (argument.Name)
            {
                case "--autopilot-test-interrupt-at" or "--autopilot-test-handback-after":
                    var seconds = OptionValues.Double(argument, errors, double.NaN);
                    if (errors.Count == known && seconds is >= 0 and <= MaxTestSeconds)
                    {
                        o = argument.Name == "--autopilot-test-interrupt-at" ? o with { InterruptAtSeconds = seconds } : o with { HandBackAfterSeconds = seconds };
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add(string.Create(CultureInfo.InvariantCulture, $"{argument.Name}: '{argument.Value}' is not 0 to {MaxTestSeconds:0} seconds"));
                    }

                    break;
                case "--autopilot-start":
                    o = o with { StartAtLogin = OptionValues.Switch(argument, errors, o.StartAtLogin) };
                    break;
                case "--autopilot-stop-file":
                    if (string.IsNullOrWhiteSpace(argument.Value))
                    {
                        errors.Add($"{argument.Name}: needs a file path");
                    }
                    else
                    {
                        o = o with { StopFile = argument.Value.Trim() };
                    }

                    break;
                case "--autopilot-steer-dir":
                    if (string.IsNullOrWhiteSpace(argument.Value))
                    {
                        errors.Add($"{argument.Name}: needs a folder (--name=VALUE)");
                    }
                    else
                    {
                        o = o with { SteerDirectory = argument.Value.Trim() };
                    }

                    break;
                case "--autopilot-grounds-dir":
                    if (string.IsNullOrWhiteSpace(argument.Value))
                    {
                        errors.Add($"{argument.Name}: needs a folder (--name=VALUE)");
                    }
                    else
                    {
                        o = o with { GroundsDirectory = argument.Value.Trim() };
                    }

                    break;
                case "--autopilot-land-graph":
                    if (string.IsNullOrWhiteSpace(argument.Value))
                    {
                        errors.Add($"{argument.Name}: needs a file path (--name=VALUE)");
                    }
                    else
                    {
                        o = o with { LandGraphFile = argument.Value.Trim() };
                    }

                    break;
                case "--autopilot-stats-dir":
                    if (string.IsNullOrWhiteSpace(argument.Value))
                    {
                        errors.Add($"{argument.Name}: needs a folder (--name=VALUE)");
                    }
                    else
                    {
                        o = o with { StatsDirectory = argument.Value.Trim() };
                    }

                    break;
                case "--autopilot-steer-observe":
                    o = o with { SteerObserveOnly = OptionValues.Switch(argument, errors, o.SteerObserveOnly) };
                    break;
                case "--autopilot-steer-orders":
                    o = o with { SteerOrders = OptionValues.Switch(argument, errors, o.SteerOrders) };
                    break;
                case "--autopilot-control-drill":
                    if (string.IsNullOrWhiteSpace(argument.Value))
                    {
                        errors.Add($"{argument.Name}: needs a folder (--name=VALUE)");
                    }
                    else
                    {
                        o = o with { ControlDrillDirectory = argument.Value.Trim() };
                    }

                    break;
                case "--autopilot-checkpoint-dir":
                    if (string.IsNullOrWhiteSpace(argument.Value))
                    {
                        errors.Add($"{argument.Name}: needs a folder");
                    }
                    else
                    {
                        o = o with { CheckpointDirectory = argument.Value.Trim() };
                    }

                    break;
            }
        }

        if (o.HandBackAfterSeconds is not null && o.InterruptAtSeconds is null)
        {
            errors.Add("--autopilot-test-handback-after: needs --autopilot-test-interrupt-at (the hand-back follows the interrupt)");
        }

        return o with { Errors = errors };
    }

    /// <summary>
    /// The checkpoint file's name for <paramref name="character"/>: lower case, every run of characters that are not letters or digits one hyphen, plus <c>.json</c> (<c>BSD Mage</c> is <c>bsd-mage.json</c>). Never empty.
    /// </summary>
    /// <param name="character">The character's name.</param>
    public static string CheckpointFileName(string character) => FileStem(character) + ".json";

    /// <summary>
    /// M7 slice S4 (docs/instructions.md section 5): the character's order book's file name, the checkpoint's stem plus <c>.orders.json</c> (<c>BSD Mage</c> is <c>bsd-mage.orders.json</c>), so it sits beside the checkpoint and
    /// neither's temporary or set-aside file can be the other's. Never empty.
    /// </summary>
    /// <param name="character">The character's name.</param>
    public static string OrderBookFileName(string character) => FileStem(character) + ".orders.json";

    /// <summary>The character's file stem: lower case, every run of characters that are not letters or digits one hyphen, trimmed; <c>character</c> when nothing is left.</summary>
    private static string FileStem(string character)
    {
        var sb = new StringBuilder();
        foreach (var c in character ?? string.Empty)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
            else if (sb.Length > 0 && sb[^1] != '-')
            {
                sb.Append('-');
            }
        }

        var stem = sb.ToString().Trim('-');
        return stem.Length == 0 ? "character" : stem;
    }

    /// <summary>The hand-off as the run logs it.</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"test_interrupt_at={(InterruptAtSeconds is { } i ? i.ToString("0.#", CultureInfo.InvariantCulture) + " s" : "off")} test_handback_after={(HandBackAfterSeconds is { } h ? h.ToString("0.#", CultureInfo.InvariantCulture) + " s" : "off")} start={(StartAtLogin ? "on" : "off")} control_drill={(ControlDrillDirectory is null ? "off" : "on")} steer_dir={(SteerDirectory is null ? "off" : "on")} steer_orders={(SteerOrders ? "on" : "off")}");
}

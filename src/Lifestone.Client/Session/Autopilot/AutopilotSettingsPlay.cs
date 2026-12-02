using System.Collections.Concurrent;
using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What she does for a supply line under its trip line (<see cref="AutopilotRestockRule.Decide"/>).</summary>
public enum RestockMove
{
    /// <summary>The town trip, as without a settings file.</summary>
    Trip,

    /// <summary>The line is topped up in place by the server mod's item verb (<see cref="RestockGrant"/>).</summary>
    Grant,

    /// <summary>The run ends by name (<see cref="AutopilotRestockRule.StopPrefix"/>).</summary>
    Stop,
}

/// <summary>The settings file's <c>restock</c> word over a verdict of the counters (docs/session.md section 220, "In play").</summary>
public static class AutopilotRestockRule
{
    /// <summary>The stop's name before the line's token: <c>restock-stop:&lt;line&gt;</c>.</summary>
    public const string StopPrefix = "restock-stop:";

    /// <summary>The stop's name when a grant did not bring a line up: <c>restock-grant-failed:&lt;line&gt;</c>.</summary>
    public const string GrantFailedPrefix = "restock-grant-failed:";

    /// <summary>The start line of a <c>restock = grant</c> refused for a cheat-free character, which plays <c>trip</c>.</summary>
    /// <param name="file">The settings file's name.</param>
    public static string GrantRefusedLine(string file) =>
        $"restock = grant in {file} is refused: this character is cheat-free (CharacterPolicy.CheatFree), so the server mod grants her nothing; she restocks by the town trip, as restock = trip";

    /// <summary>
    /// What <paramref name="word"/> makes of <paramref name="verdict"/>: <see cref="RestockMove.Trip"/> for any verdict that is not a stock line's (the burden, a sale, a scroll, a focus) and for <c>trip</c>; for a stock line under
    /// its trip or stop line, <see cref="RestockMove.Stop"/> for <c>stop</c>, and <see cref="RestockMove.Grant"/> for <c>grant</c> unless <paramref name="cheatFree"/>, which refuses it by name and plays <c>trip</c>.
    /// </summary>
    /// <param name="word">The word in play (<see cref="AutopilotGroundRules.Restock"/>).</param>
    /// <param name="verdict">The counters' verdict.</param>
    /// <param name="cheatFree">The live character's <see cref="CharacterPolicy.CheatFree"/>, read again before the act.</param>
    /// <param name="line">The line to log, or null when the move is today's trip with nothing to say.</param>
    public static RestockMove Decide(AutopilotRestock word, LogisticsVerdict verdict, bool cheatFree, out string? line)
    {
        line = null;
        if (word == AutopilotRestock.Trip || verdict.Line is not { } stock || verdict.Cause is not (LogisticsCause.StockLow or LogisticsCause.StockStop))
        {
            return RestockMove.Trip;
        }

        if (word == AutopilotRestock.Stop)
        {
            line = $"restock: {verdict.Reason}: restock = stop in her settings file: the run ends by name ({StopName(stock)}) in place of a town trip";
            return RestockMove.Stop;
        }

        if (cheatFree)
        {
            line = $"restock: {verdict.Reason}: restock = grant is refused for a cheat-free character: the town trip, as restock = trip";
            return RestockMove.Trip;
        }

        line = string.Create(CultureInfo.InvariantCulture, $"restock: {verdict.Reason}: restock = grant: the server mod's item verb tops {stock.Name} ({stock.Wcid}) up to its keep {stock.Keep} in place");
        return RestockMove.Grant;
    }

    /// <summary>The run's stop name for a line under <c>restock = stop</c>.</summary>
    public static string StopName(StockLine line) => StopPrefix + JourneyVerdict.Token((line ?? throw new ArgumentNullException(nameof(line))).Name);
}

/// <summary>Where a <see cref="RestockGrant"/> stands.</summary>
public enum RestockGrantState
{
    /// <summary>Not asked yet.</summary>
    Ready,

    /// <summary>An ask is out and the count is not at the keep yet.</summary>
    Waiting,

    /// <summary>The count read at or over the keep.</summary>
    Done,

    /// <summary>The ask and its one recovery left the line under its keep: the run stops by <see cref="RestockGrant.Stop"/>.</summary>
    Failed,
}

/// <summary>
/// One line topped up in place through the server mod's item verb (<c>restock = grant</c>), check, act, check: the count is read, the shortfall to the keep is asked, and the count is read again until it reaches the keep. An ask
/// refused, failed or not brought to the keep within <see cref="WaitSeconds"/> gets one recovery, the shortfall asked again; a second one stops the run by name. Pure: the caller passes the clock, the count and the ask.
/// </summary>
public sealed class RestockGrant
{
    /// <summary>The bound on one ask, from the ask to the count at the keep: the tools lane sends two requests a second (<see cref="PlayerTools.SpawnGear"/>), and a grant arrives as one CreateObject.</summary>
    public const double WaitSeconds = 10;

    private ActionHandle? _handle;
    private double _askedAt;

    /// <summary>A grant for <paramref name="line"/>.</summary>
    public RestockGrant(StockLine line) => Line = line ?? throw new ArgumentNullException(nameof(line));

    /// <summary>The line.</summary>
    public StockLine Line { get; }

    /// <summary>Where it stands.</summary>
    public RestockGrantState State { get; private set; }

    /// <summary>How many asks were sent (1, or 2 after the recovery).</summary>
    public int Asks { get; private set; }

    /// <summary>The count read before the first ask.</summary>
    public int HeldBefore { get; private set; }

    /// <summary>The run's stop name once <see cref="RestockGrantState.Failed"/>, else null.</summary>
    public string? Stop { get; private set; }

    /// <summary>
    /// One step: reads <paramref name="held"/>, asks through <paramref name="ask"/> (the count wanted; it returns the request's handle) when one is due, and returns the line to log for a change, or null.
    /// </summary>
    /// <param name="now">The session clock, in seconds.</param>
    /// <param name="held">The count she holds of the line's weenie now.</param>
    /// <param name="ask">Sends the item verb for a count and returns its handle.</param>
    public string? Step(double now, int held, Func<int, ActionHandle> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var c = CultureInfo.InvariantCulture;
        switch (State)
        {
            case RestockGrantState.Ready:
                HeldBefore = held;
                if (held >= Line.Keep)
                {
                    State = RestockGrantState.Done;
                    return string.Create(c, $"restock: grant: check before: {Line.Name} reads {held}, at its keep {Line.Keep}: nothing is asked");
                }

                Ask(now, held, ask);
                return string.Create(c, $"restock: grant: check before: {Line.Name} reads {held} of its keep {Line.Keep}: asks {Line.Keep - held} of item {Line.Wcid}");
            case RestockGrantState.Waiting:
                if (held >= Line.Keep)
                {
                    State = RestockGrantState.Done;
                    return string.Create(c, $"restock: grant: check after: {Line.Name} reads {held}, at its keep {Line.Keep} ({HeldBefore} before, {Asks} ask{(Asks == 1 ? string.Empty : "s")})");
                }

                var failed = _handle is { IsCompleted: true, Outcome: { Succeeded: false } outcome } ? $"the ask ended {outcome.Kind}{(outcome.Detail is { } d ? ": " + d : string.Empty)}" : null;
                if (failed is null && now - _askedAt < WaitSeconds)
                {
                    return null;
                }

                var what = failed ?? string.Create(c, $"{WaitSeconds:0} s after the ask it reads {held} of its keep {Line.Keep}");
                if (Asks < 2)
                {
                    Ask(now, held, ask);
                    return string.Create(c, $"restock: grant: recovery: {Line.Name}: {what}: asks the shortfall {Line.Keep - held} once more");
                }

                State = RestockGrantState.Failed;
                Stop = AutopilotRestockRule.GrantFailedPrefix + JourneyVerdict.Token(Line.Name);
                return string.Create(c, $"restock: grant: check after: {Line.Name}: {what} after the recovery: the run stops ({Stop})");
            default:
                return null;
        }
    }

    private void Ask(double now, int held, Func<int, ActionHandle> ask)
    {
        _handle = ask(Line.Keep - held);
        _askedAt = now;
        Asks++;
        State = RestockGrantState.Waiting;
    }
}

/// <summary>
/// The retreats taken from each ground in this process (<c>retreat: taken from</c>), for <c>leave_after_retreats</c>. One object a process, as <see cref="ApproachHolds"/>: every run's options are copies, so the count outlives the
/// host's restarts.
/// </summary>
public sealed class GroundRetreats
{
    private readonly ConcurrentDictionary<string, int> _counts = new(StringComparer.Ordinal);

    /// <summary>The retreats counted from <paramref name="ground"/>.</summary>
    public int Of(string ground) => _counts.GetValueOrDefault(ground);

    /// <summary>
    /// Counts one retreat from <paramref name="ground"/> and returns the line that gives the ground up when this one is the <paramref name="leaveAfter"/>th (<see cref="LeftLine"/>), else null. 0 gives nothing up.
    /// </summary>
    /// <param name="ground">The ground's key.</param>
    /// <param name="leaveAfter">The file's <c>leave_after_retreats</c>.</param>
    public string? Note(string ground, int leaveAfter)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var n = _counts.AddOrUpdate(ground, 1, static (_, v) => v + 1);
        return leaveAfter > 0 && n == leaveAfter ? LeftLine(ground, n) : null;
    }

    /// <summary>The name of the give-up: <c>left &lt;ground&gt; after N retreats</c>.</summary>
    public static string LeftLine(string ground, int retreats) => string.Create(CultureInfo.InvariantCulture, $"left {ground} after {retreats} retreats");

    /// <summary>The lease's end name when an order's ground is given up.</summary>
    public const string LeaseOutcome = "left-after-retreats";
}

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

    /// <summary>Each stock line of <paramref name="counters"/> as the start reads it, after their <see cref="LogisticsCounters.Check"/> (the kit check's own reading, <see cref="StartupAudit.ReadKit"/>).</summary>
    /// <param name="counters">The checked counters.</param>
    public static List<RestockStartLine> StartLines(LogisticsCounters counters)
    {
        ArgumentNullException.ThrowIfNull(counters);
        var lines = new List<RestockStartLine>(counters.LineCount);
        for (var i = 0; i < counters.LineCount; i++)
        {
            lines.Add(new RestockStartLine(counters.LineAt(i), counters.HeldOf(i), counters.StopUnderOf(i), counters.TripUnderOf(i), counters.IsCarried(i), counters.IsFloorOnly(i), counters.IsSuspended(i)));
        }

        return lines;
    }

    /// <summary>
    /// What a run's start audit does under <c>restock = grant</c> (docs/session.md section 220, "In play"), or null for any other word and for a cheat-free character: the audit then runs as it always has. A start must never
    /// open with a town trip for her supplies (live 2026-12-02: 17:25:28 UTC "short of the session's start target: Silver Scarab 19&lt;20, Copper Scarab 19&lt;20; fix=a trip to Holtburg first"; 19:08:35 UTC "audit: supplies
    /// short (burden 93% over the line 90%)"), so:
    /// <list type="bullet">
    /// <item>a line under its stop line (a carried one too, whose buy-trip it replaces) or under its trip line is topped up in place to its fit (<see cref="StockFit"/>, at least one over its line), or to its keep when the fit is not read;</item>
    /// <item>a line the session's top-up finds under its start target (<see cref="SupplyTopUp.Read"/>) is topped up in place to that target, cut to its fit;</item>
    /// <item>a burden over the line is said and calls no trip: the supplies are sized under the line (Dora's build, the fit), and the fight's counters judge the burden as they do mid-hunt, where the sale's floor holds such a trip
    /// (<see cref="TripStint.DefaultSaleSeconds"/>);</item>
    /// <item>any other trip of the counters (a scroll, a focus, the pack's slots) and a short gear floor stay trips (<see cref="RestockStart.Trip"/>).</item>
    /// </list>
    /// </summary>
    /// <param name="word">The word in play.</param>
    /// <param name="cheatFree">The live character's <see cref="CharacterPolicy.CheatFree"/>.</param>
    /// <param name="verdict">The kit check's verdict.</param>
    /// <param name="lines">The counters' lines (<see cref="StartLines"/>).</param>
    /// <param name="topUp">The session top-up's short lines; empty when the top-up does not read this audit.</param>
    /// <param name="floorShort">The kit check's short gear floor (<see cref="KitReading.FloorShort"/>), or null.</param>
    /// <param name="fit">The supplies' fit on the live state, or null when it is not read.</param>
    public static RestockStart? AtStart(AutopilotRestock word, bool cheatFree, LogisticsVerdict verdict, IReadOnlyList<RestockStartLine> lines, IReadOnlyList<TopUpLine> topUp, string? floorShort, StockFit? fit)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(topUp);
        if (word != AutopilotRestock.Grant || cheatFree)
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var grants = new List<RestockStartGrant>();
        foreach (var l in lines)
        {
            var under = l.Suspended ? null
                : l.Held < l.Stop && !l.FloorOnly ? string.Create(c, $"under its stop line {l.Stop}")
                : !l.Carried && l.Held < l.Trip ? string.Create(c, $"under its trip line {l.Trip}")
                : null;
            if (under is null)
            {
                continue;
            }

            var clear = Math.Min(l.Line.Keep, Math.Max(l.Stop, l.Trip) + 1);
            var target = Math.Max(clear, fit?.TargetOf(l.Line.Wcid) ?? l.Line.Keep);
            grants.Add(new RestockStartGrant(l.Line, l.Held, target, under + Fitted(fit, target, l.Line.Keep)));
        }

        foreach (var s in topUp)
        {
            if (grants.Any(g => g.Line.Wcid == s.Line.Wcid))
            {
                continue;
            }

            var target = Math.Min(s.Target, fit?.TargetOf(s.Line.Wcid) ?? s.Target);
            if (target > s.Held)
            {
                grants.Add(new RestockStartGrant(s.Line, s.Held, target, string.Create(c, $"under the session's start target {s.Target}") + Fitted(fit, target, s.Target)));
            }
        }

        var burden = verdict.Cause == LogisticsCause.Burden ? verdict.Reason : null;
        var trip = verdict.IsTrip && verdict.Cause is not (LogisticsCause.StockLow or LogisticsCause.StockStop or LogisticsCause.Burden) ? verdict.Reason : null;
        return new RestockStart(grants, burden, trip, floorShort);
    }

    private static string Fitted(StockFit? fit, int target, int want) =>
        fit is null ? " (the supply fit is not read: to its keep)" : target < want ? string.Create(CultureInfo.InvariantCulture, $" (cut to {target} under the burden line {fit.LinePercent}%)") : string.Empty;

    /// <summary>The start audit's line for one grant at the start.</summary>
    /// <param name="grant">The grant.</param>
    public static string StartGrantLine(RestockStartGrant grant) => string.Create(
        CultureInfo.InvariantCulture,
        $"restock: at the start: {(grant ?? throw new ArgumentNullException(nameof(grant))).Line.Name} {grant.Held} is {grant.Why}: restock = grant: the server mod's item verb tops it up to {grant.Target} in place; no trip");
}

/// <summary>One stock line as the start audit reads it (<see cref="AutopilotRestockRule.StartLines"/>).</summary>
/// <param name="Line">The counters' line.</param>
/// <param name="Held">The count held.</param>
/// <param name="Stop">Its stop line (<see cref="LogisticsCounters.StopUnderOf"/>).</param>
/// <param name="Trip">Its trip line (<see cref="LogisticsCounters.TripUnderOf"/>).</param>
/// <param name="Carried">No home vendor sells it.</param>
/// <param name="FloorOnly">Its floor drops spells instead of stopping (<see cref="LogisticsCounters.IsFloorOnly"/>).</param>
/// <param name="Suspended">It calls nothing (<see cref="LogisticsCounters.IsSuspended"/>).</param>
public readonly record struct RestockStartLine(StockLine Line, int Held, int Stop, int Trip, bool Carried, bool FloorOnly, bool Suspended);

/// <summary>One line the start tops up in place.</summary>
/// <param name="Line">The counters' line.</param>
/// <param name="Held">The count held.</param>
/// <param name="Target">The count the grant brings it to.</param>
/// <param name="Why">Why, in words.</param>
public sealed record RestockStartGrant(StockLine Line, int Held, int Target, string Why);

/// <summary>What the start audit does under <c>restock = grant</c> (<see cref="AutopilotRestockRule.AtStart"/>).</summary>
/// <param name="Grants">The lines topped up in place.</param>
/// <param name="Burden">The burden over the line, in words, or null: said, and no trip.</param>
/// <param name="Trip">A trip of the counters that is no supply's (a scroll, a focus, the pack's slots), or null: still a trip.</param>
/// <param name="FloorShort">The short gear floor, or null: still a trip.</param>
public sealed record RestockStart(IReadOnlyList<RestockStartGrant> Grants, string? Burden, string? Trip, string? FloorShort)
{
    /// <summary>True when the start still makes a trip.</summary>
    public bool TripDue => Trip is not null || FloorShort is not null;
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

    /// <summary>A grant for <paramref name="line"/>, to <paramref name="target"/> or, with none, to its keep.</summary>
    /// <param name="line">The line.</param>
    /// <param name="target">The count to bring it to (the start's fit, <see cref="AutopilotRestockRule.AtStart"/>), or null: its keep.</param>
    public RestockGrant(StockLine line, int? target = null)
    {
        Line = line ?? throw new ArgumentNullException(nameof(line));
        Target = target ?? line.Keep;
        _goal = Target == line.Keep ? "its keep" : string.Create(CultureInfo.InvariantCulture, $"its target (keep {line.Keep}, cut under the burden line)");
    }

    private readonly string _goal;

    /// <summary>The line.</summary>
    public StockLine Line { get; }

    /// <summary>The count the grant brings the line to.</summary>
    public int Target { get; }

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
                if (held >= Target)
                {
                    State = RestockGrantState.Done;
                    return string.Create(c, $"restock: grant: check before: {Line.Name} reads {held}, at {_goal} {Target}: nothing is asked");
                }

                Ask(now, held, ask);
                return string.Create(c, $"restock: grant: check before: {Line.Name} reads {held} of {_goal} {Target}: asks {Target - held} of item {Line.Wcid}");
            case RestockGrantState.Waiting:
                if (held >= Target)
                {
                    State = RestockGrantState.Done;
                    return string.Create(c, $"restock: grant: check after: {Line.Name} reads {held}, at {_goal} {Target} ({HeldBefore} before, {Asks} ask{(Asks == 1 ? string.Empty : "s")})");
                }

                var failed = _handle is { IsCompleted: true, Outcome: { Succeeded: false } outcome } ? $"the ask ended {outcome.Kind}{(outcome.Detail is { } d ? ": " + d : string.Empty)}" : null;
                if (failed is null && now - _askedAt < WaitSeconds)
                {
                    return null;
                }

                var what = failed ?? string.Create(c, $"{WaitSeconds:0} s after the ask it reads {held} of {_goal} {Target}");
                if (Asks < 2)
                {
                    Ask(now, held, ask);
                    return string.Create(c, $"restock: grant: recovery: {Line.Name}: {what}: asks the shortfall {Target - held} once more");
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
        _handle = ask(Target - held);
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

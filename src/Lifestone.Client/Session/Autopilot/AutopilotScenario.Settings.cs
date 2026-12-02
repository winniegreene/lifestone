using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// What her settings file's <c>[Settings]</c> make the run do (docs/session.md section 220, "In play"): <c>restock</c> over the counters' stock verdicts (<see cref="RestockInPlace"/>, <see cref="RestockGrantFrame"/>) and
/// <c>leave_after_retreats</c> over the retreats (<see cref="RetreatCountsTowardLeave"/>). <c>gates</c> is read by the rung owner and the rating (<see cref="AutopilotGroundRules.GatesIgnored"/>).
/// </summary>
public sealed partial class AutopilotScenario
{
    private RestockGrant? _restockGrant;

    /// <summary>
    /// At the known state: when the steer desk wrote her settings file since the last read (<see cref="AutopilotSettingsLive.TakeChange"/>), its new rules are in force from here: the run's ladder is their bands', and the
    /// ladder grounds they no longer allow are held for the process as the start held them (<see cref="AutopilotGroundRules.NoteHolds"/>). A hold noted earlier in the process stays.
    /// </summary>
    internal void ReadSettings()
    {
        if (_options.SettingsLive?.TakeChange(_log, LogCategory) is not { } rules)
        {
            return;
        }

        _ladder = rules.Ladder;
        var noted = rules.NoteHolds(_options.ApproachHolds);
        if (noted.Count > 0)
        {
            _log.Info(LogCategory, $"autopilot settings: held for the process from now: {string.Join(",", noted)} ({rules.File})");
        }
    }

    /// <summary>The grant in place running now, or null (the tests).</summary>
    internal RestockGrant? RestockGrantRunning => _restockGrant;

    /// <summary>
    /// The <c>restock</c> word over a stock verdict that would call a trip (<see cref="AutopilotRestockRule.Decide"/>, the character's policy read again live). True when the word took it, so no trip is called: <c>stop</c> asks the
    /// run's stop by name (<see cref="AutopilotRestockRule.StopName"/>), made at the next safe point as every stop rule is; <c>grant</c> starts a top-up in place (<see cref="RestockGrantFrame"/>), or waits for the one running.
    /// False: the trip, as without a settings file.
    /// </summary>
    private bool RestockInPlace(IGameSessionView session, LogisticsVerdict verdict)
    {
        if (_options.GroundRules is not { } rules || !(verdict.IsTrip || verdict.IsStop))
        {
            return false;
        }

        var move = AutopilotRestockRule.Decide(rules.Restock, verdict, CharacterPolicy.For(session.State.Self.Name).CheatFree, out var line);
        if (move == RestockMove.Trip)
        {
            if (line is not null && _restockSaid != line)
            {
                _restockSaid = line;
                _log.Warn(LogCategory, line);
            }

            return false;
        }

        if (_restockGrant is { State: RestockGrantState.Waiting or RestockGrantState.Ready } || _restockQueue.Count > 0)
        {
            return true; // one grant at a time: the counters ask again after it
        }

        var stock = verdict.Line!;
        _log.Warn(LogCategory, line!);
        if (move == RestockMove.Stop)
        {
            _stopAsked ??= AutopilotRestockRule.StopName(stock);
            _story.Add(_clock, AutopilotPlain.RestockStops(stock.Name));
            return true;
        }

        _restockGrant = new RestockGrant(stock);
        RestockGrantFrame(session);
        return true;
    }

    private string? _restockSaid;

    /// <summary>
    /// Each frame: the grant in place one step on, check, act, check (<see cref="RestockGrant.Step"/>): the count of the line's weenie read, the server mod's item verb asked for the shortfall, the count read again. Done, it is said on
    /// the screen; failed after its one recovery, the run's stop is asked by name (<see cref="AutopilotRestockRule.GrantFailedPrefix"/>).
    /// </summary>
    private void RestockGrantFrame(IGameSessionView session)
    {
        if (_restockGrant is null or { State: RestockGrantState.Done } && _restockQueue.Count > 0)
        {
            _restockGrant = _restockQueue.Dequeue(); // the start's next line (GrantAtStart): one grant at a time
        }

        if (_restockGrant is not { } grant || grant.State is RestockGrantState.Done or RestockGrantState.Failed)
        {
            return;
        }

        var said = grant.Step(_clock, HeldCountOf(grant.Line.Wcid), n => session.Tools.SpawnItem(grant.Line.Wcid, n, ActionSource.Automation));
        if (said is not null)
        {
            _log.Info(LogCategory, said);
        }

        if (grant.State == RestockGrantState.Done && grant.Asks > 0)
        {
            _story.Add(_clock, AutopilotPlain.RestockGranted(grant.Line.Name, HeldCountOf(grant.Line.Wcid)));
        }
        else if (grant.State == RestockGrantState.Failed)
        {
            _restockQueue.Clear(); // the run stops by the grant's name
            _stopAsked ??= grant.Stop;
            _story.Add(_clock, AutopilotPlain.RestockGrantFailed(grant.Line.Name));
        }
    }

    private readonly Queue<RestockGrant> _restockQueue = new();

    /// <summary>
    /// The start audit's supplies under <c>restock = grant</c> (<see cref="AutopilotRestockRule.AtStart"/>, the character's policy read again live), or null for any other word and for a cheat-free character, whose audit runs as it
    /// always has. Each line it names is topped up in place, one grant at a time (<see cref="RestockGrantFrame"/>), and a burden over the line is said and calls no trip.
    /// </summary>
    private RestockStart? GrantAtStart(IGameSessionView session, KitReading kit, TopUpReading topUp)
    {
        if (_options.GroundRules is not { Restock: AutopilotRestock.Grant } rules)
        {
            return null; // a cheat-free character's rules already read grant as trip (AutopilotGroundRules.Restock)
        }

        var state = session.State;
        var counters = TripReader;
        var start = AutopilotRestockRule.AtStart(rules.Restock, CharacterPolicy.For(state.Self.Name).CheatFree, kit.Verdict, AutopilotRestockRule.StartLines(counters), topUp.Applies ? topUp.Short : [], kit.FloorShort, PackBudgetRead.Fit(state, _ground, counters, StockFitRule.GameSlowsPercent));
        if (start is null)
        {
            return null;
        }

        foreach (var g in start.Grants)
        {
            _log.Warn(LogCategory, AutopilotRestockRule.StartGrantLine(g));
            _restockQueue.Enqueue(new RestockGrant(g.Line, g.Target));
        }

        if (start.Burden is { } burden)
        {
            _log.Warn(LogCategory, StartupAudit.Line("kit", $"{burden} at the start", "none: restock = grant makes no trip at the start: her supplies are sized under the line (StockFitRule), and the fight's counters judge the burden as mid-hunt"));
        }

        RestockGrantFrame(session);
        return start;
    }

    /// <summary>
    /// A retreat from the ground (<c>retreat: taken from</c>) counted for the process (<see cref="AutopilotOptions.Retreats"/>). At the file's <c>leave_after_retreats</c>th from one ground she gives it up for the session: an order's
    /// lease on it ends by name (<see cref="GroundRetreats.LeaseOutcome"/>), and the ground is held as a launch hold is (<see cref="ApproachHolds.NoteLaunch"/>), so every way out holds it and the rung's next alternate or the rung
    /// below takes over.
    /// </summary>
    private void RetreatCountsTowardLeave(string why)
    {
        var ground = _ground.Key;
        var n = _options.GroundRules?.Settings.LeaveAfterRetreats ?? 0;
        if (_options.Retreats.Note(ground, n) is not { } left)
        {
            return;
        }

        var file = _options.GroundRules!.File;
        var detail = string.Create(CultureInfo.InvariantCulture, $"{left} (leave_after_retreats = {n} in {file}; the last: {why})");
        if (_options.Leases.Current is { Steers: true } lease && string.Equals(lease.Ground, ground, StringComparison.Ordinal))
        {
            lease.AskEnd(GroundRetreats.LeaseOutcome, detail);
            _log.Warn(LogCategory, $"autopilot order: {lease.Id} hunt {ground}: {GroundRetreats.LeaseOutcome} is asked: {detail}");
        }

        if (_options.ApproachHolds.LaunchHeldOf(ground) is null)
        {
            _options.ApproachHolds.NoteLaunch(ground, detail);
        }

        _log.Warn(LogCategory, $"retreat: {detail}: {ground} is given up for the session: every way out holds it, and the ladder hunts the rung's next allowed ground or the rung below");
        _story.Add(_clock, AutopilotPlain.LeftAfterRetreats(GroundCatalog.TryGet(ground)?.Name ?? ground, n));
    }
}

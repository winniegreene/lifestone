using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The scenario's side of <see cref="StartInPlaceRule"/> (docs/session.md section 54, "A start on the order's ground").</summary>
public sealed partial class AutopilotScenario
{
    private double _startInPlaceSince = double.NaN;
    private string? _startInPlaceLogged;
    private string? _startInPlaceTaken; // the ground of the hunt order taken where she stands: the cycle's check moves the run to it

    /// <summary>
    /// Asked where the known state finds her on neither the run's ground nor at home, before the recall home. Check before: the rule's verdict on her live cell and the order that waits. Act: the order is taken
    /// (<see cref="HuntTake"/>), or the frame waits. Check after: the lease is armed, and the cycle's check then moves the run to its ground. Running holds the frame; null goes on (the cycle's check after a take, else the recall home).
    /// </summary>
    private ScenarioStatus? StartInPlaceStep(IGameSessionView session)
    {
        if (_startInPlaceTaken is not null || _recalledHome || session.State.Self.Position is not { } at)
        {
            return null;
        }

        if (double.IsNaN(_startInPlaceSince))
        {
            _startInPlaceSince = _clock;
        }

        var waiting = _order is { State: ScenarioOrderState.Waiting, Kind: ScenarioOrderKind.Hunt, Hunt: not null } order ? order : null;
        var verdict = StartInPlaceRule.Decide(at.CellId, _ground.Key, waiting?.Hunt!.Ground, _handOverGiven is null && _cycles == 0, _hostiles?.InReach(_clock, out _) == true, _clock - _startInPlaceSince, GroundCatalog.All);
        if (_startInPlaceLogged != verdict.Why)
        {
            _startInPlaceLogged = verdict.Why;
            _log.Info(LogCategory, $"autopilot start in place: check before ({Cell(session)}): {verdict.Why}");
        }

        switch (verdict.Kind)
        {
            case StartInPlaceKind.TakeOrder:
                if (!HuntTake(waiting!, "start on its ground"))
                {
                    return waiting!.State == ScenarioOrderState.Waiting ? ScenarioStatus.Running : null; // it waits a move-on's first second; a refusal or an end already met: the recall home, as before
                }

                _startInPlaceTaken = verdict.Ground!.Key;
                _options.Leases.Current?.TookInPlace(); // the next run, on this ground, holds the session's top-up (TopUpHeldInPlace)
                _ladderCycle = -1; // the next frame's cycle check reads the lease's steer and moves the run to its ground
                _log.Info(LogCategory, $"autopilot start in place: check after: the lease of {waiting!.Id} is armed on {verdict.Ground.Key}; no recall home, the cycle's check moves the run there");
                Notice($"Autopilot: it stands in {verdict.Ground.Name}, where it was told to hunt: it stays and hunts here.");
                return ScenarioStatus.Running;
            case StartInPlaceKind.WaitForOrder:
                _watchdogs.Hold(_state); // the wait has its own bound (StartInPlaceRule.OrderWaitSeconds)
                return ScenarioStatus.Running;
            default:
                return null;
        }
    }

    /// <summary>
    /// True when the session's top-up makes no trip because this run began on the ground of a hunt order taken where she stands (<see cref="StartInPlaceRule.HoldsTopUp"/>). Said once: the fight begins where she stands.
    /// </summary>
    private bool TopUpHeldInPlace(string what)
    {
        if (_session?.State.Self.Position is not { } at || StartInPlaceRule.HoldsTopUp(_options.Leases.Current, _ground, at.CellId) is not { } why)
        {
            return false;
        }

        _log.Info(LogCategory, $"autopilot start in place: the run starts on {_ground.Key}: {why}: the fight begins where she stands; the session's top-up ({what}) makes no trip to {_ground.Home.Town}: every line is over its trip line, and the counters call the trip there ({SupplyTopUp.Tag})");
        return true;
    }
}

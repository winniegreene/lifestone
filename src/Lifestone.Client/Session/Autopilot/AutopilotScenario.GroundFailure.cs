using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The one rule for a ground that fails her (docs/autopilot-rules.md, "A ground that fails her is set aside once for a buff cycle"): any failure to reach or hold it (<see cref="GroundFailure"/>) gives it up in
/// <see cref="ApproachHolds"/> for one buff cycle (<see cref="SetAsides.CycleSeconds"/>), at the first one. No counter and no second try for her own choice; the hold lapses in <see cref="StationAsideWatch"/>. An ordered hunt on it
/// counts the failure as one of its own tries (<see cref="HuntLease.TryFailed"/>) and ends failed, by name, at the last. A ground the ladder chose logs one calibration-miss line.
/// </summary>
public sealed partial class AutopilotScenario
{
    private readonly Dictionary<string, (string Check, string Cost)> _approachSaid = new(StringComparer.Ordinal); // the last way-out lines printed for a ground (ApproachNow)

    private bool CanReplaceHunt => _options.FirstPick.Armed && AutomaticHunt()
        && !_deathPending && !_deathAnsweredCut && _finalStop is null && !OrderErrandInFlight;

    private bool AutomaticWayOut => _state == AutopilotState.Travel && CanReplaceHunt
        && (ReferenceEquals(_spec, RungOutSpec) || ReferenceEquals(_spec, DenTravelSpec));

    private int _homeStopsWithoutGround;

    /// <summary>
    /// True when he has waited at home a whole <see cref="FirstPickGate.BoundSeconds"/> and no ground is safe for him. The known state then decides as at any time home: the bot is asked if its round is due, and lines of his own
    /// that are due are cast, so the next assessment weighs him with them (<see cref="CharacterRole.AsksAgainWithoutGround"/>).
    /// </summary>
    private bool NoGroundAsksHomeAgain(IGameSessionView session)
    {
        if (!AutomaticHunt() || !session.State.Policy.Role.AsksAgainWithoutGround || !_options.FirstPick.HomeStopsDue(_clock))
        {
            return false;
        }

        _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: TODO(rating-no-ground): no ground his settings let the rating take is safe for him at level {session.State.Self.Qualities.Level} with what stands on him: he has waited at home for {FirstPickGate.BoundSeconds:0.#} s or more, time {++_homeStopsWithoutGround} of this run. The stops at home are asked again now: the bot if its round is due, his own lines if any is due. Then the next assessment"));
        return true;
    }

    // Resolve ownership here. The same ground failure, hold and recovery
    // apply whether the trip ran on foot, through portals or by recall.
    private ScenarioStatus? FailedHuntStation(string stop, string why)
    {
        if (_deathPending || _deathAnsweredCut || RecoveryTable.ReasonOf(null, 0, why) == ActionReason.NoWeaponHeld)
        {
            return null; // a death comes first, and no ground is at fault for an empty hand: the recovery table fills it
        }

        if (RetreatedOutGround(stop, _context.Facts.RouteOut) is { } ground)
        {
            return FailedDestination(ground, GroundFailure.TripOutRetreat,
                $"the trip out to {ground} by {_context.Facts.RouteOut!.Value.Route} retreated and she is home alive ({stop}): {why}");
        }

        var task = SteeringKillTask();
        if (!AutomaticWayOut && task?.Ground != _ground.Key)
        {
            return null;
        }

        var travel = _state == AutopilotState.Travel;
        return FailedDestination(_ground.Key, travel ? GroundFailure.TripOutFailed : GroundFailure.HuntFailed,
            $"{stop}: {why}", task);
    }

    private ScenarioStatus FailedDestination(string ground, GroundFailure kind, string why, LadderKillTask? task = null)
    {
        GroundFailed(ground, kind, why);
        FoldInFlight();
        var message = task is not null
            ? $"{LadderKillTask.LinePrefix}key={task.Key} set-aside: the task's {(kind == GroundFailure.TripOutFailed ? "way to" : "hunt on")} {ground} failed"
            : kind == GroundFailure.TripOutRetreat ? $"autopilot recovery: the trip out retreated: {ground}" : $"autopilot recovery: cannot reach {ground}";
        _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{message}. Set aside for one buff cycle ({SetAsides.CycleSeconds / 60:0} min). Choosing another ground (cycle {_cycle}, recoveries used {_watchdogs.Recoveries} of {_watchdogs.MaxRecoveries}): {why}"));
        return RecoverTo($"{ground} set aside: {kind.Token()}");
    }

    /// <summary>
    /// <paramref name="ground"/> failed her by <paramref name="kind"/>: it is given up for one buff cycle, an ordered hunt on it counts one try (and is asked to end failed at its last), and the calibration miss is logged once for the
    /// set-aside. The ground stays given up for the ladder while the order tries again. A give-up that stands keeps its first reason and kind. False, loud, when the holds do not read the ground as set aside after the act.
    /// </summary>
    /// <param name="ground">The ground's key.</param>
    /// <param name="kind">How it failed her.</param>
    /// <param name="why">The failure in words.</param>
    /// <param name="endsOrder">False for a death, whose own try is counted at the death's count (<see cref="LeaseDeath"/>).</param>
    private bool GroundFailed(string ground, GroundFailure kind, string why, bool endsOrder = true)
    {
        var giveUp = $"{kind.Token()}:{ground}: {why}";
        _options.ApproachHolds.GiveUp(ground, giveUp, _options.RungHoldsReportOnly, kind);
        if (_options.ApproachHolds.GivenUpOf(ground) is null)
        {
            _log.Error(LogCategory, $"TODO(m6-ground-set-aside): the holds do not read {ground} as set aside after the act: the next way out reads the ground as before: {giveUp}");
            return false;
        }

        if (_options.Leases.Current is { Steers: true } lease && string.Equals(lease.Ground, ground, StringComparison.Ordinal))
        {
            var standing = _options.ApproachHolds.KindOf(ground) ?? kind; // the kind the standing give-up has: a walk's own, written before the station's end, stands
            if (endsOrder && !LeaseGoesOn(lease, standing, why))
            {
                var end = $"failed:hunt:{ground}:{standing.Token()}";
                lease.AskEnd(end, why + lease.TriesNote);
                _log.Warn(LogCategory, $"autopilot order: {lease.Id} hunt {ground}: {end} is asked: the ground failed her ({why}): the hunt ends failed at her next safe point; there is no second try");
            }
        }

        CalibrationMiss(ground);
        if (CanReplaceHunt)
        {
            _options.FirstPick.Reconsider();
        }
        return true;
    }

    /// <summary>True while an order that failed on <paramref name="ground"/> has tries left and so goes back to it (<see cref="HuntLease.Retrying"/>).</summary>
    /// <param name="ground">The ground's key.</param>
    private bool OrderRetries(string ground) => _options.Leases.Current is { Retrying: true } lease && string.Equals(lease.Ground, ground, StringComparison.Ordinal);

    /// <summary>
    /// A failure of the ordered ground counts one of the order's tries (<see cref="HuntLease.TryFailed"/>), logged and told in a player's words. True while tries are left: the lease goes on, she is home alive and the order sends
    /// her back to its ground, though the ground stays set aside for the ladder. False at the last try, which a death ends at once and any other failure asks to end failed (<see cref="GroundFailed"/>).
    /// </summary>
    /// <param name="lease">The lease that steers.</param>
    /// <param name="kind">How the ground failed her.</param>
    /// <param name="why">The failure in words.</param>
    private bool LeaseGoesOn(HuntLease lease, GroundFailure kind, string why)
    {
        var what = GroundPlain(lease.Ground, kind);
        if (!lease.TryFailed(kind.Token(), _log))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {lease.Id} hunt {lease.Ground}: {lease.TriesLeft} of {lease.Tries} tries are left after the failure ({why}): she goes home alive and the order sends her back to {lease.Ground}; the ground stays set aside for the ladder"));
            _story.Add(_clock, AutopilotPlain.OrderTryFailed(what, lease.FailedTries, lease.Tries));
            return true;
        }

        if (lease.Tries > 1 && lease.TriesLeft == 0)
        {
            _story.Add(_clock, AutopilotPlain.OrderTriesUsed(what, lease.Tries, _options.ApproachHolds.MinutesLeft(lease.Ground) ?? (int)(SetAsides.CycleSeconds / 60)));
        }

        return false;
    }

    /// <summary>
    /// The calibration miss of <paramref name="ground"/>'s set-aside, once (<see cref="ApproachHolds.TakeMiss"/>), when the ladder chose the ground and no order did: what the way out's check and the rating said of it, and what
    /// happened. What is not at hand is named, not made up.
    /// </summary>
    /// <param name="ground">The ground's key.</param>
    private void CalibrationMiss(string ground)
    {
        if (_options.ApproachHolds.TakeMiss(ground) is not { } miss)
        {
            return;
        }

        var lease = _options.Leases.Current is { Steers: true } live && string.Equals(live.Ground, ground, StringComparison.Ordinal) ? live : null;
        if (lease is { Until.Kind: not HuntUntilKind.Rating })
        {
            return; // an order's ground is the owner's choice, not the ladder's
        }

        var c = CultureInfo.InvariantCulture;
        var level = _session is { } session && session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var read) ? read.ToString(c) : "unread";
        _log.Warn(LogCategory, $"ladder: calibration miss: ground={ground} level={level} kind={miss.Kind.Token()}: the rating's verdict for it was {VerdictWords(ground, lease?.Until.Rated)}; what happened: {miss.Why}");
    }

    /// <summary>What was said of <paramref name="ground"/> before she went: the rating's pick when her own switch chose it, else what its last pick said of it, and the way out's approach lines as they were printed; else what is missing.</summary>
    private string VerdictWords(string ground, RatedSwitchFacts? rated)
    {
        var said = new List<string>();
        if (rated is not null)
        {
            var survives = _options.GroundRules?.GatesIgnored == true ? "not-judged (gates = ignore in her settings file)" : $"yes (death bar {GroundPickRule.DeathBar}, rated strict)";
            said.Add(string.Create(CultureInfo.InvariantCulture, $"her own switch by the rating: buff_cycle={rated.Cycle} from={rated.From} from_xp_h={rated.FromXpPerHour:0} to={rated.To} to_xp_h={rated.ToXpPerHour:0} gain={rated.Gain * 100:+0;-0}% survives={survives}"));
        }
        else if (_options.FirstPick.LastSaid(ground) is { } last)
        {
            said.Add(string.Create(CultureInfo.InvariantCulture, $"the rating's last pick weighed it: buff_cycle={last.Cycle} xp_h={last.Row.XpPerHour ?? 0:0} survives={(last.Row.Survives ? "yes" : "no")}: {last.Row.Why}"));
        }

        if (_approachSaid.TryGetValue(ground, out var lines))
        {
            said.Add($"[{lines.Check}] [{lines.Cost}]");
        }

        return said.Count > 0
            ? string.Join("; ", said)
            : $"not at hand: no way out printed an approach check for {ground} this run (it records no approach, or none has judged it) and no rating weighed it";
    }
}

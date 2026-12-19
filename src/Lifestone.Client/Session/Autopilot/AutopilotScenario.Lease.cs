using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The scenario's side of an ordered hunt (<see cref="OrderLeases"/>): the take that arms the lease, what each rung read says of it, its clock on its ground, its end in a lull or at the known state, and its end at a death
/// (docs/instructions.md section 3, the hunt row; section 16, the hunt lease).
/// </summary>
public sealed partial class AutopilotScenario
{
    private readonly List<uint> _leaseScratch = [];
    private IStoppableFight? _leaseFight; // the fight the lease's clock belongs to: a new fight starts it again, so no trip or wait between fights counts
    private double _leaseFightClock = double.NaN;
    private int _leaseFightKills;
    private string? _leaseLullLogged; // the lease whose wait for a lull was logged
    private string? _leaseWaitLogged; // the order whose move-on wait was logged, or "end:<id>" for a lease's end
    private string? _leaseDueLogged; // the displaced trophy job last logged
    private bool _leaseStop; // the lull's order stop was a hunt's: the fight's end ends the cycle so its check moves her
    private (string Id, string Ground)? _leaseOver; // the lease this run ended: a move from its ground is its rung change back
    private string? _tapersFillFor; // the log prefix of the lease the taper fill was set for
    private int _tapersFillTrips = -1; // TripsMade when this run first saw the taper fill wanted, or -1

    /// <summary>The fight's stop when a hunt lease ends in a lull: the cycle ends at once and its check takes her own rung by a normal rung change.</summary>
    public static FightStopReason LeaseOver { get; } = new("lease-over");

    /// <summary>The last rung read's reason (<see cref="RungChoice.Reason"/>) that was not a probe, or null before one.</summary>
    public string? RungReason { get; private set; }

    /// <summary>The reason that read's steer replaced (<see cref="RungChoice.Displaced"/>), or null.</summary>
    public string? RungDisplaced { get; private set; }

    /// <summary>The ground that read's own choice named when a steer replaced it (<see cref="RungChoice.DisplacedGround"/>), or null.</summary>
    public string? RungDisplacedGround { get; private set; }

    /// <summary>How many items of weenie <paramref name="wcid"/> she holds now, stacks summed; 0 with no session.</summary>
    /// <param name="wcid">The weenie class id.</param>
    public int HeldCountOf(uint wcid) => _session is { } session ? GearInventory.CountOf(session.State, _leaseScratch, wcid) : 0;

    /// <summary>Check the same gates before ranking and again at the take so a blocked winner cannot hide the next choice.</summary>
    public string? RatingRefusal(string ground, int level) => RatingRefusal(ground, level, []);

    private string? RatingRefusal(string ground, int level, List<string> warnings)
    {
        if (_session is not { } session || level < 1)
        {
            return "character not ready";
        }

        if (_options.Trial is { Steers: true } || SteeringKillTask() is not null || RungReason?.StartsWith(RungOwner.JobPrefix, StringComparison.Ordinal) == true)
        {
            return "a trial or quest is steering";
        }

        if (_options.GroundRules?.Refusal(ground, GroundTaker.Rating, level) is { } settings)
        {
            return settings;
        }

        var holds = _options.ApproachHolds;
        if (holds.AbandonedOf(ground) is { } abandoned)
        {
            return abandoned;
        }

        if (holds.IsHeld(ground))
        {
            return "ground held this session";
        }

        // A switch will be taken as a hunt order. Check the same hard
        // requirements now, before spending time building a map for it.
        var ladder = _options.GroundRules?.Ladder ?? (_ladder ??= LadderLoader.WarMage);
        if (RungOwner.OrderedHuntRefusal(ladder, ground, level, warnings, out var gate, LadderQuestDone, _options.GroundRules, _context.Routes, session.State.Self.Qualities.TryGetVitae(out _)) is { } refused)
        {
            return refused;
        }

        if (_options.GroundRules?.GatesIgnored == true || _options.RungHoldsReportOnly)
        {
            return null;
        }

        return holds.Vitae.HeldWhy(ground) ?? (gate is null ? null : TakeGateShut(session, gate));
    }

    /// <summary>
    /// Takes a hunt order at a safe point. In order: the job, a trial that steers, her level, an end already met (<see cref="Commands.CommandRunner.AlreadyName"/>, nothing armed), the facts of <see cref="RungOwner.OrderedHuntRefusal"/>, the run a move-on started
    /// still in its first second (the order waits), then the risks named warnings on the order and the lease, the lease armed, and the order ended <c>lease-armed:&lt;ground&gt;</c>. True when the lease was armed.
    /// </summary>
    /// <param name="order">The hunt order.</param>
    /// <param name="where">The safe point (the log).</param>
    internal bool HuntTake(ScenarioOrder order, string where)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.Hunt is not { } ask)
        {
            OrderTake(order, where);
            OrderEnd(order, ok: false, "failed:no-hunt", $"check before at the {where}: a hunt order needs its ground and its end (a fault in its owner)");
            return false;
        }

        if (_session is not { } session)
        {
            return false; // nothing is read yet: the next safe point takes it
        }

        var level = session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var read) ? read : 0;
        var ladder = _ladder ??= LadderLoader.WarMage;
        var warnings = new List<string>();
        var lease = new HuntLease(order.Id, ask.Ground, ask.Until, session.Clock.Time.GetUtcNow(), ask.Saved, ask.Tries);
        string? refused = null;
        RungGate? gate = null;
        if (_options.Job != AutopilotJob.LevelUp || _options.Task.Kind != AutopilotTaskKind.Job)
        {
            var job = _options.Job.ToString().ToLowerInvariant();
            refused = $"not-level-up: the rung read runs only under --autopilot-job=level-up (the job is {job}{(_options.Task.Kind == AutopilotTaskKind.Job ? string.Empty : ", with the task " + _options.Task.Name)})";
        }
        else if (_options.Trial is { Steers: true } trial)
        {
            refused = $"trial-steers: the trial of {trial.Ground} steers ({trial.Phase.ToString().ToLowerInvariant()})";
        }
        else if (level < 1)
        {
            refused = "level:unread: her level is not read (PropertyInt 25)";
        }
        else if (ask.Until.Kind == HuntUntilKind.Rating && RatingRefusal(ask.Ground, level, warnings) is { } blocked)
        {
            refused = blocked;
            if (CanReplaceHunt)
            {
                GroundFailed(ask.Ground, GroundFailure.TripOutFailed, blocked);
            }
        }
        else if (lease.Met(level, HeldCountOf, out var evidence, session.State.OwnerFigures.Taper.TripUnder))
        {
            OrderTake(order, where);
            OrderEnd(order, ok: true, Commands.CommandRunner.AlreadyName, $"check before at the {where}: its end is met already ({evidence}); nothing is armed");
            return false;
        }
        else if (_options.Leases.Current is { Steers: true } live && !_options.Leases.YieldsTo(ask.Until, _log))
        {
            refused = $"busy: the hunt {live.Id} on {live.Ground} still steers; one lease at a time";
        }
        else if (ask.Until.Kind != HuntUntilKind.Rating)
        {
            refused = RungOwner.OrderedHuntRefusal(ladder, ask.Ground, level, warnings, out gate, LadderQuestDone, _options.GroundRules);
        }

        if (refused is not null)
        {
            OrderTake(order, where);
            OrderEnd(order, ok: false, "refused:" + TokenOf(refused), refused);
            return false;
        }

        if (InMoveOnFirstSecond)
        {
            order.Detail = "the run a move-on started is under its first second (AutopilotHostLogic.MoveOnLoopSeconds)";
            if (_leaseWaitLogged != order.Id)
            {
                _leaseWaitLogged = order.Id;
                _log.Info(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: check before at the {where}: it waits: {order.Detail}");
            }

            return false;
        }

        if (ask.Until.Kind != HuntUntilKind.Rating && gate is not null && TakeGateShut(session, gate) is { } shut)
        {
            warnings.Add(shut);
        }

        if (ask.Until is { Kind: HuntUntilKind.Level, N: var until } && GroundCatalog.TryGet(ask.Ground)?.Entry is { MaxLevel: { } max } entry && until > max)
        {
            warnings.Add(string.Create(CultureInfo.InvariantCulture, $"until-past-portal:{entry.Wcid}: the entry admits levels to {max}; until level {until}"));
        }

        OrderTake(order, where);
        foreach (var warning in warnings)
        {
            order.Warn(warning);
            lease.Warn(warning);
            _log.Warn(LogCategory, $"autopilot order: {order.Id} {Describe(order)}: check before: warning {warning}: the order runs past it (owner ruling 5)");
        }

        _options.Leases.Arm(lease);
        TaperFillSync(session);
        OrderEnd(order, ok: true, "lease-armed:" + ask.Ground, string.Create(CultureInfo.InvariantCulture, $"check before at the {where}: the lease is armed: she hunts {ask.Ground} until {lease.Words} (kills={lease.Kills}, fight_s={lease.FightSeconds:0})"));
        return true;
    }

    /// <summary>The gate of the hunt's ground read whole on the buffs standing now, as a quest order's step ground is (<see cref="QuestOrderGate"/>): its warning when a line reads shut, else null.</summary>
    private string? TakeGateShut(IGameSessionView session, RungGate gate)
    {
        var buffs = GateBuffs(session);
        var shut = RungGateRule.Check(gate, session.State.Self.Qualities, GateKnows(session), buffs.Active, buffs.Reach, GateStandsNow()).Where(c => !c.Met).ToList();
        return shut.Count == 0 ? null : $"{GateShutToken}{gate.Rung}: the {gate.Rung} gate's lines are read shut at the take: {string.Join(", ", shut.Select(c => $"{c.Name} ({c.Read})"))}";
    }

    /// <summary>
    /// What a rung read that was not a probe says of the lease: the reason and what its steer displaced, kept for the picture; each new warning (by token, or a changed detail) on the lease with a Warn line; a fact that refuses it now
    /// (<see cref="LeaseRefused"/>), save a level not read; and a trophy job its steer displaced, logged once at each change.
    /// </summary>
    private void LeaseNoted(RungChoice choice, bool leaving, string path, bool fighting)
    {
        RungReason = choice.Reason;
        RungDisplaced = choice.Displaced;
        RungDisplacedGround = choice.DisplacedGround;
        if (choice.Ordered is not { } read || _options.Leases.Current is not { Steers: true } lease || lease.Id != read.Id)
        {
            return;
        }

        var prefix = $"autopilot order: {lease.Id} hunt {lease.Ground}: ";
        if (read.Refused is { } refused)
        {
            var token = TokenOf(refused);
            if (token != "level:unread")
            {
                LeaseRefused(lease, $"failed:hunt:{lease.Ground}:{token}", $"{path}: {refused}", fighting);
            }

            return;
        }

        foreach (var warning in read.Warnings)
        {
            if (lease.Warn(warning))
            {
                _log.Warn(LogCategory, $"{prefix}{(leaving ? "way out" : path)}: warning {warning}: the order runs past it (owner ruling 5)");
            }
        }

        if (choice.Displaced is { } displaced && displaced.StartsWith("job:", StringComparison.Ordinal) && displaced != _leaseDueLogged)
        {
            _leaseDueLogged = displaced;
            _log.Info(LogCategory, $"{prefix}a trophy job is due ({displaced}): the bounded hunt stands (owner decision 7)");
        }
    }

    /// <summary>
    /// A fact that refuses the lease now is its end, asked as a cancel is (<see cref="HuntLease.AskEnd"/>) and made where every end is (<see cref="LeaseEndDue"/>), so an end met already comes first and the fact is not asked: at a
    /// check, at once; in a fight, at the next lull or its bound (<see cref="LeaseOverAtLull"/>), whose stop ends the fight on its ground so the cycle's check takes her own rung.
    /// </summary>
    private void LeaseRefused(HuntLease lease, string outcome, string detail, bool fighting)
    {
        if (_session is not { } session)
        {
            return;
        }

        var level = session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var read) ? read : 0;
        if (lease.EndAsked is null && !lease.Met(level, HeldCountOf, out _, session.State.OwnerFigures.Taper.TripUnder))
        {
            lease.AskEnd(outcome, detail);
            if (lease.Until.Kind == HuntUntilKind.Rating && CanReplaceHunt)
            {
                GroundFailed(lease.Ground, GroundFailure.TripOutFailed, detail, endsOrder: false);
            }
            if (fighting)
            {
                _log.Info(LogCategory, $"autopilot order: {lease.Id} hunt {lease.Ground}: {outcome} is asked: a fact refuses the hunt now ({detail}): the fight ends in the next lull ({LastHitNow()})");
            }
        }

        if (!fighting && LeaseEndDue(lease, session) is { } due)
        {
            LeaseEnd(lease, due.Outcome, due.Detail);
        }
    }

    /// <summary>Each fight frame: the kills the fight made since the last frame and the seconds since then, counted on the lease only on its ground (the trial's clock, <see cref="TrialFightFrame"/>); the first such frame turns it on.</summary>
    private void LeaseFightFrame(IStoppableFight fight, int kills)
    {
        if (!ReferenceEquals(fight, _leaseFight))
        {
            (_leaseFight, _leaseFightClock, _leaseFightKills) = (fight, double.NaN, 0);
        }

        if (_options.Leases.Current is not { Steers: true } lease || _options.Job != AutopilotJob.LevelUp || _options.Task.Kind != AutopilotTaskKind.Job
            || !string.Equals(_ground.Key, lease.Ground, StringComparison.Ordinal) || !InGround() || _session is not { } session)
        {
            (_leaseFightClock, _leaseFightKills) = (double.NaN, kills); // a frame off its ground counts neither its kills nor its seconds
            return;
        }

        lease.Reached(_log);
        TaperFillSync(session); // on its ground: the ruled taper line again
        lease.Kill(kills - _leaseFightKills, session.Clock.Time.GetUtcNow(), _log);
        _leaseFightKills = Math.Max(_leaseFightKills, kills);
        if (!double.IsNaN(_leaseFightClock))
        {
            lease.Fought(_clock - _leaseFightClock);
        }

        _leaseFightClock = _clock;
    }

    /// <summary>
    /// A hunt until her tapers run low sets off with the full keep (<see cref="HuntLease.WantsFullTapers"/>): while it wants it, the counters' taper line calls a trip under its keep (<see cref="BuffBotCover.FillTapers"/>). The fill is
    /// served once she holds the keep, or once a trip of this run ended since the fill was wanted, so a purse that cannot pay the keep calls no second trip; then, or once she is on its ground, the line is the ruled one again. Each
    /// set and clear is logged once. Read every frame in the world, and at the take and the lease's turn on.
    /// </summary>
    private void TaperFillSync(IGameSessionView session)
    {
        var lease = _options.Leases.Current;
        var want = lease is { WantsFullTapers: true } && _options.Job == AutopilotJob.LevelUp && _options.Task.Kind == AutopilotTaskKind.Job;
        string? served = null;
        if (want)
        {
            _tapersFillFor = $"autopilot order: {lease!.Id} hunt {lease.Ground}: ";
            _tapersFillTrips = _tapersFillTrips < 0 ? TripsMade : _tapersFillTrips;
            if (_counters.TaperIndex is var i and >= 0)
            {
                var held = HeldCountOf(FociComponents.PrismaticTaperWcid);
                var keep = _counters.LineAt(i).Keep;
                served = held >= keep
                    ? string.Create(CultureInfo.InvariantCulture, $"she holds {held} Prismatic Tapers, the line's keep {keep}")
                    : TripsMade > _tapersFillTrips ? string.Create(CultureInfo.InvariantCulture, $"a trip ended since the fill was asked, and she holds {held} of the line's keep {keep}: no second trip for it") : null;
            }

            if (served is not null)
            {
                lease!.TapersFilled();
                want = false;
            }
        }
        else
        {
            _tapersFillTrips = -1;
        }

        if (!BuffBotCover.For(session.State).SetFillTapers(want))
        {
            return;
        }

        if (want)
        {
            _log.Info(LogCategory, $"{_tapersFillFor}the full kit: her Prismatic Taper line calls a trip under its keep until she holds it, so she sets off with it (until tapers)");
            return;
        }

        var why = served ?? (lease is { Steers: true, Until.Kind: HuntUntilKind.Tapers, FoughtThere: true } ? "she is on its ground" : "no hunt until tapers wants it");
        _log.Info(LogCategory, $"{_tapersFillFor ?? "autopilot order: "}the full kit is done ({why}): her Prismatic Taper line is the ruled one again");
        _tapersFillFor = null;
    }

    /// <summary>The lease's end when it is due: its end met, else the end asked of it (<c>cancelled:at-lull</c>, <c>expired</c>); null when none is.</summary>
    private (string Outcome, string Detail)? LeaseEndDue(HuntLease lease, IGameSessionView session)
    {
        var level = session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var read) ? read : 0;
        if (lease.Met(level, HeldCountOf, out var evidence, session.State.OwnerFigures.Taper.TripUnder))
        {
            return ($"done:hunt:{lease.Ground}:{lease.Until.Words.Split(' ')[0]}", evidence);
        }

        return lease.EndAsked is { } asked ? (asked, lease.EndAskedWhy ?? asked) : null;
    }

    private LullWait? _leaseWait; // the lease's end waits as a stop does, one wait a lease
    private string? _leaseLullFor;

    /// <summary>
    /// A trigger of the fight, beside the trial's: the lease's end is due, and the lull is waited for as a stop waits for it (<see cref="LullHolds"/>): no hostile in reach, or <see cref="StopLullSeconds"/> of waiting, since on a
    /// busy ground a hostile is always in reach (live 2026-11-30 16:00 UTC: a 30 minute hunt of the Barracks, its end met, fought 17 min more and ended only by the stop file). It ends by name and the fight ends with
    /// <see cref="LeaseOver"/> at the fight's own safe point.
    /// </summary>
    private bool LeaseOverAtLull(IGameSessionView session)
    {
        if (_options.Leases.Current is not { Steers: true } lease || LeaseEndDue(lease, session) is not { } due)
        {
            return false;
        }

        if (_leaseWait is null || _leaseLullFor != lease.Id)
        {
            (_leaseLullFor, _leaseWait) = (lease.Id, new(LullRead.Clear, StopLullSeconds));
        }

        if (_leaseLullLogged != lease.Id && !_leaseWait.Quiet(_hostiles, _clock))
        {
            _leaseLullLogged = lease.Id;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {lease.Id} hunt {lease.Ground}: {due.Outcome} is asked: the fight ends in the next lull ({_leaseWait.Holding(_hostiles, _clock)}), or {StopLullSeconds:0} s from now with no lull"));
        }

        if (LullHolds(_leaseWait, $"{LeaseOver.Name}: {lease.Id} {due.Outcome}"))
        {
            return false;
        }

        LeaseEnd(lease, due.Outcome, due.Detail);
        return true;
    }

    /// <summary>
    /// The known state's half of the end: a lease whose end is due while she is not fighting (at home, a trip's end) ends there, and the same frame's cycle check reads her own rung. In the first second of a run a move-on started
    /// (<see cref="InMoveOnFirstSecond"/>) the known state holds instead (true; the wait logged once), so the move back is no move-on loop.
    /// </summary>
    private bool LeaseEndAtKnownState(IGameSessionView session)
    {
        if (_options.Leases.Current is not { Steers: true } lease || LeaseEndDue(lease, session) is not { } due)
        {
            return false;
        }

        if (InMoveOnFirstSecond)
        {
            if (_leaseWaitLogged != "end:" + lease.Id)
            {
                _leaseWaitLogged = "end:" + lease.Id;
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {lease.Id} hunt {lease.Ground}: {due.Outcome} is due: it waits at the known state: the run a move-on started is under its first second ({SecondsThisRun:0.##} s of {AutopilotHostLogic.MoveOnLoopSeconds:0.##} s, AutopilotHostLogic.MoveOnLoopSeconds)"));
            }

            return true;
        }

        LeaseEnd(lease, due.Outcome, due.Detail);
        return false;
    }

    /// <summary>
    /// A death counted while the lease steers is one of its tries, on any ground (<see cref="LeaseGoesOn"/>); the last try's death ends it (the trial's rule), and the cycle's check after the recovery takes her own rung. With tries
    /// left the lease goes on, and the cycle's check after the recovery takes its ground again.
    /// </summary>
    private void LeaseDeath(int deaths)
    {
        if (_options.Leases.Current is not { Steers: true } lease)
        {
            return;
        }

        var detail = string.Create(CultureInfo.InvariantCulture, $"a death while the hunt steered (deaths={deaths})");
        if (!LeaseGoesOn(lease, GroundFailure.Death, detail))
        {
            LeaseEnd(lease, $"failed:hunt:{lease.Ground}:death", detail + lease.TriesNote);
        }
    }

    private void LeaseEnd(HuntLease lease, string outcome, string detail)
    {
        lease.End(outcome, detail, _log);
        _leaseOver = (lease.Id, lease.Ground);
        _ladderCycle = -1; // the next known state reads the rung again, however this fight or station ends
    }

    /// <summary>
    /// True when the lease that steered her to <paramref name="ground"/> has ended, in this run or before it (<see cref="OrderLeases.EndedGround"/>, a hand-back after a person's stop among them): a move from it is the lease's rung
    /// change back, not a move-on level or a wrong ground.
    /// </summary>
    private bool LeaseBackFrom(string ground) =>
        string.Equals(_leaseOver?.Ground, ground, StringComparison.Ordinal) || string.Equals(_options.Leases.EndedGround, ground, StringComparison.Ordinal);

    /// <summary>True while the run a move-on restart started is under its first second with no cycle ended: a rung move now is the host's move-on loop (<see cref="AutopilotHostLogic.MoveOnLoopSeconds"/>), so a take or an end waits.</summary>
    private bool InMoveOnFirstSecond => _handOverGiven is not null && _cycles == 0 && SecondsThisRun < AutopilotHostLogic.MoveOnLoopSeconds;

    private static string TokenOf(string refusal)
    {
        var at = refusal.IndexOf(": ", StringComparison.Ordinal);
        return at < 0 ? refusal : refusal[..at];
    }
}

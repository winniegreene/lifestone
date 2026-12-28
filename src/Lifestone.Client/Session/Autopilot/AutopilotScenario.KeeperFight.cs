using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// M6 7 BD, the one rule (live, 2026-11-07 03:34:49 to 03:37:53 UTC: a logistics trip asked in the Lodge with tuskers on her; the Trip state's keeper's pass rested and danced through 56 hits with no bolt, to her death; the third of this family after AZ's
/// pass in a fight and BB's keeper before a fight). In any state's keeper phase (<see cref="RunPhase.Vitals"/>, <see cref="RunPhase.Peace"/>) and any station's wait (<see cref="IStationWait"/>), on a ground, when a hit breaks the lull
/// (<see cref="HostileWatch.Lull"/>: docs/autopilot-rules.md, "A lull means no hits"), the keeper stops at once (<see cref="VitalsKeeper.Halt"/>), she fights back (M5 D88) until the lull (<see cref="KeeperFightOver"/>), and the state resumes from its start
/// (<see cref="KeeperResume()"/>). A creature that only stands near holds no state; one that hits her again is fought again. The trip's wait (<see cref="TripWaitsForLull"/>) and its urgent read (<see cref="TripUrgent"/>) ask the same lull.
/// It stands down for what must not fight: the retreat's way home, the urgent recall, the recall before a stop, a death not yet handled, a scripted death (<see cref="GuardStandsDown"/>), a mage's heal in place under the retreat line (the retreat rule decides; his way home takes too long to be the answer to a hit),
/// and a one-shot task, whose own fight-back is bounded (M6 6 FXM1: <see cref="TaskFightBackOver"/>; the task's stations fight back with their own legs). Every step is one line, <c>autopilot keeper:</c>.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The fight stop reason of the keeper's fight-back: the lull came, the state it stood in for resumes.</summary>
    public static FightStopReason KeeperFightDone { get; } = new("keeper-fight-back");

    /// <summary>The most seconds a halted keeper's action in flight is waited for before the fight starts anyway (named in the log): a cast's own bound is under it.</summary>
    public const double KeeperHaltSeconds = 15;

    /// <summary>What the fight-back stands in for: the state and spec that resume, whether it was the heal in place, and when it began.</summary>
    private sealed record KeeperBack(AutopilotState State, StationSpec Spec, bool HealOnly, string? Detail, double At, bool Retreating = false);

    private KeeperBack? _keeperBack; // the fight running stands in for this state
    private double _keeperHaltAt = double.NaN; // a halted keeper's action in flight is ending
    private string _keeperHaltHostile = string.Empty;
    private string _keeperHaltWait = string.Empty;
    private bool _tripLullLogged; // the trip's wait for the lull, logged once a wait
    private bool _tripUnpayableLogged; // the urgent recall that was asked and cannot be paid, logged once a wait
    private bool _tripUrgent; // the fight stops to leave at once: the recall, then the trip
    private bool _urgentAsked; // the next BeginRun is the urgent recall
    private bool _urgentRecall; // the urgent recall's run: no keeper's pass, and the rule stands down
    private bool _urgentNoLullAsked; // the next urgent recall leaves a fight-back that owed a trip and got no lull
    private bool _urgentNoLull; // the urgent recall's run is that one, for the HUD

    // Who waits for the lull, on what read and for how long at most (LullWait).
    private readonly LullWait _stopWait = new(LullRead.Clear, StopLullSeconds); // a stop: its way home stands the keeper's fight-back down
    private readonly LullWait _departureWait = new(LullRead.NoHit); // an end of a ground fight that takes her off the ground: a departure leaves in a lull
    private readonly LullWait _inPlaceWait = new(LullRead.Clear); // an end or an act where she stands
    private readonly LullWait _tripWait = new(LullRead.NoHit); // an owed trip; its bound is her settings file's trip_wait_seconds (TripWaitLimit)
    private readonly LullWait _fightBackWait = new(LullRead.NoHit); // the keeper's fight-back; the bound for a trip she owes is TripWaitLimit, else KeeperTripLullSeconds

    /// <summary>Her settings file's <c>trip_wait_seconds</c>: the most a trip she owes waits for a lull before she leaves by Lifestone Recall; null is <c>none</c>.</summary>
    internal double? TripWaitLimit => _options.GroundRules?.Settings.TripWaitSeconds;

    /// <summary>Clears what a fight-back and a halt hold: every run's start and the known state (a run that begins for any other reason owes nothing to the state before it).</summary>
    private void KeeperForget()
    {
        (_keeperBack, _keeperHaltAt, _tripUrgent) = (null, double.NaN, false);
        SurvivalForget();
    }

    /// <summary>The rule's condition (see the class): true when a hit broke the lull, on a ground, and nothing that must not fight is running. <paramref name="hostile"/> names the last hit.</summary>
    private bool KeeperGivesWay(IGameSessionView session, out string hostile)
    {
        hostile = string.Empty;
        if (_fightBackWait.Quiet(_hostiles, _clock)
            || _retreating || _urgentRecall || _finalStop is not null || _deathSeen || (_state == AutopilotState.Fight && _fightBack) || GuardStandsDown(_state, _unscripted, SawDeath(_deathTally))
            || _options.Task.Kind != AutopilotTaskKind.Job || (_healOnly && session.State.Policy.Role.CastsInTheField && UnderRetreatLine(session))
            || session.State.Self.Travel != SelfTravel.Present || Classify(session.State, _ground) != AutopilotPlace.Ground)
        {
            return false;
        }

        hostile = _fightBackWait.Holding(_hostiles, _clock);
        return true;
    }

    /// <summary>The last hit heard now, for a line that says the lull came or holds.</summary>
    private string LastHitNow() => _hostiles is { } watch ? HostileWatch.LastHit(watch.Lull(_clock), _clock) : "no watch on her";

    /// <summary>True when the health is under the ground's retreat line: in the heal in place the retreat rule decides there (M6 6 F2: home, or the heal that outheals what comes in).</summary>
    private bool UnderRetreatLine(IGameSessionView session) =>
        session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var max) && max > 0 && health * 100.0 / max < RetreatLineNow(session, out _);

    /// <summary>The rule in the keeper's phases: a frame of <see cref="RunPhase.Vitals"/> or <see cref="RunPhase.Peace"/>. Null: nothing stands against the phase, it goes on.</summary>
    private ScenarioStatus? KeeperStands(IGameSessionView session, double now)
    {
        if (!double.IsNaN(_keeperHaltAt))
        {
            return KeeperHaltStep(session, now);
        }

        if (_pending is { IsCompleted: false } || !KeeperGivesWay(session, out var hostile))
        {
            return null;
        }

        var wait = _phase == RunPhase.Vitals ? "the keeper's pass" : "the peace before the station";
        _log.Warn(LogCategory, $"autopilot keeper: check before: {wait} of the {StateName(_state)} state ({_spec?.Name ?? "none"}): a hostile is on her ({hostile}): the keeper stops at once and she fights back (M5 D88, M6 7 BD)");
        if (_phase == RunPhase.Vitals && _context.Keeper is { } keeper && keeper.Halt(now, $"a hostile is on her ({hostile})") && keeper.Halting)
        {
            (_keeperHaltAt, _keeperHaltHostile, _keeperHaltWait) = (_clock, hostile, wait);
            return ScenarioStatus.Running;
        }

        return KeeperFight(session, hostile, wait);
    }

    /// <summary>The halted keeper's action in flight ends (the check after the halt), then the fight, or the state goes on when the hostile went away meanwhile.</summary>
    private ScenarioStatus KeeperHaltStep(IGameSessionView session, double now)
    {
        var keeper = _context.Keeper!;
        keeper.Step(now);
        if (_deathSeen)
        {
            _keeperHaltAt = double.NaN;
            return UnscriptedDeath();
        }

        if (keeper.Halting)
        {
            if (_clock - _keeperHaltAt < KeeperHaltSeconds)
            {
                return ScenarioStatus.Running;
            }

            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot keeper: check after: the halted keeper's action did not end within {KeeperHaltSeconds:0} s: the fight starts anyway"));
        }

        _keeperHaltAt = double.NaN;
        return KeeperFight(session, _keeperHaltHostile, _keeperHaltWait);
    }

    /// <summary>
    /// M6 7 finish: the recovery's mana dance is a keeper's pass too, so the rule holds there: with a hostile on her the dance stops at once, the fix and its retry are dropped by name, she fights back, and the state resumes from its start. Only the dance: the other fixes
    /// are single actions that end in seconds, and a fight-back before the caster is wielded would have nothing to fight with. Null: nothing stands against the fix.
    /// </summary>
    private ScenarioStatus? ManaDanceGivesWay(IGameSessionView session)
    {
        if (!double.IsNaN(_keeperHaltAt))
        {
            return KeeperHaltStep(session, _clock);
        }

        if (_retry is not { Fix: RecoveryFix.ManaDance } retry || _spec is null || _deathSeen || _pending is { IsCompleted: false } || !KeeperGivesWay(session, out var hostile))
        {
            return null;
        }

        const string Wait = "the recovery's mana dance";
        _log.Warn(LogCategory, $"autopilot keeper: check before: {Wait} (reason={retry.Reason}) of the {StateName(_state)} state: a hostile is on her ({hostile}): the keeper stops at once, the fix and its retry are dropped, and she fights back (M5 D88, M6 7 BD)");
        (_fix, _retry) = (null, null);
        if (_context.Keeper is { } keeper && keeper.Halt(_clock, $"a hostile is on her ({hostile})") && keeper.Halting)
        {
            (_keeperHaltAt, _keeperHaltHostile, _keeperHaltWait) = (_clock, hostile, Wait);
            return ScenarioStatus.Running;
        }

        return KeeperFight(session, hostile, Wait);
    }

    private IStationWait? RunWait => (_run as IStationInner)?.Scenario as IStationWait ?? _run as IStationWait;

    /// <summary>The rule in a station's wait (<see cref="IStationWait"/>): the station ends by name and runs again from its start after the fight. Null: it does not wait, or nothing stands against it.</summary>
    private ScenarioStatus? StationWaitStands(IGameSessionView session)
    {
        if (RunWait is not { EndsForAttacker: false, Waiting: { } wait } || !KeeperGivesWay(session, out var hostile))
        {
            return null;
        }

        var name = _spec!.Name;
        _log.Warn(LogCategory, $"autopilot keeper: check before: {wait} in the {name} station of the {StateName(_state)} state: a hostile is on her ({hostile}): the station ends and she fights back (M5 D88, M6 7 BD)");
        DisposeRun();
        _phase = RunPhase.Done;
        _context.Observer.StationEnded(name, false, _clock);
        return KeeperFight(session, hostile, wait);
    }

    /// <summary>The fight from where she stands, in place of the state (a keeper's pass of the fight itself just gives way to it); when the lull came meanwhile, the state goes on.</summary>
    private ScenarioStatus KeeperFight(IGameSessionView session, string hostile, string wait)
    {
        var back = new KeeperBack(_state, _spec!, _healOnly, _upkeepDetail, _clock);
        if (!KeeperGivesWay(session, out _))
        {
            _log.Info(LogCategory, $"autopilot keeper: check after: no hostile is on her any more (at the check before: {hostile}; now: {LastHitNow()}): the {StateName(_state)} state goes on");
            return KeeperResume(back);
        }

        NoteWhy(KeeperFightDone.Name);
        if (_state == AutopilotState.Fight)
        {
            return BeginRun(AutopilotState.Fight, FightSpec, $"a hostile is on her ({hostile}) in {wait}: the fight starts at once (D88)");
        }

        var state = StateName(_state);
        _plainFightBack = true;
        var started = BeginRun(AutopilotState.Fight, FightSpec, $"a hostile is on her ({hostile}) in {wait} of the {state} state: she fights back (D88), then the state resumes (M6 7 BD)");
        if (_state == AutopilotState.Fight)
        {
            _keeperBack = back with { At = _clock };
        }

        return started;
    }

    /// <summary>
    /// True when the fight that stands in for a state is over: the lull came (<see cref="HostileWatch.Lull"/>), whoever still stands near. While a fight-back runs no other trigger of the fight is read: the state it stands in for is
    /// what comes next.
    /// </summary>
    private bool KeeperFightOver()
    {
        if (_keeperBack is not { } back || _hostiles is null || !_fightBackWait.Quiet(_hostiles, _clock) || FightBackGoesOn(back.State))
        {
            return false;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot keeper: the fight-back is over after {_clock - back.At:0.#} s: the lull: no hit for {HostileWatch.AttackQuietSeconds:0} s ({LastHitNow()}): the {StateName(back.State)} state resumes"));
        return true;
    }

    // ------------------------------------------------------------------------------------------------ the fight-back's loot

    private KeeperBack? _keeperLootRead; // the fight-back whose loot was decided (one line a fight-back)
    private bool _keeperLootHeldAsked; // and the hold was asked for it

    /// <summary>Lifestone's own switch for <see cref="KeeperLootFrame"/>'s rule, so a test can show the fault it closes (true: a fight-back on her own ground loots; false: every fight-back holds the loot, as before it).</summary>
    internal bool FightBackLootsOnGround { get; set; } = true;

    /// <summary>
    /// True when the state a fight-back stands in for runs where she stands: the buff state (a pass in the ground) and the upkeep (its buff, or the heal in place). The travel and the trip take her to or from the ground, and the death
    /// station walks to her corpse: a fight that stands in for one of those opens no corpse (M6 14 recall unblock, <c>m6-loot-hold</c>).
    /// </summary>
    /// <param name="state">The state the fight-back stands in for.</param>
    internal static bool StaysWhereSheStands(AutopilotState state) => state is AutopilotState.Buff or AutopilotState.Upkeep;

    /// <summary>
    /// M6 sprint (<c>m6-fightback-loot</c>; live run 11, 2026-11-21 14:55:12 to 15:29:30 UTC, <c>cache/m6/sprint/run11/step3-levelup.log</c>): in the Tusker Barracks a Tusker Guard attacked as a buff state began, and the
    /// keeper's fight-back held the loot for 436 s and then, after a second attack at 15:02:31, for 1,582.8 s more: 137 kills and no corpse opened, two Guard Tusk carriers among them. The hold (M6 14, live 2026-11-14 17:27:42) was
    /// written for a recall's recovery that fought back on the travel state, and it fired for every fight-back. Now, each frame of a fight-back whose loot is not held:
    /// <list type="bullet">
    /// <item>Check before: the state it stands in for runs where she stands (<see cref="StaysWhereSheStands"/>), and her live position is on the rung's ground (<see cref="Classify"/>: the ground's own landblocks and cells). Then the
    /// fight loots as it always does, said once a fight-back.</item>
    /// <item>Otherwise (the state takes her away, or she has stepped off the ground's cells), act: the loot is held, as before, by name. Check after: the fight reads the hold back (a fight with no loot of its own holds none).</item>
    /// </list>
    /// </summary>
    private void KeeperLootFrame(IGameSessionView session, IStoppableFight fight, KeeperBack back)
    {
        if (_keeperLootHeldAsked && ReferenceEquals(_keeperLootRead, back))
        {
            return; // asked once for this fight-back (a fight with no loot of its own never reads it held)
        }

        var state = StateName(back.State);
        var place = Classify(session.State, _ground);
        var stays = FightBackLootsOnGround && StaysWhereSheStands(back.State);
        if (stays && place == AutopilotPlace.Ground)
        {
            if (!ReferenceEquals(_keeperLootRead, back))
            {
                (_keeperLootRead, _keeperLootHeldAsked) = (back, false);
                _log.Info(LogCategory, $"autopilot keeper: loot: check before: the fight-back stands in for the {state} state, which runs where she stands, and she stands on {_ground.Name} ({Cell(session)}): the fight loots as it always does (m6-fightback-loot)");
            }

            return;
        }

        var why = !stays
            ? $"the fight stands in for the {state} state (a keeper's fight-back, M6 7 BD)"
            : $"the fight stands in for the {state} state and she stands off {_ground.Name} ({Cell(session)}, {place.ToString().ToLowerInvariant()}; a keeper's fight-back, M6 7 BD)";
        _log.Info(LogCategory, $"autopilot keeper: loot: check before: {why}: the loot is held (m6-loot-hold, m6-fightback-loot)");
        fight.HoldLoot(why);
        (_keeperLootRead, _keeperLootHeldAsked) = (back, true);
        if (fight.LootHeld is { } held)
        {
            _log.Info(LogCategory, $"autopilot keeper: loot: check after: the fight's loot is held: {held}");
        }
        else if (fight is FightScenario)
        {
            _log.Warn(LogCategory, $"autopilot keeper: loot: check after: the fight's loot is not held after the ask ({why}) (m6-fightback-loot)");
        }
    }

    /// <summary>The state the fight stood in for runs again from its start (<see cref="KeeperBack"/>).</summary>
    private ScenarioStatus KeeperResume() => _keeperBack is { } back ? KeeperResume(back) : EnterKnown("the keeper's fight-back is over and no state waits");

    private ScenarioStatus KeeperResume(KeeperBack back)
    {
        if (back.HealOnly)
        {
            _upkeepDetail = back.Detail;
            return BeginHeal("the keeper's fight-back is over: the heal in place resumes");
        }

        _plainResumed = back.State;
        _retreating |= back.Retreating && back.State == AutopilotState.Travel; // the way home a recall's mana need gave way on resumes as the retreat it was (AutopilotScenario.RecallUnpaid.cs)
        return BeginRun(back.State, back.Spec, $"the keeper's fight-back is over: the {StateName(back.State)} state resumes ({back.Spec.Name})", resume: true);
    }

    // ------------------------------------------------------------------------------------------------ the trip waits for the lull

    /// <summary>The seconds a stop request or an ordered hunt's end waits for a lull at most: a pack that never lets up does not hold it for ever.</summary>
    public const double StopLullSeconds = 120;

    /// <summary>
    /// M6 8 (live 2026-11-11 15:22 UTC, the climb's second death): a stop request (the stop file, the minutes, the level) reached a fight with tuskers on her. The fight ended at once, the way home's needs healed the mana away and
    /// rested her standing among them, and she died 55 s later with the recall never cast. A stop does not leave a fight with attackers on her: she fights on until no hostile is in reach, at most <see cref="StopLullSeconds"/>
    /// (logged when it begins and when the bound ends it). The retreats, for health and for mana, are read after it as ever.
    /// </summary>
    private bool StopWaitsForLull(string stop) => LullHolds(_stopWait, stop);

    /// <summary>
    /// A bounded wait with its lines: a stop's (<see cref="StopWaitsForLull"/>) and an ordered hunt's end (<see cref="LeaseOverAtLull"/>). True while it holds. Both wait until she is clear (<see cref="LullRead.Clear"/>), stricter
    /// than the lull: the way home after a stop stands the keeper's fight-back down, so nothing would answer a creature that wakes. Being stricter, it never leaves while the keeper would refuse.
    /// </summary>
    private bool LullHolds(LullWait wait, string stop)
    {
        var step = wait.Step(_hostiles, _clock);
        switch (step)
        {
            case LullStep.Came:
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot fight: the stop ({stop}) waited {wait.Waited:0} s for the lull: no hostile is in reach now ({LastHitNow()}), the fight is asked to stop"));
                break;
            case LullStep.Began:
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot fight: the stop ({stop}) waits for the lull, at most {StopLullSeconds:0} s: {wait.Holding(_hostiles, _clock)} (M6 8: a stop does not leave a fight with attackers on her)"));
                break;
            case LullStep.Bound:
                _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot fight: the stop ({stop}) waited {StopLullSeconds:0} s and a hostile is still in reach ({wait.Holding(_hostiles, _clock)}): the fight is asked to stop now"));
                break;
        }

        return step is LullStep.Began or LullStep.Holds;
    }

    /// <summary>
    /// M6 7 BD: true while a logistics trip asked in the fight waits for the lull (<see cref="HostileWatch.Lull"/>): a trip never leaves a fight with attackers on her (the live death began with a trip asked with tuskers on her).
    /// A creature that only stands in reach does not hold it: sprint 20 held a trip 3 min for a tusker she could not hit that never attacked (docs/autopilot-rules.md, "A lull means no hits"). The keeper's check before the trip's
    /// station reads the same lull, so a trip this lets go is not turned into a fight-back there. The wait is logged once. The check repeats with the counters'.
    /// With <c>trip_wait_seconds</c> in her settings file (<see cref="TripWaitLimit"/>) the wait ends at that limit too, by <see cref="LeavesAtTheLimit"/>. The buff bot's trip uses the spell's remaining time instead.
    /// </summary>
    /// <param name="what">The trip, for the line.</param>
    /// <param name="buffBot">The bot's trip has its own urgent recall deadline.</param>
    private bool TripWaitsForLull(string what, bool buffBot = false)
    {
        if (_tripWait.Step(_hostiles, _clock) is LullStep.Free or LullStep.Came)
        {
            (_tripLullLogged, _tripUnpayableLogged) = (false, false);
            return false;
        }

        var waitLimit = buffBot ? null : TripWaitLimit;
        if (!_tripLullLogged)
        {
            _tripLullLogged = true;
            var limit = waitLimit is { } seconds ? string.Create(CultureInfo.InvariantCulture, $", at most {seconds:0} s ({AutopilotSettingsFile.TripWaitSecondsKey})") : string.Empty;
            _log.Info(LogCategory, $"autopilot fight: the trip waits for the lull: {what}: {_tripWait.Holding(_hostiles, _clock)}{limit} (M6 7 BD: a trip does not leave a fight with attackers on her)");
        }

        return !(waitLimit is { } cap && _tripWait.Waited >= cap && LeavesAtTheLimit(what, cap));
    }

    /// <summary>
    /// The owed trip's wait ran its limit with no lull: she leaves by the urgent recall (<see cref="TripUrgent"/>) when it is payable, and fights on, by name, when it is not. True when the trip goes, by the recall:
    /// the leave is the one a stop line takes, with no keeper's pass and no leave refresh, and the HUD tells the player why (<see cref="AutopilotPlain.NoLullRecall"/>).
    /// </summary>
    private bool LeavesAtTheLimit(string what, double limit)
    {
        if (_session is not { } session || !TripUrgent(session, string.Create(CultureInfo.InvariantCulture, $"{what}: no lull came in {limit:0} s ({AutopilotSettingsFile.TripWaitSecondsKey})")))
        {
            return false;
        }

        _urgentNoLullAsked = _tripUrgent;
        return true;
    }

    /// <summary>
    /// M6 7 BD: the stop line's trip (she is out of a needed component, so a lull may never serve her): in the lull (<see cref="HostileWatch.Lull"/>), the trip as ever; with a hit on her, the urgent recall when it is payable, by name
    /// (<see cref="ManaWayOut.RecallPayable"/>), else she fights on and the trip waits for the lull, by name. True when the fight stops for the trip.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="what">The stop line, for the line.</param>
    private bool TripUrgent(IGameSessionView session, string what)
    {
        if (_tripWait.Quiet(_hostiles, _clock))
        {
            (_tripLullLogged, _tripUnpayableLogged) = (false, false);
            return true;
        }

        var hostile = _tripWait.Holding(_hostiles, _clock);
        var (payable, why) = UrgentRecallRead(session);
        var lifestone = !payable && RecallShortOfTapers(session, out _);
        if (!payable && !lifestone)
        {
            if (!_tripUnpayableLogged)
            {
                _tripUnpayableLogged = true;
                _log.Warn(LogCategory, $"autopilot fight: urgent-trip: {what}: {hostile}: Lifestone Recall is not payable ({why}): she fights on and the trip waits for the lull");
            }

            return false;
        }

        _tripUrgent = true;
        var by = lifestone ? "short of a component for Lifestone Recall, so /lifestone" : $"Lifestone Recall is payable ({why})";
        _log.Warn(LogCategory, $"autopilot fight: urgent-trip: {what}: {hostile}: {by}: she leaves the fight by it, with no keeper's pass and no leave refresh, and the trip runs from home");
        return true;
    }

    /// <summary>
    /// A stock line under its stop line (<see cref="LogisticsVerdict.IsUnderStop"/>; the Prismatic Taper's is her settings file's trip line): she leaves now, hit or not, with no keeper's pass and no leave refresh,
    /// which burn what she is short of. With no recall to cast she goes the trip's usual way once no one is on her.
    /// </summary>
    private bool LeavesOutOfSupply(IGameSessionView session, string what)
    {
        if (!TripUrgent(session, what))
        {
            return false;
        }

        if (!_tripUrgent && (UrgentRecallRead(session).Payable || RecallShortOfTapers(session, out _)))
        {
            _tripUrgent = true;
            _log.Warn(LogCategory, $"autopilot fight: urgent-trip: {what}: out of a needed component: she leaves at once, with no keeper's pass and no leave refresh, and the trip runs from home");
        }

        return true;
    }

    /// <summary>The tag of a fight-back that leaves by the urgent recall for the trip it owes.</summary>
    public const string KeeperTripTag = "keeper-fight-trip";

    /// <summary>
    /// The seconds a fight-back that owes a trip waits for a lull before it leaves by the urgent recall. Shares the task fight-back's cap (<see cref="TaskFightBackMaxSeconds"/>). Try 5 in the Tusker Barracks
    /// (<c>cache/m6/sprint/run-fresh/one-window.log</c>, 2026-11-26 09:28:32 to 09:48 UTC): the guards kept attacking for 20 minutes with the trip owed, and she burned 286 Prismatic Tapers, from 288 to 2.
    /// </summary>
    public const double KeeperTripLullSeconds = TaskFightBackMaxSeconds;

    /// <summary>
    /// The fight-back's supply read (docs/autopilot-rules.md, "Supplies in a fight-back"). On the counters' cadence: a line under its stop line that a home vendor sells leaves at once; a trip owed (the fight-back stands in for the
    /// trip state, or a line is under its trip line) leaves once the fight-back has run <see cref="KeeperTripLullSeconds"/>. Either way she leaves only by the urgent recall (<see cref="TripUrgent"/>), when it is payable.
    /// True when the fight stops for the trip; <paramref name="owed"/> is the counters' verdict when they named the trip.
    /// </summary>
    private bool KeeperFightTripOut(IGameSessionView session, out LogisticsVerdict? owed)
    {
        owed = null;
        if (_keeperBack is not { } back || _clock - _lastCounters < CounterCheckSeconds)
        {
            return false;
        }

        _lastCounters = _clock;
        var read = CountersVerdict(session);
        var counted = read.Kind != LogisticsKind.Unread;
        var stop = counted && (read.IsStop || read.IsUnderStop) && !read.Carried && _counters.FirstCarriedShort() < 0;
        var lineTrip = counted && read.IsTrip;
        var standsForTrip = back.State == AutopilotState.Trip;
        if (!stop && !lineTrip && !standsForTrip)
        {
            return false;
        }

        var ran = _clock - back.At;
        if (!stop && !_fightBackWait.Past(back.At, _clock, TripWaitLimit ?? KeeperTripLullSeconds))
        {
            return false;
        }

        var what = stop
            ? $"the fight-back: {read.Reason}"
            : string.Create(CultureInfo.InvariantCulture, $"the fight-back owes a trip ({(lineTrip ? read.Reason : "it stands in for the trip state")}) and no lull came in {ran:0} s ({KeeperTripTag})");
        if (!(stop ? LeavesOutOfSupply(session, what) : TripUrgent(session, what)))
        {
            return false;
        }

        owed = stop || lineTrip ? read : null;
        _urgentNoLullAsked = !stop;
        return true;
    }

    /// <summary>The urgent recall begins: the trip stays owed (it runs from home, forced: the stop line is what it restocks); the state is Travel, no keeper's pass, and the rule stands down for this run.</summary>
    private ScenarioStatus BeginUrgentRecall()
    {
        (_tripPending, _tripForced, _tripCutWork, _tripStartedAt) = (true, true, false, _clock);
        _urgentAsked = true;
        var owed = _urgentNoLullAsked ? "a trip she owes got no lull" : "a stop line";
        return BeginRun(AutopilotState.Travel, RecallHomeSpec, $"urgent-trip: {owed}: Lifestone Recall, then the trip");
    }

    /// <summary>What the urgent recall reads from the session, as <c>TravelLeg.Retreat</c> judges it: the book, the tie, the pack's components, the mana for the cast and the station's need.</summary>
    /// <param name="session">The session.</param>
    /// <param name="manaAside">The mana is taken as paid, so the answer names every lack but the mana.</param>
    private (bool Payable, string Why) UrgentRecallRead(IGameSessionView session, bool manaAside = false)
    {
        if (session.State.Policy.Role.HomeByCommand)
        {
            return _context.Facts.NoLifestoneBind ? (false, RecallReadiness.NoBind) : LifestoneCovered(session);
        }

        if (!RecallNeeds(session, out var cost, out var shortOf))
        {
            return (false, "the spell table does not hold it");
        }

        var self = session.State.Self;
        var manaRead = self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _);
        return ManaWayOut.RecallPayable(self.Spellbook.Knows(Fighter.RecallHome.LifestoneRecallSpell), _context.Facts.RecallUnavailable(session.State), _context.Facts.LifestoneTied, shortOf, manaRead || manaAside, manaAside ? cost : mana, cost);
    }

    // /lifestone binds the hands for its whole motion and leaves his shield down in it, so his health pays for it with creatures on him, or running at him
    private (bool Payable, string Why) LifestoneCovered(IGameSessionView session)
    {
        var c = CultureInfo.InvariantCulture;
        if (_guard is { } guard && guard.RaceWithRunners(session, _clock, out var input, out var race) && input.Engaged)
        {
            return input.Health > race.WayOutTakes
                ? (true, string.Create(c, $"/lifestone: health {input.Health} covers the {race.WayOutTakes:0} its {input.WayOutSeconds:0.#} s in peace mode cost"))
                : (false, string.Create(c, $"/lifestone binds the hands for {input.WayOutSeconds:0.#} s in peace mode, which cost {race.WayOutTakes:0} health, and {input.Health} is left"));
        }

        return (true, "/lifestone asks for no mana and no component, and nothing is on him or runs at him");
    }

    /// <summary>What Lifestone Recall needs now, from the spell table and the live numbers: <paramref name="cost"/>, the cast's ceiling or the station's share of the mana, whichever is more; <paramref name="shortOf"/>, the component the pack lacks. False: the table does not hold it.</summary>
    private bool RecallNeeds(IGameSessionView session, out uint cost, out string? shortOf)
    {
        (cost, shortOf) = (0, null);
        if (!_context.Spells.TryGetValue(Fighter.RecallHome.LifestoneRecallSpell, out var info))
        {
            return false;
        }

        var self = session.State.Self;
        var account = _options.Buff?.AccountName;
        if (LevelFloor.HeldForAccount(session.State, info.School, account) is { } held && LevelFloor.ShortOf(held, info, out var need, account))
        {
            shortOf = need;
        }

        self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var max);
        cost = ManaWayOut.RecallNeed(info, max);
        return true;
    }
}

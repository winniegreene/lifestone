using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What holds a trip the trigger found due (<see cref="AutopilotScenario.TripNow"/>), in the trigger's order.</summary>
internal enum TripHold
{
    /// <summary>Nothing holds it.</summary>
    None,

    /// <summary>The trip loop guard (<see cref="TripLoopGuard"/>): trips wait some kills after two that sold and bought nothing.</summary>
    Loop,

    /// <summary>The minimum fight stint (<see cref="TripStint.Holds"/>).</summary>
    Stint,

    /// <summary>The sale's floor (<see cref="TripStint.HoldsSale"/>): a trip to sell waits; the trigger then reads the counters without the sale's triggers.</summary>
    SaleFloor,

    /// <summary>The buff bot's hour: the trip waits for the bot's own trip.</summary>
    BotHour,

    /// <summary>An attacker is on her: a trip never leaves a fight with attackers on her.</summary>
    Lull,

    /// <summary>The trip is for a lost starter focus whose replacement is set aside for the buff cycle.</summary>
    FocusAside,
}

/// <summary>The words of a <see cref="TripHold"/>, as the trigger's log lines print them.</summary>
internal static class TripHolds
{
    /// <summary>The hold in words (<c>the minimum stint</c>); empty for <see cref="TripHold.None"/>.</summary>
    /// <param name="hold">The hold.</param>
    public static string Words(this TripHold hold) => hold switch
    {
        TripHold.Loop => "the trip loop's hold",
        TripHold.Stint => "the minimum stint",
        TripHold.SaleFloor => "the sale's floor",
        TripHold.BotHour => "the buff bot's hour",
        TripHold.Lull => "the lull",
        TripHold.FocusAside => "the focus's set-aside",
        _ => string.Empty,
    };
}

/// <summary>
/// A trip the trigger found due and did not call (<see cref="AutopilotScenario.TripNow"/>): the counters' verdict, what holds it, since when this same trigger and hold have stood and when the trigger last checked. A value: it
/// allocates nothing.
/// </summary>
/// <param name="Verdict">The verdict the trip would carry (for <see cref="TripHold.SaleFloor"/>, the sale's verdict that was held).</param>
/// <param name="Hold">What holds it.</param>
/// <param name="Since">The autopilot's clock in seconds when this trigger (cause, line, scroll or focus) first stood under this hold.</param>
/// <param name="At">The autopilot's clock in seconds at the latest check that found it.</param>
internal readonly record struct TripCall(LogisticsVerdict Verdict, TripHold Hold, double Since, double At);

/// <summary>
/// M6 16 E5d (docs/automation-engine.md section 2.5; m6-plan.md D139): the outer loop and the session's trip desk (<see cref="TripDesk"/>).
/// <para><b>The one set of counters.</b> A scenario is built before its first step, so it states its counters first (<see cref="TripDesk.Stated"/>: its ground, its floor-only lines, its order lines) and the
/// desk adopts them at the first step of a session's read model (<see cref="BindTrips"/>): on a ground the session has not counted they become the session's; on one it has (a scenario rebuilt on the same ground, at a
/// hand-back) the session's are taken and the scenario states its own order lines and trip mark on them, which is what its own new counters held before this slice. A reconnect's new read model adopts the
/// counters the scenario holds, so the schedule's mark survives it as it did.</para>
/// <para><b>The verdict a trip carries.</b> Where the trigger calls a trip (the counters' verdict, the restockable stop, the hour, the buff bot's lines, a lapsed line) it states what it decided to the desk
/// (<see cref="CallTrip(IGameSessionView, LogisticsVerdict)"/>); the logistics station takes it. A frame of the fight that asks nothing, and a death, void a call no station took.</para>
/// <para><b>The read that moves nothing.</b> The audit's kit read, the buy-trip's decision that follows it and the panel ask the desk's reading twin (<see cref="TripReader"/>); the trigger alone checks the counters that
/// decide.</para>
/// </summary>
public sealed partial class AutopilotScenario
{
    private GameState? _tripState;
    private TripDesk? _trips;

    /// <summary>Takes the session's one set of counters for the job's ground, once a session's read model.</summary>
    /// <param name="session">The session.</param>
    private void BindTrips(IGameSessionView session)
    {
        if (ReferenceEquals(_tripState, session.State))
        {
            return;
        }

        _tripState = session.State;
        SaleDesk.For(session.State).StateJob(_context.Character, _context.Spells, _context.Facts); // M6 16 E5c2: who she is, the SpellTable and the job's facts, for the rule book's verdict outside a trip (the sale estimate, the audit's gate, the field's make-room rule)
        _trips = TripDesk.For(session.State);
        var stated = _counters;
        _counters = _trips.Adopt(_ground, stated, _floorOnly.Keys, m => _log.Info(LogCategory, m));
        if (!ReferenceEquals(stated, _counters))
        {
            _counters.OrderLines = stated.OrderLines;
            _counters.MarkTrip(stated.CyclesAtTrip); // the schedule's mark is the scenario's own count of buff cycles: a rebuilt scenario counts from its own start, as its own counters did
        }
    }

    /// <summary>
    /// The trigger calls a trip on the counters' verdict or the hour's: what it decided is made into the order the trip carries (<see cref="TripDesk.Call(Grounds.HuntingGround, LogisticsVerdict, double)"/>), once, and
    /// said. Allocates: only where a trip is called, never in a check that calls none.
    /// </summary>
    private void CallTrip(IGameSessionView session, LogisticsVerdict verdict) => SayCall((_trips ?? TripDesk.For(session.State)).Call(_ground, verdict, _clock));

    /// <summary>The trigger calls a trip no counters call (the buff bot's, a lapsed line's): the order carries the caller's name with the counts and the purse as they stand.</summary>
    private void CallTrip(IGameSessionView session, string trigger, string reason) => SayCall((_trips ?? TripDesk.For(session.State)).Call(_ground, trigger, reason, _clock));

    private void SayCall(TripOrder order)
    {
        _botHourWent = null; // the next trip's reason is logged afresh
        TripNow = null; // the order carries the trip from here
        _log.Info(LogCategory, $"autopilot fight: trip: the verdict the trip carries: {order.Said}");
    }

    /// <summary>
    /// The trip the trigger found due at its latest check and did not call, with what holds it; null when its latest check found none due, once a trip is called (the order carries it), and when she leaves the fight state. Set where the
    /// trigger checks: the fight's counters (every <see cref="CounterCheckSeconds"/>) and the way out from home. A check that could not count the pack leaves it as it was.
    /// </summary>
    internal TripCall? TripNow { get; private set; }

    /// <summary>Her ground's town stock as a way out's stops plan it now (<see cref="TownStock.Outlook"/>): a verdict a line, in the profile's order; empty with no session or no such stock.</summary>
    internal IReadOnlyList<TownStockVerdict> TownStockNow => _session is { } session ? TownStock.Outlook(_ground, session.State, _context.Facts, _context.Spells) : [];

    /// <summary>The seconds of the minimum fight stint left now (<see cref="TripStint.Left"/>), or null when it holds no trip (over, or off).</summary>
    internal double? StintLeftSeconds => _stint.Holds(_clock) ? _stint.Left(_clock) : null;

    /// <summary>The seconds of the sale's floor left now (<see cref="TripStint.SaleLeft"/>), or null when it holds no sale's trip (over, or off).</summary>
    internal double? SaleFloorLeftSeconds => _stint.HoldsSale(_clock) ? _stint.SaleLeft(_clock) : null;

    /// <summary>The kills the fight must still make before the trip loop guard lets a trip be asked (<see cref="TripLoopGuard.Holding"/>), or null while it holds none.</summary>
    internal long? TripLoopKillsLeft
    {
        get
        {
            var kills = TripLoopKills(_state == AutopilotState.Fight && StoppableFight() is { } fight ? fight.Kills : 0); // the trigger's own count
            return _tripLoop.Holding(kills) ? _tripLoop.State.HoldUntilKills - kills : null;
        }
    }

    /// <summary>
    /// The one kill count the trip loop guard is fed, at every hold set and every read: the run's kills (the cycles ended, the open cycle's tally) and <paramref name="fightKills"/> of the running fight. The open cycle's tally
    /// alone starts afresh at <c>EndCycle</c>, which a hold set before it and read after it would straddle.
    /// </summary>
    /// <param name="fightKills">The running fight's kills, not yet in the tally.</param>
    private long TripLoopKills(int fightKills = 0) => (long)_total.Kills + _tally.Kills + fightKills;

    /// <summary>The seconds of fighting left before the hour's clocked trip is due (<see cref="CycleLoad.HourLeft"/>), 0 once due; null unless that trip is asked (<c>--autopilot-hour-trip on</c>), when it cannot come this cycle, or with no session.</summary>
    internal double? HourTripInSeconds => _options.HourTrip ? HourLoad?.HourLeft(_clock) : null;

    /// <summary>The buff cycles counted since the last trip ended: the schedule's count, against <see cref="LogisticsCounters.TripEveryBuffCycles"/> (0 there: no schedule).</summary>
    internal int CyclesSinceTrip => BuffCycles - _counters.CyclesAtTrip;

    /// <summary>
    /// The seconds until her next buff line comes under the re-buff margin the fight's upkeep reads (<see cref="BuffOptions.RebuffMarginSeconds"/>, <see cref="BuffCycle.NextRebuffIn"/>), 0 when one is under it; null with no buff
    /// cycle yet, while the armour memory is not seeded (no line is counted due then), or when no line is kept up.
    /// </summary>
    internal double? NextRebuffInSeconds
    {
        get
        {
            if (_buffCycle is not { SeedPending: false } cycle)
            {
                return null;
            }

            var options = _buffOptions ?? _options.Buff ?? new BuffOptions();
            return cycle.NextRebuffIn(_clock, options.RebuffMarginSeconds);
        }
    }

    /// <summary>True while the buffs that are due wait for the hostiles, for a role that puts its weapon away to cast them.</summary>
    internal bool RebuffWaits => _upkeepDeferLogged && _session is { State.Policy.Role.CastsInTheField: false };

    /// <summary>The sale's verdict the sale's floor held at the latest <see cref="CountersVerdict"/>, or null.</summary>
    private LogisticsVerdict? _saleFloorHeld;

    /// <summary>The trigger's check is done and called no trip: records <paramref name="held"/> under <paramref name="hold"/>, else the sale the floor held, else that none is due.</summary>
    private void TripChecked(LogisticsVerdict? held, TripHold hold)
    {
        if (held is { } verdict)
        {
            NoteTripNow(verdict, hold);
        }
        else if (_saleFloorHeld is { } sale)
        {
            NoteTripNow(sale, TripHold.SaleFloor);
        }
        else
        {
            TripNow = null;
        }
    }

    private void NoteTripNow(LogisticsVerdict verdict, TripHold hold) =>
        TripNow = TripNow is { } now && now.Hold == hold && SameTrigger(now.Verdict, verdict) ? now with { Verdict = verdict, At = _clock } : new TripCall(verdict, hold, _clock, _clock);

    /// <summary>True when two verdicts name the same trigger: the cause and its line, scroll or focus. Allocation-free (no words are made).</summary>
    private static bool SameTrigger(in LogisticsVerdict a, in LogisticsVerdict b) =>
        a.Cause == b.Cause && (a.Line?.Wcid ?? 0) == (b.Line?.Wcid ?? 0) && (a.Learn?.Spell?.SpellId ?? 0) == (b.Learn?.Spell?.SpellId ?? 0) && (a.Focus?.Focus.Wcid ?? 0) == (b.Focus?.Focus.Wcid ?? 0);

    /// <summary>
    /// The reading twin of the session's counters over the job's ground (<see cref="TripDesk.Reading"/>): a check through it moves nothing the trigger reads. Before the first step, the counters the job states (nothing
    /// decides yet).
    /// </summary>
    internal LogisticsCounters TripReader => _trips?.Reading(_ground) ?? _counters;

    /// <summary>M6 sprint (<c>m6-trip-before-way-out</c>): the clock when the last logistics trip ended, or negative infinity before one.</summary>
    private double _tripEndedAt = double.NegativeInfinity;

    /// <summary>M6 sprint (<c>m6-trip-before-way-out</c>): the clock when the last fight began, or negative infinity before one.</summary>
    private double _fightBeganAt = double.NegativeInfinity;

    /// <summary>
    /// The clock when the start-up audit found a stock line short that the purse could not pay (<see cref="KitReading.HeldForCoin"/>), or negative infinity. Until a trip ends after it, the way out asks the
    /// counters again: a sale at home since may have made the coin.
    /// </summary>
    private double _heldForCoinAt = double.NegativeInfinity;

    /// <summary>The trigger's read of the deciding counters: the check, and the check again without the sale's triggers while the sale's floor holds them (M6 safe load). The fight's trigger and the way out read it.</summary>
    private LogisticsVerdict CountersVerdict(IGameSessionView session)
    {
        StateBurnPlan(session.State);
        var verdict = _counters.Check(session.State, BuffCycles, cycleClock: CycleFullClock);
        _saleFloorHeld = null;
        if (SaleFloorHolds(verdict))
        {
            _saleFloorHeld = verdict;
            verdict = _counters.Check(session.State, BuffCycles, skipSale: true, cycleClock: CycleFullClock); // M6 safe load: the other reasons are not held to the sale's floor
        }

        return verdict;
    }

    /// <summary>The clock the counters read the cycle's full-pack trip at; null when the hour's clocked trip is asked instead (<c>--autopilot-hour-trip on</c>).</summary>
    private double? CycleFullClock => _options.HourTrip ? null : _clock;

    private int _burnPlanKey;
    private ulong _skipShortNoted;

    /// <summary>
    /// The buff plan's burns of the full formula (docs/session.md section 194.1), stated to the counters whenever what it reads changed: her book, her level, her magic skills, the foci and packs at her side. A session that has
    /// made no visit yet reads which components only skippable buffs burn from here; the visit states the plan again with her measured use.
    /// </summary>
    private void StateBurnPlan(GameState state)
    {
        NoteUncountedRemedies(state);
        var q = state.Self.Qualities;
        var book = state.Self.Spellbook;
        var skills = 0;
        foreach (var id in (ReadOnlySpan<uint>)[MageTemplate.CreatureEnchantment, MageTemplate.ItemEnchantment, MageTemplate.LifeMagic, MageTemplate.WarMagic])
        {
            skills = HashCode.Combine(skills, q.TryGetSkill(id, out var skill) ? skill.GetHashCode() : 0);
        }

        var key = HashCode.Combine(book.IsKnown, book.Count, q.IsKnown, q.Level, state.Self.Inventory.SidePacks.Count, skills);
        if (key == _burnPlanKey)
        {
            return;
        }

        _burnPlanKey = key;
        var plan = BurnPlan.Of(state, _context.Spells, FormulaAccountName, _context.Facts.Buff.RebuffMarginSeconds);
        if (_counters.Needs.StatePlan(plan))
        {
            _log.Info(LogCategory, plan.Components.Count == 0
                ? "autopilot supplies: burn plan: no buff of hers casts the full formula now (every school she buffs with holds its focus, or none reaches the bar) (m6-burn-keep)"
                : "autopilot supplies: burn plan: " + string.Join("; ", plan.Components.Values.Select(c => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{c.Name} ({c.Wcid}) floor {c.Floor}{(c.SkipOnly ? ", only buffs she may skip" : string.Empty)}: {c.FloorWords}"))) + " (m6-burn-keep)");
        }

        if (plan.Unknown is { } unknown)
        {
            _log.Warn(LogCategory, "autopilot supplies: burn plan: " + unknown);
        }
    }

    private bool _uncountedRemediesSaid;

    /// <summary>Says once that the counters hold no line for what a role that casts nothing in the field heals and drinks with (<see cref="Vitals.Remedies"/>): it uses what it holds.</summary>
    private void NoteUncountedRemedies(GameState state)
    {
        if (_uncountedRemediesSaid || state.Policy.Role is not { CastsInTheField: false } role)
        {
            return;
        }

        _uncountedRemediesSaid = true;
        _log.Warn(LogCategory, $"autopilot supplies: TODO(fighter-supplies): {role.Title}'s healing kits, health drinks and stamina drinks have no line in the counters: none is bought and none low calls a trip; what to buy and how many is not built");
    }

    /// <summary>
    /// Says, once each time the set changes, the components only skippable buffs burn that the counters found under their lines: no trip is called for them (the counters pass them over), and each buff that burns them waits for the
    /// next trip home (docs/session.md section 194.1, <c>m6-burn-skip</c>). Logged, and told on the screen in a player's words.
    /// </summary>
    private void NoteSkipShort()
    {
        var mask = _counters.SkipShortMask;
        if (mask == _skipShortNoted)
        {
            return;
        }

        var fresh = mask & ~_skipShortNoted;
        _skipShortNoted = mask;
        if (fresh == 0)
        {
            return;
        }

        foreach (var (line, held, under, buffs, ownBuffs) in _counters.SkipShort())
        {
            _log.Info(LogCategory, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"autopilot fight: {line.Name}: {held} held, under its trip line {under}: only buffs she may skip burn it ({string.Join(", ", buffs)}): no trip of its own; {(buffs.Count == 1 ? "that buff waits" : "those buffs wait")} for the next trip, which buys it to its keep {line.Keep} (m6-burn-skip)"));
            _story.Add(_clock, ownBuffs ? AutopilotPlain.OwnBuffsShort(line.Name, held) : AutopilotPlain.SkipsUntilTrip(line.Name, buffs));
        }
    }

    /// <summary>
    /// What holds a trip the counters call on <paramref name="verdict"/>, in the trigger's order, or <see cref="TripHold.None"/>: the trip loop's hold, the minimum stint (a line under its stop line is held by the loop's hold only), the buff bot's hour, and in the fight the lull (a trip never
    /// leaves a fight with attackers on her). Each names itself once, as before. The fight's trigger and the way out ask it, so the two never differ.
    /// </summary>
    /// <remarks>A gate's payable scroll (<see cref="GateScrollRule.Unholds"/>) is held by neither the minimum stint nor the bot's hour.</remarks>
    private TripHold TripHeldBy(IGameSessionView session, LogisticsVerdict verdict, int kills, bool inFight) =>
        verdict.IsUnderStop ? (_tripLoop.Holding(TripLoopKills(kills)) && !RecallShortOfTapers(session, out _) ? TripHold.Loop // a trip given up or idle twice is not called again at once, unless she cannot cast her way home
            : inFight && !LeavesOutOfSupply(session, verdict.Reason) ? TripHold.Lull : TripHold.None) // out of a needed component: nothing else holds her
        : _tripLoop.Holding(TripLoopKills(kills)) ? TripHold.Loop
        : GateScrollGoes(session, verdict, inFight) ? (inFight && TripWaitsForLull(verdict.Reason) ? TripHold.Lull : TripHold.None)
        : StintHolds(verdict) ? TripHold.Stint
        // A queued errand shares the bot's wait for a lull. It cannot force the same recall early through trip_wait_seconds.
        : inFight && _botTripWanted && BuffBotApplies() && TripHourRule.Serves(verdict.Cause) ? TripHold.Lull
        : BotHourHolds(session, verdict) ? TripHold.BotHour
        : inFight && TripWaitsForLull(verdict.Reason) ? TripHold.Lull
        : TripHold.None;

    /// <summary>The trigger the gate's rule last let go, so its line and its sentence are said once a trigger.</summary>
    private string? _gateScrollWent;

    /// <summary>The gate and the level the way out last made a trip for (<see cref="GateScrollRule.AtWayOut"/>: once a gate a level).</summary>
    private (string Gate, int Level)? _gateWayOutAsked;

    /// <summary>The rung whose gate wants a scroll the trip would buy now (<see cref="GateScrollRule.GateOf"/>), or null.</summary>
    private string? GateScrollDue(IGameSessionView session, LogisticsVerdict verdict)
    {
        var due = verdict.IsTrip && verdict.Cause != LogisticsCause.Learn ? _counters.LearnDue(session.State) : null;
        var gate = GateScrollRule.GateOf(verdict, due);
        var need = verdict.Cause == LogisticsCause.Learn ? verdict.Learn : due;
        if (gate is not null && need is not null && _gateMissedLogged != (gate, need.Spell?.SpellId ?? 0))
        {
            _gateMissedLogged = (gate, need.Spell?.SpellId ?? 0);
            _log.Warn(LogCategory, $"autopilot: TODO(gate-scroll-missed): the {gate} gate wants {need.Spell?.Name ?? need.Line.Name} (target level {need.Target}) and she does not know it: {need.Why}. The town visit buys every gate scroll she lacks, readable or not, so a trip called for it means the last visit did not (its buys were planned before the level, the skills or the purse reached it); the gate-scroll trip runs as before and the visit it makes buys it");
        }

        return gate;
    }

    private (string Gate, uint Spell)? _gateMissedLogged;

    /// <summary>True when the gate's rule lets a held trip go now (<see cref="GateScrollRule.Unholds"/>); said once a trigger, with a sentence for the player when the trip leaves the field.</summary>
    private bool GateScrollGoes(IGameSessionView session, LogisticsVerdict verdict, bool inFight)
    {
        var gate = GateScrollDue(session, verdict);
        if (!GateScrollRule.Unholds(_options.GateScrollsFirst, gate, out var why))
        {
            return false;
        }

        if (_gateScrollWent != verdict.Trigger)
        {
            _gateScrollWent = verdict.Trigger;
            _log.Info(LogCategory, $"autopilot {(inFight ? "fight" : "way out")}: the trip goes before its holds: {verdict.Reason}; {why}");
            if (inFight)
            {
                _story.Add(_clock, AutopilotPlain.GateSpellsNow(GatePlace(gate!)));
            }
        }

        return true;
    }

    /// <summary>The name of the ground behind a rung's gate, for the player's sentence: the rung's own name (the ladder file's), else a plain stand-in.</summary>
    private string GatePlace(string gate) =>
        (_ladder ??= _options.RoleLadder).Rungs.FirstOrDefault(r => string.Equals(r.Key, gate, StringComparison.Ordinal))?.Name ?? "the next hunting ground";

    /// <summary>
    /// M6 sprint (<c>m6-trip-before-way-out</c>, docs/session.md section 149): the way out from home asks the trigger's counters once a stay at home, when <see cref="GateScrollRule.AtWayOut"/> says so: a fight
    /// began since the last trip ended, or the start-up audit held a line for the purse and no trip has ended since (the trip just made had its chance, and its check after names what it left). A trip they call now, and no hold of the trigger's holds (<see cref="TripHeldBy"/>, the lull aside: none stands at home), is made from
    /// here, so the arrival in the ground calls none. A line under its stop line that a home vendor sells is restocked, as in the fight. Run 9 (2026-11-21 UTC): the start audit's taper trip was deferred at 04:52:23 ("a
    /// hostile is on it"), the fight never had its lull, she was recalled home at 04:56:45, the way out at 04:58:35 asked nothing, and 65 ms after her arrival in the ground the counters called the trip (Prismatic Taper 43
    /// under 300) at 05:01:23: 217 s. Null when no trip is made here.
    /// </summary>
    private ScenarioStatus? TripBeforeWayOut(string why)
    {
        var fightSince = _fightBeganAt > _tripEndedAt;
        var heldForCoin = _heldForCoinAt > _tripEndedAt;
        if (_session is not { } session || !(fightSince || heldForCoin || _options.GateScrollsFirst))
        {
            return null;
        }

        var verdict = CountersVerdict(session);
        var level = session.State.Self.Qualities.Level;
        var gate = GateScrollDue(session, verdict);
        if (!GateScrollRule.AtWayOut(_options.GateScrollsFirst, gate, fightSince, heldForCoin, gate is not null && _gateWayOutAsked == (gate, level), out var gateWhy))
        {
            if (gate is not null)
            {
                _log.Info(LogCategory, $"autopilot way out: check before: the counters say {verdict.Kind}: {verdict.Reason}: no trip from here: {gateWhy}");
            }

            return null;
        }

        var forGate = !fightSince && !heldForCoin;
        if (forGate)
        {
            _log.Info(LogCategory, $"autopilot way out: check before: {gateWhy}");
        }

        var restockable = (verdict.IsStop || verdict.IsUnderStop) && !verdict.Carried && _counters.FirstCarriedShort() < 0;
        if (verdict.Kind == LogisticsKind.Unread || !(verdict.IsTrip || restockable))
        {
            if (verdict.Kind != LogisticsKind.Unread)
            {
                TripChecked(null, TripHold.None);
            }

            _log.Info(LogCategory, $"autopilot way out: check before: the counters say {verdict.Kind}: {verdict.Reason}: no trip is owed before the way out (m6-trip-before-way-out)");
            return null;
        }

        if (RestockInPlace(session, verdict))
        {
            TripNow = null; // no trip: the line is restocked in place, or the run stops by name
            return _stopAsked is { } asked && asked.StartsWith(AutopilotRestockRule.StopPrefix, StringComparison.Ordinal)
                ? Stop(asked, ok: true, $"{why}: restock = stop in her settings file: {verdict.Reason}")
                : null; // a grant in place: the way out goes on while it runs
        }

        if (!restockable && TripHeldBy(session, verdict, 0, inFight: false) is var held && held != TripHold.None)
        {
            TripChecked(verdict, held);
            _log.Info(LogCategory, $"autopilot way out: check before: the counters call a trip ({verdict.Reason}) and {held.Words()} holds it, as it would in the fight: the way out goes on (m6-trip-before-way-out)");
            return null;
        }

        _log.Info(LogCategory, $"autopilot way out: check before: the counters call a trip: {verdict.Reason} (trigger={verdict.Trigger}); {(forGate ? "a gate's scroll is due" : fightSince ? "a fight began since the last trip ended" : "the start-up audit held a line for the purse")} and she stands at home: the trip is made from here, before the way out, so her arrival calls none (m6-trip-before-way-out)");
        if (gate is not null)
        {
            _gateWayOutAsked = (gate, level);
            _story.Add(_clock, AutopilotPlain.GateSpellsBeforeLeaving(GatePlace(gate)));
        }

        _tripCadence = false;
        CallTrip(session, verdict); // M6 16 E5d: the verdict the trip carries
        return BeginRun(AutopilotState.Trip, TripSpec(forced: false), $"{why}: the counters' trip before the way out ({verdict.Reason})");
    }
}

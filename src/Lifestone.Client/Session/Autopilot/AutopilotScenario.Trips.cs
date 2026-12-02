using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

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
        _log.Info(LogCategory, $"autopilot fight: trip: the verdict the trip carries: {order.Said}");
    }

    /// <summary>
    /// The reading twin of the session's counters over the job's ground (<see cref="TripDesk.Reading"/>): a check through it moves nothing the trigger reads. Before the first step, the counters the job states (nothing
    /// decides yet).
    /// </summary>
    internal LogisticsCounters TripReader => _trips?.Reading(_ground) ?? _counters;

    /// <summary>M6 sprint (<c>m6-trip-before-way-out</c>): the clock when the last logistics trip ended, or negative infinity before one.</summary>
    private double _tripEndedAt = double.NegativeInfinity;

    /// <summary>M6 sprint (<c>m6-trip-before-way-out</c>): the clock when the last fight began, or negative infinity before one.</summary>
    private double _fightBeganAt = double.NegativeInfinity;

    /// <summary>The trigger's read of the deciding counters: the check, and the check again without the sale's triggers while the sale's floor holds them (M6 safe load). The fight's trigger and the way out read it.</summary>
    private LogisticsVerdict CountersVerdict(IGameSessionView session)
    {
        _counters.KeptPotionAside = _keptPotionAsideCycle == _cycle; // the way out's potion, set aside for this cycle after a trip that did not bring it
        StateBurnPlan(session.State);
        var verdict = _counters.Check(session.State, BuffCycles);
        if (SaleFloorHolds(verdict))
        {
            verdict = _counters.Check(session.State, BuffCycles, skipSale: true); // M6 safe load: the other reasons are not held to the sale's floor
        }

        return verdict;
    }

    private int _burnPlanKey;
    private ulong _skipShortNoted;

    /// <summary>
    /// The buff plan's burns of the full formula (docs/session.md section 194.1), stated to the counters whenever what it reads changed: her book, her level, her magic skills, the foci and packs at her side. A session that has
    /// made no visit yet reads which components only skippable buffs burn from here; the visit states the plan again with her measured use.
    /// </summary>
    private void StateBurnPlan(GameState state)
    {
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
        var plan = BurnPlan.Of(state, _context.Spells, FormulaAccountName);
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

        foreach (var (line, held, buffs) in _counters.SkipShort())
        {
            _log.Info(LogCategory, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"autopilot fight: {line.Name}: {held} held, under its trip line {Math.Max(line.TripUnder, line.StopUnder)}: only buffs she may skip burn it ({string.Join(", ", buffs)}): no trip of its own; {(buffs.Count == 1 ? "that buff waits" : "those buffs wait")} for the next trip, which buys it to its keep {line.Keep} (m6-burn-skip)"));
            _story.Add(_clock, AutopilotPlain.SkipsUntilTrip(line.Name, buffs));
        }
    }

    /// <summary>
    /// What holds a trip the counters call on <paramref name="verdict"/>, in the trigger's order, or null when none does: the trip loop's hold, the minimum stint, the buff bot's hour, and in the fight the lull (a trip never
    /// leaves a fight with attackers on her). Each names itself once, as before. The fight's trigger and the way out ask it, so the two never differ.
    /// </summary>
    private string? TripHeldBy(IGameSessionView session, LogisticsVerdict verdict, int kills, bool inFight) =>
        _tripLoop.Holding(_tally.Kills + kills) ? "the trip loop's hold"
        : StintHolds(verdict) ? "the minimum stint"
        : BotHourHolds(session, verdict) ? "the buff bot's hour"
        : inFight && TripWaitsForLull(verdict.Reason) ? "the lull"
        : null;

    /// <summary>
    /// M6 sprint (<c>m6-trip-before-way-out</c>, docs/session.md section 149): the way out from home asks the trigger's counters once a stay at home, when a fight began since the last trip ended (the trip just made had its
    /// chance, and its check after names what it left; the run's start is the audit's). A trip they call now, and no hold of the trigger's holds (<see cref="TripHeldBy"/>, the lull aside: none stands at home), is made from
    /// here, so the arrival in the ground calls none. A line under its stop line that a home vendor sells is restocked, as in the fight. Run 9 (2026-11-21 UTC): the start audit's taper trip was deferred at 04:52:23 ("a
    /// hostile is on it"), the fight never had its lull, she was recalled home at 04:56:45, the way out at 04:58:35 asked nothing, and 65 ms after her arrival in the ground the counters called the trip (Prismatic Taper 43
    /// under 300) at 05:01:23: 217 s. Null when no trip is made here.
    /// </summary>
    private ScenarioStatus? TripBeforeWayOut(string why)
    {
        if (_session is not { } session || !(_fightBeganAt > _tripEndedAt))
        {
            return null;
        }

        var verdict = CountersVerdict(session);
        var restockable = (verdict.IsStop || verdict.IsUnderStop) && !verdict.Carried && _counters.FirstCarriedShort() < 0;
        if (verdict.Kind == LogisticsKind.Unread || !(verdict.IsTrip || restockable))
        {
            _log.Info(LogCategory, $"autopilot way out: check before: the counters say {verdict.Kind}: {verdict.Reason}: no trip is owed before the way out (m6-trip-before-way-out)");
            return null;
        }

        if (RestockInPlace(session, verdict))
        {
            return _stopAsked is { } asked && asked.StartsWith(AutopilotRestockRule.StopPrefix, StringComparison.Ordinal)
                ? Stop(asked, ok: true, $"{why}: restock = stop in her settings file: {verdict.Reason}")
                : null; // a grant in place: the way out goes on while it runs
        }

        if (!restockable && TripHeldBy(session, verdict, 0, inFight: false) is { } held)
        {
            _log.Info(LogCategory, $"autopilot way out: check before: the counters call a trip ({verdict.Reason}) and {held} holds it, as it would in the fight: the way out goes on (m6-trip-before-way-out)");
            return null;
        }

        _log.Info(LogCategory, $"autopilot way out: check before: the counters call a trip: {verdict.Reason} (trigger={verdict.Trigger}); a fight began since the last trip ended and she stands at home: the trip is made from here, before the way out, so her arrival calls none (m6-trip-before-way-out)");
        _tripCadence = false;
        CallTrip(session, verdict); // M6 16 E5d: the verdict the trip carries
        return BeginRun(AutopilotState.Trip, TripSpec(forced: false), $"{why}: the counters' trip before the way out ({verdict.Reason})");
    }
}

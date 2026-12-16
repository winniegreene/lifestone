using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 sprint (<c>m6-walk-after-action</c>; docs/session.md section 127). Runs 6, 9, 10 and 11 (<c>cache/m6/sprint/run{6,9,10,11}/</c>): of the walks begun under 0.5 s after a scroll read's learn line, 226 of
/// 276 met an early stuck rung; of those begun more than 1 s after any action, 0 of 173. Run 6 at 21:54:19 UTC: the read's learn came at 19.337, the walk began at 19.347, the Use's UseDone came at 20.054 and the
/// stance's answer at 20.121, and the turn key pressed at 19.381 was held to the no-progress rung at 25.372 without moving her. The read counted itself done when the book held the spell, but ACE learns inside the
/// read's chain, before the Ready motion and before <c>IsBusy</c> clears, and its UseDone comes at the chain's end (<c>Scroll.ActOnUse</c>, Scroll.cs 64-124; <c>Player.TryUseItem</c>, Player_Use.cs 223-241 @95ef426d).
/// The keys a walk presses inside ACE's action do not move her.
/// <para><b>The rule.</b> No walk of the fight starts while ACE still holds her in an action, by the Action API's own busy rule for her actions (<see cref="IActionApi.ActionBusyReason"/>: <see cref="IActionApi.BusyReason"/>'s lane reasons, the one owner of "would ACE answer too busy now", without the teleport's wait):
/// a Use, a cast or a combat-mode change sent and unanswered; a lane held after its answer: a pick-up's chain until the return stance's own F74C and the motion length after it, a cast until its UseDone, a heal or
/// potion until its Ready. Check before: the gate (the ask is kept and named, and the walk phase holds with no leg); act: the asked leg begins, in the frame ACE's end is in, with the ask's own arguments; check after:
/// the first walk frame of every leg reads the busy rule again, and a leg begun under an action is a named WARN (<see cref="WalksUnderAction"/>). The wait and its end are logged with its seconds.</para>
/// <para>The asks gated: the tour's legs (<see cref="StartWalk"/>: the leg after a read, a loot, misses in a row, a wall hit, self-defence's fall back), the pull's walk to its stand, the walk back to a corpse lost
/// from view, self-defence's step and its walk to a spot with a line. Not gated (the check after names them if they ever start under an action): the walk out of a stuck spot, the clear-spot step and the wall stay's step.
/// The loot step's own walks (a corpse past a no-go cell, a spot with a line, a carrier's corpse) are gated: <see cref="BeginLootWalk"/> asks as <see cref="LegAsk.LootWalk"/>.</para>
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>A walk start the fight holds back until ACE's end of her action.</summary>
    private enum LegAsk : byte
    {
        /// <summary>None asked.</summary>
        None,

        /// <summary>The tour's next leg (<see cref="StartWalk"/>).</summary>
        Tour,

        /// <summary>The trophy pull's walk to its stand.</summary>
        Pull,

        /// <summary>The walk back to a corpse lost from view.</summary>
        WalkBack,

        /// <summary>Self-defence's step to a spot with a line or out of reach.</summary>
        DefenceStep,

        /// <summary>Self-defence's walk to the spot with a line to an attacker.</summary>
        DefenceWalk,

        /// <summary>The loot step's own walk to a corpse or to a spot with a line to it (<see cref="BeginLootWalk"/>).</summary>
        LootWalk,
    }

    private LegAsk _legAsk;
    private string _legAskWhy = string.Empty;
    private uint _legAskGuid;
    private string _legAskBusy = string.Empty;
    private double _legAskAt = double.NaN;
    private bool _legGateOpen;
    private int _walksChecked;

    /// <summary>The walk starts held back until ACE's end of her action (<c>m6-walk-after-action</c>; report-only count).</summary>
    public int WalksAfterAction { get; private set; }

    /// <summary>The seconds those walk starts waited, all together.</summary>
    public double WalkActionWaitSeconds { get; private set; }

    /// <summary>The check after: legs whose first walk frame found ACE still holding her in an action (a WARN each).</summary>
    public int WalksUnderAction { get; private set; }

    /// <summary>
    /// The check before a walk start: true when ACE still holds her in an action (<see cref="IActionApi.ActionBusyReason"/>). The ask is kept (<paramref name="ask"/> with <paramref name="why"/> and <paramref name="guid"/>), the
    /// wait is logged, and the walk phase holds with no leg until <see cref="LegAskStep"/> begins it. False when nothing holds her (the walk starts now), and while an asked leg is being begun.
    /// </summary>
    /// <remarks><paramref name="what"/> is a constant and <paramref name="detail"/> a string the caller already holds: the check allocates nothing when nothing holds her (a hold's recheck asks every few frames).</remarks>
    private bool WalkWaitsForAction(IGameSessionView session, double clock, LegAsk ask, string what, string detail = "", string why = "", uint guid = 0)
    {
        if (_legGateOpen || session.Actions.ActionBusyReason is not { } busy)
        {
            return false;
        }

        (_legAsk, _legAskWhy, _legAskGuid, _legAskBusy, _legAskAt) = (ask, why, guid, busy, clock);
        WalksAfterAction++;
        _log.Info(LogCategory, $"walk: check before: ACE still holds her in an action ({busy}; {session.Actions.PendingText}): the {what}{(detail.Length > 0 ? " (" + detail + ")" : string.Empty)} waits for the server's end of it before a key goes down (m6-walk-after-action)");
        _phase = Phase.Walk;
        return true;
    }

    /// <summary>The walk phase while a leg is asked: Running while ACE still holds her; then the asked leg begins (the act), logged with the seconds waited.</summary>
    private ScenarioStatus LegAskStep(IGameSessionView session, double clock)
    {
        if (session.Actions.ActionBusyReason is not null)
        {
            return ScenarioStatus.Running; // bounded by the Action API's own answer timeouts and hold bounds
        }

        var waited = clock - _legAskAt;
        WalkActionWaitSeconds += waited;
        var ask = _legAsk;
        _legAsk = LegAsk.None;
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"walk: the server's end came {waited:0.00} s after the ask (it held: {_legAskBusy}); act: the {ask} leg begins now (m6-walk-after-action)"));
        _phase = Phase.Choose; // an asked begin that starts no leg hands the frame back to the pick; one that does sets the walk phase itself
        _legGateOpen = true;
        try
        {
            switch (ask)
            {
                case LegAsk.Tour:
                    return StartWalk(session, clock, _legAskWhy);
                case LegAsk.Pull:
                    return session.State.Self.Position is { } here && _pullStand is { } stand && _pullStage == PullStage.Walk ? PullWalk(session, clock, in here, stand) ?? ScenarioStatus.Running : ScenarioStatus.Running;
                case LegAsk.WalkBack:
                    StartWalkBack(session, clock);
                    return ScenarioStatus.Running;
                case LegAsk.DefenceStep:
                    return StartDefenceStep(session, clock, _legAskGuid);
                case LegAsk.DefenceWalk:
                    return StartDefenceWalk(session, clock, _legAskGuid);
                case LegAsk.LootWalk:
                    if (!BeginLootWalk(session, clock, _legAskGuid, in _lootAskSpot, _lootAskNote, _lootAskWhy, out var lootWhy))
                    {
                        _log.Warn(LogCategory, $"walk: the loot walk to the corpse 0x{_legAskGuid:X8} could not be planned at ACE's end of her action ({lootWhy}); the loot step looks at it again from here");
                    }

                    return ScenarioStatus.Running;
                default:
                    return ScenarioStatus.Running;
            }
        }
        finally
        {
            _legGateOpen = false;
        }
    }

    /// <summary>A rule of the walk phase (an attacker with a line, the emergency, a buff under its floor, a target in sight) took the frame while a leg was asked: the ask ends with it, named.</summary>
    private void LegAskDropped(double clock)
    {
        if (_legAsk == LegAsk.None)
        {
            return;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"walk: the asked {_legAsk} leg is not begun: a rule of the walk phase took the frame {clock - _legAskAt:0.00} s into the wait for ACE's end ({_legAskBusy}) (m6-walk-after-action)"));
        _legAsk = LegAsk.None;
    }

    /// <summary>The check after a leg's start: its first walk frame reads the busy rule again; a leg under an action is a WARN, counted. Allocates only for that line.</summary>
    private void WalkCheckAfter(IGameSessionView session, double clock)
    {
        if (_walks == _walksChecked)
        {
            return;
        }

        _walksChecked = _walks;
        if (session.Actions.ActionBusyReason is { } busy)
        {
            WalksUnderAction++;
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"walk: check after: leg {_walks} began while ACE holds her in an action ({busy}; {session.Actions.PendingText}): its keys may not move her until they are pressed again (walks under an action {WalksUnderAction}; m6-walk-after-action)"));
        }
    }
}

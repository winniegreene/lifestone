using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The fight's mana under fire (docs/session.md section 112.1): who decides when the emergency's heal is short of mana, and what she does when nothing can pay. The emergency hands its mana need to the mana
/// order (a held potion, the press, Revitalize Self) only when the order can act; the mana order hands back to the emergency only when the emergency can act. With an attacker on her neither rests nor waits in silence: the bolt
/// drops to the highest level her mana pays, or one line names that nothing is castable.
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>The seconds a verdict that nothing was paid for stands at the same mana and stamina or less (Lifestone's own): the decision is asked again after it, so a new creature in reach or a drink found is seen.</summary>
    private const double PaidNothingSeconds = 1;

    private double _emergencyIdleAt = double.NegativeInfinity;
    private uint _emergencyIdleMana;
    private string? _emergencyIdleNoted;
    private double _orderIdleAt = double.NegativeInfinity;
    private uint _orderIdleMana;
    private uint _orderIdleStamina;
    private string? _orderIdleNoted;
    private uint _payForNeed; // the mana the emergency's heal waits for; 0: the bolt's need
    private string _payForName = string.Empty;
    private uint _underFireFrom; // the bolt the mana under fire dropped from (0: none)
    private uint _underFireTo;
    private string? _nothingCastableNoted;

    /// <summary>The emergency's passes that paid for nothing (a test reads it).</summary>
    internal int EmergencyIdlePasses { get; private set; }

    /// <summary>The mana order's decisions that found nothing to pay with while an attacker was on her (a test reads it).</summary>
    internal int OrderIdlePasses { get; private set; }

    /// <summary>
    /// The emergency paid for nothing at <paramref name="mana"/>: the verdict stands for <see cref="PaidNothingSeconds"/> (one line for each new reason). When the lack is mana (its heal is offered and costs more than she holds)
    /// and the mana order has not just found nothing to pay with, the heal's need goes to the mana order (the owner, 2026-12-08: the potion and the dance pay for it, not another bolt). True when it went there.
    /// </summary>
    private bool EmergencyIdle(IGameSessionView session, double clock, uint mana, string why)
    {
        EmergencyIdlePasses++;
        (_emergencyIdleAt, _emergencyIdleMana) = (clock, mana);
        var heal = _drain.HasHeal ? _drain.HealCeiling : 0u;
        var manaShort = heal > mana;
        var c = CultureInfo.InvariantCulture;
        if (manaShort && (PotionsInUse(session) || OrderCanPress(session, clock)) && !OrderPaidNothing(session, clock))
        {
            if (_payForNeed != heal)
            {
                _log.Info(LogCategory, string.Create(c, $"emergency: nothing is paid for at mana {mana}: {why}; {_drain.HealName} needs {heal}: the mana order pays for it (a held potion, the press, Revitalize Self), not another bolt (m6-fight-mana-stall)"));
            }

            (_payForNeed, _payForName, _emergencyIdleNoted) = (heal, _drain.HealName, null);
            _manaPhase = ManaPhase.Decide;
            _phase = Phase.Mana;
            return true;
        }

        var line = manaShort ? $"{why}; the mana order has nothing to pay {_drain.HealName}'s {heal} with" : why;
        if (!string.Equals(_emergencyIdleNoted, line, StringComparison.Ordinal))
        {
            _emergencyIdleNoted = line;
            _log.Info(LogCategory, string.Create(c, $"emergency: nothing is paid for at mana {mana}: {line}: the fight goes on with what her mana pays (m6-fight-mana-stall)"));
        }

        return false;
    }

    /// <summary>True when the mana order may hand the decision to the emergency: it is wanted, its drain row is offered, and it has not just paid for nothing at this mana or less.</summary>
    private bool EmergencyActsNow(IGameSessionView session, double clock)
    {
        if (!EmergencyWanted(session, clock, out _, out _) || EmergencyLevelIndex() < 0)
        {
            return false;
        }

        var mana = session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var m, out _) ? m : 0u;
        return clock - _emergencyIdleAt >= PaidNothingSeconds || mana > _emergencyIdleMana || (_payForNeed > 0 && mana >= _payForNeed);
    }

    /// <summary>The need the mana order works to: the emergency's heal while it waits for mana, else the bolt's.</summary>
    private ManaNeed ManaNeedNow(IGameSessionView session, double clock)
    {
        if (_payForNeed > 0 && EmergencyWanted(session, clock, out _, out _))
        {
            return new ManaNeed(_payForNeed, _payForNeed);
        }

        _payForNeed = 0;
        return new ManaNeed(_manaNeeded, _manaFloor);
    }

    /// <summary>True when the mana order may still pay without a potion: a Stamina to Mana level is known and not set aside, and its verdict that it can pay nothing does not stand.</summary>
    private bool OrderCanPress(IGameSessionView session, double clock) => _options.Mana.On && _danceCount > 0 && clock >= _danceAsideUntil && !OrderPaidNothing(session, clock);

    /// <summary>True while the mana order's verdict that it can pay nothing under fire stands: within <see cref="PaidNothingSeconds"/> and at the same mana and stamina or less.</summary>
    private bool OrderPaidNothing(IGameSessionView session, double clock)
    {
        var q = session.State.Self.Qualities;
        var mana = q.TryGetVitalLevels(MageTemplate.MaxMana, out var m, out _) ? m : 0u;
        var stamina = q.TryGetVitalLevels(MageTemplate.MaxStamina, out var s, out _) ? s : 0u;
        return clock - _orderIdleAt < PaidNothingSeconds && mana <= _orderIdleMana && stamina <= _orderIdleStamina;
    }

    /// <summary>
    /// The mana order would rest or wait (<paramref name="decision"/>) while an attacker is on her: she does not rest beside it (ACE's rest needs the non-combat mode) and does not wait in silence. A heal's need that nothing
    /// pays goes back to the fight; for the bolt's own need the bolt drops to the highest known level her mana pays now (back up when the mana pays the old one, <see cref="UnderFireRestore"/>), or one line names that nothing
    /// is castable and the rest is set aside, so the order waits in the magic mode. True when it decided; false leaves the order's step (with no attacker on her, or the rest set aside). Allocation-free except the castable read on a drop.
    /// </summary>
    private bool FightsOnUnderFire(IGameSessionView session, double clock, uint mana, uint stamina, in ManaDecision decision)
    {
        if (decision.Step is not (ManaStep.RestStamina or ManaStep.Wait) || !AttackerOn(session, clock))
        {
            return false;
        }

        OrderIdlePasses++;
        (_orderIdleAt, _orderIdleMana, _orderIdleStamina) = (clock, mana, stamina);
        var c = CultureInfo.InvariantCulture;
        var step = decision.Step == ManaStep.RestStamina ? "a rest for stamina" : "a wait";
        if (_payForNeed > 0)
        {
            var line = string.Create(c, $"mana: an attacker is on her and the mana order pays nothing toward {_payForName}'s {_payForNeed} (mana {mana}, stamina {stamina}; it would take {step}: {decision.Reason}): no rest beside it; the fight goes on with what her mana pays (m6-fight-mana-stall)");
            if (!string.Equals(_orderIdleNoted, line, StringComparison.Ordinal))
            {
                _orderIdleNoted = line;
                _log.Info(LogCategory, line);
            }

            (_payForNeed, _manaPhase, _phase) = (0, ManaPhase.Decide, Phase.Choose);
            return true;
        }

        if (_options.SpellId == 0 && !_options.ArenaHere && UnderFireDrop(session, mana) is { } drop)
        {
            _nothingCastableNoted = null;
            TakeBoltLevel(drop, string.Create(c, $"an attacker is on her and the mana order would take {step} (mana {mana}, stamina {stamina}): the highest bolt she knows that her mana {mana} pays, until it pays the last one again (m6-fight-mana-stall)"));
            _underFireTo = _levelIds[drop];
            (_manaPhase, _phase) = (ManaPhase.Decide, Phase.Choose);
            return true;
        }

        var why = string.Create(c, $"mana: an attacker is on her and nothing is castable: her mana {mana} pays no bolt she knows (the cheapest, {CheapestBoltWords()}), stamina {stamina} pays no press; no rest beside it: she waits in the magic mode and the order decides again when a vital moves (m6-fight-mana-stall)");
        if (!string.Equals(_nothingCastableNoted, why, StringComparison.Ordinal))
        {
            _nothingCastableNoted = why;
            _log.Info(LogCategory, why);
        }

        _restAsideUntil = Math.Max(_restAsideUntil, clock + PaidNothingSeconds); // the order's own wait in the magic mode takes it (ManaDecide's set-aside rest)
        return false;
    }

    /// <summary>The index of the highest known, castable bolt level under the one in hand whose ceiling <paramref name="mana"/> pays, or null.</summary>
    private int? UnderFireDrop(IGameSessionView session, uint mana)
    {
        for (var top = _level - 1; top >= 0;)
        {
            var i = CastableLevelUnder(session.State, top, out _, out _);
            if (i < 0)
            {
                return null;
            }

            if (_spells.TryGetValue(_levelIds[i], out var info) && GearCasts.ManaCeiling(info, 0) <= mana)
            {
                if (_underFireFrom == 0)
                {
                    _underFireFrom = _levelIds[_level];
                }

                return i;
            }

            top = i - 1;
        }

        return null;
    }

    /// <summary>The cheapest bolt of the line in words, for the line that says nothing is castable.</summary>
    private string CheapestBoltWords()
    {
        var best = (Name: "none", Mana: uint.MaxValue);
        for (var i = 0; i <= _level && i < _levelIds.Length; i++)
        {
            if (_spells.TryGetValue(_levelIds[i], out var info) && GearCasts.ManaCeiling(info, 0) < best.Mana)
            {
                best = (info.Name, GearCasts.ManaCeiling(info, 0));
            }
        }

        return best.Mana == uint.MaxValue ? "none known" : string.Create(CultureInfo.InvariantCulture, $"{best.Name}, needs {best.Mana}");
    }

    /// <summary>The bolt dropped under fire goes back up once no attacker is on her or her mana pays the old level's floor again; one line.</summary>
    private void UnderFireRestore(IGameSessionView session, double clock, uint mana)
    {
        if (_underFireFrom == 0)
        {
            return;
        }

        var from = Array.IndexOf(_levelIds, _underFireFrom);
        if (from < 0 || _levelIds[_level] != _underFireTo || !_spells.TryGetValue(_underFireFrom, out var info))
        {
            (_underFireFrom, _underFireTo) = (0, 0); // the level moved for another reason (a fizzle drop, a re-choice): that owner decides
            return;
        }

        var attacker = AttackerOn(session, clock);
        if (attacker && mana < FloorFor(info))
        {
            return;
        }

        (_underFireFrom, _underFireTo) = (0, 0);
        TakeBoltLevel(from, attacker ? string.Create(CultureInfo.InvariantCulture, $"her mana {mana} pays it again") : "no attacker is on her any more");
    }
}

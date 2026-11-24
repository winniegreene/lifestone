using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 sprint (<c>m6-pick-priced</c>, <c>docs/session.md</c> section 163): the way out's gate of the move the picker chose, at that move's own price. <see cref="WayOutHoldsBolt"/> prices the bolt in hand
/// (<c>_manaNeeded</c>) before the picker; the picker may then choose a dearer cast in the bolt's place: F9's war option, Drain Health Other VI or VII as an attack, or the opener's debuff. Runs 8 and 9 began all three of
/// their retreats for mana with such a spend: Flame Streak VI or Drain Health Other VI as an attack, each "up to 60" where the bolt in hand was Flame Bolt VI's 30 (section 152.1's table, from
/// <c>cache/m6/sprint/run8/step3-levelup.log</c> and <c>run9/step3-levelup.log</c>). At its dearest roll each could have left her under the recall's need (126 - 60 = 66 and 118 - 60 = 58 under 74; 131 - 60 = 71 under 76).
/// <para>Check before: the chosen move's ceiling (<see cref="GearCasts.ManaCeiling"/>, ACE's base mana, which Mana Conversion only lowers) asked of <see cref="ManaWayOut.Spend"/> as a cast in the bolt's place, with the same
/// attackers and the same "kills the last attacker" read the bolt's gate made this decision (that exemption is unchanged). Act: a refused move is taken out of the snapshot and the picker decides again, so the best move the
/// way out admits goes; the bolt in hand passed the gate already. Check after: one line names the move that goes and its price against the line.</para>
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>The most decisions again after a refusal or a drain judged under Heal Self: one for the war option and one for each level of the drain as an attack, then the bolt in hand.</summary>
    private const int PickPriceTries = 4;

    private double _pickGateAt = double.NaN;
    private bool _pickGateKill;
    private int _pickPriceRefusals;

    /// <summary>The picks the way out turned back at their own price this fight (a test reads it).</summary>
    internal int PickPriceRefusals => _pickPriceRefusals;

    /// <summary>The bolt's gate's read at <paramref name="clock"/>: the cast is expected to kill the last attacker (<see cref="WayOutHoldsBolt"/>).</summary>
    private void NotePickGate(double clock, bool kill) => (_pickGateAt, _pickGateKill) = (clock, kill);

    /// <summary>
    /// The picker's choice once the way out has priced it: <paramref name="pick"/> when it goes, else the next decision without the refused move, until one goes. A pick the way out admits is then put to
    /// <see cref="DrainAttackBeatsHealSelf"/> (M5 7 F21, D92), as before, so a drain level reached by a decision again is judged as the first was.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="guid">The target.</param>
    /// <param name="pick">The picker's choice.</param>
    private FightPick PricedPick(IGameSessionView session, double clock, uint guid, FightPick pick)
    {
        var refused = false;
        for (var tries = 0; ; tries++)
        {
            if (tries > PickPriceTries)
            {
                // Each pass takes one move out of the snapshot (or ends), so this is never reached; if it is, the bolt in hand goes (its gate passed), never an unpriced move.
                _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"TODO(m6-pick-priced-loop): {PickPriceTries} decisions again and {pick.Spell} is still unpriced or turned back; the bolt in hand goes"));
                return BoltInHand(pick);
            }

            // The way out first: a move it refuses is never cast, whatever it scores; then D92's preference among the moves it admits.
            if (PickCeiling(pick) is { } cost && PickPriceRefused(session, clock, cost, pick.Spell))
            {
                refused = true;
                if (!PickPrice.TakeOut(ref _snap, in pick))
                {
                    _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"TODO(m6-pick-priced-loop): {pick.Spell} was turned back at its price and cannot be taken out of the decision; the bolt in hand goes"));
                    return BoltInHand(pick);
                }

                pick = Picker.Decide(in _snap, clock);
                continue;
            }

            if (pick.Kind == FightMoveKind.DrainHealth && !DrainAttackBeatsHealSelf(session, guid, pick.Level))
            {
                // M5 7 F21 (D92, the owner): a drain is cast only when it would help more than Heal Self; the drain the model scores under it is never cast, so the picker decides again without the drains.
                (_snap.DrainVI, _snap.DrainVII) = (false, false);
                pick = Picker.Decide(in _snap, clock);
                continue;
            }

            break;
        }

        if (refused)
        {
            // Check after: the move that goes, at its price (the bolt in hand's when it is the bolt).
            var price = PickCeiling(pick) ?? _manaNeeded;
            session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _);
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"way out: the pick after its price: {pick.Spell} goes, up to {price} of mana {mana} (m6-pick-priced)"));
        }

        return pick;
    }

    /// <summary>The bolt in hand in <paramref name="pick"/>'s place (its gate passed).</summary>
    private FightPick BoltInHand(in FightPick pick) => pick with { Kind = FightMoveKind.Bolt, Spell = _snap.BoltName ?? "bolt", Level = _snap.BoltLevel, AllIn = pick.BoltAllIn };

    /// <summary>The most <paramref name="pick"/> can cost when it is a move the way out has not priced (F9's war option, a drain as an attack), else null: the bolt in hand was priced by <see cref="WayOutHoldsBolt"/>, the opener's debuff is priced where its level is chosen (<see cref="TryBeginOpener"/>).</summary>
    private uint? PickCeiling(in FightPick pick)
    {
        switch (pick.Kind)
        {
            case FightMoveKind.War when _warPicks is { } picks && WarIndexOf(pick.Spell) is > 0 and var i && i < picks.Options.Count:
                var option = picks.Options[i];
                return _spells.TryGetValue(option.Row.Id, out var war) ? GearCasts.ManaCeiling(war, 0) : option.BaseMana;

            case FightMoveKind.DrainHealth when _spells.TryGetValue(DrainAttackSpellId(pick.Level), out var drain):
                return GearCasts.ManaCeiling(drain, 0);

            default:
                return null;
        }
    }

    /// <summary>The spell of Drain Health Other as an attack at <paramref name="level"/> (6 or 7): VII 2328, VI 1242 (the picker offers the drain as an attack at VI and VII only, <see cref="FightPicker.Decide"/>).</summary>
    private static uint DrainAttackSpellId(int level) => level == 7 ? 2328u : 1242u;

    /// <summary>
    /// True when the way out refuses <paramref name="what"/>, a cast in the bolt's place of up to <paramref name="cost"/> mana (<see cref="WayOutSpendKind.Bolt"/>): it would leave the mana under the line with an attacker on her.
    /// One line a refusal (its numbers); nothing when it goes or no line is armed.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="cost">The most the cast costs.</param>
    /// <param name="what">The cast's name.</param>
    private bool PickPriceRefused(IGameSessionView session, double clock, uint cost, string what)
    {
        if (_wayOut is not { } line || !session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax))
        {
            return false;
        }

        var attackers = AttackerOn(session, clock);
        var kill = _pickGateAt == clock && _pickGateKill; // the bolt's gate's read of this decision; none read: no exemption
        var answer = PickPrice.Answer(mana, cost, in line, attackers, kill);
        if (answer.Yes)
        {
            return false;
        }

        _pickPriceRefusals++;
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"way out: the pick {what} is turned back at its price: mana {mana} of {manaMax}, up to {cost} for it would leave it under the {ManaWayOut.Named(in line)} with an attacker on her; the bolt in hand's {_manaNeeded} passed ({answer.Why}; {_pickPriceRefusals} so far; m6-pick-priced)"));
        return true;
    }
}

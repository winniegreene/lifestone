using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The retreat whose recall cannot be paid now (docs/session.md section 112.1): one owner of "can this leave be made now", so a retreat never ends the fight to stand at a recall station that refuses to start, and the recall station's
/// mana need under attack is a fight-back, not a settle. Every step is one line.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The seconds a drink before the recall station is waited for, its answer and the mana's rise (ACE's drink takes the motion's 2.5 s from the magic stance; Lifestone's own bound over it).</summary>
    public const double RecallDrinkSeconds = 6;

    private string? _retreatUnpaidNoted;
    private HealHandle? _recallDrink;
    private double _recallDrinkAt;
    private uint _recallDrinkMana;
    private bool _recallDrinkFailed;
    private readonly List<uint> _recallDrinkScratch = [];

    /// <summary>
    /// True when the retreat may end the fight now: her book does not hold Lifestone Recall (the way home is then a walk, <see cref="AutopilotTravelRule.Home"/>), or her mana pays what the recall station starts at
    /// (<see cref="RecallNeeds"/>). Any other lack (the book unread, a component) leaves the retreat as before, and the station names its refusal. False when the recall is the way and her mana is under its share with nothing to pay it (<see cref="FightScenario.DrinkForRecall"/> was
    /// asked first): she fights on, doing what she can, and the line says so once a shortfall.
    /// </summary>
    private bool RetreatLeavesNow(IGameSessionView session)
    {
        var state = session.State;
        if (!state.Self.Spellbook.Knows(Fighter.RecallHome.LifestoneRecallSpell) || !RecallNeeds(session, out var cost, out _) || !state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) || mana >= cost)
        {
            _retreatUnpaidNoted = null;
            return true;
        }

        var why = string.Create(CultureInfo.InvariantCulture, $"mana {mana} under {cost}");
        if (_retreatUnpaidNoted is null)
        {
            _log.Warn(LogCategory, $"retreat: the way out cannot be made now: Lifestone Recall is not paid for ({why}: the station's share) and the fight has nothing to pay for it with (no mana drink held, the mana order pays nothing under fire): she fights on, doing what she can; the retreat is asked again at each check (m6-fight-mana-stall)");
        }

        _retreatUnpaidNoted = why;
        return false;
    }

    /// <summary>
    /// The recall-home station's mana need does not hold on the way home (<paramref name="miss"/> is <c>mana</c>): with a hostile on her she fights back (M5 D88) and the way home resumes after the lull, with the retreat it carried;
    /// with a mana drink held she drinks first, checks that the mana rose, and the needs are read again. Null: neither, the station's failure stands as before.
    /// </summary>
    private ScenarioStatus? RecallManaMiss(IGameSessionView session, string miss)
    {
        if (miss != "mana" || _state != AutopilotState.Travel || !ReferenceEquals(_spec, RecallHomeSpec) || _deathSeen)
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var mana = session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var m, out var manaMax) ? m : 0u;
        if (_recallDrink is { } drink)
        {
            if (mana <= _recallDrinkMana && _clock - _recallDrinkAt < RecallDrinkSeconds)
            {
                return ScenarioStatus.Running;
            }

            _recallDrink = null;
            _recallDrinkFailed = mana <= _recallDrinkMana;
            _log.Info(LogCategory, string.Create(c, $"autopilot travel: the recall-home station's drink: check after: {drink.Outcome?.Kind.ToString() ?? string.Create(c, $"no answer in {RecallDrinkSeconds:0} s")}; mana {_recallDrinkMana} -> {(mana > _recallDrinkMana ? mana.ToString(c) : "unchanged: no second drink on this way home")}"));
            if (!_recallDrinkFailed)
            {
                return ScenarioStatus.Running; // the needs are read again on the next frame
            }
        }

        var retreating = _retreating;
        _retreating = false; // the keeper's rule stands down for a retreat; here the retreat's way home is what cannot start
        if (KeeperGivesWay(session, out var hostile))
        {
            _log.Warn(LogCategory, string.Create(c, $"autopilot keeper: the recall-home station's need mana does not hold (mana {mana} of {manaMax}) and a hostile is on her ({hostile}): no settle under attack: she fights back (M5 D88), then the way home resumes"));
            var started = KeeperFight(session, hostile, "the recall-home station's mana need");
            if (_keeperBack is { } back)
            {
                _keeperBack = back with { Retreating = retreating };
            }
            else
            {
                _retreating = retreating;
            }

            return started;
        }

        _retreating = retreating;
        if (_recallDrinkFailed || !ManaDrinks.FindForRecall(session.State, _recallDrinkScratch, out var guid, out var kind, out var held))
        {
            return null;
        }

        _log.Info(LogCategory, string.Create(c, $"autopilot travel: the recall-home station's drink: check before: mana {mana} of {manaMax} is under the station's share; {kind.Name} 0x{guid:X8} (+{kind.Boost}, {held} mana drink(s) held): drunk first, then the needs again"));
        (_recallDrink, _recallDrinkAt, _recallDrinkMana) = (session.Actions.Drink(guid, ActionSource.Automation), _clock, mana);
        return ScenarioStatus.Running;
    }

    /// <summary>A new way home drinks again: the failed drink and the one in flight belong to the last.</summary>
    private void RecallDrinkForget() => (_recallDrink, _recallDrinkFailed) = (null, false);
}

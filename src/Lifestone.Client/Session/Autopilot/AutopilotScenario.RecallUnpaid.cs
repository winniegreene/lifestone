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
    private string? _retreatUnpaidNoted;
    private HealHandle? _recallDrink;
    private double _recallDrinkAt;
    private uint _recallDrinkMana;
    private bool _recallDrinkFailed;
    private readonly List<uint> _recallDrinkScratch = [];
    private double _recallPressAt = double.NaN;
    private ActionHandle? _recallPress;
    private int _recallPresses;

    /// <summary>The Lifestone Recall presses sent by the way out's repeated press, over the run (<see cref="RecallPressAgain"/>).</summary>
    internal int RecallPressesSent { get; private set; }
    private double _recallPressLandedAt = double.NaN;
    private bool _recallPressNoted;
    private bool _retreatPressNoted;
    private bool _recallPressing;
    private ActionHandle? _recallPressMode;

    /// <summary>
    /// True when the retreat may end the fight now: her book does not hold Lifestone Recall (the way home is then a walk, <see cref="AutopilotTravelRule.Home"/>), or her mana pays what the recall station starts at
    /// (<see cref="RecallNeeds"/>). Any other lack (the book unread, a component) leaves the retreat as before, and the station names its refusal. With her mana under the recall's cost and no mana drink held
    /// (<see cref="FightScenario.DrinkForRecall"/> was asked first), the owner's ruling of 2026-12-09 applies (docs/autopilot-rules.md, "The way out"): under <c>recall_dance = on</c> she leaves now and the way home presses
    /// Lifestone Recall again until a cast starts (<see cref="RecallPressAgain"/>); under <c>report</c> the line says so once and she fights on as before, doing what she can; under <c>off</c> she fights on silently.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="fight">The fight, or null when the retreat is not asked inside one.</param>
    private bool RetreatLeavesNow(IGameSessionView session, IStoppableFight? fight)
    {
        var state = session.State;
        if (state.Policy.Role.HomeByCommand)
        {
            return CommandLeavesNow(session);
        }

        if (!state.Self.Spellbook.Knows(Fighter.RecallHome.LifestoneRecallSpell) || !RecallNeeds(session, out var cost, out _) || RecallShortOfTapers(session, out _) || !state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) || mana >= cost)
        {
            _retreatUnpaidNoted = null;
            _retreatPressNoted = false;
            return true;
        }

        var mode = _options.GroundRules?.Settings.RecallDance ?? RecallDanceMode.On;
        if (fight is not null && WayOutOn() && mode != RecallDanceMode.Off && !ManaDrinks.FindForRecall(state, _recallDrinkScratch, out _, out _, out _))
        {
            if (mode == RecallDanceMode.On)
            {
                if (!_retreatPressNoted)
                {
                    _retreatPressNoted = true;
                    _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"retreat: Lifestone Recall is not paid for (mana {mana} under {cost}) and no mana drink is held: she leaves the fight now and presses Lifestone Recall again until a cast starts, or she dies (the owner's ruling of 2026-12-09; {ManaWayOut.RecallTag})"));
                }

                return true;
            }

            if (!_retreatPressNoted)
            {
                _retreatPressNoted = true;
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"way out: would press Lifestone Recall again: mana {mana} under {cost}, no mana drink held; recall_dance is report, so she fights on as before ({ManaWayOut.RecallTag})"));
            }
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
    /// <see cref="RetreatDue"/>, and the way home can be taken now: the one question of every leave outside a hunt (a walk, the guard's, the keeper's heal in place), as <see cref="RetreatLeavesNow"/> is a hunt's. Only a way home that
    /// binds the hands asks more than the rule (<see cref="WayHomeLasts"/>); a spell's payment is judged where it is cast.
    /// </summary>
    private bool RetreatGoes(IGameSessionView session, string where, bool nothingPaid = false, bool raceLost = false, (int Percent, string Why)? walk = null) =>
        RetreatDue(session, where, nothingPaid, raceLost, walk: walk) && WayHomeLasts(session);

    /// <summary>False while his way home is /lifestone and his health does not last its motion under what hits him.</summary>
    private bool WayHomeLasts(IGameSessionView session) => !session.State.Policy.Role.HomeByCommand || CommandLeavesNow(session);

    /// <summary>Why his health does not last /lifestone now, for whatever is about to send it (<see cref="Scenarios.Journey.JourneyFacts.WayHomeShort"/>); null when it does, and for a way home that is a spell.</summary>
    private string? WayHomeShort(IGameSessionView session) =>
        session.State.Policy.Role.HomeByCommand && !_context.Facts.NoLifestoneBind && LifestoneCovered(session) is { Payable: false, Why: var why } ? why : null;

    /// <summary>
    /// Why he fights first what is on him or runs at him, for a way home that binds his hands (<see cref="Scenarios.Journey.JourneyFacts.FightsFirst"/>): he lives through that fight, and the motion would cost him more than the fight does.
    /// Null when nothing is there, for a way home that is a spell, and on a retreat: that one leaves a fight he was not winning.
    /// </summary>
    private string? FightsFirst(IGameSessionView session) =>
        session.State.Policy.Role.HomeByCommand && !_retreating && !_context.Facts.NoLifestoneBind && _guard is { } guard && guard.RaceWithRunners(session, _clock, out var input, out var race)
            && input.Engaged && race.LivesThrough
            ? string.Create(CultureInfo.InvariantCulture, $"he lives through the fight with the {input.Attackers} on him or running at him ({input.IncomingWhy}), and /lifestone would hold him still under them for {input.WayOutSeconds:0.#} s in peace mode, which cost {race.WayOutTakes:0} of his {input.Health} health")
            : null;

    // /lifestone binds the hands for its whole motion: with a creature on him he leaves only when his health lasts it, and fights on until it does. With no lifestone to go to the command itself names its refusal.
    private bool CommandLeavesNow(IGameSessionView session)
    {
        var (covered, why) = _context.Facts.NoLifestoneBind ? (true, string.Empty) : LifestoneCovered(session);
        if (!covered && _retreatUnpaidNoted is null)
        {
            var role = session.State.Policy.Role;
            _log.Warn(LogCategory, $"retreat: the way out cannot be made now: {why}: {role.Title} fights on and leaves when the health lasts it");
            _story.Add(_clock, AutopilotPlain.FightsOnForNow(RecallWayOut.SecondsOf(role), role));
        }

        if (!covered)
        {
            _guard?.LeaveRefused();
        }

        _retreatUnpaidNoted = covered ? null : why;
        return covered;
    }

    /// <summary>
    /// True when Lifestone Recall lacks only mana (the book, the tie and the components hold) and the owner's ruling of 2026-12-09 answers that lack by leaving (<c>recall_dance = on</c>, on the way out's job): a lost race in
    /// the fight is then a retreat like a paid one, and <see cref="RetreatLeavesNow"/> and the way home's presses (<see cref="RecallManaMiss"/>) take it. <paramref name="why"/> names the lack.
    /// </summary>
    private bool RecallPressAnswersUnpaid(IGameSessionView session, out string why)
    {
        why = string.Empty;
        var self = session.State.Self;
        if (!WayOutOn() || (_options.GroundRules?.Settings.RecallDance ?? RecallDanceMode.On) != RecallDanceMode.On || !RecallNeeds(session, out var cost, out _)
            || !self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) || mana >= cost)
        {
            return false;
        }

        why = string.Create(CultureInfo.InvariantCulture, $"mana {mana} under {cost}");
        return UrgentRecallRead(session, manaAside: true).Payable;
    }

    /// <summary>
    /// The owner's ruling of 2026-12-09: with the recall's cost over her mana and no mana drink held, she presses Lifestone Recall again and again, <see cref="ManaWayOut.RecallPressSeconds"/> apart, until a cast starts or she dies
    /// (the death handler takes over). Each press is check, act, check: the mana and the cost are read, the cast is sent, the server's answer is read. ACE refuses a cast whose cost is over the mana held and takes nothing
    /// (<c>Player.CalculateManaUsage</c>, <c>Player_Magic.cs</c>); the cost is rolled again each try, so a press may land at any mana. Null when the press is not asked (the answer was not the mana's, the way home goes on as before).
    /// </summary>
    private ScenarioStatus? RecallPressAgain(IGameSessionView session, uint mana, uint cost)
    {
        var c = CultureInfo.InvariantCulture;
        _recallPressing = true;
        if (!double.IsNaN(_recallPressLandedAt))
        {
            if (_clock - _recallPressLandedAt <= ManaWayOut.RecallPressLandSeconds && session.State.Self.Travel != SelfTravel.Present)
            {
                return ScenarioStatus.Running;
            }

            _log.Info(LogCategory, string.Create(c, $"way out: Lifestone Recall: a cast started {_clock - _recallPressLandedAt:0.#} s ago and she is {(session.State.Self.Travel == SelfTravel.Present ? "still here: pressed again" : "on the way")} (mana {mana} of cost {cost}) ({ManaWayOut.RecallTag})"));
            (_recallPressLandedAt, _recallPress, _recallPressAt) = (double.NaN, null, double.NaN);
        }

        if (_recallPress is { } sent)
        {
            if (sent.Outcome is not { } answer)
            {
                return ScenarioStatus.Running;
            }

            _recallPress = null;
            var manaRefused = answer.Reason == ActionReason.NotEnoughMana || (answer.Kind == ActionOutcomeKind.ServerError && answer.Code == 0x0401);
            // A fizzle (0x0402), a busy answer (0x001D) and no answer in the cast's time are casts that did not go: pressed again as well.
            var again = answer.Kind == ActionOutcomeKind.TimedOut || (answer.Kind == ActionOutcomeKind.ServerError && answer.Code is 0x0402 or WeenieErrorText.YoureTooBusy);
            if (_recallPresses == 1 || _recallPresses % ManaWayOut.RecallPressLogEvery == 0 || !manaRefused)
            {
                _log.Info(LogCategory, string.Create(c, $"way out: Lifestone Recall press {_recallPresses}: check after: {answer.Kind}{(answer.Reason != ActionReason.None ? " " + answer.Reason : string.Empty)}{(answer.Code != 0 ? " 0x" + answer.Code.ToString("X4", c) : string.Empty)}; mana {mana} of cost {cost}{(manaRefused ? ": not enough mana, again" : string.Empty)} ({ManaWayOut.RecallTag})"));
            }

            if (answer.Succeeded)
            {
                _recallPressLandedAt = _clock;
                return ScenarioStatus.Running;
            }

            if (!manaRefused && !again)
            {
                _log.Warn(LogCategory, string.Create(c, $"way out: Lifestone Recall press {_recallPresses} was answered {answer.Kind} {answer.Reason} 0x{answer.Code:X4} ({answer.Detail}): not the mana's answer: the presses stop and the way home goes on as before ({ManaWayOut.RecallTag})"));
                return null;
            }

            _recallPressAt = _clock + ManaWayOut.RecallPressSeconds;
        }

        if (!double.IsNaN(_recallPressAt) && _clock < _recallPressAt)
        {
            return ScenarioStatus.Running;
        }

        if (session.State.Self.Qualities.CombatMode != CombatModes.Magic)
        {
            // A cast is refused outside the magic stance (Lifestone's cast guard), and the travel station's peace mode put her out of it: the stance first, checked, then the press.
            if (_recallPressMode is null)
            {
                _recallPressMode = session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Automation);
                return ScenarioStatus.Running;
            }

            if (_recallPressMode.Outcome is not { } stance)
            {
                return ScenarioStatus.Running;
            }

            _recallPressMode = null;
            if (!stance.Succeeded)
            {
                _log.Warn(LogCategory, $"way out: Lifestone Recall: the magic stance was refused ({stance.Kind} {stance.Reason}): the presses stop and the way home goes on as before ({ManaWayOut.RecallTag})");
                return null;
            }

            return ScenarioStatus.Running; // the stance is read again on the next frame
        }

        if (!_recallPressNoted)
        {
            _recallPressNoted = true;
            _log.Warn(LogCategory, string.Create(c, $"way out: Lifestone Recall is not paid for (mana {mana} under {cost}) and no mana drink is held: it is pressed again every {ManaWayOut.RecallPressSeconds:0.##} s until a cast starts, or she dies; a summary every {ManaWayOut.RecallPressLogEvery} presses (the owner's ruling of 2026-12-09; {ManaWayOut.RecallTag})"));
        }

        Plain = new PlainNow(Plain.Doing, AutopilotPlain.RecallPressWhy, null);
        _recallPresses++;
        RecallPressesSent++;
        _recallPress = session.Actions.Cast(Fighter.RecallHome.LifestoneRecallSpell, ActionSource.Automation);
        return ScenarioStatus.Running;
    }

    /// <summary>
    /// The presses go on ahead of the station's own peace-mode step (which would put her out of the magic stance each frame): while they run, the mana and the cost are read, and the press is asked again until the mana pays
    /// (the station then starts as it does), a cast starts, or the answer is not the mana's. Null when no press is running.
    /// </summary>
    private ScenarioStatus? RecallPressFrame(IGameSessionView session)
    {
        if (!_recallPressing || _state != AutopilotState.Travel || !ReferenceEquals(_spec, RecallHomeSpec) || _deathSeen || !RecallNeeds(session, out var cost, out _)
            || !session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _))
        {
            return null;
        }

        if (mana >= cost && _recallPress is null && double.IsNaN(_recallPressLandedAt))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"way out: Lifestone Recall: the mana pays now (mana {mana} of cost {cost}) after {_recallPresses} press(es): the station starts ({ManaWayOut.RecallTag})"));
            _recallPressing = false;
            return null;
        }

        var status = RecallPressAgain(session, mana, cost);
        if (status is null)
        {
            _recallPressing = false;
        }

        return status;
    }

    private void RecallPressForget() => (_recallPress, _recallPressAt, _recallPresses, _recallPressLandedAt, _recallPressNoted, _retreatPressNoted, _recallPressing, _recallPressMode) = (null, double.NaN, 0, double.NaN, false, false, false, null);

    /// <summary>
    /// The recall-home station's mana need does not hold on the way home (<paramref name="miss"/> is <c>mana</c>). Under <c>recall_dance = on</c>: a held mana drink first, checked, then Lifestone Recall pressed again
    /// until a cast starts (<see cref="RecallPressAgain"/>); no fight-back. Under <c>report</c> and <c>off</c>, as before: with a hostile on her she fights back (M5 D88) and the way home resumes after the lull, with the retreat
    /// it carried (not on the urgent recall or the way home before a stop); with a mana drink held she drinks first. Null: neither, the station's failure stands. Report logs once the press it would make.
    /// </summary>
    private ScenarioStatus? RecallManaMiss(IGameSessionView session, string miss)
    {
        if (miss != "mana" || _state != AutopilotState.Travel || !ReferenceEquals(_spec, RecallHomeSpec) || _deathSeen)
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var mana = session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var m, out var manaMax) ? m : 0u;
        var mode = _options.GroundRules?.Settings.RecallDance ?? RecallDanceMode.On;
        if (_recallDrink is { } drink)
        {
            var waited = DrinkWaits.Seconds(DrinkWait.ManaAnswer); // the drink before the recall station: its answer and the mana's rise
            if (mana <= _recallDrinkMana && _clock - _recallDrinkAt < waited)
            {
                return ScenarioStatus.Running;
            }

            _recallDrink = null;
            _recallDrinkFailed = mana <= _recallDrinkMana;
            _log.Info(LogCategory, string.Create(c, $"autopilot travel: the recall-home station's drink: check after: {drink.Outcome?.Kind.ToString() ?? string.Create(c, $"no answer in {waited:0} s")}; mana {_recallDrinkMana} -> {(mana > _recallDrinkMana ? mana.ToString(c) : "unchanged: no second drink on this way home")}"));
            if (!_recallDrinkFailed)
            {
                return ScenarioStatus.Running; // the needs are read again on the next frame
            }
        }

        if (mode == RecallDanceMode.On)
        {
            // The owner's ruling of 2026-12-09: the held drink first, then Lifestone Recall pressed again and again; no fight-back and no fighting on.
            return RecallDrinkStart(session, mana, manaMax) ?? (RecallNeeds(session, out var cost, out _) ? RecallPressAgain(session, mana, cost) : null);
        }

        var retreating = _retreating;
        _retreating = false; // the keeper's rule stands down for a retreat; here the retreat's way home is what cannot start
        try
        {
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
        }
        finally
        {
            _retreating = retreating;
        }

        var drinks = RecallDrinkStart(session, mana, manaMax);
        if (drinks is null && mode == RecallDanceMode.Report && !_homewardReportNoted && RecallNeeds(session, out var need, out _))
        {
            _homewardReportNoted = true;
            _log.Info(LogCategory, string.Create(c, $"way out: would press Lifestone Recall again: the recall-home station's need mana does not hold (mana {mana} of {manaMax}, the recall needs {need}) and nothing is held to drink; recall_dance is report, so the station's failure stands as before ({ManaWayOut.RecallTag})"));
        }

        return drinks;
    }

    private bool _homewardReportNoted;

    private ScenarioStatus? RecallDrinkStart(IGameSessionView session, uint mana, uint manaMax)
    {
        if (_recallDrinkFailed || !ManaDrinks.FindForRecall(session.State, _recallDrinkScratch, out var guid, out var kind, out var held))
        {
            return null;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot travel: the recall-home station's drink: check before: mana {mana} of {manaMax} is under the station's share; {kind.Name} 0x{guid:X8} (+{kind.Boost}, {held} mana drink(s) held): drunk first, then the needs again"));
        (_recallDrink, _recallDrinkAt, _recallDrinkMana) = (session.Actions.Drink(guid, ActionSource.Automation), _clock, mana);
        return ScenarioStatus.Running;
    }

    /// <summary>A new way home drinks again: the failed drink and the one in flight belong to the last.</summary>
    private void RecallDrinkForget()
    {
        (_recallDrink, _recallDrinkFailed, _homewardReportNoted) = (null, false, false);
        RecallPressForget();
    }
}

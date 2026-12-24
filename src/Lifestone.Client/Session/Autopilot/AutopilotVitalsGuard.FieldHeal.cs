using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The guard of a role that casts nothing in the field: the same line and the same race, with a kit or a drink of the pack for the heal (<see cref="FieldHeal"/>), and a rest when the pack holds neither.</summary>
internal sealed partial class AutopilotVitalsGuard
{
    /// <summary>The longest one rest holds the state, in seconds: Lifestone's own, under the shortest bound of a state (<see cref="AutopilotWatchdogs"/>).</summary>
    public const double FieldRestSeconds = 60;

    private readonly HitsInFront _hitsInFront = new();
    private FieldHeal? _fieldHeal;
    private double _restFrom = double.NaN;
    private uint _restHealth;
    private bool _restOver;

    /// <summary>True while he stands still to win health back, with nothing in his pack that heals him.</summary>
    public bool Resting => !double.IsNaN(_restFrom);

    private bool FieldHealStep(IGameSessionView session, double clock, uint health, uint max, in IncomingRead read)
    {
        _fieldHeal ??= new FieldHeal(_log, AutopilotScenario.LogCategory) { Ended = (healed, lostRoll, seconds) => _ = _emergency.Ended(healed, lostRoll, seconds, session.Clock.Now) };
        var place = "guard: " + _state;
        if (_fieldHeal.Pending && _fieldHeal.Step(session, clock, in read, place))
        {
            return Holding = true;
        }

        _fieldHeal.Learn(session, clock);
        if (!_emergency.Wanted(health, max, read.PerSecond, clock, Math.Max(read.BiggestHit, _hitsInFront.Largest(session, clock))))
        {
            _restOver = false;
            return EndRest(null) || Release(string.Create(CultureInfo.InvariantCulture, $"health {health}/{max} at the safe line"));
        }

        if (WaitsForAction(session, health, max))
        {
            return true;
        }

        var pick = _fieldHeal.Look(session, health, max, in read);
        var heal = pick.Use is not { } use ? default : use.IsKit ? pick.Kit : pick.Drink;
        if (RaceHandedOver(clock, health, max, RaceInput(session, clock, health, HealPick.Sustained(in heal), heal.CastSeconds, pick.Use is not null)))
        {
            return false;
        }

        if (_fieldHeal.Step(session, clock, in read, place))
        {
            _ = EndRest(null);
            NothingPaid = false;
            return Holding = true;
        }

        return RestsHere(session, clock, health, max, in read);
    }

    /// <summary>Nothing he holds heals him: while nothing hits him he stands still in peace, where ACE gives health back twice as fast as in a combat stance (<c>Creature.GetStanceMod</c>, Creature_Vitals.cs @95ef426d).</summary>
    private bool RestsHere(IGameSessionView session, double clock, uint health, uint max, in IncomingRead read)
    {
        if (read.Live || _hitsInFront.Largest(session, clock) > 0 || (Resting && health < _restHealth))
        {
            return EndRest(string.Create(CultureInfo.InvariantCulture, $"something is on him at health {health}/{max}")) || (Holding = false);
        }

        if (_restOver)
        {
            return Holding = false;
        }

        if (!Resting)
        {
            _restFrom = clock;
            _log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"guard: {_state}: health {health}/{max} under the line {_emergency.LineHealth:0} with no kit and no health drink: he rests here for {FieldRestSeconds:0} s at most"));
            if (session.State.Self.Qualities.CombatMode != CombatModes.NonCombat)
            {
                session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation);
            }
        }

        _restHealth = health;
        if (clock - _restFrom >= FieldRestSeconds)
        {
            _restOver = true; // one rest an emergency: the state goes on, hurt, rather than stand here for good
            return EndRest(string.Create(CultureInfo.InvariantCulture, $"{FieldRestSeconds:0} s are over at health {health}/{max}"));
        }

        return Holding = true;
    }

    private bool EndRest(string? why)
    {
        if (Resting && why is not null)
        {
            _log.Info(AutopilotScenario.LogCategory, $"guard: {_state}: the rest ends: {why}");
        }

        _restFrom = double.NaN;
        return Holding = false;
    }
}

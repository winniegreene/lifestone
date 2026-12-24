using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The guard of a role that casts nothing in the field: the same line and the same race, with a kit or a drink of the pack for the heal (<see cref="FieldHeal"/>). With neither it holds no state: he rests at the next state's
/// start, where the vitals keeper lies him down.
/// </summary>
internal sealed partial class AutopilotVitalsGuard
{
    private readonly HitsInFront _hitsInFront = new();
    private FieldHeal? _fieldHeal;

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
            _noCasterLogged = false;
            return Release(string.Create(CultureInfo.InvariantCulture, $"health {health}/{max} at the safe line"));
        }

        var pick = _fieldHeal.Look(session, health, max, in read);
        if (pick.Use is not { } use)
        {
            if (!_noCasterLogged)
            {
                _noCasterLogged = true;
                _log.Warn(AutopilotScenario.LogCategory, $"guard: {_state}: health {health}/{max} under the line {_emergency.LineHealth:0}, with no healing kit and no health drink to use, and {session.State.Policy.Role.Title} casts nothing in the field: the state goes on");
            }

            return Holding = false;
        }

        if (WaitsForAction(session, health, max))
        {
            return true;
        }

        var heal = use.IsKit ? pick.Kit : pick.Drink;
        if (RaceHandedOver(clock, health, max, RaceInput(session, clock, health, HealPick.Sustained(in heal), heal.CastSeconds, true)))
        {
            return false;
        }

        NothingPaid = false;
        return Holding = _fieldHeal.Step(session, clock, in read, place);
    }
}

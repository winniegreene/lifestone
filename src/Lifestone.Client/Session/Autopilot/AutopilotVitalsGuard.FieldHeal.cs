using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The guard of a role that casts nothing in the field: the same line and the same race, with a kit or a drink of the pack for the heal (<see cref="FieldHeal"/>). With neither it holds no state and the race is read with no heal:
/// lost, the leave is asked as hers is. He rests at the next state's start and in the survival layer's wait, where the vitals keeper lies him down.
/// </summary>
internal sealed partial class AutopilotVitalsGuard
{
    private readonly HitsInFront _hitsInFront = new();
    private FieldHeal? _fieldHeal;

    private bool FieldHealStep(IGameSessionView session, double clock, uint health, uint max, in IncomingRead read)
    {
        _fieldHeal ??= NewFieldHeal(session);
        var place = "guard: " + _state;
        if (_fieldHeal.Pending && _fieldHeal.Step(session, clock, in read, place))
        {
            return Holding = true;
        }

        _fieldHeal.Learn(session, clock);
        var wanted = _emergency.Wanted(health, max, read.PerSecond, clock, Math.Max(read.BiggestHit, _hitsInFront.Largest(session, clock)));
        if (!wanted)
        {
            _noCasterLogged = false;
            if (!RaceMayMatter(clock, health, in read))
            {
                return Release(string.Create(CultureInfo.InvariantCulture, $"health {health}/{max} at the safe line"));
            }
        }

        var (healPerSecond, healSeconds, held) = FieldHealAt(session, clock, health, max, in read);
        var none = !held;
        if (!wanted)
        {
            // /lifestone takes 15 s, and the health it needs can stand over the line he heals at: the leave is asked while his health still lasts it, as in a hunt
            if (!RaceHandedOver(clock, health, max, RaceInput(session, clock, health, healPerSecond, healSeconds, !none)))
            {
                Release(string.Create(CultureInfo.InvariantCulture, $"health {health}/{max} at the safe line"));
            }

            return false;
        }

        if (none)
        {
            NothingPaid = false;
            if (_fieldHeal.Asking)
            {
                return Holding = false; // the server is still to say what he holds gives back
            }

            if (!_noCasterLogged)
            {
                _noCasterLogged = true;
                _log.Warn(AutopilotScenario.LogCategory, $"guard: {_state}: health {health}/{max} under the line {_emergency.LineHealth:0}, with no healing kit and no health drink to use, and {session.State.Policy.Role.Title} casts no heal in the field: the state goes on");
            }

            var bare = RaceInput(session, clock, health, 0, 0, false);
            if (RaceHandedOver(clock, health, max, bare))
            {
                return false;
            }

            // An empty pack alone sends him nowhere: beside a creature that scratches him he fights on and rests after. A race that is lost and that no leave took asks the retreat rule.
            NothingPaid = bare.IncomingAllPerSecond > 0 && LosingRace.Decide(in bare) is { Lost: true } or { NoWayOut: true };
            return Holding = false;
        }

        if (WaitsForAction(session, health, max))
        {
            return true;
        }

        if (RaceHandedOver(clock, health, max, RaceInput(session, clock, health, healPerSecond, healSeconds, true)))
        {
            return false;
        }

        NothingPaid = false;
        return Holding = _fieldHeal.Step(session, clock, in read, place);
    }

    // The hunt's own bound for reading the race
    private bool RaceMayMatter(double clock, uint health, in IncomingRead read) => RecallWayOut.MayMatter(
        health, Math.Max(read.PerSecond, MeasuredLoss(clock)), Math.Max(read.BiggestHit, _watch.LargestOfAttack(clock)), 0, _wayOutSeconds);

    private FieldHeal NewFieldHeal(IGameSessionView session) =>
        new(_log, AutopilotScenario.LogCategory) { Ended = (healed, lostRoll, seconds) => _ = _emergency.Ended(healed, lostRoll, seconds, session.Clock.Now) };

    /// <summary>What the kit or the drink of the pack heals a second and takes, for the race and the retreat; not payable with nothing held.</summary>
    private (double PerSecond, double Seconds, bool Payable) FieldHealNow(IGameSessionView session, double clock, uint health, uint max)
    {
        _fieldHeal ??= NewFieldHeal(session);
        _fieldHeal.Learn(session, clock);
        var read = _watch.Read(clock);
        return FieldHealAt(session, clock, health, max, in read);
    }

    /// <summary>
    /// The heal he counts on. Over the line he heals at it is priced at that line, where he will use it: the health missing now cuts a kit's heal, so at full health a pack of kits would read as one with nothing to heal with.
    /// </summary>
    private (double PerSecond, double Seconds, bool Payable) FieldHealAt(IGameSessionView session, double clock, uint health, uint max, in IncomingRead read)
    {
        if (_fieldHeal!.Aside(clock))
        {
            return default;
        }

        var line = FightEmergency.Line(read.PerSecond, _emergency.CastSeconds, max, _emergency.FloorPercent, _emergency.MarginPercent, _emergency.SafePercent);
        return Priced(_fieldHeal.Look(session, Math.Min(health, (uint)Math.Ceiling(line)), max, in read));
    }

    private static (double PerSecond, double Seconds, bool Payable) Priced(in FieldHealPick pick)
    {
        if (pick.Use is not { } use)
        {
            return (0, 0, false);
        }

        var heal = use.IsKit ? pick.Kit : pick.Drink;
        return (HealPick.Sustained(in heal), heal.CastSeconds, true);
    }
}

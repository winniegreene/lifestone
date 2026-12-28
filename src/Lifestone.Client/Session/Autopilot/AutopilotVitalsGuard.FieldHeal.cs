using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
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
        _fieldHeal ??= new FieldHeal(_log, AutopilotScenario.LogCategory) { Line = _emergency };
        var place = "guard: " + _state;
        if (_fieldHeal.Pending && _fieldHeal.Step(session, clock, in read, place))
        {
            return Holding = true;
        }

        _fieldHeal.Learn(session, clock);
        var wanted = _emergency.Wanted(health, max, read.PerSecond, clock, BiggestHit(session, clock, in read));
        if (!wanted)
        {
            _noCasterLogged = false;
            if (!RaceMayMatter(session, clock, health, 0, in read))
            {
                return Release(string.Create(CultureInfo.InvariantCulture, $"health {health}/{max} at the safe line"));
            }
        }

        var (healPerSecond, healSeconds, held) = FieldHealAt(session, clock, health, max, in read, rested: true);
        if (!wanted)
        {
            // /lifestone takes 15 s, and the health it needs can stand over the line he heals at: the leave is asked while his health still lasts it, as in a hunt
            if (!RaceHandedOver(clock, health, max, RaceInput(session, clock, health, healPerSecond, healSeconds, held)))
            {
                Release(string.Create(CultureInfo.InvariantCulture, $"health {health}/{max} at the safe line"));
            }

            return false;
        }

        var now = _fieldHeal.Aside(clock) ? default : _fieldHeal.Look(session, health, max, in read);
        if (now.Use is null)
        {
            NothingPaid = false;
            if (_fieldHeal.Asking)
            {
                return Holding = false; // the server is still to say what he holds gives back
            }

            if (!_noCasterLogged)
            {
                _noCasterLogged = true;
                _log.Warn(AutopilotScenario.LogCategory, $"guard: {_state}: health {health}/{max} under the line {_emergency.LineHealth:0}, with {(now.StaminaShort ? "a healing kit that would take the last of his stamina" : "no healing kit")} and no health drink to use, and {session.State.Policy.Role.Title} casts no heal in the field: the state goes on");
            }

            var bare = RaceInput(session, clock, health, healPerSecond, healSeconds, held);
            if (RaceHandedOver(clock, health, max, bare))
            {
                return false;
            }

            // An empty pack alone sends him nowhere: beside a creature that scratches him he fights on and rests after. A race that is lost and that no leave took asks the retreat rule.
            NothingPaid = bare.IncomingAllPerSecond > 0 && LosingRace.Decide(in bare) is { Lost: true } or { NoWayOut: true };
            return Holding = false;
        }

        if (Fighter.SecondWind.Of(session.State).Holds(clock))
        {
            _ = RaceHandedOver(clock, health, max, RaceInput(session, clock, health, healPerSecond, healSeconds, true));
            return Holding = false; // his hands are the spell's until it is over, and a kit goes then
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

    private const double RaceReadSeconds = 0.25;

    private (double At, uint Health) _raceRead = (double.NegativeInfinity, 0);

    /// <summary>
    /// False while the race cannot be lost now, by the bound <see cref="LosingRace.Decide"/> itself holds to: asked first, so that no heal is picked on such a frame. What the motion of /lifestone takes has no bound short of
    /// reading every creature on him: while he loses health that race is read when his health has changed, and else every <see cref="RaceReadSeconds"/>, for all who ask in that frame.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="health">The health now.</param>
    /// <param name="busySeconds">The seconds of a cast in flight.</param>
    /// <param name="read">The recent hits.</param>
    public bool RaceMayMatter(IGameSessionView session, double clock, uint health, double busySeconds, in IncomingRead read)
    {
        ArgumentNullException.ThrowIfNull(session);
        var (role, loss) = (session.State.Policy.Role, Math.Max(read.PerSecond, MeasuredLoss(clock)));
        if (!role.HomeByCommand)
        {
            return RecallWayOut.MayMatter(health, loss, Math.Max(read.BiggestHit, _watch.LargestOfAttack(clock)), busySeconds, RecallWayOut.SecondsOf(role));
        }

        if (!(loss > 0) || (health == _raceRead.Health && clock > _raceRead.At && clock - _raceRead.At < RaceReadSeconds))
        {
            return false;
        }

        _raceRead = (clock, health);
        return true;
    }

    /// <summary>What the kit or the drink of the pack heals a second and takes; not payable with nothing held.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="health">The health now.</param>
    /// <param name="max">The maximum health.</param>
    /// <param name="rested">With stamina to spare, for the race, which counts itself what the uses take of it. Else with the stamina he has.</param>
    private (double PerSecond, double Seconds, bool Payable) FieldHealNow(IGameSessionView session, double clock, uint health, uint max, bool rested)
    {
        _fieldHeal ??= new FieldHeal(_log, AutopilotScenario.LogCategory) { Line = _emergency };
        _fieldHeal.Learn(session, clock);
        var read = _watch.Read(clock);
        return FieldHealAt(session, clock, health, max, in read, rested);
    }

    /// <summary>
    /// The heal he counts on, priced at the least line he heals at while his health is over that. The health missing cuts a kit's heal: at full health a pack of kits would read as one with nothing to heal with, and at the higher line
    /// of a hard fight as one that keeps up with little, where it gives more the lower he falls.
    /// </summary>
    private (double PerSecond, double Seconds, bool Payable) FieldHealAt(IGameSessionView session, double clock, uint health, uint max, in IncomingRead read, bool rested)
    {
        if (_fieldHeal!.Aside(clock))
        {
            return default;
        }

        return Priced(rested ? _fieldHeal.LookRested(session, HealsFrom(health, max), max, in read) : _fieldHeal.Look(session, HealsFrom(health, max), max, in read));
    }

    private uint HealsFrom(uint health, uint max) => FieldHeal.From(health, max, _emergency.FloorPercent);

    // The whole pack of it: a fight that it would have to last longer than it does is no fight he lives through
    private HealStock HealsHeld(IGameSessionView session, uint health) =>
        _fieldHeal is { } heals && session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var max) ? heals.Stock(session, HealsFrom(health, max), max) : default;

    private double BiggestHit(IGameSessionView session, double clock, in IncomingRead read) => Math.Max(read.BiggestHit, _hitsInFront.Largest(session, clock));

    internal static (double PerSecond, double Seconds, bool Payable) Priced(in FieldHealPick pick)
    {
        if (pick.Use is not { } use)
        {
            return (0, 0, false);
        }

        var heal = use.IsKit || pick.StaminaFirst ? pick.Kit : pick.Drink;
        return (HealPick.Sustained(in heal), heal.CastSeconds, true);
    }
}

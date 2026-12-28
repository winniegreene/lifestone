using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The kill side of the losing race for a role that swings: his blows measured, and the swing's own model (<see cref="SwingChoice"/>) until there are some.</summary>
internal sealed partial class AutopilotVitalsGuard
{
    /// <summary>What his swing does to a kind; null where the host gives none, and then only what is measured counts.</summary>
    public SwingSide? SwingSide { get; init; }

    private static bool Swings(IGameSessionView session) => session.State.Policy.Role.Attack == RoleAttack.Swing;

    // The kinds that attack. He evades most of what strikes at him, so for him one that has only missed counts: in peace mode, which /lifestone puts him in, he evades far less of it
    private IReadOnlySet<string> AttackingNow(IGameSessionView session, double clock) =>
        Swings(session) ? _watch.AttackingWithin(clock, HostileWatch.AttackQuietSeconds) : _watch.HeardWithin(clock, HostileWatch.AttackQuietSeconds);

    private static string SideWords(IGameSessionView session) => Swings(session) ? "his swings" : "her bolts";

    private static string RollWords(IGameSessionView session, double chance, uint war, uint defence) => Swings(session)
        ? string.Create(CultureInfo.InvariantCulture, $"ACE's {chance:0.##} against its evade")
        : string.Create(CultureInfo.InvariantCulture, $"ACE's {chance:0.##} at War Magic {war} against Magic Defense {defence}");

    // His swing at a kind, or at bare skin for 0; null for a role that casts its attack
    private SwingAnswer? Swing(IGameSessionView session, uint wcid) =>
        Swings(session) ? SwingSide?.At(session, wcid, session.Clock.Now) ?? new SwingAnswer(null, null, null, string.Empty, []) : null;

    // The seconds of a swing: between his own blows once there are some, else the model's; with neither, the least a role's attack can be read by is the cast's seed
    private double SwingSecondsNow(IGameSessionView session, SwingAnswer swing, out bool measured)
    {
        measured = _kills.TryBolt(session.Clock.Now, out _, out var seconds, out _, out _);
        return measured ? seconds : swing.Choice?.Clock.Seconds ?? CastCycleMeter.BoltSecondsOf(session.State, _isWar, out _);
    }

    // His pace against a kind; null for a role that casts its attack
    private SwingPace? Pace(IGameSessionView session, uint wcid) => Swings(session) ? SwingSide?.Pace(session, wcid, session.Clock.Now) : null;

    // The damage a second on a kind: the measured one once there is one, else the derived one in words. For one who swings the derived one goes first: the half minute measured holds a blow or two, whose luck would double or halve it
    private bool AgainstKind(IGameSessionView session, double clock, uint wcid, string kind, double chance, out double perSecond, out string derived)
    {
        derived = string.Empty;
        if (!Swings(session) && _kills.TryAgainst(clock, kind, chance, out perSecond))
        {
            return true;
        }

        if (DerivedAgainst(session, wcid, kind, chance, clock, out perSecond, out derived))
        {
            derived = "; " + derived;
            return true;
        }

        return Swings(session) && _kills.TryAgainst(clock, kind, chance, out perSecond);
    }

    // What the attacks of a creature take of his stamina and do to him once it is gone; nothing for a role that casts its attack
    private static StaminaCost CostOf(in KindOnHer onHim) => new(0, onHim.StaminaPerSecond, onHim.AtNone, 0) { InPeace = onHim.InPeace, WithStamina = onHim.PerSecond };

    // What the swings of a kill of so many seconds take of his stamina, and the seconds it takes without any; nothing for a role that casts its attack
    private StaminaCost KillCost(IGameSessionView session, uint wcid, double seconds) => Pace(session, wcid) is not { } pace ? new StaminaCost(0, 0, 0, Swings(session) ? seconds : 0)
        : double.IsFinite(seconds) && pace.SpentPerSecond > 0 ? new StaminaCost(seconds * pace.StaminaPerSecond, 0, 0, seconds * pace.PerSecond / pace.SpentPerSecond)
        : new StaminaCost(double.IsFinite(seconds) ? seconds * pace.StaminaPerSecond : 0, 0, 0, double.PositiveInfinity);

    private bool _loadSaid;

    // Every judge of a fight asks for this race, and his load is in the blows it counts: one the server has not sent is said, once
    private void SayUnreadLoad(IGameSessionView session)
    {
        if (!_loadSaid && Swings(session) && DefenceRead.LoadFactor(session.State) is null)
        {
            _loadSaid = true;
            _log.Warn(AutopilotScenario.LogCategory, DefenceRead.LoadTodo);
        }
    }

    // The race's stamina side; null for a role that casts its attack, and while his is not read
    private RaceStamina? StaminaNow(IGameSessionView session, uint health, in StaminaCost onHim) =>
        Swings(session) && Fighter.SwingSide.StaminaOf(session) is var (now, most, back)
            ? new RaceStamina(now, most, back, onHim)
            {
                Drinks = Remedies.StaminaDrinksOf(session.State, _packScratch, _drinksHeld),
                Heals = HealsHeld(session, health),
                Spell = (_wind = Fighter.SecondWind.Of(session.State)).InFight(session, _spells, _log, session.Clock.Now),
            }
            : null;

    private Fighter.SecondWind? _wind;

    // The one answer of the race, for a hunt and for a walk. The spell is called for where it lets him live, or gets him nearest to that with no way out left; else he leaves without it
    private LosingRaceAnswer Decide(in LosingRaceInput input, double clock)
    {
        var answer = InTheFight(in input);
        if (answer.StaminaCasts > 0 && (answer.LivesToTheEnd || answer.NoWayOut))
        {
            _wind?.Call(clock);
        }

        return answer;
    }

    // The race of a fight that is on: to leave it costs him too, so it counts all that his heals give back (RaceStamina.HealsBack)
    private static LosingRaceAnswer InTheFight(in LosingRaceInput input) => LosingRace.Decide(input with { Stamina = input.Stamina is { } his ? his with { HealsBack = true } : null });

    private readonly List<uint> _packScratch = [];
    private readonly List<Remedy> _drinksHeld = [];

    // The chance that a bolt of hers or a strike of his lands on a kind: ACE's resist roll, or its evade roll
    private double LandsOn(IGameSessionView session, uint wcid, uint war, uint defence) => Swing(session, wcid) is { } swing ? swing.Choice?.Blow.Lands ?? 1 : KillRate.LandChance(war, defence);
}

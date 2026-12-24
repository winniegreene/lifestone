using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The kill side of the losing race for a role that swings: his blows measured, and the swing's own model (<see cref="SwingChoice"/>) until there are some.</summary>
internal sealed partial class AutopilotVitalsGuard
{
    /// <summary>What his swing does to a kind; null where the host gives none, and then only what is measured counts.</summary>
    public SwingSide? SwingSide { get; init; }

    private static bool Swings(IGameSessionView session) => session.State.Policy.Role.Attack == RoleAttack.Swing;

    private static string SideWords(IGameSessionView session) => Swings(session) ? "his swings" : "her bolts";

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

    // The damage a second on a kind: the measured one once there is one, else the derived one in words. His measured one is less what the creature regains, which the derived one counts itself
    private bool AgainstKind(IGameSessionView session, double clock, uint wcid, string kind, double chance, out double perSecond, out string derived)
    {
        derived = string.Empty;
        if (_kills.TryAgainst(clock, kind, chance, out perSecond))
        {
            perSecond = Swings(session) ? Math.Max(0, perSecond - (Bestiary.Find(wcid)?.Vitals.HealthPerSecond ?? 0)) : perSecond;
            return true;
        }

        if (!DerivedAgainst(session, wcid, kind, chance, clock, out perSecond, out derived))
        {
            return false;
        }

        derived = "; " + derived;
        return true;
    }

    // What the attacks of a creature of a kind take of his stamina and do to him once it is gone; nothing for a role that casts its attack
    private StaminaCost CostOf(IGameSessionView session, uint wcid, string name, in KindOnHer onHim)
    {
        if (Swings(session) && !_shieldTodoSaid && !LiveFightLine.Shielded(session.State, wcid))
        {
            _shieldTodoSaid = true;
            _log.Warn(AutopilotScenario.LogCategory, $"guard: '{name}' (weenie {wcid}): {LiveFightLine.ShieldTodo}");
        }

        return new StaminaCost(0, onHim.StaminaPerSecond, onHim.AtNone, 0);
    }

    private bool _shieldTodoSaid;

    // What the swings of a kill of so many seconds take of his stamina, and the seconds it takes without any; nothing for a role that casts its attack
    private StaminaCost KillCost(IGameSessionView session, uint wcid, double seconds) => Pace(session, wcid) is not { } pace ? new StaminaCost(0, 0, 0, Swings(session) ? seconds : 0)
        : double.IsFinite(seconds) && pace.SpentPerSecond > 0 ? new StaminaCost(seconds * pace.StaminaPerSecond, 0, 0, seconds * pace.PerSecond / pace.SpentPerSecond)
        : new StaminaCost(double.IsFinite(seconds) ? seconds * pace.StaminaPerSecond : 0, 0, 0, double.PositiveInfinity);

    // The race's stamina side; null for a role that casts its attack, and while his is not read
    private static RaceStamina? StaminaNow(IGameSessionView session, in StaminaCost onHim) =>
        Swings(session) && Fighter.SwingSide.StaminaOf(session) is var (now, most, back) ? new RaceStamina(now, most, back, onHim) : null;

    // The chance that a bolt of hers or a strike of his lands on a kind: ACE's resist roll, or its evade roll
    private double LandsOn(IGameSessionView session, uint wcid, uint war, uint defence) => Swing(session, wcid) is { } swing ? swing.Choice?.Blow.Lands ?? 1 : KillRate.LandChance(war, defence);
}

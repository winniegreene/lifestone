using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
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

    // The chance that a bolt of hers or a strike of his lands on a kind: ACE's resist roll, or its evade roll
    private double LandsOn(IGameSessionView session, uint wcid, uint war, uint defence) => Swing(session, wcid) is { } swing ? swing.Choice?.Blow.Lands ?? 1 : KillRate.LandChance(war, defence);
}

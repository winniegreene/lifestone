using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>The fight of a role that swings (<see cref="RoleAttack.Swing"/>): docs/hazzard.md, "How he fights".</summary>
public sealed partial class FightScenario
{
    private readonly HashSet<string> _passedOver = new(StringComparer.Ordinal);

    private static bool Swings(IGameSessionView session) => session.State.Policy.Role.Attack == RoleAttack.Swing;

    /// <summary>True when the role casts nothing in the field, so <paramref name="what"/> is no part of its fight; the log names each once a fight.</summary>
    private bool OnlyACasterDoes(IGameSessionView session, string what)
    {
        if (session.State.Policy.Role.CastsInTheField)
        {
            return false;
        }

        if (_passedOver.Add(what))
        {
            _log.Info(LogCategory, $"role: {what}: passed over, as {session.State.Policy.Role.Title} casts nothing in the field");
        }

        return true;
    }
}

using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// Whether a character that fights with a weapon may put it away here to cast: the server holds no target of its attack, nothing attacked it a moment ago, and nothing that can attack it stands near. The buff pass asks before its
/// swap and while a caster is in the hand, and the autopilot asks the same before it ends a fight for a pass, so neither undoes what the other decided.
/// </summary>
public static class SwapQuiet
{
    /// <summary>Why the hands may not hold a caster here, or null when they may.</summary>
    /// <param name="session">The session.</param>
    /// <param name="now">The session clock's seconds.</param>
    public static string? Blocks(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state = session.State;
        if (SwingHold.Of(session).Held)
        {
            return "the server still holds the target of the last attack"; // a change of the combat mode would cancel it: Player_Combat.cs 737, 778 @95ef426d
        }

        var threats = ThreatBoard.For(session);
        if (now - threats.LastAttackAt < RebuffDriver.FightQuietSeconds)
        {
            return string.Create(CultureInfo.InvariantCulture, $"attacked {now - threats.LastAttackAt:0.#} s ago");
        }

        return state.Self.Position is { } here && RestBlockerRule.Read(state.Objects, in here, state.Self.Guid, VitalsKeeper.QuietMetres, 0f, out var guid, session.Live) != RestBlock.None
            ? string.Create(CultureInfo.InvariantCulture, $"{(state.Objects.TryGet(guid, out var o) ? o.Name : "a creature")} 0x{guid:X8} can attack within {VitalsKeeper.QuietMetres:0} m")
            : null;
    }
}

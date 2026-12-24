using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// The most that one hit of the creatures in front of him takes, worked out from their facts on his armour before the first hit lands. A small health needs it: his line must stand above a hit he has not seen yet.
/// </summary>
public sealed class HitsInFront
{
    /// <summary>The seconds one answer stands.</summary>
    private const double Seconds = 0.25;

    private readonly LiveFightLine _line = new();
    private double _at = double.NegativeInfinity;
    private double _largest;

    /// <summary>The largest hit of the hostile creatures within <see cref="FightScenario.SecondAttackerMetres"/> of him, 0 with none.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    public double Largest(IGameSessionView session, double clock)
    {
        if (clock - _at < Seconds)
        {
            return _largest;
        }

        (_at, _largest) = (clock, 0);
        var state = session.State;
        if (state.Self.Position is not { } here)
        {
            return 0;
        }

        var origin = here.ToGlobal();
        foreach (var o in state.Objects.All)
        {
            if (HostileCreatureFeed.IsHostile(o, state.Self.Guid) && session.Live.At(o) is { } at && at.ToGlobal().DistanceTo(origin) <= FightScenario.SecondAttackerMetres && CreatureFacts.All.Find(o.Weenie.WeenieClassId) is { } fact)
            {
                _largest = Math.Max(_largest, _line.DerivedOn(state, o.Weenie.WeenieClassId, o.Name ?? "creature", fact, clock).LargestHit);
            }
        }

        return _largest;
    }
}

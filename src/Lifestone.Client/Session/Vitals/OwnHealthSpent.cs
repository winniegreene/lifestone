using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Threat;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// The health a character turned into stamina itself, so that nothing takes that fall for a hit (docs/hazzard.md, "His stamina"). What reads how fast his health falls adds <see cref="Given"/>. What reads how low it is asks
/// <see cref="AsIf"/>.
/// </summary>
public sealed class OwnHealthSpent
{
    private static readonly ConditionalWeakTable<GameState, OwnHealthSpent> PerSession = [];
    private long _given;
    private uint _from; // his health when the cast in flight began
    private uint _takes; // what that cast will take
    private uint _upTo; // the health he had before he gave any; 0 with nothing given that counts still
    private uint _low; // what he had left
    private double _since = double.PositiveInfinity; // when the last cast of it began

    /// <summary>The session's count, made on first use.</summary>
    public static OwnHealthSpent Of(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetOrCreateValue(state);
    }

    /// <summary>All the health he gave so far this session. A cast in flight counts with what his health fell since it began: the server sends the health before the cast's line.</summary>
    /// <param name="health">His health now.</param>
    public long Given(uint health) => _given + InFlight(health);

    /// <summary>
    /// How low others brought him: his health, or what he had before he gave some of it, until that is healed. It is his health again once something attacked him, or once it fell further than he gave.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="health">His health now.</param>
    public uint AsIf(IGameSessionView session, uint health)
    {
        if (ThreatBoard.For(session).LastAttackAt >= _since)
        {
            _upTo = 0;
            return health;
        }

        var own = health + InFlight(health);
        _upTo = own >= _upTo || own < _low ? 0 : _upTo;
        return Math.Max(own, _upTo);
    }

    /// <summary>His health as <see cref="AsIf"/> says and its maximum, for a line that answers an attacker; false while they are unread.</summary>
    /// <param name="session">The session.</param>
    /// <param name="health">The health.</param>
    /// <param name="max">Its maximum.</param>
    public static bool TryLevels(IGameSessionView session, out uint health, out uint max)
    {
        ArgumentNullException.ThrowIfNull(session);
        var read = session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out health, out max);
        health = read ? Of(session.State).AsIf(session, health) : health;
        return read;
    }

    /// <summary>A cast that will take <paramref name="takes"/> is on its way.</summary>
    internal void Begins(uint health, uint takes, double now) => (_from, _takes, _since) = (health, takes, now);

    /// <summary>The cast in flight is over; it took <paramref name="took"/> health, 0 when it did not succeed.</summary>
    internal void Ends(uint took, uint health)
    {
        _takes = 0;
        if (took > 0)
        {
            (_given, _upTo, _low) = (_given + took, Math.Max(_upTo, health + took), health);
        }
    }

    /// <summary>The cast in flight is followed no more: what his health fell since it began is what it took.</summary>
    internal void Leaves(uint health) => Ends(InFlight(health), health);

    private uint InFlight(uint health) => _takes == 0 || health >= _from ? 0 : Math.Min(_from - health, _takes);
}

using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Threat;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// The health a character turned into stamina itself, so that nothing takes that fall for a hit (docs/hazzard.md, "His stamina"). What reads how fast his health falls adds <see cref="Given"/>. A line that breaks off what he does for low
/// health asks <see cref="TryLevels"/>, what weighs a fight asks <see cref="TryLeft"/>, and a count of how low others brought him asks <see cref="TryByOthers"/>.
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
    private bool _heals; // the move that gives him the health back still runs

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
    /// His health and its maximum for a line that breaks off what he does: while the move that gives it back runs and nothing attacked him, what he had before he gave some. With the move over or cut, what is left is what he has.
    /// </summary>
    public static bool TryLevels(IGameSessionView session, out uint health, out uint max)
    {
        var read = TryRead(session, out health, out max, out var own);
        health = read && own._heals ? own.ByOthers(session, health) : health;
        return read;
    }

    /// <summary>His health and its maximum for what weighs a fight: what he gave is gone. Only what a cast still on its way took already is added, since the race counts that cast itself (<see cref="StaminaSpell"/>).</summary>
    public static bool TryLeft(IGameSessionView session, out uint health, out uint max)
    {
        var read = TryRead(session, out health, out max, out var own);
        health += read ? own.InFlight(health) : 0;
        return read;
    }

    /// <summary>
    /// How low others brought him, and the maximum: his health, or what he had before he gave some of it, until that is healed. It is his health again once something attacked him, or once it fell further than he gave.
    /// </summary>
    public static bool TryByOthers(IGameSessionView session, out uint health, out uint max)
    {
        var read = TryRead(session, out health, out max, out var own);
        health = read ? own.ByOthers(session, health) : health;
        return read;
    }

    /// <summary>A cast that will take <paramref name="takes"/> is on its way.</summary>
    internal void Begins(uint health, uint takes, double now) => (_from, _takes, _since, _heals) = (health, takes, now, true);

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

    /// <summary>The move is over, healed or not.</summary>
    internal void Over() => _heals = false;

    private static bool TryRead(IGameSessionView session, out uint health, out uint max, out OwnHealthSpent own)
    {
        ArgumentNullException.ThrowIfNull(session);
        own = Of(session.State);
        return session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out health, out max);
    }

    private uint ByOthers(IGameSessionView session, uint health)
    {
        if (_upTo == 0 && _takes == 0)
        {
            return health;
        }

        if (ThreatBoard.For(session).LastAttackAt >= _since)
        {
            _upTo = 0;
            return health;
        }

        var own = health + InFlight(health);
        _upTo = own >= _upTo || own < _low ? 0 : _upTo;
        return Math.Max(own, _upTo);
    }

    private uint InFlight(uint health) => _takes == 0 || health >= _from ? 0 : Math.Min(_from - health, _takes);
}

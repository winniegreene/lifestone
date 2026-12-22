using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Use Koji's normal private tells. Only enchantments on Wren prove a round landed.</summary>
internal sealed class WrenBuffs
{
    private const double Hour = BuffBotRule.HourSeconds;
    private double _leadershipDue;
    private double _nextTell;
    private uint _workItem;
    private double _askedAt;
    private double _leadershipAt = double.NegativeInfinity;

    internal static bool InReach(GameState state) =>
        state.Self.Position is { } here && BuffBotRule.AtPost(here) &&
        BuffBotRule.FindBot(state, out var id) && state.Objects.TryGet(id, out var koji) &&
        koji.Position is { } there && System.Numerics.Vector3.Distance(here.Origin, there.Origin) <= BuffBotWire.ReachMetres;

    internal static bool Due(double now, double due, double told, double remaining) =>
        now >= due || (remaining <= 0 && now - told >= 30);

    internal ActionHandle? Leadership(IGameSessionView session, double now)
    {
        if (now < _nextTell || !InReach(session.State)) return null;
        var line = BuffBotWire.Leadership.Lines[0];
        var left = BuffBotRule.Remaining(line, session.State.Self.Qualities, session.Clock.Now);
        if (!Due(now, _leadershipDue, _leadershipAt, left)) return null;
        _leadershipAt = now;
        _leadershipDue = now + Hour;
        _nextTell = now + BuffBotRule.AnswerSeconds(BuffBotWire.Leadership);
        return session.Actions.Tell(BuffBotWire.Name, BuffBotWire.Leadership.Key, ActionSource.Automation);
    }

    internal bool Ready(IGameSessionView session, uint item, double now, BuffBotProfile profile, out ActionHandle? request)
    {
        request = null;
        if (!InReach(session.State)) return false;
        if (item == _workItem && profile.Lines.All(line =>
            BuffBotRule.Remaining(line, session.State.Self.Qualities, session.Clock.Now) > 30))
            return true;
        if (now < _nextTell || (item == _workItem && now - _askedAt < 30)) return false;
        _workItem = item;
        _askedAt = now;
        _nextTell = now + BuffBotRule.AnswerSeconds(profile);
        request = session.Actions.Tell(BuffBotWire.Name, profile.Key, ActionSource.Automation);
        return false;
    }
}

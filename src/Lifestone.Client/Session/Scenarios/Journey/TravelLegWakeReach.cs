using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The travel leg's guarded walk as a host of the wake rule (<see cref="WakeReachWalk"/>). <see cref="AttackerStopsWalk"/> reads it after the run past and
/// the as-they-come rule. A pull's fight-back takes only the group's members (<see cref="_fightOnly"/>); a reroute plans the walk again with no fight.
/// Not on the walk back of a retreat or on the run-only road. docs/session.md section 200.6.
/// </summary>
internal abstract partial class TravelLeg : IWakeReachHost
{
    private WakeReachWalk? _wake;

    /// <summary>The leg's wake rule, made at its first use.</summary>
    private WakeReachWalk Wake => _wake ??= new WakeReachWalk(this);

    IGameSessionView IWakeReachHost.Session => S;

    JourneyContext IWakeReachHost.Context => Context;

    CellFrame? IWakeReachHost.WhereSheStands() => WhereSheStands().At;

    bool IWakeReachHost.OnHer(uint guid) => HeardOnHer(guid); // heard attacking her; one a fight-back left for its distance may still sleep, so it is not counted awake

    float IWakeReachHost.OpeningReach(uint wcid, out string why) => Skirmish.OpeningReach(wcid, out why);

    int IWakeReachHost.Casts => Skirmish.Casts;

    int IWakeReachHost.Kills => FightBackKills;

    void IWakeReachHost.Log(string text) => Log(text);

    /// <summary>The start of a guarded walk (<see cref="BeginAwarenessLeg"/>): the rule's leg begins.</summary>
    private void BeginWakeLeg(string what) => Wake.Begin(what);

    /// <summary>The end of a guarded walk (<see cref="EndAwarenessLeg"/>, also when it fails): the rule's leg line.</summary>
    private void EndWakeLeg() => _wake?.End();

    /// <summary>The rule's frame (see the class): its stop's words, or null; a pull names the fight-back's set.</summary>
    private string? WakeReachStops()
    {
        var stop = Wake.Stops(_runRetreating);
        if (stop is not null && Wake.Stop == WakeStop.Pull && Wake.Pulling is { } group)
        {
            _fightOnly = [.. group.Members.Select(m => m.Guid)];
            _comeOnly = null;
        }

        return stop;
    }

    /// <summary>True when <paramref name="stopped"/> is the rule's reroute: the guarded walk plans the walk again with no fight.</summary>
    private bool TakeWakeReroute(string stopped) => _wake?.TakeReroute(stopped) == true;

    /// <summary>True when <paramref name="guid"/> is among the attackers the run past read this frame (<see cref="_runPresent"/>).</summary>
    private bool HeardOnHer(uint guid)
    {
        foreach (var p in _runPresent)
        {
            if (p.Guid == guid)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The pull's next target (<see cref="WakeReachWalk.PullTarget"/>), for the fight-back's pick when no attacker of the leg's own reads is to be fought.</summary>
    private bool PullWaker(Func<uint, bool>? skip, out uint guid, out string name, out double metres)
    {
        (guid, name, metres) = (0u, string.Empty, double.NaN);
        return _wake is { } wake && wake.PullTarget(skip, out guid, out name, out metres);
    }

    /// <summary>The pull's end with its fight-back (<see cref="WakeReachWalk.EndPull"/>).</summary>
    private void EndPull() => _wake?.EndPull();
}

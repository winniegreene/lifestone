using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The quest steps' walk (<see cref="TravelFightingBack"/>) as a host of the wake rule (<see cref="WakeReachWalk"/>). <see cref="AttackerStopsWalk"/> reads it
/// after the walk's own attacker rule. A pull is its own fight (<see cref="PullFight"/>); a reroute walks the same walk again, not counted toward
/// <see cref="Skirmish.FightBackCap"/>. A quest task runs in the trip state, so the rule reads the guard's race through <see cref="JourneyFacts.WakeRace"/>.
/// docs/session.md section 200.6.
/// </summary>
public abstract partial class QuestStepLeg : IWakeReachHost
{
    private WakeReachWalk? _wake;

    /// <summary>The steps' wake rule, made at its first use.</summary>
    private WakeReachWalk Wake => _wake ??= new WakeReachWalk(this);

    IGameSessionView IWakeReachHost.Session => S;

    JourneyContext IWakeReachHost.Context => Context;

    /// <summary>Her body as the client draws it when the host gives one and she is present, else the server's last position (the travel stations' one world picture, <c>TravelLeg.WhereSheStands</c>).</summary>
    CellFrame? IWakeReachHost.WhereSheStands() =>
        S.State.Self.Travel == SelfTravel.Present && (Context.Runners as IJourneyWalks)?.BodyPosition(Context) is { } body ? body : S.State.Self.Position;

    bool IWakeReachHost.OnHer(uint guid) => HeardAttacking(guid); // a creature the skirmish left for its distance may still sleep, so it is not counted awake

    float IWakeReachHost.OpeningReach(uint wcid, out string why) => Skirmish.OpeningReach(wcid, out why);

    int IWakeReachHost.Casts => Casts;

    int IWakeReachHost.Kills => Kills;

    void IWakeReachHost.Log(string text) => Log(text);

    void IWakeReachHost.Say(string sentence) => Say(sentence);

    /// <summary>True when a creature of <paramref name="guid"/>'s name is heard attacking her within <see cref="HostileReach.HeardSeconds"/> (the steps' attack list is by name, as the server's notices name an attacker).</summary>
    private bool HeardAttacking(uint guid) =>
        S.State.Objects.TryGet(guid, out var o) && o.Name is { } name && _attackers.TryGetValue(name, out var heard) && S.Clock.Now - heard.When <= HostileReach.HeardSeconds;

    /// <summary>The rule's frame for the walk (after the walk's own attacker rule): its stop's words, or null.</summary>
    private string? WakeStops() => Wake.Stops(retreating: false);

    /// <summary>The pull's next target for <see cref="NextToFight"/> once no attacker of the steps' own list is to be fought: the rule's (<see cref="WakeReachWalk.PullTarget"/>), the ones the skirmish left or passed set aside.</summary>
    private uint PullTargetNow() => _wake is { Pulling: not null } wake && wake.PullTarget(PassedBy, out var guid, out _, out _) ? guid : 0;

    /// <summary>True when <paramref name="guid"/> is of the group pulled now (the target line's words).</summary>
    private bool PulledNow(uint guid) => _wake?.IsPullMember(guid) == true;

    /// <summary>
    /// The pull's fight (see the class): the hands and the stance to fight in, the skirmish, and then peace; the pull's end line however it ends. A way out the skirmish set due ends the step by name, as in a kill.
    /// </summary>
    private IEnumerable<ActionHandle?> PullFight()
    {
        if (_wake?.Pulling is null)
        {
            yield break;
        }

        _killing++; // the walk's attacker rule and the wake rule stand down inside a fight, as in a kill
        try
        {
            foreach (var h in ReadyToFight()) { yield return h; }

            (_killWcid, _victim, _armed) = (0, null, 0);
            (_retreatWhy, _retreatDetail) = (null, string.Empty);
            foreach (var h in Skirmish.Run(SkirmishLeg, retreating: false, TravelLeg.NoReserveWords)) { yield return h; }

            if (_retreatWhy is { } why)
            {
                Require(Verify(false, $"kill: the skirmish's way out is due in the pull (why={why}): {_retreatDetail}"), KillFailure(why));
            }
        }
        finally
        {
            _killing--;
            _wake?.EndPull();
        }

        foreach (var h in LootSlain()) { yield return h; }

        foreach (var h in PeaceMode()) { yield return h; }
    }
}

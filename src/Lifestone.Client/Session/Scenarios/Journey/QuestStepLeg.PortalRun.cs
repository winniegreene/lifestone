using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The portal run on the quest steps' walk (<c>--walk-portal-run</c>; docs/session.md section 196.6): a walk up to a use that moves her (a use step with a place, <see cref="ApproachToUse"/>) asks the one read
/// (<see cref="PortalRun"/>) before it stops for an attacker (<see cref="AttackerStopsWalk"/>) and before the wake rule pulls (<see cref="IWakeReachHost.RunsIntoPortal"/>). The quest's own hunt, its trap plates and its
/// kills do not ask it.
/// </summary>
public abstract partial class QuestStepLeg
{
    private readonly PortalRun _portalRun = new();
    private string? _useMovesHer;

    /// <summary>The approach to <paramref name="thing"/> for its use; with <paramref name="movesHer"/> (the use takes her to the step's place), its walk ends at a portal she uses next.</summary>
    /// <param name="thing">The thing.</param>
    /// <param name="found">Given its guid.</param>
    /// <param name="movesHer">True when the use moves her.</param>
    protected IEnumerable<ActionHandle?> ApproachToUse(QuestThing thing, Action<uint> found, bool movesHer)
    {
        ArgumentNullException.ThrowIfNull(thing);
        _useMovesHer = movesHer ? thing.Name : null;
        try
        {
            foreach (var h in Approach(thing, found))
            {
                yield return h;
            }
        }
        finally
        {
            _useMovesHer = null;
        }
    }

    /// <summary>The start of a quest walk to <paramref name="request"/>'s point: it ends at a portal she uses next when the approach is for a use that moves her.</summary>
    private void BeginPortalRun(TravelRequest request)
    {
        var p = request.Destination.Location.Position;
        _portalRun.Begin(_useMovesHer is { } use ? new PortalGoal("use:" + use, use, Autopilot.AutopilotPlain.PortalWords(use), p.CellId, p.Local) : null, S.State.Objects.WalkAwareness, S.Clock.Now);
    }

    /// <summary>True when the stop in <paramref name="instead"/> is not made, as the walk's portal ends the chase (<see cref="PortalRun.Asks"/>); the HUD is told once a walk, naming <paramref name="after"/> (0: none).</summary>
    private bool RunsIntoPortal(string kind, string instead, uint after = 0)
    {
        if (!_portalRun.Asks(kind, instead, S.State.Objects.WalkAwareness, HerPlanar(), S.Clock.Now, Log, out var read))
        {
            return false;
        }

        if (after != 0 && read is { Goal: { } goal, Metres: { } metres } && S.State.Objects.TryGet(after, out var o) && o.Name is { } name && _portalRun.TellsNow())
        {
            Say(Autopilot.AutopilotPlain.RunsIntoPortal(goal.Plain, name, 1, alike: true, metres));
        }

        return true;
    }

    bool IWakeReachHost.RunsIntoPortal(string kind, string instead) => RunsIntoPortal(kind, instead);

    /// <summary>Where the client draws her, planar global metres, or null.</summary>
    private Vector2? HerPlanar()
    {
        if (((IWakeReachHost)this).WhereSheStands() is not { } at)
        {
            return null;
        }

        var g = at.ToGlobal();
        return new Vector2((float)g.X, (float)g.Y);
    }
}

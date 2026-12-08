using System.Numerics;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The portal run on a travel leg (<c>--walk-portal-run</c>, on by default; docs/session.md section 196.6): every place of the leg that decides to stop and fight, or to fight on, asks the one read (<see cref="PortalRun"/>) through
/// <see cref="RunsIntoPortal"/>, and a fight-back under way asks it before each cast (<see cref="PortalEndsFight"/>). The safety lines, the vitals guard's race, the survival layer's leave and the retreat do not ask it: they stand.
/// </summary>
internal abstract partial class TravelLeg
{
    private readonly PortalRun _portalRun = new();

    /// <summary>A walk, or a stand at a door, begins that ends at <paramref name="goal"/> (null: at no portal she uses next).</summary>
    /// <param name="goal">The portal, or null.</param>
    /// <param name="walks">True when a walk will publish its route (<see cref="PortalRun.Begin"/>).</param>
    protected void BeginPortalRun(PortalGoal? goal, bool walks = true) => _portalRun.Begin(goal, S.State.Objects.WalkAwareness, S.Clock.Now, walks);

    protected void EndPortalRun() => _portalRun.End();

    /// <summary>The goal of a walk to <paramref name="portal"/>: the walk's goal at <paramref name="cell"/> and <paramref name="at"/>, and the portal named for the HUD by <paramref name="place"/>, else by its own name.</summary>
    internal static PortalGoal PortalGoalOf(RungPortal portal, uint cell, Vector3 at, string? place = null) =>
        new(portal.Key, portal.Name, Autopilot.AutopilotPlain.PortalWords(place ?? portal.Name), cell, at);

    /// <summary>True when the stop to fight in <paramref name="instead"/> is not made, as the walk's portal ends the chase (<see cref="PortalRun.Asks"/>); the HUD is told once a walk.</summary>
    /// <param name="kind">The decision's key: each is said once a walk.</param>
    /// <param name="instead">The stop's words.</param>
    /// <param name="after">The creatures it would stop for (the HUD's count), or null.</param>
    protected bool RunsIntoPortal(string kind, string instead, IReadOnlyCollection<uint>? after = null)
    {
        if (!_portalRun.Asks(kind, instead, S.State.Objects.WalkAwareness, HerPlanar(), S.Clock.Now, Log, out var read))
        {
            return false;
        }

        TellPortalRun(in read, after);
        return true;
    }

    /// <summary>Asked by the skirmish before each cast: the words that end the fight-back under way (<see cref="PortalRun.EndsFight"/>), or null.</summary>
    private string? PortalEndsFight()
    {
        if (_portalRun.EndsFight(Skirmish.FoughtBack, S.State.Objects.WalkAwareness, HerPlanar(), S.Clock.Now, Log, out var read) is not { } ends)
        {
            return null;
        }

        TellPortalRun(in read, OnHerNow());
        return ends;
    }

    /// <summary>The attackers the run past reads on her now.</summary>
    protected uint[] OnHerNow() => Present() ? [.. _runPresent.Select(p => p.Guid)] : [];

    /// <summary>The HUD's sentence, once a walk, when creatures are after her: the portal, the nearest by name and the count, the metres left, all read now.</summary>
    private void TellPortalRun(in PortalRunRead read, IReadOnlyCollection<uint>? after)
    {
        if (read.Goal is not { } goal || read.Metres is not { } metres || after is not { Count: > 0 } || HerPlanar() is not { } her)
        {
            return;
        }

        var named = new List<(string Name, float Metres)>();
        foreach (var guid in after)
        {
            if (S.State.Objects.TryGet(guid, out var o) && o.Name is { } name && o.Position is { } at)
            {
                var g = at.ToGlobal();
                named.Add((name, Vector2.Distance(her, new Vector2((float)g.X, (float)g.Y))));
            }
        }

        if (named.Count == 0 || !_portalRun.TellsNow())
        {
            return;
        }

        named.Sort((a, b) => a.Metres.CompareTo(b.Metres));
        SayMove(Autopilot.AutopilotPlain.RunsIntoPortal(goal.Plain, named[0].Name, named.Count, named.TrueForAll(x => string.Equals(x.Name, named[0].Name, StringComparison.Ordinal)), metres));
    }
}

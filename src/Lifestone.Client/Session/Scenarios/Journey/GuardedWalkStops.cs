using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The stops of one guarded walk and the way it had left at each, for <see cref="Skirmish.OnWalk"/>. A travel leg's walk and a quest's
/// both keep theirs here (docs/session.md, "How the walk stops measure the ground gained").
/// </summary>
internal sealed class GuardedWalkStops
{
    private readonly List<WalkStop> _stops = [];
    private NavPath? _plan; // the walk's last complete plan in rooms: a leg that ends takes its own off the board
    private bool _planned; // a plan came since the last stop

    /// <summary>The stops so far, first first.</summary>
    public IReadOnlyList<WalkStop> All => _stops;

    /// <summary>A new walk: it has made no stop and has no plan yet.</summary>
    public void Begin()
    {
        _stops.Clear();
        (_plan, _planned) = (null, false);
    }

    /// <summary>Each frame of the walk, while its leg still shows its plan.</summary>
    /// <param name="route">The plan it shows (<see cref="WalkAwareness.Route"/>), or null.</param>
    /// <param name="goal">The walk's goal.</param>
    public void Watch(NavPath? route, CellPosition goal)
    {
        if (LandDefs.IsOutdoorCell(goal.CellId) || route is not { Status: NavPathStatus.Found, Waypoints.Count: > 0 } || ReferenceEquals(route, _plan))
        {
            return;
        }

        if (_plan is null && LeftInRooms(route, route.Waypoints[0].At, goal) is { } whole)
        {
            // she walks only on a plan, so every stop before the walk's first one was made where it starts
            for (var i = 0; i < _stops.Count; i++)
            {
                _stops[i] = _stops[i] with { RouteMetres = whole };
            }
        }

        (_plan, _planned) = (route, true);
    }

    /// <summary>
    /// The metres left at a new stop, or null when no way is known. The land graph has no rooms, so inside a dungeon they are the rest of the walk's own plan.
    /// </summary>
    /// <param name="her">Where she stands.</param>
    /// <param name="goal">The walk's goal.</param>
    public double? RouteLeft(CellFrame her, CellPosition goal)
    {
        if (LandDefs.IsOutdoorCell(goal.CellId))
        {
            var (h, g) = (her.ToGlobal(), new CellFrame(goal.CellId, new AcFrame(goal.Local, Quaternion.Identity)).ToGlobal());
            return WalkStops.RouteLeft(LandGraph.Routes, her.CellId, new((float)h.X, (float)h.Y), goal.CellId, new((float)g.X, (float)g.Y));
        }

        var walked = _planned;
        _planned = false;
        // attacked again before the next plan came, and drawn off the old one by the fight: she has not walked since the last stop
        return LeftInRooms(_plan, her, goal) ?? (walked || _stops.Count == 0 ? null : _stops[^1].RouteMetres);
    }

    /// <summary>A stop is over: how far she stood from the goal when it began, and what its fight did.</summary>
    public void Add(double metres, int casts, int kills, double? routeLeft) => _stops.Add(new WalkStop(metres, casts, kills, routeLeft));

    /// <summary>
    /// The rest of <paramref name="path"/> from <paramref name="here"/>, or null when it does not lead to <paramref name="goal"/> through the rooms of one dungeon or she stands off it.
    /// It is measured in all three directions: a landing above her floor is no shortcut.
    /// </summary>
    internal static double? LeftInRooms(NavPath? path, CellFrame here, CellPosition goal)
    {
        if (path is not { Status: NavPathStatus.Found, Waypoints.Count: >= 2 }
            || LandDefs.IsOutdoorCell(here.CellId) || LandDefs.IsOutdoorCell(goal.CellId)
            || here.CellId >> 16 != goal.CellId >> 16)
        {
            return null;
        }

        var points = path.Waypoints;
        var end = points[^1].At;
        if (end.CellId != goal.CellId || Vector3.Distance(end.Origin, goal.Local) > PortalRun.RouteEndMetres)
        {
            return null;
        }

        var nearest = float.PositiveInfinity;
        double after = 0, left = 0;
        for (var i = points.Count - 1; i > 0; i--)
        {
            var a = points[i - 1].At;
            if (a.CellId >> 16 != here.CellId >> 16 || LandDefs.IsOutdoorCell(a.CellId))
            {
                return null;
            }

            var b = points[i].At.Origin;
            var segment = b - a.Origin;
            var length = segment.Length();
            if (length == 0)
            {
                continue;
            }

            var t = Math.Clamp(Vector3.Dot(here.Origin - a.Origin, segment) / segment.LengthSquared(), 0, 1);
            var distance = Vector3.Distance(here.Origin, a.Origin + (t * segment));
            if (distance <= nearest)
            {
                nearest = distance;
                left = distance + after + ((1 - t) * length);
            }

            after += length;
        }

        return nearest <= NavRunner.OffRouteMetres ? left : null;
    }
}

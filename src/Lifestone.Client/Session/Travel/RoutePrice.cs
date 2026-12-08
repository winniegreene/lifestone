using System.Globalization;
using System.Numerics;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Travel;

/// <summary>
/// What the travel file knows of one route's cost: the metres it walks and runs, the portals it crosses, and the outdoor encounter cells its path comes near. It also reads how near the route's path comes to a place. docs/session.md
/// section 151.4.
/// </summary>
public sealed class RoutePrice
{
    private readonly List<Leg> _legs;

    private RoutePrice(string route, double metres, int hops, int dangerCells, List<Leg> legs)
    {
        Route = route;
        Metres = metres;
        Hops = hops;
        DangerCells = dangerCells;
        _legs = legs;
    }

    /// <summary>The route's key.</summary>
    public string Route { get; }

    /// <summary>The travel file's straight lines: each step's walk to its portal, a walk join's own walk, and the run to the entry.</summary>
    public double Metres { get; }

    /// <summary>The portals it crosses (a walk join is no crossing).</summary>
    public int Hops { get; }

    /// <summary>
    /// The encounter cells (<see cref="TravelRoutes.DangerCells"/>) whose disc (<see cref="TravelDangerTable.ClearMetres"/>) its outdoor legs enter, counting a table only up to its highest creature level, the rule of a run's via points
    /// (<see cref="TravelViaPlan.BelowLevel"/>).
    /// </summary>
    public int DangerCells { get; }

    /// <summary>Prices <paramref name="route"/> for a climber of <paramref name="level"/>: the via points of a run walk only below their level, as the run does.</summary>
    /// <param name="routes">The travel file.</param>
    /// <param name="route">The route.</param>
    /// <param name="level">Her level.</param>
    public static RoutePrice Of(TravelRoutes routes, TravelRoute route, int level)
    {
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(route);
        var legs = new List<Leg>();
        var chain = new List<Point>();
        if (string.Equals(route.Start, routes.StartPlace, StringComparison.Ordinal))
        {
            chain.Add(new Point(routes.StartLifestone.Cell, routes.StartLifestone.Origin));
        }

        var metres = 0.0;
        foreach (var step in route.Steps)
        {
            var edge = step.Edge;
            metres += step.WalkMetres ?? 0;
            foreach (var via in edge.WalkIn ?? [])
            {
                chain.Add(new Point(via.Cell, via.Origin));
            }

            chain.Add(new Point(edge.Cell, edge.Origin));
            if (edge.Walk)
            {
                var from = new Point(edge.Cell, edge.Origin);
                var to = new Point(edge.DestCell, edge.DestOrigin);
                metres += Leg.Between(from, to) is { } walk ? Vector2.Distance(walk.A, walk.B) : 0;
                chain.Add(to);
            }
            else
            {
                Close(chain, legs);
                chain.Add(new Point(edge.DestCell, edge.DestOrigin)); // the portal's drop: the next walk starts there
            }

            foreach (var via in edge.WalkOut ?? [])
            {
                chain.Add(new Point(via.Cell, via.Origin));
            }
        }

        if (route.Run is { } run)
        {
            metres += run.Metres;
            if (run.Via is { } plan && level < plan.BelowLevel)
            {
                chain.AddRange(plan.Points.Select(v => new Point(v.Cell, v.Origin)));
            }

            chain.Add(new Point(run.EntryCell, run.EntryOrigin));
        }

        Close(chain, legs);
        var near = new HashSet<TravelDangerCell>();
        foreach (var table in routes.DangerCells.Where(t => level <= t.MaxLevel))
        {
            foreach (var cell in table.Cells)
            {
                if (legs.Any(l => l.World && Leg.DistanceTo(cell.Global, l) <= table.ClearMetres))
                {
                    near.Add(cell);
                }
            }
        }

        return new RoutePrice(route.Key, metres, route.Steps.Count(s => !s.Edge.Walk), near.Count, legs);
    }

    /// <summary>
    /// How near, in horizontal metres, the route's path comes to a place: its legs as straight lines, an outdoor place against the outdoor legs and a building's in its landblock, an indoor place against the legs inside its landblock.
    /// Null when no leg is in the place's frame (the route never walks there).
    /// </summary>
    /// <param name="cell">The place's cell.</param>
    /// <param name="origin">The place's point in its landblock.</param>
    public double? NearestMetres(uint cell, Vector3 origin)
    {
        var place = new Point(cell, origin);
        double? nearest = null;
        foreach (var leg in _legs)
        {
            var same = leg.World
                ? !place.Indoor || leg.LandblockA == place.Landblock || leg.LandblockB == place.Landblock
                : place.Indoor && leg.LandblockA == place.Landblock;
            if (same)
            {
                var d = Leg.DistanceTo(place.Global, leg);
                nearest = nearest is { } n ? Math.Min(n, d) : d;
            }
        }

        return nearest;
    }

    /// <summary>True when this route is no dearer than <paramref name="other"/> on any count (metres, hops, danger cells) and cheaper on one.</summary>
    /// <param name="other">The other route's price.</param>
    public bool CheaperThan(RoutePrice other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Metres <= other.Metres && Hops <= other.Hops && DangerCells <= other.DangerCells && (Metres < other.Metres || Hops < other.Hops || DangerCells < other.DangerCells);
    }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Route} ({Metres:0} m, {Hops} portal(s), {DangerCells} danger cell(s))");

    private static void Close(List<Point> chain, List<Leg> legs)
    {
        for (var i = 1; i < chain.Count; i++)
        {
            if (Leg.Between(chain[i - 1], chain[i]) is { } leg)
            {
                legs.Add(leg);
            }
        }

        chain.Clear();
    }

    /// <summary>A point of a route: its cell's landblock, whether the cell is an EnvCell, and its global metres (the landblock's index times 192 plus the local point).</summary>
    private readonly record struct Point(uint Cell, Vector3 Origin)
    {
        public ushort Landblock => (ushort)(Cell >> 16);

        public bool Indoor => LandDefs.IsEnvCell(Cell);

        public Vector2 Global => new(((Cell >> 24) * 192f) + Origin.X, (((Cell >> 16) & 0xFF) * 192f) + Origin.Y);
    }

    /// <summary>
    /// One straight walk between two points. A walk with an outdoor end is in the world's frame: its indoor end, if any, is a building's, which shares its landblock's frame. A walk between two EnvCells stays in their landblock.
    /// </summary>
    private readonly record struct Leg(Vector2 A, Vector2 B, bool World, ushort LandblockA, ushort LandblockB)
    {
        /// <summary>The walk between two points, or null when they are EnvCells of two landblocks (no shared frame).</summary>
        public static Leg? Between(Point a, Point b) =>
            !a.Indoor || !b.Indoor ? new Leg(a.Global, b.Global, true, a.Landblock, b.Landblock)
            : a.Landblock == b.Landblock ? new Leg(a.Global, b.Global, false, a.Landblock, b.Landblock)
            : null;

        public static double DistanceTo(Vector2 p, Leg leg)
        {
            var ab = leg.B - leg.A;
            var length = ab.LengthSquared();
            var t = length <= 0 ? 0f : Math.Clamp(Vector2.Dot(p - leg.A, ab) / length, 0f, 1f);
            return Vector2.Distance(p, leg.A + (ab * t));
        }
    }
}

using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// A ground's walk, to draw over its dungeon's picture (docs/dungeon-maps.md, "The walk on the picture"): the legs she walks, the places
/// they end, and what she keeps out of. Derived from the dats: it stays in the cache.
/// </summary>
/// <param name="Name">The ground's name.</param>
/// <param name="Legs">The legs, in the order she walks them.</param>
/// <param name="Stops">Where the legs end.</param>
/// <param name="NoGo">The cells no leg may enter.</param>
/// <param name="Avoid">The boxes her routes keep out of.</param>
/// <param name="Notes">What could not be drawn, each by name.</param>
public sealed record MapWalk(string Name, IReadOnlyList<MapWalkLeg> Legs, IReadOnlyList<MapWalkStop> Stops, IReadOnlyList<uint> NoGo, IReadOnlyList<MapWalkBox> Avoid, IReadOnlyList<string> Notes)
{
    /// <summary>What a generated ground's pack rule cut (<c>AutoGround.PackCuts</c>), each with its reason; null for a ground that was not generated, or whose cuts were not read.</summary>
    public IReadOnlyList<MapWalkCut>? Cuts { get; init; }

    /// <summary>The cut tour cells a waypoint of the tour's legs lies in: she is not to stop there, and still walks through.</summary>
    public IReadOnlyList<uint> CutCellsOnTheTour
    {
        get
        {
            var walked = Legs.Where(l => l.Kind is MapWalkKind.Tour or MapWalkKind.TourAgain).SelectMany(l => l.Track).Select(p => p.Cell).ToHashSet();
            return [.. (Cuts ?? []).Where(c => c.Kind == MapWalkKind.Tour && walked.Contains(c.Cell)).Select(c => c.Cell)];
        }
    }

    /// <summary>The first tour leg's metres: the walk from the arrival to the first stop reached, which no later round walks again.</summary>
    public float TourInMetres => Legs.FirstOrDefault(l => l.Kind == MapWalkKind.Tour)?.Metres ?? 0f;

    /// <summary>A round's metres: the tour's legs after the first, and the last stop back to the first.</summary>
    public float TourRoundMetres => Legs.Where(l => l.Kind == MapWalkKind.Tour).Skip(1).Sum(l => l.Metres) + Legs.Where(l => l.Kind == MapWalkKind.TourAgain).Sum(l => l.Metres);
}

/// <summary>A tour cell a generated ground's pack rule cut, or the ranked hold spot it dropped.</summary>
/// <param name="Kind"><see cref="MapWalkKind.Tour"/> for a tour cell, <see cref="MapWalkKind.Hold"/> for the hold spot.</param>
/// <param name="Cell">The cell.</param>
/// <param name="Point">The hold spot's point, landblock-local; null for a tour cell, which is cut whole.</param>
/// <param name="Reason">Why, in the generator's words.</param>
public sealed record MapWalkCut(MapWalkKind Kind, uint Cell, Vector3? Point, string Reason);

/// <summary>What a leg of a <see cref="MapWalk"/> is for.</summary>
public enum MapWalkKind
{
    /// <summary>A leg of the tour.</summary>
    Tour,

    /// <summary>The tour's last stop back to its first.</summary>
    TourAgain,

    /// <summary>The arrival to a hold spot.</summary>
    Hold,

    /// <summary>The arrival to the way out.</summary>
    Out,
}

/// <summary>One leg: the room graph's route, from where she stands to the leg's goal.</summary>
/// <param name="Kind">What the leg is for.</param>
/// <param name="Order">Its number among its kind, from 1.</param>
/// <param name="Track">The start, the route's waypoints and the goal, landblock-local.</param>
/// <param name="Metres">The track's length.</param>
/// <param name="Jumps">The jumps on it.</param>
public sealed record MapWalkLeg(MapWalkKind Kind, int Order, IReadOnlyList<MapWalkPoint> Track, float Metres, int Jumps);

/// <summary>A point of a leg, with the cell it lies in.</summary>
public readonly record struct MapWalkPoint(uint Cell, Vector3 Point);

/// <summary>Where a leg ends.</summary>
/// <param name="Kind">The kind of the leg that ends here.</param>
/// <param name="Label">The mark's text (a tour stop's number).</param>
/// <param name="Cell">Its cell.</param>
/// <param name="Point">The point, landblock-local.</param>
/// <param name="Title">What the pointer reads on it.</param>
/// <param name="Reached">False when the room graph has no walk to it.</param>
public sealed record MapWalkStop(MapWalkKind Kind, string Label, uint Cell, Vector3 Point, string Title, bool Reached);

/// <summary>A box her routes keep out of.</summary>
public sealed record MapWalkBox(string Name, Vector3 Min, Vector3 Max);

/// <summary>Builds a ground's <see cref="MapWalk"/> from its profile and its room graphs.</summary>
public static class GroundWalkPicture
{
    /// <summary>
    /// The walk of <paramref name="ground"/>: its tour list in order from the arrival, each leg from the stop before it, and the last stop back to the first;
    /// the arrival to each hold spot; the arrival to the exit. Each leg is the route the runner is given (<see cref="RoomGraph.Plan(uint, Vector3, uint, Vector3)"/>),
    /// not a body's track. In the game the tour's order is the fight's own (<c>GroundTour</c> rests a stop whose slots are dead), so the list's order is the walk with
    /// every stop due.
    /// </summary>
    /// <param name="ground">The profile.</param>
    /// <param name="graph">Its room graph (<see cref="GroundRooms.GraphOf"/>).</param>
    /// <param name="legGraph">Its graph for a leg to the exit (<see cref="GroundRooms.LegGraphOf"/>).</param>
    /// <param name="cuts">What a generated ground's pack rule cut, or null. When the profile still walks to or holds at a cut cell, the cuts are another profile's: none is drawn, and the notes say so.</param>
    public static MapWalk Of(HuntingGround ground, RoomGraph graph, RoomGraph legGraph, IReadOnlyList<MapWalkCut>? cuts = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(legGraph);
        var legs = new List<MapWalkLeg>();
        var stops = new List<MapWalkStop>();
        var notes = new List<string>();
        var arrival = new MapWalkPoint(ground.Arrival.Cell, ground.Arrival.Origin);

        var here = arrival;
        MapWalkPoint? first = null;
        var order = 0;
        foreach (var cell in ground.Tour.Distinct())
        {
            if (graph.RoomFrame(cell) is not { } room)
            {
                notes.Add(Invariant($"tour cell 0x{cell:X8} is no room of the ground's graph"));
                continue;
            }

            order++;
            var goal = new MapWalkPoint(cell, room.Origin);
            var leg = Leg(graph, MapWalkKind.Tour, order, here, goal);
            stops.Add(new MapWalkStop(MapWalkKind.Tour, order.ToString(CultureInfo.InvariantCulture), cell, goal.Point, Invariant($"tour stop {order}: 0x{cell:X8}") + (leg is null ? Invariant($", no walk from 0x{here.Cell:X8}") : Invariant($", {leg.Metres:0} m from {(order == 1 ? "the arrival" : "stop " + (order - 1).ToString(CultureInfo.InvariantCulture))}{JumpNote(leg)}")), leg is not null));
            if (leg is null)
            {
                notes.Add(Invariant($"no walk from 0x{here.Cell:X8} to tour stop {order} (0x{cell:X8})"));
                continue; // the next leg starts where she still stands
            }

            legs.Add(leg);
            first ??= goal;
            here = goal;
        }

        if (first is { } start && here != start && Leg(graph, MapWalkKind.TourAgain, 1, here, start) is { } again)
        {
            legs.Add(again);
        }

        for (var i = 0; i < ground.HoldSpots.Count; i++)
        {
            var spot = ground.HoldSpots[i];
            var goal = new MapWalkPoint(spot.Cell, spot.Point);
            var leg = Leg(graph, MapWalkKind.Hold, i + 1, arrival, goal);
            stops.Add(new MapWalkStop(MapWalkKind.Hold, "H", spot.Cell, spot.Point, Invariant($"hold spot {i + 1}: 0x{spot.Cell:X8}") + (leg is null ? ", no walk from the arrival" : Invariant($", {leg.Metres:0} m from the arrival{JumpNote(leg)}")), leg is not null));
            if (leg is not null)
            {
                legs.Add(leg);
            }
            else
            {
                notes.Add(Invariant($"no walk from the arrival to hold spot {i + 1} (0x{spot.Cell:X8})"));
            }
        }

        if (ground.Exit is { Origin: { } exitAt } exit)
        {
            var goal = new MapWalkPoint(exit.Cell, exitAt);
            var leg = Leg(legGraph, MapWalkKind.Out, 1, arrival, goal);
            stops.Add(new MapWalkStop(MapWalkKind.Out, "X", exit.Cell, exitAt, Invariant($"the way out she walks to: 0x{exit.Cell:X8}") + (leg is null ? ", no walk from the arrival" : Invariant($", {leg.Metres:0} m from the arrival{JumpNote(leg)}")), leg is not null));
            if (leg is not null)
            {
                legs.Add(leg);
            }
            else
            {
                notes.Add(Invariant($"no walk from the arrival to the exit (0x{exit.Cell:X8})"));
            }
        }

        if (cuts?.FirstOrDefault(c => c.Kind == MapWalkKind.Hold ? ground.HoldSpots.Any(h => h.Cell == c.Cell) : ground.Tour.Contains(c.Cell)) is { } kept)
        {
            notes.Add(Invariant($"the pack rule's cuts: 0x{kept.Cell:X8} is cut and is a {(kept.Kind == MapWalkKind.Hold ? "hold spot" : "tour stop")} of the profile, so the cuts are another profile's"));
            cuts = null;
        }

        return new MapWalk(ground.Name, legs, stops, ground.NoGo.Cells, [.. ground.AvoidRegions.Select(r => new MapWalkBox(r.Name, r.Min, r.Max))], notes) { Cuts = cuts };
    }

    private static string JumpNote(MapWalkLeg leg) => leg.Jumps == 0 ? string.Empty : Invariant($", {leg.Jumps} jump{(leg.Jumps == 1 ? string.Empty : "s")}");

    private static MapWalkLeg? Leg(RoomGraph graph, MapWalkKind kind, int order, MapWalkPoint from, MapWalkPoint to)
    {
        if (graph.Plan(from.Cell, from.Point, to.Cell, to.Point) is not { } route)
        {
            return null;
        }

        var track = new List<MapWalkPoint>(route.Waypoints.Count + 2) { from };
        track.AddRange(route.Waypoints.Select(w => new MapWalkPoint(w.CellId, w.Origin)));
        track.Add(to);
        var metres = 0f;
        for (var i = 1; i < track.Count; i++)
        {
            metres += Vector3.Distance(track[i - 1].Point, track[i].Point);
        }

        return new MapWalkLeg(kind, order, track, metres, route.Jumps.Count);
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

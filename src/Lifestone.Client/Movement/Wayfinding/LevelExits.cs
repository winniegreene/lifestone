using System.Numerics;
using Lifestone.Client.Movement.Routes;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// The ways in over the rim of a level portal that leads outside: a hole in the land whose cell's floors run down from its edge. The Olthoi tunnels' building 0x01004031 (0x18B4, 0x7F8F and others) opens through one
/// level polygon 13 by 12 m at 2.2 m over the cell's origin; its cell 0x18B40101 is a bowl of 14 floors (normal Z 0.70 to 0.91) from the rim down to a hole onto the ramp 0x18B40100, and a body walks up the mound's shell, over the
/// rim and down into the bowl both ways (the physics, on the dats). A doorway is upright, so neither the room graph's exits nor the tile's lanes had this way. The tile's lane (<see cref="NavTileBuilder"/>, by
/// <see cref="LaneStairs"/> down the shell) and the room graph's exit (<see cref="RoomGraph.ExitsToOutside"/>, over the cell's floor) are cut at the same points, so they join (<see cref="RoomGraph.TryExit(NavDoorwayLane, out RoomExit)"/>).
/// Not retail: Lifestone's own planner rule; the physics confirms every walk.
/// </summary>
public static class LevelExits
{
    /// <summary>How many ways over the rim are tried, evenly round the hole's centre.</summary>
    public const int Directions = 8;

    /// <summary>How far inside the rim a way's sill lies, in metres: over the cell's floor, a body's radius and a margin in from the edge.</summary>
    public const float InsetMetres = 0.5f;

    /// <summary>The smallest normal Z (of either sign) of a level portal: a polygon that lies flat.</summary>
    public const float LevelNormalZ = 0.99f;

    /// <summary>
    /// The ways over the rim of a level polygon (<paramref name="corners"/>, landblock-local; normal Z <paramref name="normalZ"/>): for each of <see cref="Directions"/> directions from the polygon's centre, the point
    /// <see cref="InsetMetres"/> inside the edge at the polygon's height and the direction out. A polygon that does not lie flat, or a direction in which the hole is narrower than a body (its radius and the inset), gives none.
    /// </summary>
    /// <param name="corners">The polygon's corners.</param>
    /// <param name="normalZ">The polygon's normal Z, landblock frame.</param>
    public static IReadOnlyList<(Vector3 Sill, Vector2 Outward)> Rims(IReadOnlyList<Vector3> corners, float normalZ)
    {
        ArgumentNullException.ThrowIfNull(corners);
        if (corners.Count < 3 || MathF.Abs(normalZ) < LevelNormalZ)
        {
            return [];
        }

        var centre = new Vector2(corners.Average(c => c.X), corners.Average(c => c.Y));
        var height = corners.Average(c => c.Z);
        var rims = new List<(Vector3, Vector2)>();
        for (var k = 0; k < Directions; k++)
        {
            var angle = k * MathF.Tau / Directions;
            var outward = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            if (Reach(corners, centre, outward) is { } reach && reach >= InsetMetres + CellRoutePlanner.HumanHalfWidth)
            {
                var at = centre + (outward * (reach - InsetMetres));
                rims.Add((new Vector3(at.X, at.Y, height), outward));
            }
        }

        return rims;
    }

    /// <summary>How far from <paramref name="centre"/> along <paramref name="direction"/> the polygon's edge lies, seen from above, or null when the ray meets no edge.</summary>
    private static float? Reach(IReadOnlyList<Vector3> corners, Vector2 centre, Vector2 direction)
    {
        float? nearest = null;
        for (var i = 0; i < corners.Count; i++)
        {
            var a = new Vector2(corners[i].X, corners[i].Y);
            var b = new Vector2(corners[(i + 1) % corners.Count].X, corners[(i + 1) % corners.Count].Y);
            var edge = b - a;
            var denominator = Cross(direction, edge);
            if (MathF.Abs(denominator) < 1e-6f)
            {
                continue;
            }

            var t = Cross(a - centre, edge) / denominator;
            var u = Cross(a - centre, direction) / denominator;
            if (t > 0f && u >= 0f && u <= 1f && (nearest is null || t < nearest))
            {
                nearest = t;
            }
        }

        return nearest;
    }

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);
}

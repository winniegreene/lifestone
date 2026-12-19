using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.World;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Primitives;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>The customer's eye to the vendor's face. A waist-high walkability check would hit the counter.</summary>
internal static class VendorSight
{
    // Small enough to look through a narrow window. Keep the ray clear of the jamb.
    private const float Radius = 0.1f;

    // Aim at the vendor. Leave some room for a late turn release or a moving NPC.
    internal const double MaxBearingErrorDegrees = 30;

    internal static double BearingError(CellFrame from, CellFrame to)
    {
        var offset = from.GetOffset(to);
        return Math.IEEERemainder(AcCoordinates.HeadingOf(offset.X, offset.Y) - from.HeadingDegrees, 360);
    }

    internal static bool Clear(PhysicsWorld world, CellFrame from, CellFrame to, WorldObjectTable? objects = null)
    {
        if (world.GetCell(from.CellId) is null || world.GetCell(to.CellId) is null)
        {
            return false;
        }

        var eye = Eye(from);
        var face = Eye(to);
        if (objects is not null && ClosedDoor(objects, from, to) is not null)
        {
            return false;
        }

        var hit = world.SweepViewer(eye, face, Radius);
        // Small viewer steps accumulate float error. A sweep through the Life window
        // ends 0.21 mm from its target with a 0.1 m sphere.
        if (!hit.Blocked || hit.Position.Distance(face) < 0.001f)
        {
            return true;
        }

        // Some open windows have a collision plane across the inner aperture (Renald's shop).
        // Require unobstructed sweeps from BOTH sides to the same raised portal and an
        // intersection inside its actual polygon. A wall, a shut door or a floor never qualifies.
        if (!from.IsOutdoor || !to.IsEnvCell || from.Landblock != to.Landblock ||
            world.GetCell(hit.Position.CellId) is not PhysEnvCell recess || !recess.Portals.Any(p => p.LeadsOutside))
        {
            return false;
        }

        var back = world.SweepViewer(face, eye, Radius);
        if (!back.Blocked || back.Position.CellId != to.CellId)
        {
            return false;
        }

        var frame = recess.Position.Frame;
        var a = frame.GlobalToLocal(eye.Origin);
        var b = frame.GlobalToLocal(face.Origin);
        foreach (var portal in recess.Portals)
        {
            if (portal.OtherCellId != to.CellId || portal.Vertices is not { Length: >= 3 } vertices ||
                Math.Abs(portal.Plane.Normal.Z) > CellRoutePlanner.UprightNormalZ ||
                vertices.Min(v => frame.LocalToGlobal(v).Z) <= from.Origin.Z + CellRoutePlanner.StepUpMetres)
            {
                continue;
            }

            var start = Plane.DotCoordinate(portal.Plane, a);
            var end = Plane.DotCoordinate(portal.Plane, b);
            if (start * end < 0 && AtPlane(hit.Position) && AtPlane(back.Position) &&
                new PhysPolygon(0, vertices).PointInPolygon(Vector3.Lerp(a, b, start / (start - end))))
            {
                return true;
            }

            bool AtPlane(CellFrame at) => Math.Abs(Plane.DotCoordinate(portal.Plane, frame.GlobalToLocal(at.Origin))) <= Radius + PhysicsGlobals.Epsilon;
        }

        return false;
    }

    private static CellFrame Eye(CellFrame at) => new(at.CellId, at.Frame with { Origin = at.Origin + Vector3.UnitZ * RouteConfirmer.EyeHeightMetres });

    internal static NavDoor? ClosedDoor(WorldObjectTable objects, CellFrame from, CellFrame to)
    {
        var a = NavMap.FromCellFrame(Eye(from));
        var b = NavMap.FromCellFrame(Eye(to));
        foreach (var obj in objects.All)
        {
            if (!DoorCrossings.IsDoor(obj) || DoorCrossings.Describe(obj, DoorCrossings.UnknownRadiusMetres) is not { Open: false } door)
            {
                continue;
            }

            var normal = Vector3.Transform(Vector3.UnitY, door.At.Orientation);
            var crossing = new DoorCrossing(door, door.At.CellId & 0xFFFF0000, door.At.CellId, door.At.Origin, new Vector2(normal.X, normal.Y), null, 0);
            if (DoorCrossings.Crosses(crossing, a.Global, a.Z, b.Global, b.Z, false, out _))
            {
                return door;
            }
        }

        return null;
    }
}

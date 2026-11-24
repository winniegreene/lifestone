// Ported from ACEmulator/ACE@95ef426d Source/ACE.Server/Physics/Polygon.cs (AGPL-3.0)
// with changes: immutable, with the vertex positions copied in; checked function by function against the 11.4186
// decompile. make_plane follows retail's x87 rounding (the scenery track's TerrainSampler.MakePlane, generalised to the
// triangle fan). Retail fixes (docs/third-party/physics.md, "ACE deviations"): check_walkable accepts a polygon facing
// away from the up vector and keeps testing the remaining corners after an edge the centre is outside of (ACE stops);
// adjust_to_placement_poly negates the radius once for a solid centre and once more for a centre behind the plane (ACE
// negates once); polygon_hits_sphere_slow_but_sure tests the plane distance before it accepts an empty polygon.

using System.Numerics;
using Lifestone.Data.Physics.Transitions;

namespace Lifestone.Data.Physics.Primitives;

/// <summary>
/// A collision polygon (retail <c>CPolygon</c>): its corners, its plane and how it is sided, with the sphere tests the
/// physics BSPs run on it.
/// </summary>
/// <remarks>
/// <para>Retail functions (11.4186 PORTAL/cgeometry/CPolygon.c; re-expressed, nothing copied) are cited on each member
/// with their 11.4186 and 11.6096 addresses. Edges run from the previous corner to the current one, starting with
/// (last, first), as retail walks them. Arithmetic as <see cref="PhysSphere"/>, except <see cref="MakePlane"/>.</para>
/// <para>Immutable and thread-safe after construction.</para>
/// </remarks>
public sealed class PhysPolygon
{
    private readonly Vector3[] _vertices;

    /// <summary>A polygon with the given corners; its plane is computed as retail's <c>make_plane</c> does.</summary>
    /// <param name="polyId">The polygon's id (its position in its owner's polygon array).</param>
    /// <param name="vertices">The corners in stored order (copied).</param>
    /// <param name="sidesType">Retail <c>sides_type</c>: 0 single-sided, 1 both sides, 2 separate negative side.</param>
    /// <param name="stippling">Retail <c>stippling</c>.</param>
    /// <param name="posSurface">The positive side's surface index.</param>
    /// <param name="negSurface">The negative side's surface index.</param>
    public PhysPolygon(int polyId, ReadOnlySpan<Vector3> vertices, int sidesType = 0, byte stippling = 0, short posSurface = -1, short negSurface = -1)
    {
        PolyId = polyId;
        _vertices = vertices.ToArray();
        SidesType = sidesType;
        Stippling = stippling;
        PosSurface = posSurface;
        NegSurface = negSurface;
        Plane = MakePlane(_vertices);
    }

    /// <summary>The polygon's id (its position in its owner's polygon array).</summary>
    public int PolyId { get; }

    /// <summary>The corners in stored order.</summary>
    public ReadOnlySpan<Vector3> Vertices => _vertices;

    /// <summary>The number of corners (retail <c>num_pts</c>).</summary>
    public int NumPoints => _vertices.Length;

    /// <summary>The plane (retail <c>make_plane</c>, run on every polygon as it is unpacked); not finite for fewer than three corners.</summary>
    public Plane Plane { get; }

    /// <summary>Retail <c>sides_type</c>: 0 single-sided, 1 both sides, 2 separate negative side.</summary>
    public int SidesType { get; }

    /// <summary>Retail <c>stippling</c>.</summary>
    public byte Stippling { get; }

    /// <summary>The positive side's surface index.</summary>
    public short PosSurface { get; }

    /// <summary>The negative side's surface index.</summary>
    public short NegSurface { get; }

    /// <summary>
    /// Retail <c>CPolygon::make_plane</c> (11.4186 0x005383D0, 11.6096 0x00539110): the normal is the normalised sum of
    /// the triangle fan's cross products <c>(v[i] - v0) x (v[i+1] - v0)</c>, and d is the negated mean of
    /// <c>dot(N, v)</c> over the corners.
    /// </summary>
    /// <remarks>
    /// The x87 code keeps some intermediates in double registers and stores others to 4-byte slots; this rounds at the
    /// same places, as the scenery track established for triangles from the 11.6096 machine code
    /// (<see cref="Lifestone.Data.World.Scenery.TerrainSampler"/>'s MakePlane, which this equals bit for bit on a triangle): per fan step the
    /// x and y of <c>v[i] - v0</c> and the x and y of the cross product are floats, the z of the cross product joins a
    /// float running sum while x and y sum in doubles; the reciprocal length scales x as a double and y, z as a float.
    /// A degenerate polygon (zero area, or fewer than three corners) gets a non-finite plane, as in retail, which divides by
    /// the zero length.
    /// </remarks>
    public static Plane MakePlane(ReadOnlySpan<Vector3> vertices)
    {
        double sumX = 0.0;
        double sumY = 0.0;
        var sumZ = 0.0f;
        for (var i = 1; i + 1 < vertices.Length; i++)
        {
            var v0 = vertices[0];
            var a = vertices[i];
            var b = vertices[i + 1];
            double ax = (float)(a.X - (double)v0.X);
            double ay = (float)(a.Y - (double)v0.Y);
            var az = a.Z - (double)v0.Z;
            var bx = b.X - (double)v0.X;
            var by = b.Y - (double)v0.Y;
            var bz = b.Z - (double)v0.Z;
            sumX += (float)((ay * bz) - (az * by));
            sumY += (float)((az * bx) - (bz * ax));
            sumZ = (float)(((ax * by) - (ay * bx)) + sumZ);
        }

        var reciprocal = 1.0 / Math.Sqrt(((double)sumZ * sumZ) + (sumY * sumY) + (sumX * sumX));
        double reciprocalAsFloat = (float)reciprocal;
        var normal = new Vector3((float)(reciprocal * sumX), (float)(reciprocalAsFloat * sumY), (float)(reciprocalAsFloat * sumZ));
        var total = 0.0;
        foreach (var v in vertices)
        {
            total += ((v.Z * (double)normal.Z) + (v.Y * (double)normal.Y)) + (v.X * (double)normal.X);
        }

        return new Plane(normal, (float)-(total / vertices.Length));
    }

    /// <summary>
    /// Retail <c>CPolygon::point_in_poly2D</c> (11.4186 0x00538060, 11.6096 0x00538DA0): whether
    /// <paramref name="point"/>'s X and Y lie inside the polygon's projection, walking the edges backwards from the
    /// first corner. For <see cref="Sidedness.Positive"/> no edge may have the point on its left; for any other side, on
    /// its right.
    /// </summary>
    public bool PointInPoly2D(Vector3 point, Sidedness side)
    {
        if (_vertices.Length == 0)
        {
            return true;
        }

        // The retail oracle (docs/retail-oracle.md, 2026-11-22): the edge and the cross sum stay on the x87 stack at 53-bit precision.
        var previous = _vertices[0];
        for (var i = _vertices.Length - 1; i >= 0; i--)
        {
            var vertex = _vertices[i];
            var dy = (double)previous.Y - vertex.Y;
            var dx = (double)vertex.X - previous.X;
            var cross = (-(dy * vertex.X) - (dx * vertex.Y)) + (dx * point.Y) + (dy * point.X);
            if (side != Sidedness.Positive ? cross < 0.0 : cross > 0.0)
            {
                return false;
            }

            previous = vertex;
        }

        return true;
    }

    /// <summary>
    /// Retail <c>CPolygon::point_in_polygon</c> (11.4186 0x00538D90, 11.6096 0x00539AD0): whether a point in the plane is
    /// inside every edge (on the inner side of <c>N x edge</c>).
    /// </summary>
    public bool PointInPolygon(Vector3 point) => _vertices.Length == 0 || InsideEveryEdge(point);

    /// <summary>
    /// Retail <c>CPolygon::polygon_hits_ray</c> (11.4186 0x005395E0, 11.6096 0x0053A320): whether the ray meets the
    /// polygon, with its parameter. A single-sided polygon (sides type 0) is only hit from its front.
    /// </summary>
    public bool PolygonHitsRay(in Ray ray, out double time)
    {
        // The retail oracle (docs/retail-oracle.md, 2026-11-22), with the 11.6096 machine code: the facing test sums z, y, x at 53-bit precision; the point in the
        // plane is stored as floats, x and y as (time * direction) stored and then the start added, z as one sum.
        time = 0.0;
        var n = Plane.Normal;
        if (SidesType == 0 && ((double)ray.Direction.Z * n.Z) + ((double)ray.Direction.Y * n.Y) + ((double)ray.Direction.X * n.X) > 0.0)
        {
            return false;
        }

        var plane = Plane;
        if (!plane.ComputeTimeOfIntersection(ray, out time))
        {
            return false;
        }

        var x = (float)((float)(time * ray.Direction.X) + (double)ray.Point.X);
        var y = (float)((float)(time * ray.Direction.Y) + (double)ray.Point.Y);
        var z = (float)((time * ray.Direction.Z) + ray.Point.Z);
        return PointInPolygon(new Vector3(x, y, z));
    }

    /// <summary>
    /// Retail <c>CPolygon::polygon_hits_sphere</c> (11.4186 0x005387C0, 11.6096 0x00539500): whether the sphere (shrunk
    /// by <see cref="PhysicsGlobals.Epsilon"/>) touches the polygon, with the sphere centre's projection on the plane.
    /// The quick version: one pass over the edges.
    /// </summary>
    public bool PolygonHitsSphere(in PhysSphere sphere, out Vector3 contactPoint)
    {
        if (!ProjectOntoPlane(sphere, out contactPoint, out var radiusSquared))
        {
            return false;
        }

        var result = true;
        if (_vertices.Length == 0)
        {
            return result;
        }

        var last = _vertices[^1];
        foreach (var vertex in _vertices)
        {
            var missedEdge = false;
            if (EdgeOrCorner(last, vertex, contactPoint, Plane.Normal, radiusSquared, ref missedEdge) is { } answer)
            {
                return answer;
            }

            if (missedEdge)
            {
                result = false;
            }

            last = vertex;
        }

        return result;
    }

    /// <summary>
    /// Retail <c>CPolygon::polygon_hits_sphere_slow_but_sure</c> (11.4186 0x00538A10, 11.6096 0x00539750; ACE's
    /// <c>polygon_hits_sphere_precise</c>): as <see cref="PolygonHitsSphere"/>, but a centre inside every edge is a hit
    /// at once, and only otherwise are the edges and corners tested.
    /// </summary>
    public bool PolygonHitsSphereSlowButSure(in PhysSphere sphere, out Vector3 contactPoint)
    {
        if (!ProjectOntoPlane(sphere, out contactPoint, out var radiusSquared))
        {
            return false;
        }

        if (_vertices.Length == 0 || InsideEveryEdge(contactPoint))
        {
            return true;
        }

        var last = _vertices[^1];
        foreach (var vertex in _vertices)
        {
            var missedEdge = false;
            if (EdgeOrCorner(last, vertex, contactPoint, Plane.Normal, radiusSquared, ref missedEdge) is { } answer)
            {
                return answer;
            }

            last = vertex;
        }

        return false;
    }

    /// <summary>Retail <c>CPolygon::hits_sphere</c> (11.4186 0x00539540, 11.6096 0x0053A280): <see cref="PolygonHitsSphereSlowButSure"/>.</summary>
    public bool HitsSphere(in PhysSphere sphere) => PolygonHitsSphereSlowButSure(sphere, out _);

    /// <summary>
    /// Retail <c>CPolygon::pos_hits_sphere</c> (11.4186 0x005394F0, 11.6096 0x0053A230): whether the sphere hits the
    /// polygon while moving against its front (<c>dot(N, movement) &lt; 0</c>). A hit is reported in
    /// <paramref name="struckPolygon"/> even when the movement is not against the front.
    /// </summary>
    public bool PosHitsSphere(in PhysSphere sphere, Vector3 movement, out Vector3 contactPoint, ref PhysPolygon? struckPolygon)
    {
        var hit = PolygonHitsSphereSlowButSure(sphere, out contactPoint);
        if (hit)
        {
            struckPolygon = this;
        }

        var n = Plane.Normal;
        var toward = ((double)n.Z * movement.Z) + ((double)n.Y * movement.Y) + ((double)n.X * movement.X); // 53-bit, z then y then x (the retail oracle)
        return toward < 0.0 && hit;
    }

    /// <summary>
    /// Retail <c>CPolygon::check_walkable</c> (11.4186 0x00538E60, 11.6096 0x00539BA0): whether a sphere standing on the
    /// polygon's plane (its centre projected along <paramref name="up"/>) is over the polygon, within its radius of it.
    /// </summary>
    /// <param name="sphere">The sphere.</param>
    /// <param name="up">The up vector in the polygon's space.</param>
    /// <param name="aceStops">Test-only: ACE's reading (<see cref="PhysicsCompat.CheckWalkableStopsAtFirstOutsideEdge"/>).</param>
    public bool CheckWalkable(in PhysSphere sphere, Vector3 up, bool aceStops = false) => CheckWalkable(sphere, up, sphere.Radius * sphere.Radius, aceStops);

    /// <summary>
    /// Retail <c>CPolygon::check_small_walkable</c> (11.4186 0x005390B0, 11.6096 0x00539DF0): <see cref="CheckWalkable(in PhysSphere, Vector3, bool)"/>
    /// with half the radius.
    /// </summary>
    /// <param name="sphere">The sphere.</param>
    /// <param name="up">The up vector in the polygon's space.</param>
    /// <param name="aceStops">Test-only: ACE's reading (<see cref="PhysicsCompat.CheckWalkableStopsAtFirstOutsideEdge"/>).</param>
    public bool CheckSmallWalkable(in PhysSphere sphere, Vector3 up, bool aceStops = false) => CheckWalkable(sphere, up, sphere.Radius * sphere.Radius * 0.25f, aceStops);

    /// <summary>
    /// Retail <c>CPolygon::find_crossed_edge</c> (11.4186 0x00539300, 11.6096 0x0053A040): the first edge (in retail's
    /// order) that the sphere's centre, projected onto the plane along <paramref name="up"/>, is outside of, as the unit
    /// vector <c>N x edge</c> (which points into a counter-clockwise polygon; the caller orients it).
    /// </summary>
    public bool FindCrossedEdge(in PhysSphere sphere, Vector3 up, out Vector3 normal)
    {
        // The retail oracle (docs/retail-oracle.md, 2026-11-22), with the 11.6096 machine code: the up angle sums y, z, x and the plane distance z, y, x, at
        // 53-bit precision; the projected centre is stored as floats (x from the unrounded product, y and z from stored ones); the crossed edge's normal is
        // made again from the stored edge, stored, and scaled by the reciprocal of its 53-bit length.
        normal = default;
        var n = Plane.Normal;
        var c = sphere.Center;
        var angleUp = ((double)n.Y * up.Y) + ((double)n.Z * up.Z) + ((double)n.X * up.X);
        if (PhysicsGlobals.Epsilon > Math.Abs(angleUp))
        {
            return false;
        }

        var t = (((double)n.Z * c.Z) + ((double)n.Y * c.Y) + ((double)n.X * c.X) + Plane.D) / angleUp;
        var centerX = (float)(c.X - (t * up.X));
        var centerY = (float)(c.Y - (double)(float)(t * up.Y));
        var centerZ = (float)(c.Z - (double)(float)(t * up.Z));
        if (_vertices.Length == 0)
        {
            return false;
        }

        var last = _vertices[^1];
        foreach (var vertex in _vertices)
        {
            var (ex, ey, ez, cx, cy, cz) = EdgeCross(last, vertex, n);
            var side = ((((double)centerZ - last.Z) * cz) + (((double)centerY - last.Y) * cy)) + (((double)centerX - last.X) * cx);
            if (side < 0.0)
            {
                var ezf = (float)ez;
                var nx = (float)(((double)ezf * n.Y) - ((double)ey * n.Z));
                var ny = (float)(((double)ex * n.Z) - ((double)ezf * n.X));
                var nz = (float)(((double)ey * n.X) - ((double)ex * n.Y));
                var inverse = 1.0 / Math.Sqrt(((double)nx * nx) + ((double)ny * ny) + ((double)nz * nz));
                normal = new Vector3((float)(inverse * nx), (float)(inverse * ny), (float)(inverse * nz));
                return true;
            }

            last = vertex;
        }

        return false;
    }

    /// <summary>
    /// Retail <c>CPolygon::adjust_sphere_to_poly</c> (11.4186 0x00538170, 11.6096 0x00538EB0): the fraction of
    /// <paramref name="movement"/> (from <paramref name="currPos"/>) at which the sphere touches the plane, on the side it
    /// starts on: 1 when it already touches at the start, 0 when the movement is parallel.
    /// </summary>
    /// <remarks>
    /// The decompile keeps only the flags (less or equal) of the test that picks the sign of the contact distance. The
    /// 11.6096 machine code at 0x00538EB0 (read by the retail oracle, docs/retail-oracle.md, 2026-11-22) compares the start
    /// distance with 0: the contact is at <c>+radius</c> for a sphere starting in front of the plane and <c>-radius</c> at
    /// or behind it, the only reading under which <c>BSPTREE::adjust_to_plane</c> clips a moving sphere to its first
    /// contact. ACE's reading, negative when the move is no longer than the radius, sends the camera's viewer sphere, which
    /// moves exactly one radius per step (<c>CTransition::calc_num_steps</c>), through every wall it meets. The start
    /// distance is summed z, y, x at 53-bit precision and stored as a float; the movement's angle is summed the same way and
    /// kept.
    /// </remarks>
    public double AdjustSphereToPoly(in PhysSphere checkPos, Vector3 currPos, Vector3 movement)
    {
        var n = Plane.Normal;
        var startDistance = (float)(((double)n.Z * currPos.Z) + ((double)n.Y * currPos.Y) + ((double)currPos.X * n.X) + Plane.D);
        if (checkPos.Radius > MathF.Abs(startDistance))
        {
            return 1.0;
        }

        var toward = ((double)n.Z * movement.Z) + ((double)n.Y * movement.Y) + ((double)movement.X * n.X);
        if (PhysicsGlobals.Epsilon > Math.Abs(toward))
        {
            return 0.0;
        }

        double contact = checkPos.Radius;
        if (!(startDistance > 0.0f))
        {
            contact = -contact;
        }

        return (contact - startDistance) / toward;
    }

    /// <summary>
    /// Retail <c>CPolygon::adjust_to_placement_poly</c> (11.4186 0x00538CE0, 11.6096 0x00539A20): pushes
    /// <paramref name="struckSphere"/> (and <paramref name="otherSphere"/> by the same amount) out along the normal to
    /// <paramref name="radius"/> from the plane. With <paramref name="solidCheck"/> the distance is negated for a solid
    /// centre and again for a centre at or behind the plane.
    /// </summary>
    /// <param name="struckSphere">The sphere that touched the polygon.</param>
    /// <param name="otherSphere">The object's other sphere, moved by the same push.</param>
    /// <param name="radius">The distance to push to.</param>
    /// <param name="centerSolid">True when the struck sphere's centre is in a solid leaf.</param>
    /// <param name="solidCheck">True when the centre test is on.</param>
    /// <param name="aceNegatesOnce">Test-only: ACE's reading (<see cref="PhysicsCompat.PlacementPolyNegatesOnce"/>).</param>
    public void AdjustToPlacementPoly(ref PhysSphere struckSphere, ref PhysSphere otherSphere, float radius, bool centerSolid, bool solidCheck, bool aceNegatesOnce = false)
    {
        var plane = Plane;
        if (aceNegatesOnce)
        {
            // ACE's reading, in its own single precision (the test-only switch).
            var aceDistance = plane.DistanceTo(struckSphere.Center);
            var aceShift = (solidCheck && (centerSolid || aceDistance <= 0.0f) ? -radius : radius) - aceDistance;
            var aceAdjusted = plane.Normal * aceShift;
            struckSphere.Center += aceAdjusted;
            otherSphere.Center += aceAdjusted;
            return;
        }

        // The retail oracle (docs/retail-oracle.md, 2026-11-22), with the 11.6096 machine code: the distance sums y, z, x at 53-bit precision; the shift's
        // x part stays unrounded while its y and z parts are stored as floats, and each centre component is the part plus the old component, stored.
        var n = plane.Normal;
        var c = struckSphere.Center;
        var distance = ((double)n.Y * c.Y) + ((double)n.Z * c.Z) + ((double)c.X * n.X) + plane.D;
        double shift;
        if (solidCheck)
        {
            double target = radius;
            if (centerSolid)
            {
                target = -target;
            }

            if (!(distance > 0.0))
            {
                target = -target;
            }

            shift = target - distance;
        }
        else
        {
            shift = radius - distance;
        }

        var shiftX = shift * n.X;
        double shiftY = (float)(shift * n.Y);
        double shiftZ = (float)(shift * n.Z);
        struckSphere.Center = new Vector3((float)(shiftX + c.X), (float)(shiftY + c.Y), (float)(shiftZ + c.Z));
        var o = otherSphere.Center;
        otherSphere.Center = new Vector3((float)(shiftX + o.X), (float)(shiftY + o.Y), (float)(shiftZ + o.Z));
    }

    /// <summary>
    /// The plane projection both sphere tests start with (11.6096 0x00539500 and 0x00539750, read by the retail oracle): the centre's distance sums y, z,
    /// x and the plane's d at 53-bit precision; the radius less <see cref="PhysicsGlobals.Epsilon"/> must reach it; the projected radius squared is stored
    /// as a float, and so is the contact point, its z from the distance's z part stored first.
    /// </summary>
    private bool ProjectOntoPlane(in PhysSphere sphere, out Vector3 contact, out float radiusSquared)
    {
        var n = Plane.Normal;
        var c = sphere.Center;
        var distance = ((double)n.Y * c.Y) + ((double)n.Z * c.Z) + ((double)n.X * c.X) + Plane.D;
        var radius = (double)sphere.Radius - PhysicsGlobals.Epsilon;
        if (radius < Math.Abs(distance))
        {
            contact = default;
            radiusSquared = 0f;
            return false;
        }

        radiusSquared = (float)((radius * radius) - (distance * distance));
        contact = new Vector3((float)(c.X - (distance * n.X)), (float)(c.Y - (distance * n.Y)), (float)(c.Z - (double)(float)(distance * n.Z)));
        return true;
    }

    /// <summary>
    /// The edge test of <c>point_in_polygon</c> (11.6096 0x00539AD0) and the first pass of <c>polygon_hits_sphere_slow_but_sure</c>, read by the retail
    /// oracle: each edge is unrounded; <c>N x edge</c>'s x and y are stored as floats and its z is kept; the point is inside when no edge has it behind.
    /// </summary>
    private bool InsideEveryEdge(Vector3 point)
    {
        var n = Plane.Normal;
        var last = _vertices[^1];
        foreach (var vertex in _vertices)
        {
            var ex = (double)vertex.X - last.X;
            var ey = (double)vertex.Y - last.Y;
            var ez = (double)vertex.Z - last.Z;
            double crossX = (float)((ez * n.Y) - (ey * n.Z));
            double crossY = (float)((ex * n.Z) - (ez * n.X));
            var crossZ = (ey * n.X) - (ex * n.Y);
            var side = ((((double)point.Z - last.Z) * crossZ) + (((double)point.Y - last.Y) * crossY)) + (((double)point.X - last.X) * crossX);
            if (side < 0.0)
            {
                return false;
            }

            last = vertex;
        }

        return true;
    }

    /// <summary>
    /// One edge of the sphere tests (11.6096 0x00539500 and 0x00539750, read by the retail oracle): the edge's x and y are stored as floats and its z
    /// kept; <c>N x edge</c> is kept (its y from the stored z); the contact's displacement from the edge's start likewise. Outside the edge, the
    /// sphere misses when the edge is beyond the projected radius, and hits when its foot is on the edge; otherwise it hits when the corner is within
    /// the projected radius. Null: go on to the next edge.
    /// </summary>
    private static bool? EdgeOrCorner(Vector3 last, Vector3 vertex, Vector3 contact, Vector3 n, float radiusSquared, ref bool missedEdge)
    {
        var (ex, ey, ez, cx, cy, cz) = EdgeCross(last, vertex, n);
        var ezf = (float)ez;
        var dx = (float)((double)contact.X - last.X);
        var dy = (float)((double)contact.Y - last.Y);
        var dz = (double)contact.Z - last.Z;
        var dzf = (float)dz;
        var side = ((dz * cz) + ((double)dy * cy)) + ((double)dx * cx);
        if (side < 0.0)
        {
            if ((((cz * cz) + (cy * cy)) + (cx * cx)) * radiusSquared < side * side)
            {
                return false;
            }

            var along = ((double)dzf * ezf) + ((double)dy * ey) + ((double)dx * ex);
            if (along >= 0.0 && along <= ((double)ezf * ezf) + ((double)ey * ey) + ((double)ex * ex))
            {
                return true;
            }

            missedEdge = true;
        }

        return ((double)dzf * dzf) + ((double)dy * dy) + ((double)dx * dx) <= radiusSquared ? true : null;
    }

    /// <summary>An edge as the sphere tests and <c>find_crossed_edge</c> hold it: x and y stored as floats, z kept; and <c>N x edge</c> on the x87 stack (its y from the stored z).</summary>
    private static (float Ex, float Ey, double Ez, double Cx, double Cy, double Cz) EdgeCross(Vector3 last, Vector3 vertex, Vector3 n)
    {
        var ex = (float)((double)vertex.X - last.X);
        var ey = (float)((double)vertex.Y - last.Y);
        var ez = (double)vertex.Z - last.Z;
        var cx = (ez * n.Y) - ((double)ey * n.Z);
        var cy = ((double)ex * n.Z) - ((double)(float)ez * n.X);
        var cz = ((double)ey * n.X) - ((double)ex * n.Y);
        return (ex, ey, ez, cx, cy, cz);
    }

    /// <summary>
    /// Retail <c>CPolygon::adjust_sphere_to_plane</c> (11.4186 0x00538210, 11.6096 0x00538F50): moves
    /// <paramref name="validPos"/> back along <paramref name="movement"/> until it rests on the plane, shortening the
    /// path's walk interpolation; false when the movement is parallel or the result would fall outside the step.
    /// </summary>
    internal bool AdjustSphereToPlane(SpherePath path, ref PhysSphere validPos, Vector3 movement)
    {
        TransitionTrace.Sink?.Invoke("  CPolygon::adjust_sphere_to_plane");
        // The retail oracle (docs/retail-oracle.md, 2026-11-22), with the 11.6096 machine code at 0x00538F50: the distance sums y, z, x and the angle
        // z, y, x at 53-bit precision; the fraction is a double; the new interpolation is stored as a float, but its unrounded value meets the old one
        // and its stored value -0.5; the centre's x subtracts the unrounded product, y and z stored ones.
        var n = Plane.Normal;
        var c = validPos.Center;
        var startDistance = ((double)n.Y * c.Y) + ((double)n.Z * c.Z) + ((double)c.X * n.X) + Plane.D;
        var toward = ((double)n.Z * movement.Z) + ((double)n.Y * movement.Y) + ((double)n.X * movement.X);
        double distance;
        if (toward > PhysicsGlobals.Epsilon)
        {
            distance = -(double)validPos.Radius - startDistance;
        }
        else if (toward < -PhysicsGlobals.Epsilon)
        {
            distance = startDistance - validPos.Radius;
        }
        else
        {
            return false;
        }

        var fraction = distance / toward;
        var interpExact = (1.0 - fraction) * path.WalkInterp;
        var interp = (float)interpExact;
        if (interpExact >= path.WalkInterp || interp < -0.5)
        {
            return false;
        }

        validPos.Center = new Vector3(
            (float)(c.X - (fraction * movement.X)),
            (float)(c.Y - (double)(float)(fraction * movement.Y)),
            (float)(c.Z - (double)(float)(fraction * movement.Z)));
        path.WalkInterp = interp;
        return true;
    }

    /// <summary>
    /// Retail <c>CPolygon::walkable_hits_sphere</c> (11.4186 0x00539560, 11.6096 0x0053A2A0): whether a walkable polygon
    /// (its normal's dot with <paramref name="up"/> above the path's walkable allowance) is hit by the sphere. Retail
    /// also runs the quick test and repeats both when they disagree, for a debugger; the result is the slow test's.
    /// </summary>
    internal bool WalkableHitsSphere(SpherePath path, in PhysSphere sphere, Vector3 up) =>
        Vector3.Dot(Plane.Normal, up) > path.WalkableAllowance && PolygonHitsSphereSlowButSure(sphere, out _);

    /// <inheritdoc/>
    public override string ToString() => $"Polygon {PolyId} ({NumPoints} corners) {Plane}";

    private bool CheckWalkable(in PhysSphere sphere, Vector3 up, float insideSquared, bool aceStops)
    {
        var plane = Plane;
        var angleUp = Vector3.Dot(plane.Normal, up);
        if ((aceStops ? angleUp : MathF.Abs(angleUp)) < PhysicsGlobals.Epsilon)
        {
            return false;
        }

        var center = sphere.Center - (up * (plane.DistanceTo(sphere.Center) / angleUp));
        var result = true;
        if (_vertices.Length == 0)
        {
            return result;
        }

        var last = _vertices[^1];
        foreach (var vertex in _vertices)
        {
            var edge = vertex - last;
            var displacement = center - last;
            var cross = Vector3.Cross(plane.Normal, edge);
            var side = Vector3.Dot(displacement, cross);
            if (side < 0.0f)
            {
                if (cross.LengthSquared() * insideSquared < side * side)
                {
                    return false;
                }

                var along = Vector3.Dot(displacement, edge);
                if (along >= 0.0f && along <= edge.LengthSquared())
                {
                    return true;
                }

                if (aceStops)
                {
                    return false;
                }

                result = false;
            }

            if (displacement.LengthSquared() <= insideSquared)
            {
                return true;
            }

            last = vertex;
        }

        return result;
    }
}

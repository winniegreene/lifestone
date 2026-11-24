using System.Numerics;
using System.Runtime.InteropServices;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Primitives;

namespace Lifestone.RetailOracle;

/// <summary>
/// The sweep's first stage (docs/retail-oracle.md, "The verbs"): the collision primitives that take plain structures. Each verb calls the retail function
/// (11.6096 address) and Lifestone's port on the same inputs and compares every output bit for bit. The layouts are the client's own, read from its
/// machine code (docs/retail-oracle.md, "Layouts"); a wrong layout cannot agree on a hundred thousand samples.
/// </summary>
internal static unsafe partial class Program
{
    private static readonly (string Name, Func<RetailImage, Options, int> Run)[] PrimitiveVerbs =
    [
        ("plane-toi", PlaneTimeOfIntersection),
        ("set-height", SetHeight),
        ("snap-to-plane", SnapToPlane),
        ("intersect-box", IntersectBox),
        ("ray-from-offset", RayFromOffset),
        ("bbox-adjust", BBoxAdjust),
        ("normalize-small", NormalizeCheckSmall),
        ("sphere-intersects", SphereIntersects),
        ("sphere-collides", SphereCollides),
        ("sphere-ray", SphereRay),
        ("cyl-collides", CylinderCollides),
        ("make-plane", MakePlane),
        ("point-in-poly2d", PointInPoly2D),
        ("point-in-polygon", PointInPolygon),
        ("polygon-hits-ray", PolygonHitsRay),
        ("polygon-hits-sphere", PolygonHitsSphere),
        ("polygon-hits-sphere-slow", PolygonHitsSphereSlow),
        ("hits-sphere", HitsSphere),
        ("pos-hits-sphere", PosHitsSphere),
        ("check-walkable", CheckWalkable),
        ("check-small-walkable", CheckSmallWalkable),
        ("find-crossed-edge", FindCrossedEdge),
        ("adjust-sphere-to-poly", AdjustSphereToPoly),
        ("adjust-to-placement-poly", AdjustToPlacementPoly),
    ];

    private static readonly NativePolygon Poly = new();

    // ---- Planes, rays, boxes, vectors ----

    /// <summary><c>Plane::compute_time_of_intersection</c> (11.6096 0x00539060; <c>int __thiscall (Plane*, Ray*, long double *time)</c>); the time is compared when it reports a hit.</summary>
    private static int PlaneTimeOfIntersection(RetailImage image, Options o)
    {
        var f = image.At(0x00539060);
        return Each("plane-toi", o, (r, i) =>
        {
            var plane = RandomPlane(r, i);
            var ray = RandomRay(r, plane, i);
            var p = plane;
            var nr = ray;
            var t = double.NaN;
            var theirs = ((delegate* unmanaged[Thiscall]<Plane*, Ray*, double*, int>)f)(&p, &nr, &t) != 0;
            var ours = plane.ComputeTimeOfIntersection(ray, out var ot);
            return (theirs == ours && (!theirs || SameD(t, ot)), $"plane {P(plane)} ray {R(ray)}: retail {theirs} {t:R} ours {ours} {ot:R}");
        });
    }

    /// <summary><c>Plane::set_height</c> (11.6096 0x0052FD90; <c>int __thiscall (Plane*, Vector3 *vc)</c>): z from x and y on the plane.</summary>
    private static int SetHeight(RetailImage image, Options o)
    {
        var f = image.At(0x0052FD90);
        return Each("set-height", o, (r, i) =>
        {
            var plane = RandomPlane(r, i);
            var point = NearPlane(r, plane, 30f);
            var p = plane;
            var theirsV = point;
            var theirs = ((delegate* unmanaged[Thiscall]<Plane*, Vector3*, int>)f)(&p, &theirsV) != 0;
            var oursV = point;
            var ours = plane.SetHeight(ref oursV);
            return (theirs == ours && SameV(theirsV, oursV), $"plane {P(plane)} point {V(point)}: retail {theirs} {V(theirsV)} ours {ours} {V(oursV)}");
        });
    }

    /// <summary><c>Plane::snap_to_plane</c> (11.6096 0x0050A720; <c>void __thiscall (Plane*, Vector3 *offset)</c>).</summary>
    private static int SnapToPlane(RetailImage image, Options o)
    {
        var f = image.At(0x0050A720);
        return Each("snap-to-plane", o, (r, i) =>
        {
            var plane = RandomPlane(r, i);
            var offset = Unit(r) * (float)(r.NextDouble() * 2.0);
            var p = plane;
            var theirs = offset;
            ((delegate* unmanaged[Thiscall]<Plane*, Vector3*, void>)f)(&p, &theirs);
            var ours = offset;
            plane.SnapToPlane(ref ours);
            return (SameV(theirs, ours), $"plane {P(plane)} offset {V(offset)}: retail {V(theirs)} ours {V(ours)}");
        });
    }

    /// <summary><c>Plane::intersect_box</c> (11.6096 0x005AB220; <c>int __thiscall (Plane*, BBox*)</c>): the box's side of the plane.</summary>
    private static int IntersectBox(RetailImage image, Options o)
    {
        var f = image.At(0x005AB220);
        return Each("intersect-box", o, (r, i) =>
        {
            var plane = RandomPlane(r, i);
            var corner = NearPlane(r, plane, 3f);
            var size = new Vector3((float)r.NextDouble() * 4f, (float)r.NextDouble() * 4f, (float)r.NextDouble() * 4f);
            var box = new BBox(corner - (size * 0.5f), corner + (size * 0.5f));
            var p = plane;
            var b = box;
            var theirs = ((delegate* unmanaged[Thiscall]<Plane*, BBox*, int>)f)(&p, &b);
            var ours = (int)plane.IntersectBox(box);
            return (theirs == ours, $"plane {P(plane)} box {V(box.Min)}-{V(box.Max)}: retail {theirs} ours {ours}");
        });
    }

    /// <summary><c>Ray::InitFromOffset</c> (11.6096 0x0050DE00; <c>void __thiscall (Ray*, Vector3 *start, Vector3 *offset)</c>).</summary>
    private static int RayFromOffset(RetailImage image, Options o)
    {
        var f = image.At(0x0050DE00);
        return Each("ray-from-offset", o, (r, i) =>
        {
            var start = Unit(r) * (float)(r.NextDouble() * 100.0);
            var offset = (i % 4) switch
            {
                0 => Unit(r) * (float)(r.NextDouble() * 0.0004),
                1 => new Vector3((float)((r.NextDouble() - 0.5) * 0.0008), 0f, 0f),
                _ => Unit(r) * (float)(r.NextDouble() * 10.0),
            };
            var ray = default(Ray);
            var s = start;
            var off = offset;
            ((delegate* unmanaged[Thiscall]<Ray*, Vector3*, Vector3*, void>)f)(&ray, &s, &off);
            var ours = Ray.FromOffset(start, offset);
            return (SameRay(ray, ours), $"start {V(start)} offset {V(offset)}: retail {R(ray)} ours {R(ours)}");
        });
    }

    /// <summary><c>BBox::AdjustBBox</c> (11.6096 0x00534E90; <c>void __thiscall (BBox*, Vector3*)</c>): the box grown to hold the point.</summary>
    private static int BBoxAdjust(RetailImage image, Options o)
    {
        var f = image.At(0x00534E90);
        return Each("bbox-adjust", o, (r, i) =>
        {
            var box = i % 5 == 0 ? BBox.ForAdjustment : new BBox(Unit(r) * -2f, Unit(r) * 2f);
            var point = i % 7 == 0 ? new Vector3(float.NaN, 1f, 2f) : Unit(r) * (float)(r.NextDouble() * 4.0);
            var theirs = box;
            var v = point;
            ((delegate* unmanaged[Thiscall]<BBox*, Vector3*, void>)f)(&theirs, &v);
            var ours = box;
            ours.AdjustBBox(point);
            return (SameV(theirs.Min, ours.Min) && SameV(theirs.Max, ours.Max), $"box {V(box.Min)}-{V(box.Max)} point {V(point)}: retail {V(theirs.Min)}-{V(theirs.Max)} ours {V(ours.Min)}-{V(ours.Max)}");
        });
    }

    /// <summary><c>AC1Legacy::Vector3::normalize_check_small</c> (11.6096 0x004524A0; <c>int __thiscall (Vector3*)</c>).</summary>
    private static int NormalizeCheckSmall(RetailImage image, Options o)
    {
        var f = image.At(0x004524A0);
        return Each("normalize-small", o, (r, i) =>
        {
            var v = Unit(r) * (float)((i % 3) switch { 0 => r.NextDouble() * 0.0004, 1 => r.NextDouble() * 2.0, _ => r.NextDouble() * 500.0 });
            var theirsV = v;
            var theirs = ((delegate* unmanaged[Thiscall]<Vector3*, int>)f)(&theirsV) != 0;
            var oursV = v;
            var ours = VectorMath.NormalizeCheckSmall(ref oursV);
            return (theirs == ours && SameV(theirsV, oursV), $"v {V(v)}: retail {theirs} {V(theirsV)} ours {ours} {V(oursV)}");
        });
    }

    // ---- Spheres and cylinders ----

    /// <summary><c>CSphere::intersects</c> (11.6096 0x005351E0; <c>int __thiscall (CSphere*, CSphere*)</c>).</summary>
    private static int SphereIntersects(RetailImage image, Options o)
    {
        var f = image.At(0x005351E0);
        return Each("sphere-intersects", o, (r, i) =>
        {
            var a = new PhysSphere(Unit(r) * (float)(r.NextDouble() * 10.0), (float)(0.05 + r.NextDouble() * 2.0));
            var gap = a.Radius + (float)(r.NextDouble() * 2.0);
            var b = new PhysSphere(a.Center + (Unit(r) * (i % 3 == 0 ? gap : (float)(r.NextDouble() * 5.0))), gap - a.Radius);
            var na = a;
            var nb = b;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysSphere*, PhysSphere*, int>)f)(&na, &nb) != 0;
            var ours = a.Intersects(b);
            return (theirs == ours, $"a {S(a)} b {S(b)}: retail {theirs} ours {ours}");
        });
    }

    /// <summary><c>CSphere::collides_with_sphere</c> (11.6096 0x00537720; <c>BOOL __stdcall (Vector3 *disp, float radsum)</c>).</summary>
    private static int SphereCollides(RetailImage image, Options o)
    {
        var f = image.At(0x00537720);
        return Each("sphere-collides", o, (r, i) =>
        {
            var radsum = (float)(0.05 + r.NextDouble() * 3.0);
            var disp = Unit(r) * (i % 3 == 0 ? radsum : (float)(r.NextDouble() * 6.0));
            var d = disp;
            var theirs = ((delegate* unmanaged[Stdcall]<Vector3*, float, int>)f)(&d, radsum) != 0;
            var ours = PhysSphere.CollidesWithSphere(disp, radsum);
            return (theirs == ours, $"disp {V(disp)} radsum {radsum:R}: retail {theirs} ours {ours}");
        });
    }

    /// <summary><c>CSphere::sphere_intersects_ray</c> (11.6096 0x005384E0; <c>char __thiscall (CSphere*, Ray*, long double *time)</c>).</summary>
    private static int SphereRay(RetailImage image, Options o)
    {
        var f = image.At(0x005384E0);
        return Each("sphere-ray", o, (r, i) =>
        {
            var sphere = new PhysSphere(Unit(r) * (float)(r.NextDouble() * 10.0), (float)(0.05 + r.NextDouble() * 2.0));
            var start = sphere.Center + (Unit(r) * (float)(r.NextDouble() * 6.0));
            var toward = sphere.Center + (Unit(r) * sphere.Radius * (float)(r.NextDouble() * 1.5)) - start;
            var ray = Ray.FromOffset(start, i % 2 == 0 ? toward : Unit(r) * 3f);
            var s = sphere;
            var nr = ray;
            var t = double.NaN;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysSphere*, Ray*, double*, byte>)f)(&s, &nr, &t) != 0;
            var ours = sphere.SphereIntersectsRay(ray, out var ot);
            return (theirs == ours && (!theirs || SameD(t, ot)), $"sphere {S(sphere)} ray {R(ray)}: retail {theirs} {t:R} ours {ours} {ot:R}");
        });
    }

    /// <summary><c>CCylSphere::collides_with_sphere</c> (11.6096 0x0053B5E0; <c>int __thiscall (CCylSphere*, CSphere *check_pos, Vector3 *disp, float radsum)</c>).</summary>
    private static int CylinderCollides(RetailImage image, Options o)
    {
        var f = image.At(0x0053B5E0);
        return Each("cyl-collides", o, (r, i) =>
        {
            var cyl = new PhysCylSphere(Unit(r) * 5f, (float)(0.2 + r.NextDouble() * 3.0), (float)(0.1 + r.NextDouble() * 1.5));
            var check = new PhysSphere(cyl.LowPoint + (Unit(r) * (float)(r.NextDouble() * 4.0)), (float)(0.1 + r.NextDouble()));
            var radsum = cyl.Radius + check.Radius;
            var disp = check.Center - cyl.LowPoint;
            var c = cyl;
            var s = check;
            var d = disp;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysCylSphere*, PhysSphere*, Vector3*, float, int>)f)(&c, &s, &d, radsum) != 0;
            var ours = cyl.CollidesWithSphere(check, disp, radsum);
            return (theirs == ours, $"cyl {V(cyl.LowPoint)} h {cyl.Height:R} r {cyl.Radius:R} sphere {S(check)}: retail {theirs} ours {ours}");
        });
    }

    // ---- Polygons ----

    /// <summary><c>CPolygon::make_plane</c> (11.6096 0x00539110; <c>void __thiscall (CPolygon*)</c>), run on every polygon as it is unpacked.</summary>
    private static int MakePlane(RetailImage image, Options o)
    {
        var f = image.At(0x00539110);
        return Each("make-plane", o, (r, i) =>
        {
            var verts = RandomPolygon(r, i, out var sides);
            Poly.Set(verts, sides, default);
            ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, void>)f)(Poly.Native);
            var theirs = Poly.Native->Plane;
            var ours = PhysPolygon.MakePlane(verts);
            return (SameP(theirs, ours), $"polygon {Vs(verts)}: retail {P(theirs)} ours {P(ours)}");
        });
    }

    /// <summary><c>CPolygon::point_in_poly2D</c> (11.6096 0x00538DA0; <c>int __thiscall (CPolygon*, Vector3*, Sidedness)</c>).</summary>
    private static int PointInPoly2D(RetailImage image, Options o)
    {
        var f = image.At(0x00538DA0);
        return EachPolygon("point-in-poly2d", o, (r, i, poly) =>
        {
            var point = NearPolygon(r, poly, 0.5f);
            var side = (Sidedness)(i % 3);
            var p = point;
            var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, Vector3*, int, int>)f)(Poly.Native, &p, (int)side) != 0;
            var ours = poly.PointInPoly2D(point, side);
            return (theirs == ours, $"polygon {Vs(poly.Vertices)} point {V(point)} side {side}: retail {theirs} ours {ours}");
        });
    }

    /// <summary><c>CPolygon::point_in_polygon</c> (11.6096 0x00539AD0; <c>int __thiscall (CPolygon*, Vector3*)</c>).</summary>
    private static int PointInPolygon(RetailImage image, Options o)
    {
        var f = image.At(0x00539AD0);
        return EachPolygon("point-in-polygon", o, (r, i, poly) =>
        {
            var point = NearPolygon(r, poly, 0f);
            var p = point;
            var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, Vector3*, int>)f)(Poly.Native, &p) != 0;
            var ours = poly.PointInPolygon(point);
            return (theirs == ours, $"polygon {Vs(poly.Vertices)} plane {P(poly.Plane)} point {V(point)}: retail {theirs} ours {ours}");
        });
    }

    /// <summary><c>CPolygon::polygon_hits_ray</c> (11.6096 0x0053A320; <c>int __thiscall (CPolygon*, Ray*, long double *time)</c>).</summary>
    private static int PolygonHitsRay(RetailImage image, Options o)
    {
        var f = image.At(0x0053A320);
        return EachPolygon("polygon-hits-ray", o, (r, i, poly) =>
        {
            var target = NearPolygon(r, poly, 0f);
            var start = target + (poly.Plane.Normal * (float)((r.NextDouble() - 0.3) * 6.0)) + (Unit(r) * (float)r.NextDouble());
            var ray = Ray.FromOffset(start, target - start);
            var nr = ray;
            var t = double.NaN;
            var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, Ray*, double*, int>)f)(Poly.Native, &nr, &t) != 0;
            var ours = poly.PolygonHitsRay(ray, out var ot);
            return (theirs == ours && (!theirs || SameD(t, ot)), $"polygon {Vs(poly.Vertices)} sides {poly.SidesType} ray {R(ray)}: retail {theirs} {t:R} ours {ours} {ot:R}");
        });
    }

    /// <summary><c>CPolygon::polygon_hits_sphere</c> (11.6096 0x00539500; <c>int __thiscall (CPolygon*, CSphere*, Vector3 *contact)</c>).</summary>
    private static int PolygonHitsSphere(RetailImage image, Options o) => HitsWithContact("polygon-hits-sphere", image.At(0x00539500), o, static (PhysPolygon p, in PhysSphere s, out Vector3 c) => p.PolygonHitsSphere(s, out c));

    /// <summary><c>CPolygon::polygon_hits_sphere_slow_but_sure</c> (11.6096 0x00539750; <c>int __thiscall (CPolygon*, CSphere*, Vector3 *contact)</c>).</summary>
    private static int PolygonHitsSphereSlow(RetailImage image, Options o) => HitsWithContact("polygon-hits-sphere-slow", image.At(0x00539750), o, static (PhysPolygon p, in PhysSphere s, out Vector3 c) => p.PolygonHitsSphereSlowButSure(s, out c));

    /// <summary><c>CPolygon::hits_sphere</c> (11.6096 0x0053A280; <c>int __thiscall (CPolygon*, CSphere*)</c>).</summary>
    private static int HitsSphere(RetailImage image, Options o)
    {
        var f = image.At(0x0053A280);
        return EachPolygon("hits-sphere", o, (r, i, poly) =>
        {
            var sphere = NearPolygonSphere(r, poly);
            var s = sphere;
            var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, PhysSphere*, int>)f)(Poly.Native, &s) != 0;
            var ours = poly.HitsSphere(sphere);
            return (theirs == ours, $"polygon {Vs(poly.Vertices)} sphere {S(sphere)}: retail {theirs} ours {ours}");
        });
    }

    /// <summary><c>CPolygon::pos_hits_sphere</c> (11.6096 0x0053A230; <c>int __thiscall (CPolygon*, CSphere*, Vector3 *movement, Vector3 *contact, CPolygon **struck)</c>).</summary>
    private static int PosHitsSphere(RetailImage image, Options o)
    {
        var f = image.At(0x0053A230);
        return EachPolygon("pos-hits-sphere", o, (r, i, poly) =>
        {
            var sphere = NearPolygonSphere(r, poly);
            var movement = i % 3 == 0 ? -poly.Plane.Normal * (float)r.NextDouble() : Unit(r) * (float)r.NextDouble();
            var s = sphere;
            var m = movement;
            var contact = new Vector3(float.NaN);
            NativePolygon.Layout* struck = null;
            var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, PhysSphere*, Vector3*, Vector3*, NativePolygon.Layout**, int>)f)(Poly.Native, &s, &m, &contact, &struck) != 0;
            PhysPolygon? oursStruck = null;
            var ours = poly.PosHitsSphere(sphere, movement, out var oursContact, ref oursStruck);
            var struckSet = struck != null;
            var same = theirs == ours && struckSet == (oursStruck != null) && (!struckSet || SameV(contact, oursContact));
            return (same, $"polygon {Vs(poly.Vertices)} sphere {S(sphere)} movement {V(movement)}: retail {theirs} struck {struckSet} {V(contact)} ours {ours} struck {oursStruck != null} {V(oursContact)}");
        });
    }

    /// <summary><c>CPolygon::check_walkable</c> (11.6096 0x00539BA0; <c>CSphere *__thiscall (CPolygon*, CSphere*, Vector3 *up)</c>, non-null when walkable).</summary>
    private static int CheckWalkable(RetailImage image, Options o) => Walkable("check-walkable", image.At(0x00539BA0), o, small: false);

    /// <summary><c>CPolygon::check_small_walkable</c> (11.6096 0x00539DF0; as <c>check_walkable</c> with half the radius).</summary>
    private static int CheckSmallWalkable(RetailImage image, Options o) => Walkable("check-small-walkable", image.At(0x00539DF0), o, small: true);

    /// <summary><c>CPolygon::find_crossed_edge</c> (11.6096 0x0053A040; <c>int __thiscall (CPolygon*, CSphere*, Vector3 *up, Vector3 *normal)</c>).</summary>
    private static int FindCrossedEdge(RetailImage image, Options o)
    {
        var f = image.At(0x0053A040);
        return EachPolygon("find-crossed-edge", o, (r, i, poly) =>
        {
            var sphere = NearPolygonSphere(r, poly);
            var up = Up(r, i);
            var s = sphere;
            var u = up;
            var normal = new Vector3(float.NaN);
            var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, PhysSphere*, Vector3*, Vector3*, int>)f)(Poly.Native, &s, &u, &normal) != 0;
            var ours = poly.FindCrossedEdge(sphere, up, out var oursNormal);
            return (theirs == ours && (!theirs || SameV(normal, oursNormal)), $"polygon {Vs(poly.Vertices)} sphere {S(sphere)} up {V(up)}: retail {theirs} {V(normal)} ours {ours} {V(oursNormal)}");
        });
    }

    /// <summary><c>CPolygon::adjust_sphere_to_poly</c> (11.6096 0x00538EB0; <c>double __thiscall (CPolygon*, CSphere *check_pos, Vector3 *curr_pos, Vector3 *movement)</c>).</summary>
    private static int AdjustSphereToPoly(RetailImage image, Options o)
    {
        var f = image.At(0x00538EB0);
        return EachPolygon("adjust-sphere-to-poly", o, (r, i, poly) =>
        {
            var check = NearPolygonSphere(r, poly);
            var currPos = check.Center + (Unit(r) * (float)r.NextDouble());
            var movement = (i % 4) switch
            {
                0 => -poly.Plane.Normal * (float)r.NextDouble(),
                1 => poly.Plane.Normal * (float)r.NextDouble(),
                2 => Vector3.Normalize(Vector3.Cross(poly.Plane.Normal, Unit(r))) * (float)r.NextDouble(),
                _ => Unit(r) * (float)r.NextDouble(),
            };
            var s = check;
            var c = currPos;
            var m = movement;
            var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, PhysSphere*, Vector3*, Vector3*, double>)f)(Poly.Native, &s, &c, &m);
            var ours = poly.AdjustSphereToPoly(check, currPos, movement);
            return (SameD(theirs, ours), $"polygon plane {P(poly.Plane)} check {S(check)} curr {V(currPos)} movement {V(movement)}: retail {theirs:R} ours {ours:R}");
        });
    }

    /// <summary><c>CPolygon::adjust_to_placement_poly</c> (11.6096 0x00539A20; <c>void __thiscall (CPolygon*, CSphere *struck, CSphere *other, float radius, int center_solid, int solid_check)</c>).</summary>
    private static int AdjustToPlacementPoly(RetailImage image, Options o)
    {
        var f = image.At(0x00539A20);
        return EachPolygon("adjust-to-placement-poly", o, (r, i, poly) =>
        {
            var struck = NearPolygonSphere(r, poly);
            var other = new PhysSphere(struck.Center + (Unit(r) * 0.5f), struck.Radius);
            var radius = struck.Radius * (float)(0.5 + r.NextDouble());
            var centerSolid = (i & 1) != 0;
            var solidCheck = (i & 2) != 0;
            var ts = struck;
            var to = other;
            ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, PhysSphere*, PhysSphere*, float, int, int, void>)f)(Poly.Native, &ts, &to, radius, centerSolid ? 1 : 0, solidCheck ? 1 : 0);
            var os = struck;
            var oo = other;
            poly.AdjustToPlacementPoly(ref os, ref oo, radius, centerSolid, solidCheck);
            return (SameV(ts.Center, os.Center) && SameV(to.Center, oo.Center) && SameF(ts.Radius, os.Radius), $"polygon plane {P(poly.Plane)} struck {S(struck)} other {S(other)} radius {radius:R} solid {centerSolid} check {solidCheck}: retail {V(ts.Center)} {V(to.Center)} ours {V(os.Center)} {V(oo.Center)}");
        });
    }

    private delegate bool HitWithContact(PhysPolygon polygon, in PhysSphere sphere, out Vector3 contact);

    private static int HitsWithContact(string name, nint f, Options o, HitWithContact port) => EachPolygon(name, o, (r, i, poly) =>
    {
        var sphere = NearPolygonSphere(r, poly);
        var s = sphere;
        var contact = new Vector3(float.NaN);
        var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, PhysSphere*, Vector3*, int>)f)(Poly.Native, &s, &contact) != 0;
        var ours = port(poly, sphere, out var oursContact);
        return (theirs == ours && (!theirs || SameV(contact, oursContact)), $"polygon {Vs(poly.Vertices)} plane {P(poly.Plane)} sphere {S(sphere)}: retail {theirs} {V(contact)} ours {ours} {V(oursContact)}");
    });

    private static int Walkable(string name, nint f, Options o, bool small) => EachPolygon(name, o, (r, i, poly) =>
    {
        var sphere = NearPolygonSphere(r, poly);
        var up = Up(r, i);
        var s = sphere;
        var u = up;
        var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, PhysSphere*, Vector3*, nint>)f)(Poly.Native, &s, &u) != 0;
        var ours = small ? poly.CheckSmallWalkable(sphere, up) : poly.CheckWalkable(sphere, up);
        return (theirs == ours, $"polygon {Vs(poly.Vertices)} plane {P(poly.Plane)} sphere {S(sphere)} up {V(up)}: retail {theirs} ours {ours}");
    });

    // ---- The loops and the inputs ----

    private static int Each(string name, Options o, Func<Random, int, (bool Same, string Describe)> one)
    {
        var random = new Random(o.Seed);
        var tally = new Tally(name);
        for (var i = 0; i < o.Samples; i++)
        {
            var (same, describe) = one(random, i);
            tally.Add(same, () => describe);
        }

        return tally.Report();
    }

    /// <summary>
    /// A random polygon per sample, built twice: Lifestone's <see cref="PhysPolygon"/>, and the client's <c>CPolygon</c> in <see cref="Poly"/> with
    /// the same corners and Lifestone's plane copied in, so a verb tests its own function only (<c>make-plane</c> tests the plane).
    /// </summary>
    private static int EachPolygon(string name, Options o, Func<Random, int, PhysPolygon, (bool Same, string Describe)> one) => Each(name, o, (r, i) =>
    {
        var verts = RandomPolygon(r, i, out var sides);
        var poly = new PhysPolygon(0, verts, sides);
        Poly.Set(verts, sides, poly.Plane);
        return one(r, i, poly);
    });

    /// <summary>
    /// Polygons as the dats hold them: flat floors and ceilings on round heights, upright walls, slopes, and some at any angle; three to eight
    /// corners on a circle (so convex), either winding, at any of the three sides types.
    /// </summary>
    private static Vector3[] RandomPolygon(Random r, int i, out int sides)
    {
        sides = r.Next(3);
        var kind = i % 5;
        if (kind == 4)
        {
            // An axis-aligned rectangle on round coordinates, as most building floors and walls are.
            var x0 = MathF.Round((float)((r.NextDouble() - 0.5) * 80.0) * 4f) / 4f;
            var y0 = MathF.Round((float)((r.NextDouble() - 0.5) * 80.0) * 4f) / 4f;
            var z0 = MathF.Round((float)((r.NextDouble() - 0.5) * 20.0) * 4f) / 4f;
            var w = 0.25f * (1 + r.Next(40));
            var h = 0.25f * (1 + r.Next(40));
            Vector3[] rect = (i / 5 % 3) switch
            {
                0 => [new(x0, y0, z0), new(x0 + w, y0, z0), new(x0 + w, y0 + h, z0), new(x0, y0 + h, z0)],
                1 => [new(x0, y0, z0), new(x0 + w, y0, z0), new(x0 + w, y0, z0 + h), new(x0, y0, z0 + h)],
                _ => [new(x0, y0, z0), new(x0, y0 + w, z0), new(x0, y0 + w, z0 + h), new(x0, y0, z0 + h)],
            };
            if (r.Next(2) == 0)
            {
                Array.Reverse(rect);
            }

            return rect;
        }

        var normal = kind switch
        {
            0 => new Vector3(0f, 0f, r.Next(2) == 0 ? 1f : -1f),
            1 => HorizontalUnit(r),
            2 => Vector3.Normalize(new Vector3((float)(r.NextDouble() - 0.5), (float)(r.NextDouble() - 0.5), (float)(0.5 + r.NextDouble()))),
            _ => Unit(r),
        };
        var u = Vector3.Normalize(Vector3.Cross(normal, MathF.Abs(normal.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX));
        var v = Vector3.Cross(normal, u);
        var center = new Vector3((float)((r.NextDouble() - 0.5) * 120.0), (float)((r.NextDouble() - 0.5) * 120.0), (float)((r.NextDouble() - 0.5) * 40.0));
        var radius = (float)(0.3 + r.NextDouble() * 6.0);
        var n = 3 + r.Next(6);
        var angles = new double[n];
        for (var k = 0; k < n; k++)
        {
            angles[k] = r.NextDouble() * Math.PI * 2.0;
        }

        Array.Sort(angles);
        var verts = new Vector3[n];
        for (var k = 0; k < n; k++)
        {
            verts[k] = center + (u * (radius * (float)Math.Cos(angles[k]))) + (v * (radius * (float)Math.Sin(angles[k])));
        }

        if (r.Next(2) == 0)
        {
            Array.Reverse(verts);
        }

        return verts;
    }

    /// <summary>A point on or near the polygon: a corner, a point on an edge, or inside or outside it, off its plane by up to <paramref name="off"/>.</summary>
    private static Vector3 NearPolygon(Random r, PhysPolygon poly, float off)
    {
        var verts = poly.Vertices;
        var k = r.Next(verts.Length);
        var a = verts[k];
        var b = verts[(k + 1) % verts.Length];
        var centroid = Vector3.Zero;
        foreach (var p in verts)
        {
            centroid += p;
        }

        centroid /= verts.Length;
        var inPlane = r.Next(4) switch
        {
            0 => a,
            1 => Vector3.Lerp(a, b, (float)r.NextDouble()),
            2 => Vector3.Lerp(centroid, a, (float)(r.NextDouble() * 1.4)),
            _ => Vector3.Lerp(centroid, Vector3.Lerp(a, b, (float)r.NextDouble()), (float)(0.9 + r.NextDouble() * 0.2)),
        };
        return off == 0f ? inPlane : inPlane + (poly.Plane.Normal * (float)((r.NextDouble() - 0.5) * 2.0 * off));
    }

    /// <summary>A sphere about the player's size (or any size) centred near the polygon, at or within a radius and a half of its plane.</summary>
    private static PhysSphere NearPolygonSphere(Random r, PhysPolygon poly)
    {
        var radius = r.Next(3) == 0 ? 0.48f : (float)(0.05 + r.NextDouble() * 2.0);
        var at = NearPolygon(r, poly, 0f);
        var height = r.Next(5) switch
        {
            0 => radius,
            1 => -radius,
            2 => 0f,
            _ => (float)((r.NextDouble() - 0.5) * 3.0 * radius),
        };
        return new PhysSphere(at + (poly.Plane.Normal * height), radius);
    }

    private static Vector3 Up(Random r, int i) => i % 3 == 0 ? Unit(r) : Vector3.UnitZ;

    /// <summary>Planes as the dats hold them: level, upright, sloped, or at any angle, at any height.</summary>
    private static Plane RandomPlane(Random r, int i)
    {
        var normal = (i % 4) switch
        {
            0 => Vector3.UnitZ,
            1 => HorizontalUnit(r),
            2 => Vector3.Normalize(new Vector3((float)(r.NextDouble() - 0.5), (float)(r.NextDouble() - 0.5), (float)(0.2 + r.NextDouble()))),
            _ => Unit(r),
        };
        return new Plane(normal, (float)((r.NextDouble() - 0.5) * 100.0));
    }

    /// <summary>A point within <paramref name="spread"/> of the plane (and sometimes on it).</summary>
    private static Vector3 NearPlane(Random r, Plane plane, float spread)
    {
        var onPlane = (-plane.D * plane.Normal) + (Vector3.Normalize(Vector3.Cross(plane.Normal, Unit(r))) * (float)(r.NextDouble() * 40.0));
        return r.Next(3) == 0 ? onPlane : onPlane + (plane.Normal * (float)((r.NextDouble() - 0.5) * 2.0 * spread));
    }

    /// <summary>A ray from near the plane: towards it, away, along it, or crossing it.</summary>
    private static Ray RandomRay(Random r, Plane plane, int i)
    {
        var start = NearPlane(r, plane, 5f);
        var dir = (i / 4 % 4) switch
        {
            0 => -plane.Normal + (Unit(r) * 0.5f),
            1 => plane.Normal + (Unit(r) * 0.5f),
            2 => Vector3.Normalize(Vector3.Cross(plane.Normal, Unit(r))),
            _ => Unit(r),
        };
        return Ray.FromOffset(start, dir * (float)(0.01 + r.NextDouble() * 10.0));
    }

    private static Vector3 HorizontalUnit(Random r)
    {
        var a = r.NextDouble() * Math.PI * 2.0;
        return r.Next(4) == 0 ? (r.Next(2) == 0 ? Vector3.UnitX : -Vector3.UnitY) : new Vector3((float)Math.Cos(a), (float)Math.Sin(a), 0f);
    }

    private static bool SameF(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    private static bool SameD(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    private static bool SameV(Vector3 a, Vector3 b) => SameF(a.X, b.X) && SameF(a.Y, b.Y) && SameF(a.Z, b.Z);

    private static bool SameP(Plane a, Plane b) => SameV(a.Normal, b.Normal) && SameF(a.D, b.D);

    private static bool SameRay(Ray a, Ray b) => SameV(a.Point, b.Point) && SameV(a.Direction, b.Direction) && SameF(a.Length, b.Length);

    private static string P(Plane p) => $"{V(p.Normal)} d {p.D.ToString("R", C)}";

    private static string R(Ray ray) => $"{V(ray.Point)} dir {V(ray.Direction)} len {ray.Length.ToString("R", C)}";

    private static string S(PhysSphere s) => $"{V(s.Center)} r {s.Radius.ToString("R", C)}";

    private static string Vs(ReadOnlySpan<Vector3> vs)
    {
        var parts = new string[vs.Length];
        for (var k = 0; k < vs.Length; k++)
        {
            parts[k] = V(vs[k]);
        }

        return "[" + string.Join(", ", parts) + "]";
    }

    /// <summary>
    /// The client's <c>CPolygon</c> (48 bytes, from <c>CPolygon::CPolygon</c> 11.6096 0x005390E0 and the reads of <c>point_in_polygon</c> 0x00539AD0 and
    /// <c>polygon_hits_ray</c> 0x0053A320): its corners are an array of pointers to <c>CVertex</c>, whose position is its first 12 bytes.
    /// </summary>
    private sealed class NativePolygon
    {
        private const int MaxCorners = 16;
        private readonly Vector3* _corners = (Vector3*)NativeMemory.AllocZeroed(MaxCorners * 32);
        private readonly Vector3** _pointers = (Vector3**)NativeMemory.AllocZeroed(MaxCorners * (nuint)sizeof(nint));

        public NativePolygon()
        {
            Native = (Layout*)NativeMemory.AllocZeroed((nuint)sizeof(Layout));
        }

        public Layout* Native { get; }

        public void Set(ReadOnlySpan<Vector3> corners, int sides, Plane plane)
        {
            for (var k = 0; k < corners.Length; k++)
            {
                // CVertex is larger than its position; 32 bytes apart keeps each corner's pointer at its own record.
                var at = (Vector3*)((byte*)_corners + (k * 32));
                *at = corners[k];
                _pointers[k] = at;
            }

            Native->Vertices = _pointers;
            Native->VertexIds = null;
            Native->Screen = null;
            Native->PolyId = 0;
            Native->NumPts = (byte)corners.Length;
            Native->Stippling = 0;
            Native->SidesType = sides;
            Native->PosUv = null;
            Native->NegUv = null;
            Native->PosSurface = -1;
            Native->NegSurface = -1;
            Native->Plane = plane;
        }

        [StructLayout(LayoutKind.Explicit, Size = 48)]
        public struct Layout
        {
            [FieldOffset(0)] public Vector3** Vertices;
            [FieldOffset(4)] public ushort* VertexIds;
            [FieldOffset(8)] public void* Screen;
            [FieldOffset(12)] public short PolyId;
            [FieldOffset(14)] public byte NumPts;
            [FieldOffset(15)] public byte Stippling;
            [FieldOffset(16)] public int SidesType;
            [FieldOffset(20)] public void* PosUv;
            [FieldOffset(24)] public void* NegUv;
            [FieldOffset(28)] public short PosSurface;
            [FieldOffset(30)] public short NegSurface;
            [FieldOffset(32)] public Plane Plane;
        }
    }
}

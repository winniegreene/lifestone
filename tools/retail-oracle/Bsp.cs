using System.Numerics;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Bsp;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Primitives;

namespace Lifestone.RetailOracle;

/// <summary>
/// The sweep's BSP stage (docs/retail-oracle.md): the client's own physics BSP trees, built by its own unpacker from every GfxObj with physics, queried
/// by the client's own functions through each node's vtable (<c>BSPNODE</c> 0x007CA8B0, <c>BSPLEAF</c> 0x007CA964: slot 1 sphere_intersects_poly,
/// 2 sphere_intersects_solid, 3 point_intersects_solid, 4 sphere_intersects_solid_poly, 6 find_walkable, 7 hits_walkable) against Lifestone's
/// <see cref="PhysicsBspNode"/> on the same model. A hit polygon is compared by its id.
/// </summary>
internal static unsafe partial class Program
{
    private static readonly (string Name, Func<RetailImage, Options, int> Run)[] BspVerbs =
    [
        ("bsp-point-solid", BspPointSolid),
        ("bsp-sphere-poly", BspSpherePoly),
        ("bsp-sphere-solid", BspSphereSolid),
        ("bsp-sphere-solid-poly", BspSphereSolidPoly),
        ("bsp-hits-walkable", BspHitsWalkable),
        ("bsp-find-walkable", BspFindWalkable),
    ];

    private const int GfxPhysicsBsp = 0x78; // CGfxObj::physics_bsp, a BSPTREE whose first field is its root node

    private static List<(uint Id, nint Root, GfxObjPhysics Ours)>? _models;

    /// <summary>Every GfxObj with physics, the client's root node and Lifestone's decode.</summary>
    private static List<(uint Id, nint Root, GfxObjPhysics Ours)> Models()
    {
        if (_models is not null)
        {
            return _models;
        }

        _models = [];
        foreach (var id in ClientWorld.Dats.GetAllPortalIds<DatReaderWriter.DBObjs.GfxObj>())
        {
            var bytes = ClientWorld.Dats.TryGetPortalBytes(id);
            if (bytes is null || PhysicsGeometryLibrary.DecodeGfxObj(id, bytes) is not { } ours)
            {
                continue;
            }

            var theirs = (byte*)ClientWorld.Get(id);
            var tree = *(nint**)(theirs + GfxPhysicsBsp);
            if (tree is not null && *tree != 0)
            {
                _models.Add((id, *tree, ours));
            }
        }

        return _models;
    }

    private static nint Slot(nint node, int slot) => (*(nint**)node)[slot];

    private static int PolyId(nint polygon) => polygon == 0 ? -1 : ((NativePolygon.Layout*)polygon)->PolyId;

    /// <summary>One sample per call, cycling through the models: a sphere about the model's bounding sphere (inside, on, outside), the player's size or any.</summary>
    private static int EachModel(string name, Options o, Func<Random, int, (uint Id, nint Root, GfxObjPhysics Ours), PhysSphere, (bool Same, string Describe)> one)
    {
        var models = Models();
        return Each(name, o, (r, i) =>
        {
            var model = models[i % models.Count];
            var bound = model.Ours.Bsp.Sphere;
            var radius = r.Next(3) == 0 ? 0.48f : (float)(0.05 + r.NextDouble() * 1.5);
            var sphere = new PhysSphere(bound.Center + (Unit(r) * bound.Radius * (float)(r.NextDouble() * 1.2)), radius);
            Crash.Doing = $"{name} on GfxObj 0x{model.Id:X8}";
            var (same, describe) = one(r, i, model, sphere);
            return (same, same ? string.Empty : $"GfxObj 0x{model.Id:X8} sphere {S(sphere)}: {describe}");
        });
    }

    private static int BspPointSolid(RetailImage image, Options o) => EachModel("bsp-point-solid", o, (r, i, m, s) =>
    {
        var point = s.Center;
        var theirs = ((delegate* unmanaged[Thiscall]<nint, Vector3*, int>)Slot(m.Root, 3))(m.Root, &point) != 0;
        var ours = m.Ours.Bsp.Root.PointIntersectsSolid(s.Center);
        return (theirs == ours, $"point {V(s.Center)}: retail {theirs} ours {ours}");
    });

    private static int BspSpherePoly(RetailImage image, Options o) => EachModel("bsp-sphere-poly", o, (r, i, m, s) =>
    {
        var movement = Unit(r) * (float)r.NextDouble();
        var cs = s;
        var mv = movement;
        nint polygon = 0;
        var contact = new Vector3(float.NaN);
        var theirs = ((delegate* unmanaged[Thiscall]<nint, PhysSphere*, Vector3*, nint*, Vector3*, int>)Slot(m.Root, 1))(m.Root, &cs, &mv, &polygon, &contact) != 0;
        PhysPolygon? oursPolygon = null;
        var oursContact = new Vector3(float.NaN);
        var ours = m.Ours.Bsp.Root.SphereIntersectsPoly(s, movement, ref oursPolygon, ref oursContact);
        var same = theirs == ours && PolyId(polygon) == (oursPolygon?.PolyId ?? -1) && (!theirs || SameV(contact, oursContact));
        return (same, $"movement {V(movement)}: retail {theirs} poly {PolyId(polygon)} {V(contact)} ours {ours} poly {oursPolygon?.PolyId ?? -1} {V(oursContact)}");
    });

    private static int BspSphereSolid(RetailImage image, Options o) => EachModel("bsp-sphere-solid", o, (r, i, m, s) =>
    {
        var centerCheck = (i & 1) != 0;
        var cs = s;
        var theirs = ((delegate* unmanaged[Thiscall]<nint, PhysSphere*, int, int>)Slot(m.Root, 2))(m.Root, &cs, centerCheck ? 1 : 0) != 0;
        var ours = m.Ours.Bsp.Root.SphereIntersectsSolid(s, centerCheck);
        return (theirs == ours, $"center check {centerCheck}: retail {theirs} ours {ours}");
    });

    private static int BspSphereSolidPoly(RetailImage image, Options o) => EachModel("bsp-sphere-solid-poly", o, (r, i, m, s) =>
    {
        var centerCheck = (i & 1) != 0;
        var radius = s.Radius * (float)(0.5 + r.NextDouble());
        var cs = s;
        var centerSolid = 0;
        nint hit = 0;
        var theirs = ((delegate* unmanaged[Thiscall]<nint, PhysSphere*, float, int*, nint*, int, int>)Slot(m.Root, 4))(m.Root, &cs, radius, &centerSolid, &hit, centerCheck ? 1 : 0) != 0;
        var oursCenterSolid = false;
        PhysPolygon? oursHit = null;
        var ours = m.Ours.Bsp.Root.SphereIntersectsSolidPoly(s, radius, ref oursCenterSolid, ref oursHit, centerCheck);
        var same = theirs == ours && (centerSolid != 0) == oursCenterSolid && PolyId(hit) == (oursHit?.PolyId ?? -1);
        return (same, $"radius {radius:R} center check {centerCheck}: retail {theirs} solid {centerSolid} poly {PolyId(hit)} ours {ours} solid {oursCenterSolid} poly {oursHit?.PolyId ?? -1}");
    });

    private static int BspHitsWalkable(RetailImage image, Options o) => EachModel("bsp-hits-walkable", o, (r, i, m, s) =>
    {
        var up = Up(r, i);
        var allowance = r.Next(2) == 0 ? PhysicsGlobals.FloorZ : (float)r.NextDouble();
        var path = PolygonPath(1f, allowance);
        var cs = s;
        var u = up;
        var theirs = ((delegate* unmanaged[Thiscall]<nint, byte*, PhysSphere*, Vector3*, int>)Slot(m.Root, 7))(m.Root, Move.Path, &cs, &u) != 0;
        var ours = m.Ours.Bsp.Root.HitsWalkable(path, s, up);
        return (theirs == ours, $"up {V(up)} allowance {allowance:R}: retail {theirs} ours {ours}");
    });

    private static int BspFindWalkable(RetailImage image, Options o) => EachModel("bsp-find-walkable", o, (r, i, m, s) =>
    {
        var up = Up(r, i);
        var movement = (i % 3 == 0 ? -Vector3.UnitZ : Unit(r)) * (float)(r.NextDouble() * 0.6);
        var interp = (float)(0.05 + r.NextDouble() * 0.95);
        var allowance = r.Next(2) == 0 ? PhysicsGlobals.FloorZ : (float)r.NextDouble();
        var path = PolygonPath(interp, allowance);
        var cs = s;
        var mv = movement;
        var u = up;
        nint polygon = 0;
        var changed = 0;
        ((delegate* unmanaged[Thiscall]<nint, byte*, PhysSphere*, nint*, Vector3*, Vector3*, int*, void>)Slot(m.Root, 6))(m.Root, Move.Path, &cs, &polygon, &mv, &u, &changed);
        var theirInterp = *(float*)(Move.Path + 0x1BC);
        var oursSphere = s;
        PhysPolygon? oursPolygon = null;
        var oursChanged = false;
        m.Ours.Bsp.Root.FindWalkable(path, ref oursSphere, ref oursPolygon, movement, up, ref oursChanged);
        var same = (changed != 0) == oursChanged && PolyId(polygon) == (oursPolygon?.PolyId ?? -1) && SameV(cs.Center, oursSphere.Center) && SameF(theirInterp, path.WalkInterp);
        return (same, $"movement {V(movement)} up {V(up)} interp {interp:R}: retail changed {changed} poly {PolyId(polygon)} {V(cs.Center)} {theirInterp:R} ours {oursChanged} poly {oursPolygon?.PolyId ?? -1} {V(oursSphere.Center)} {path.WalkInterp:R}");
    });
}

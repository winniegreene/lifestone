using System.Numerics;
using System.Runtime.InteropServices;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Primitives;
using Lifestone.Data.Physics.Transitions;
using Lifestone.Data.World;

namespace Lifestone.RetailOracle;

/// <summary>
/// The sweep's second stage (docs/retail-oracle.md): the moves that work on a transition's object, sphere path and collision record. The client's
/// three structures are built in the oracle's own memory at the offsets read from the 11.6096 machine code ("Layouts"); Lifestone's
/// <see cref="Transition"/> is given the same state; after the call every field the move can write is compared bit for bit.
/// </summary>
internal static unsafe partial class Program
{
    private static readonly (string Name, Func<RetailImage, Options, int> Run)[] MoveVerbs =
    [
        ("globals", Globals),
        ("set-collision-normal", SetCollisionNormal),
        ("set-sliding-normal", SetSlidingNormal),
        ("validate-walkable", ValidateWalkable),
        ("sphere-step-down", SphereStepDown),
        ("sphere-land", SphereLand),
        ("sphere-intersects-sphere", SphereIntersectsSphere),
        ("sphere-collide-point", SphereCollidePoint),
        ("sphere-slide", SphereSlide),
        ("sphere-slide-normal", SphereSlideNormal),
        ("sphere-slide-check", SphereSlideCheck),
        ("cyl-step-down", CylStepDown),
        ("cyl-normal", CylNormal),
        ("cyl-collide-point", CylCollidePoint),
        ("cyl-slide", CylSlide),
        ("cyl-land", CylLand),
        ("adjust-sphere-to-plane", AdjustSphereToPlane),
        ("walkable-hits-sphere", WalkableHitsSphere),
    ];

    /// <summary>
    /// <c>CPolygon::adjust_sphere_to_plane</c> (11.6096 0x00538F50; <c>int __thiscall (CPolygon*, SPHEREPATH*, CSphere *valid_pos, Vector3 *movement)</c>): the
    /// sphere moved back along the movement onto the plane, and the path's walk interpolation shortened.
    /// </summary>
    private static int AdjustSphereToPlane(RetailImage image, Options o)
    {
        var f = image.At(0x00538F50);
        return EachPolygon("adjust-sphere-to-plane", o, (r, i, poly) =>
        {
            var sphere = NearPolygonSphere(r, poly);
            var movement = (i % 3) switch
            {
                0 => -poly.Plane.Normal * (float)(r.NextDouble() * 0.6),
                1 => poly.Plane.Normal * (float)(r.NextDouble() * 0.6),
                _ => Unit(r) * (float)(r.NextDouble() * 0.6),
            };
            var interp = (float)(0.05 + r.NextDouble() * 0.95);
            var path = PolygonPath(interp, (float)r.NextDouble());
            var s = sphere;
            var m = movement;
            var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, byte*, PhysSphere*, Vector3*, int>)f)(Poly.Native, Move.Path, &s, &m) != 0;
            var oursSphere = sphere;
            var ours = poly.AdjustSphereToPlane(path, ref oursSphere, movement);
            var theirInterp = *(float*)(Move.Path + 0x1BC);
            var same = theirs == ours && SameV(s.Center, oursSphere.Center) && SameF(theirInterp, path.WalkInterp);
            return (same, same ? string.Empty : $"plane {P(poly.Plane)} sphere {S(sphere)} movement {V(movement)} interp {interp:R}: retail {theirs} {V(s.Center)} {theirInterp:R} ours {ours} {V(oursSphere.Center)} {path.WalkInterp:R}");
        });
    }

    /// <summary><c>CPolygon::walkable_hits_sphere</c> (11.6096 0x0053A2A0; <c>int __thiscall (CPolygon*, SPHEREPATH*, CSphere*, Vector3 *up)</c>).</summary>
    private static int WalkableHitsSphere(RetailImage image, Options o)
    {
        var f = image.At(0x0053A2A0);
        return EachPolygon("walkable-hits-sphere", o, (r, i, poly) =>
        {
            var sphere = NearPolygonSphere(r, poly);
            var up = Up(r, i);
            var allowance = r.Next(2) == 0 ? PhysicsGlobals.FloorZ : (float)r.NextDouble();
            var path = PolygonPath(1f, allowance);
            var s = sphere;
            var u = up;
            var theirs = ((delegate* unmanaged[Thiscall]<NativePolygon.Layout*, byte*, PhysSphere*, Vector3*, int>)f)(Poly.Native, Move.Path, &s, &u) != 0;
            var ours = poly.WalkableHitsSphere(path, sphere, up);
            return (theirs == ours, theirs == ours ? string.Empty : $"plane {P(poly.Plane)} sphere {S(sphere)} up {V(up)} allowance {allowance:R}: retail {theirs} ours {ours}");
        });
    }

    /// <summary>The client's path (in <see cref="Move"/>) and Lifestone's with only the walk interpolation and walkable allowance set.</summary>
    private static SpherePath PolygonPath(float walkInterp, float walkableAllowance)
    {
        NativeMemory.Clear(Move.Path, 0x250);
        *(float*)(Move.Path + 0x1BC) = walkInterp;
        *(float*)(Move.Path + 0x1B8) = walkableAllowance;
        return new SpherePath { WalkInterp = walkInterp, WalkableAllowance = walkableAllowance };
    }

    /// <summary>A cylinder about the moving sphere, as <c>CCylSphere::intersects_sphere</c> meets one: beside it, under it, or with the sphere over its top.</summary>
    private static PhysCylSphere CylinderNear(Random r, PhysSphere moving, int i)
    {
        var radius = (float)(0.1 + r.NextDouble() * 1.5);
        var height = (float)(0.3 + r.NextDouble() * 3.0);
        var reach = (radius + moving.Radius) * (float)(0.85 + r.NextDouble() * 0.2);
        var side = HorizontalUnit(r);
        var low = (i % 3) switch
        {
            0 => moving.Center - (side * reach) - new Vector3(0f, 0f, (float)(r.NextDouble() * height)),
            1 => moving.Center - (side * (float)(r.NextDouble() * radius)) - new Vector3(0f, 0f, height + (moving.Radius * (float)(0.8 + r.NextDouble() * 0.3))),
            _ => moving.Center - (Unit(r) * reach) - new Vector3(0f, 0f, height * 0.5f),
        };
        return new PhysCylSphere(low, height, radius);
    }

    private static (PhysCylSphere Cyl, PhysSphere Check, int SphereNum, Vector3 Disp, float Radsum) CylinderCase(Random r, int i, MoveCase c)
    {
        var sphereNum = c.NumSphere > 1 && r.Next(3) == 0 ? 1 : 0;
        var check = sphereNum == 0 ? c.Global0 : c.Global1;
        var cyl = CylinderNear(r, check, i);
        return (cyl, check, sphereNum, check.Center - cyl.LowPoint, cyl.Radius - PhysicsGlobals.Epsilon + check.Radius);
    }

    /// <summary><c>CCylSphere::step_sphere_down</c> (11.6096 0x0053B710; <c>(this, OBJECTINFO*, SPHEREPATH*, COLLISIONINFO*, CSphere *check_pos, Vector3 *disp, float radsum)</c>).</summary>
    private static int CylStepDown(RetailImage image, Options o)
    {
        var f = image.At(0x0053B710);
        return EachMove("cyl-step-down", o, (r, i, c, t) =>
        {
            var (cyl, check, _, disp, radsum) = CylinderCase(r, i, c);
            var self = cyl;
            var s = check;
            var d = disp;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysCylSphere*, byte*, byte*, byte*, PhysSphere*, Vector3*, float, int>)f)(&self, Move.Object, Move.Path, Move.Collisions, &s, &d, radsum);
            var ours = (int)cyl.StepSphereDown(t, check, disp, radsum);
            return (theirs, ours);
        });
    }

    /// <summary><c>CCylSphere::normal_of_collision</c> (11.6096 0x0053B8B0; <c>int (this, SPHEREPATH*, CSphere *check_pos, Vector3 *disp, float radsum, int sphere_num, Vector3 *normal)</c>).</summary>
    private static int CylNormal(RetailImage image, Options o)
    {
        var f = image.At(0x0053B8B0);
        return EachMove("cyl-normal", o, (r, i, c, t) =>
        {
            var (cyl, check, sphereNum, disp, radsum) = CylinderCase(r, i, c);
            var self = cyl;
            var s = check;
            var d = disp;
            var normal = new Vector3(float.NaN);
            var theirs = ((delegate* unmanaged[Thiscall]<PhysCylSphere*, byte*, PhysSphere*, Vector3*, float, int, Vector3*, int>)f)(&self, Move.Path, &s, &d, radsum, sphereNum, &normal);
            var ours = cyl.NormalOfCollision(t.SpherePath, check, disp, radsum, sphereNum, out var oursNormal) ? 1 : 0;
            return (theirs != 0 ? 1 : 0, ours, normal, oursNormal);
        });
    }

    /// <summary><c>CCylSphere::collide_with_point</c> (11.6096 0x0053BA10; <c>(this, OBJECTINFO*, SPHEREPATH*, COLLISIONINFO*, CSphere *check_pos, Vector3 *disp, float radsum, int sphere_num)</c>).</summary>
    private static int CylCollidePoint(RetailImage image, Options o)
    {
        var f = image.At(0x0053BA10);
        return EachMove("cyl-collide-point", o, (r, i, c, t) =>
        {
            var (cyl, check, sphereNum, disp, radsum) = CylinderCase(r, i, c);
            var self = cyl;
            var s = check;
            var d = disp;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysCylSphere*, byte*, byte*, byte*, PhysSphere*, Vector3*, float, int, int>)f)(&self, Move.Object, Move.Path, Move.Collisions, &s, &d, radsum, sphereNum);
            var ours = (int)cyl.CollideWithPoint(t, check, disp, radsum, sphereNum);
            return (theirs, ours);
        });
    }

    /// <summary><c>CCylSphere::slide_sphere</c> (11.6096 0x0053C000; as collide_with_point's arguments).</summary>
    private static int CylSlide(RetailImage image, Options o)
    {
        var f = image.At(0x0053C000);
        return EachMove("cyl-slide", o, (r, i, c, t) =>
        {
            var (cyl, check, sphereNum, disp, radsum) = CylinderCase(r, i, c);
            var self = cyl;
            var s = check;
            var d = disp;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysCylSphere*, byte*, byte*, byte*, PhysSphere*, Vector3*, float, int, int>)f)(&self, Move.Object, Move.Path, Move.Collisions, &s, &d, radsum, sphereNum);
            var ours = (int)cyl.SlideSphere(t, check, disp, radsum, sphereNum);
            return (theirs, ours);
        });
    }

    /// <summary><c>CCylSphere::land_on_cylinder</c> (11.6096 0x0053C130; as step_sphere_down's arguments).</summary>
    private static int CylLand(RetailImage image, Options o)
    {
        var f = image.At(0x0053C130);
        return EachMove("cyl-land", o, (r, i, c, t) =>
        {
            var (cyl, check, _, disp, radsum) = CylinderCase(r, i, c);
            var self = cyl;
            var s = check;
            var d = disp;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysCylSphere*, byte*, byte*, byte*, PhysSphere*, Vector3*, float, int>)f)(&self, Move.Object, Move.Path, Move.Collisions, &s, &d, radsum);
            var ours = (int)cyl.LandOnCylinder(t, check, disp, radsum);
            return (theirs, ours);
        });
    }

    private static readonly NativeMove Move = new();

    /// <summary>
    /// The client's start-up initialisers the swept code depends on, run once on the mapped image (each takes nothing and calls nothing):
    /// <c>$E73</c> (11.6096 0x0070E830) sets the walkable floor z (0x008EEE6C, in the uninitialised data, so zero until it runs) to the x87
    /// cosine of a constant.
    /// </summary>
    /// <remarks>
    /// For the world (World.cs): 0x0070F110 makes the shared empty string (PStringBase's null buffer, 0x008EF11C; 24 bytes from operator new) and
    /// 0x0070F150 its alias (0x008EF120, one more reference; its exit registration is inert). Every constructor that holds a string takes a
    /// reference to it.
    /// </remarks>
    private static void RunInitialisers(RetailImage image) => RunInitialisers(image, all: false);

    // The C runtime's own start-up tables, as the entry point (0x005DF16A) hands them to _initterm (through 0x005DF7B8): the C initialisers
    // 0x00817CB8..0x00817CBC and the C++ initialisers 0x0080B000..0x00817CB4 (__xc_a..__xc_z), each a function pointer or 0.
    private const uint CInitialisers = 0x00817CB8, CInitialisersEnd = 0x00817CBC, CppInitialisers = 0x0080B000, CppInitialisersEnd = 0x00817CB4;

    /// <summary>
    /// With <paramref name="all"/> (the default), every start-up initialiser of the client's own tables, in its own order, except those listed in
    /// <c>initialisers-skip.txt</c> (in this folder, copied beside the build; one 11.6096 address a line: an initialiser that reaches an import the
    /// oracle traps). The address about to run is written to <c>initialiser-progress.txt</c> beside the build first, so a stop names it. Without it
    /// (<c>--initialisers=hand</c>), the hand-picked list below, the first stages' set.
    /// </summary>
    private static void RunInitialisers(RetailImage image, bool all)
    {
        if (all)
        {
            var folder = AppContext.BaseDirectory;
            var skipPath = Path.Combine(folder, "initialisers-skip.txt");
            var skip = File.Exists(skipPath)
                ? File.ReadAllLines(skipPath).Where(l => l.StartsWith("0x", StringComparison.Ordinal)).Select(l => Convert.ToUInt32(l.Split(' ')[0][2..], 16)).ToHashSet()
                : [];
            var progress = Path.Combine(folder, "initialiser-progress.txt");
            var ran = 0;
            foreach (var (start, end) in (ReadOnlySpan<(uint, uint)>)[(CInitialisers, CInitialisersEnd), (CppInitialisers, CppInitialisersEnd)])
            {
                for (var slot = start; slot < end; slot += 4)
                {
                    var target = *(uint*)image.At(slot);
                    if (target == 0)
                    {
                        continue;
                    }

                    var linked = target - (uint)image.Base + RetailImage.LinkedBase;
                    if (skip.Contains(linked))
                    {
                        continue;
                    }

                    File.WriteAllText(progress, $"0x{linked:X8}\n");
                    Crash.Doing = $"the start-up initialiser 0x{linked:X8}";
                    ((delegate* unmanaged[Cdecl]<void>)(nint)target)();
                    ran++;
                }
            }

            File.WriteAllText(progress, $"done: {ran} run, {skip.Count} skipped\n");
            Crash.Doing = "starting";
            return;
        }

        // 0x006C5960 constructs the archive version-row table (0x008187AC, 128 buckets; its destructor's exit registration is inert), which
        // MasterDBMap's own initialiser fills; 0x006FF950 the visible environment cells' table (CEnvCell::visible_cell_table 0x0081ED3C, 128
        // buckets), which CEnvCell::GetVisible reads.
        foreach (var initialiser in (uint[])[0x0070E830, 0x0070F110, 0x0070F150, 0x006C5960, 0x006FF950])
        {
            ((delegate* unmanaged[Cdecl]<void>)image.At(initialiser))();
        }
    }

    /// <summary>The globals the initialisers set, against the port's constants.</summary>
    private static int Globals(RetailImage image, Options o)
    {
        var tally = new Tally("globals");
        var floorZ = *(float*)image.At(0x008EEE6C);
        tally.Add(SameF(floorZ, PhysicsGlobals.FloorZ), () => $"floor z: retail {floorZ:R} ours {PhysicsGlobals.FloorZ:R}");
        var landingZ = *(float*)image.At(0x007CA580);
        tally.Add(SameF(landingZ, PhysicsGlobals.LandingZ), () => $"landing z: retail {landingZ:R} ours {PhysicsGlobals.LandingZ:R}");
        return tally.Report();
    }

    /// <summary><c>COLLISIONINFO::set_collision_normal</c> (11.6096 0x0050AAD0).</summary>
    private static int SetCollisionNormal(RetailImage image, Options o)
    {
        var f = image.At(0x0050AAD0);
        return EachMove("set-collision-normal", o, (r, i, c, t) =>
        {
            var n = Unit(r) * (float)(i % 3 == 0 ? r.NextDouble() * 0.0004 : r.NextDouble() * 3.0);
            ((delegate* unmanaged[Thiscall]<byte*, Vector3*, void>)f)(Move.Collisions, &n);
            t.CollisionInfo.SetCollisionNormal(n);
            return (0, 0);
        });
    }

    /// <summary><c>COLLISIONINFO::set_sliding_normal</c> (11.6096 0x0050AB30).</summary>
    private static int SetSlidingNormal(RetailImage image, Options o)
    {
        var f = image.At(0x0050AB30);
        return EachMove("set-sliding-normal", o, (r, i, c, t) =>
        {
            var n = Unit(r) * (float)(i % 3 == 0 ? r.NextDouble() * 0.0004 : r.NextDouble() * 3.0);
            ((delegate* unmanaged[Thiscall]<byte*, Vector3*, void>)f)(Move.Collisions, &n);
            t.CollisionInfo.SetSlidingNormal(n);
            return (0, 0);
        });
    }

    /// <summary>
    /// <c>OBJECTINFO::validate_walkable</c> (11.6096 0x0050DAE0; <c>int __thiscall (OBJECTINFO*, CSphere *check_pos, Plane *contact_plane, int is_water,
    /// float water_depth, SPHEREPATH*, COLLISIONINFO*, unsigned land_cell_id)</c>): the path's first sphere against a terrain plane under it.
    /// </summary>
    private static int ValidateWalkable(RetailImage image, Options o)
    {
        var f = image.At(0x0050DAE0);
        return EachMove("validate-walkable", o, (r, i, c, t) =>
        {
            var check = c.Global0;
            var normal = i % 4 == 0 ? Vector3.UnitZ : Vector3.Normalize(new Vector3((float)(r.NextDouble() - 0.5), (float)(r.NextDouble() - 0.5), (float)(0.2 + r.NextDouble())));
            var lowest = check.Center - new Vector3(0f, 0f, check.Radius);
            var depth = (i % 5) switch { 0 => 0f, 1 => (float)((r.NextDouble() - 0.5) * 0.0008), _ => (float)((r.NextDouble() - 0.6) * 0.6) };
            var plane = new Plane(normal, -Vector3.Dot(normal, lowest) + depth);
            var isWater = r.Next(4) == 0;
            var waterDepth = isWater ? (float)(r.NextDouble() * 0.3) : 0f;
            var landCell = c.CheckCell;
            var s = check;
            var p = plane;
            var theirs = ((delegate* unmanaged[Thiscall]<byte*, PhysSphere*, Plane*, int, float, byte*, byte*, uint, int>)f)(Move.Object, &s, &p, isWater ? 1 : 0, waterDepth, Move.Path, Move.Collisions, landCell);
            var ours = (int)t.ObjectInfo.ValidateWalkable(check, plane, isWater, waterDepth, t, landCell);
            return (theirs, ours);
        });
    }

    /// <summary><c>CSphere::step_sphere_down</c> (11.6096 0x00537A60; <c>(this, OBJECTINFO*, SPHEREPATH*, COLLISIONINFO*, CSphere *check_pos, Vector3 *disp, float radsum)</c>).</summary>
    private static int SphereStepDown(RetailImage image, Options o)
    {
        var f = image.At(0x00537A60);
        return EachMove("sphere-step-down", o, (r, i, c, t) =>
        {
            var obstacle = ObstacleBelow(r, c.Global0);
            var check = c.Global0;
            var disp = check.Center - obstacle.Center;
            var radsum = obstacle.Radius + check.Radius - PhysicsGlobals.Epsilon;
            var self = obstacle;
            var s = check;
            var d = disp;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysSphere*, byte*, byte*, byte*, PhysSphere*, Vector3*, float, int>)f)(&self, Move.Object, Move.Path, Move.Collisions, &s, &d, radsum);
            var oursDisp = disp;
            var ours = (int)obstacle.StepSphereDown(t, check, ref oursDisp, radsum);
            return (theirs, ours, d, oursDisp);
        });
    }

    /// <summary><c>CSphere::land_on_sphere</c> (11.6096 0x005386E0).</summary>
    private static int SphereLand(RetailImage image, Options o)
    {
        var f = image.At(0x005386E0);
        return EachMove("sphere-land", o, (r, i, c, t) =>
        {
            var obstacle = i % 7 == 0 ? new PhysSphere(c.CurrCenter0 + (Unit(r) * 0.00005f), 0.5f) : ObstacleBelow(r, c.Global0);
            var check = c.Global0;
            var disp = check.Center - obstacle.Center;
            var radsum = obstacle.Radius + check.Radius - PhysicsGlobals.Epsilon;
            var self = obstacle;
            var s = check;
            var d = disp;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysSphere*, byte*, byte*, byte*, PhysSphere*, Vector3*, float, int>)f)(&self, Move.Object, Move.Path, Move.Collisions, &s, &d, radsum);
            var ours = (int)obstacle.LandOnSphere(t);
            return (theirs, ours);
        });
    }

    /// <summary>
    /// <c>CSphere::intersects_sphere(transition, is_creature)</c> (11.6096 0x005387C0): an object's sphere against the moving body's in each mode
    /// the path can be in: a free move (the case's contact flags pick stepping up, clipping or landing), a collide pass (resting on the sphere), a
    /// placement and an ethereal obstruction, besides the case's own step down and walkable check; for creatures and other objects.
    /// </summary>
    private static int SphereIntersectsSphere(RetailImage image, Options o)
    {
        var f = image.At(0x005387C0);
        return EachMove("sphere-intersects-sphere", o, (r, i, c, t) =>
        {
            var obstacle = (i % 3) switch
            {
                0 => ObstacleBelow(r, c.Global0),
                1 => ObstacleBeside(r, c.Global0),
                _ => new PhysSphere(c.CurrCenter0 + (Unit(r) * (float)(r.NextDouble() * 1.2)), 0.2f + (float)r.NextDouble()),
            };
            switch ((i / 3) % 5)
            {
                case 1:
                    Move.SetPathInt(0x104, 1);
                    t.SpherePath.Collide = true;
                    break;
                case 2:
                    Move.SetPathInt(0x154, 1);
                    t.SpherePath.InsertType = InsertType.Placement;
                    break;
                case 3:
                    Move.SetPathInt(0x1AC, 1);
                    t.SpherePath.ObstructionEthereal = true;
                    break;
            }

            var creature = r.Next(4) == 0;
            var self = obstacle;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysSphere*, byte*, int, int>)f)(&self, Move.Transition, creature ? 1 : 0);
            var ours = (int)obstacle.IntersectsSphere(t, creature);
            return (theirs, ours);
        });
    }

    /// <summary><c>CSphere::collide_with_point</c> (11.6096 0x00537F70; <c>(this, OBJECTINFO*, SPHEREPATH*, COLLISIONINFO*, CSphere *check_pos, Vector3 *disp, float radsum, int sphere_num)</c>).</summary>
    private static int SphereCollidePoint(RetailImage image, Options o)
    {
        var f = image.At(0x00537F70);
        return EachMove("sphere-collide-point", o, (r, i, c, t) =>
        {
            var sphereNum = c.NumSphere > 1 && r.Next(3) == 0 ? 1 : 0;
            var check = sphereNum == 0 ? c.Global0 : c.Global1;
            var obstacle = ObstacleBeside(r, check);
            var disp = check.Center - obstacle.Center;
            var radsum = obstacle.Radius + check.Radius - PhysicsGlobals.Epsilon;
            var self = obstacle;
            var s = check;
            var d = disp;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysSphere*, byte*, byte*, byte*, PhysSphere*, Vector3*, float, int, int>)f)(&self, Move.Object, Move.Path, Move.Collisions, &s, &d, radsum, sphereNum);
            var ours = (int)obstacle.CollideWithPoint(t, check, radsum, sphereNum);
            return (theirs, ours);
        });
    }

    /// <summary><c>CSphere::slide_sphere(object, path, collisions, disp, radsum, sphere_num)</c> (11.6096 0x00537C80).</summary>
    private static int SphereSlide(RetailImage image, Options o)
    {
        var f = image.At(0x00537C80);
        return EachMove("sphere-slide", o, (r, i, c, t) =>
        {
            var sphereNum = c.NumSphere > 1 && r.Next(3) == 0 ? 1 : 0;
            var check = sphereNum == 0 ? c.Global0 : c.Global1;
            var obstacle = ObstacleBeside(r, check);
            var disp = check.Center - obstacle.Center;
            var radsum = obstacle.Radius + check.Radius - PhysicsGlobals.Epsilon;
            var self = obstacle;
            var d = disp;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysSphere*, byte*, byte*, byte*, Vector3*, float, int, int>)f)(&self, Move.Object, Move.Path, Move.Collisions, &d, radsum, sphereNum);
            var ours = (int)obstacle.SlideSphere(t, disp, sphereNum);
            return (theirs, ours);
        });
    }

    /// <summary><c>CSphere::slide_sphere(path, collisions, collision_normal, curr_pos)</c> (11.6096 0x00538180), called on the moving sphere.</summary>
    private static int SphereSlideNormal(RetailImage image, Options o)
    {
        var f = image.At(0x00538180);
        return EachMove("sphere-slide-normal", o, (r, i, c, t) =>
        {
            var moving = c.Global0;
            var normal = (i % 6) switch { 0 => Vector3.Zero, 1 => -Vector3.UnitZ, _ => Unit(r) * (float)(0.5 + r.NextDouble()) };
            var currPos = c.CurrCenter0;
            var self = moving;
            var n = normal;
            var cp = currPos;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysSphere*, byte*, byte*, Vector3*, Vector3*, int>)f)(&self, Move.Path, Move.Collisions, &n, &cp);
            var oursNormal = normal;
            var ours = (int)moving.SlideSphere(t, ref oursNormal, currPos);
            return (theirs, ours, n, oursNormal);
        });
    }

    /// <summary><c>CSphere::slide_sphere(object, path, collisions, check_pos, disp, radsum, sphere_number)</c> (11.6096 0x00538750).</summary>
    private static int SphereSlideCheck(RetailImage image, Options o)
    {
        var f = image.At(0x00538750);
        return EachMove("sphere-slide-check", o, (r, i, c, t) =>
        {
            var sphereNum = c.NumSphere > 1 && r.Next(3) == 0 ? 1 : 0;
            var check = sphereNum == 0 ? c.Global0 : c.Global1;
            var obstacle = ObstacleBeside(r, check);
            var disp = check.Center - obstacle.Center;
            var radsum = obstacle.Radius + check.Radius - PhysicsGlobals.Epsilon;
            var self = obstacle;
            var s = check;
            var d = disp;
            var rs = radsum;
            var theirs = ((delegate* unmanaged[Thiscall]<PhysSphere*, byte*, byte*, byte*, PhysSphere*, Vector3*, float*, int, int>)f)(&self, Move.Object, Move.Path, Move.Collisions, &s, &d, &rs, sphereNum);
            var ours = (int)obstacle.SlideSphere(t, check, sphereNum);
            return (theirs, ours);
        });
    }

    /// <summary>An obstacle sphere under and about the moving sphere, touching it, overlapping it, or just clear of it.</summary>
    private static PhysSphere ObstacleBelow(Random r, PhysSphere moving)
    {
        var radius = (float)(0.1 + r.NextDouble() * 1.5);
        var direction = Vector3.Normalize(new Vector3((float)(r.NextDouble() - 0.5), (float)(r.NextDouble() - 0.5), (float)(0.3 + r.NextDouble())));
        var gap = (radius + moving.Radius) * (float)(0.9 + r.NextDouble() * 0.15);
        return new PhysSphere(moving.Center - (direction * gap), radius);
    }

    /// <summary>An obstacle sphere in any direction about the moving sphere, touching or overlapping it.</summary>
    private static PhysSphere ObstacleBeside(Random r, PhysSphere moving)
    {
        var radius = (float)(0.1 + r.NextDouble() * 1.5);
        var gap = (radius + moving.Radius) * (float)(0.85 + r.NextDouble() * 0.15);
        return new PhysSphere(moving.Center - (Unit(r) * gap), radius);
    }

    /// <summary>The case's state, given to both sides before the call.</summary>
    private sealed record MoveCase(
        int ObjectState, int NumSphere, PhysSphere Local0, PhysSphere Local1, PhysSphere Global0, PhysSphere Global1, Vector3 CurrCenter0, Vector3 CurrCenter1,
        Vector3 GlobalLowPoint, uint CheckCell, Vector3 CheckOrigin, uint CurrCell, Vector3 CurrOrigin, uint? BeginCell, float WalkInterp, float StepDownAmt,
        float WalkableAllowance, bool StepDown, bool CheckWalkable, bool ContactValid, Plane Contact, bool LastKnownValid, Plane LastKnown,
        bool CollisionNormalValid, Vector3 CollisionNormal, bool SlidingValid, Vector3 Sliding);

    /// <summary>
    /// A walking or falling body as the transition holds it: one or two spheres of a player's size, the check position up to a metre and a half
    /// from the current one, sometimes in the neighbouring landblock; the step's interpolation, step-down and walkable allowance; contact planes
    /// level, sloped or absent.
    /// </summary>
    private static MoveCase RandomMoveCase(Random r, int i)
    {
        int[] flags = [0x1, 0x2, 0x4, 0x40, 0x200];
        var state = 0;
        foreach (var flag in flags)
        {
            if (r.Next(flag == 0x4 ? 6 : 2) == 0)
            {
                state |= flag;
            }
        }

        var numSphere = r.Next(4) == 0 ? 1 : 2;
        var radius = r.Next(3) == 0 ? 0.48f : (float)(0.1 + r.NextDouble());
        var local0 = new PhysSphere(new Vector3(0f, 0f, radius), radius);
        var local1 = new PhysSphere(new Vector3(0f, 0f, radius * 2.8f), radius);
        const uint block = 0xA9B40000;
        var checkCell = block | (uint)(1 + r.Next(64));
        var checkOrigin = new Vector3((float)(r.NextDouble() * 192.0), (float)(r.NextDouble() * 192.0), (float)(r.NextDouble() * 120.0));
        var step = Unit(r) * (float)(r.NextDouble() * 1.5);
        var currCell = checkCell;
        var currOrigin = checkOrigin - step;
        if (r.Next(6) == 0)
        {
            // The current position in the landblock to the west: 192 m along x in its own block's frame.
            currCell = 0xA8B40000 | (uint)(1 + r.Next(64));
            currOrigin += new Vector3(192f, 0f, 0f);
        }

        var blockOffset = LandDefs.GetBlockOffset(currCell, checkCell);
        var currGlobalOrigin = currOrigin - blockOffset;
        var global0 = new PhysSphere(checkOrigin + local0.Center, radius);
        var global1 = new PhysSphere(checkOrigin + local1.Center, radius);
        static Plane Upward(Random r) => new(Vector3.Normalize(new Vector3((float)(r.NextDouble() - 0.5), (float)(r.NextDouble() - 0.5), (float)(0.3 + r.NextDouble()))), (float)((r.NextDouble() - 0.5) * 100.0));
        return new MoveCase(
            state, numSphere, local0, local1, global0, global1, currGlobalOrigin + local0.Center, currGlobalOrigin + local1.Center, checkOrigin,
            checkCell, checkOrigin, currCell, currOrigin, r.Next(3) switch { 0 => null, 1 => block | 0x0105u, _ => checkCell },
            (float)(0.05 + r.NextDouble() * 0.95), r.Next(5) == 0 ? 0f : (float)(r.NextDouble() * 0.6) * (r.Next(4) == 0 ? -1f : 1f),
            r.Next(3) switch { 0 => PhysicsGlobals.FloorZ, 1 => PhysicsGlobals.LandingZ, _ => (float)r.NextDouble() }, r.Next(3) == 0, r.Next(4) == 0,
            r.Next(3) != 0, Upward(r), r.Next(2) == 0, Upward(r), r.Next(3) == 0, Unit(r), r.Next(4) == 0, Unit(r));
    }

    /// <summary>
    /// A move per sample: a fresh case loaded into the client's structures and a fresh <see cref="Transition"/>; the verb calls both sides and
    /// returns their two answers (and any vectors they returned through a pointer); then every field either side may have written is compared.
    /// </summary>
    private static int EachMove(string name, Options o, Func<Random, int, MoveCase, Transition, (int Theirs, int Ours)> one) =>
        EachMove(name, o, (r, i, c, t) =>
        {
            var (theirs, ours) = one(r, i, c, t);
            return (theirs, ours, Vector3.Zero, Vector3.Zero);
        });

    private static int EachMove(string name, Options o, Func<Random, int, MoveCase, Transition, (int Theirs, int Ours, Vector3 TheirVector, Vector3 OurVector)> one) =>
        Each(name, o, (r, i) =>
        {
            var c = RandomMoveCase(r, i);
            Move.Load(c);
            var t = PortTransition(c);
            var (theirs, ours, theirVector, ourVector) = one(r, i, c, t);
            var differences = Move.Differences(t);
            if (theirs != ours)
            {
                differences.Insert(0, $"answer retail {theirs} ours {ours}");
            }

            if (!SameV(theirVector, ourVector))
            {
                differences.Add($"returned vector retail {V(theirVector)} ours {V(ourVector)}");
            }

            return (differences.Count == 0, differences.Count == 0 ? string.Empty : $"{Describe(c)}: {string.Join("; ", differences)}");
        });

    private static string Describe(MoveCase c) =>
        $"state 0x{c.ObjectState:X} spheres {c.NumSphere} g0 {S(c.Global0)} curr0 {V(c.CurrCenter0)} check {c.CheckCell:X8} {V(c.CheckOrigin)} curr {c.CurrCell:X8} interp {c.WalkInterp:R} stepdown {c.StepDownAmt:R} allowance {c.WalkableAllowance:R} sd {c.StepDown} cw {c.CheckWalkable} contact {c.ContactValid} {P(c.Contact)} last {c.LastKnownValid} {P(c.LastKnown)}";

    /// <summary>Lifestone's transition with the case's state.</summary>
    private static Transition PortTransition(MoveCase c)
    {
        var t = new Transition();
        var o = t.ObjectInfo;
        o.State = (ObjectInfoState)c.ObjectState;
        var p = t.SpherePath;
        p.NumSphere = c.NumSphere;
        p.LocalSphere[0] = c.Local0;
        p.LocalSphere[1] = c.Local1;
        p.GlobalSphere[0] = c.Global0;
        p.GlobalSphere[1] = c.Global1;
        p.GlobalCurrCenter[0] = c.CurrCenter0;
        p.GlobalCurrCenter[1] = c.CurrCenter1;
        p.GlobalLowPoint = c.GlobalLowPoint;
        p.CheckPos = new CellFrame(c.CheckCell, new AcFrame(c.CheckOrigin, Quaternion.Identity));
        p.CurPos = new CellFrame(c.CurrCell, new AcFrame(c.CurrOrigin, Quaternion.Identity));
        p.HasBeginPos = c.BeginCell is not null;
        p.BeginPos = new CellFrame(c.BeginCell ?? 0, new AcFrame(c.CurrOrigin, Quaternion.Identity));
        p.WalkInterp = c.WalkInterp;
        p.StepDownAmt = c.StepDownAmt;
        p.WalkableAllowance = c.WalkableAllowance;
        p.StepDown = c.StepDown;
        p.CheckWalkable = c.CheckWalkable;
        p.CellArrayValid = true;
        var k = t.CollisionInfo;
        k.ContactPlaneValid = c.ContactValid;
        k.ContactPlane = c.Contact;
        k.LastKnownContactPlaneValid = c.LastKnownValid;
        k.LastKnownContactPlane = c.LastKnown;
        k.CollisionNormalValid = c.CollisionNormalValid;
        k.CollisionNormal = c.CollisionNormal;
        k.SlidingNormalValid = c.SlidingValid;
        k.SlidingNormal = c.Sliding;
        return t;
    }

    /// <summary>
    /// The client's <c>OBJECTINFO</c> (32 bytes), <c>SPHEREPATH</c> (0x250) and <c>COLLISIONINFO</c> (0x84) in the oracle's own memory, with the sphere
    /// arrays the path points to. Offsets: <c>SPHEREPATH::SPHEREPATH</c> 0x0050CF50, <c>SPHEREPATH::init</c> 0x0050CE00, <c>set_collide</c> 0x005385E0,
    /// <c>add_offset_to_check_pos</c> 0x0050A7E0, <c>COLLISIONINFO::init</c> 0x0050A830 and its setters 0x0050A850, 0x0050AAD0, 0x0050AB30,
    /// <c>OBJECTINFO::init</c> 0x0050DA00, and the reads of <c>step_sphere_down</c> 0x00537A60 and <c>validate_walkable</c> 0x0050DAE0.
    /// </summary>
    private sealed class NativeMove
    {
        // SPHEREPATH
        private const int NumSphere = 0x00, LocalSphere = 0x04, GlobalSphere = 0x14, GlobalLowPoint = 0x18, LocalSpaceSphere = 0x24, LocalSpaceCurrCenter = 0x34,
            GlobalCurrCenter = 0x38, BeginPos = 0x94, CurrPos = 0xA0, StepUp = 0xF4, StepUpNormal = 0xF8, Collide = 0x104, CheckCell = 0x108, CheckPos = 0x10C,
            StepDown = 0x158, BackupCell = 0x160, BackupCheckPos = 0x164, WalkableAllowance = 0x1B8, WalkInterp = 0x1BC, StepDownAmt = 0x1C0,
            CheckWalkable = 0x1D8, CellArrayValid = 0x234;

        // A Position: its vtable (0), cell (4) and frame (8): quaternion w, x, y, z (0), the cached matrix (16), the origin (52).
        private const int PosCell = 4, PosFrame = 8, FrameMatrix = 16, FrameOrigin = 52;

        // COLLISIONINFO
        private const int LastKnownValid = 0x00, LastKnownPlane = 0x04, ContactValid = 0x18, ContactPlane = 0x1C, ContactCell = 0x2C, ContactWater = 0x34,
            SlidingValid = 0x38, Sliding = 0x3C, CollisionValid = 0x48, Collision = 0x4C, CollidedWithEnvironment = 0x7C;

        private readonly PhysSphere* _local = Alloc<PhysSphere>(2);
        private readonly PhysSphere* _global = Alloc<PhysSphere>(2);
        private readonly PhysSphere* _localSpace = (PhysSphere*)((byte*)NativeMemory.AllocZeroed(4 + (2 * 16)) + 4);
        private readonly Vector3* _localSpaceCurr = Alloc<Vector3>(2);
        private readonly Vector3* _globalCurr = Alloc<Vector3>(2);
        private readonly byte* _beginPos = (byte*)NativeMemory.AllocZeroed(0x48);

        /// <summary>The three structures laid out as a <c>CTransition</c> holds them (OBJECTINFO 0, SPHEREPATH 0x20, COLLISIONINFO 0x270, the cell array 0x2F4).</summary>
        public byte* Transition { get; } = (byte*)NativeMemory.AllocZeroed(0x400);

        public byte* Object => Transition;

        public byte* Path => Transition + 0x20;

        public byte* Collisions => Transition + 0x270;

        /// <summary>Sets a 32-bit field of the sphere path (the flags a verb sets beyond the case's).</summary>
        public void SetPathInt(int offset, int value) => I(Path, offset) = value;

        public void Load(MoveCase c)
        {
            NativeMemory.Clear(Object, 0x20);
            NativeMemory.Clear(Path, 0x250);
            NativeMemory.Clear(Collisions, 0x84);
            I(Object, 4) = c.ObjectState;
            F(Object, 8) = 1f;
            I(Path, NumSphere) = c.NumSphere;
            _local[0] = c.Local0;
            _local[1] = c.Local1;
            _global[0] = c.Global0;
            _global[1] = c.Global1;
            _globalCurr[0] = c.CurrCenter0;
            _globalCurr[1] = c.CurrCenter1;
            P(Path, LocalSphere) = _local;
            P(Path, GlobalSphere) = _global;
            P(Path, LocalSpaceSphere) = _localSpace;
            P(Path, LocalSpaceCurrCenter) = _localSpaceCurr;
            P(Path, GlobalCurrCenter) = _globalCurr;
            Vec(Path, GlobalLowPoint) = c.GlobalLowPoint;
            Position(Path + CurrPos, c.CurrCell, c.CurrOrigin);
            Position(Path + CheckPos, c.CheckCell, c.CheckOrigin);
            Position(Path + BackupCheckPos, 0, Vector3.Zero);
            if (c.BeginCell is { } begin)
            {
                Position(_beginPos, begin, c.CurrOrigin);
                P(Path, BeginPos) = _beginPos;
            }

            F(Path, WalkInterp) = c.WalkInterp;
            F(Path, StepDownAmt) = c.StepDownAmt;
            F(Path, WalkableAllowance) = c.WalkableAllowance;
            I(Path, StepDown) = c.StepDown ? 1 : 0;
            I(Path, CheckWalkable) = c.CheckWalkable ? 1 : 0;
            I(Path, CellArrayValid) = 1;
            I(Collisions, ContactValid) = c.ContactValid ? 1 : 0;
            Pl(Collisions, ContactPlane) = c.Contact;
            I(Collisions, LastKnownValid) = c.LastKnownValid ? 1 : 0;
            Pl(Collisions, LastKnownPlane) = c.LastKnown;
            I(Collisions, CollisionValid) = c.CollisionNormalValid ? 1 : 0;
            Vec(Collisions, Collision) = c.CollisionNormal;
            I(Collisions, SlidingValid) = c.SlidingValid ? 1 : 0;
            Vec(Collisions, Sliding) = c.Sliding;
        }

        /// <summary>Every field a move may write, the client's against the port's.</summary>
        public List<string> Differences(Transition t)
        {
            var d = new List<string>();
            var p = t.SpherePath;
            var k = t.CollisionInfo;
            for (var s = 0; s < 2; s++)
            {
                Same(d, $"global sphere {s}", _global[s].Center, p.GlobalSphere[s].Center);
                SameF(d, $"global radius {s}", _global[s].Radius, p.GlobalSphere[s].Radius);
            }

            Same(d, "global low point", Vec(Path, GlobalLowPoint), p.GlobalLowPoint);
            Same(d, "check origin", Vec(Path, CheckPos + PosFrame + FrameOrigin), p.CheckPos.Origin);
            SameU(d, "check cell", (uint)I(Path, CheckPos + PosCell), p.CheckPos.CellId);
            SameF(d, "walk interp", F(Path, WalkInterp), p.WalkInterp);
            SameF(d, "walkable allowance", F(Path, WalkableAllowance), p.WalkableAllowance);
            SameB(d, "collide", I(Path, Collide), p.Collide);
            SameB(d, "step up", I(Path, StepUp), p.StepUp);
            Same(d, "step up normal", Vec(Path, StepUpNormal), p.StepUpNormal);
            if (p.Collide)
            {
                Same(d, "backup check origin", Vec(Path, BackupCheckPos + PosFrame + FrameOrigin), p.BackupCheckPos.Origin);
                SameU(d, "backup check cell", (uint)I(Path, BackupCheckPos + PosCell), p.BackupCheckPos.CellId);
            }

            SameB(d, "cell array valid", I(Path, CellArrayValid), p.CellArrayValid);
            SameB(d, "contact valid", I(Collisions, ContactValid), k.ContactPlaneValid);
            if (k.ContactPlaneValid)
            {
                SameP(d, "contact plane", Pl(Collisions, ContactPlane), k.ContactPlane);
                SameB(d, "contact water", I(Collisions, ContactWater), k.ContactPlaneIsWater);
                SameU(d, "contact cell", (uint)I(Collisions, ContactCell), k.ContactPlaneCellId);
            }

            SameB(d, "collision normal valid", I(Collisions, CollisionValid), k.CollisionNormalValid);
            Same(d, "collision normal", Vec(Collisions, Collision), k.CollisionNormal);
            SameB(d, "sliding normal valid", I(Collisions, SlidingValid), k.SlidingNormalValid);
            Same(d, "sliding normal", Vec(Collisions, Sliding), k.SlidingNormal);
            SameB(d, "collided with environment", I(Collisions, CollidedWithEnvironment), k.CollidedWithEnvironment);
            return d;
        }

        private static T* Alloc<T>(int count)
            where T : unmanaged => (T*)NativeMemory.AllocZeroed((nuint)(count * sizeof(T)));

        private static ref int I(byte* b, int at) => ref *(int*)(b + at);

        private static ref float F(byte* b, int at) => ref *(float*)(b + at);

        private static ref Vector3 Vec(byte* b, int at) => ref *(Vector3*)(b + at);

        private static ref Plane Pl(byte* b, int at) => ref *(Plane*)(b + at);

        private static ref void* P(byte* b, int at) => ref *(void**)(b + at);

        /// <summary>A Position with an identity frame (quaternion and cached matrix) at <paramref name="origin"/>.</summary>
        private static void Position(byte* at, uint cell, Vector3 origin)
        {
            NativeMemory.Clear(at, 0x48);
            I(at, PosCell) = (int)cell;
            var frame = at + PosFrame;
            F(frame, 0) = 1f;
            F(frame, FrameMatrix) = 1f;
            F(frame, FrameMatrix + 16) = 1f;
            F(frame, FrameMatrix + 32) = 1f;
            Vec(frame, FrameOrigin) = origin;
        }

        private static void Same(List<string> d, string what, Vector3 theirs, Vector3 ours)
        {
            if (!SameV(theirs, ours))
            {
                d.Add($"{what} retail {V(theirs)} ours {V(ours)}");
            }
        }

        private static void SameF(List<string> d, string what, float theirs, float ours)
        {
            if (!Program.SameF(theirs, ours))
            {
                d.Add($"{what} retail {theirs:R} ours {ours:R}");
            }
        }

        private static void SameU(List<string> d, string what, uint theirs, uint ours)
        {
            if (theirs != ours)
            {
                d.Add($"{what} retail {theirs:X8} ours {ours:X8}");
            }
        }

        private static void SameB(List<string> d, string what, int theirs, bool ours)
        {
            if ((theirs != 0) != ours)
            {
                d.Add($"{what} retail {theirs} ours {ours}");
            }
        }

        private static void SameP(List<string> d, string what, Plane theirs, Plane ours)
        {
            if (!Program.SameP(theirs, ours))
            {
                d.Add($"{what} retail {Program.P(theirs)} ours {Program.P(ours)}");
            }
        }
    }
}

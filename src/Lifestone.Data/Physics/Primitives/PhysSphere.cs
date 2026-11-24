// Ported from ACEmulator/ACE@95ef426d Source/ACE.Server/Physics/Sphere.cs (AGPL-3.0)
// with changes: a mutable struct with retail's semantics, checked function by function against the 11.4186 decompile;
// the combat Attack test is left out; the transition state comes from Lifestone.Data.Physics.Transitions. Retail fixes
// (docs/third-party/physics.md, "ACE deviations"): find_time_of_collision returns retail's root (ACE negates it);
// collide_with_point moves the check position by the clipped offset and scales the normal by the epsilon-widened
// radius sum (ACE adds the displacement and uses the plain sum); the last branch of slide_sphere returns Collided
// (ACE returns OK).

using System.Numerics;
using Lifestone.Data.Physics.Transitions;
using Lifestone.Data.World;

namespace Lifestone.Data.Physics.Primitives;

/// <summary>
/// A collision sphere (retail <c>CSphere</c>: <c>center</c>, <c>radius</c>) and its part of the transition: how a moving
/// sphere is stopped, stepped, slid or landed by this one.
/// </summary>
/// <remarks>
/// <para>A mutable struct, as retail passes <c>CSphere*</c> and writes centres in place; callers hand array elements of
/// the transition's sphere path by reference.</para>
/// <para><b>Arithmetic.</b> Single precision through <see cref="System.Numerics"/>, as ACE; retail's x87 code keeps
/// intermediates in double precision, so results can differ in the last float bits (docs/physics.md §4). Times of
/// impact are doubles, as retail returns them.</para>
/// <para>Retail functions (11.4186 PORTAL/cgeometry/CSphere.c; re-expressed, nothing copied) are cited on each member
/// with their 11.4186 and 11.6096 addresses.</para>
/// </remarks>
public struct PhysSphere : IEquatable<PhysSphere>
{
    /// <summary>The centre.</summary>
    public Vector3 Center;

    /// <summary>The radius.</summary>
    public float Radius;

    /// <summary>A sphere with the given centre and radius.</summary>
    public PhysSphere(Vector3 center, float radius)
    {
        Center = center;
        Radius = radius;
    }

    /// <summary>
    /// Retail <c>CSphere::intersects</c> (11.4186 0x005344A0, 11.6096 0x005351E0; not in the per-module decompile, read
    /// from the 11.6096 machine code by the retail oracle, docs/retail-oracle.md, 2026-11-22): true when the squared
    /// distance between the centres, less the squared sum of the radii, is below <see cref="PhysicsGlobals.Epsilon"/>, so
    /// touching spheres intersect. The differences, squares and sums stay on the x87 stack at 53-bit precision, the squares
    /// summed x, z, y.
    /// </summary>
    /// <param name="other">The other sphere.</param>
    public readonly bool Intersects(in PhysSphere other)
    {
        var dx = (double)Center.X - other.Center.X;
        var dy = (double)Center.Y - other.Center.Y;
        var dz = (double)Center.Z - other.Center.Z;
        var radiusSum = (double)other.Radius + Radius;
        return (dx * dx) + (dz * dz) + (dy * dy) - (radiusSum * radiusSum) < PhysicsGlobals.Epsilon;
    }

    /// <summary>
    /// Retail <c>CSphere::collides_with_sphere</c> (11.4186 0x005369E0, 11.6096 0x00537720): true when the displacement
    /// between two centres is no longer than <paramref name="radiusSum"/> (touching counts). The squares sum x, y, z at
    /// 53-bit precision (the retail oracle, from the machine code).
    /// </summary>
    public static bool CollidesWithSphere(Vector3 displacement, float radiusSum) =>
        ((double)displacement.X * displacement.X) + ((double)displacement.Y * displacement.Y) + ((double)displacement.Z * displacement.Z)
            <= (double)radiusSum * radiusSum;

    /// <summary>
    /// Retail <c>CSphere::find_time_of_collision</c> (11.4186 0x005368F0, 11.6096 0x00537630): the fraction of
    /// <paramref name="movement"/> at which a sphere displaced by <paramref name="displacement"/> from another first
    /// touches it (the centre distance equals <paramref name="radiusSum"/>), or -1 when they already overlap (within
    /// <see cref="PhysicsGlobals.Epsilon"/>), the movement is shorter than the epsilon, or the path misses.
    /// </summary>
    /// <remarks>
    /// It solves <c>|displacement + t * movement| = radiusSum</c> and returns the smaller root when that root is not
    /// negative, otherwise the larger one, so a sphere moving away gets a negative time. ACE returns the negation of both
    /// roots (Sphere.cs:232-249).
    /// </remarks>
    public static double FindTimeOfCollision(Vector3 movement, Vector3 displacement, float radiusSum)
    {
        // The retail oracle (docs/retail-oracle.md, 2026-11-22): retail keeps every sum on the x87 stack at the 53-bit precision ClientMain::ConfigureFPU sets, the
        // dot product's terms in its own order (z, y, x); single-precision sums (System.Numerics) differed from it on 48,476 of 100,000 samples.
        var lengthSquared = ((double)movement.X * movement.X) + ((double)movement.Y * movement.Y) + ((double)movement.Z * movement.Z);
        var similar = -(((double)displacement.Z * movement.Z) + ((double)displacement.Y * movement.Y) + ((double)movement.X * displacement.X));
        var nonCollide = ((double)displacement.X * displacement.X) + ((double)displacement.Y * displacement.Y) + ((double)displacement.Z * displacement.Z) - ((double)radiusSum * radiusSum);
        if (nonCollide < PhysicsGlobals.Epsilon || lengthSquared < PhysicsGlobals.Epsilon)
        {
            return -1.0;
        }

        var discriminant = (similar * similar) - (nonCollide * lengthSquared);
        if (discriminant < 0.0)
        {
            return -1.0;
        }

        var root = Math.Sqrt(discriminant);
        return similar - root < 0.0 ? (root + similar) / lengthSquared : (similar - root) / lengthSquared;
    }

    /// <summary>
    /// Retail <c>CSphere::sphere_intersects_ray</c> (11.4186 0x005377A0, 11.6096 0x005384E0): whether
    /// <paramref name="ray"/> meets the sphere, with the ray parameter of the hit. A ray that starts inside or on the
    /// sphere does not intersect it; a sphere behind the start can still return true, with a negative time.
    /// </summary>
    public readonly bool SphereIntersectsRay(in Ray ray, out double time)
    {
        // The retail oracle (docs/retail-oracle.md, 2026-11-22), with the 11.6096 machine code: the start's offset from the centre is stored as floats;
        // the direction's square sums z, y, x, the offset's dot with it z, y, x, and the offset's square x, z, y, all at 53-bit precision.
        time = 0.0;
        var delta = ray.Point - Center;
        var d = ray.Direction;
        var directionSquared = ((double)d.Z * d.Z) + ((double)d.Y * d.Y) + ((double)d.X * d.X);
        var b = -(((double)delta.Z * d.Z) + ((double)delta.Y * d.Y) + ((double)delta.X * d.X));
        var c = ((double)delta.X * delta.X) + ((double)delta.Z * delta.Z) + ((double)delta.Y * delta.Y) - ((double)Radius * Radius);
        if (c <= 0.0)
        {
            return false;
        }

        var discriminant = (b * b) - (c * directionSquared);
        if (directionSquared < PhysicsGlobals.Epsilon || discriminant < 0.0)
        {
            return false;
        }

        var root = Math.Sqrt(discriminant);
        time = b <= root ? (root + b) / directionSquared : (b - root) / directionSquared;
        return true;
    }

    /// <summary>
    /// Retail <c>CSphere::collide_with_point</c> (11.4186 0x00537230, 11.6096 0x00537F70): the moving sphere
    /// <paramref name="sphereNum"/> hit this one. Without PerfectClip the transition only records the normal and is
    /// refused; with it, the check position is pulled back along the path to the moment of contact.
    /// </summary>
    /// <param name="transition">The transition being tested.</param>
    /// <param name="checkPos">The moving sphere at its check position (an element of the path's global spheres).</param>
    /// <param name="radiusSum">The two radii's sum, less the epsilon.</param>
    /// <param name="sphereNum">Which of the moving object's spheres (0 or 1).</param>
    internal readonly TransitionState CollideWithPoint(Transition transition, in PhysSphere checkPos, float radiusSum, int sphereNum)
    {
        TransitionTrace.Sink?.Invoke("  CSphere::collide_with_point");
        var path = transition.SpherePath;
        var collisions = transition.CollisionInfo;
        var currCenter = path.GlobalCurrCenter[sphereNum];
        if ((transition.ObjectInfo.State & ObjectInfoState.PerfectClip) == 0)
        {
            var normal = currCenter - Center;
            if (!VectorMath.NormalizeCheckSmall(ref normal))
            {
                collisions.SetCollisionNormal(normal);
            }

            return TransitionState.Collided;
        }

        // The retail oracle (docs/retail-oracle.md, 2026-11-22), with the 11.6096 machine code at 0x00537F70: the widened sum is stored as a float;
        // the movement's x and y add the block offset to unrounded differences and z to a stored one; the clipped offset's x subtracts from the
        // unrounded product while y and z subtract from stored ones; the normal's parts are each rounded where the client stores them.
        var widened = (float)((double)PhysicsGlobals.Epsilon + radiusSum);
        var oldDisplacement = currCenter - Center;
        var blockOffset = LandDefs.GetBlockOffset(path.CurPos.CellId, path.CheckPos.CellId);
        var movement = new Vector3(
            (float)(blockOffset.X + ((double)checkPos.Center.X - currCenter.X)),
            (float)(blockOffset.Y + ((double)checkPos.Center.Y - currCenter.Y)),
            (float)((double)blockOffset.Z + (float)((double)checkPos.Center.Z - currCenter.Z)));
        var time = FindTimeOfCollision(movement, oldDisplacement, widened);
        if (time < PhysicsGlobals.Epsilon || time > 1.0)
        {
            return TransitionState.Collided;
        }

        var offsetX = (movement.X * time) - movement.X;
        var offsetY = (double)(float)(movement.Y * time) - movement.Y;
        var offsetZ = (double)(float)(movement.Z * time) - movement.Z;
        var normalX = (double)(float)((double)(float)(offsetX + checkPos.Center.X) - Center.X);
        var normalY = (double)(float)((offsetY + checkPos.Center.Y) - Center.Y);
        var normalZ = (double)(float)offsetZ + checkPos.Center.Z - Center.Z;
        var inverse = 1.0 / widened;
        collisions.SetCollisionNormal(new Vector3((float)(normalX * inverse), (float)(normalY * inverse), (float)(normalZ * inverse)));
        path.AddOffsetToCheckPos(new Vector3((float)offsetX, (float)offsetY, (float)offsetZ), checkPos.Radius);
        return TransitionState.Adjusted;
    }

    /// <summary>
    /// Retail <c>CSphere::slide_sphere(object, path, collisions, disp, radsum, sphere_num)</c> (11.4186 0x00536F40,
    /// 11.6096 0x00537C80): slides the path's sphere <paramref name="sphereNum"/> along this one, across the contact
    /// plane (or the last known one).
    /// </summary>
    /// <param name="transition">The transition being tested.</param>
    /// <param name="displacement">The moving sphere's displacement from this one.</param>
    /// <param name="sphereNum">Which of the moving object's spheres (0 or 1).</param>
    internal readonly TransitionState SlideSphere(Transition transition, Vector3 displacement, int sphereNum)
    {
        TransitionTrace.Sink?.Invoke("  CSphere::slide_sphere(displacement)");
        var path = transition.SpherePath;
        var collisions = transition.CollisionInfo;
        var globalSphere = path.GlobalSphere[sphereNum];
        var currCenter = path.GlobalCurrCenter[sphereNum];
        var collisionNormal = currCenter - Center;
        if (VectorMath.NormalizeCheckSmall(ref collisionNormal))
        {
            return TransitionState.Collided;
        }

        // The retail oracle (docs/retail-oracle.md, 2026-11-22), with the 11.6096 machine code at 0x00537C80: the edge direction's parts are each
        // summed at 53-bit precision and stored; the offset adds the block offset to unrounded differences (z to a stored one) and is stored; the
        // slide's x is stored before the length test while its y and z stay unrounded for it. The decompile loses that test's operands: it is the
        // slide's squared length against the epsilon, as the five-argument slide_sphere makes it.
        collisions.SetCollisionNormal(collisionNormal);
        var skid = (collisions.ContactPlaneValid ? collisions.ContactPlane : collisions.LastKnownContactPlane).Normal;
        var cn = collisionNormal;
        var direction = new Vector3(
            (float)(((double)skid.Z * cn.Y) - ((double)skid.Y * cn.Z)),
            (float)(((double)cn.Z * skid.X) - ((double)skid.Z * cn.X)),
            (float)(((double)skid.Y * cn.X) - ((double)cn.Y * skid.X)));
        var blockOffset = LandDefs.GetBlockOffset(path.CurPos.CellId, path.CheckPos.CellId);
        var globalOffset = new Vector3(
            (float)(blockOffset.X + ((double)globalSphere.Center.X - currCenter.X)),
            (float)(blockOffset.Y + ((double)globalSphere.Center.Y - currCenter.Y)),
            (float)((double)blockOffset.Z + (float)((double)globalSphere.Center.Z - currCenter.Z)));
        var directionSquared = ((double)direction.Z * direction.Z) + ((double)direction.Y * direction.Y) + ((double)direction.X * direction.X);
        if (!(directionSquared < PhysicsGlobals.Epsilon))
        {
            var along = ((double)globalOffset.Z * direction.Z) + ((double)globalOffset.Y * direction.Y) + ((double)globalOffset.X * direction.X);
            var inverse = 1.0 / directionSquared;
            var slideX = (float)((float)(direction.X * along) * inverse);
            var slideY = (float)(direction.Y * along) * inverse;
            var slideZ = (float)(direction.Z * along) * inverse;
            if ((slideZ * slideZ) + (slideY * slideY) + ((double)slideX * slideX) < PhysicsGlobals.Epsilon)
            {
                return TransitionState.Collided;
            }

            path.AddOffsetToCheckPos(
                new Vector3((float)((double)slideX - globalOffset.X), (float)((double)(float)slideY - globalOffset.Y), (float)((double)(float)slideZ - globalOffset.Z)),
                globalSphere.Radius);
            return TransitionState.Slid;
        }

        if (((double)skid.Z * displacement.Z) + ((double)skid.Y * displacement.Y) + ((double)skid.X * displacement.X) < 0.0)
        {
            return TransitionState.Collided;
        }

        var push = (float)(((double)globalOffset.Z * cn.Z) + ((double)globalOffset.Y * cn.Y) + ((double)globalOffset.X * cn.X));
        path.AddOffsetToCheckPos(new Vector3((float)(-cn.X * (double)push), (float)(-cn.Y * (double)push), (float)(-cn.Z * (double)push)), globalSphere.Radius);
        return TransitionState.Slid;
    }

    /// <summary>
    /// Retail <c>CSphere::slide_sphere(path, collisions, collision_normal, curr_pos)</c> (11.4186 0x00537440, 11.6096
    /// 0x00538180), called on the moving sphere: slides it from <paramref name="currPos"/> along the edge between the
    /// obstacle (normal <paramref name="collisionNormal"/>) and the contact plane. A zero normal moves it halfway back.
    /// When nothing can slide, the normal is replaced by the reversed displacement and the transition is refused.
    /// </summary>
    internal readonly TransitionState SlideSphere(Transition transition, ref Vector3 collisionNormal, Vector3 currPos)
    {
        TransitionTrace.Sink?.Invoke("  CSphere::slide_sphere(normal)");
        var path = transition.SpherePath;
        var collisions = transition.CollisionInfo;
        // The retail oracle (docs/retail-oracle.md, 2026-11-22), with the 11.6096 machine code at 0x00538180: the half step's x halves an unrounded
        // difference; the delta adds the block offset to unrounded differences (z to a stored one) and is stored; the edge direction's x is stored,
        // its y kept, its z stored and squared as the unrounded value times the stored one; the reciprocal is of the stored squared length, used
        // unrounded for the slide's x and stored for y and z; the length test and the slide's x use the unrounded x.
        if (collisionNormal.X == 0.0f && collisionNormal.Y == 0.0f && collisionNormal.Z == 0.0f)
        {
            var half = new Vector3(
                (float)(((double)currPos.X - Center.X) * 0.5),
                (float)((double)(float)((double)currPos.Y - Center.Y) * 0.5),
                (float)((double)(float)((double)currPos.Z - Center.Z) * 0.5));
            path.AddOffsetToCheckPos(half, Radius);
            return TransitionState.Adjusted;
        }

        collisions.SetCollisionNormal(collisionNormal);
        var cn = collisionNormal;
        var blockOffset = LandDefs.GetBlockOffset(path.CurPos.CellId, path.CheckPos.CellId);
        var deltaX = (float)(blockOffset.X + ((double)Center.X - currPos.X));
        var deltaY = (float)(blockOffset.Y + ((double)Center.Y - currPos.Y));
        var deltaZ = (float)((double)blockOffset.Z + (float)((double)Center.Z - currPos.Z));
        var pn = (collisions.ContactPlaneValid ? collisions.ContactPlane : collisions.LastKnownContactPlane).Normal;
        var directionX = (float)(((double)cn.Y * pn.Z) - ((double)cn.Z * pn.Y));
        var directionY = ((double)pn.X * cn.Z) - ((double)pn.Z * cn.X);
        var directionZExact = ((double)pn.Y * cn.X) - ((double)pn.X * cn.Y);
        var directionZ = (float)directionZExact;
        var directionSquared = (directionZExact * directionZ) + (directionY * directionY) + ((double)directionX * directionX);
        if (!(directionSquared < PhysicsGlobals.Epsilon))
        {
            var along = ((double)directionZ * deltaZ) + (directionY * deltaY) + ((double)directionX * deltaX);
            var inverse = 1.0 / (float)directionSquared;
            var inverseStored = (double)(float)inverse;
            var slideX = directionX * along * inverse;
            var slideY = (float)((float)(directionY * along) * inverseStored);
            var slideZ = (float)((float)(directionZ * along) * inverseStored);
            if (((double)slideZ * slideZ) + ((double)slideY * slideY) + (slideX * slideX) < PhysicsGlobals.Epsilon)
            {
                return TransitionState.Collided;
            }

            path.AddOffsetToCheckPos(new Vector3((float)(slideX - deltaX), (float)((double)slideY - deltaY), (float)((double)slideZ - deltaZ)), Radius);
            return TransitionState.Slid;
        }

        if (!(((double)cn.Z * pn.Z) + ((double)cn.Y * pn.Y) + ((double)pn.X * cn.X) < 0.0))
        {
            var push = (float)(((double)deltaX * cn.X) + ((double)deltaZ * cn.Z) + ((double)deltaY * cn.Y));
            path.AddOffsetToCheckPos(new Vector3((float)(-cn.X * (double)push), (float)(-cn.Y * (double)push), (float)(-cn.Z * (double)push)), Radius);
            return TransitionState.Slid;
        }

        collisionNormal = new Vector3(-deltaX, -deltaY, -deltaZ);
        if (!VectorMath.NormalizeCheckSmall(ref collisionNormal))
        {
            collisions.SetCollisionNormal(collisionNormal);
        }

        return transition.Compat.SlideSphereGivesUpWithOk ? TransitionState.OK : TransitionState.Collided;
    }

    /// <summary>
    /// Retail <c>CSphere::slide_sphere(object, path, collisions, check_pos, disp, radsum, sphere_number)</c> (11.4186
    /// 0x00537A10, 11.6096 0x00538750): the normal from this sphere to the moving sphere's current centre, then
    /// <paramref name="checkPos"/>'s own slide (<see cref="SlideSphere(Transition, ref Vector3, Vector3)"/>).
    /// </summary>
    internal readonly TransitionState SlideSphere(Transition transition, in PhysSphere checkPos, int sphereNum)
    {
        TransitionTrace.Sink?.Invoke("  CSphere::slide_sphere(check)");
        var currCenter = transition.SpherePath.GlobalCurrCenter[sphereNum];
        var collisionNormal = currCenter - Center;
        return VectorMath.NormalizeCheckSmall(ref collisionNormal)
            ? TransitionState.Collided
            : checkPos.SlideSphere(transition, ref collisionNormal, currCenter);
    }

    /// <summary>
    /// Retail <c>CSphere::step_sphere_down</c> (11.4186 0x00536D20, 11.6096 0x00537A60): while stepping down, the moving
    /// sphere lands on this one: the check position is lowered to rest on it and the contact plane is the tangent plane
    /// there, unless that plane is too steep (not above the walkable allowance).
    /// </summary>
    /// <param name="transition">The transition being tested.</param>
    /// <param name="checkPos">The moving sphere at its check position.</param>
    /// <param name="displacement">The moving sphere's displacement from this one; scaled to the contact normal on return.</param>
    /// <param name="radiusSum">The two radii's sum, less the epsilon.</param>
    internal readonly TransitionState StepSphereDown(Transition transition, in PhysSphere checkPos, ref Vector3 displacement, float radiusSum)
    {
        TransitionTrace.Sink?.Invoke("  CSphere::step_sphere_down");
        // The retail oracle (docs/retail-oracle.md, 2026-11-22), with the 11.6096 machine code: the horizontal squares are stored as floats; the step
        // down's product is tested unrounded and divided by as a float; the widened sum is squared as the unrounded value times its stored float; the
        // time check is a double until it is stored; the new displacement's z is stored but its unrounded value meets the walkable allowance.
        var path = transition.SpherePath;
        var collisions = transition.CollisionInfo;
        var xSquared = displacement.X * displacement.X;
        var ySquared = displacement.Y * displacement.Y;
        if (!((double)radiusSum * radiusSum >= ((double)displacement.Z * displacement.Z) + xSquared + ySquared))
        {
            if (path.NumSphere <= 1 || !CollidesWithSphere(path.GlobalSphere[1].Center - Center, radiusSum))
            {
                return TransitionState.OK;
            }
        }

        var stepDownExact = (double)path.StepDownAmt * path.WalkInterp;
        double stepDown = (float)stepDownExact;
        if (PhysicsGlobals.Epsilon > Math.Abs(stepDownExact))
        {
            return TransitionState.Collided;
        }

        var widenedExact = (double)PhysicsGlobals.Epsilon + radiusSum;
        var widened = (float)widenedExact;
        var scaledStep = (Math.Sqrt((widenedExact * widened) - ((double)xSquared + ySquared)) - displacement.Z) / stepDown;
        var timeCheck = (1.0 - scaledStep) * path.WalkInterp;
        if (timeCheck >= path.WalkInterp || timeCheck < -0.1)
        {
            return TransitionState.Collided;
        }

        var interp = (float)(stepDown * scaledStep);
        var z = (double)interp + displacement.Z;
        var inverse = 1.0 / widened;
        var zScaled = z * inverse;
        displacement = new Vector3((float)(inverse * displacement.X), (float)(inverse * displacement.Y), (float)zScaled);
        if (!(zScaled > path.WalkableAllowance))
        {
            return TransitionState.OK;
        }

        collisions.SetContactPlane(PlaneMath.Through(displacement, Center + (displacement * Radius)), isWater: true);
        collisions.ContactPlaneCellId = path.CheckPos.CellId;
        path.WalkInterp = (float)timeCheck;
        path.AddOffsetToCheckPos(new Vector3(0f, 0f, interp), checkPos.Radius);
        return TransitionState.Adjusted;
    }

    /// <summary>
    /// Retail <c>CSphere::step_sphere_up</c> (11.4186 0x00537900, 11.6096 0x00538640): an object on the ground walked
    /// into this sphere; it steps up onto it when the rise is within its step-up height, and slides otherwise.
    /// </summary>
    internal readonly TransitionState StepSphereUp(Transition transition, Vector3 displacement, float radiusSum)
    {
        var widened = radiusSum + PhysicsGlobals.Epsilon;
        if (transition.ObjectInfo.StepUpHeight < widened - displacement.Z)
        {
            return SlideSphere(transition, displacement, 0);
        }

        var collisionNormal = transition.SpherePath.GlobalCurrCenter[0] - Center;
        return transition.StepUp(collisionNormal) ? TransitionState.OK : transition.SpherePath.StepUpSlide(transition);
    }

    /// <summary>
    /// Retail <c>CSphere::land_on_sphere</c> (11.4186 0x005379A0, 11.6096 0x005386E0): a falling object hit this
    /// sphere: the path records the collision and the landing allowance (<see cref="PhysicsGlobals.LandingZ"/>).
    /// </summary>
    internal readonly TransitionState LandOnSphere(Transition transition)
    {
        TransitionTrace.Sink?.Invoke("  CSphere::land_on_sphere");
        var path = transition.SpherePath;
        var collisionNormal = path.GlobalCurrCenter[0] - Center;
        if (VectorMath.NormalizeCheckSmall(ref collisionNormal))
        {
            return TransitionState.Collided;
        }

        path.SetCollide(collisionNormal);
        path.WalkableAllowance = PhysicsGlobals.LandingZ;
        return TransitionState.Adjusted;
    }

    /// <summary>
    /// Retail <c>CSphere::intersects_sphere(transition, is_creature)</c> (11.4186 0x00537A80, 11.6096 0x005387C0): this
    /// sphere (in the check position's landblock space) against the moving object's spheres, by the path's mode:
    /// placement, stepping down, the walkable check, a free move (step up, slide, clip or land) or a collide pass
    /// (rest on the sphere when the contact is walkable).
    /// </summary>
    /// <param name="transition">The transition being tested.</param>
    /// <param name="isCreature">True when this sphere belongs to a creature: creatures are neither stepped down onto
    /// nor rested on.</param>
    internal readonly TransitionState IntersectsSphere(Transition transition, bool isCreature)
    {
        var path = transition.SpherePath;
        ref readonly var globalSphere = ref path.GlobalSphere[0];
        var displacement = globalSphere.Center - Center;
        var radiusSum = (float)(((double)Radius + globalSphere.Radius) - PhysicsGlobals.Epsilon);

        if (path.ObstructionEthereal || path.InsertType == InsertType.Placement)
        {
            if (CollidesWithSphere(displacement, radiusSum))
            {
                return TransitionState.Collided;
            }

            return path.NumSphere > 1 && CollidesWithSphere(path.GlobalSphere[1].Center - Center, radiusSum)
                ? TransitionState.Collided
                : TransitionState.OK;
        }

        if (path.StepDown)
        {
            return isCreature ? TransitionState.OK : StepSphereDown(transition, globalSphere, ref displacement, radiusSum);
        }

        if (path.CheckWalkable)
        {
            if (CollidesWithSphere(displacement, radiusSum))
            {
                return TransitionState.Collided;
            }

            return path.NumSphere > 1 && CollidesWithSphere(path.GlobalSphere[1].Center - Center, radiusSum)
                ? TransitionState.Collided
                : TransitionState.OK;
        }

        var state = transition.ObjectInfo.State;
        if (!path.Collide)
        {
            if ((state & (ObjectInfoState.Contact | ObjectInfoState.OnWalkable)) != 0)
            {
                if (CollidesWithSphere(displacement, radiusSum))
                {
                    return StepSphereUp(transition, displacement, radiusSum);
                }

                if (path.NumSphere > 1 && CollidesWithSphere(path.GlobalSphere[1].Center - Center, radiusSum))
                {
                    return SlideSphere(transition, path.GlobalSphere[1], 1);
                }
            }
            else if ((state & ObjectInfoState.PathClipped) != 0)
            {
                if (CollidesWithSphere(displacement, radiusSum))
                {
                    return CollideWithPoint(transition, globalSphere, radiusSum, 0);
                }
            }
            else
            {
                if (CollidesWithSphere(displacement, radiusSum))
                {
                    return LandOnSphere(transition);
                }

                if (path.NumSphere > 1 && CollidesWithSphere(path.GlobalSphere[1].Center - Center, radiusSum))
                {
                    return CollideWithPoint(transition, path.GlobalSphere[1], radiusSum, 1);
                }
            }

            return TransitionState.OK;
        }

        if (isCreature)
        {
            return TransitionState.OK;
        }

        if (!CollidesWithSphere(displacement, radiusSum)
            && !(path.NumSphere > 1 && CollidesWithSphere(path.GlobalSphere[1].Center - Center, radiusSum)))
        {
            return TransitionState.OK;
        }

        // Rest on the sphere: the moment along the step's movement where the moving sphere touches this one. As the client computes it at 53 bits:
        // the squared length summed z, y, x and the dot y, x, z; the time and its check kept unrounded; the normal divided by one reciprocal.
        var movement = path.GlobalCurrCenter[0] - globalSphere.Center - path.GetCurrPosCheckPosBlockOffset();
        var widened = radiusSum + PhysicsGlobals.Epsilon;
        double mx = movement.X, my = movement.Y, mz = movement.Z, dx = displacement.X, dy = displacement.Y, dz = displacement.Z;
        var lengthSquared = ((mz * mz) + (my * my)) + (mx * mx);
        var similar = -(((my * dy) + (mx * dx)) + (mz * dz));
        if (Math.Abs(lengthSquared) < PhysicsGlobals.Epsilon)
        {
            return TransitionState.Collided;
        }

        var root = Math.Sqrt((similar * similar) - (((((dy * dy) + (dx * dx)) + (dz * dz)) - ((double)widened * widened)) * lengthSquared)) + similar;
        if (root > 1.0)
        {
            root = (similar * 2.0) - root;
        }

        var time = root / lengthSquared;
        var timeCheck = (1.0 - time) * path.WalkInterp;
        if (timeCheck >= path.WalkInterp || timeCheck < -0.1)
        {
            // As the client tests it: a NaN time (a negative discriminant) fails neither test and goes on.
            return TransitionState.Collided;
        }

        movement = new Vector3((float)(mx * time), (float)(my * time), (float)(mz * time));
        var contactNormal = VectorMath.DivideAsRetail(displacement + movement, widened);
        if (!path.IsWalkableAllowable(contactNormal.Z))
        {
            return TransitionState.OK;
        }

        var collisions = transition.CollisionInfo;
        collisions.SetContactPlane(PlaneMath.Through(contactNormal, globalSphere.Center - (contactNormal * globalSphere.Radius)), isWater: true);
        collisions.ContactPlaneCellId = path.CheckPos.CellId;
        path.WalkInterp = (float)timeCheck;
        path.AddOffsetToCheckPos(movement, globalSphere.Radius);
        return TransitionState.Adjusted;
    }

    /// <summary>
    /// Retail <c>CSphere::intersects_sphere(p, scale, transition, is_creature)</c> (11.4186 0x00537FD0, 11.6096
    /// 0x00538D10): this sphere, local to an object at <paramref name="position"/> with <paramref name="scale"/>, moved
    /// into the check position's landblock space and tested with <see cref="IntersectsSphere(Transition, bool)"/>.
    /// </summary>
    internal readonly TransitionState IntersectsSphere(in CellFrame position, float scale, Transition transition, bool isCreature)
    {
        var global = new PhysSphere(transition.SpherePath.CheckPos.LocalToGlobal(position, Center * scale), Radius * scale);
        return global.IntersectsSphere(transition, isCreature);
    }

    /// <inheritdoc/>
    public readonly bool Equals(PhysSphere other) => Center == other.Center && Radius == other.Radius;

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is PhysSphere other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode() => HashCode.Combine(Center, Radius);

    /// <inheritdoc/>
    public override readonly string ToString() => $"Sphere {Center} r={Radius}";
}

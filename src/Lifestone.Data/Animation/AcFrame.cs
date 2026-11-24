using System.Numerics;

namespace Lifestone.Data.Animation;

/// <summary>
/// A rigid frame in AC coordinates (right-handed, Z up): an origin plus a unit orientation quaternion.
/// The operations re-express retail <c>Frame</c> (acclient 11.4186, PORTAL/math): <c>Frame::combine</c>,
/// <c>Frame::subtract1</c>, <c>Frame::rotate</c>, <c>Frame::grotate</c>, <c>Frame::localtoglobalvec</c>.
/// Quaternion products are Hamilton products (<c>q_out = q1 ⊗ q2</c>), see docs/research/rendering.md §1.
/// </summary>
/// <remarks>
/// Retail keeps frames in single precision and renormalises every new orientation in <c>Frame::set_rotate</c>; so do we.
/// </remarks>
public readonly record struct AcFrame(Vector3 Origin, Quaternion Orientation)
{
    /// <summary>Retail <c>F_EPSILON</c> (0.0002), used by <c>Frame::grotate</c> and the animation code.</summary>
    public const float Epsilon = 0.00019999999f;

    public static AcFrame Identity { get; } = new(Vector3.Zero, Quaternion.Identity);

    // The transforms compute as the client's Frame does (the retail oracle, docs/retail-oracle.md, 2026-11-22: each the same bit for bit): through the
    // 3 x 3 matrix Frame::cache (11.6096 0x00535B30) makes from the quaternion (M[3 * column + row]: M[0..2] the image of local +X, M[3..5] of +Y,
    // M[6..8] of +Z), each component summed z term, x term, then y term at 53-bit precision and stored once.

    /// <summary>Rotates a local vector into the parent space (retail <c>Frame::localtoglobalvec</c>, 11.6096 0x00452530).</summary>
    public Vector3 LocalToGlobalVec(Vector3 v)
    {
        var m = RetailMatrix(Orientation);
        return new Vector3(
            (float)(((double)m.M6 * v.Z) + ((double)m.M0 * v.X) + ((double)m.M3 * v.Y)),
            (float)(((double)m.M7 * v.Z) + ((double)m.M1 * v.X) + ((double)m.M4 * v.Y)),
            (float)(((double)m.M8 * v.Z) + ((double)m.M2 * v.X) + ((double)m.M5 * v.Y)));
    }

    /// <summary>
    /// Rotates a local vector into the parent space as retail <c>Position::localtoglobalvec</c> (11.6096 0x00456340) sums it: the y term and the
    /// x term, then the z term (<see cref="LocalToGlobalVec"/> is <c>Frame</c>'s order).
    /// </summary>
    public Vector3 LocalToGlobalVecPositionOrder(Vector3 v)
    {
        var m = RetailMatrix(Orientation);
        return new Vector3(
            (float)(((double)m.M3 * v.Y) + ((double)m.M0 * v.X) + ((double)m.M6 * v.Z)),
            (float)(((double)m.M4 * v.Y) + ((double)m.M1 * v.X) + ((double)m.M7 * v.Z)),
            (float)(((double)m.M5 * v.Y) + ((double)m.M2 * v.X) + ((double)m.M8 * v.Z)));
    }

    /// <summary>
    /// Transforms a local point into the parent space as retail <c>Position::localtoglobal</c> (11.6096 0x004562A0) and <c>Position::localtolocal</c>
    /// (0x00452830) sum it: the y term and the x term, then the z term, then the origin, stored once.
    /// </summary>
    public Vector3 LocalToGlobalPositionOrder(Vector3 p)
    {
        var m = RetailMatrix(Orientation);
        return new Vector3(
            (float)(((double)m.M3 * p.Y) + ((double)m.M0 * p.X) + ((double)m.M6 * p.Z) + Origin.X),
            (float)(((double)m.M4 * p.Y) + ((double)m.M1 * p.X) + ((double)m.M7 * p.Z) + Origin.Y),
            (float)(((double)m.M5 * p.Y) + ((double)m.M2 * p.X) + ((double)m.M8 * p.Z) + Origin.Z));
    }

    /// <summary>
    /// Rotates a local vector held at 53 bits into the parent space, each component summed z term, y term, then x term and stored once: the
    /// order of <c>BSPTREE::step_sphere_down</c> (11.6096 0x0053AF70) and the other BSP moves that turn a found sphere's move into the world.
    /// </summary>
    internal Vector3 LocalToGlobalVecZyx(double x, double y, double z)
    {
        var m = RetailMatrix(Orientation);
        return new Vector3(
            (float)(((z * m.M6) + (y * m.M3)) + (x * m.M0)),
            (float)(((z * m.M7) + (y * m.M4)) + (x * m.M1)),
            (float)(((z * m.M8) + (y * m.M5)) + (x * m.M2)));
    }

    /// <summary>Transforms a local point into the parent space (retail <c>Frame::localtoglobal</c>, 11.6096 0x00452660: the origin joins the sum).</summary>
    public Vector3 LocalToGlobal(Vector3 p)
    {
        var m = RetailMatrix(Orientation);
        return new Vector3(
            (float)(((double)m.M6 * p.Z) + ((double)m.M0 * p.X) + ((double)m.M3 * p.Y) + Origin.X),
            (float)(((double)m.M7 * p.Z) + ((double)m.M1 * p.X) + ((double)m.M4 * p.Y) + Origin.Y),
            (float)(((double)m.M8 * p.Z) + ((double)m.M2 * p.X) + ((double)m.M5 * p.Y) + Origin.Z));
    }

    /// <summary>Rotates a parent-space vector into local space (retail <c>Frame::globaltolocalvec</c>, 11.6096 0x00452590: the transposed matrix).</summary>
    public Vector3 GlobalToLocalVec(Vector3 v)
    {
        var m = RetailMatrix(Orientation);
        return new Vector3(
            (float)(((double)m.M2 * v.Z) + ((double)m.M0 * v.X) + ((double)m.M1 * v.Y)),
            (float)(((double)m.M5 * v.Z) + ((double)m.M3 * v.X) + ((double)m.M4 * v.Y)),
            (float)(((double)m.M8 * v.Z) + ((double)m.M6 * v.X) + ((double)m.M7 * v.Y)));
    }

    /// <summary>
    /// Transforms a parent-space point into local space (retail <c>Frame::globaltolocal</c>, 11.6096 0x004526C0): the offset from the origin is
    /// stored as floats, except that the local z's first product takes the unrounded z offset.
    /// </summary>
    public Vector3 GlobalToLocal(Vector3 p)
    {
        var m = RetailMatrix(Orientation);
        var dx = (double)(float)((double)p.X - Origin.X);
        var dy = (double)(float)((double)p.Y - Origin.Y);
        var dzExact = (double)p.Z - Origin.Z;
        var dz = (double)(float)dzExact;
        return new Vector3(
            (float)((dz * m.M2) + (dx * m.M0) + (dy * m.M1)),
            (float)((dz * m.M5) + (dx * m.M3) + (dy * m.M4)),
            (float)((dzExact * m.M8) + (dx * m.M6) + (dy * m.M7)));
    }

    /// <summary>The rotation matrix retail <c>Frame::cache</c> (11.6096 0x00535B30) builds from a quaternion: each entry summed at 53-bit precision and stored as a float.</summary>
    internal static RetailRotation RetailMatrix(Quaternion q)
    {
        double w = q.W, x = q.X, y = q.Y, z = q.Z;
        var twoXX = 2.0 * x * x;
        var twoYY = 2.0 * y * y;
        var twoZZ = 2.0 * z * z;
        var twoXY = 2.0 * x * y;
        var twoXZ = 2.0 * x * z;
        var twoYZ = 2.0 * y * z;
        var twoWX = 2.0 * w * x;
        var twoWY = 2.0 * w * y;
        var twoWZ = 2.0 * w * z;
        return new RetailRotation(
            (float)(1.0 - twoYY - twoZZ), (float)(twoXY + twoWZ), (float)(twoXZ - twoWY),
            (float)(twoXY - twoWZ), (float)(1.0 - twoXX - twoZZ), (float)(twoYZ + twoWX),
            (float)(twoXZ + twoWY), (float)(twoYZ - twoWX), (float)(1.0 - twoXX - twoYY));
    }

    /// <summary>The cached matrix of retail <c>Frame</c> (<c>m_fl2gv</c>): M[3 * column + row].</summary>
    internal readonly record struct RetailRotation(float M0, float M1, float M2, float M3, float M4, float M5, float M6, float M7, float M8);

    /// <summary>
    /// Retail <c>Frame::combine(f1, f2)</c> (11.6096 0x00512DE0, as <c>CPhysicsObj::UpdatePositionInternal</c> and <c>UpdateChild</c> call it):
    /// <c>origin = f1.origin + R(f1.q)·f2.origin</c>, <c>q = f1.q ⊗ f2.q</c>.
    /// </summary>
    public static AcFrame Combine(in AcFrame f1, in AcFrame f2) =>
        new(f1.LocalToGlobal(f2.Origin), SetRotate(Product(f1.Orientation, f2.Orientation, ProductOrder.Frames), f1.Orientation));

    /// <summary>
    /// Retail <c>Frame::combine(f1, f2, scale)</c> (11.6096 0x00519B00, <c>CPartArray::UpdateParts</c>): like <see cref="Combine(in AcFrame, in AcFrame)"/>
    /// but the child origin is scaled component-wise first, the scaled components kept unrounded.
    /// </summary>
    public static AcFrame Combine(in AcFrame f1, in AcFrame f2, Vector3 scale)
    {
        var m = RetailMatrix(f1.Orientation);
        double x = (double)f2.Origin.X * scale.X, y = (double)f2.Origin.Y * scale.Y, z = (double)f2.Origin.Z * scale.Z;
        var origin = new Vector3(
            (float)((x * m.M0) + (z * m.M6) + (y * m.M3) + f1.Origin.X),
            (float)((x * m.M1) + (z * m.M7) + (y * m.M4) + f1.Origin.Y),
            (float)((x * m.M2) + (z * m.M8) + (y * m.M5) + f1.Origin.Z));
        return new AcFrame(origin, SetRotate(Product(f1.Orientation, f2.Orientation, ProductOrder.FrameAndAFrame), f1.Orientation));
    }

    /// <summary>
    /// Retail <c>Frame::combine(f1, f2)</c> for an animation frame (11.6096 0x00525D80, <c>CSequence::update_internal</c> and
    /// <c>advance_to_next_animation</c>): <see cref="Combine(in AcFrame, in AcFrame)"/>'s origin with the scaled combine's product order.
    /// </summary>
    public static AcFrame CombineAnimation(in AcFrame f1, in AcFrame f2) =>
        new(f1.LocalToGlobal(f2.Origin), SetRotate(Product(f1.Orientation, f2.Orientation, ProductOrder.FrameAndAFrame), f1.Orientation));

    /// <summary>
    /// Retail <c>Frame::subtract1(f1, f2)</c> (11.6096 0x00536260), the inverse of <see cref="CombineAnimation"/>: <c>q = f1.q ⊗ conj(f2.q)</c>,
    /// then <c>origin = f1.origin − R(q)·f2.origin</c>, the rotated x and y stored as floats before the origin is added and z not.
    /// </summary>
    public static AcFrame Subtract1(in AcFrame f1, in AcFrame f2)
    {
        double aw = f1.Orientation.W, ax = f1.Orientation.X, ay = f1.Orientation.Y, az = f1.Orientation.Z;
        double bw = f2.Orientation.W, bx = f2.Orientation.X, by = f2.Orientation.Y, bz = f2.Orientation.Z;
        var q = SetRotate(
            new Quaternion(
                (float)((((ax * bw) - (bx * aw)) - (ay * bz)) + (az * by)),
                (float)((((ay * bw) - (aw * by)) + (bz * ax)) - (bx * az)),
                (float)(((az * bw) - ((aw * bz) + (by * ax))) + (ay * bx)),
                (float)((((ay * by) + (bx * ax)) + (aw * bw)) + (bz * az))),
            f1.Orientation);
        var m = RetailMatrix(q);
        double vx = -f2.Origin.X, vy = -f2.Origin.Y, vz = -f2.Origin.Z;
        var rx = (float)((vz * m.M6) + (vx * m.M0) + (vy * m.M3));
        var ry = (float)((vz * m.M7) + (vx * m.M1) + (vy * m.M4));
        var rz = (vz * m.M8) + (vx * m.M2) + (vy * m.M5);
        return new AcFrame(new Vector3((float)(rx + (double)f1.Origin.X), (float)(ry + (double)f1.Origin.Y), (float)(rz + f1.Origin.Z)), q);
    }

    /// <summary>Which client function's sum order a quaternion product follows: they differ only in the x component.</summary>
    internal enum ProductOrder
    {
        /// <summary><c>Frame::combine(Frame, Frame)</c>, 0x00512DE0.</summary>
        Frames,

        /// <summary><c>Frame::combine(Frame, AFrame, scale)</c> 0x00519B00 and <c>Frame::combine(Frame, AFrame)</c> 0x00525D80.</summary>
        FrameAndAFrame,
    }

    /// <summary>The quaternion product <c>a ⊗ b</c> as the client sums it, at 53 bits, each component stored once (the products of two floats are exact).</summary>
    internal static Quaternion Product(Quaternion a, Quaternion b, ProductOrder order)
    {
        double aw = a.W, ax = a.X, ay = a.Y, az = a.Z, bw = b.W, bx = b.X, by = b.Y, bz = b.Z;
        var x = order == ProductOrder.Frames
            ? (((aw * bx) + (bz * ay)) + (bw * ax)) - (by * az)
            : (((bx * aw) + (bw * ax)) + (bz * ay)) - (by * az);
        return new Quaternion(
            (float)x,
            (float)((((aw * by) - (ax * bz)) + (bx * az)) + (bw * ay)),
            (float)((((aw * bz) + (ax * by)) - (bx * ay)) + (bw * az)),
            (float)((((aw * bw) - (ax * bx)) - (ay * by)) - (az * bz)));
    }

    /// <summary>
    /// Retail <c>Frame::grotate(w)</c> (11.6096 0x005364E0): rotates the frame by the parent-space rotation vector <paramref name="w"/>
    /// (axis = w/|w|, angle = |w| radians), i.e. <c>q' = q_w ⊗ q</c>. Ignored when <c>|w|² &lt; ε²</c>.
    /// </summary>
    /// <remarks>
    /// As the client computes it at 53 bits: <c>1/|w|</c> and <c>cos(|w|/2)</c> are stored as floats, the turn's x and y as floats and its z not,
    /// then its own product order. The client takes the sine and cosine with the x87 <c>fsin</c> and <c>fcos</c>; <see cref="Math.Sin"/> and
    /// <see cref="Math.Cos"/> stand in for them (the retail oracle's frame-grotate verb measures how often that shows).
    /// </remarks>
    public AcFrame GRotate(Vector3 w)
    {
        double wx = w.X, wy = w.Y, wz = w.Z;
        var lengthSquared = ((wx * wx) + (wy * wy)) + (wz * wz);
        if (lengthSquared < (double)Epsilon * Epsilon)
        {
            return this;
        }

        var theta = Math.Sqrt(lengthSquared);
        double inverse = (float)(1.0 / theta);
        var half = theta * 0.5;
        var sin = Math.Sin(half);
        double cos = (float)Math.Cos(half);
        double qx = (float)((sin * wx) * inverse);
        double qy = (float)((inverse * sin) * wy);
        var qz = (sin * inverse) * wz;
        double tw = Orientation.W, tx = Orientation.X, ty = Orientation.Y, tz = Orientation.Z;
        var q = new Quaternion(
            (float)((((cos * tx) + (qy * tz)) + (qx * tw)) - (qz * ty)),
            (float)((((cos * ty) - (qx * tz)) + (qz * tx)) + (qy * tw)),
            (float)((((qx * ty) + (cos * tz)) - (qy * tx)) + (qz * tw)),
            (float)((((cos * tw) - (qx * tx)) - (qy * ty)) - (qz * tz)));
        return this with { Orientation = SetRotate(q, Orientation) };
    }

    /// <summary>Retail <c>Frame::rotate(w)</c>: <paramref name="w"/> is in local space; it is rotated to the parent and applied with <see cref="GRotate"/>.</summary>
    public AcFrame Rotate(Vector3 w) => GRotate(LocalToGlobalVec(w));

    /// <summary>Hamilton product <c>a ⊗ b</c> written out as in retail <c>Frame::combine</c>.</summary>
    public static Quaternion Hamilton(Quaternion a, Quaternion b) => new(
        a.X * b.W + a.W * b.X + a.Y * b.Z - a.Z * b.Y,
        a.W * b.Y - a.X * b.Z + a.Z * b.X + a.Y * b.W,
        a.X * b.Y + a.Z * b.W - a.Y * b.X + a.W * b.Z,
        a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    /// <summary>
    /// Retail <c>Frame::set_rotate</c> (11.6096 0x00535DC0): the new quaternion scaled by <c>1 / sqrt(w² + x² + y² + z²)</c> at 53 bits, each
    /// component stored once; when the result fails <c>Frame::IsValid</c> (0x00535C10: a NaN, or a squared length more than 5 F_EPSILON from 1,
    /// summed as the client sums it and stored as a float) the previous orientation is kept.
    /// </summary>
    /// <remarks><c>Frame::IsValid</c> also refuses a frame whose origin holds a NaN; the origins the physics hands here are finite.</remarks>
    public static Quaternion SetRotate(Quaternion q, Quaternion previous)
    {
        double w = q.W, x = q.X, y = q.Y, z = q.Z;
        var inverse = 1.0 / Math.Sqrt((((w * w) + (x * x)) + (y * y)) + (z * z));
        var n = new Quaternion((float)(x * inverse), (float)(y * inverse), (float)(z * inverse), (float)(w * inverse));
        if (float.IsNaN(n.X) || float.IsNaN(n.Y) || float.IsNaN(n.Z) || float.IsNaN(n.W))
        {
            return previous;
        }

        double nw = n.W, nx = n.X, ny = n.Y, nz = n.Z;
        var lengthSquared = (float)((((nw * nw) + (nx * nx)) + (ny * ny)) + (nz * nz));
        return float.IsNaN(lengthSquared) || !(Math.Abs(lengthSquared - 1.0) <= Epsilon * 5.0) ? previous : n;
    }
}

using System.Numerics;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Primitives;
using Lifestone.Data.Physics.Transitions;
using Lifestone.Data.World;

namespace Lifestone.Data.Motion;

/// <summary>
/// The retail <c>Position</c> and <c>Frame</c> arithmetic the position managers use, on <see cref="CellFrame"/> and
/// <see cref="AcFrame"/> values (re-expressed from the 11.4186 decompile; names and addresses cited, nothing copied).
/// Positions in different landblocks are compared through <see cref="LandDefs.GetBlockOffset"/>, so a seam between
/// landblocks is continuous. Addresses are 11.4186 / 11.6096. Allocation-free.
/// </summary>
public static class PositionFrames
{
    private const double RadiansToDegrees = 57.29577951308232;

    /// <summary>
    /// Retail <c>Position::get_offset</c>: the vector from <paramref name="from"/> to <paramref name="to"/>, in the axes
    /// of <paramref name="from"/>'s landblock (<see cref="PhysicsPositions.GetOffset"/>, the one port of the client's
    /// arithmetic).
    /// </summary>
    public static Vector3 Offset(in CellFrame from, in CellFrame to) => from.GetOffset(to);

    /// <summary>Retail <c>Position::distance</c> (0x005A94B0 / 0x005AA560): the length of <see cref="Offset"/>.</summary>
    public static float Distance(in CellFrame from, in CellFrame to)
    {
        var d = Offset(from, to);
        return (float)Math.Sqrt(((double)d.X * d.X) + ((double)d.Y * d.Y) + ((double)d.Z * d.Z));
    }

    /// <summary>
    /// Retail <c>Position::subtract2</c> (0x00555A90 / 0x005566B0), with <c>Frame::subtract2</c> (0x00535650 /
    /// 0x00536390) and <c>Position::localtolocal</c>: the frame that takes <paramref name="current"/> to
    /// <paramref name="target"/>, in <paramref name="current"/>'s local axes. Its origin is the target's origin seen from
    /// the current position (across landblocks); its rotation is <c>conj(current) ⊗ target</c>, so combining it onto the
    /// current frame (<see cref="AcFrame.Combine(in AcFrame, in AcFrame)"/>) gives the target's orientation.
    /// </summary>
    public static AcFrame Subtract2(in CellFrame target, in CellFrame current)
    {
        var inverse = Quaternion.Conjugate(current.Orientation);
        var origin = Vector3.Transform(Offset(current, target), inverse);
        var rotation = AcFrame.SetRotate(AcFrame.Hamilton(inverse, target.Orientation), Quaternion.Identity);
        return new AcFrame(origin, rotation);
    }

    /// <summary>
    /// Retail <c>Position::heading</c> (0x005A9520 / 0x005AA5D0): the compass heading in degrees from
    /// <paramref name="from"/> towards <paramref name="to"/>, measured on the horizontal part of the offset (across
    /// landblocks); 0 when that part is shorter than 0.0002. The client normalises the level offset as
    /// <c>Vector3::normalize_check_small</c> does (one reciprocal, float components) and takes <c>atan2(y, x)</c> of the
    /// floats, so north is 0 and east 90.
    /// </summary>
    public static float HeadingTo(in CellFrame from, in CellFrame to) => (float)HeadingToUnrounded(from, to);

    /// <summary>
    /// <see cref="HeadingTo"/> as the client's x87 hands it back (0x005AA5D0 returns <c>fmod</c>'s result on the FPU
    /// stack), for the callers that add or subtract it before storing.
    /// </summary>
    public static double HeadingToUnrounded(in CellFrame from, in CellFrame to)
    {
        var level = Offset(from, to) with { Z = 0f };
        if (VectorMath.NormalizeCheckSmall(ref level))
        {
            return 0.0;
        }

        return (450.0 - (Math.Atan2(level.Y, level.X) * RadiansToDegrees)) % 360.0;
    }

    /// <summary>
    /// Retail <c>Position::cylinder_distance</c> (0x005A97F0 / 0x005AA8A0): the gap between two upright cylinders
    /// (radius, height, standing at their positions). The horizontal reach is the distance between the origins less
    /// both radii; the vertical gap is the lower top's distance below the higher base. Overlapping vertically, the result
    /// is the reach when positive, else minus the length of (gap, reach); apart vertically, the length of (gap, reach)
    /// when the reach is positive, else the gap.
    /// </summary>
    public static float CylinderDistance(float r1, float h1, in CellFrame p1, float r2, float h2, in CellFrame p2)
    {
        // The client's x87: the length and the radii's sum at 53 bits, the reach stored; the gap at 53 bits.
        var d = Offset(p1, p2);
        var length = Math.Sqrt((((double)d.X * d.X) + ((double)d.Y * d.Y)) + ((double)d.Z * d.Z));
        var reach = (double)(float)(length - ((double)r1 + r2));
        double gap;
        if (p1.Origin.Z <= p2.Origin.Z)
        {
            gap = p2.Origin.Z - ((double)p1.Origin.Z + h1);
        }
        else
        {
            gap = p1.Origin.Z - ((double)p2.Origin.Z + h2);
        }

        if (gap <= 0.0)
        {
            return reach <= 0.0 ? (float)-Math.Sqrt((gap * gap) + (reach * reach)) : (float)reach;
        }

        return reach <= 0.0 ? (float)gap : (float)Math.Sqrt((gap * gap) + (reach * reach));
    }

    /// <summary>
    /// Retail <c>Position::cylinder_distance_no_z</c> (0x005A98B0 / 0x005AA960): the distance between the origins less
    /// both radii (the offset's full length, despite the name).
    /// </summary>
    public static float CylinderDistanceNoZ(float r1, in CellFrame p1, float r2, in CellFrame p2) => (float)CylinderDistanceNoZUnrounded(r1, p1, r2, p2);

    /// <summary>
    /// <see cref="CylinderDistanceNoZ"/> as the client's x87 hands it back (0x005AA960 returns it on the FPU stack): the
    /// length and the radii's sum at 53 bits, for the callers that subtract from it before storing.
    /// </summary>
    public static double CylinderDistanceNoZUnrounded(float r1, in CellFrame p1, float r2, in CellFrame p2)
    {
        var d = Offset(p1, p2);
        return Math.Sqrt((((double)d.X * d.X) + ((double)d.Y * d.Y)) + ((double)d.Z * d.Z)) - ((double)r1 + r2);
    }

    /// <summary>
    /// Retail <c>Frame::get_heading</c> (0x00535760 / 0x005364A0) on a frame of <paramref name="orientation"/>: the compass
    /// heading in degrees of its forward (+Y) axis, 0 = north, 90 = east (<see cref="RetailFrames.GetHeading"/>, the one
    /// port of the client's arithmetic).
    /// </summary>
    public static float Heading(Quaternion orientation) => RetailFrames.GetHeading(new AcFrame(Vector3.Zero, orientation));

    /// <summary>
    /// Retail <c>Frame::set_heading</c> (0x00535E40 / 0x00536B80) on a frame of <paramref name="orientation"/>: the
    /// orientation whose forward axis has the compass heading <paramref name="degrees"/>, with the forward axis's height
    /// kept (<see cref="RetailHeadings.SetHeading"/>, the one port of the client's arithmetic); any roll is lost, and a
    /// degenerate direction keeps <paramref name="orientation"/>.
    /// </summary>
    public static Quaternion WithHeading(Quaternion orientation, float degrees) =>
        RetailHeadings.SetHeading(new AcFrame(Vector3.Zero, orientation), degrees).Orientation;
}

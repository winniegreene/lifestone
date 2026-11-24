using System.Numerics;
using System.Runtime.InteropServices;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.World.Scenery;

namespace Lifestone.RetailOracle;

/// <summary>
/// The client's <c>Frame</c> (a quaternion w, x, y, z; its cached 3 x 3 matrix at +0x10; the origin at +0x34) against Lifestone's: the matrix
/// <c>Frame::cache</c> (11.6096 0x00535B30) builds, and the four transforms the physics uses, <c>localtoglobal</c> (0x00452660),
/// <c>globaltolocal</c> (0x004526C0), <c>localtoglobalvec</c> (0x00452530) and <c>globaltolocalvec</c> (0x00452590), against the physics'
/// <see cref="AcFrame"/> and (where it has one) the scenery's retail-exact <see cref="RetailFrame"/>.
/// </summary>
internal static unsafe partial class Program
{
    private static readonly (string Name, Func<RetailImage, Options, int> Run)[] FrameVerbs =
    [
        ("frame-cache", FrameCacheVerb),
        ("frame-l2g", (i, o) => FrameTransform(i, o, "frame-l2g", 0x00452660, static (f, v) => f.LocalToGlobal(v))),
        ("frame-l2g-retail", (i, o) => FrameTransformRetail(i, o)),
        ("frame-g2l", (i, o) => FrameTransform(i, o, "frame-g2l", 0x004526C0, static (f, v) => f.GlobalToLocal(v))),
        ("frame-l2g-vec", (i, o) => FrameTransform(i, o, "frame-l2g-vec", 0x00452530, static (f, v) => f.LocalToGlobalVec(v))),
        ("frame-g2l-vec", (i, o) => FrameTransform(i, o, "frame-g2l-vec", 0x00452590, static (f, v) => f.GlobalToLocalVec(v))),
        ("frame-combine", (i, o) => FramePair(i, o, "frame-combine", 0x00512DE0, afterFrame: false, scaled: false, static (a, b, _) => AcFrame.Combine(a, b))),
        ("frame-combine-scaled", (i, o) => FramePair(i, o, "frame-combine-scaled", 0x00519B00, afterFrame: true, scaled: true, static (a, b, s) => AcFrame.Combine(a, b, s))),
        ("frame-combine-animation", (i, o) => FramePair(i, o, "frame-combine-animation", 0x00525D80, afterFrame: true, scaled: false, static (a, b, _) => AcFrame.CombineAnimation(a, b))),
        ("frame-subtract1", (i, o) => FramePair(i, o, "frame-subtract1", 0x00536260, afterFrame: true, scaled: false, static (a, b, _) => AcFrame.Subtract1(a, b))),
        ("frame-set-rotate", FrameSetRotate),
        ("frame-grotate", (i, o) => FrameTurn(i, o, "frame-grotate", 0x005364E0, static (f, w) => f.GRotate(w))),
        ("frame-rotate", (i, o) => FrameTurn(i, o, "frame-rotate", 0x004525F0, static (f, w) => f.Rotate(w))),
    ];

    /// <summary>The client's <c>AFrame</c> (an origin, then the quaternion w, x, y, z): 28 bytes.</summary>
    private static byte* ClientAFrame(Quaternion q, Vector3 origin)
    {
        var f = (byte*)NativeMemory.AllocZeroed(28);
        *(Vector3*)f = origin;
        *(float*)(f + 12) = q.W;
        *(float*)(f + 16) = q.X;
        *(float*)(f + 20) = q.Y;
        *(float*)(f + 24) = q.Z;
        return f;
    }

    private static AcFrame ReadFrame(byte* f) => new(*(Vector3*)(f + 0x34), new Quaternion(*(float*)(f + 4), *(float*)(f + 8), *(float*)(f + 12), *(float*)f));

    private static Vector3 RandomOrigin(Random r) =>
        new((float)(r.NextDouble() * 192.0), (float)(r.NextDouble() * 192.0), (float)((r.NextDouble() - 0.5) * 200.0));

    private static bool SameFrame(AcFrame a, AcFrame b) =>
        SameV(a.Origin, b.Origin) && SameF(a.Orientation.W, b.Orientation.W) && SameF(a.Orientation.X, b.Orientation.X)
        && SameF(a.Orientation.Y, b.Orientation.Y) && SameF(a.Orientation.Z, b.Orientation.Z);

    private static string F(AcFrame f) => $"{V(f.Origin)} q ({f.Orientation.W:R}, {f.Orientation.X:R}, {f.Orientation.Y:R}, {f.Orientation.Z:R})";

    /// <summary>
    /// A client function <c>out.f(a, b[, scale])</c> on two frames (<paramref name="afterFrame"/>: the second an <c>AFrame</c>). The output frame
    /// starts as a copy of the first, so the orientation <c>set_rotate</c> keeps on a bad result is the first one's, as Lifestone's ports keep it.
    /// </summary>
    private static int FramePair(RetailImage image, Options o, string name, uint function, bool afterFrame, bool scaled, Func<AcFrame, AcFrame, Vector3, AcFrame> port) => Each(name, o, (r, i) =>
    {
        var a = new AcFrame(RandomOrigin(r), RandomOrientation(r, i));
        var b = new AcFrame(Unit(r) * (float)(r.NextDouble() * 5.0), RandomOrientation(r, i + 1));
        var scale = (i % 4) switch
        {
            0 => Vector3.One,
            1 => new Vector3((float)(0.5 + (r.NextDouble() * 2.0))),
            _ => new Vector3((float)(0.5 + (r.NextDouble() * 2.0)), (float)(0.5 + (r.NextDouble() * 2.0)), (float)(0.5 + (r.NextDouble() * 2.0))),
        };
        var fa = ClientFrame(image, a.Orientation, a.Origin);
        var fb = afterFrame ? ClientAFrame(b.Orientation, b.Origin) : ClientFrame(image, b.Orientation, b.Origin);
        var output = ClientFrame(image, a.Orientation, a.Origin);
        var s = scale;
        if (scaled)
        {
            ((delegate* unmanaged[Thiscall]<byte*, byte*, byte*, Vector3*, void>)image.At(function))(output, fa, fb, &s);
        }
        else
        {
            ((delegate* unmanaged[Thiscall]<byte*, byte*, byte*, void>)image.At(function))(output, fa, fb);
        }

        var theirs = ReadFrame(output);
        NativeMemory.Free(fa);
        NativeMemory.Free(fb);
        NativeMemory.Free(output);
        var ours = port(a, b, scale);
        var same = SameFrame(theirs, ours);
        return (same, same ? string.Empty : $"a {F(a)} b {F(b)} scale {V(scale)}: retail {F(theirs)} ours {F(ours)}");
    });

    /// <summary>The client's quaternion argument by value: w, x, y, z.</summary>
    private readonly record struct ClientQuaternion(float W, float X, float Y, float Z);

    /// <summary><c>Frame::set_rotate</c> (0x00535DC0) on a frame holding one orientation, handed another not quite unit length (or none at all).</summary>
    private static int FrameSetRotate(RetailImage image, Options o) => Each("frame-set-rotate", o, (r, i) =>
    {
        var previous = RandomOrientation(r, i);
        var q = RandomOrientation(r, i + 1);
        var stretch = (i % 5) switch
        {
            0 => 1f,
            1 => (float)(1.0 + ((r.NextDouble() - 0.5) * 1e-3)),
            2 => (float)(0.1 + (r.NextDouble() * 10.0)),
            3 => 0f,
            _ => (float)(1.0 + ((r.NextDouble() - 0.5) * 1e-6)),
        };
        q = new Quaternion(q.X * stretch, q.Y * stretch, q.Z * stretch, q.W * stretch);
        var f = ClientFrame(image, previous, Vector3.Zero);
        ((delegate* unmanaged[Thiscall]<byte*, ClientQuaternion, void>)image.At(0x00535DC0))(f, new ClientQuaternion(q.W, q.X, q.Y, q.Z));
        var theirs = ReadFrame(f).Orientation;
        NativeMemory.Free(f);
        var ours = AcFrame.SetRotate(q, previous);
        var same = SameF(theirs.W, ours.W) && SameF(theirs.X, ours.X) && SameF(theirs.Y, ours.Y) && SameF(theirs.Z, ours.Z);
        return (same, same ? string.Empty
            : $"q ({q.W:R}, {q.X:R}, {q.Y:R}, {q.Z:R}) previous ({previous.W:R}, {previous.X:R}, {previous.Y:R}, {previous.Z:R}): retail ({theirs.W:R}, {theirs.X:R}, {theirs.Y:R}, {theirs.Z:R}) ours ({ours.W:R}, {ours.X:R}, {ours.Y:R}, {ours.Z:R})");
    });

    /// <summary>A turn of a frame by a rotation vector, as the client's <c>this.f(&amp;w)</c>; the vector's length from none to two radians.</summary>
    private static int FrameTurn(RetailImage image, Options o, string name, uint function, Func<AcFrame, Vector3, AcFrame> port) => Each(name, o, (r, i) =>
    {
        var frame = new AcFrame(RandomOrigin(r), RandomOrientation(r, i));
        var length = (i % 4) switch
        {
            0 => r.NextDouble() * 0.001,
            1 => r.NextDouble() * 0.05,
            _ => r.NextDouble() * 2.0,
        };
        var w = Unit(r) * (float)length;
        var f = ClientFrame(image, frame.Orientation, frame.Origin);
        var turn = w;
        ((delegate* unmanaged[Thiscall]<byte*, Vector3*, void>)image.At(function))(f, &turn);
        var theirs = ReadFrame(f);
        NativeMemory.Free(f);
        var ours = port(frame, w);
        var same = SameFrame(theirs, ours);
        return (same, same ? string.Empty : $"frame {F(frame)} w {V(w)}: retail {F(theirs)} ours {F(ours)}");
    });

    /// <summary>A quaternion as the dats store them: a quarter turn about z, any heading, or any orientation; normalised in float.</summary>
    private static Quaternion RandomOrientation(Random r, int i)
    {
        var q = (i % 3) switch
        {
            0 => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)(r.Next(4) * Math.PI / 2.0)),
            1 => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)(r.NextDouble() * Math.PI * 2.0)),
            _ => Quaternion.Normalize(new Quaternion((float)(r.NextDouble() - 0.5), (float)(r.NextDouble() - 0.5), (float)(r.NextDouble() - 0.5), (float)(r.NextDouble() - 0.5))),
        };
        return q;
    }

    /// <summary>The client's Frame for <paramref name="q"/> at <paramref name="origin"/>, its matrix cached by Frame::cache.</summary>
    private static byte* ClientFrame(RetailImage image, Quaternion q, Vector3 origin)
    {
        var f = (byte*)NativeMemory.AllocZeroed(0x40);
        *(float*)f = q.W;
        *(float*)(f + 4) = q.X;
        *(float*)(f + 8) = q.Y;
        *(float*)(f + 12) = q.Z;
        *(Vector3*)(f + 0x34) = origin;
        ((delegate* unmanaged[Thiscall]<byte*, void>)image.At(FrameCache))(f);
        return f;
    }

    private static int FrameCacheVerb(RetailImage image, Options o) => Each("frame-cache", o, (r, i) =>
    {
        var q = RandomOrientation(r, i);
        var f = ClientFrame(image, q, Vector3.Zero);
        var ours = RetailFrame.FromStored(Vector3.Zero, q).Matrix;
        var same = true;
        for (var k = 0; k < 9; k++)
        {
            same &= SameF(*(float*)(f + 0x10 + (4 * k)), ours[k]);
        }

        var theirs = string.Join(", ", Enumerable.Range(0, 9).Select(k => (*(float*)(f + 0x10 + (4 * k))).ToString("R", C)));
        var mine = string.Join(", ", ours.ToArray().Select(v => v.ToString("R", C)));
        NativeMemory.Free(f);
        return (same, same ? string.Empty : $"q ({q.W:R}, {q.X:R}, {q.Y:R}, {q.Z:R}): retail [{theirs}] ours [{mine}]");
    });

    private static int FrameTransform(RetailImage image, Options o, string name, uint function, Func<AcFrame, Vector3, Vector3> port) => Each(name, o, (r, i) =>
    {
        var q = RandomOrientation(r, i);
        var origin = new Vector3((float)(r.NextDouble() * 192.0), (float)(r.NextDouble() * 192.0), (float)((r.NextDouble() - 0.5) * 200.0));
        var v = Unit(r) * (float)(r.NextDouble() * 20.0);
        var f = ClientFrame(image, q, origin);
        var result = default(Vector3);
        var input = v;
        _ = ((delegate* unmanaged[Thiscall]<byte*, Vector3*, Vector3*, Vector3*>)image.At(function))(f, &result, &input);
        NativeMemory.Free(f);
        var ours = port(new AcFrame(origin, q), v);
        return (SameV(result, ours), SameV(result, ours) ? string.Empty : $"q ({q.W:R}, {q.X:R}, {q.Y:R}, {q.Z:R}) origin {V(origin)} v {V(v)}: retail {V(result)} ours {V(ours)}");
    });

    private static int FrameTransformRetail(RetailImage image, Options o) => Each("frame-l2g-retail", o, (r, i) =>
    {
        var q = RandomOrientation(r, i);
        var origin = new Vector3((float)(r.NextDouble() * 192.0), (float)(r.NextDouble() * 192.0), (float)((r.NextDouble() - 0.5) * 200.0));
        var v = Unit(r) * (float)(r.NextDouble() * 20.0);
        var f = ClientFrame(image, q, origin);
        var result = default(Vector3);
        var input = v;
        _ = ((delegate* unmanaged[Thiscall]<byte*, Vector3*, Vector3*, Vector3*>)image.At(0x00452660))(f, &result, &input);
        NativeMemory.Free(f);
        var ours = RetailFrame.FromStored(origin, q).LocalToGlobal(v);
        return (SameV(result, ours), SameV(result, ours) ? string.Empty : $"q ({q.W:R}, {q.X:R}, {q.Y:R}, {q.Z:R}) origin {V(origin)} v {V(v)}: retail {V(result)} ours {V(ours)}");
    });
}

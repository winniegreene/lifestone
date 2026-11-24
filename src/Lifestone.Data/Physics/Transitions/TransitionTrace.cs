using System.Globalization;
using System.Numerics;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;

namespace Lifestone.Data.Physics.Transitions;

/// <summary>
/// The retail oracle's step trace (docs/retail-oracle.md, "Tracing a step"): while <see cref="Sink"/> is set, the transition's functions print what
/// they were handed in the same words as the oracle's hooks on the client's own functions, so the two traces compare line by line.
/// </summary>
internal static class TransitionTrace
{
    /// <summary>Where the lines go; null (the default) traces nothing and costs one test per call.</summary>
    internal static Action<string>? Sink { get; set; }

    /// <summary>
    /// Told each transition an object asks for (its position, the requested one) before it runs: the oracle's lockstep, which hands the same
    /// request to the client's own body. Null (the default) costs one test per transition.
    /// </summary>
    internal static Action<CellFrame, CellFrame>? Requested { get; set; }

    internal static string Check(Transition t) =>
        $"check 0x{t.SpherePath.CheckPos.CellId:X8} {V(t.SpherePath.CheckPos.Frame.Origin)} sphere {V(t.SpherePath.GlobalSphere[0].Center)}";

    internal static string Normals(Transition t)
    {
        var c = t.CollisionInfo;
        return $"collision {(c.CollisionNormalValid ? V(c.CollisionNormal) : "none")} sliding {(c.SlidingNormalValid ? V(c.SlidingNormal) : "none")} contact {(c.ContactPlaneValid ? P(c.ContactPlane) : "none")}";
    }

    internal static string Cell(PhysCell? cell) => cell is null ? "null" : $"0x{cell.Id:X8}";

    internal static string V(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"({v.X:R}, {v.Y:R}, {v.Z:R})");

    internal static string P(Plane p) => string.Create(CultureInfo.InvariantCulture, $"{V(p.Normal)} d {p.D:R}");

    internal static string F(float f) => f.ToString("R", CultureInfo.InvariantCulture);
}

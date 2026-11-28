using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.Primitives;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>How a body fared on one way of the room graph (<see cref="RoomWayCheck.Walk"/>).</summary>
public enum RoomWayAnswer
{
    /// <summary>The body walked it.</summary>
    Walked,

    /// <summary>The collision stopped the stepped body at every place across the opening, and a body-wide sweep at chest height is stopped at every one too.</summary>
    Blocked,

    /// <summary>The stepped body was stopped at every place, but the sweep passes at one: the two disagree, and the way stays as the room graph has it.</summary>
    Unsure,

    /// <summary>No body stands at the way's start, so nothing was learned.</summary>
    NotPlaced,

    /// <summary>A jump, a drop or a way with no start: found by a body already, or not a walk.</summary>
    NotChecked,
}

/// <summary>
/// A way of the room graph walked by a body on the dats' collision (docs/dungeon-maps.md, "A way is confirmed by a body"). The room graph joins two rooms from their portal's shape and their floors alone, so it can
/// hold a doorway the collision walls off. Two checks must both find the way shut before it is called blocked:
/// <list type="bullet">
/// <item>a body placed before the way and stepped along it by the walking body's own transition (<see cref="PhysicsObj.TryTransitionTo"/> with its contact carried, as <c>PhysicsOracle</c> steps a hop), which must come
/// to the way's far point on the ground;</item>
/// <item>a sphere as wide as the body swept along the way at chest height (<see cref="PhysicsWorld.SweepBolt"/>, as a pit's jump line is swept).</item>
/// </list>
/// A doorway is tried at its middle, then at four more places across its opening. The distances are the check's own settings, not game facts.
/// </summary>
public static class RoomWayCheck
{
    /// <summary>The cause a map's closed list names for a way the body does not walk.</summary>
    public const string Cause = "collision";

    /// <summary>The length of one step of the body: about two frames of a run at 60 frames a second.</summary>
    public const float StepMetres = 0.25f;

    /// <summary>How far before the way's start the body is stepped back, so that it meets a wall at the opening from the room's side.</summary>
    public const float BackMetres = 0.8f;

    /// <summary>How near its far point the body must come.</summary>
    public const float ArriveMetres = 0.35f;

    /// <summary>How near a point on the way the body must come before it turns to the next.</summary>
    public const float PassMetres = 0.5f;

    /// <summary>How far from where it was asked a placed body may stand and still count as placed there.</summary>
    public const float PlacedWithinMetres = 0.35f;

    /// <summary>How far from the opening's edge the outermost tries keep the body's middle: its half width and a hand's breadth.</summary>
    public const float EdgeMetres = CellRoutePlanner.HumanHalfWidth + 0.1f;

    /// <summary>The height over the way's points at which the sphere is swept: over a step a body climbs (<see cref="CellRoutePlanner.StepUpMetres"/>) by the sphere's own radius and a hand's breadth.</summary>
    public const float SweepHeightMetres = CellRoutePlanner.StepUpMetres + CellRoutePlanner.HumanHalfWidth + 0.1f;

    /// <summary>Whether a way of this kind is walked by the check: the room graph's own ways. A jump and a drop were found by a body already.</summary>
    /// <param name="kind">The kind.</param>
    public static bool Checks(RoomEdgeKind kind) => kind is RoomEdgeKind.Doorway or RoomEdgeKind.FloorCrossing or RoomEdgeKind.Stair or RoomEdgeKind.PairedDoor or RoomEdgeKind.StaticRun;

    /// <summary>Walks <paramref name="edge"/> with <paramref name="walker"/>'s body and says how it fared; <paramref name="stopped"/> is where the body stood when the middle try ended.</summary>
    /// <param name="walker">A walker in the landblock's physics world. It is left wherever the last try put it.</param>
    /// <param name="edge">The way.</param>
    /// <param name="stopped">Where the middle try's body stopped, or null when it was not placed.</param>
    public static RoomWayAnswer Walk(OfflineWalker walker, RoomEdge edge, out Vector3? stopped)
    {
        ArgumentNullException.ThrowIfNull(walker);
        ArgumentNullException.ThrowIfNull(edge);
        stopped = null;
        if (!Checks(edge.Kind))
        {
            return RoomWayAnswer.NotChecked;
        }

        Vector3[] points = [.. (edge.Approach is { } a ? new[] { a.Origin } : []), .. edge.Climb.Select(c => c.Origin), edge.Push.Origin];
        if (points.Length < 2)
        {
            return RoomWayAnswer.NotChecked;
        }

        var startCell = edge.Approach?.CellId ?? (edge.Climb.Count > 0 ? edge.Climb[0].CellId : edge.FromCell);
        var ahead = Flat(points[1] - points[0]);
        if (ahead.LengthSquared() < 1e-6f)
        {
            return RoomWayAnswer.NotChecked;
        }

        ahead = Vector3.Normalize(ahead);
        var across = new Vector3(-ahead.Y, ahead.X, 0f);

        // A plain opening is tried across its width; a stair or a run has one line.
        var reach = edge.Width is { } width && edge.Climb.Count == 0 ? MathF.Max(0f, (width / 2f) - EdgeMetres) : 0f;
        float[] offsets = reach > 0.05f ? [0f, reach / 2f, -reach / 2f, reach, -reach] : [0f];
        var placedOnce = false;
        foreach (var offset in offsets)
        {
            Vector3[] line = [.. points.Select(p => p + (across * offset))];
            foreach (var back in new[] { true, false })
            {
                var answer = Try(walker, startCell, line, ahead, back, out var at);
                if (offset == 0f && back)
                {
                    stopped = at;
                }

                if (answer == RoomWayAnswer.Walked)
                {
                    return RoomWayAnswer.Walked;
                }

                placedOnce |= answer == RoomWayAnswer.Blocked;
            }
        }

        if (!placedOnce)
        {
            return RoomWayAnswer.NotPlaced;
        }

        // The second opinion: a wall across the opening stops a body-wide sphere at chest height too. Where it passes, the stepped body was stopped by something the sweep does not meet, and the way is left alone.
        var up = new Vector3(0f, 0f, SweepHeightMetres);
        var body = new PhysSphere(Vector3.Zero, CellRoutePlanner.HumanHalfWidth);
        foreach (var offset in offsets)
        {
            var clear = true;
            for (var i = 1; i < points.Length && clear; i++)
            {
                var shift = (across * offset) + up;
                var from = new CellFrame(i == 1 ? startCell : edge.FromCell, new AcFrame(points[i - 1] + shift - (i == 1 ? ahead * BackMetres : Vector3.Zero), Quaternion.Identity));
                var to = new CellFrame(edge.ToCell, new AcFrame(points[i] + shift, Quaternion.Identity));
                clear = walker.World.SweepBolt(in from, in to, in body).Line == BoltLine.Clear;
            }

            if (clear)
            {
                return RoomWayAnswer.Unsure;
            }
        }

        return RoomWayAnswer.Blocked;
    }

    /// <summary>
    /// One try along <paramref name="points"/>. The body is placed at the first point, the room graph's own point on the floor. With <paramref name="back"/> it is first stepped back <see cref="BackMetres"/> over the
    /// ground it finds there (a ramp's floor is not at the point's height a step back). Then it is stepped from point to point.
    /// </summary>
    private static RoomWayAnswer Try(OfflineWalker walker, uint startCell, Vector3[] points, Vector3 ahead, bool back, out Vector3? stopped)
    {
        stopped = null;
        var body = walker.Physics;
        bool Place(Vector3 at)
        {
            body.SetVelocity(Vector3.Zero);
            return body.SetPosition(new CellFrame(startCell, new AcFrame(at + new Vector3(0f, 0f, 0.05f), Quaternion.Identity)), SetPositionFlags.Placement) == SetPositionError.OK
                && Flat(body.Position.Origin - at).Length() <= PlacedWithinMetres
                && MathF.Abs(body.Position.Origin.Z - at.Z) <= CellRoutePlanner.StepUpMetres;
        }

        if (!Place(points[0]))
        {
            return RoomWayAnswer.NotPlaced;
        }

        for (var stepped = 0f; back && stepped < BackMetres; stepped += StepMetres)
        {
            var at = body.Position;
            if (!body.TryTransitionTo(new CellFrame(at.CellId, new AcFrame(at.Origin - (ahead * StepMetres), at.Frame.Orientation)), carriedContact: true) || !walker.OnGround)
            {
                return RoomWayAnswer.NotPlaced; // no ground behind the point (a brink, a wall): the try from the point itself answers
            }
        }

        var length = 0f;
        for (var i = 1; i < points.Length; i++)
        {
            length += Flat(points[i] - points[i - 1]).Length();
        }

        var most = (int)((length + BackMetres) / StepMetres * 2f) + 8;
        var next = 1;
        for (var step = 0; step < most; step++)
        {
            var at = body.Position;
            stopped = at.Origin;
            var to = Flat(points[next] - at.Origin);
            var left = to.Length();
            var last = next == points.Length - 1;
            if (left <= (last ? ArriveMetres : PassMetres))
            {
                if (last)
                {
                    return RoomWayAnswer.Walked;
                }

                next++;
                continue;
            }

            var move = to / left * MathF.Min(StepMetres, left);
            if (!body.TryTransitionTo(new CellFrame(at.CellId, new AcFrame(at.Origin + move, at.Frame.Orientation)), carriedContact: true) || !walker.OnGround)
            {
                stopped = body.Position.Origin;
                return RoomWayAnswer.Blocked;
            }

            if (Flat(body.Position.Origin - at.Origin).Length() < StepMetres * 0.02f)
            {
                stopped = body.Position.Origin;
                return RoomWayAnswer.Blocked; // the transition held the body where it was
            }
        }

        stopped = body.Position.Origin;
        return RoomWayAnswer.Blocked;
    }

    private static Vector3 Flat(Vector3 v) => v with { Z = 0f };
}

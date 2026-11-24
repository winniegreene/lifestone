using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Primitives;
using Lifestone.Data.Physics.World;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>
/// Where a body stands in a room: the place round the room's frame a body fits, stays in the room and can leave it by (<see cref="Stand"/>), and which of the room's doorways the ground leads to from a place
/// (<see cref="Floods"/>). Moved from the world walk's rooms verb (W5, docs/world-walk.md) so the dungeon maps (M7 head start, docs/dungeon-maps.md) stand in the same places as the walks; the walk's results are unchanged.
/// </summary>
public static class RoomStanding
{
    /// <summary>Where round a floor's centre a body is tried, in order: the centre first. A room's frame is a goal in the game, where a body comes to rest near it; a start needs a place a body fits. Not retail: the walk's own.</summary>
    private static readonly Vector3[] Nudges =
    [
        Vector3.Zero, new(0, 0, 0.05f), new(0, 0, 0.25f),
        new(0.3f, 0, 0.05f), new(-0.3f, 0, 0.05f), new(0, 0.3f, 0.05f), new(0, -0.3f, 0.05f),
        new(0.75f, 0, 0.05f), new(-0.75f, 0, 0.05f), new(0, 0.75f, 0.05f), new(0, -0.75f, 0.05f),
    ];

    /// <summary>Where a body is tried farther out, only for a room where none of <see cref="Nudges"/> holds a body at all. Not retail: the walk's own.</summary>
    private static readonly Vector3[] FarNudges = [.. Ring(1.25f), .. Ring(2f)];

    /// <summary>How far the route check's ground probe may find the floor from a standing place's own height (<see cref="Stand"/>). Not retail: the walk's own.</summary>
    private const float StandFloorMetres = 0.3f;

    /// <summary>
    /// M7 maps: the floor point a body stands on at <paramref name="at"/> in <paramref name="cell"/>, by <see cref="Stand"/>'s own test (a placement that holds in the cell, and the route check's ground probe finding the floor
    /// within <see cref="StandFloorMetres"/>), or null.
    /// </summary>
    /// <param name="walker">The walker whose body is placed.</param>
    /// <param name="world">Its physics world.</param>
    /// <param name="cell">The room.</param>
    /// <param name="at">The point, landblock-local.</param>
    public static Vector3? StandsAt(OfflineWalker walker, PhysicsWorld world, uint cell, Vector3 at)
    {
        ArgumentNullException.ThrowIfNull(walker);
        ArgumentNullException.ThrowIfNull(world);
        var frame = new CellFrame(cell, new AcFrame(at, Quaternion.Identity));
        return walker.Place(frame) && walker.Position.CellId == cell
            && world.TryFixedGroundZ(frame, walker.Physics.Setup!.Spheres[0], out var floor, out _) && MathF.Abs(floor - at.Z) <= StandFloorMetres
            ? at with { Z = floor }
            : null;
    }

    /// <summary>The place round the room's frame a body fits, stays in the room and can leave it by; null when none, with <paramref name="elsewhere"/> set when a body fitted only by leaving the room.</summary>
    /// <remarks>
    /// Of <see cref="Nudges"/>, the first place where the route check's own ground probe finds the floor too (within <see cref="StandFloorMetres"/>) and from which the ground leads to every doorway
    /// the room is walked through (<see cref="Floods"/>) is taken: a floor's centre can lie in a solid the placement does not catch (a long table, 0x2D5A0105), where the check rightly refuses every walk
    /// to or from it and the body still walks it, and a place beside the centre can lie in a nook the room's doorways cannot be reached from (behind a raised block, 0x80900102 and its 12 copies; between
    /// bookshelves, 0x00D00115). When no place near the centre reaches them all, <see cref="FarNudges"/> are tried too, and the place reaching the most is taken, the first of equals. With no place the
    /// probe finds near the centre, <see cref="FarNudges"/> are tried for one it does (a room round a solid at its centre, 0x89040106, where the body fitted only on top of it); with none there either,
    /// the first place the body fits is taken, and <paramref name="unprobed"/> says so (a sliver of a room a body overhangs, a sloping floor).
    /// <paramref name="short"/> is how many of the room's doorways the place taken does not reach.
    /// </remarks>
    public static (CellFrame Frame, int Nudge)? Stand(OfflineWalker walker, PhysicsWorld world, RoomGraph graph, IReadOnlyDictionary<uint, CellFrame> rooms, in CellFrame room, out bool elsewhere, out bool unprobed, out int @short)
    {
        elsewhere = false;
        unprobed = false;
        @short = 0;
        var foot = walker.Physics.Setup!.Spheres[0];
        var cell = graph.Cells.GetCell(room.CellId)!;
        var doors = Doors(graph, cell, rooms);
        var floods = new Floods(world, foot, graph.Cells, cell, room.Origin, doors);
        (CellFrame Frame, int Nudge)? fits = null;
        (CellFrame Frame, int Nudge, int Reached)? best = null;
        bool Probed(in CellFrame at, out float floor) => world.TryFixedGroundZ(at, foot, out floor, out _) && MathF.Abs(floor - at.Origin.Z) <= StandFloorMetres;
        for (var i = 0; i < Nudges.Length; i++)
        {
            var at = new CellFrame(room.CellId, new AcFrame(room.Origin + Nudges[i], Quaternion.Identity));
            if (walker.Place(at))
            {
                if (walker.Position.CellId == room.CellId)
                {
                    if (Probed(at, out var floor))
                    {
                        var reached = floods.Reach(at.Origin with { Z = floor });
                        if (reached == doors.Count)
                        {
                            return (at, i);
                        }

                        if (best is null || reached > best.Value.Reached)
                        {
                            best = (at, i, reached);
                        }

                        continue;
                    }

                    fits ??= (at, i);
                    continue;
                }

                elsewhere = true;
            }
        }

        (CellFrame Frame, int Nudge)? farFits = null;
        if (best is null || best.Value.Reached < doors.Count)
        {
            for (var i = 0; i < FarNudges.Length; i++)
            {
                var at = new CellFrame(room.CellId, new AcFrame(room.Origin + FarNudges[i], Quaternion.Identity));
                if (!walker.Place(at) || walker.Position.CellId != room.CellId)
                {
                    continue;
                }

                if (!Probed(at, out var floor))
                {
                    farFits ??= (at, Nudges.Length + i);
                    continue;
                }

                if (floods.Reach(at.Origin with { Z = floor }) is var reached && (best is null || reached > best.Value.Reached))
                {
                    best = (at, Nudges.Length + i, reached);
                    if (reached == doors.Count)
                    {
                        break;
                    }
                }
            }
        }

        if (best is { } taken)
        {
            @short = doors.Count - taken.Reached;
            return (taken.Frame, taken.Nudge);
        }

        if (fits is not null)
        {
            unprobed = true;
            return fits;
        }

        if (!elsewhere && farFits is not null)
        {
            unprobed = true;
            return farFits;
        }

        return null;
    }

    /// <summary>How far inside a doorway the walk looks for the ground leading to it. Not retail: the walk's own.</summary>
    private const float DoorwayInsideMetres = 0.5f;

    /// <summary>How near a doorway's inside point (<see cref="DoorwayInsideMetres"/>) the ground must lead, across. Not retail: the walk's own.</summary>
    private const float DoorReachMetres = 0.6f;

    /// <summary>The spacing of <see cref="Floods"/>' grid. Not retail: the walk's own.</summary>
    private const float FloodGridMetres = 0.25f;

    /// <summary>The spacing of the probes along a straight line to a doorway. Not retail: the walk's own.</summary>
    private const float LineSampleMetres = 0.1f;

    /// <summary>The most probes one room's floods make (a floor of 400 m² at <see cref="FloodGridMetres"/>). Not retail: the walk's own.</summary>
    private const int FloodProbeCap = 6400;

    /// <summary>The points just inside each doorway of <paramref name="cell"/> the walk crosses into a room with a place, at the sill's height.</summary>
    public static List<Vector3> Doors(RoomGraph graph, EnvCellData cell, IReadOnlyDictionary<uint, CellFrame> rooms)
    {
        var doors = new List<Vector3>();
        foreach (var portal in cell.Portals)
        {
            if (!portal.LeadsOutside && rooms.ContainsKey(portal.OtherCellId) && graph.Cells.GetCell(portal.OtherCellId) is not null && graph.IsPassable(cell, portal)
                && graph.Planner.DoorwayOf(cell, portal) is { } door)
            {
                var inside = door.Centre - (new Vector3(door.Outward.X, door.Outward.Y, 0f) * DoorwayInsideMetres);
                doors.Add(inside with { Z = door.Sill });
            }
        }

        return doors;
    }

    /// <summary>
    /// Which of a room's doorways the ground leads to from a place: the route check's own ground probe, each step at most <see cref="CellRoutePlanner.StepUpMetres"/> up or down from the one before,
    /// first along a straight line to each doorway, then, when a line fails, over the room's floor on a grid (<see cref="FloodGridMetres"/>), kept in the room. The grid's parts are shared by the places
    /// tried in one room. A gap narrower than the grid can be stepped over: the test only ever moves a place to one that reaches more.
    /// </summary>
    public sealed class Floods(PhysicsWorld world, PhysSphere foot, LandblockCellSet cells, EnvCellData cell, Vector3 anchor, List<Vector3> doors)
    {
        private static readonly (int X, int Y)[] Around = [(0, 0), (1, 0), (-1, 0), (0, 1), (0, -1)];

        private readonly Dictionary<(int X, int Y), (float Z, int Part)> _nodes = [];
        private readonly HashSet<(int X, int Y)> _closed = [];
        private readonly List<HashSet<int>> _reaches = [];
        private int _probes;

        /// <summary>How many of the doorways the ground leads to from <paramref name="from"/> (on its floor).</summary>
        public int Reach(Vector3 from)
        {
            if (doors.TrueForAll(door => Line(from, door)))
            {
                return doors.Count;
            }

            var near = Node(from);
            foreach (var (dx, dy) in Around)
            {
                if (_nodes.TryGetValue((near.X + dx, near.Y + dy), out var node) && MathF.Abs(node.Z - from.Z) <= CellRoutePlanner.StepUpMetres)
                {
                    return _reaches[node.Part].Count;
                }
            }

            foreach (var (dx, dy) in Around)
            {
                var key = (near.X + dx, near.Y + dy);
                if (!_nodes.ContainsKey(key) && Ground(key, from.Z) is { } z)
                {
                    return Flood(key, z);
                }
            }

            return 0;
        }

        private (int X, int Y) Node(Vector3 at) => ((int)MathF.Round((at.X - anchor.X) / FloodGridMetres), (int)MathF.Round((at.Y - anchor.Y) / FloodGridMetres));

        private Vector3 At((int X, int Y) key, float z) => new(anchor.X + (key.X * FloodGridMetres), anchor.Y + (key.Y * FloodGridMetres), z);

        private static bool Near(Vector3 at, Vector3 door) =>
            new Vector2(at.X - door.X, at.Y - door.Y).Length() <= DoorReachMetres && MathF.Abs(at.Z - door.Z) <= CellRoutePlanner.StepUpMetres;

        private float? Probe(Vector3 at)
        {
            _probes++;
            return world.TryFixedGroundZ(new CellFrame(cell.Id, new AcFrame(at, Quaternion.Identity)), foot, out var z, out _) && MathF.Abs(z - at.Z) <= CellRoutePlanner.StepUpMetres ? z : null;
        }

        private bool Line(Vector3 from, Vector3 door)
        {
            var across = new Vector2(door.X - from.X, door.Y - from.Y);
            var length = across.Length();
            var z = from.Z;
            for (var d = 0f; ; d += LineSampleMetres)
            {
                var at = length > 0f ? from + (new Vector3(across.X, across.Y, 0f) * (MathF.Min(d, length) / length)) : from;
                if (Near(at with { Z = z }, door))
                {
                    return true;
                }

                if (d >= length || Probe(at with { Z = z }) is not { } next)
                {
                    return false;
                }

                z = next;
            }
        }

        private float? Ground((int X, int Y) key, float fromZ)
        {
            if (_closed.Contains(key) || _probes >= FloodProbeCap)
            {
                return null;
            }

            var at = At(key, fromZ);
            if (!cells.Contains(cell, at + new Vector3(0f, 0f, 0.5f)) || Probe(at) is not { } z)
            {
                _closed.Add(key);
                return null;
            }

            return z;
        }

        private int Flood((int X, int Y) start, float z)
        {
            var part = _reaches.Count;
            var reach = new HashSet<int>();
            _reaches.Add(reach);
            _nodes[start] = (z, part);
            var queue = new Queue<(int X, int Y)>();
            queue.Enqueue(start);
            while (queue.Count > 0 && reach.Count < doors.Count)
            {
                var key = queue.Dequeue();
                var here = _nodes[key].Z;
                var at = At(key, here);
                for (var k = 0; k < doors.Count; k++)
                {
                    if (Near(at, doors[k]))
                    {
                        reach.Add(k);
                    }
                }

                foreach (var next in new[] { (key.X + 1, key.Y), (key.X - 1, key.Y), (key.X, key.Y + 1), (key.X, key.Y - 1) })
                {
                    if (!_nodes.ContainsKey(next) && Ground(next, here) is { } nz)
                    {
                        _nodes[next] = (nz, part);
                        queue.Enqueue(next);
                    }
                }
            }

            return reach.Count;
        }
    }

    /// <summary>Eight places round a floor's centre at <paramref name="metres"/>, 0.05 m up.</summary>
    private static Vector3[] Ring(float metres) =>
        [.. Enumerable.Range(0, 8).Select(k => new Vector3(metres * MathF.Cos(k * MathF.PI / 4f), metres * MathF.Sin(k * MathF.PI / 4f), 0.05f))];
}

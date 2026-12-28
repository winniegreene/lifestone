using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>The maps' jumps up a wall and across a shaft from a room's floor (docs/dungeon-maps.md, "Jumps up and across").</summary>
public sealed partial class DatSpotWorld
{
    /// <summary>
    /// The Run skill of the body the jumps up and across are searched with: Qwinnie at level 80 with her buffs, the ladder's top (cache/dungeon-fit/runs/Qwinnie/afd34c43070b, sheet.json, skill Run, current 322). The plate body
    /// (<see cref="DungeonMapBuilder.PlateBodyRunSkill"/>) does not make the Lower Reservoir's jump through the window (LowerReservoirExitDatTests). A way it finds is proved again by her own body on her walk.
    /// </summary>
    public const int ReachBodyRunSkill = 322;

    /// <summary>The Jump skill of the search's body (<see cref="ReachBodyRunSkill"/>'s source).</summary>
    public const int ReachBodyJumpSkill = 352;

    /// <summary>How far back from the take-off a running jump's run-up starts, longest first. Not retail: Lifestone's own.</summary>
    public static readonly float[] RunUpMetres = [8f, 5f];

    /// <summary>How far back from the take-off a standing long jump starts (she runs while the bar fills), longest first. Not retail: Lifestone's own.</summary>
    public static readonly float[] StandBackMetres = [10f, 7f, 4f, 1f];

    /// <summary>How far past the opening into the far room the aim lies. Not retail: Lifestone's own.</summary>
    public const float AimIntoMetres = 0.75f;

    /// <summary>How far inside the room the take-off lies from its floor's edge or its opening. Not retail: Lifestone's own.</summary>
    public const float TakeOffInsideMetres = 0.5f;

    /// <summary>The longest flight past the reach body's full-bar running jump a target is tried at, in metres. Not retail: Lifestone's own.</summary>
    public const float FlightSlackMetres = 1f;

    /// <summary>The highest a target's floor is tried above the take-off's, in metres: twice the reach body's full-bar jump height. Not retail: Lifestone's own bound.</summary>
    public static readonly float RiseMetres = 2f * (float)Lifestone.Data.Motion.MovementSystem.GetJumpHeight(0f, ReachBodyJumpSkill, 1f, 1f);

    /// <summary>How far back from the take-off a sill jump's run-up starts (<see cref="SillJumps"/>), longest first: the reach body, at its Run, overruns the brink from farther back. Not retail: Lifestone's own.</summary>
    public static readonly float[] SillRunUpMetres = [3f, 2f, 1.5f];

    /// <summary>
    /// Whether the search also jumps from sill to sill over a cell with no floor that holds something to stand on (<see cref="SillJump"/>): planks over a shaft, between doorways too thin for a run-up or a landing. A role whose walks
    /// take it says so (<see cref="Mage.CharacterRole.JumpsSills"/>). The maps' files are built without it: such a way can join two of their dungeons.
    /// </summary>
    public bool SillJumps { get; init; }

    private readonly Dictionary<uint, IReadOnlyList<MapWay>> _jumps = [];

    /// <summary>The targets the jump search tried in the rooms read so far (a room's floor and a room across a gap it does not walk to).</summary>
    public int JumpTargets { get; private set; }

    /// <summary>The jumps the search proved on the body (each a plan on its ghost played on it).</summary>
    public int JumpsTried { get; private set; }

    /// <summary>Of the targets, the ones a jump reached: a <c>running-jump</c> or <c>standing-jump</c> way each.</summary>
    public int JumpsLanded { get; private set; }

    /// <summary>The wall time of the jump search in the rooms read so far, in milliseconds; 0 without a <see cref="Clock"/>.</summary>
    public long JumpSearchMilliseconds { get; private set; }

    /// <summary>The clock that times the jump search, for the reports alone; null leaves it untimed (the session layer reads no ambient clock).</summary>
    public TimeProvider? Clock { get; init; }

    /// <summary>
    /// The jumps up and across from <paramref name="roomId"/>'s floor (docs/dungeon-maps.md, "Jumps up and across"), worked out once a room: toward each room across a gap the room does not walk to (a cell with no floor beside it, or
    /// a doorway the room graph does not walk, and the rooms past that cell), a running jump from a run-up and a standing long jump from a few places back from the take-off (its floor's edge nearest the aim, or points across its
    /// opening), each planned on the ghost of the reach body (<see cref="ReachBodyRunSkill"/>) by <see cref="PilotLegs.Prove"/>, which tries the bars itself. The first that comes to rest in a room the first does not walk to, and
    /// walks from beside its start too (<see cref="Robust(Block, PilotLeg, Vector3)"/>), is a way; one a pair of rooms. A landing on a ledge above that room's floor (a window's sill) is a way only when the hop off it lands on the floor
    /// (<see cref="MapWay.Ledge"/>).
    /// </summary>
    private IReadOnlyList<MapWay> JumpsFrom(Block block, uint roomId)
    {
        if (_jumps.TryGetValue(roomId, out var known))
        {
            return known;
        }

        var started = Clock?.GetTimestamp();
        var graph = block.Graph;
        var found = new List<MapWay>();
        if (graph.Cells.GetCell(roomId) is { } room && graph.Cells.GetStructure(room).Floors.Count > 0)
        {
            var flight = JumpReach.FlightMetres(ReachBodyRunSkill, ReachBodyJumpSkill, 0f) + FlightSlackMetres;
            var reached = Reach(block, roomId);
            foreach (var (target, takeOffs, aim) in Targets(graph, room, reached))
            {
                JumpTargets++;
                if (Jump(block, room, target, takeOffs, aim, reached, flight) is { } way && !found.Any(w => w.To == way.To))
                {
                    JumpsLanded++;
                    found.Add(way);
                }
            }
        }

        if (started is { } s)
        {
            JumpSearchMilliseconds += (long)Clock!.GetElapsedTime(s).TotalMilliseconds;
        }
        return _jumps[roomId] = found;
    }

    /// <summary>How far from a jump's start the search also tries it, ahead, behind and to either side: the live walk walks her to within <see cref="PilotLegs.ApproachMetres"/> of it first. Not retail: Lifestone's own.</summary>
    public const float BesideStartMetres = PilotLegs.ApproachMetres;

    /// <summary>Whether <paramref name="leg"/> walks from its start and from <see cref="BesideStartMetres"/> ahead of it, behind it and to either side (<paramref name="along"/> its heading).</summary>
    private bool Robust(Block block, PilotLeg leg, Vector3 along) => Robust(leg, new Vector2(along.X, along.Y), l => Prove(block, l));

    /// <summary><see cref="Robust(Block, PilotLeg, Vector3)"/> by <paramref name="prove"/>: whether <paramref name="leg"/> walks from its start and from <see cref="BesideStartMetres"/> ahead of it, behind it and to either side.</summary>
    private static bool Robust(PilotLeg leg, Vector2 along, Func<PilotLeg, LegProof> prove)
    {
        var ahead = new Vector3(along, 0f);
        var aside = new Vector3(-along.Y, along.X, 0f);
        foreach (var offset in (ReadOnlySpan<Vector3>)[Vector3.Zero, ahead, -ahead, aside, -aside])
        {
            if (!prove(leg with { Start = leg.Start + (offset * BesideStartMetres) }).Walked)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A jump of the search on the reach body, on a body of its own (<see cref="MapWayLegs.ProveFresh"/>).</summary>
    private LegProof Prove(Block block, PilotLeg leg)
    {
        JumpsTried++;
        return MapWayLegs.ProveFresh(dats, geometry, animations, block.Collision, new OfflinePlayerWeenie(ReachBodyRunSkill, ReachBodyJumpSkill), leg);
    }

    /// <summary>
    /// The rooms <paramref name="from"/> walks to by the room graph's walks, itself included, never into a cell with no floor (the air of a shaft, which the graph may join by a doorway: 0x02ED011F to 0x02ED011B). A drop, a leap
    /// or a step does not count: the walk past one is a body's to prove (the Lower Reservoir's step 0x02ED011B to 0x02ED0118 is one no body walks), and a target it reaches is searched too.
    /// </summary>
    private static HashSet<uint> Reach(Block block, uint from)
    {
        var graph = block.Graph;
        var reached = new HashSet<uint> { from };
        var queue = new Queue<uint>([from]);
        while (queue.Count > 0)
        {
            var cell = queue.Dequeue();
            foreach (var to in graph.Edges(cell).Select(e => e.ToCell))
            {
                if (graph.Cells.GetCell(to) is { } next && graph.Cells.GetStructure(next).Floors.Count > 0 && reached.Add(to))
                {
                    queue.Enqueue(to);
                }
            }
        }

        return reached;
    }

    /// <summary>
    /// The rooms across a gap from <paramref name="room"/> that it does not reach: through each portal into a cell with no floor, or one the room graph does not walk, that cell (when it has a floor) and the rooms past its portals.
    /// Each with the take-offs of the gap's opening (points across a doorway; none for a flat opening, whose take-off is the floor's edge nearest the aim) and the aim: the far room's floor nearest a point just past the opening into it.
    /// </summary>
    private static IEnumerable<(uint Target, IReadOnlyList<Vector3> TakeOffs, Vector3 Aim)> Targets(RoomGraph graph, EnvCellData room, HashSet<uint> reached)
    {
        var seen = new HashSet<(uint, int)>();
        for (var i = 0; i < room.Portals.Count; i++)
        {
            var portal = room.Portals[i];
            if (portal.LeadsOutside || graph.Cells.GetCell(portal.OtherCellId) is not { } gap)
            {
                continue;
            }

            var gapFloors = graph.Cells.GetStructure(gap).Floors.Count > 0;
            if (gapFloors && graph.ClosedCause(room, portal) is null)
            {
                continue; // a doorway the graph walks
            }

            var takeOffs = TakeOffs(graph, room, portal);
            if (gapFloors && !reached.Contains(gap.Id) && Aim(graph, gap.Id, graph.Planner.DoorwayOf(room, portal)) is { } gapAim && seen.Add((gap.Id, i)))
            {
                yield return (gap.Id, takeOffs, gapAim);
            }

            foreach (var next in gap.Portals)
            {
                if (next.LeadsOutside || next.OtherCellId == room.Id || reached.Contains(next.OtherCellId) || graph.Cells.GetCell(next.OtherCellId) is null || !seen.Add((next.OtherCellId, i)))
                {
                    continue;
                }

                if (Aim(graph, next.OtherCellId, graph.Planner.DoorwayOf(gap, next)) is { } aim)
                {
                    yield return (next.OtherCellId, takeOffs, aim);
                }
            }
        }
    }

    /// <summary>The take-offs across a doorway of <paramref name="room"/>: its centre and a quarter of its width either side, at the sill, <see cref="TakeOffInsideMetres"/> inside; none for a flat opening.</summary>
    private static List<Vector3> TakeOffs(RoomGraph graph, EnvCellData room, CellPortalData portal)
    {
        var points = new List<Vector3>();
        if (graph.Planner.DoorwayOf(room, portal) is not { } door)
        {
            return points;
        }

        var outward = new Vector3(door.Outward.X, door.Outward.Y, 0f);
        var across = new Vector3(-outward.Y, outward.X, 0f);
        var quarter = (graph.Planner.OpeningWidth(room, portal) ?? 0f) / 4f;
        var sill = door.Centre with { Z = door.Sill };
        foreach (var offset in quarter > 0.25f ? [0f, quarter, -quarter] : (ReadOnlySpan<float>)[0f])
        {
            points.Add(sill + (across * offset) - (outward * TakeOffInsideMetres));
        }

        return points;
    }

    /// <summary>The far room's floor point nearest a point <see cref="AimIntoMetres"/> past the opening into it (its floor's centre for a flat opening), or null when the room has no floor.</summary>
    private static Vector3? Aim(RoomGraph graph, uint target, Doorway? into)
    {
        if (graph.Cells.GetCell(target) is not { } cell || graph.Cells.GetStructure(cell).Floors.Count == 0)
        {
            return null;
        }

        var toward = into is { } door ? door.Centre + (new Vector3(door.Outward.X, door.Outward.Y, 0f) * AimIntoMetres) : graph.RoomFrame(target)?.Origin;
        return toward is { } point ? NearestFloor(graph, cell, point) : null;
    }

    /// <summary>The point of <paramref name="cell"/>'s floors nearest <paramref name="point"/> seen from above, at the floor's height there.</summary>
    private static Vector3? NearestFloor(RoomGraph graph, EnvCellData cell, Vector3 point)
    {
        Vector3? best = null;
        var bestMetres = float.MaxValue;
        foreach (var floor in graph.Cells.GetStructure(cell).Floors)
        {
            var corners = floor.Vertices.Select(v => cell.Frame.LocalToParent(v)).ToArray();
            var at = new Vector2(point.X, point.Y);
            Vector3 nearest;
            if (Inside(corners, at))
            {
                nearest = point with { Z = HeightAt(corners, at) };
            }
            else
            {
                nearest = corners[0];
                var metres = float.MaxValue;
                for (var k = 0; k < corners.Length; k++)
                {
                    var a = corners[k];
                    var b = corners[(k + 1) % corners.Length];
                    var ab = new Vector2(b.X - a.X, b.Y - a.Y);
                    var t = ab.LengthSquared() < 1e-8f ? 0f : Math.Clamp(Vector2.Dot(at - new Vector2(a.X, a.Y), ab) / ab.LengthSquared(), 0f, 1f);
                    var on = Vector3.Lerp(a, b, t);
                    var d = Vector2.Distance(at, new Vector2(on.X, on.Y));
                    if (d < metres)
                    {
                        (metres, nearest) = (d, on);
                    }
                }
            }

            var off = Vector2.Distance(new Vector2(nearest.X, nearest.Y), new Vector2(point.X, point.Y)) + (MathF.Abs(nearest.Z - point.Z) * 0.01f);
            if (off < bestMetres)
            {
                (bestMetres, best) = (off, nearest);
            }
        }

        return best;
    }

    private static bool Inside(Vector3[] corners, Vector2 at)
    {
        var inside = false;
        for (int k = 0, j = corners.Length - 1; k < corners.Length; j = k++)
        {
            if ((corners[k].Y > at.Y) != (corners[j].Y > at.Y) && at.X < ((corners[j].X - corners[k].X) * (at.Y - corners[k].Y) / (corners[j].Y - corners[k].Y)) + corners[k].X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>The height at <paramref name="at"/> of the plane through a floor polygon's first three corners (its mean height when they are in a line).</summary>
    private static float HeightAt(Vector3[] corners, Vector2 at)
    {
        var normal = corners.Length >= 3 ? Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]) : Vector3.Zero;
        if (MathF.Abs(normal.Z) < 1e-6f)
        {
            return corners.Average(c => c.Z);
        }

        return corners[0].Z - (((normal.X * (at.X - corners[0].X)) + (normal.Y * (at.Y - corners[0].Y))) / normal.Z);
    }

    /// <summary>
    /// The first jump from <paramref name="room"/> toward <paramref name="aim"/> that comes to rest in a room <paramref name="reached"/> does not hold: from each take-off (the opening's, else the floor's edge nearest the aim),
    /// running jumps from <see cref="RunUpMetres"/> back, then standing long jumps from <see cref="StandBackMetres"/> back. Null when none does, or the aim is below the floor (a drop's), above <see cref="RiseMetres"/> or past the
    /// reach body's flight.
    /// </summary>
    private MapWay? Jump(Block block, EnvCellData room, uint target, IReadOnlyList<Vector3> takeOffs, Vector3 aim, HashSet<uint> reached, float flight)
    {
        var graph = block.Graph;
        var onTheGap = false;
        var points = takeOffs.Count > 0 ? takeOffs : NearestFloor(graph, room, aim) is { } edge ? [edge] : [];
        foreach (var point in points)
        {
            var flat = new Vector2(aim.X - point.X, aim.Y - point.Y);
            if (flat.LengthSquared() < 0.01f || aim.Z < point.Z - CellRoutePlanner.StepUpMetres || aim.Z - point.Z > RiseMetres || flat.Length() > flight)
            {
                continue;
            }

            var d = Vector2.Normalize(flat);
            var back = new Vector3(d.X, d.Y, 0f);
            var takeOff = takeOffs.Count > 0 ? point : point - (back * TakeOffInsideMetres);
            foreach (var (kind, metres) in RunUpMetres.Select(m => (PilotLegKind.RunningJump, m)).Concat(StandBackMetres.Select(m => (PilotLegKind.StandingJump, m))))
            {
                var start = takeOff - (back * metres);
                var name = $"{(kind == PilotLegKind.RunningJump ? MapWayLegs.RunningJumpKind : MapWayLegs.StandingJumpKind)} 0x{room.Id:X8} toward 0x{target:X8}";
                var leg = new PilotLeg(kind, name, room.Id, start, 0, aim) { Brink = kind == PilotLegKind.RunningJump ? takeOff : null };
                var proof = Prove(block, leg);
                if (!proof.Walked || proof.EndCell == room.Id || reached.Contains(proof.EndCell) || graph.Cells.GetCell(proof.EndCell) is null)
                {
                    continue;
                }

                onTheGap |= graph.Cells.GetStructure(graph.Cells.GetCell(proof.EndCell)!).Floors.Count == 0;
                var end = proof.End;
                Vector3? ledge = null;
                if (graph.RoomFloorUnder(proof.EndCell, end + new Vector3(0f, 0f, 0.05f)) is not { } floor || end.Z - floor > CellRoutePlanner.StepUpMetres)
                {
                    // On a ledge above the room's floor: a way only when the hop off it lands on that floor.
                    if (graph.RoomFrame(proof.EndCell) is not { } middle)
                    {
                        continue;
                    }

                    var hop = Prove(block, new PilotLeg(PilotLegKind.Drop, "hop off the ledge", proof.EndCell, end, proof.EndCell, middle.Origin));
                    if (!hop.Walked)
                    {
                        continue;
                    }

                    ledge = end;
                    end = hop.End;
                }

                var kindName = kind == PilotLegKind.RunningJump ? MapWayLegs.RunningJumpKind : MapWayLegs.StandingJumpKind;
                // The climb holds a running jump's take-off and the aim, which sets the jump's heading (it comes to rest off that line, past the opening).
                var way = new MapWay(kindName, room.Id, proof.EndCell, start, end, kind == PilotLegKind.RunningJump ? [takeOff, aim] : [aim], Vector3.Distance(start, end), null, Ledge: ledge);
                if (MapWayLegs.LegOf(way) is not { } asWay || !Robust(block, asWay, back))
                {
                    continue; // the way as the route and the live walk play it (the jump and its hop as one plan, to the far room) must walk too, and from beside its start
                }

                return way;
            }
        }

        return SillJumps && onTheGap ? SillJump(block, room, target, takeOffs, aim, reached) : null;
    }

    /// <summary>
    /// The running jump over a floorless cell from <paramref name="room"/>'s doorway to <paramref name="target"/>, when each may be a sill thinner than a run-up or a landing: the run-up starts <see cref="SillRunUpMetres"/> back from
    /// the take-off, in the room or one it walks to, and the body must rest in the target or a room it walks to. The way joins those two rooms. The Carved Cave's planks over the shaft 0x018F0234, between the sills 0x018F022A and
    /// 0x018F0238, are crossed so from 0x018F0227 into 0x018F0235.
    /// </summary>
    private MapWay? SillJump(Block block, EnvCellData room, uint target, IReadOnlyList<Vector3> takeOffs, Vector3 aim, HashSet<uint> reached)
    {
        var graph = block.Graph;
        IEnumerable<uint> Beside(uint cell) => graph.Edges(cell).Select(e => e.ToCell).Where(to => graph.Cells.GetCell(to) is { } next && graph.Cells.GetStructure(next).Floors.Count > 0);
        uint[] behind = [room.Id, .. Beside(room.Id)];
        uint[] past = [target, .. Beside(target).Where(to => !reached.Contains(to))];
        foreach (var takeOff in takeOffs)
        {
            var toward = new Vector2(aim.X - takeOff.X, aim.Y - takeOff.Y);
            if (toward.LengthSquared() < 0.01f)
            {
                continue;
            }

            var back = new Vector3(Vector2.Normalize(toward), 0f);
            foreach (var start in SillRunUpMetres.Select(m => takeOff - (back * m)))
            {
                foreach (var from in behind.Where(r => graph.RoomFloorUnder(r, start + new Vector3(0f, 0f, 0.05f)) is not null).Take(1))
                {
                    foreach (var to in past)
                    {
                        var leg = new PilotLeg(PilotLegKind.RunningJump, $"{MapWayLegs.SillJumpKind} 0x{from:X8} toward 0x{to:X8}", from, start, to, aim) { Brink = takeOff, LateCharge = true };
                        var proof = Prove(block, leg);
                        var way = new MapWay(MapWayLegs.SillJumpKind, from, to, start, proof.End, [takeOff, aim], Vector3.Distance(start, proof.End), null);
                        if (proof.Walked && MapWayLegs.LegOf(way) is { } asWay && Robust(block, asWay, back))
                        {
                            return way;
                        }
                    }
                }
            }
        }

        return null;
    }
}

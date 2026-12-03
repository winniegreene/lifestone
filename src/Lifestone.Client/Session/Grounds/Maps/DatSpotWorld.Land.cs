using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>The maps' ways in from the land: jumps and drops from the land through a building's openings (docs/dungeon-maps.md, "Ways in from the land").</summary>
public sealed partial class DatSpotWorld
{
    /// <summary>The headings tried off an opening's inward direction, in degrees: straight in, then to either side (a way past something that stands before it). Not retail: Lifestone's own.</summary>
    public static readonly float[] LandHeadingDegrees = [0f, 20f, -20f, 40f, -40f];

    /// <summary>How far back from the opening a jump from the land takes off, along its heading, in metres. Not retail: Lifestone's own.</summary>
    public static readonly float[] LandTakeOffMetres = [1.5f, 3f];

    /// <summary>How far back from its take-off a running jump from the land starts its run, in metres. Not retail: Lifestone's own.</summary>
    public const float LandRunUpMetres = 5f;

    /// <summary>How far back from its take-off a standing long jump from the land starts (she runs while the bar fills), in metres. Not retail: Lifestone's own.</summary>
    public static readonly float[] LandStandBackMetres = [1f, 4f];

    /// <summary>How far inside an opening a jump from the land aims, in metres: the floor just past the sill, then farther in (a ramp down from a door). Not retail: Lifestone's own.</summary>
    public static readonly float[] LandAimIntoMetres = [AimIntoMetres, 2f];

    /// <summary>How far outside an opening a drop from the land starts, in metres: the body walks in from there and the edge slide holds it at the sill. Not retail: Lifestone's own.</summary>
    public const float LandDropOutsideMetres = 0.7f;

    /// <summary>
    /// The ways in from the land to <paramref name="rooms"/> (one building's, <see cref="BuildingCells.BuildingOf"/>) that are no walk (docs/dungeon-maps.md, "Ways in from the land"): through each portal of its rooms that opens
    /// onto the land, a drop from just outside it, and from <see cref="LandTakeOffMetres"/> back along each of <see cref="LandHeadingDegrees"/> a running jump and standing long jumps toward the floor just inside it, each proved
    /// by <paramref name="prove"/> (her own body, with whatever stands in its world). The first that comes to rest on a floor of the rooms and walks from beside its start too (the jumps up and across' own rule, <see cref="Robust(PilotLeg, Vector2, Func{PilotLeg, LegProof})"/>) is a way; one a kind, heading and opening. Each way
    /// starts in the outdoor cell its start lies in.
    /// </summary>
    /// <param name="landblock">The landblock's high word.</param>
    /// <param name="rooms">The building's rooms.</param>
    /// <param name="prove">Proves a leg on a body of its own in a world of its own (<see cref="MapWayLegs.ProveFresh"/>).</param>
    public IReadOnlyList<MapWay> WaysInFromTheLand(ushort landblock, IReadOnlySet<uint> rooms, Func<PilotLeg, LegProof> prove)
    {
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(prove);
        var graph = Of(landblock).Graph;
        var ways = new List<MapWay>();
        foreach (var cellId in rooms.Order())
        {
            if (graph.Cells.GetCell(cellId) is not { } cell)
            {
                continue;
            }

            foreach (var portal in cell.Portals)
            {
                if (!portal.LeadsOutside || graph.Planner.DoorwayOf(cell, portal) is not { } door)
                {
                    continue;
                }

                var inward = Vector2.Normalize(new Vector2(-door.Outward.X, -door.Outward.Y));
                if (Drop(graph, landblock, cell, portal, door, inward, rooms, prove) is { } drop)
                {
                    ways.Add(drop);
                }

                foreach (var degrees in LandHeadingDegrees)
                {
                    if (JumpIn(graph, landblock, cell, door, Turn(inward, degrees), rooms, prove) is { } jump)
                    {
                        ways.Add(jump);
                    }
                }
            }
        }

        return ways;
    }

    private static Vector2 Turn(Vector2 d, float degrees)
    {
        var (sin, cos) = MathF.SinCos(degrees * MathF.PI / 180f);
        return new Vector2((d.X * cos) - (d.Y * sin), (d.X * sin) + (d.Y * cos));
    }

    /// <summary>The floor of <paramref name="rooms"/> nearest <paramref name="point"/>: the opening's own cell's, else (a cell with no floor, the air over a ramp) the floors of the rooms past its portals. With its cell, or null.</summary>
    private static (uint Cell, Vector3 At)? FloorInside(RoomGraph graph, EnvCellData cell, Vector3 point, IReadOnlySet<uint> rooms)
    {
        if (graph.Cells.GetStructure(cell).Floors.Count > 0)
        {
            return NearestFloor(graph, cell, point) is { } own ? (cell.Id, own) : null;
        }

        (uint Cell, Vector3 At)? best = null;
        foreach (var next in cell.Portals)
        {
            if (next.LeadsOutside || !rooms.Contains(next.OtherCellId) || graph.Cells.GetCell(next.OtherCellId) is not { } past || NearestFloor(graph, past, point) is not { } at)
            {
                continue;
            }

            if (best is not { } b || Vector2.Distance(new Vector2(at.X, at.Y), new Vector2(point.X, point.Y)) < Vector2.Distance(new Vector2(b.At.X, b.At.Y), new Vector2(point.X, point.Y)))
            {
                best = (past.Id, at);
            }
        }

        return best;
    }

    /// <summary>A point on the land at its height, in the outdoor cell that holds it, or null when that cell is another landblock's.</summary>
    private (uint Cell, Vector3 At)? OnTheLand(ushort landblock, Vector2 at)
    {
        var cell = ((uint)landblock << 16) | 1u;
        var local = new Vector3(at.X, at.Y, 0f);
        if (!LandDefs.AdjustToOutside(ref cell, ref local) || cell >> 16 != landblock)
        {
            return null;
        }

        return (cell, local with { Z = HeadlessBody.TerrainZ(dats, cell, local.X, local.Y) + 0.005f });
    }

    /// <summary>A drop from the land in through an opening: from <see cref="LandDropOutsideMetres"/> outside its sill, forward until the edge slide holds her, then a hop; a way when she comes to rest on a floor of the rooms below the start.</summary>
    private MapWay? Drop(RoomGraph graph, ushort landblock, EnvCellData cell, CellPortalData portal, Doorway door, Vector2 inward, IReadOnlySet<uint> rooms, Func<PilotLeg, LegProof> prove)
    {
        var sill = new Vector2(door.Centre.X, door.Centre.Y);
        if (OnTheLand(landblock, sill - (inward * LandDropOutsideMetres)) is not { } start
            || FloorInside(graph, cell, door.Centre + (new Vector3(inward, 0f) * AimIntoMetres), rooms) is not { } aim
            || aim.At.Z >= start.At.Z - CellRoutePlanner.StepUpMetres)
        {
            return null; // no floor inside lower than the land by more than a step: a walk in, or a jump's
        }

        var name = $"drop 0x{start.Cell:X8} in through 0x{cell.Id:X8}";
        var proof = prove(new PilotLeg(PilotLegKind.Drop, name, start.Cell, start.At, 0, aim.At));
        if (!proof.Walked || !rooms.Contains(proof.EndCell) || !OnRoomFloor(graph, proof))
        {
            return null;
        }

        var way = new MapWay("drop", start.Cell, proof.EndCell, start.At, proof.End, [], Vector3.Distance(start.At, proof.End), graph.Planner.OpeningWidth(cell, portal), DropMetres: start.At.Z - proof.End.Z);
        return MapWayLegs.LegOf(way) is { } leg && Robust(leg, inward, prove) ? way : null;
    }

    /// <summary>
    /// A jump from the land in through an opening along <paramref name="heading"/>: for each aim just inside it and each take-off back along the heading, a running jump from <see cref="LandRunUpMetres"/> behind its take-off, then
    /// standing long jumps; the first that comes to rest on a floor of the rooms, within the step-up of its aim's height, and walks from beside its start too.
    /// </summary>
    private MapWay? JumpIn(RoomGraph graph, ushort landblock, EnvCellData cell, Doorway door, Vector2 heading, IReadOnlySet<uint> rooms, Func<PilotLeg, LegProof> prove)
    {
        foreach (var into in LandAimIntoMetres)
        {
            if (FloorInside(graph, cell, door.Centre - (new Vector3(door.Outward.X, door.Outward.Y, 0f) * into), rooms) is not { } aim)
            {
                continue;
            }

            var target = new Vector2(aim.At.X, aim.At.Y);
            foreach (var back in LandTakeOffMetres)
            {
                var opening = new Vector2(door.Centre.X, door.Centre.Y);
                if (OnTheLand(landblock, opening - (heading * back)) is not { } takeOff)
                {
                    continue;
                }

                foreach (var (kind, metres) in (ReadOnlySpan<(PilotLegKind, float)>)[(PilotLegKind.RunningJump, LandRunUpMetres), .. LandStandBackMetres.Select(m => (PilotLegKind.StandingJump, m))])
                {
                    if (OnTheLand(landblock, new Vector2(takeOff.At.X, takeOff.At.Y) - (heading * metres)) is not { } start || start.Cell != takeOff.Cell)
                    {
                        continue;
                    }

                    var kindName = kind == PilotLegKind.RunningJump ? MapWayLegs.RunningJumpKind : MapWayLegs.StandingJumpKind;
                    var leg = new PilotLeg(kind, $"{kindName} 0x{start.Cell:X8} in through 0x{cell.Id:X8}", start.Cell, start.At, 0, aim.At)
                    {
                        Brink = kind == PilotLegKind.RunningJump ? takeOff.At : null,
                        Heading = Vector2.Normalize(target - new Vector2(start.At.X, start.At.Y)),
                    };
                    var proof = prove(leg);
                    if (!proof.Walked || !rooms.Contains(proof.EndCell) || !OnRoomFloor(graph, proof))
                    {
                        continue;
                    }

                    // As the maps' jumps up and across: the climb holds a running jump's take-off and the aim, which sets the jump's heading.
                    var way = new MapWay(kindName, start.Cell, proof.EndCell, start.At, proof.End, kind == PilotLegKind.RunningJump ? [takeOff.At, aim.At] : [aim.At], Vector3.Distance(start.At, proof.End), null);
                    if (MapWayLegs.LegOf(way) is { } asWay && Robust(asWay, heading, prove))
                    {
                        return way;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Whether a proof came to rest on its room's own floor, within the step-up (not on a ledge or a counter above it).</summary>
    private static bool OnRoomFloor(RoomGraph graph, LegProof proof) =>
        graph.RoomFloorUnder(proof.EndCell, proof.End + new Vector3(0f, 0f, 0.05f)) is { } floor && proof.End.Z - floor <= CellRoutePlanner.StepUpMetres;
}

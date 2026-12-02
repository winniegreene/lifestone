using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The lever step on the real dats, on the offline walk rig with the door-lever table's doors standing shut (Exhaustive tier, skips without the dats): a dungeon door whose lever stands on her side is
/// opened and walked through, the same door from its far side stops the walk by name, and so does Fort Tethana's gate from the Town Network's drop, whose lever stands inside the walls.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class LeverDoorWalkDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint FortGate = 0x72581042;
    private const uint FortLever = 0x72581044;

    /// <summary>Where the Town Network's Fort Tethana Portal puts her (travel-routes.json, edge network-to-fort-tethana: dest_cell 0x2681001D).</summary>
    private static readonly CellFrame FortDrop = new(0x2681001Du, new AcFrame(new Vector3(77.7f, 108.1f, 240.005f), Quaternion.Identity));

    /// <summary>The Colossus Foundry Portal's entry front, in the fort's keep (the generated ground's entry; docs/session.md section 217.4).</summary>
    private static readonly NavGoal FoundryFront = NavGoal.ToPoint(new NavPoint(0x25810000u, new Vector3(68.08f, 83.03f, 214.81f)), 0x2581016Au);

    private DatSet Dats => fixture.Dats;

    private OfflineWalkRig NewRig()
    {
        var geometry = new PhysicsGeometryLibrary(Dats);
        return new OfflineWalkRig(Dats, geometry, new DatAnimationSource(Dats), new LandblockCollisionBuilder(Dats, geometry).Build, NullLogSink.Instance);
    }

    private OfflineWalkResult Say(OfflineWalkResult walk)
    {
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{walk.Name}: {walk.State} in {walk.SimSeconds:F1} s, walked {walk.WalkedMetres:F1} m, {walk.LeftMetres:F1} m left, rungs {walk.Rungs}, lever doors placed {walk.LeverDoorsPlaced}, lever trips {walk.LeverTrips}, levers used {string.Join(",", walk.LeversUsed.Select(g => "0x" + g.ToString("X8", CultureInfo.InvariantCulture)))}, opened {walk.LeverDoorsOpened}, body in 0x{walk.EndCellId:X8} {walk.End.Origin}{(walk.Reason is { } r ? " -- " + r : string.Empty)}"));
        return walk;
    }

    /// <summary>
    /// The Foundry way in's last leg, from the Town Network's drop to the entry front. With the table's doors shut the walk ends at its first plan, by name: the gate cannot be Used, and the only way to its
    /// lever crosses the gate. No Use is sent. Without the doors the same leg arrives, through where the gate stands: what the proof saw before it placed them.
    /// </summary>
    [RequiresDatsFact]
    public void The_foundry_leg_from_the_fort_drop_stops_by_name_at_the_shut_gate_whose_lever_is_inside()
    {
        OfflineWalkResult Leg(string name, DoorLevers? table) => Say(NewRig().Walk(new OfflineWalkRequest(name, FortDrop, FoundryFront, 300)
        {
            RunSkill = 200,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(FortDrop.CellId, JourneyLegPlanner.GoalCellOf(FoundryFront), map),
            JourneyKeepOff = true,
            LeverDoors = table,
        }));

        var shut = Leg("fort-drop-to-foundry-front-gate-shut", DoorLevers.Default);
        Assert.Equal(NavRunState.Blocked, shut.State);
        Assert.Equal(1, shut.LeverDoorsPlaced); // the fort's landblocks hold the one lever door (door-levers.json)
        Assert.Contains(NavRunner.LeverUnreachableFailure, shut.Reason, StringComparison.Ordinal);
        Assert.Contains($"the walk to lever 0x{FortLever:X8}, which opens the shut door 0x{FortGate:X8}, ended Blocked: the way to the lever crosses the shut door 0x{FortGate:X8} it opens", shut.Reason, StringComparison.Ordinal);
        Assert.Equal(1, shut.LeverTrips);
        Assert.Empty(shut.LeversUsed);
        Assert.Equal(0.0, shut.WalkedMetres, 1);

        var open = Leg("fort-drop-to-foundry-front-no-doors", null);
        Assert.Equal(NavRunState.Arrived, open.State);
        Assert.Equal(0, open.LeverTrips);
    }

    /// <summary>
    /// The gate from inside the walls, towards the passage's outer end: the way to the lever does not cross the gate, and it ends on the ground under the gatehouse, within the lever's 2.5 m across but
    /// beyond it body to body, because the lever stands 4 m up and the tile marks the gatehouse stair blocked (<c>TODO(door-lever-stair)</c>). No Use is sent and the walk stops by name.
    /// </summary>
    [RequiresDatsFact]
    public void From_inside_the_fort_the_walk_comes_under_the_lever_and_stops_by_name_beyond_its_use_radius()
    {
        var inside = new CellFrame(DoorLevers.CellOf(0x25810000u, new Vector3(160.5f, 84f, 0f)), new AcFrame(new Vector3(160.5f, 84f, 220.005f), Quaternion.Identity));
        var outside = new Vector3(182.5f, 84f, 220.005f);
        var goal = NavGoal.ToPoint(new NavPoint(0x25810000u, outside), DoorLevers.CellOf(0x25810000u, outside));
        var walk = Say(NewRig().Walk(new OfflineWalkRequest("fort-inside-to-the-passage-gate-shut", inside, goal, 120)
        {
            RunSkill = 200,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(inside.CellId, JourneyLegPlanner.GoalCellOf(goal), map),
            LeverDoors = DoorLevers.Default,
        }));

        Assert.Equal(NavRunState.Blocked, walk.State);
        Assert.Contains($"{NavRunner.LeverUnreachableFailure}: where the way to lever 0x{FortLever:X8} ends she stands", walk.Reason, StringComparison.Ordinal);
        Assert.Contains("beyond its use radius 2.50 m", walk.Reason, StringComparison.Ordinal);
        Assert.Equal(1, walk.LeverTrips);
        Assert.Empty(walk.LeversUsed);
        Assert.InRange(walk.End.Origin.Z, 219.9f, 220.1f); // on the ground, not on the gatehouse 4 m up
    }

    /// <summary>
    /// Why the gate's lever is out of a walk's reach from outside, on the tiles of the fort's landblock and the two rings round it: with the gate's gap open, a flood from outside the gate reaches the
    /// ground inside it, the foot of the stair to the gatehouse, the fort's Portal to Town Network and the keep's door; with the gap shut it reaches none of them. The lever stands on the gatehouse,
    /// 4 m over the gate's ground (landblock_instance: the lever's origin z 224.005, the gate's 220.005).
    /// </summary>
    [RequiresDatsFact]
    public void With_the_gate_shut_no_way_on_the_tiles_leads_into_fort_tethana()
    {
        const int Rings = 2, Blocks = (2 * Rings) + 1, Side = Blocks * NavTile.Size;
        var walkable = new bool[Side, Side];
        var z = new float[Side, Side];
        var builder = new LandblockCollisionBuilder(Dats);
        for (var bx = 0; bx < Blocks; bx++)
        {
            for (var by = 0; by < Blocks; by++)
            {
                var tile = NavTileBuilder.Build(builder.Build(new LandblockCoord((byte)(0x25 - Rings + bx), (byte)(0x81 - Rings + by))));
                for (var x = 0; x < NavTile.Size; x++)
                {
                    for (var y = 0; y < NavTile.Size; y++)
                    {
                        walkable[(bx * NavTile.Size) + x, (by * NavTile.Size) + y] = tile.IsWalkable(x, y);
                        z[(bx * NavTile.Size) + x, (by * NavTile.Size) + y] = tile.Z[NavTile.Index(x, y)];
                    }
                }
            }
        }

        // Node (x, y) of the fort's own landblock 0x2581, one metre a node.
        static (int X, int Y) Node(int x, int y) => ((Rings * NavTile.Size) + x, (Rings * NavTile.Size) + y);
        bool[,] Flood()
        {
            var seen = new bool[Side, Side];
            var queue = new Queue<(int X, int Y)>();
            var start = Node(180, 84); // in the gate's passage, outside the door (the door stands at x 173.7)
            seen[start.X, start.Y] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var (x, y) = queue.Dequeue();
                for (var dx = -1; dx <= 1; dx++)
                {
                    for (var dy = -1; dy <= 1; dy++)
                    {
                        var (nx, ny) = (x + dx, y + dy);
                        if (nx >= 0 && ny >= 0 && nx < Side && ny < Side && !seen[nx, ny] && walkable[nx, ny] && MathF.Abs(z[nx, ny] - z[x, y]) <= 1.5f)
                        {
                            seen[nx, ny] = true;
                            queue.Enqueue((nx, ny));
                        }
                    }
                }
            }

            return seen;
        }

        var inside = new (string Name, (int X, int Y) At)[] { ("the ground inside the gate", Node(160, 84)), ("the foot of the gatehouse stair", Node(173, 76)), ("the Portal to Town Network", Node(139, 74)), ("the keep's door", Node(71, 86)) };
        var open = Flood();
        Assert.All(inside, p => Assert.True(open[p.At.X, p.At.Y], $"gate open: {p.Name} is reached"));

        // The door fills the passage's two nodes across (y 83 and 84); a row to either side is shut with them so no diagonal step slips past.
        for (var y = 82; y <= 85; y++)
        {
            foreach (var x in new[] { 173, 174 })
            {
                var (nx, ny) = Node(x, y);
                walkable[nx, ny] = false;
            }
        }

        var shut = Flood();
        Assert.All(inside, p => Assert.False(shut[p.At.X, p.At.Y], $"gate shut: {p.Name} is not reached"));
    }

    /// <summary>
    /// A dungeon's lever door, both ways: door 0x70015008 (weenie 2179) between the rooms 0x00150111 and 0x0015010B, opened by lever 0x70015002 (weenie 286, use radius 2.5; door-levers.json). From
    /// 0x00150111 the lever stands on her side: she walks to it, Uses it, the door opens and she arrives beyond it. From 0x0015010B the way to the lever crosses the door, and the walk stops by name.
    /// </summary>
    [RequiresDatsFact]
    public void A_dungeon_door_is_opened_by_its_lever_from_the_levers_side_and_stops_the_walk_from_the_other()
    {
        const uint Door = 0x70015008, Lever = 0x70015002;
        var leverSide = new CellFrame(0x00150111u, new AcFrame(new Vector3(16.8f, -30f, -23.995f), Quaternion.Identity));
        var farSide = new CellFrame(0x0015010Bu, new AcFrame(new Vector3(13.2f, -30f, -23.995f), Quaternion.Identity));
        var rooms = new RoomGraph(LandblockCellSet.Load(new CellStructureLibrary(Dats), new LandblockCoord(0x00, 0x15)), RoomGraph.BuildingDoorwayLean);
        OfflineWalkResult Leg(string name, CellFrame from, CellFrame to) => Say(NewRig().Walk(new OfflineWalkRequest(name, from, NavGoal.ToPoint(new NavPoint(to.CellId & 0xFFFF0000u, to.Origin), to.CellId), 120)
        {
            PathSource = _ => new RoomPathSource(rooms),
            LeverDoors = DoorLevers.Default,
        }));

        var through = Leg("dungeon-0015-from-the-lever-side", leverSide, farSide);
        Assert.Equal(NavRunState.Arrived, through.State);
        Assert.Equal(farSide.CellId, through.EndCellId);
        Assert.Equal(1, through.LeverTrips);
        Assert.Equal([Lever], through.LeversUsed);
        Assert.Equal(1, through.LeverDoorsOpened);
        Assert.Equal(0, through.Rungs);

        var stopped = Leg("dungeon-0015-from-the-far-side", farSide, leverSide);
        Assert.Equal(NavRunState.Blocked, stopped.State);
        Assert.Contains($"{NavRunner.LeverUnreachableFailure}: the walk to lever 0x{Lever:X8}, which opens the shut door 0x{Door:X8}, ended Blocked: the way to the lever crosses the shut door 0x{Door:X8} it opens", stopped.Reason, StringComparison.Ordinal);
        Assert.Empty(stopped.LeversUsed);
    }
}

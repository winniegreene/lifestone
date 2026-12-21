using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// Way-in walks to portals and fronts in a building's rooms that ended <c>no-doorway-lane-reaches-the-goal</c> at their first plan (docs/wayfinding.md, "Stairs a probe misses"; docs/session.md, "The front point"). The Defiled Temple's
/// wings (0xA8E0) and the Lost Garden's Dungeon of Tatters room (0xB131) lie down a ramp, the static 0x020003C4, that the stair search did not walk; the Aerlinthe Reservoir and High Valley portals (0xB5EA, 0xB132) had their
/// front on the far side of the portal from their room's way in, so the walk turns the front towards the entrance.
/// </summary>
public sealed class RoomFrontsDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private RoomGraph Rooms(uint cell) => new(LandblockCellSet.Load(new CellStructureLibrary(fixture.Dats), LandblockCoord.FromId(cell)), RoomGraph.BuildingDoorwayLean);

    private static Vector3 InsideOf(RoomExit exit) => exit.Sill - new Vector3(exit.Outward.X * RoomGraph.InsideStartMetres, exit.Outward.Y * RoomGraph.InsideStartMetres, 0f);

    /// <summary>
    /// The rooms join the door to the room down the ramp: the Defiled Temple Middle Wing's room 0xA8E00103 from the door cell 0xA8E00106 (a landing over the stairwell whose only floors are two strips 0.5 m wide, once
    /// called a ledge), and the Dungeon of Tatters' room 0xB131011D from the door 0xB1310109, down two ramps of 0x020003C4 (by 0x0108 and by the slab 0x011C, where the probe without its retries found no ground).
    /// The goals are the way-in walks' own: the temple wing's entry front and the Tatters portal's turned front.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(0xA8E00106u, 0xA8E00103u, 58.8706f, 108.525f, 23.21f, new uint[] { 0xA8E00106, 0xA8E00105, 0xA8E00103 })]
    [InlineData(0xB1310109u, 0xB131011Du, 103.2f, 150.8f, 29.61f, new uint[] { 0xB1310117, 0xB1310116, 0xB1310112, 0xB1310108, 0xB1310102, 0xB1310110, 0xB131011C, 0xB131011D })]
    public void The_rooms_join_a_door_to_the_room_down_its_ramp(uint door, uint goalCell, float x, float y, float z, uint[] through)
    {
        var rooms = Rooms(goalCell);
        var exit = Assert.Single(rooms.ExitsToOutside, e => e.CellId == door);
        Assert.False(rooms.Planner.IsLedge(rooms.Cells.GetCell(door)!), "the door cell");
        var plan = rooms.Plan(door, InsideOf(exit), goalCell, new Vector3(x, y, z));
        Assert.NotNull(plan);
        output.WriteLine(string.Join(" ", plan!.Cells.Select(c => $"0x{c:X8}")));
        Assert.Equal(goalCell, plan.Cells[^1]);
        Assert.Subset(plan.Cells.ToHashSet(), through.ToHashSet());
    }

    /// <summary>The physics walks it: a body on the offline rig, by the journeys' planner, from the land 12 m out of the door down to the goal, with no rung and no refusal.</summary>
    [RequiresDatsTheory]
    [Trait("Tier", "Exhaustive")]
    [InlineData(0xA8E00106u, 0xA8E00103u, 58.8706f, 108.525f, 23.21f)]
    [InlineData(0xB1310109u, 0xB131011Du, 101.13f, 151.81f, 29.61f)]
    public void A_body_walks_from_the_land_down_the_ramp_to_the_goal(uint door, uint goalCell, float x, float y, float z)
    {
        var exit = Assert.Single(Rooms(goalCell).ExitsToOutside, e => e.CellId == door);
        var land = exit.Sill + new Vector3(exit.Outward.X * 12f, exit.Outward.Y * 12f, 0f);
        var outdoor = Lifestone.Client.Session.Grounds.GroundDraft.OutdoorCell(goalCell & 0xFFFF0000u, land);
        var start = new CellFrame(outdoor, new AcFrame(land with { Z = Lifestone.Client.Session.Scenarios.HeadlessBody.TerrainZ(fixture.Dats, outdoor, land.X, land.Y) }, Quaternion.Identity));
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var rig = new OfflineWalkRig(fixture.Dats, geometry, new DatAnimationSource(fixture.Dats), new LandblockCollisionBuilder(fixture.Dats, geometry).Build, NullLogSink.Instance);
        var walk = rig.Walk(new OfflineWalkRequest("down-the-ramp", start, NavGoal.ToPoint(new NavPoint(goalCell & 0xFFFF0000u, new Vector3(x, y, z)), goalCell), 120)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(fixture.Dats).SourceFor(start.CellId, goalCell, map),
            JourneyKeepOff = true,
        });
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{walk.State} {walk.Reason} {walk.SimSeconds:0.0} s, walked {walk.WalkedMetres:0.0} m, rungs {walk.Rungs}, refusals {walk.ConfirmFailures}, body in 0x{walk.EndCellId:X8}"));
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal(goalCell, walk.EndCellId);
        Assert.Equal(0, walk.Rungs);
        Assert.Equal(0, walk.ConfirmFailures);
    }

    /// <summary>
    /// A hop's front in its portal's room that the room's doorway sees only past the portal is put on the doorway's side, 3 m from the portal still: the Aerlinthe Reservoir Portal 0x7B5EA00A (the world SQL's row:
    /// (131.879, 67.007, 34.8) in 0xB5EA0102, facing north) across its room from the doorway at y 60, and the High Valley portal 0x7B132002 ((88.1006, 18.8529, 52.097) in 0xB132010A) with its doorway to the west. With the
    /// walk's keep-off of its own portal (<see cref="TravelLeg.FrontKeepMetres"/>) the room graph plans from the building's door to the turned front in both rooms. Only the Reservoir has a clear detour to the facing front. A front the doorways see clear
    /// stays: the temple wing's entry front.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(0xB5EA0102u, 131.879f, 67.007f, 34.8f, 131.879f, 70.007f, 0xB5EA0104u, 131.88f, 64.01f)]
    [InlineData(0xB132010Au, 88.1006f, 18.8529f, 52.097f, 88.1006f, 21.8529f, 0xB1320109u, 85.10f, 18.85f)]
    public void A_front_behind_its_portal_from_the_rooms_doorway_is_turned_to_the_doorways_side(uint cell, float px, float py, float pz, float fx, float fy, uint door, float tx, float ty)
    {
        var rooms = Rooms(cell);
        var portal = new Vector3(px, py, pz);
        var facing = new Vector3(fx, fy, pz);
        var room = TravelLeg.FrontRoomIn(rooms.Cells, cell, facing, portal);
        Assert.NotNull(room);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"0x{room!.Value.Cell:X8} ({room.Value.At.X:0.00}, {room.Value.At.Y:0.00}) moved {room.Value.Moved:0.00} m"));
        Assert.Equal(cell, room.Value.Cell);
        Assert.Equal(tx, room.Value.At.X, 0.1f);
        Assert.Equal(ty, room.Value.At.Y, 0.1f);
        Assert.Equal(3f, Vector2.Distance(new Vector2(px, py), new Vector2(room.Value.At.X, room.Value.At.Y)), 0.01f);

        var origin = new Vector2((cell >> 24) * 192f, ((cell >> 16) & 0xFF) * 192f);
        Vector2 Global(Vector3 point) => origin + new Vector2(point.X, point.Y);
        var keep = new PortalKeepOff([new KeptPortal("own", Global(portal), pz, Outdoor: false, Own: true)], PortalKeepOff.ClearanceMetres, TravelLeg.FrontKeepMetres);
        rooms.KeepOff = keep;
        var start = InsideOf(Assert.Single(rooms.ExitsToOutside, e => e.CellId == door));
        void AssertClearPath(Vector3 goal)
        {
            var plan = rooms.Plan(door, start, cell, goal);
            Assert.NotNull(plan);
            Assert.Equal(cell, plan.Cells[^1]);
            var previous = start;
            foreach (var next in plan.Waypoints.Select(w => w.Origin).Append(goal))
            {
                Assert.Null(keep.FirstMeeting(Global(previous), previous.Z, Global(next), next.Z));
                previous = next;
            }
        }

        AssertClearPath(room.Value.At);
        if (cell == 0xB5EA0102u)
        {
            Assert.NotNull(keep.FirstMeeting(Global(room.Value.At), room.Value.At.Z, Global(facing), facing.Z));
            AssertClearPath(facing);
        }
        else
        {
            Assert.Null(rooms.Plan(door, start, cell, facing));
        }
    }

    /// <summary>The temple wing's entry front (the profile's, 3 m along the portal 0x7A8E0027's facing in 0xA8E00103) lies on the side its doorways come in from, so it stays.</summary>
    [RequiresDatsFact]
    public void A_front_its_rooms_doorways_see_clear_of_the_portal_stays()
    {
        var front = new Vector3(58.8706f, 108.525f, 23.21f);
        var room = TravelLeg.FrontRoomIn(Rooms(0xA8E00103).Planner.Cells, 0xA8E00103, front, new Vector3(61.8602f, 108.275f, 23.205f));
        Assert.Equal((0xA8E00103u, front, 0f), room);
    }
}

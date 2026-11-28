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
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The dungeon-entrance caves on the land, five cells each: a mouth, its floor, a hole through a thin slab, a ramp and the portal room. The Cave of Alabree's (environment 0x0D0003F2, docs/wayfinding.md,
/// "A hole over a ramp floor") was walked; the same cave turned another way, and the caves of environment 0x0D0003DF, were no stair, so every way in that ended at their portals was refused
/// <c>no-doorway-lane-reaches-the-goal</c> at its first plan, from however far (the generated ground a-cave-018b: from 0xAD9B003E, 1,470.6 m out). Two causes, both in
/// <see cref="Lifestone.Client.Movement.Routes.CellRoutePlanner.StairOf"/>: a ground probe started with its sphere on the hole's lip found nothing, and in 0x0D0003DF the physics' ramp lies over the cell's floor polygon,
/// so no sample rested on it.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class EntranceCaveStairDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private DatSet Dats => fixture.Dats;

    /// <summary>The caves: the portal room, a point on its floor (the entry portal's origin from the world SQL, as the way-in walk's goal), and the mouth that opens onto the land.</summary>
    public static TheoryData<uint, float, float, float, uint> Caves => new()
    {
        { 0xA7B30100, 117.574f, 134.945f, 24.805f, 0xA7B30104 }, // 0x0D0003F2 facing west: the Cave of Alabree, walked before
        { 0xB59D0100, 68.07f, 132.13f, 50.81f, 0xB59D0104 }, // 0x0D0003F2 facing east: A Cave (a-cave-018b)
        { 0x9E5A0100, 36.00f, 139.28f, 36.81f, 0x9E5A0104 }, // 0x0D0003F2 facing north: Thasali (thasali-01c4)
        { 0xC5800102, 51.60f, 108.00f, 30.81f, 0xC5800104 }, // 0x0D0003DF facing west: Forgotten Temple Portal (forgotten-temple-portal-0151)
        { 0xA0790102, 131.91f, 147.60f, 18.81f, 0xA0790104 }, // 0x0D0003DF facing south: Desert Mine (desert-mine-0182)
    };

    [RequiresDatsTheory]
    [MemberData(nameof(Caves))]
    public void The_rooms_join_the_caves_mouth_to_its_portal_room(uint portalRoom, float x, float y, float z, uint mouth)
    {
        var cells = LandblockCellSet.Load(new CellStructureLibrary(Dats), LandblockCoord.FromId(portalRoom));
        var rooms = new RoomGraph(cells, RoomGraph.BuildingDoorwayLean);
        var exit = Assert.Single(rooms.ExitsToOutside);
        Assert.Equal(mouth, exit.CellId);

        var path = rooms.FindPath(mouth, portalRoom);
        Assert.NotNull(path);
        Assert.Equal(5, path!.Count);
        var start = exit.Sill - new Vector3(exit.Outward.X * RoomGraph.InsideStartMetres, exit.Outward.Y * RoomGraph.InsideStartMetres, 0f);
        var plan = rooms.Plan(mouth, start, portalRoom, new Vector3(x, y, z));
        Assert.NotNull(plan);
        Assert.Equal(portalRoom, plan!.Cells[^1]);
        output.WriteLine($"0x{portalRoom:X8}: {string.Join(" ", path.Select(c => $"0x{c:X8}"))}, {plan.Waypoints.Count} waypoints");
    }

    /// <summary>
    /// The way in's first plan from far: the journeys' planner over the start's tiles alone, as the walk proof's leg plans it, gives a horizon toward the cave's mouth, not
    /// <c>no-doorway-lane-reaches-the-goal</c> (a-cave-018b's leg: from 0xAD9B003E (186.1, 126.3, 62.0), outdoors, to 'A Cave' in 0xB59D0100).
    /// </summary>
    [RequiresDatsFact]
    public void A_far_walk_to_a_caves_portal_plans_a_horizon_toward_its_mouth()
    {
        var map = new NavMap();
        using var streamer = new HeadlessStreamer(Dats, null, new PhysicsWorld(), map, NullLogSink.Instance);
        var from = new CellFrame(0xAD9B003E, new AcFrame(new Vector3(186.1f, 126.3f, 62.0f), Quaternion.Identity));
        streamer.EnsureNow(from.CellId);
        Assert.False(map.TryGetTile(0xB59D0000, out _), "the cave's landblock is past the attached tiles");

        var goal = NavGoal.ToPoint(new NavPoint(0xB59D0000, new Vector3(68.07f, 132.13f, 50.81f)), 0xB59D0100);
        var source = new JourneyLegPlanner(Dats).SourceFor(from.CellId, 0xB59D0100, map);
        var path = source.Plan(from, goal, new NavScars());
        output.WriteLine($"{path.Status} {path.Reason} {path.Waypoints.Count} waypoints");
        Assert.Equal(NavPathStatus.Horizon, path.Status);
    }

    /// <summary>
    /// The entry front a generated ground's rung change runs to (<c>RungRoute.Out</c>'s <c>entry-front</c>) stands in the cave's portal room: Desert Mine's portal 0x7A079009 faces its room's back wall, so the draft's front 3 m along
    /// the facing, (131.914, 150.603, 18.81), lies past the floor's end at y 149.0, and the route check refused every run to it before a step (the way-in walk proof's round 2: six caves that stood were refused so).
    /// <see cref="Lifestone.Client.Session.Grounds.AutoGround.StandingEntryFront"/> takes the portal's other side, and a body on the offline rig, by the journeys' planner, walks to it from the land 12 m out of the mouth.
    /// </summary>
    [RequiresDatsFact]
    public void A_caves_entry_front_stands_in_its_portal_room_and_a_body_walks_to_it_from_the_land()
    {
        const uint PortalRoom = 0xA0790102;
        var entry = new System.Text.Json.Nodes.JsonObject
        {
            ["front_cell"] = "0xA0790102",
            ["front_point"] = new System.Text.Json.Nodes.JsonObject { ["x"] = 131.914, ["y"] = 150.603, ["z"] = 18.81 },
            ["origin"] = new System.Text.Json.Nodes.JsonObject { ["x"] = 131.914, ["y"] = 147.603, ["z"] = 18.805 },
            ["source"] = "s",
        };
        var cells = LandblockCellSet.Load(new CellStructureLibrary(Dats), LandblockCoord.FromId(PortalRoom));
        var notes = new List<string>();
        Lifestone.Client.Session.Grounds.AutoGround.StandingEntryFront(entry, _ => cells, notes);
        Assert.Empty(notes);
        var front = new Vector3((float)entry["front_point"]!["x"]!.GetValue<double>(), (float)entry["front_point"]!["y"]!.GetValue<double>(), (float)entry["front_point"]!["z"]!.GetValue<double>());
        Assert.Equal(144.603f, front.Y, 0.01f);
        var frontCell = Convert.ToUInt32(entry["front_cell"]!.GetValue<string>(), 16);

        var exit = Assert.Single(new RoomGraph(cells, RoomGraph.BuildingDoorwayLean).ExitsToOutside);
        var land = exit.Sill + new Vector3(exit.Outward.X * 12f, exit.Outward.Y * 12f, 0f);
        var outdoor = Lifestone.Client.Session.Grounds.GroundDraft.OutdoorCell(PortalRoom & 0xFFFF0000u, land);
        var start = new CellFrame(outdoor, new AcFrame(land with { Z = Lifestone.Client.Session.Scenarios.HeadlessBody.TerrainZ(Dats, outdoor, land.X, land.Y) }, Quaternion.Identity));
        var geometry = new PhysicsGeometryLibrary(Dats);
        var rig = new OfflineWalkRig(Dats, geometry, new DatAnimationSource(Dats), new LandblockCollisionBuilder(Dats, geometry).Build, NullLogSink.Instance);
        var walk = rig.Walk(new OfflineWalkRequest("entry-front", start, NavGoal.ToPoint(new NavPoint(PortalRoom & 0xFFFF0000u, front), frontCell), 120)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(start.CellId, frontCell, map),
            JourneyKeepOff = true,
        });
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"front ({front.X:0.###}, {front.Y:0.###}, {front.Z:0.###}) in 0x{frontCell:X8}: {walk.State} {walk.Reason} {walk.SimSeconds:0.0} s, walked {walk.WalkedMetres:0.0} m, rungs {walk.Rungs}, refusals {walk.ConfirmFailures}"));
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal(0, walk.Rungs);
        Assert.Equal(0, walk.ConfirmFailures);
    }

    /// <summary>The physics walks it: a body on the offline rig, by the journeys' planner, from the land 12 m out of the mouth into the portal room.</summary>
    [RequiresDatsTheory]
    [InlineData(0xB59D0100u, 68.07f, 132.13f, 50.81f)]
    [InlineData(0xC5800102u, 51.60f, 108.00f, 30.81f)]
    public void A_body_walks_from_the_land_down_into_the_portal_room(uint portalRoom, float x, float y, float z)
    {
        var cells = LandblockCellSet.Load(new CellStructureLibrary(Dats), LandblockCoord.FromId(portalRoom));
        var exit = Assert.Single(new RoomGraph(cells, RoomGraph.BuildingDoorwayLean).ExitsToOutside);
        var land = exit.Sill + new Vector3(exit.Outward.X * 12f, exit.Outward.Y * 12f, 0f);
        var outdoor = Lifestone.Client.Session.Grounds.GroundDraft.OutdoorCell(portalRoom & 0xFFFF0000u, land);
        var start = new CellFrame(outdoor, new AcFrame(land with { Z = Lifestone.Client.Session.Scenarios.HeadlessBody.TerrainZ(Dats, outdoor, land.X, land.Y) }, Quaternion.Identity));

        var geometry = new PhysicsGeometryLibrary(Dats);
        var rig = new OfflineWalkRig(Dats, geometry, new DatAnimationSource(Dats), new LandblockCollisionBuilder(Dats, geometry).Build, NullLogSink.Instance);
        var walk = rig.Walk(new OfflineWalkRequest("cave", start, NavGoal.ToPoint(new NavPoint(portalRoom & 0xFFFF0000u, new Vector3(x, y, z)), portalRoom), 120)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(start.CellId, portalRoom, map),
        });
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{walk.State} {walk.Reason} {walk.SimSeconds:0.0} s, walked {walk.WalkedMetres:0.0} m, rungs {walk.Rungs}, refusals {walk.ConfirmFailures}, body in 0x{walk.EndCellId:X8}{(walk.RefusedWhy.Count > 0 ? " -- " + walk.RefusedWhy[0] : string.Empty)}"));
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal(portalRoom, walk.EndCellId);
    }
}

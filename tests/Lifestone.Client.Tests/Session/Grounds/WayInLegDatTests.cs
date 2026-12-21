using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// Legs of generated grounds' ways in that the walk proof refused (docs/session.md section 217.4), each on the dats: the rule that answers it, and a body on the offline walk rig, by the journeys' planner, that arrives.
/// Every point is a landblock_instance row of the pinned world SQL, named at its use.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class WayInLegDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private DatSet Dats => fixture.Dats;

    [RequiresDatsTheory]
    [InlineData(0x4AF00014u, 65f, 95f, -0.895f)] // southern approach whose three-metre front falls inside the static
    [InlineData(0x4BF2001Cu, 94.2223f, 83.8704f, 8.005f)]
    [InlineData(0x49F10019u, 87.5146f, 16.9673f, 5.17713f)]
    [InlineData(0x4AF00015u, 68.5427f, 113.603f, -0.895f)]
    public void Coral_Caves_reaches_use_range_from_the_south_and_placed_drops(uint cell, float x, float y, float z)
    {
        const uint target = 0x4AF00015;
        var origin = new Vector3(69.151f, 104.98f, -0.963f);
        var facing = new Lifestone.Client.Session.Travel.PortalFacing(-0.98552, 0, 0, -0.169557).Forward;
        var portal = new RungPortal("coral", "Coral Caves", 31326, 1957625856, target, origin, 0x0033, null, null, [], facing);
        var start = new CellFrame(cell, new AcFrame(new Vector3(x, y, z), Quaternion.Identity));
        var geometry = new PhysicsGeometryLibrary(Dats);
        var rig = new OfflineWalkRig(Dats, geometry, new DatAnimationSource(Dats), new LandblockCollisionBuilder(Dats, geometry).Build, NullLogSink.Instance);
        var keep = portal.KeepOffForFront();
        var (_, front, _, _) = TravelLeg.HopFront(portal, target, start, keep);
        if (cell == 0x4AF00014)
        {
            var tile = TileOf(target & 0xFFFF0000u);
            var (fx, fy) = NavTile.NodeAt(new Vector2(front.X, front.Y));
            Assert.False(tile.IsWalkable(fx, fy));
        }

        var walk = rig.Walk(new OfflineWalkRequest("coral-front", start, NavGoal.ToPoint(new NavPoint(0x4AF00000, front)), 180)
        {
            RunSkill = 333,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(cell, target, map),
            JourneyKeepOff = true,
            KeepOff = keep,
        });
        output.WriteLine($"front {front} {walk.State} {walk.Reason} end {walk.End.Origin}");
        Assert.Equal(NavRunState.Arrived, walk.State);
        var goal = NavGoal.ToObject(portal.Guid, new NavPoint(0x4AF00000, origin), (float)DenTravelStation.PortalRangeMetres, false, null);
        var seek = rig.Walk(new OfflineWalkRequest("coral-seek", walk.End, goal, 30)
        {
            RunSkill = 333,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(walk.End.CellId, JourneyLegPlanner.GoalCellOf(goal), map),
            JourneyKeepOff = true,
            KeepOff = portal.KeepOffTheOthers(),
            TouchAt = goal.Point,
        });
        output.WriteLine($"seek {seek.State} {seek.Reason} {seek.LeftMetres} end {seek.End.Origin}");
        Assert.True(seek.Touched || seek.LeftMetres <= DenTravelStation.PortalRangeMetres);
        Assert.True(seek.Touched || seek.State is NavRunState.Arrived or NavRunState.ArrivedWithoutSight, seek.Reason);
    }

    private static JsonObject Entry(uint cell, Vector3 origin, Vector3 front) => new()
    {
        ["cell"] = $"0x{cell:X8}",
        ["origin"] = new JsonObject { ["x"] = (double)origin.X, ["y"] = (double)origin.Y, ["z"] = (double)origin.Z },
        ["front_cell"] = $"0x{cell:X8}",
        ["front_point"] = new JsonObject { ["x"] = (double)front.X, ["y"] = (double)front.Y, ["z"] = (double)front.Z },
        ["source"] = "s",
    };

    private NavTile TileOf(uint landblockId) => NavTileBuilder.Build(new LandblockCollisionBuilder(Dats, new PhysicsGeometryLibrary(Dats)).Build(LandblockCoord.FromId(landblockId)));

    private static Vector3 Front(JsonObject entry) =>
        new((float)entry["front_point"]!["x"]!.GetValue<double>(), (float)entry["front_point"]!["y"]!.GetValue<double>(), (float)entry["front_point"]!["z"]!.GetValue<double>());

    /// <summary>
    /// The Blighted Desolation Moarsman Tunnels portal (landblock_instance 0x741DD002, weenie 38157, at (70, 60, -0.163) in 0x41DD0013, facing west) stands in the water 3 m east of a building, so the draft's front (67, 60) lies
    /// under the building's footprint and the run to it ended <c>goal-blocked</c>, live (2026-12-01T20:14:11Z) and on the rig. The front goes to the portal's other side, and a body runs to it from the Lady Maila Estates
    /// Portal's drop (0x45DC0024, weenie 15168's destination) and then comes within the hop's use range of the portal.
    /// </summary>
    [RequiresDatsFact]
    public void An_outdoor_entry_front_under_a_building_goes_to_the_portal_s_other_side_and_a_body_runs_to_it()
    {
        const uint Cell = 0x41DD0013;
        var origin = new Vector3(70f, 60f, -0.163f);
        var entry = Entry(Cell, origin, new Vector3(67f, 60f, -0.16f));
        var (notes, refusals) = (new List<string>(), new List<string>());
        AutoGround.StandingOutdoorEntryFront(entry, TileOf, notes, refusals);
        Assert.Empty(notes);
        Assert.Empty(refusals);
        var front = Front(entry);
        Assert.Equal(73f, front.X, 0.01f);
        Assert.Equal(60f, front.Y, 0.01f);
        var frontCell = Convert.ToUInt32(entry["front_cell"]!.GetValue<string>(), 16);
        Assert.Contains("turned 180 degrees", entry["source"]!.GetValue<string>(), StringComparison.Ordinal);

        var geometry = new PhysicsGeometryLibrary(Dats);
        var rig = new OfflineWalkRig(Dats, geometry, new DatAnimationSource(Dats), new LandblockCollisionBuilder(Dats, geometry).Build, NullLogSink.Instance);
        var start = new CellFrame(0x45DC0024, new AcFrame(new Vector3(101.869f, 94.217f, 30.643f), Quaternion.Identity));
        var run = rig.Walk(new OfflineWalkRequest("entry-front", start, NavGoal.ToPoint(new NavPoint(Cell & 0xFFFF0000u, front), frontCell), 240)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(start.CellId, frontCell, map),
            JourneyKeepOff = true,
        });
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"front ({front.X:0.###}, {front.Y:0.###}) in 0x{frontCell:X8}: {run.State} {run.Reason} {run.SimSeconds:0.0} s, walked {run.WalkedMetres:0.0} m, {run.LeftMetres:0.0} m left, rungs {run.Rungs}, refusals {run.ConfirmFailures}"));
        Assert.Equal(NavRunState.Arrived, run.State);

        var seek = rig.Walk(new OfflineWalkRequest("entry-seek", run.End, NavGoal.ToObject(0x741DD002, new NavPoint(Cell & 0xFFFF0000u, origin), (float)DenTravelStation.PortalRangeMetres, needSight: false, null), 30)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(run.End.CellId, JourneyLegPlanner.GoalCellOf(NavGoal.ToObject(0x741DD002, new NavPoint(Cell & 0xFFFF0000u, origin), (float)DenTravelStation.PortalRangeMetres, needSight: false, null)), map),
        });
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"seek: {seek.State} {seek.Reason} {seek.SimSeconds:0.0} s, {seek.LeftMetres:0.0} m left"));
        Assert.True(seek.State is NavRunState.Arrived or NavRunState.ArrivedWithoutSight, seek.Reason);
        Assert.True(seek.LeftMetres <= DenTravelStation.PortalRangeMetres);
    }

    /// <summary>
    /// An entry portal on a building's top, inside the footprint the tile blocks: no open node lies within the hop's 2 m use range, so no walk the planner makes reaches it, and the ground is refused by name before any walk
    /// proof. The Tainted Grotto portal (landblock_instance 0x7BE69004) stands on a platform 2 m over the land (the tile's z there is 24.0); the Ruschk Iceberg portal (0x734F7000) stands 23.3 m over the land's 0.0.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(0xBE69002Au, 131.666f, 39.0224f, 26.005f, 131.8595f, 42.0162f)]
    [InlineData(0x34F7001Fu, 85.5311f, 164.018f, 23.3116f, 88.3002f, 165.1722f)]
    public void An_outdoor_entry_no_open_node_reaches_is_refused_by_name(uint cell, float x, float y, float z, float frontX, float frontY)
    {
        var entry = Entry(cell, new Vector3(x, y, z), new Vector3(frontX, frontY, z));
        var (notes, refusals) = (new List<string>(), new List<string>());
        AutoGround.StandingOutdoorEntryFront(entry, TileOf, notes, refusals);
        output.WriteLine(string.Join("; ", refusals));
        Assert.StartsWith("TODO(auto-ground-entry-off-the-land)", Assert.Single(refusals), StringComparison.Ordinal);
        Assert.Equal(frontY, Front(entry).Y, 0.001f);
    }

    /// <summary>
    /// An entry portal in the air over open land: the Crystal Mine Extreme portal (landblock_instance 0x775D7007, weenie 22868, at (59.5308, 92.6392, 308.902) in landblock 0x75D7) is one of six that stand over one another
    /// from z 285.4 to 429.6, reached from the top where Access to Crystal Mines (weenie 22866, at z 235.3) puts a body: its destination is 0x75D70015 (59.981, 108.173, 430.18). The land under it is open, and Dora stood on
    /// it at z 229.05, 1.9 m from the portal seen from above; two Uses ended with no teleport (lifestone.log, 2026-12-01T21:27:50Z to 21:28:22Z). The ground is refused by name. A portal within a storey of its land is not:
    /// the Blighted Desolation Moarsman Tunnels portal 0x741DD002 in the water, and the Cataracts of Sabella portal 0x732DE000.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(0x75D70014u, 59.5308f, 92.6392f, 308.902f, true)]
    [InlineData(0x41DD0013u, 70f, 60f, -0.163f, false)]
    [InlineData(0x32DE0033u, 146.943f, 59.9485f, 39.937f, false)]
    public void An_outdoor_entry_a_storey_or_more_over_its_open_land_is_refused_by_name(uint cell, float x, float y, float z, bool refused)
    {
        var entry = Entry(cell, new Vector3(x, y, z), new Vector3(x, y + 3f, z));
        var (notes, refusals) = (new List<string>(), new List<string>());
        AutoGround.StandingOutdoorEntryFront(entry, TileOf, notes, refusals);
        output.WriteLine(string.Join("; ", refusals.Concat(notes)));
        if (!refused)
        {
            Assert.DoesNotContain(refusals, r => r.Contains("the land a walk plans on", StringComparison.Ordinal));
            return;
        }

        var why = Assert.Single(refusals);
        Assert.StartsWith("TODO(auto-ground-entry-off-the-land)", why, StringComparison.Ordinal);
        Assert.Contains(" m over the land a walk plans on", why, StringComparison.Ordinal);
        Assert.Contains("Position.CylinderDistance", why, StringComparison.Ordinal);
    }

    /// <summary>
    /// An indoor portal in a dead-end room shorter than the hop's 3 m front, entered from another side than the straight line to her start: a body stands at neither front point, and the hop failed before a step (the walk
    /// proof's legs to the Olthoi Tunnel 0x77F8F014 from the Portal to Zaikhal's drop, and to the Lower Corridor 0x75E4506D from the Upper Corridor's drop). Its overlay edge is written with no facing, and the hop walks to
    /// the portal itself. The Town Network's Portal to Nanto 0x70007095 faces its alcove's back wall, and a body stands on the side toward the network's arrival: it keeps its facing. Every row is a landblock_instance row
    /// of the pinned world SQL, and every start the destination of the portal before it on the generated way in.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData("Olthoi Tunnel", 0x7F8F0123u, 83.9195f, 21.1192f, 118.337f, 1.0, 0.0, 0x80900013u, 64.863f, 55.687f, 124.005f, true)]
    [InlineData("Lower Corridor", 0x5E450101u, 134.248f, -129.881f, -47.995f, 0.684081, 0.729406, 0x5E450191u, 40.2409f, -160.895f, -19.8457f, true)]
    [InlineData("Portal to Nanto", 0x00070175u, 109.982f, -86.004f, -0.063f, 0.0, -1.0, 0x00070143u, 70f, -60f, 0f, false)]
    [InlineData("Surface Portal", 0x011B0145u, 80f, -40f, -65.995f, 1.0, 0.0, 0x011B014Bu, 80f, -57.35f, -65.99f, false)]
    public void A_body_stands_at_a_front_point_of_an_indoor_portal_or_at_neither(string name, uint cell, float x, float y, float z, double w, double qz, uint fromCell, float fx, float fy, float fz, bool neither)
    {
        var cells = Lifestone.Data.World.Cells.LandblockCellSet.Load(new Lifestone.Data.World.Cells.CellStructureLibrary(Dats), LandblockCoord.FromId(cell));
        var forward = new Lifestone.Client.Session.Travel.PortalFacing(w, 0, 0, qz).Forward!.Value;
        Assert.Equal(neither, AutoGround.NoFrontStands(name, cell, new Vector3(x, y, z), forward, fromCell, new Vector3(fx, fy, fz), cells));
    }

    /// <summary>
    /// The overlay writes such a portal's edge with a null facing, the travel file reads it, and a body walks the hop as the live hop walks a portal with no facing (<c>TravelLeg.FirstFront</c>): to the point nearest
    /// the portal that a room holds clear of its reach, then within its use range. The leg is the walk proof's from the Portal to Zaikhal's drop 0x80900013 to the Olthoi Tunnel.
    /// </summary>
    [RequiresDatsFact]
    public void An_indoor_portal_with_no_front_gets_a_null_facing_and_a_body_walks_to_it()
    {
        const uint Cell = 0x7F8F0123;
        var origin = new Vector3(83.9195f, 21.1192f, 118.337f);
        var start = new CellFrame(0x80900013, new AcFrame(new Vector3(64.863f, 55.687f, 124.005f), Quaternion.Identity));
        var travel = Lifestone.Client.Session.Travel.TravelRoutes.Parse(Lifestone.Client.Session.Travel.TravelRoutes.FileName, Lifestone.Client.Session.Travel.TravelRoutes.ResourceText()!);
        var first = travel.Edge("holtburg-to-network");
        Lifestone.Client.Session.Grounds.Maps.MapPortal Hop(uint guid, string name, uint cell, Vector3 at, uint dest) => new(guid, guid, name, cell, at, dest, new Vector3(4, 5, 6), null, null, null) { Facing = Quaternion.Identity };
        var route = new AutoRoute(
        [
            new AutoHop(0xA9B40019, Hop(first.Guid, first.Name, first.Cell, first.Origin, first.DestCell), 80),
            new AutoHop(start.CellId, Hop(0x77F8F014, "Olthoi Tunnel", Cell, origin, 0xE3D30036), 285) { FromPoint = start.Origin },
            new AutoHop(0xE3D30036, Hop(0x7E3D5000, "A Dungeon", 0xE3D50001, new Vector3(8.9f, 11.8f, 0f), 0x2E110006), 302),
        ], null, []);
        var cells = Lifestone.Data.World.Cells.LandblockCellSet.Load(new Lifestone.Data.World.Cells.CellStructureLibrary(Dats), LandblockCoord.FromId(Cell));
        var overlay = AutoGround.TravelOverlay("auto-a-dungeon", route, travel, exitDestination: null, level: 89, new List<string>(), knowsLifestoneRecall: true, cellsOf: _ => cells);
        var edge = Assert.Single(overlay["edges"]!.AsArray(), e => e!["guid"]!.GetValue<string>() == "0x77F8F014")!;
        Assert.True(edge.AsObject().ContainsKey("facing"));
        Assert.Null(edge["facing"]);
        Assert.Contains("AutoGround.NoFrontStands", edge["source"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(GeneratedGrounds.MergeTravel(Lifestone.Client.Session.Travel.TravelRoutes.ResourceText()!, "auto-a-dungeon", overlay.ToJsonString(), out var merged));
        var read = Lifestone.Client.Session.Travel.TravelRoutes.Parse(Lifestone.Client.Session.Travel.TravelRoutes.FileName, merged!).Edges.Single(e => e.Guid == 0x77F8F014);
        Assert.Null(read.Facing);

        var portal = RungPortal.Of(read, Lifestone.Client.Session.Travel.TravelRoutes.Parse(Lifestone.Client.Session.Travel.TravelRoutes.FileName, merged!));
        var (frontCell, at, basis) = TravelLeg.FirstFront(portal, Cell, start);
        Assert.Equal(TravelLeg.FrontBasisPortal, basis);
        var room = TravelLeg.FrontRoomIn(cells, frontCell, at, origin)!.Value;
        var geometry = new PhysicsGeometryLibrary(Dats);
        var rig = new OfflineWalkRig(Dats, geometry, new DatAnimationSource(Dats), new LandblockCollisionBuilder(Dats, geometry).Build, NullLogSink.Instance);
        var walk = rig.Walk(new OfflineWalkRequest("hop-front", start, NavGoal.ToPoint(new NavPoint(Cell & 0xFFFF0000u, room.At), room.Cell), 240)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(start.CellId, room.Cell, map),
            JourneyKeepOff = true,
            KeepOff = portal.KeepOffTheOthers(),
        });
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"front ({room.At.X:0.#}, {room.At.Y:0.#}) in 0x{room.Cell:X8}: {walk.State} {walk.Reason} {walk.SimSeconds:0.0} s, walked {walk.WalkedMetres:0.0} m, rungs {walk.Rungs}, refusals {walk.ConfirmFailures}"));
        Assert.Equal(NavRunState.Arrived, walk.State);

        var goal = NavGoal.ToObject(0x77F8F014, new NavPoint(Cell & 0xFFFF0000u, origin), (float)DenTravelStation.PortalRangeMetres, needSight: false, Cell);
        var seek = rig.Walk(new OfflineWalkRequest("hop-seek", walk.End, goal, 30)
        {
            RunSkill = 230,
            PathSource = map => new JourneyLegPlanner(Dats).SourceFor(walk.End.CellId, JourneyLegPlanner.GoalCellOf(goal), map),
            JourneyKeepOff = true,
            KeepOff = portal.KeepOffTheOthers(),
            TouchAt = new NavPoint(Cell & 0xFFFF0000u, origin),
        });
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"seek: {(seek.Touched ? "touched" : seek.State?.ToString())} {seek.Reason} {seek.SimSeconds:0.0} s, {seek.LeftMetres:0.0} m left"));
        Assert.True(seek.Touched || seek.State is NavRunState.Arrived or NavRunState.ArrivedWithoutSight, seek.Reason);
    }
}

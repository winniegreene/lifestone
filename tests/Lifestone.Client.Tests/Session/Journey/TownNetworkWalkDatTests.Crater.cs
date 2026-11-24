using System.Globalization;
using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Physics;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 8 B1, on the retail dats: the walks of the chains to Crater Lake Village and the stone cave that the hop's own theory does not cover: the walk out of the Crater Pathway's top building (a body), the way in to the Crater Pathway's portal through its door and down its stair (a body along the file's way),
/// Silencia's tower: the spiral inside it (a body, flight by flight, with no jump), the run from the Yinar drop to the stone's cave (planned and confirmed), and the village's walk to the Crater Caves portal.
/// </summary>
public sealed partial class TownNetworkWalkDatTests
{
    /// <summary>The tower's flights, in order: the floor of 0x90D00100 inside the door, then a landing a flight, the last the roof's rim (the points from the probe of the tower's floor heights, M6 8 B1: x from 56.5 to 63.5 and y from 105 to 111.5, 0.5 m a sample; each is a straight run the body makes within a plan).</summary>
    private static readonly (float X, float Y, float Z)[] Flights =
    [
        (60f, 107f, 282f), (60f, 110.7f, 283.6f), (57.3f, 110.7f, 284.4f), (57.4f, 105.3f, 287.6f), (62.2f, 105.3f, 290.8f), (62.8f, 110.7f, 294f), (58.2f, 110.8f, 297.2f),
    ];

    /// <summary>Silencia (landblock_instance guid 0x790D0003).</summary>
    private static readonly Vector3 Silencia = new(59.0085f, 107.151f, 297.207f);

    /// <summary>Silencia's Magma Golem (landblock_instance guid 0x790D0007).</summary>
    private static readonly Vector3 Golem = new(62.1963f, 107.7f, 297.21f);

    /// <summary>The walk out of the Crater Pathway's top building: a body from the drop to the street, by the two points of the travel file, with no rung.</summary>
    [RequiresDatsFact]
    public void A_body_walks_out_of_the_crater_pathways_top_building_to_the_street()
    {
        var edge = Routes.Edge("pathway-to-crater-lake");
        var start = new CellFrame(edge.DestCell, new AcFrame(edge.DestOrigin, Quaternion.Identity));
        using var rig = new FacilityHubWalkDatTests.Rig(Dats, start);
        foreach (var p in edge.WalkOut!)
        {
            var end = rig.Run(rig.PointGoal(p.Cell, p.Origin), "walk-out");
            output.WriteLine(end.Line);
            Assert.True(end.Arrived, end.Line);
            Assert.Equal(0, end.Rungs);
        }

        Assert.True(LandDefs.IsOutdoorCell(rig.Position.CellId), $"the walk out ended in 0x{rig.Position.CellId:X8}");
    }

    /// <summary>
    /// Silencia's roof: the body walks the tower's spiral inside it, from the street through the door of 0x90D00100 and up seven flights by point goals planned as one room (the physics takes it through 0x90D00101, the shaft the room graph has no floor for) onto the roof, at z 297.2, with no jump, and the last
    /// point stands within the use reach of Silencia and of her golem (the buy and the give are the server's move-to from there, D57's reach=use).
    /// </summary>
    [RequiresDatsFact]
    public void A_body_climbs_the_tower_to_silencias_roof_and_stands_within_reach_of_her_and_her_golem()
    {
        var walkOut = Routes.Edge("pathway-to-crater-lake").WalkOut!;
        var street = new CellFrame(PortalCell(0x90D00000, walkOut[^1].Origin), new AcFrame(walkOut[^1].Origin, Quaternion.Identity));
        using var rig = new FacilityHubWalkDatTests.Rig(Dats, street);
        foreach (var (x, y, z) in Flights)
        {
            var end = rig.Run(rig.PointGoal(0x90D00100, new Vector3(x, y, z)), string.Create(CultureInfo.InvariantCulture, $"flight ({x}, {y}, {z})"));
            output.WriteLine(end.Line);
            Assert.True(end.Arrived, end.Line);
            Assert.Equal(0, end.Rungs);
        }

        var at = rig.Position.Frame.Origin;
        Assert.InRange(at.Z, 296.5f, 297.8f);
        foreach (var (name, npc) in new[] { ("Silencia", Silencia), ("the golem", Golem) })
        {
            var metres = Vector2.Distance(new Vector2(at.X, at.Y), new Vector2(npc.X, npc.Y));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"the rim of the roof (the body at ({at.X:0.0}, {at.Y:0.0}, {at.Z:0.0})) is {metres:0.0} m from {name}"));
            Assert.True(metres <= QuestStepLeg.UseReachMetres, $"{name} is {metres:0.0} m from the body, over the use reach {QuestStepLeg.UseReachMetres}");
        }
    }

    /// <summary>
    /// Live (sprint 18, run 18's level-up log, 22:27:42 to 22:27:45 UTC): the Atlan wand's walk from landing 2 to landing 3 ended Blocked "npc-in-lane" against Caleb Jinor the Healer, who stands on the tower's floor 0x90D00100,
    /// under the spiral, and never moves (ACE weenie 27554, a vendor, not attackable: no monster tick). The ramp passes 3.2 m and more over his feet, and the meeting rule counted him by a band widened by the step's whole climb.
    /// Here the three townspeople of the floor stand at their landblock_instance points, in the walker's physics as the server objects they are live (PhysicsState 0x200418: solid, not Ethereal) and on the plan as the feed
    /// counts them (the human Setup's radius and height), and the body climbs from inside the door to the roof's rim, every flight arriving with no rung.
    /// </summary>
    [RequiresDatsFact]
    public void A_body_climbs_the_tower_past_the_townspeople_on_its_floor_under_the_spiral()
    {
        var radii = HostileCreatureFeed.SetupRadii(Dats);
        var shapes = SetupShapes.Of(radii)!;
        var human = OfflineWalker.HumanSetupId;
        Assert.Equal(NpcBodies.WalkerHeightMetres, shapes.Height(human)!.Value, 2); // CSetup::height of the human Setup, the walker's and each townsperson's
        var radius = NpcBodyFeed.BodyRadius(radii(human)!.Value, shapes.ShapeRadius(human));
        var height = shapes.Height(human)!.Value;
        var bodies = TowerFloorPeople.Select(p => new NavBody(p.Guid, p.Name, NavMap.FromCellFrame(new CellFrame(TowerFloor, new AcFrame(p.At, Quaternion.Identity))).Global, radius, p.At.Z, Outdoor: false, height)).ToArray();

        // The live cause, pinned in numbers: the step from landing 2 to landing 3 passes 0.3 m from Caleb's centre, and the old band (his feet within 1.5 m of the step's lower end, widened by its 3.2 m climb) held him.
        var caleb = bodies.Single(b => b.Guid == 0x790D000B);
        var l2 = Flights[2];
        var l3 = Flights[3];
        var a = NavMap.FromCellFrame(new CellFrame(TowerFloor, new AcFrame(new Vector3(l2.X, l2.Y, l2.Z), Quaternion.Identity))).Global;
        var b = NavMap.FromCellFrame(new CellFrame(TowerFloor, new AcFrame(new Vector3(l3.X, l3.Y, l3.Z), Quaternion.Identity))).Global;
        var disc = NpcBodies.DiscRadius(radius) - NpcBodies.MeetSlackMetres;
        Assert.True(NpcBodies.SegmentDistance(caleb.Centre, a, b) < disc);
        Assert.True(MathF.Abs(caleb.Z - MathF.Min(l2.Z, l3.Z)) <= NpcBodies.HeightBandMetres + MathF.Abs(l3.Z - l2.Z));
        Assert.False(NpcBodies.SharesHeight(caleb.Centre, caleb.Z, caleb.Height, disc, a, l2.Z, b, l3.Z)); // the ramp is over his head
        var floor = NavMap.FromCellFrame(new CellFrame(TowerFloor, new AcFrame(new Vector3(60f, 107f, 282f), Quaternion.Identity))).Global;
        Assert.True(NpcBodies.SharesHeight(caleb.Centre, caleb.Z, caleb.Height, disc, floor, 282f, caleb.Centre, 282f)); // on his own floor he is still met

        var door = Flights[0];
        using var rig = new FacilityHubWalkDatTests.Rig(Dats, new CellFrame(TowerFloor, new AcFrame(new Vector3(door.X, door.Y, door.Z), Quaternion.Identity)));
        var host = new ServerObjectPhysicsHost(rig.World, Dats);
        foreach (var p in TowerFloorPeople)
        {
            host.Create(new ServerObjectDescription(p.Guid, human, 1f, TownspersonPhysicsState, IsCreature: true, IsSelf: false, DescriptionFlags: 0), new CellFrame(TowerFloor, new AcFrame(p.At, Quaternion.Identity)));
        }

        var feed = new TowerBodies(bodies);
        foreach (var (x, y, z) in Flights.Skip(1))
        {
            var seen = 0;
            var end = rig.Run(rig.PointGoal(TowerFloor, new Vector3(x, y, z)), string.Create(CultureInfo.InvariantCulture, $"flight ({x}, {y}, {z})"), bodies: feed, measured: (runner, _) => seen = runner.Npcs.SeenIndoor.Count + runner.Npcs.AtGoal);
            output.WriteLine(end.Line + $" bodies={seen}");
            Assert.True(end.Arrived, end.Line);
            Assert.Equal(0, end.Rungs);
            Assert.Equal(TowerFloorPeople.Length, seen); // all three were read for every plan: none left out unseen
        }

        Assert.InRange(rig.Position.Frame.Origin.Z, 296.5f, 297.8f);
    }

    /// <summary>The townspeople on the tower's floor 0x90D00100 (landblock_instance rows; each the human Setup 0x02000001 at scale 1, PhysicsState 0x200418).</summary>
    private static readonly (uint Guid, string Name, Vector3 At)[] TowerFloorPeople =
    [
        (0x790D0004, "Geldeb Finol the Weaponsmith", new Vector3(57.2708f, 105.264f, 282.005f)),
        (0x790D0005, "Weldub Finol the Jeweler", new Vector3(62.1343f, 105.981f, 282.005f)),
        (0x790D000B, "Caleb Jinor the Healer", new Vector3(57.7154f, 108.431f, 282.005f)),
    ];

    /// <summary>The townspeople's PhysicsState (weenie int 93, 2098200): ReportCollisions, IgnoreCollisions, Gravity, EdgeSlide; not Ethereal (0x4).</summary>
    private const uint TownspersonPhysicsState = 0x200418;

    /// <summary>The bodies a live session's object table would list in the tower.</summary>
    private sealed class TowerBodies(IReadOnlyList<NavBody> bodies) : INavBodyFeed
    {
        public void Fill(Vector2 from, float maxMetres, List<NavBody> into)
        {
            into.Clear();
            into.AddRange(bodies.Where(b => Vector2.Distance(b.Centre, from) <= maxMetres));
        }
    }

    /// <summary>The way in to the Crater Pathway's portal: a body from the door's front through the door and down the stair (the file's way, <see cref="AuthoredWaySource"/>), then the seek to the portal within 2 m.</summary>
    [RequiresDatsFact]
    public void A_body_walks_the_way_in_to_the_crater_pathways_portal()
    {
        var edge = Routes.Edge("highland-to-pathway");
        var way = edge.WalkIn!;
        var start = new CellFrame(way[0].Cell, new AcFrame(way[0].Origin, Quaternion.Identity));
        using var rig = new FacilityHubWalkDatTests.Rig(Dats, start);
        var frames = way.Skip(1).Select(p => new CellFrame(p.Cell, new AcFrame(p.Origin, Quaternion.Identity))).ToList();
        var end = rig.Run(rig.PointGoal(way[^1].Cell, way[^1].Origin), "walk-in", way: new AuthoredWaySource(frames));
        output.WriteLine(end.Line);
        Assert.True(end.Arrived, end.Line);
        var portal = RungPortal.Of(edge, Routes);
        var seek = rig.Run(rig.SeekGoal(portal), "seek");
        output.WriteLine(seek.Line);
        Assert.True(seek.Arrived, seek.Line);
    }

    /// <summary>The run from the Yinar drop to the stone's cave: the mouth, then the stone in 0xA66C0100, planned and confirmed (about 1.4 km outdoors).</summary>
    [RequiresDatsFact]
    public void The_run_from_the_yinar_drop_reaches_the_minor_smoldering_stones_cave()
    {
        var drop = Routes.Edge("samsur-to-yinar");
        var from = new CellFrame(drop.DestCell, new AcFrame(drop.DestOrigin, Quaternion.Identity));
        using var rig = Rig(from);
        var stone = new Vector3(83.55f, 141.65f, 16.8f);
        var walk = Walk(rig, from, rig.PointGoal(0xA66C0100, stone));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"quest-walk name=yinar-to-stone metres={walk.Metres:0.0} pass={(walk.Ok ? "yes" : "no")} {walk.Why}"));
        Assert.True(walk.Ok, walk.Why);
        Assert.Equal(0xA66C0100u, walk.End.CellId);
    }

    /// <summary>From the street to the Crater Caves portal's front (the ground's run) and the seek to it.</summary>
    [RequiresDatsFact]
    public void The_village_walk_reaches_the_crater_caves_portal()
    {
        var ground = Lifestone.Client.Session.Grounds.GroundCatalog.Get("crater-caves");
        var entry = ground.Entry!;
        var walkOut = Routes.Edge("pathway-to-crater-lake").WalkOut!;
        var street = new CellFrame(PortalCell(0x90D00000, walkOut[^1].Origin), new AcFrame(walkOut[^1].Origin, Quaternion.Identity));
        using var rig = Rig(street);
        var via = Routes.RoutesFor("crater-caves")[0].Run!.Via!.Points[0];
        var toVia = Walk(rig, street, rig.PointGoal(via.Cell, via.Origin));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"quest-walk name=village-to-via metres={toVia.Metres:0.0} pass={(toVia.Ok ? "yes" : "no")} {toVia.Why}"));
        Assert.True(toVia.Ok, toVia.Why);
        var toFront = Walk(rig, toVia.End, rig.PointGoal(entry.FrontCell, entry.Front));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"quest-walk name=via-to-caves metres={toFront.Metres:0.0} pass={(toFront.Ok ? "yes" : "no")} {toFront.Why}"));
        Assert.True(toFront.Ok, toFront.Why);
        var seek = Walk(rig, toFront.End, rig.ObjectGoal(entry.Guid, PortalCell(entry.Cell, entry.Origin), entry.Origin, DenTravelStation.PortalRangeMetres));
        Assert.True(seek.Ok, seek.Why);
    }
}

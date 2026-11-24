using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Data.Tests;
using static Lifestone.Client.Tests.Movement.Wayfinding.S2TileKit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// M6 sprint (the owner's correction of 2026-11-21: she must never be unaware of people, signs or trees; docs/session.md section 130): every solid object is a body on the plan, outdoors and in rooms. The rule is the
/// physics's: an object that is not Ethereal stops a moving body (ACE @95ef426d PhysicsObj.FindObjCollisions, PhysicsObj.cs:381-412), so every such object with a shape at walking height is a body, except a hostile
/// creature (the creature layer's), a portal (the portal keep-off's) and a door (the door crossings'). In a room the bodies are walls of the room graph's plans (closes TODO(m6-npc-indoor-bodies)).
/// </summary>
public sealed class SolidObjectBodyTests
{
    private const uint HumanSetup = 0x02000001;
    private const float HumanRadius = 0.68f;

    [Fact]
    public void Every_solid_object_is_a_body_and_an_ethereal_one_a_portal_a_door_or_a_hostile_creature_is_not()
    {
        var table = new WorldObjectTable();
        table.Set(Make(1, 0x80, 0x0, 10, HumanSetup)); // a town sign (Generic, ItemType Misc), solid
        table.Set(Make(2, 0x400000, 0x0, 12, HumanSetup)); // a well (Switch)
        table.Set(Make(3, 0x200, 0x0, 14, HumanSetup)); // a chest (Container)
        var lying = Make(4, 0x80, 0x0, 16, HumanSetup);
        lying.State = PhysicsState.Ethereal; // a generator, a dropped item: walked through
        table.Set(lying);
        table.Set(Make(5, 0x10000, NpcBodyFeed.PortalFlag, 18, HumanSetup)); // a portal: the keep-off's
        table.Set(Make(6, 0x80, NpcBodyFeed.DoorFlag, 20, HumanSetup)); // a closed door: the door crossings'
        table.Set(Make(7, 0x10, HostileCreatureFeed.AttackableFlag, 22, HumanSetup)); // a hostile creature: the creature layer's
        table.Set(Make(8, 0x10, 0x0, 24, HumanSetup)); // an NPC
        table.Set(Make(9, 0x80, 0x0, 26, HumanSetup, cell: 0x01050110)); // a statue in a room
        var feed = new NpcBodyFeed(table, self: 99, null, id => id == HumanSetup ? HumanRadius : null);
        var into = new List<NavBody>();

        feed.Fill(P(0, 0, 0x01050000).Global, 100f, into);

        Assert.Equal([1u, 2u, 3u, 8u, 9u], into.Select(b => b.Guid).Order());
        Assert.False(into.Single(b => b.Guid == 9).Outdoor);
    }

    /// <summary>The ring's shorter way runs through a body in its doorway: the plan takes the other way; no bodies is today's plan; a body a storey away is not met; a start beside a body walks out.</summary>
    [Fact]
    public void The_room_graph_goes_round_a_body_in_a_room_by_the_other_way()
    {
        var cells = IndoorRoomKit.Ring();
        var start = new Vector3(93f, 99f, 0f);
        var goal = new Vector3(103f, 109f, 0f);
        var bare = new RoomGraph(cells).Plan(IndoorRoomKit.RingSouthWest, start, IndoorRoomKit.RingNorthEast, goal)!;
        Assert.Equal([IndoorRoomKit.RingSouthWest, IndoorRoomKit.RingNorthWest, IndoorRoomKit.RingNorthEast], bare.Cells);

        var graph = new RoomGraph(cells) { Bodies = [Body(96f, 101f)] }; // the Steward in the doorway of the short way
        var round = graph.Plan(IndoorRoomKit.RingSouthWest, start, IndoorRoomKit.RingNorthEast, goal)!;
        Assert.Equal([IndoorRoomKit.RingSouthWest, IndoorRoomKit.RingSouthEast, IndoorRoomKit.RingNorthEast], round.Cells);
        Assert.True(graph.MeetsBody(new Vector3(96f, 99f, 0f), new Vector3(96f, 103f, 0f)));

        graph.Bodies = [];
        Assert.Equal(bare.Waypoints, graph.Plan(IndoorRoomKit.RingSouthWest, start, IndoorRoomKit.RingNorthEast, goal)!.Waypoints);

        graph.Bodies = [Body(96f, 101f, z: 6f)]; // on the storey above
        Assert.Equal(bare.Cells, graph.Plan(IndoorRoomKit.RingSouthWest, start, IndoorRoomKit.RingNorthEast, goal)!.Cells);

        graph.Bodies = [Body(start.X - 0.5f, start.Y - 0.5f)]; // she stands beside it (a recall onto a stone)
        Assert.NotNull(graph.Plan(IndoorRoomKit.RingSouthWest, start, IndoorRoomKit.RingNorthEast, goal));
        Assert.False(graph.MeetsBody(start, new Vector3(start.X + 2f, start.Y + 2f, 0f))); // walking away from it
        Assert.True(graph.MeetsBody(start, new Vector3(start.X - 2f, start.Y - 2f, 0f))); // walking through it
    }

    /// <summary>The runner reads the bodies in rooms from its feed at each plan: with a person in the short way's doorway the walk goes the other way and never enters the disc; without a feed it walks through.</summary>
    [Fact]
    public void A_walk_in_rooms_goes_round_a_person_its_feed_sees_and_arrives()
    {
        var cells = IndoorRoomKit.Ring();
        var person = new NavBody(0x80009977, "Steward", Global(96f, 101f), HumanRadius, 0f, Outdoor: false);
        var rig = new IndoorRig(cells, 0f, IndoorRoomKit.RingSouthWest, new Vector2(93f, 99f), heading: 0f);
        rig.Runner.BodyFeed = new Bodies([person]);
        rig.Runner.Start(NavGoal.ToPoint(new NavPoint(IndoorRoomKit.Block.LandBlockId, new Vector3(103f, 109f, 0f)), IndoorRoomKit.RingNorthEast), rig.Body.Now);
        rig.RunFor(30);

        Assert.Equal(NavRunState.Arrived, rig.Runner.State);
        Assert.True(rig.Track.Min(p => Vector2.Distance(p, person.Centre)) >= NpcBodies.DiscRadius(HumanRadius) - NpcBodies.MeetSlackMetres - 0.3f, "the body came into the person's disc");
        Assert.Equal([person.Guid], rig.Graph.Bodies.Select(b => b.Guid));

        var through = new IndoorRig(cells, 0f, IndoorRoomKit.RingSouthWest, new Vector2(93f, 99f), heading: 0f);
        through.Runner.Start(NavGoal.ToPoint(new NavPoint(IndoorRoomKit.Block.LandBlockId, new Vector3(103f, 109f, 0f)), IndoorRoomKit.RingNorthEast), through.Body.Now);
        through.RunFor(30);
        Assert.Equal(NavRunState.Arrived, through.Runner.State);
        Assert.True(through.Track.Min(p => Vector2.Distance(p, person.Centre)) < 1f); // the short way, through the doorway he stands in
    }

    /// <summary>
    /// The shapes the physics meets, read from the dats (the census of 2026-11-21 read the same numbers offline): the town sign of Uziz (Setup 0x020006E7, two posts: their reach 1.70 m), the well (0x02000180, one
    /// cylinder 0.625 m), the Agent of the Arcanum (0x02000B8E, 2.03 m), the lifestone (0x020002EE, a sphere 1.50 m), and a door's physics BSP (0x0200024F: its panels' reach 1.68 m, read from the polygons that span the walking
    /// band because the Setup has a BSP).
    /// </summary>
    [RequiresDatsFact]
    public void The_shapes_of_the_sign_the_well_the_statue_and_the_stone_are_what_the_physics_meets()
    {
        using var dats = DatSet.Open();
        var shapes = new SetupShapes(dats);

        Assert.Equal(1.70f, shapes.ObjectShapeRadius(0x020006E7)!.Value, 2);
        Assert.Equal(0.625f, shapes.ObjectShapeRadius(0x02000180)!.Value, 3);
        Assert.Equal(2.03f, shapes.ObjectShapeRadius(0x02000B8E)!.Value, 2);
        Assert.Equal(1.50f, shapes.ObjectShapeRadius(0x020002EE)!.Value, 2);
        var door = PhysicsSetup.Load(dats, 0x0200024F, new PhysicsGeometryLibrary(dats))!;
        Assert.True(door.HasPhysicsBsp);
        Assert.Equal(1.68f, shapes.ObjectShapeRadius(0x0200024F)!.Value, 2);
        Assert.Equal(SetupShapes.BspReachOf(door), shapes.ObjectShapeRadius(0x0200024F));
    }

    /// <summary>The feed over the dats' shapes sizes a solid object by what the physics meets, not by a person's width: the well's 0.625 m cylinder, the sign's 1.70 m posts.</summary>
    [RequiresDatsFact]
    public void The_feed_sizes_a_solid_object_by_its_shape()
    {
        using var dats = DatSet.Open();
        var table = new WorldObjectTable();
        table.Set(Make(1, 0x400000, 0x0, 10, 0x02000180)); // the well
        table.Set(Make(2, 0x80, 0x0, 20, 0x020006E7)); // the sign
        var feed = new NpcBodyFeed(table, self: 99, null, HostileCreatureFeed.SetupRadii(dats));
        var into = new List<NavBody>();

        feed.Fill(P(0, 0, 0x01050000).Global, 100f, into);

        Assert.Equal(0.625f, into.Single(b => b.Guid == 1).Radius, 3);
        Assert.Equal(1.70f, into.Single(b => b.Guid == 2).Radius, 2);
    }

    private static Vector2 Global(float x, float y) => new NavPoint(IndoorRoomKit.Block.LandBlockId, new Vector3(x, y, 0f)).Global;

    private static RoomBody Body(float x, float y, float z = 0f) => new(0x80009977, "Steward", Global(x, y), z, NpcBodies.DiscRadius(HumanRadius) - NpcBodies.MeetSlackMetres);

    private static WorldObject Make(uint guid, uint itemType, uint flags, float x, uint setup, uint cell = 0x0105003D)
    {
        var weenie = new WeenieDesc
        {
            Header = WeenieHeaderFlags.None,
            Name = "object",
            WeenieClassId = 174,
            IconId = 0x06000001,
            ItemType = itemType,
            ObjectDescriptionFlags = flags,
        };
        var physics = new PhysicsDesc { Flags = PhysicsDescFlags.None, State = PhysicsState.None, Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1), SetupId = setup };
        return new WorldObject(new CreateObjectMsg(guid, ModelData.Empty, physics, weenie), isSelf: false, createdAt: 0)
        {
            Position = new CellFrame(cell, new AcFrame(new Vector3(x, 0f, 0f), Quaternion.Identity)),
        };
    }

    private sealed class Bodies(IReadOnlyList<NavBody> bodies) : INavBodyFeed
    {
        public void Fill(Vector2 from, float maxMetres, List<NavBody> into)
        {
            into.Clear();
            into.AddRange(bodies.Where(b => Vector2.Distance(b.Centre, from) <= maxMetres));
        }
    }
}

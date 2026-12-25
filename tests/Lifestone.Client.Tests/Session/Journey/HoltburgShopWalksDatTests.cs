using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Navigation;
using Lifestone.Client.Physics;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Movement;
using Lifestone.Client.Tests.Movement.Wayfinding;
using Lifestone.Client.Tests.Physics;
using Lifestone.Client.World;
using Lifestone.Client.Avatars;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The walks of a shopping trip in Holtburg as the journeys run them, on the retail dats with every door of the town shut in the physics: the runner with the
/// predictive steering, the ghost pilot, the thinking thread and a door feed whose Use turns her to the door and opens it as the server does (<see cref="HostDoors"/>). Each leg must arrive;
/// the test prints each leg's own counts (stops, touches, what the pilot played and why it left), which are the shop walks' bench: the numbers before and after
/// a steering change are read from two runs of it (docs/wayfinding.md, "The ghost pilot", "Not built").
///
/// <para>The legs are the fresh character's vendor walks of 2026-11-24 (the goals of its <c>run started name=journey-vendor-*</c> lines): the lifestone
/// recall's arrival, Renald the Eldest's shop 0xA9B4013F, Archmage Cindrue's hall 0xA9B40117, the house 0xA9B40111 and the buff bot's post. The doors are the
/// town's 23 (wcid 412, Setup 0x020019FF), read-only from the pinned world database's <c>landblock_instance</c> rows of landblock 0xA9B4.</para>
/// </summary>
public sealed class HoltburgShopWalksDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const double Fps = 60.0;
    private const uint DoorSetupId = 0x020019FF;

    /// <summary>
    /// From the end of the server's turn to the door's open state on her side, in seconds: between the least (0.033 s) and the first quartile (0.134 s) of the 125
    /// door waits in the fresh character's run of 2026-11-24 (its <c>the door opened: walking on ... waited_s=</c> lines).
    /// </summary>
    private const double ServerSeconds = 0.1;

    /// <summary>The use radius of the town's doors, in metres (wcid 412: <c>weenie_properties_float</c> key 54 = 2), measured between the cylinders as ACE's <c>IsWithinUseRadiusOf</c> does.</summary>
    private const float DoorUseRadius = 2f;

    private static readonly ushort NonCombat = MotionCommandTable.ToWire(MotionCommands.NonCombat);

    private static readonly (uint Cell, Vector3 At) Recall = (0xA9B40019, new Vector3(84.163f, 7.634f, 94.005f));
    private static readonly (uint Cell, Vector3 At) Renald = (0xA9B4013F, new Vector3(133.90f, 15.70f, 94.00f));
    private static readonly (uint Cell, Vector3 At) Cindrue = (0xA9B40117, new Vector3(152.30f, 132.50f, 66.00f));
    private static readonly (uint Cell, Vector3 At) House = (0xA9B40111, new Vector3(30.02f, 159.68f, 66.01f));
    private static readonly (uint Cell, Vector3 At) Post = (0, new Vector3(74.81f, 7.09f, 94.01f));

    /// <summary>The town's doors: guid, cell (0: the land cell at the point), origin, and the quaternion's w and z.</summary>
    private static readonly (uint Guid, uint Cell, Vector3 At, float W, float Z)[] Doors =
    [
        (0x7A9B4000, 0xA9B40100, new(84.1029f, 131.542f, 66f), -0.707107f, -0.707107f),
        (0x7A9B4003, 0, new(73.0729f, 131.542f, 66f), 0.707107f, -0.707107f),
        (0x7A9B4005, 0, new(27.7346f, 155.735f, 66f), 0.923879f, -0.382684f),
        (0x7A9B4006, 0, new(33.6743f, 155.629f, 66f), 0.92388f, 0.382683f),
        (0x7A9B4009, 0, new(148.525f, 131.611f, 66f), -0.924213f, 0.381878f),
        (0x7A9B400A, 0, new(159.73f, 133.93f, 66f), 0.381878f, 0.924213f),
        (0x7A9B400C, 0, new(104.16f, 141.17f, 66f), 0f, -1f),
        (0x7A9B400D, 0, new(110.72f, 133.43f, 66f), -0.710799f, -0.703395f),
        (0x7A9B400F, 0, new(57.3f, 139.91f, 66.01f), 0f, -1f),
        (0x7A9B4010, 0, new(52.805f, 134.955f, 65.995f), 0.707107f, -0.707107f),
        (0x7A9B4011, 0, new(54.255f, 133.605f, 68.995f), 0f, -1f),
        (0x7A9B4012, 0, new(55.29f, 137.31f, 69f), 0.707107f, -0.707107f),
        (0x7A9B4015, 0, new(132.56f, 17.115f, 94f), 0f, -1f),
        (0x7A9B4016, 0, new(136.29f, 5.155f, 94f), 0.707107f, -0.707107f),
        (0x7A9B4017, 0xA9B40154, new(104.06f, 30.99f, 94.025f), 1f, 0f),
        (0x7A9B4018, 0xA9B40154, new(110.935f, 30.99f, 94f), 1f, 0f),
        (0x7A9B4019, 0xA9B40155, new(107.51f, 31.515f, 94f), 0f, -1f),
        (0x7A9B401A, 0, new(97.49f, 36f, 94f), 0.707107f, -0.707107f),
        (0x7A9B401B, 0, new(118.51f, 36f, 94f), -0.707107f, -0.707107f),
        (0x7A9B401C, 0, new(107.51f, 41.015f, 97.5f), 0f, -1f),
        (0x7A9B401E, 0, new(75.7347f, 33.7347f, 94f), 0.92388f, -0.382683f),
        (0x7A9B401F, 0, new(81.6744f, 33.6286f, 94f), 0.923879f, 0.382684f),
        (0x7A9B403A, 0xA9B40170, new(155.429f, 15.8632f, 94f), 0f, -1f),
    ];

    private DatSet Dats => fixture.Dats;

    /// <summary>
    /// Her Run skill at three points of the ladder (a new character's, a middle one and a high one), with the pilot at the doors
    /// (<see cref="NavRunnerOptions.PilotDoors"/>, the game's default) and with the doorway rules of the steerings before it.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(60, false)]
    [InlineData(150, false)]
    [InlineData(230, false)]
    [InlineData(60, true)]
    [InlineData(150, true)]
    [InlineData(230, true)]
    public void Each_walk_of_a_shopping_trip_arrives_through_the_towns_doors(int runSkill, bool pilotDoors)
    {
        var (totals, failed) = Trip(runSkill, pilotDoors);
        Assert.True(failed.Count == 0, string.Join("; ", failed));
        Assert.Equal(11, totals.DoorsOpened);
    }

    /// <summary>
    /// The pilot at the doors against the doorway rules, on the same trip at one Run skill: it touches no wall, plays most of the trip's steps, and is the
    /// quicker of the two. Measured 2026-11-25 at Run 150: 113.8 s, 2 stops mid-walk and 0 wall touches against 133.2 s, 10 and 2; 93 % of the steps piloted.
    /// </summary>
    [RequiresDatsFact]
    public void The_pilot_at_the_doors_walks_a_shopping_trip_quicker_than_the_doorway_rules_and_touches_no_wall()
    {
        var (before, failedBefore) = Trip(150, pilotDoors: false);
        var (piloted, failedPiloted) = Trip(150, pilotDoors: true);
        Assert.True(failedBefore.Count == 0 && failedPiloted.Count == 0, string.Join("; ", failedBefore.Concat(failedPiloted)));
        Assert.Equal(0, piloted.WallTouches);
        Assert.Equal(0, piloted.Rungs);
        Assert.True(piloted.PilotSteps * 2 > piloted.Steps, $"the pilot played {piloted.PilotSteps} of {piloted.Steps} steps");
        Assert.True(piloted.RunSeconds < before.RunSeconds, $"piloted {piloted.RunSeconds:F1} s, the doorway rules {before.RunSeconds:F1} s");
    }

    /// <summary>
    /// The same trip through doors with an apartment door's use radius, 0.5 m (wcid 15451 'doorapartment', 3,024 placed: <c>weenie_properties_float</c> key
    /// 54): the plan's stop is nearer than the doorway rules' stand-off, the door step waits for it, and every Use is made from inside the radius (the
    /// feed's own check names a Use from further off, where the server would walk her to the door first).
    /// </summary>
    [RequiresDatsFact]
    public void Doors_with_an_apartment_doors_short_reach_are_Used_from_inside_it()
    {
        var (totals, failed) = Trip(150, pilotDoors: true, useRadius: ApartmentUseRadius);
        Assert.True(failed.Count == 0, string.Join("; ", failed));
        Assert.Equal(11, totals.DoorsOpened);
        Assert.Equal(0, totals.WallTouches);
    }

    private const float ApartmentUseRadius = 0.5f;

    /// <summary>
    /// The writ's walk as the house station asks for it, with the reach it sends its Use from (<see cref="QuestStepLeg.UseReachMetres"/>): the walk ends inside
    /// that reach as soon as the straight line to the Agent is clear and no one stands on it, and the server's own walk takes her the rest of the way. She is
    /// then outside his 1.5 m range, and the line from her to him keeps off the wedding planner and the refurbisher by her radius and theirs.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(107, true)]
    [InlineData(150, true)]
    [InlineData(230, true)]
    [InlineData(276, true)]
    [InlineData(276, false)]
    [InlineData(450, true)]
    public void The_writs_walk_hands_over_to_the_servers_walk_inside_the_use_reach(int runSkill, bool pilotDoors)
    {
        var failed = new List<string>();
        var hall = Hall();
        var leg = Walk($"run {runSkill} doorways {pilotDoors}: to Agent", runSkill, Lifestone, Agent, 0, pilotDoors, DoorUseRadius, failed, AgentGuid, hall, QuestStepLeg.UseReachMetres, walkIndoors: true);
        Assert.True(leg.State == NavRunState.Arrived, $"{leg.State} {leg.Why}");
        Assert.True(failed.Count == 0, string.Join("; ", failed));
        Assert.True(leg.HandedToUse, "the walk did not hand over");
        Assert.Equal(0, leg.Rungs);
        Assert.Equal(0, leg.WallTouches);
        Assert.True(leg.RanOutside);
        Assert.False(leg.RanInHall);
        Assert.Equal(0, leg.BystanderContacts);

        var here = NavMap.FromCellFrame(leg.End).Global;
        var agent = NavMap.FromCellFrame(new CellFrame(Agent.Cell, new AcFrame(Agent.At, Quaternion.Identity))).Global;
        var metres = Vector2.Distance(here, agent);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"handed over {metres:F2} m from the Agent after {leg.RunSeconds:F1} s"));
        Assert.InRange(metres, QuestStepLeg.UseRange, QuestStepLeg.UseReachMetres + 1.0); // she coasts on from where the walk ended; the reach is where it ended
        foreach (var person in hall.All.Where(p => p.Guid != AgentGuid))
        {
            var centre = NavMap.FromCellFrame(new CellFrame(person.Cell, new AcFrame(person.At, Quaternion.Identity))).Global;
            var off = NpcBodies.SegmentDistance(centre, here, agent);
            Assert.True(off >= NavCreatures.PlayerRadiusMetres + NpcBodyFeed.PersonRadiusMetres - 0.3f, $"the line to the Agent passes {off:F2} m from {person.Name}");
        }
    }

    private static readonly Occupant Forge = new(0x800002E8, "Salvaging Forge", 0x0200124A, 0xA9B40016,
        new(68.113f, 131.614f, 66.005f), 0.991445f, -0.130526f, 1.4f, 2.048f);

    [RequiresDatsFact]
    public void Smithy_door_joins_the_street_outside_the_forges_full_disc_in_both_directions()
    {
        var planner = new JourneyLegPlanner(Dats);
        var map = Map();
        var post = BotPost.Wren.Frame;
        var shop = Assert.IsType<CellFrame>(BotShopTrip.ShopStand(Dats, post, WrenSupplies.Smith));
        var road = new CellFrame(0xA9B40014, new AcFrame(new(69.47f, 77.73f, 79.67f), Quaternion.Identity));
        var centre = new NavPoint(0xA9B40000, Forge.At).Global;
        var radius = NpcBodies.DiscRadius(Forge.Radius);
        // Replay the outdoor bodies on the failed plan. The runner can fall back to an
        // unstamped route, so check the actual planner result with all eight present.
        var scars = new NavScars();
        scars.SetBodies([
            (centre, radius),
            (new(32559.295f, 34691.410f), NpcBodies.DiscRadius(0.238f)),
            (new(32520.992f, 34698.441f), NpcBodies.DiscRadius(0.679f)),
            (new(32542.598f, 34716.031f), NpcBodies.DiscRadius(0.946f)),
            (new(32538.119f, 34717.801f), NpcBodies.DiscRadius(0.625f)),
            (new(32535.270f, 34716.113f), NpcBodies.DiscRadius(0.679f)),
            (new(32542.514f, 34717.723f), NpcBodies.DiscRadius(0.679f)),
            (new(32552.711f, 34690.180f), NpcBodies.DiscRadius(1.880f)),
        ]);
        foreach (var (from, to) in new[] { (road, shop), (shop, post) })
        {
            var goal = NavGoal.ToPoint(NavMap.FromCellFrame(to), to.CellId);
            var path = planner.SourceFor(from.CellId, to.CellId, map).Plan(from, goal, scars);
            Assert.True(path.Status == NavPathStatus.Found, path.Reason);
            Assert.Contains(path.Waypoints, p => p.At.CellId == 0xA9B4010B);
            foreach (var (a, b) in path.Waypoints.Zip(path.Waypoints.Skip(1)))
                Assert.True(NpcBodies.SegmentDistance(centre, a.Point.Global, b.Point.Global) >= radius);
        }
    }

    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Wren_walks_past_the_salvaging_forge_through_both_smithy_doors_and_back(bool replanning)
    {
        var post = BotPost.Wren.Frame;
        var smith = WrenSupplies.Smith;
        var shop = Assert.IsType<CellFrame>(BotShopTrip.ShopStand(Dats, post, smith));
        // The forge entered Wren's plan partway down the road. Replay her post and the
        // failed replan using the live radius, the scaled collision shape and the shopkeeper.
        var people = new People([
            Forge,
            new(smith.Guid, smith.Name, OfflineWalker.HumanSetupId, smith.Cell, smith.Point, 1, 0),
        ]);
        var start = replanning ? (0xA9B40014u, new Vector3(69.47f, 77.73f, 79.67f)) : (post.CellId, post.Origin);
        var failed = new List<string>();
        var there = Walk("Wren to Sedor", 215, start, (shop.CellId, shop.Origin), 0, true, DoorUseRadius, failed, people: people);
        Assert.True(there.State == NavRunState.Arrived, there.Why);
        Assert.Equal(2, there.DoorsOpened);
        Assert.True(ShopWindow.For(Dats)!.Visible(there.End, new CellFrame(smith.Cell, new AcFrame(smith.Point, Quaternion.Identity))));
        var back = Walk("Wren to post", 215, (there.End.CellId, there.End.Origin), (post.CellId, post.Origin), 0, true, DoorUseRadius, failed, people: people, postRange: BotPost.WalkRange);
        Assert.True(back.State == NavRunState.Arrived, back.Why);
        Assert.True(BotPost.Wren.Contains(back.End));
        Assert.Empty(failed);
    }

    private sealed record Occupant(uint Guid, string Name, uint Setup, uint Cell, Vector3 At, float W, float Z,
        float Scale = 1f, float Radius = NpcBodyFeed.PersonRadiusMetres);

    /// <summary>Shop occupants in both the collision world and the planner's body feed.</summary>
    private sealed class People(Occupant[] all) : INavBodyFeed
    {
        public Occupant[] All => all;

        public void Fill(Vector2 from, float maxMetres, List<NavBody> into)
        {
            into.Clear();
            foreach (var person in all)
            {
                var centre = NavMap.FromCellFrame(new CellFrame(person.Cell, new AcFrame(person.At, Quaternion.Identity))).Global;
                if (Vector2.Distance(centre, from) <= maxMetres)
                {
                    into.Add(new NavBody(person.Guid, person.Name, centre, person.Radius, person.At.Z, Outdoor: LandDefs.IsOutdoorCell(person.Cell)));
                }
            }
        }

        public bool TryPlace(uint guid, out CellFrame at)
        {
            foreach (var person in all)
            {
                if (person.Guid == guid)
                {
                    at = new CellFrame(person.Cell, new AcFrame(person.At, new Quaternion(0f, 0f, person.Z, person.W)));
                    return true;
                }
            }

            at = default;
            return false;
        }
    }

    // The hall's people, read-only from the world database (landblock_instance of landblock 0xA9B4, cell 0xA9B40172; Setup is weenie_properties_d_i_d type 1):
    // the Agent (wcid 12050, a generator's child, so his live id is the server's), the wedding planner (14930) and the refurbisher (32085).
    private const uint AgentGuid = 0x800002EA;

    private static People Hall() => new(
    [
        new(AgentGuid, "Agent of the Arcanum", 0x02000001, 0xA9B40172, new Vector3(163.152f, 5.80392f, 94.005f), 0.978524f, 0.206132f),
        new(0x7A9B4041, "Wedding Planner", 0x0200004E, 0xA9B40172, new Vector3(163.045f, 8.72678f, 94.005f), -0.465144f, -0.885235f),
        new(0x7A9B46AB, "Arcanum Refurbisher", 0x0200004E, 0xA9B40172, new Vector3(159.717f, 5.48342f, 94.005f), 0.899383f, -0.437162f),
    ]);

    private static readonly (uint Cell, Vector3 At) Lifestone = (0xA9B40019, new Vector3(81.3f, 11.8f, 94.005f));
    private static readonly (uint Cell, Vector3 At) Agent = (0xA9B40172, new Vector3(163.15f, 5.80f, 94.01f));

    /// <summary>
    /// The writ's walk: from the lifestone to the Agent of the Arcanum's hall, through its door 0x7A9B403A and round to him. Live (2026-11-26 12:10:52 UTC,
    /// <c>journey-cell-24</c>) the pilot walked to the door in 8 s, found no heading beyond it, and the other steerings took 30 s and two rungs inside.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(107)]
    [InlineData(150)]
    [InlineData(230)]
    public void The_writs_walk_reaches_the_Agent_of_the_Arcanum_through_his_door(int runSkill)
    {
        var failed = new List<string>();
        var leg = Walk($"run {runSkill} doorways: the lifestone to the Agent", runSkill, Lifestone, Agent, 0, pilotDoors: true, DoorUseRadius, failed, AgentGuid, Hall());
        Assert.True(leg.State == NavRunState.Arrived, $"{leg.State} {leg.Why}");
        Assert.True(failed.Count == 0, string.Join("; ", failed));
        Assert.Equal(0, leg.Rungs);
        Assert.Equal(0, leg.WallTouches);
        Assert.Equal(0, leg.HandOvers);
    }

    private (Totals Totals, List<string> Failed) Trip(int runSkill, bool pilotDoors, float useRadius = DoorUseRadius)
    {
        // The last leg is sprint 20's journey-vendor-3 (2026-11-24 13:42:38 UTC): Renald's door 0x7A9B4015 stood open as the walk began, and she was stuck 2.5 m outside it.
        (string Name, (uint Cell, Vector3 At) From, (uint Cell, Vector3 At) To, uint Open)[] legs =
        [
            ("recall to Renald", Recall, Renald, 0),
            ("Renald to Cindrue", Renald, Cindrue, 0),
            ("Cindrue to Renald", Cindrue, Renald, 0),
            ("Cindrue to the house", Cindrue, House, 0),
            ("the house to Renald", House, Renald, 0),
            ("Renald to the post", Renald, Post, 0),
            ("Renald to Cindrue, his door open", Renald, Cindrue, 0x7A9B4015),
        ];
        var failed = new List<string>();
        var totals = new Totals();
        foreach (var (name, from, to, open) in legs)
        {
            var leg = Walk($"run {runSkill}{(pilotDoors ? " doorways" : string.Empty)}{(useRadius < DoorUseRadius ? " short reach" : string.Empty)}: {name}", runSkill, from, to, open, pilotDoors, useRadius, failed);
            totals.Add(leg);
            if (leg.State != NavRunState.Arrived)
            {
                failed.Add($"{name}: {leg.State} {leg.Why}");
            }
        }

        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"TOTAL run {runSkill}{(pilotDoors ? " doorways" : string.Empty)}: legs={legs.Length} run_s={totals.RunSeconds:F1} route_m={totals.RouteMetres:F0} stops={totals.Stops} wall_touches={totals.WallTouches} object_touches={totals.ObjectTouches} rungs={totals.Rungs} replans={totals.Replans} doors_opened={totals.DoorsOpened} pilot_confirmed={totals.Confirmed} pilot_handovers={totals.HandOvers} pilot_steps={totals.PilotSteps} of {totals.Steps} physics steps ({100.0 * totals.PilotSteps / Math.Max(1, totals.Steps):F0} %)"));
        return (totals, failed);
    }

    private sealed class Totals
    {
        public double RunSeconds;
        public double RouteMetres;
        public int Stops;
        public int WallTouches;
        public int ObjectTouches;
        public int Rungs;
        public int Replans;
        public int DoorsOpened;
        public int Confirmed;
        public int HandOvers;
        public long PilotSteps;
        public long Steps;

        public void Add(Leg leg)
        {
            RunSeconds += leg.RunSeconds;
            RouteMetres += leg.RouteMetres;
            Stops += leg.Stops;
            WallTouches += leg.WallTouches;
            ObjectTouches += leg.ObjectTouches;
            Rungs += leg.Rungs;
            Replans += leg.Replans;
            DoorsOpened += leg.DoorsOpened;
            Confirmed += leg.Confirmed;
            HandOvers += leg.HandOvers;
            PilotSteps += leg.PilotSteps;
            Steps += leg.Steps;
        }
    }

    private sealed record Leg(NavRunState State, string Why, double RunSeconds, float RouteMetres, int Stops, int WallTouches, int ObjectTouches, int Rungs, int Replans, int DoorsOpened, int Confirmed, int HandOvers, long PilotSteps, long Steps)
    {
        public bool HandedToUse { get; init; }

        public int BystanderContacts { get; init; }

        public bool RanOutside { get; init; }

        public bool RanInHall { get; init; }

        public CellFrame End { get; init; }
    }

    private Leg Walk(string name, int runSkill, (uint Cell, Vector3 At) from, (uint Cell, Vector3 At) to, uint open, bool pilotDoors, float useRadius, List<string> farUses, uint goalObject = 0, People? people = null, double useReach = 0, bool walkIndoors = false, double? postRange = null)
    {
        var world = ServerObjectPhysicsTests.HoltburgWorld(Dats);
        var host = new ServerObjectPhysicsHost(world, Dats, log: NullLogSink.Instance);
        foreach (var (guid, cell, at, w, z) in Doors)
        {
            var frame = new AcFrame(at, new Quaternion(0f, 0f, z, w));
            var where = cell == 0 ? ServerObjectPhysicsTests.OutdoorAt(at) with { Frame = frame } : new CellFrame(cell, frame);
            var state = PhysicsState.ReportCollisions | (guid == open ? PhysicsState.Ethereal : 0);
            host.Create(new ServerObjectDescription(guid, DoorSetupId, 1f, (uint)state, IsCreature: false, IsSelf: false, DescriptionFlags: 0x1000), where);
            Assert.True(host.Hosts(guid), $"door 0x{guid:X8} stands in the world");
        }

        foreach (var person in people?.All ?? [])
        {
            host.Create(
                new ServerObjectDescription(person.Guid, person.Setup, person.Scale, (uint)PhysicsState.ReportCollisions, IsCreature: true, IsSelf: false, DescriptionFlags: 0),
                new CellFrame(person.Cell, new AcFrame(person.At, new Quaternion(0f, 0f, person.Z, person.W))));
            Assert.True(host.Hosts(person.Guid), $"{person.Name} stands in the world");
        }

        var walker = OfflineWalker.Create(Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(runSkill));
        var start = from.Cell == 0 ? ServerObjectPhysicsTests.OutdoorAt(from.At) : new CellFrame(from.Cell, new AcFrame(from.At, Quaternion.Identity));
        var goalCell = to.Cell == 0 ? ServerObjectPhysicsTests.OutdoorAt(to.At).CellId : to.Cell;
        var planner = new JourneyLegPlanner(Dats);
        var request = new TravelRequest(new TeleportDestination(name, [], new WorldLocation(name, new CellPosition(goalCell, to.At), HasHeight: true, HeadingDegrees: 0), "shop walks test"), TravelPurpose.Vendor);
        if (postRange is { } range) request = new TravelRequest(request.Destination, TravelPurpose.Spot, Range: range);
        if (goalObject != 0)
        {
            request = new TravelRequest(request.Destination, TravelPurpose.Cell, goalObject, QuestStepLeg.UseRange);
        }

        var goal = planner.GoalOf(new J1JourneyRig().View, request);
        var source = planner.SourceFor(start.CellId, JourneyLegPlanner.GoalCellOf(goal), Map());
        // The server's side of a Use, as ACE makes it: it sends her a TurnToObject and opens the door after the time it estimates for that turn
        // (Player_Move.cs CreateMoveToChain and Creature_Navigation.cs Rotate, GetRotateDelay @95ef426d: the angle over her motion table's turn rate), then
        // Door.Open makes the door Ethereal at once (Door.cs). Here the door opens ServerSeconds after her own turn for that TurnToObject ends.
        var doors = new HostDoors(host, DoorCrossings.SetupExtents(Dats)(DoorSetupId)!.Value, [.. Doors.Select(d => d.Guid)]) { OpenDelaySeconds = ServerSeconds, UseRadius = useRadius };
        doors.OnUse = guid =>
        {
            Assert.True(host.TryGetObject(guid, out var used));
            var reach = PositionFrames.CylinderDistance(walker.Physics.Radius, walker.Physics.Height, walker.Position, used.Radius, used.Height, used.Position);
            if (reach > useRadius)
            {
                farUses.Add($"{name}: door 0x{guid:X8} was Used from {reach:F2} m, beyond its use radius {useRadius:F1} m (the server would walk her to it first)");
            }

            Assert.Equal(
                MovementUnpackResult.Applied,
                ((IPlayerMovementBody)walker.Body).ApplyServerMovement(new WireMovement(WireMovementType.TurnToObject, NonCombat, false, false, default, TurnTo: new WireTurnTo(guid, 0f, new MovementParameters())), [], autonomous: false, out _));
        };
        doors.Holds = _ => walker.Physics.IsMovingTo;
        var targets = new Targets { [walker.Physics.Id] = walker.Physics }; // the avatar set's part: a target id names the object that reports
        foreach (var door in Doors)
        {
            Assert.True(host.TryGetObject(door.Guid, out var leaf));
            targets[door.Guid] = leaf;
            leaf.TargetWorld = targets;
        }

        walker.Physics.TargetWorld = targets;
        var h = new ActionHarness(offline: true);
        var now = 0.0;
        var log = new RecordingLogSink();
        using var audit = new MovementAudit(new RecordingMovementSink(), h.R.Bus, () => now, name);
        h.Api.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        Assert.True(walker.Place(start), $"placed at {start}");
        using var confirmer = new RouteConfirmer(world, walker.Physics.Setup!);
        using var thread = new ThinkingThread(NullLogSink.Instance);
        var options = new NavRunnerOptions { Name = name, PredictiveSteering = true, PredictiveOutdoors = true, Pilot = new GhostPilotHost(walker.Controller), FrameSeconds = 1.0 / Fps, Thinking = thread, PilotLeadDeadline = false, PilotDoors = pilotDoors };
        if (Environment.GetEnvironmentVariable("LIFESTONE_SHOP_WALKS_TRACE") is { Length: > 0 } traced && name.Contains(traced, StringComparison.Ordinal))
        {
            options.Pilot!.Pilot.Trace = line => output.WriteLine("    G " + line); // one leg's pilot decisions, for a look at why it left a route
        }

        var runner = new NavRunner(h.Api.Move, new ControllerNavBody(walker.Controller), source, confirmer, audit, options, log) { Doors = doors, BodyFeed = people, WalkIndoors = walkIndoors };
        if (useReach > 0 && people is not null && people.TryPlace(goalObject, out var usedAt))
        {
            runner.UseTarget = new NavUseTarget(goalObject, usedAt, goal.Range) { MaxMetres = (float)useReach }; // as JourneyRunLeg sets it from the request's UseReach
        }

        var stepsAtStart = walker.Controller.PhysicsSteps;
        runner.Start(goal, now);
        var stamps = new List<(double At, float Walked)>();
        var profile = new SortedDictionary<int, double>(); // seconds spent in each 4 m of the walk, by the distance walked
        var (walked, last) = (0f, walker.Controller.Position.Frame.Origin);
        var ranOutside = false;
        var ranInHall = false;
        while (!runner.IsDone && now < 240)
        {
            var at = walker.Controller.Position.Frame.Origin;
            walked += Vector2.Distance(new Vector2(at.X, at.Y), new Vector2(last.X, last.Y)) is var moved && moved < 20f ? moved : 0f;
            last = at;
            profile[(int)(walked / 4f)] = profile.GetValueOrDefault((int)(walked / 4f)) + (1.0 / Fps);
            while (stamps.Count < log.Entries.Count)
            {
                stamps.Add((now, walked));
            }

            now += 1.0 / Fps;
            doors.Now = now;
            thread.Pump();
            walker.Controller.Tick(now);
            host.Tick();
            walker.ReplaceAfterObjectsEntered(host.Stats);
            if (!thread.Computing)
            {
                runner.Step(now);
            }

            h.Tick(1.0 / Fps);
            if (walkIndoors && walker.Controller.HoldRun != walker.Controller.RunByDefault)
            {
                ranOutside |= walker.Position.CellId == Lifestone.Cell;
                ranInHall |= walker.Position.CellId == Agent.Cell;
            }

            thread.Start(waitMilliseconds: 8);
            for (var waited = 0; thread.Computing && waited < 4000; waited++)
            {
                Thread.Sleep(1); // the rig's clock is not the wall's: the thinking thread is given its time before the next frame
                thread.Pump();
            }
        }

        var lines = log.Entries.Where(e => e.Category == "wayfinding").Select(e => e.Line).ToList();
        foreach (var line in lines.Where(l => l.Contains("the pilot leaves", StringComparison.Ordinal) || l.Contains("stuck", StringComparison.Ordinal) || l.Contains("touched", StringComparison.Ordinal) || l.Contains("run ended", StringComparison.Ordinal)))
        {
            output.WriteLine("  " + (line.Length > 900 ? line[..900] : line));
        }

        var leg = new Leg(runner.State, runner.FailureReason ?? string.Empty, runner.RunSeconds, runner.RouteMetres, runner.RunStops, runner.WallTouches, runner.ObjectTouches, runner.Rungs, runner.Replans, runner.DoorsOpened, runner.PilotConfirmed, runner.PilotHandOvers, runner.PilotFrames, walker.Controller.PhysicsSteps - stepsAtStart) { HandedToUse = runner.HandedToUse, End = walker.Position };
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"LEG {name}: {leg.State} run_s={leg.RunSeconds:F1} route_m={leg.RouteMetres:F0} stops={leg.Stops} wall_touches={leg.WallTouches} object_touches={leg.ObjectTouches} rungs={leg.Rungs} replans={leg.Replans} doors_opened={leg.DoorsOpened} pilot_confirmed={leg.Confirmed} pilot_handovers={leg.HandOvers} pilot_steps={leg.PilotSteps} of {leg.Steps}"));
        if (walkIndoors && people is not null)
        {
            // The open door also counts as an object contact. Check the two bystanders separately.
            leg = leg with
            {
                RanOutside = ranOutside,
                RanInHall = ranInHall,
                BystanderContacts = lines.Count(l => l.Contains("touched an object", StringComparison.Ordinal)
                    && people.All.Any(p => p.Guid != goalObject && l.Contains($"object=0x{p.Guid:X8}", StringComparison.Ordinal))),
            };
        }

        if (Environment.GetEnvironmentVariable("LIFESTONE_SHOP_WALKS_PROFILE") is { Length: > 0 })
        {
            for (var i = 0; i < log.Entries.Count; i++)
            {
                var entry = log.Entries[i];
                if (entry.Category == "wayfinding" && (entry.Line.Contains("pilot", StringComparison.Ordinal) || entry.Line.Contains("door", StringComparison.Ordinal)))
                {
                    var (at, m) = i < stamps.Count ? stamps[i] : (now, walked);
                    output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  T {at:F2}s {m:F1}m {(entry.Line.Length > 230 ? entry.Line[..230] : entry.Line)}"));
                }
            }

            output.WriteLine("PROFILE " + name + " (s in each 4 m walked): " + string.Join(" ", profile.Select(kv => kv.Value.ToString("F1", CultureInfo.InvariantCulture))));
        }

        runner.Dispose();
        return leg;
    }

    private sealed class Targets : Dictionary<uint, ITargetable>, ITargetWorld
    {
        public ITargetable? FindObject(uint objectId) => TryGetValue(objectId, out var t) ? t : null;
    }

    /// <summary>The terrain tiles of Holtburg and the landblocks round it.</summary>
    private NavMap Map()
    {
        var builder = new LandblockCollisionBuilder(Dats);
        var map = new NavMap();
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                map.Attach(NavTileBuilder.Build(builder.Build(LandblockCoord.Holtburg.Offset(dx, dy)!.Value)));
            }
        }

        return map;
    }
}

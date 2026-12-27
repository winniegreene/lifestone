using System.Diagnostics;
using System.Numerics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.Objects;
using Lifestone.Data.Physics.Primitives;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Lifestone.Data.World.Scenery;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 8 L: the shot check's sums and its sweep on the real dats. The live number that fixes the start point: at 20:15:44 UTC of round 2 each Flame Bolt I was created 0.9 m from the player, aimed at a Drudge Skulker that had fallen from the ledge and stood 6.0 m away, almost straight below.
/// </summary>
public sealed class BoltShotDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint HumanSetup = 0x02000001;
    private const uint FlameBolt = 27;
    private const uint DrudgeSetup = 33556445;
    private const float DrudgeScale = 0.95f; // weenie 7, PropertyFloat 39 (DefaultScale), SELECT in the pinned world

    private PhysicsWorld Den()
    {
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats).Build(new LandblockCoord(1, 5)));
        return world;
    }

    private static CellFrame At(uint cell, float x, float y, float z) => new(cell, new AcFrame(new Vector3(x, y, z), Quaternion.Identity));

    private (ShotBody Me, ShotBody It, BoltBody Bolt) Bodies()
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var human = PhysicsSetup.Load(fixture.Dats, HumanSetup, geometry)!;
        var drudge = PhysicsSetup.Load(fixture.Dats, DrudgeSetup, geometry)!;
        var entry = AceWorldExtract.Load().ProjectilesBySpell[FlameBolt];
        var bolt = PhysicsSetup.Load(fixture.Dats, entry.SetupId, geometry)!;
        var scale = entry.DefaultScale ?? 1f;
        var me = new ShotBody(human.Height, human.CylSpheres.Count > 0 ? human.CylSpheres[0].Radius : human.Spheres[0].Radius, human.Radius);
        var it = new ShotBody(drudge.Height * DrudgeScale, (drudge.CylSpheres.Count > 0 ? drudge.CylSpheres[0].Radius : drudge.Spheres[0].Radius) * DrudgeScale, drudge.Radius * DrudgeScale);
        return (me, it, new BoltBody(new PhysSphere(bolt.Spheres[0].Center * scale, bolt.Spheres[0].Radius * scale), bolt.Height * scale));
    }

    [RequiresDatsFact]
    public void Crag_Pillar_has_a_War_shot_before_the_walker_stops()
    {
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats).Build(new LandblockCoord(0, 0xC7)));
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var me = PhysicsShotCheck.BodyOf(PhysicsSetup.Load(fixture.Dats, HumanSetup, geometry)!, 1f);
        var pillar = PackReach.BodyOf(fixture.Dats, geometry, 40137)!.Value;
        var bolt = PhysicsShotCheck.BoltOf(fixture.Dats, geometry, 2144)!.Value;
        var here = At(0x00C70368, 76.61f, -70.13f, 0);
        var target = At(0x00C7037D, 90.9121f, -87.0955f, -0.001337f);
        bool Clear(CellFrame p) => GameFightWalk.ClearLine(world, p, target) &&
            PhysicsShotCheck.Sweep(world, p, me, target, pillar, bolt).Answer == ShotAnswer.Clear;

        var step = PhysicsShotCheck.FiringStep(world, me, here, 1, null, _ => true, Clear);
        Assert.True(step.HasValue);
        var goal = step.Value;
        var heading = here.GetOffset(goal);
        Assert.InRange(heading.Length(), 1.9f, 5.01f);
        Assert.True(Clear(goal));
        Assert.True(Clear(new CellFrame(goal.CellId, goal.Frame with { Origin = goal.Origin - Vector3.Normalize(heading) })));
        Assert.NotEqual(goal, PhysicsShotCheck.FiringStep(world, me, here, 1, goal, _ => true, Clear));
    }

    [RequiresDatsFact]
    public void Crystalline_Crag_cover_blocks_Crushing_Shame_but_the_approach_has_a_firing_line()
    {
        // Dora's positions on the way in and after withdrawing. Both Wisps were still in 0374.
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats).Build(new LandblockCoord(0, 0xC7)));
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var me = PhysicsShotCheck.BodyOf(PhysicsSetup.Load(fixture.Dats, HumanSetup, geometry)!, 1f);
        var wisp = PackReach.BodyOf(fixture.Dats, geometry, 40134)!.Value;
        var bolt = PhysicsShotCheck.BoltOf(fixture.Dats, geometry, 2144)!.Value;
        var cover = At(0x00C70382, 90.55f, -134.97f, 0);
        var approach = At(0x00C70372, 84.84f, -140.67f, 0);
        var targets = new[] { At(0x00C70374, 81.5f, -146.9f, 0), At(0x00C70374, 83.2f, -148.8f, 0) };
        Assert.All(targets, at => Assert.Equal(ShotAnswer.Blocked, PhysicsShotCheck.Sweep(world, cover, me, at, wisp, bolt).Answer));
        int Visible(CellFrame from) =>
            targets.Count(at => PhysicsShotCheck.Sweep(world, from, me, at, wisp, bolt).Answer == ShotAnswer.Clear);
        Assert.Equal(0, Visible(approach));
        // Two trail samples straddle the opening. Only the floor in between exposes just one Wisp.
        var before = At(approach.CellId, 82, -143, 0);
        var after = At(0x00C70374, 79.5f, -145.5f, 0);
        Assert.Equal(0, Visible(before));
        Assert.Equal(2, Visible(after));
        var edge = PhysicsShotCheck.SampleTrail(world, me, [before, after]).First(p => Visible(p) == 1);
        Assert.Equal(approach.CellId, edge.CellId);
        Assert.InRange(edge.Origin.X, 81f, 81.75f);
    }

    [RequiresDatsFact]
    public void The_bolts_start_for_a_target_almost_straight_below_is_the_live_0_9_m_and_its_flat_heading_points_back_at_the_player()
    {
        var (me, it, bolt) = Bodies();
        var caster = At(0x01050383, 100f, -170f, 0f);
        var target = At(0x01050383, 100.3f, -170f, -6f); // 6.0 m away, 0.3 m across

        var start = BoltLaunch.Start(in caster, in me, in target, in it, in bolt);

        var offset = start.Frame.Origin - caster.Frame.Origin;
        output.WriteLine($"me {me} it {it} bolt r={bolt.Sphere.Radius} h={bolt.Height}: start offset {offset} = {offset.Length():0.00} m");
        Assert.InRange(offset.Length(), 0.75f, 1.05f);
        Assert.True(offset.X > 0.3f, "the bolt starts past the target's flat spot, so its flat heading points back: the tracker's 'it flies toward the player'");
    }

    [RequiresDatsFact]
    public void The_sweep_is_blocked_through_rock_and_through_the_floor_and_clear_in_open_air_and_a_check_costs_well_under_a_frame()
    {
        var world = Den();
        var (me, it, bolt) = Bodies();
        var arrival = At(0x01050375, 100.43f, -208.92f, 0.03f);
        var behindRock = At(0x01050383, 116.7f, -167.9f, 0.06f);
        var plazaA = At(0x01050383, 116.58f, -170.50f, 0.06f);
        var plazaB = At(0x01050383, 115.8f, -176.3f, 0.06f);
        var below = At(0x01050383, 116.9f, -170.50f, -5.94f);

        Assert.Equal(ShotAnswer.Blocked, PhysicsShotCheck.Sweep(world, in arrival, in me, in behindRock, in it, in bolt).Answer);
        Assert.Equal(ShotAnswer.Blocked, PhysicsShotCheck.Sweep(world, in plazaA, in me, in below, in it, in bolt).Answer);
        var clear = PhysicsShotCheck.Sweep(world, in plazaA, in me, in plazaB, in it, in bolt);
        Assert.True(clear.Answer == ShotAnswer.Clear, clear.Why);

        const int Rounds = 300;
        var began = Stopwatch.GetTimestamp();
        for (var i = 0; i < Rounds; i++)
        {
            PhysicsShotCheck.Sweep(world, in arrival, in me, in behindRock, in it, in bolt);
            PhysicsShotCheck.Sweep(world, in plazaA, in me, in plazaB, in it, in bolt);
        }

        var ms = Stopwatch.GetElapsedTime(began).TotalMilliseconds / (2 * Rounds);
        output.WriteLine($"mean cost of one check: {ms:0.000} ms");
        Assert.True(ms < 8.0, $"one check took {ms:0.000} ms on average (a bound for a loaded machine, not a target)");
    }

    /// <summary>M6 8 L: outdoors the check must not refuse a fair shot: the live hill of gate A (a bolt launched, then dead 44 m out; OutdoorLineDatTests) is blocked on the flight line, and a shot along the same ground short of the hill is clear.</summary>
    [RequiresDatsFact]
    public void Outdoors_the_live_hill_is_blocked_on_the_flight_line_and_a_fair_shot_short_of_it_is_clear()
    {
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats).Build(new LandblockCoord(0xAA, 0xB3)));
        var (me, it, bolt) = Bodies();
        var from = At(0xAAB30008, 3.8f, 171.4f, 100.8f);
        var far = At(0xAAB30000 | 11, 47.7f, 119.6f, 111.7f);
        var sampler = new TerrainSampler(fixture.Dats.GetLandblockTerrain(new LandblockCoord(0xAA, 0xB3))!, fixture.Dats.TerrainRegion.LandHeightTable);
        var near = At(0xAAB30008, 9.0f, 165.3f, sampler.GetHeight(9.0f, 165.3f));

        var hill = PhysicsShotCheck.Sweep(world, in from, in me, in far, in it, in bolt);
        var fair = PhysicsShotCheck.Sweep(world, in from, in me, in near, in it, in bolt);
        output.WriteLine($"hill: {hill.Answer}: {hill.Why}; fair: {fair.Answer}: {fair.Why}");

        Assert.Equal(ShotAnswer.Blocked, hill.Answer);
        Assert.Equal(ShotAnswer.Clear, fair.Answer);
    }

    /// <summary>
    /// The Holtburg Redoubt's two casts that ended with no projectile (the sprint's one-window log, 12:33:08.562Z and 12:33:33.360Z: Flame Bolt III, "the server ended the cast without a projectile", no Missile object created) and the
    /// check between them. Her feet and the targets' are worked back from the logged start and end of each check, which these rebuild to 0.1 m. Each start lies 1.16 m out from her, inside the wall, in no cell of the landblock:
    /// ACE leaves such a projectile out of the world (<see cref="PhysicsWorld.SweepBolt"/>), and the sweep begun there read Clear. Her Setup is 0x0200004E (her biota's DID 1); the Sneaker's scale is 1.2 (weenie 940) and the
    /// Skulker's 0.95 (weenie 7), PropertyFloat 39 by SELECT in the pinned world.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(1.2f, 9.33f, -45.13f, -0.81f, -47.54f)] // at the Drudge Sneaker, refused at 12:33:08.562Z
    [InlineData(1.2f, 9.04f, -46.07f, 3.79f, -47.12f)] // at the Sneaker again from the same spot, 12:33:08.564Z
    [InlineData(0.95f, 9.16f, -46.10f, 4.09f, -46.10f)] // at the Drudge Skulker, refused at 12:33:33.360Z
    public void A_bolt_that_would_start_inside_the_wall_is_blocked_as_the_Redoubts_refused_casts(float drudgeScale, float x, float y, float targetX, float targetY)
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats, geometry, new CellStructureLibrary(fixture.Dats)).Build(new LandblockCoord(0x01, 0x63)));
        var me = PhysicsShotCheck.BodyOf(PhysicsSetup.Load(fixture.Dats, 0x0200004E, geometry)!, 1f);
        var it = PhysicsShotCheck.BodyOf(PhysicsSetup.Load(fixture.Dats, DrudgeSetup, geometry)!, drudgeScale);
        var bolt = PhysicsShotCheck.BoltOf(fixture.Dats, geometry, 82)!.Value; // Flame Bolt III
        var caster = At(0x01630110, x, y, -18f);
        var target = At(0x0163010A, targetX, targetY, -18f);
        var start = BoltLaunch.Start(in caster, in me, in target, in it, in bolt);
        var cell = start;

        var verdict = PhysicsShotCheck.Sweep(world, in caster, in me, in target, in it, in bolt);

        output.WriteLine($"start {start.Frame.Origin}: {verdict.Answer}: {verdict.Why}");
        Assert.NotNull(world.GetCell(caster.CellId));
        Assert.Null(world.AdjustPosition(ref cell, bolt.Sphere.Center, searchCells: true));
        Assert.Equal(ShotAnswer.Blocked, verdict.Answer);
        Assert.Contains("inside the wall", verdict.Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// The Stone Cathedral's closed double door (the m6r7 one-window log, 03:29:52 to 03:30:04 UTC): three Flame Bolt III at a Drudge Sneaker standing behind it, each check Clear, each bolt deleted 5.3 s after it was made
    /// 6.0 to 6.5 m from her with no line (ACE destroys a projectile 5 s after it strikes a non-creature: <c>SpellProjectile.OnCollideObject</c>, SpellProjectile.cs:263-280 @95ef426d). The door is landblock_instance
    /// 0x70154008 (weenie 5188, Setup 0x0200024F, motion table 0x09000016; SELECT in the pinned world); her feet and the Sneaker's are the walk's log lines of 03:29:51.965, and they rebuild the logged check to 0.1 m. The
    /// Setup rests with both leaves swung part open, leaving a gap on the line; the table's default state (Off) closes them, as ACE poses the door for its life (<c>ServerObjectPhysicsHost.PosedFor</c>).
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(0x09000016u, 0x8u, ShotAnswer.Blocked)] // closed (ReportCollisions), posed by its table: the leaves stop it
    [InlineData(0x09000016u, 0xCu, ShotAnswer.Clear)] // open (Ethereal): a missile passes an ethereal object (missile_ignore)
    [InlineData(0u, 0x8u, ShotAnswer.Clear)] // closed but at the Setup's rest placement: the live check's Clear
    public void The_cathedral_door_closed_stops_the_bolt_the_check_called_clear(uint motionTable, uint doorState, ShotAnswer answer)
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(fixture.Dats, geometry, new CellStructureLibrary(fixture.Dats)).Build(new LandblockCoord(0x01, 0x54)));
        var door = new CellFrame(0x01540117, new AcFrame(new Vector3(45.25f, -40f, -24f), new Quaternion(0f, 0f, -0.707107f, -0.707107f)));
        new Lifestone.Client.Physics.ServerObjectPhysicsHost(world, fixture.Dats, geometry)
            .Create(new Lifestone.Client.Physics.ServerObjectDescription(0x70154008, 0x0200024F, 1f, doorState, IsCreature: false, IsSelf: false, DescriptionFlags: 0x1000, MotionTableId: motionTable), door);
        var me = PhysicsShotCheck.BodyOf(PhysicsSetup.Load(fixture.Dats, 0x0200004E, geometry)!, 1f);
        var it = PhysicsShotCheck.BodyOf(PhysicsSetup.Load(fixture.Dats, DrudgeSetup, geometry)!, 1.2f); // weenie 940's scale, PropertyFloat 39
        var bolt = PhysicsShotCheck.BoltOf(fixture.Dats, geometry, 82)!.Value; // Flame Bolt III
        var caster = At(0x01540110, 38.96f, -40.32f, -24f);
        var target = At(0x01540115, 45.95f, -40.13f, -24f); // logged at 0x01530000 (45.95, 151.87): the same point, 192 m back in y
        var start = BoltLaunch.Start(in caster, in me, in target, in it, in bolt);
        var end = BoltLaunch.End(in start, in target, in it, in bolt);

        var verdict = PhysicsShotCheck.Sweep(world, in caster, in me, in target, in it, in bolt);

        output.WriteLine($"table 0x{motionTable:X8} state 0x{doorState:X}: {verdict.Answer}: {verdict.Why}");
        Assert.True(Vector3.Distance(start.Frame.Origin, new Vector3(40.1f, -40.3f, -22.8f)) < 0.09f && Vector3.Distance(end.Frame.Origin, new Vector3(45.3f, -40.1f, -22.4f)) < 0.09f, $"start {start.Frame.Origin}, end {end.Frame.Origin}");
        Assert.Equal(answer, verdict.Answer);
    }

    [Fact]
    public void A_target_on_the_level_starts_two_radii_out_along_the_heading_at_two_thirds_height()
    {
        var me = new ShotBody(1.8f, 0.35f, 0.5f);
        var it = new ShotBody(1.8f, 0.35f, 0.5f);
        var bolt = new BoltBody(new PhysSphere(Vector3.Zero, 0.25f), 0.5f);
        var caster = At(0x01050383, 10f, 10f, 0f);
        var target = At(0x01050383, 10f, 20f, 0f);

        var start = BoltLaunch.Start(in caster, in me, in target, in it, in bolt);
        var end = BoltLaunch.End(in start, in target, in it, in bolt);

        Assert.Equal(10f, start.Frame.Origin.X, 3);
        Assert.Equal(10f + (2f * 0.6f), start.Frame.Origin.Y, 3);
        Assert.Equal(1.2f, start.Frame.Origin.Z, 3);
        Assert.Equal(1.3f, end.Frame.Origin.Z, 1); // the eye: its height less the bolt's, pulled back along the path by the two radii
        Assert.True(end.Frame.Origin.Y < 20f && end.Frame.Origin.Y > 19f);
    }
}

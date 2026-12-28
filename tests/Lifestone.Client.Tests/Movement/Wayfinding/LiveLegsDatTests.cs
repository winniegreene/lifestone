using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The live walk's legs that are no walk (docs/wayfinding.md, "Jump and drop legs"), on the offline rig: a runner with the ghost pilot over the Aerlinthe Lower Reservoir's rooms (0x02ED), her body on the steady step, the legs
/// given to its room graph. A leg is planned on her ghost and played on her body (reached); a body stopped in mid-air by a server correction misses it and the walk goes on from where she landed (re-planned) or stops by name
/// (no way on); a hostile creature's awareness on her refuses it before a key. Her Run 322 and Jump 352 are Qwinnie's at level 80 with her buffs, her health 264 (cache/dungeon-fit/runs/Qwinnie/afd34c43070b, the route check).
/// Skipped without the dats.
/// </summary>
public sealed class LiveLegsDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const int HerRun = 322, HerJump = 352, HerHealth = 264;

    private const double Frame = 1.0 / 60.0;

    private static readonly LandblockCoord LowerReservoir = new(0x02, 0xED);

    /// <summary>Across the shaft above 0x02ED0114 from 0x02ED011F to 0x02ED0118, both floors at z -120 (<c>LowerReservoirExitDatTests</c>).</summary>
    private static readonly PilotLeg Shaft = new(PilotLegKind.StandingJump, "shaft west", 0x02ED011F, new(56f, -10f, -120f), 0x02ED0118, new(42f, -10f, -120f));

    /// <summary>The map's drop 0x02ED0114 to the golem's room 0x02ED0105, 6 m (the dungeon map's drop way, run 781581d7adf9).</summary>
    private static readonly PilotLeg ToGolem = new(PilotLegKind.Drop, "drop to the golem", 0x02ED0114, new(50f, -5.7f, -125.995f), 0x02ED0105, new(50f, -3.8f, -131.995f));

    private static readonly NavGoal InWest = NavGoal.ToPoint(new NavPoint(0x02ED0000u, new Vector3(40f, -13.333f, -120f)), 0x02ED0118);

    private static readonly NavGoal AtGolem = NavGoal.ToPoint(new NavPoint(0x02ED0000u, new Vector3(47.5f, 2.5f, -132f)), 0x02ED0105);

    /// <summary>Where she starts: on 0x02ED011F's floor (its one polygon is a strip from (55, -8.3) to (61.7, -15)), facing north.</summary>
    private static readonly CellFrame East = new(0x02ED011F, new AcFrame(new Vector3(56.4f, -10.6f, -120f), Quaternion.Identity));

    /// <summary>The leg is planned on her ghost and played on her body: she walks to its start, jumps the shaft and walks on in the far room; every step where the plan put it, the plan's numbers logged.</summary>
    [RequiresDatsTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_leg_is_played_on_the_plan_made_on_her_ghost_and_reached(bool runByDefault)
    {
        var walk = Walk([Shaft], InWest, runByDefault: runByDefault);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal((1, 1, 0), (walk.Runner.LegsTaken, walk.Runner.LegsLanded, walk.Runner.LegsMissed));
        Assert.Equal(0x02ED0118u, walk.EndCell);
        Assert.Contains(walk.Log, l => l.Contains("leg: planned on her ghost", StringComparison.Ordinal) && l.Contains("bar=", StringComparison.Ordinal) && l.Contains("planned_damage=0", StringComparison.Ordinal) && l.Contains("take_off_heading=", StringComparison.Ordinal));
        Assert.Contains(walk.Log, l => l.Contains("leg: landed in the far room", StringComparison.Ordinal) && l.Contains("off_plan_on_ground=False", StringComparison.Ordinal));
        Assert.Contains(walk.Log, l => l.Contains("leg: the fall's damage read against the plan", StringComparison.Ordinal) && l.Contains("read_damage=0", StringComparison.Ordinal));
        Assert.Equal((0.0, (int?)0), walk.Runner.LastLegDamage);
    }

    /// <summary>
    /// A miss with a way on: in mid-air over the shaft a server correction stops her (her velocity set to nothing), she falls into 0x02ED0114, the leg is refused for the rest of the walk, and the walk is planned again from
    /// where she landed: the drop from 0x02ED0114 to the golem's room.
    /// </summary>
    [RequiresDatsFact]
    public void A_missed_leg_is_refused_and_the_walk_planned_again_from_where_she_landed()
    {
        var walk = Walk([Shaft, ToGolem, ToGolemFromWest], AtGolem, stopInAir: true);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal((2, 1, 1), (walk.Runner.LegsTaken, walk.Runner.LegsLanded, walk.Runner.LegsMissed));
        Assert.Equal(0x02ED0105u, walk.EndCell);
        Assert.Contains(walk.Log, l => l.Contains("leg: the body is not where the plan put it", StringComparison.Ordinal));
        Assert.Contains(walk.Log, l => l.Contains("leg: missed", StringComparison.Ordinal) && l.Contains("leg-elsewhere", StringComparison.Ordinal) && l.Contains("0x02ED0114", StringComparison.Ordinal));
        Assert.Contains(walk.Log, l => l.Contains("leg: missed; planned again from where she landed", StringComparison.Ordinal));
        Assert.Contains(walk.Graph.RefusedLegs, n => n == Shaft.Name);
    }

    /// <summary>The same miss with no way on from 0x02ED0114 (no drop given): the run ends <c>leg-missed</c> by name, the cell named, and the leg is not tried again.</summary>
    [RequiresDatsFact]
    public void A_missed_leg_with_no_way_on_stops_by_name()
    {
        var walk = Walk([Shaft, ToGolemFromWest], AtGolem, stopInAir: true);
        Assert.Equal(NavRunState.Failed, walk.State);
        Assert.Contains(NavRunner.LegMissedFailure + ": the StandingJump shaft west: leg-elsewhere", walk.Why, StringComparison.Ordinal);
        Assert.Contains("no way on from 0x02ED0114", walk.Why, StringComparison.Ordinal);
        Assert.Equal((1, 0, 1), (walk.Runner.LegsTaken, walk.Runner.LegsLanded, walk.Runner.LegsMissed));
        Assert.Equal(0x02ED0114u, walk.EndCell);
    }

    /// <summary>
    /// No jump in a fight: the Magma Golem placed at 0x02ED0124 (guid 0x702ED06E, (66.90, -16.36, -119.99), its VisualAwarenessRange 17 m: <c>select ... from landblock_instance i join weenie_properties_float f ... where
    /// obj_Cell_Id&gt;&gt;16 = 0x02ED and type 31</c>, read-only, 2026-11-28) stands 12.6 m from the leg's start, inside its awareness: the leg is refused before a key and the run ends <c>leg-in-a-fight</c>, her body still on the
    /// near floor.
    /// </summary>
    [RequiresDatsFact]
    public void A_leg_is_refused_while_a_hostile_creature_is_on_her()
    {
        var golem = new NavCreature(0x702ED06Eu, NavPoint.BlockOrigin(0x02ED0000u) + new Vector2(66.8961f, -16.3638f), NavCreatures.AggroRadius(17f), -119.99f);
        var walk = Walk([Shaft], InWest, feed: new OneCreature(golem));
        Assert.Equal(NavRunState.Failed, walk.State);
        Assert.Contains(NavRunner.LegFightFailure + ": the StandingJump shaft west", walk.Why, StringComparison.Ordinal);
        Assert.Contains("0x702ED06E", walk.Why, StringComparison.Ordinal);
        Assert.Equal(0, walk.Runner.LegsTaken);
        Assert.Equal(0x02ED011Fu, walk.EndCell);
        Assert.InRange(walk.LowestZ, -120.1f, -119.9f);

        // the fight for the way left it standing: the leg is taken past it
        var past = Walk([Shaft], InWest, feed: new OneCreature(golem with { RunPast = true }));
        Assert.Equal((NavRunState.Arrived, 1, 1), (past.State, past.Runner.LegsTaken, past.Runner.LegsLanded));
    }

    /// <summary>The map's drop 0x02ED0117 to the golem's room, 9.8 m (run 781581d7adf9): the walk's way to the golem from the west side.</summary>
    private static readonly PilotLeg ToGolemFromWest = new(PilotLegKind.Drop, "drop from the west", 0x02ED0117, new(44.3f, 0f, -119.995f), 0x02ED0105, new(46.2f, 0.225f, -129.794f));

    private sealed record Result(NavRunState State, string? Why, uint EndCell, float LowestZ, IReadOnlyList<string> Log, NavRunner Runner, RoomGraph Graph);

    private sealed class OneCreature(NavCreature creature) : INavCreatureFeed
    {
        public void Fill(Vector2 from, float maxMetres, List<NavCreature> into)
        {
            into.Clear();
            if (Vector2.Distance(from, creature.Centre) <= maxMetres)
            {
                into.Add(creature);
            }
        }
    }

    [RequiresDatsFact]
    public void A_firing_position_cannot_borrow_the_quest_routes_jump_or_drop()
    {
        var walk = Walk([Shaft, ToGolemFromWest], AtGolem, walkOnly: true);
        Assert.Equal(NavRunState.Blocked, walk.State);
        Assert.Equal(East.CellId, walk.EndCell);
        Assert.Equal(0, walk.Runner.LegsTaken);
        Assert.Contains("walk-only", walk.Runner.FailureReason, StringComparison.Ordinal);
    }

    private Result Walk(IReadOnlyList<PilotLeg> legs, NavGoal goal, bool stopInAir = false, INavCreatureFeed? feed = null, bool walkOnly = false, bool runByDefault = true)
    {
        var dats = fixture.Dats;
        var geometry = new PhysicsGeometryLibrary(dats);
        var structures = new CellStructureLibrary(dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(dats, geometry, structures).Build(LowerReservoir));
        var graph = new RoomGraph(LandblockCellSet.Load(structures, LowerReservoir), RoomGraph.BuildingDoorwayLean) { Legs = legs };
        var time = new SimulatedTime();
        using var session = GameSession.Offline(_ => { }, time, NullLogSink.Instance);
        var now = 0.0;
        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(HerRun, HerJump), geometry, new DatAnimationSource(dats), options: new MovementOptions { RunByDefault = runByDefault, SteadyStepSeconds = MovementOptions.SteadyStep });
        session.Actions.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        Assert.True(walker.Place(East));
        using var check = new RouteConfirmer(world, walker.Physics.Setup!);
        var log = new RecordingLogSink();
        var runner = new NavRunner(
            session.Actions.Move,
            new ControllerNavBody(walker.Controller),
            new RoomPathSource(graph),
            check,
            null,
            new NavRunnerOptions { Name = "legs", ScarClock = time, PredictiveSteering = true, Pilot = new GhostPilotHost(walker.Controller), FrameSeconds = Frame, PilotLeadDeadline = false, Health = () => (HerHealth, HerHealth) },
            log,
            feed);
        runner.WalkOnly = walkOnly;
        runner.Start(goal, now);
        var lowest = float.MaxValue;
        var stopped = false;
        while (!runner.IsDone && now < 60)
        {
            now += Frame;
            time.Advance(Frame);
            walker.Controller.Tick(now);
            if (stopInAir && !stopped && !walker.Controller.OnGround && walker.Position.Frame.Origin.X < 47.5f && walker.Position.CellId != 0x02ED011F)
            {
                walker.Physics.SetVelocity(Vector3.Zero); // a server correction in mid-air: she falls straight down from here
                stopped = true;
            }

            runner.Step(now);
            session.Tick(now);
            lowest = MathF.Min(lowest, walker.Position.Frame.Origin.Z);
        }

        var at = walker.Position;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{runner.State} in {now:0.0} s at 0x{at.CellId:X8} ({at.Frame.Origin.X:0.00}, {at.Frame.Origin.Y:0.00}, {at.Frame.Origin.Z:0.00}), lowest z {lowest:0.00}; {runner.LastLeg}; {runner.FailureReason}"));
        foreach (var line in log.Lines.Where(l => l.Contains("leg", StringComparison.Ordinal)))
        {
            output.WriteLine(line);
        }

        return new Result(runner.State, runner.FailureReason, at.CellId, lowest, log.Lines, runner, graph);
    }
}

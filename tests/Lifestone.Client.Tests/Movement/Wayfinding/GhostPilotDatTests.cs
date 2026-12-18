using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Data.Animation;
using Lifestone.Data.Physics;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The ghost pilot on the dats (docs/wayfinding.md, "The ghost pilot"): a Town Network leg whose keys are planned on the ghost of the walker's body, confirmed by the
/// ghost's own walk and played back with the walker where the plan put it after every physics step: on a rig's fixed frame, on a real clock's uneven frames with the
/// steady physics step, and with the plan made on the thinking thread as the game makes it. The walk bench measures every leg (<c>tools/walk-bench.ps1</c>).
/// </summary>
public sealed class GhostPilotDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly LandblockCoord TownNetwork = new(0x00, 0x07);

    private const uint Arrival = 0x00070143;
    private const uint Room = 0x00070124;

    [RequiresDatsTheory]
    [InlineData(false, 100, -1)]
    [InlineData(true, 100, -1)]
    [InlineData(false, 50, 1)]
    [InlineData(true, 50, 1)]
    [InlineData(false, 200, 20)]
    [InlineData(true, 200, 20)]
    [InlineData(false, 500, 16)]
    [InlineData(true, 500, 16)]
    public void Holtburg_shop_stairs_from_the_recorded_start_reach_the_lower_floor(bool runByDefault, int skill, int direction)
    {
        var coord = new LandblockCoord(0xA9, 0xB3);
        var facing = direction < 0 ? Quaternion.Normalize(new Quaternion(0f, 0f, -0.7602f, -0.6496f))
            : Quaternion.CreateFromAxisAngle(Vector3.UnitZ, direction * MathF.PI / 12f);
        var start = new CellFrame(0xA9B30107, new AcFrame(new Vector3(179.721f, 82.656f, 119.005f), facing));
        var goal = NavGoal.ToPoint(new NavPoint(0xA9B30000, new Vector3(177.4f, 82.9f, 116.01f)), 0xA9B30100);
        var walk = IndoorLeg(coord, PhysicsCompat.Ace, start, goal, runByDefault, skill);
        if (skill is 50 or 200)
        {
            // At 50 the fast approaches meet the stair wall. At 200 the tighter
            // line can be run without slowing at all.
            Assert.Equal(1, walk.Confirmed);
            Assert.Equal(0, walk.HandOvers);
            Assert.True(walk.Seconds < 7);
            Assert.Equal(skill == 50, walk.Walked);
        }
    }

    [RequiresDatsTheory]
    [InlineData(12.96f, -83.69f, -1f, 0f)]
    [InlineData(12.96f, -83.63f, -1f, 0f)]
    [InlineData(12.96f, -83.57f, -1f, 0f)]
    [InlineData(11.945f, -84.354f, -0.8655f, -0.501f)] // the handoff after a 600 ms stall at frame 340
    public void A_final_step_to_the_Town_Network_wall_keeps_the_closest_clear_rest(float x, float y, float zRotation, float wRotation)
    {
        var start = new CellFrame(0x00070110, new AcFrame(new Vector3(x, y, 0.005f), Quaternion.Normalize(new Quaternion(0, 0, zRotation, wRotation))));
        var goal = NavGoal.ToPoint(new NavPoint(0x00070000, new Vector3(12.96f, -84.97f, -0.06f)), 0x00070110);
        var walk = IndoorLeg(TownNetwork, null, start, goal, false, 60);
        Assert.Equal(1, walk.Confirmed);
        Assert.Equal(0, walk.HandOvers);
        Assert.Equal(0, walk.WallTouches);
        Assert.True(walk.RestDistance <= goal.StopTolerance + NavRunner.PilotShortArriveMetres);
    }

    private (int Confirmed, int HandOvers, double Seconds, bool Walked, int WallTouches, float RestDistance) IndoorLeg(
        LandblockCoord coord, PhysicsCompat? compat, CellFrame start, NavGoal goal, bool runByDefault, int skill)
    {
        var geometry = new PhysicsGeometryLibrary(fixture.Dats);
        var structures = new CellStructureLibrary(fixture.Dats);
        var world = new PhysicsWorld(compat);
        world.Attach(new LandblockCollisionBuilder(fixture.Dats, geometry, structures).Build(coord));
        var graph = new RoomGraph(LandblockCellSet.Load(structures, coord), RoomGraph.BuildingDoorwayLean);
        var time = new SimulatedTime();
        using var session = GameSession.Offline(_ => { }, time, NullLogSink.Instance);
        var now = 0.0;
        using var audit = new MovementAudit(new NullMovementSink(), session.Events, () => now, "indoor-leg");
        var options = new MovementOptions { SteadyStepSeconds = MovementOptions.SteadyStep, RunByDefault = runByDefault };
        var walker = OfflineWalker.Create(fixture.Dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(skill), geometry,
            new DatAnimationSource(fixture.Dats), sink: audit, options: options);
        session.Actions.Move.Bind(walker.Controller, runByDefault);
        world.UseTime(0.0);
        Assert.True(walker.Place(start));
        using var check = new RouteConfirmer(world, walker.Physics.Setup!);
        var nav = WalkRunnerOptions.Live("indoor-leg") with { ScarClock = time, Pilot = new GhostPilotHost(walker.Controller), PilotDoors = true, FrameSeconds = 1.0 / 60.0 };
        using var runner = WalkRunnerOptions.Create(session, walker.Controller, new RoomPathSource(graph), check,
            nav, NullLogSink.Instance, null, null, audit);
        Assert.IsType<SessionDoorFeed>(runner.Doors);
        Assert.IsType<NpcBodyFeed>(runner.BodyFeed);
        runner.Start(goal, now);
        while (!runner.IsDone && now < 30)
        {
            now += 1.0 / 60;
            time.Advance(1.0 / 60);
            walker.Controller.Tick(now);
            runner.Step(now);
            session.Tick(now);
        }

        output.WriteLine($"{runner.State} {now:F2}s {runner.VerdictFields()} {runner.FailureReason}");
        Assert.Equal(NavRunState.Arrived, runner.State);
        Assert.Equal(0, runner.Rungs);
        Assert.Equal(0, runner.Replans);
        return (runner.PilotConfirmed, runner.PilotHandOvers, now,
            nav.Pilot.Pilot.Frames.Any(f => f.Forward && f.RunKey == runByDefault),
            runner.WallTouches, NavMap.FromCellFrame(walker.Position).HorizontalDistance(goal.Point));
    }

    [RequiresDatsFact]
    public void A_leg_the_ghost_walked_is_played_back_with_the_body_on_the_plan_at_every_step()
    {
        var walk = Walk(steady: false, jitter: false, thinking: false);
        output.WriteLine(walk.ToString());
        AssertPiloted(walk);
        Assert.Equal(0, walk.ThinkingJobs);
    }

    [RequiresDatsFact]
    public void The_steady_step_holds_the_plan_under_a_real_clocks_uneven_frames()
    {
        var walk = Walk(steady: true, jitter: true, thinking: false);
        output.WriteLine(walk.ToString());
        AssertPiloted(walk);
        Assert.All(walk.StepSeconds, step => Assert.Equal(MovementOptions.SteadyStep, step, 9)); // every physics step the same length, whatever the frames were
    }

    [RequiresDatsFact]
    public void The_plan_made_on_the_thinking_thread_is_played_back_as_the_game_runs_it()
    {
        var walk = Walk(steady: true, jitter: true, thinking: true);
        output.WriteLine(walk.ToString());
        AssertPiloted(walk);
        Assert.Equal(2, walk.ThinkingJobs); // the route's plan, then the pilot's plan of its keys
    }

    [RequiresDatsFact]
    public void Without_the_steady_step_uneven_frames_take_the_body_off_its_plan_and_the_other_steerings_finish_the_walk()
    {
        // The reason for the steady step: on a real clock retail's 30 Hz gate steps physics after two frames or three as their sum falls, a plan's steps are not the
        // body's, and the pilot leaves the route once the body has left its plan PilotMaxDifferences times. The walk still arrives.
        var walk = Walk(steady: false, jitter: true, thinking: false);
        output.WriteLine(walk.ToString());
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.True(walk.Differences > 0, "uneven frames with no steady step took the body off its plan");
        Assert.Equal(1, walk.HandOvers);
    }

    private static void AssertPiloted(Result walk)
    {
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal(1, walk.Confirmed);    // the ghost walked the whole route clean before the first key
        Assert.Equal(1, walk.Plans);        // and no plan was made again
        Assert.Equal(0, walk.Differences);  // the body was where the plan put it after every physics step
        Assert.Equal(0, walk.HandOvers);
        Assert.Equal(0, walk.Rungs);
        Assert.Equal(0, walk.Replans);
        Assert.Equal(0, walk.WallTouches);
        Assert.True(walk.RestMetres <= NavGoal.DefaultStopTolerance, $"she came to rest {walk.RestMetres:F2} m from the spot");
        Assert.True(walk.MovedAfterMetres < 0.001f, $"the run ended with her standing: she moved {walk.MovedAfterMetres:F3} m after it"); // the plan's coast is played with the run key held, and the keys go up at rest
        Assert.True(walk.PilotSteps > 50, "the pilot held the keys");
    }

    private sealed record Result(NavRunState State, int Confirmed, int Plans, int Differences, int HandOvers, int Rungs, int Replans, int WallTouches, int Keys, int PilotSteps, double Seconds, float RestMetres, float MovedAfterMetres, long ThinkingJobs, IReadOnlyList<double> StepSeconds)
    {
        public override string ToString() =>
            FormattableString.Invariant($"{State} in {Seconds:F2} s: confirmed {Confirmed}, plans {Plans}, differences {Differences}, hand-overs {HandOvers}, rungs {Rungs}, replans {Replans}, wall touches {WallTouches}, keys {Keys}, pilot steps {PilotSteps}, rest {RestMetres:F2} m from the spot, moved {MovedAfterMetres:F3} m after the run, thinking jobs {ThinkingJobs}");
    }

    /// <summary>
    /// The Town Network's arrival to its room 0x0124 (34.7 m, three corners) on the runner with the pilot. <paramref name="jitter"/>: the host's frames are 12 to 22 ms
    /// (seeded), as a real clock's; else 1/60 s. <paramref name="steady"/>: the walker steps physics on the steady step. <paramref name="thinking"/>: the runner has a
    /// thinking thread and the host hands it its jobs after each frame and steps the runner only while it holds none, as the autopilot's host does.
    /// </summary>
    private Result Walk(bool steady, bool jitter, bool thinking)
    {
        var dats = fixture.Dats;
        var geometry = new PhysicsGeometryLibrary(dats);
        var structures = new CellStructureLibrary(dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(dats, geometry, structures).Build(TownNetwork));
        var graph = new RoomGraph(LandblockCellSet.Load(structures, TownNetwork), RoomGraph.BuildingDoorwayLean);
        var time = new SimulatedTime();
        using var session = GameSession.Offline(_ => { }, time, NullLogSink.Instance);
        var now = 0.0;
        using var audit = new MovementAudit(new NullMovementSink(), session.Events, () => now, "pilot");
        var options = new MovementOptions { SteadyStepSeconds = steady ? MovementOptions.SteadyStep : 0.0 };
        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(), geometry, new DatAnimationSource(dats), sink: audit, options: options);
        session.Actions.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        Assert.True(walker.Place(new CellFrame(Arrival, new AcFrame(graph.RoomFrame(Arrival)!.Value.Origin + new Vector3(0f, 0f, 0.05f), Quaternion.Identity))));
        using var check = new RouteConfirmer(world, walker.Physics.Setup!);
        using var thread = thinking ? new ThinkingThread(NullLogSink.Instance) : null;
        const double Frame = 1.0 / 60.0;
        using var runner = new NavRunner(
            session.Actions.Move,
            new ControllerNavBody(walker.Controller),
            new RoomPathSource(graph),
            check,
            audit,
            new NavRunnerOptions { Name = "pilot", ScarClock = time, PredictiveSteering = true, Pilot = new GhostPilotHost(walker.Controller), FrameSeconds = Frame, Thinking = thread },
            NullLogSink.Instance);
        var goal = graph.RoomFrame(Room)!.Value.Origin;
        runner.Start(NavGoal.ToPoint(new NavPoint(Arrival & 0xFFFF0000u, goal), Room), now);
        var random = new Random(20261123);
        var steps = new List<double>();
        var lastStep = double.NaN;
        while (!runner.IsDone && now < 60)
        {
            var frame = jitter ? 0.012 + (random.NextDouble() * 0.010) : Frame;
            now += frame;
            time.Advance(frame);
            thread?.Pump();
            if (walker.Controller.Tick(now))
            {
                if (!double.IsNaN(lastStep) && runner.PilotFrames > 0)
                {
                    steps.Add(world.CurrentTime - lastStep);
                }

                lastStep = world.CurrentTime; // the physics' own clock: the step's length as the body took it
            }

            if (thread is null || !thread.Computing)
            {
                runner.Step(now);
            }

            session.Tick(now);
            thread?.Start(waitMilliseconds: 8);
            for (var waited = 0; thread is { Computing: true } && waited < 2000; waited++)
            {
                Thread.Sleep(1); // the rig's clock is not the wall's: the thinking thread is given its time (at most 2 s a frame) before the next frame's Pump
                thread.Pump();
            }
        }

        // After the run: a piloted run ended with her standing; another's keys went up as she entered the arrival radius, and she coasts on.
        var ended = NavMap.FromCellFrame(walker.Position).Global;
        for (var i = 0; i < 120; i++)
        {
            now += Frame;
            walker.Controller.Tick(now);
        }

        var rest = Vector2.Distance(NavMap.FromCellFrame(walker.Position).Global, new NavPoint(Arrival & 0xFFFF0000u, goal).Global);
        return new Result(runner.State, runner.PilotConfirmed, runner.PilotPlans, runner.PilotDifferences, runner.PilotHandOvers, runner.Rungs, runner.Replans, runner.WallTouches, runner.KeyChanges, runner.PilotFrames, runner.RunSeconds, rest, Vector2.Distance(ended, NavMap.FromCellFrame(walker.Position).Global), thread?.Started ?? 0, steps);
    }
}

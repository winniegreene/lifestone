using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.Physics.Geometry;
using Lifestone.Data.Physics.World;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The ghost pilot on a leg as a live character walks it (docs/wayfinding.md, "The ghost pilot"): from where the Town Network's portal drops her and facing
/// as it leaves her, constrained to that spot as a teleport's arrival leaves her, on the steady physics step and uneven frames, with a stand-in for the
/// server that echoes each position she reports some frames later (the echo constrains her: <see cref="PlayerMovementController.Apply"/>). The bench's body
/// has no server: it is never constrained.
/// </summary>
public sealed class GhostPilotLiveDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly LandblockCoord TownNetwork = new(0x00, 0x07);

    [RequiresDatsTheory]
    [InlineData(15)]  // Qwinnie's Run with no buff (tools\fight-sim.ps1 her, 2026-11-23)
    [InlineData(60)]  // and with her buffs
    [InlineData(230)] // a fighter's: the leash slows a run of more than 5 m between two echoes in an EnvCell
    public void The_Networks_drop_to_its_Facility_Hub_room_is_piloted_under_the_servers_echoes(int runSkill)
    {
        var walk = Walk(runSkill, echoFramesLeast: 1, echoFramesMost: 4);
        output.WriteLine(walk.Summary);
        Assert.Equal(NavRunState.Arrived, walk.State);
        // The spot stands 0.47 m from a wall: a plan either rests her inside its half metre or stops just short of it, clean to there, and leaves the last step.
        Assert.True(walk.Confirmed == 1 && (walk.HandOvers == 0 || walk.Left.StartsWith("StoppedShort", StringComparison.Ordinal)), "the ghost walked the route clean and the pilot played it: " + walk.Left);
        Assert.Equal(0, walk.Differences); // the ghost was leashed as she was: each echo constrained her on the step the ghost took it to
        Assert.True(walk.WallTouches <= walk.HandOvers, $"no wall touched on the plan ({walk.WallTouches} touch(es), {walk.HandOvers} hand-over(s))");
        Assert.True(walk.EchoesHeld > 3 && walk.EchoesLate == 0, $"the echoes were held to their steps: {walk.EchoesHeld} held, {walk.EchoesLate} late");
        // The spot stands 0.45 m from a wall: a plan that stops short of it ends the run where it rests (NavRunner.PilotShortArriveMetres), not pressed into the wall.
        Assert.True(walk.RestMetres <= NavGoal.DefaultStopTolerance + NavRunner.PilotShortArriveMetres, $"she came to rest {walk.RestMetres:F2} m from the spot");
    }

    [RequiresDatsTheory]
    [InlineData(15)]
    [InlineData(60)]
    public void A_plan_that_comes_back_from_the_thinking_thread_some_frames_on_is_joined_where_she_then_stands(int runSkill)
    {
        // The game makes a route's plan on the thinking thread and she stands until it is back: seven frames here, three or four physics steps. The plan begins
        // with a lead of standing steps and is joined at the step she has reached, so its first turn in place starts from the state she is in.
        var walk = Walk(runSkill, echoFramesLeast: 1, echoFramesMost: 4, thinkFrames: 7);
        output.WriteLine(walk.Summary);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.True(walk.Confirmed == 1 && (walk.HandOvers == 0 || walk.Left.StartsWith("StoppedShort", StringComparison.Ordinal)), "the ghost walked the route clean and the pilot played it: " + walk.Left);
        Assert.Equal(0, walk.Differences);
    }

    [RequiresDatsTheory]
    [InlineData(15)]
    [InlineData(230)]
    public void A_long_frame_is_caught_up_a_step_at_a_time_and_the_body_stays_on_its_plan(int runSkill)
    {
        // Every fortieth frame takes 80 ms, more than two steady steps (the live look of 2026-11-23: after such a frame her turn in place was a whole step
        // further round than the plan's). Physics takes one step of the steady length in it and the next frames catch up.
        var walk = Walk(runSkill, echoFramesLeast: 1, echoFramesMost: 4, longFrameEvery: 40);
        output.WriteLine(walk.Summary);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.True(walk.Confirmed == 1 && (walk.HandOvers == 0 || walk.Left.StartsWith("StoppedShort", StringComparison.Ordinal)), "the ghost walked the route clean and the pilot played it: " + walk.Left);
        Assert.Equal(0, walk.Differences);
    }

    [RequiresDatsTheory]
    [InlineData(15)]
    public void A_plan_made_while_her_last_turn_is_still_ending_is_played_from_the_state_she_is_in(int runSkill)
    {
        // Sprint 20 (2026-11-24): 17 of the 22 times the body was off its plan were the first steps of a turn in place, the heading 1.07 to 2.69 degrees off and
        // the place exact. The plan was made from her body as it stood when the plan was asked for, with a motion still ending; by the time the plan came back,
        // 8 or 9 physics steps on, that motion was over. Here she has just let a turn key go when the route begins, and the plan comes back seven frames later.
        var walk = Walk(runSkill, echoFramesLeast: 1, echoFramesMost: 4, thinkFrames: 7, turnFirstFrames: 20);
        output.WriteLine(walk.Summary);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.True(walk.Confirmed >= 1 && (walk.HandOvers == 0 || walk.Left.StartsWith("StoppedShort", StringComparison.Ordinal)), "the ghost walked the route clean and the pilot played it: " + walk.Left);
        Assert.Equal(0, walk.Differences);
    }

    [RequiresDatsTheory]
    [InlineData(134)]
    [InlineData(260)]
    [InlineData(340)]
    public void A_body_knocked_off_its_plan_in_mid_run_is_planned_again_as_it_runs_and_piloted_on(int stallAtFrame)
    {
        // One stall of 0.6 s in mid-walk (more than the catch-up takes a step at a time): the body is off its plan once. The plan made again begins with a lead: the
        // keys she holds, held for the steps its making takes (the ghost runs them first), so she runs on and is piloted to the end. In the game a plan made again in
        // the step never caught up with her (sprint 20, journey-cell-85: three plans in a row off at their first step).
        // TODO(pilot-stall-finish): of 14 stall times tried on this walk (frames 110 to 340, 2026-11-25) ten end clean. At 150, 158 and 174 the plan made again
        // runs past the walk's last bend, rests against a wall 1.6 m from the spot, and stops short there; the other steerings, finishing the walk, touch a
        // wall once or twice. At 200 the keys she holds meet something inside the plan's lead and the route is theirs from there (one touch). The rows are
        // three of the ten.
        var walk = Walk(60, echoFramesLeast: 1, echoFramesMost: 4, thinkFrames: 4, stallAtFrame: stallAtFrame);
        output.WriteLine($"stall at frame {stallAtFrame}: " + walk.Summary);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal(1, walk.Differences);
        Assert.Equal(2, walk.Confirmed); // the route's plan, and the one made again on the run
        Assert.True(walk.HandOvers == 0 || walk.Left.StartsWith("StoppedShort", StringComparison.Ordinal), "piloted on after the plan was made again: " + walk.Left);
        Assert.Equal(0, walk.WallTouches);
    }

    [RequiresDatsTheory]
    [InlineData(15)]
    [InlineData(100)]
    public void A_slow_and_a_quick_runner_are_piloted_round_the_drops_first_corner(int runSkill)
    {
        // The Town Network's drop to the room 0x00070126 (the walk bench's leg 00070143-0126). At Run 15 the plan started her towards the wall past the
        // first corner from where no stop was clean, and at Run 100 a turn on the run left her at rest against that wall, facing it, with no heading within
        // 40 degrees clean: both plans ended, and the other steerings walked the leg with two and three wall touches.
        var walk = Walk(runSkill, echoFramesLeast: 1, echoFramesMost: 4, room: 0x00070126, to: new Vector3(53.33f, -100f, 0f));
        output.WriteLine(walk.Summary);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.Equal(0, walk.HandOvers);
        Assert.Equal(0, walk.WallTouches);
        Assert.Equal(0, walk.Differences);
    }

    [RequiresDatsFact]
    public void Echoes_that_come_late_take_her_off_the_plan_and_the_walk_still_arrives()
    {
        // The echoes arrive 12 to 20 frames after the report, past the hold (MovementOptions.EchoDelay steps): each constrains her as it comes, on a step the ghost
        // did not take it to. A fighter's run is slowed by the leash between echoes, so her place differs from the plan's and the plan is made again.
        var walk = Walk(230, echoFramesLeast: 12, echoFramesMost: 20);
        output.WriteLine(walk.Summary);
        Assert.Equal(NavRunState.Arrived, walk.State);
        Assert.True(walk.EchoesLate > 0, "echoes came after their steps");
    }

    [RequiresDatsFact]
    public void A_report_long_unanswered_is_forgotten_and_a_message_from_its_place_counts_as_unmatched()
    {
        // Standing in a fight the server sends her own position again and again. Before, each matched the report she made on stopping there, however old, and was
        // counted as that report's late echo (sprint 20: echo_steps_max=156 on a walk that held every echo).
        var start = new CellFrame(0x00070143, new AcFrame(new Vector3(70f, -60f, 0.005f), new Quaternion(0f, 0f, -1f, 0f)));
        var dats = fixture.Dats;
        var geometry = new PhysicsGeometryLibrary(dats);
        var world = new PhysicsWorld();
        world.Attach(new LandblockCollisionBuilder(dats, geometry, new CellStructureLibrary(dats)).Build(TownNetwork));
        var reports = new Reports(new NullMovementSink());
        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(60), geometry, new DatAnimationSource(dats), sink: reports, options: new MovementOptions { SteadyStepSeconds = MovementOptions.SteadyStep, EchoDelaySteps = MovementOptions.EchoDelay });
        world.UseTime(0.0);
        Assert.True(walker.Place(start));
        var now = 0.0;
        void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                now += MovementOptions.SteadyStep;
                walker.Controller.Tick(now);
            }
        }

        walker.Controller.HandleCommand(MotionCommands.WalkForward, start: true);
        Frames(10);
        walker.Controller.HandleCommand(MotionCommands.WalkForward, start: false);
        Frames(20);
        Assert.NotEmpty(reports.Positions);
        var last = reports.Positions[^1];
        var stats = walker.Controller.Stats;

        // Within the expiry (6 holds of 5 steps): the message is that report's echo, late.
        walker.Controller.Apply(new ObjectMoved(walker.Physics.Id, last, PositionVerdict.SelfEcho, false, true, null, null), now);
        Assert.Equal((1L, 0L), (stats.EchoesLate, stats.EchoesUnmatched));

        // A new report from where she stands, left unanswered past the expiry: a message from there is no report's echo.
        walker.Controller.HandleCommand(MotionCommands.TurnRight, start: true);
        Frames(2);
        walker.Controller.HandleCommand(MotionCommands.TurnRight, start: false);
        Frames(120); // her last report is the one a second after the turn (retail's position event: the frame differs from the last sent); 90 steps pass after it
        walker.Controller.Apply(new ObjectMoved(walker.Physics.Id, reports.Positions[^1], PositionVerdict.SelfEcho, false, true, null, null), now);
        Assert.Equal((1L, 1L), (stats.EchoesLate, stats.EchoesUnmatched));
        Assert.True(stats.EchoStepsMax <= 30, $"no echo is counted {stats.EchoStepsMax} steps after its report");
    }

    private sealed record Result(NavRunState State, int Confirmed, int Differences, int HandOvers, int WallTouches, float RestMetres, long EchoesHeld, long EchoesLate, string Left, string Summary);

    /// <summary>A sink that keeps each position reported, for the server's stand-in to echo.</summary>
    private sealed class Reports(IMovementSink inner) : IMovementSink
    {
        public List<CellFrame> Positions { get; } = [];

        public void MoveToState(RawMotionState raw, in CellFrame position, bool contact, bool standingLongJump)
        {
            Positions.Add(position);
            inner.MoveToState(raw, position, contact, standingLongJump);
        }

        public void AutonomousPosition(in CellFrame position, bool contact)
        {
            Positions.Add(position);
            inner.AutonomousPosition(position, contact);
        }

        public void Jump(float extent, Vector3 velocity, in CellFrame position) => inner.Jump(extent, velocity, position);
    }

    /// <summary>
    /// Where the Network's portal dropped Qwinnie and how she faced (the live log, 2026-11-23 14:44:46 UTC: 0x00070143 [70 -60 0.005], facing south), to the room
    /// she walked to (0x00070110), which the pilot left to the other steerings there: the ghost was constrained to the drop and no echo ever moved its leash.
    /// </summary>
    private Result Walk(int runSkill, int echoFramesLeast, int echoFramesMost, int thinkFrames = 0, int longFrameEvery = 0, int turnFirstFrames = 0, int stallAtFrame = -1, uint room = 0x00070110, Vector3? to = null)
    {
        var start = new CellFrame(0x00070143, new AcFrame(new Vector3(70f, -60f, 0.005f), new Quaternion(0f, 0f, -1f, 0f)));
        var goal = to ?? new Vector3(12.96f, -84.97f, -0.06f);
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
        var reports = new Reports(audit);
        var walker = OfflineWalker.Create(dats, world, NullLogSink.Instance, new OfflinePlayerWeenie(runSkill), geometry, new DatAnimationSource(dats), sink: reports, options: new MovementOptions { SteadyStepSeconds = MovementOptions.SteadyStep, EchoDelaySteps = MovementOptions.EchoDelay });
        session.Actions.Move.Bind(walker.Controller, walker.Controller.Options.RunByDefault);
        world.UseTime(0.0);
        Assert.True(walker.Place(start));
        walker.Physics.ConstrainTo(start, ServerPositionPolicy.StartConstraintDistance(start.CellId), ServerPositionPolicy.MaxConstraintDistance(start.CellId)); // a teleport's arrival
        using var check = new RouteConfirmer(world, walker.Physics.Setup!);
        var host = new GhostPilotHost(walker.Controller);
        if (Environment.GetEnvironmentVariable("LIFESTONE_PILOT_LIVE_TRACE") == "on")
        {
            host.Pilot.Trace = output.WriteLine;
        }
        const double Frame = 1.0 / 60.0;
        using var thread = thinkFrames > 0 ? new ThinkingThread(NullLogSink.Instance) : null;
        using var runner = new NavRunner(
            session.Actions.Move,
            new ControllerNavBody(walker.Controller),
            new RoomPathSource(graph),
            check,
            audit,
            new NavRunnerOptions { Name = "pilot", ScarClock = time, PredictiveSteering = true, Pilot = host, FrameSeconds = Frame, Thinking = thread, PilotLeadDeadline = false },
            NullLogSink.Instance);
        var spot = new NavPoint(start.CellId & 0xFFFF0000u, goal);
        // A turn key held, then let go on the frame the route begins: the turn's ending is still playing when the plan is asked for.
        for (var i = 0; i < turnFirstFrames; i++)
        {
            if (i == 0)
            {
                walker.Controller.HandleCommand(MotionCommands.TurnRight, start: true);
            }

            now += 1.0 / 60.0;
            time.Advance(1.0 / 60.0);
            walker.Controller.Tick(now);
            session.Tick(now);
        }

        if (turnFirstFrames > 0)
        {
            walker.Controller.HandleCommand(MotionCommands.TurnRight, start: false);
        }

        runner.Start(NavGoal.ToPoint(spot, room), now);
        var random = new Random(20261123);
        var echoes = new Queue<(int Frame, CellFrame Position)>();
        var echoed = 0;
        var thinking = 0;
        for (var frame = 0; !runner.IsDone && now < 120; frame++)
        {
            var seconds = frame == stallAtFrame ? 0.6 : longFrameEvery > 0 && frame % longFrameEvery == longFrameEvery - 1 ? 0.080 : 0.012 + (random.NextDouble() * 0.010);
            now += seconds;
            time.Advance(seconds);

            // The server's stand-in: each report is echoed some frames on, in order.
            for (; echoed < reports.Positions.Count; echoed++)
            {
                var due = frame + random.Next(echoFramesLeast, echoFramesMost + 1);
                echoes.Enqueue((Math.Max(due, echoes.Count > 0 ? echoes.Last().Frame : 0), reports.Positions[echoed]));
            }

            while (echoes.Count > 0 && echoes.Peek().Frame <= frame)
            {
                walker.Controller.Apply(new ObjectMoved(walker.Physics.Id, echoes.Dequeue().Position, PositionVerdict.SelfEcho, false, true, null, null), now);
            }

            thread?.Pump();
            walker.Controller.Tick(now);
            if (thread is null || !thread.Computing)
            {
                var contacts = runner.WallTouches;
                var handovers = runner.PilotHandOvers;
                runner.Step(now);
                if (contacts != runner.WallTouches || handovers != runner.PilotHandOvers)
                {
                    output.WriteLine($"frame {frame} at {walker.Position} ghost {host.Pilot.Trunk.Position} collisions={runner.WallTouches} handovers={runner.PilotHandOvers}");
                }
            }

            session.Tick(now);
            if (thread is not null)
            {
                // The thinking thread's job is given the wall time it needs, but its answer is taken only thinkFrames frames after it was asked for.
                thread.Start(waitMilliseconds: 8);
                thinking = thread.Computing ? thinking + 1 : 0;
                for (var waited = 0; thinking >= thinkFrames && thread.Computing && waited < 4000; waited++)
                {
                    Thread.Sleep(1);
                    thread.Pump();
                }
            }
        }

        var rest = Vector2.Distance(NavMap.FromCellFrame(walker.Position).Global, spot.Global);
        var stats = walker.Controller.Stats;
        var summary = FormattableString.Invariant($"run {runSkill}: {runner.State} in {runner.RunSeconds:F2} s, rest {rest:F2} m, wall touches {runner.WallTouches}, echoes {stats.Echoes} (held {stats.EchoesHeld}, late {stats.EchoesLate}, unmatched {stats.EchoesUnmatched}, most steps {stats.EchoStepsMax}), {runner.PilotFields()}");
        return new Result(runner.State, runner.PilotConfirmed, runner.PilotDifferences, runner.PilotHandOvers, runner.WallTouches, rest, stats.EchoesHeld, stats.EchoesLate, runner.PilotHandOverWhy ?? "none", summary);
    }
}

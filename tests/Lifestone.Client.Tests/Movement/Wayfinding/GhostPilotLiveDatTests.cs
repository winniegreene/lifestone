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
        Assert.True(walk.RestMetres <= NavGoal.DefaultStopTolerance, $"she came to rest {walk.RestMetres:F2} m from the spot");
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
    private Result Walk(int runSkill, int echoFramesLeast, int echoFramesMost, int thinkFrames = 0, int longFrameEvery = 0)
    {
        var start = new CellFrame(0x00070143, new AcFrame(new Vector3(70f, -60f, 0.005f), new Quaternion(0f, 0f, -1f, 0f)));
        const uint Room = 0x00070110;
        var goal = new Vector3(12.96f, -84.97f, -0.06f);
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
            new NavRunnerOptions { Name = "pilot", ScarClock = time, PredictiveSteering = true, Pilot = host, FrameSeconds = Frame, Thinking = thread },
            NullLogSink.Instance);
        var spot = new NavPoint(start.CellId & 0xFFFF0000u, goal);
        runner.Start(NavGoal.ToPoint(spot, Room), now);
        var random = new Random(20261123);
        var echoes = new Queue<(int Frame, CellFrame Position)>();
        var echoed = 0;
        var thinking = 0;
        for (var frame = 0; !runner.IsDone && now < 120; frame++)
        {
            var seconds = longFrameEvery > 0 && frame % longFrameEvery == longFrameEvery - 1 ? 0.080 : 0.012 + (random.NextDouble() * 0.010);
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
                runner.Step(now);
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

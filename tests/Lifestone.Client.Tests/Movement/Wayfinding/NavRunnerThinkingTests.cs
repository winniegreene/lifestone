using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Animation;
using static Lifestone.Client.Tests.Movement.Wayfinding.S2TileKit;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// The runner on the thinking thread (<see cref="NavRunnerOptions.Thinking"/>, docs/thinking-thread.md; the owner, 2026-11-22): the plan a run makes while it has no route is worked out there, with the walk map lent, and taken
/// up at the first step after it is back, giving the same route, the same keys and the same arrival as the plan in its step; stuck recovery stays in its step; a plan not back within the frame's budget stands
/// the body while the host's decisions wait; a plan that throws, a run started again while its plan computes, and a plan never handed over are each named, never silent. Each frame here is the autopilot host's order
/// (<c>AutopilotHost._Process</c>): settle what ended, step nothing while a job computes, hand over after the step.
/// </summary>
public sealed class NavRunnerThinkingTests
{
    private const double Budget = 10_000.0; // a test's budget: the plan is always back within the frame that handed it over (the slow case has its own gate)

    [Fact]
    public void A_first_plan_on_the_thinking_thread_walks_the_same_keys_to_the_same_arrival_as_the_plan_in_its_step()
    {
        var before = new S5Rig(50f, 50f, heading: 0f);
        before.Runner.Start(S5Rig.To(50f, 80f), before.Body.Now);
        var beforeState = before.RunFor(30);

        using var thinking = new ThinkingThread(new RecordingLogSink());
        var log = new RecordingLogSink();
        var rig = new S5Rig(50f, 50f, heading: 0f, new NavRunnerOptions { Thinking = thinking }, log: log);
        rig.Runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);
        var state = RunFor(rig, thinking, 30);

        Assert.Equal(NavRunState.Arrived, beforeState);
        Assert.Equal(NavRunState.Arrived, state);
        Assert.Equal(before.Body.Calls, rig.Body.Calls);
        Assert.Equal(1, rig.Runner.Plans);
        Assert.Equal(1, rig.Runner.ThinkingPlans);
        Assert.Equal(0, rig.Runner.ThinkingStands);
        Assert.NotEqual(Environment.CurrentManagedThreadId, Assert.Single(rig.Paths.PlanThreads));
        Assert.Contains(log.Entries, e => e.Message == "the plan came back from the thinking thread" && e.Line.Contains("why=start", StringComparison.Ordinal) && e.Line.Contains("stood=no", StringComparison.Ordinal));
        Assert.True(Vector2.Distance(rig.Body.Xy, new Vector2(50f, 80f)) <= NavGoal.DefaultStopTolerance + 0.15f, $"stopped at {rig.Body.Xy}");
    }

    [Fact]
    public void The_replans_for_stuck_recovery_stay_in_their_step_on_the_game_thread()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        var rig = new S5Rig(50f, 50f, heading: 0f, new NavRunnerOptions { Thinking = thinking });
        rig.Body.Frozen = true; // the stuck ladder: three plans, the last two replans
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);
        while (!rig.Runner.IsDone && rig.Body.Now < 200)
        {
            Frame(rig, thinking);
        }

        Assert.Equal(NavRunState.Blocked, rig.Runner.State);
        Assert.Equal(3, rig.Runner.Plans);
        Assert.Equal(2, rig.Runner.Replans);
        Assert.Equal(1, rig.Runner.ThinkingPlans);
        var me = Environment.CurrentManagedThreadId;
        Assert.Equal(3, rig.Paths.PlanThreads.Count);
        Assert.NotEqual(me, rig.Paths.PlanThreads[0]);
        Assert.Equal(me, rig.Paths.PlanThreads[1]);
        Assert.Equal(me, rig.Paths.PlanThreads[2]);
    }

    [Fact]
    public void While_a_slow_plan_computes_the_body_stands_the_runner_is_not_stepped_and_the_map_holds_its_changes_until_the_return()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        using var gate = new ManualResetEventSlim(false);
        var log = new RecordingLogSink();
        var rig = new S5Rig(50f, 50f, heading: 0f, new NavRunnerOptions { Thinking = thinking }, log: log);
        var map = Map(Flat(MovementTestKit.Block.LandBlockId));
        rig.Paths.Map = map;
        rig.Paths.Gate = gate;
        rig.Runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);

        Frame(rig, thinking, waitMilliseconds: 20); // queued, handed over, not back within 20 ms: the slow part ran
        Assert.True(thinking.Computing);
        Assert.True(map.IsLent);
        Assert.Equal(1, rig.Runner.ThinkingStands);
        Assert.Contains(log.Entries, e => e.Message.StartsWith("the plan is on the thinking thread: the body stands", StringComparison.Ordinal));
        for (var i = 0; i < 10; i++)
        {
            Assert.False(Frame(rig, thinking)); // held: the runner is not stepped, the frames go on
        }

        Assert.Equal(0, rig.Runner.Plans);
        Assert.Equal(0, rig.Body.TotalDepth); // no key held while it waits
        var version = map.Version;
        var next = Flat(Block(0x41, 0x40)); // a tile the streamer attaches meanwhile
        map.Attach(next);
        Assert.Equal(1, map.HeldChanges);
        Assert.Equal(version, map.Version);
        Assert.False(map.TryGetTile(next.LandblockId, out _));

        gate.Set();
        Assert.True(SpinWait.SpinUntil(() => Settled(thinking), TimeSpan.FromSeconds(10)));
        Assert.False(map.IsLent);
        Assert.Equal(0, map.HeldChanges);
        Assert.True(map.TryGetTile(next.LandblockId, out _)); // applied at the return
        Assert.Equal(version + 1, map.Version);
        Assert.Equal([true], rig.Paths.LentAtPlan); // the plan read a lent map

        var state = RunFor(rig, thinking, 30);
        Assert.Equal(NavRunState.Arrived, state);
        Assert.Equal(1, rig.Runner.Plans);
        Assert.Contains(log.Entries, e => e.Message == "the plan came back from the thinking thread" && e.Line.Contains("stood=yes", StringComparison.Ordinal));
    }

    [Fact]
    public void A_plan_that_throws_on_the_thinking_thread_ends_the_run_failed_by_name()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        var log = new RecordingLogSink();
        var rig = new S5Rig(50f, 50f, heading: 0f, new NavRunnerOptions { Thinking = thinking }, log: log);
        rig.Paths.ThrowWith = new InvalidOperationException("the planner broke");
        rig.Runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);
        var state = RunFor(rig, thinking, 5);

        Assert.Equal(NavRunState.Failed, state);
        Assert.Contains("no path: the plan failed on the thinking thread: InvalidOperationException: the planner broke", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.Contains(log.Entries, e => e.Severity == LogSeverity.Error && e.Message == "the plan failed on the thinking thread");
        Assert.False(thinking.Computing);
    }

    [Fact]
    public void A_run_started_again_while_its_plan_computes_is_refused_by_name()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        using var gate = new ManualResetEventSlim(false);
        var rig = new S5Rig(50f, 50f, heading: 0f, new NavRunnerOptions { Thinking = thinking });
        rig.Paths.Gate = gate;
        rig.Runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);
        Frame(rig, thinking, waitMilliseconds: 10);
        Assert.True(thinking.Computing);

        var refused = Assert.Throws<InvalidOperationException>(() => rig.Runner.Start(S5Rig.To(60f, 80f), rig.Body.Now));
        Assert.Contains("while its plan still runs on the thinking thread", refused.Message, StringComparison.Ordinal);

        gate.Set();
        Assert.True(SpinWait.SpinUntil(() => Settled(thinking), TimeSpan.FromSeconds(10)));
        Assert.Equal(NavRunState.Arrived, RunFor(rig, thinking, 30)); // the first goal's plan is taken up as before
    }

    [Fact]
    public void A_run_started_again_in_the_frame_that_asked_for_its_plan_takes_that_plan_back()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        var rig = new S5Rig(50f, 50f, heading: 0f, new NavRunnerOptions { Thinking = thinking });
        var map = Map(Flat(MovementTestKit.Block.LandBlockId));
        rig.Paths.Map = map;
        rig.Runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);
        rig.Runner.Step(rig.Body.Now);
        Assert.True(thinking.Computing && map.IsLent, "the step asked for a plan");

        rig.Runner.Start(S5Rig.To(60f, 80f), rig.Body.Now);

        Assert.False(thinking.Computing || map.IsLent, "nobody waits for that plan");
        Assert.Equal(NavRunState.Arrived, RunFor(rig, thinking, 30));
        Assert.Equal(1, rig.Paths.PlanCalls);
        Assert.True(Vector2.Distance(rig.Body.Xy, new Vector2(60f, 80f)) <= NavGoal.DefaultStopTolerance + 0.15f, $"stopped at {rig.Body.Xy}");
    }

    [Fact]
    public void A_plan_never_handed_over_fails_the_run_by_name_and_gives_the_map_back()
    {
        using var thinking = new ThinkingThread(new RecordingLogSink());
        var rig = new S5Rig(50f, 50f, heading: 0f, new NavRunnerOptions { Thinking = thinking });
        var map = Map(Flat(MovementTestKit.Block.LandBlockId));
        rig.Paths.Map = map;
        rig.Runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);
        var state = rig.RunFor(NavRunner.PlanNeverStartedSeconds + 1.0); // a host that never hands its jobs over (no Start, no Pump)

        Assert.Equal(NavRunState.Failed, state);
        Assert.Contains("TODO(thinking-not-started)", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.False(map.IsLent);
        Assert.Equal(0, rig.Paths.PlanCalls);
    }

    [Fact]
    public void With_the_real_planner_and_an_npc_on_the_way_the_plan_from_the_thinking_thread_is_the_one_in_the_step_point_for_point()
    {
        var npc = new NavBody(0x7A9B301B, "Scrivener of Item Magic", NavPoint.At(MovementTestKit.Block.LandBlockId, 95f, 96.5f).Global, 0.68f, 0f, Outdoor: true);
        var inStep = new PlannerRig(npc, thinking: null);
        using var thinking = new ThinkingThread(new RecordingLogSink());
        var outThere = new PlannerRig(npc, thinking);

        inStep.Frame(thinking: null);
        outThere.Frame(thinking); // queued and back within the budget
        outThere.Frame(thinking); // taken up

        Assert.Equal(1, outThere.Runner.ThinkingPlans);
        Assert.Equal(Points(inStep.Runner.Path!), Points(outThere.Runner.Path!));
        Assert.Equal(inStep.Runner.Npcs.Stamped.Select(b => b.Guid), outThere.Runner.Npcs.Stamped.Select(b => b.Guid));
        Assert.Equal(inStep.Runner.Scars.Bodies.Count, outThere.Runner.Scars.Bodies.Count);
        Assert.Single(outThere.Runner.Npcs.Stamped);
        Assert.Equal(inStep.FeedReads, outThere.FeedReads); // the plan's read and the NPC-ahead check's, as in the step
        Assert.All(outThere.FeedThreads, t => Assert.Equal(Environment.CurrentManagedThreadId, t)); // every read of the game's objects on the game thread, none on the thinking thread

        while (!inStep.Runner.IsDone && inStep.Body.Now < 60)
        {
            inStep.Frame(thinking: null);
        }

        while (!outThere.Runner.IsDone && outThere.Body.Now < 60)
        {
            outThere.Frame(thinking);
        }

        Assert.Equal(NavRunState.Arrived, inStep.Runner.State);
        Assert.Equal(NavRunState.Arrived, outThere.Runner.State);
        Assert.Equal(inStep.Body.Calls, outThere.Body.Calls);
    }

    [Fact]
    public void A_portal_in_the_only_gap_is_named_the_same_from_the_thinking_thread_with_its_plan_without_the_list_made_there()
    {
        // A wall across the tile with one 3 m gap at y 95 to 97 and a portal in it: the plan with the kept portals fails, the plan without them goes through the gap and meets the portal, so the run is Blocked by its name.
        var wall = Flat(MovementTestKit.Block.LandBlockId).Box(90, 0, 92, 94).Box(90, 98, 92, 191);
        var portal = new KeptPortal("Gap Portal", NavPoint.At(MovementTestKit.Block.LandBlockId, 91f, 96f).Global, 0f, Outdoor: true);
        var inStep = new PlannerRig(null, thinking: null, wall) { Keep = new PortalKeepOff([portal]) };
        using var thinking = new ThinkingThread(new RecordingLogSink());
        var outThere = new PlannerRig(null, thinking, wall) { Keep = new PortalKeepOff([portal]) };

        for (var i = 0; i < 3 && !inStep.Runner.IsDone; i++)
        {
            inStep.Frame(thinking: null);
        }

        for (var i = 0; i < 3 && !outThere.Runner.IsDone; i++)
        {
            outThere.Frame(thinking);
        }

        Assert.Equal(NavRunState.Blocked, inStep.Runner.State);
        Assert.Equal(NavRunState.Blocked, outThere.Runner.State);
        Assert.Contains(NavRunner.PortalKeepOffFailure + ":Gap_Portal", inStep.Runner.FailureReason, StringComparison.Ordinal);
        Assert.Equal(inStep.Runner.FailureReason, outThere.Runner.FailureReason);
        Assert.Equal(1, outThere.Runner.ThinkingPlans);
    }

    /// <summary>One frame in the autopilot host's order: the job's game-thread part, the step unless a job computes, the hand-over after it. False when the step was held.</summary>
    private static bool Frame(S5Rig rig, ThinkingThread thinking, double waitMilliseconds = Budget)
    {
        rig.Body.Advance(S5Rig.Dt);
        thinking.Pump();
        var stepped = false;
        if (!thinking.Computing)
        {
            try
            {
                rig.Runner.Step(rig.Body.Now);
                stepped = true;
            }
            finally
            {
                thinking.Start(waitMilliseconds);
            }
        }

        rig.H.Tick(S5Rig.Dt);
        return stepped;
    }

    private static NavRunState RunFor(S5Rig rig, ThinkingThread thinking, double seconds)
    {
        var end = rig.Body.Now + seconds;
        while (rig.Body.Now < end && !rig.Runner.IsDone)
        {
            Frame(rig, thinking);
        }

        return rig.Runner.State;
    }

    private static bool Settled(ThinkingThread thinking)
    {
        thinking.Pump();
        return !thinking.Computing;
    }

    private static List<(uint Cell, Vector3 At)> Points(NavPath path) => [.. path.Waypoints.Select(w => (w.At.CellId, w.At.Origin))];

    /// <summary>The scripted body on a hand-built tile with the real outdoor planner, an NPC body feed that counts its reads, and the runner with or without the thinking thread.</summary>
    private sealed class PlannerRig : INavBodyFeed
    {
        private readonly NavBody? _npc;
        private bool _started;

        public PlannerRig(NavBody? npc, ThinkingThread? thinking, NavTile? tile = null)
        {
            _npc = npc;
            H = new ActionHarness(offline: true);
            Body = new S5KinematicBody(60f, 96.5f, heading: 90f);
            H.Api.Move.Bind(Body, false);
            Runner = new NavRunner(H.Api.Move, Body, new OutdoorPathSource(new PathPlanner(Map(tile ?? Flat(MovementTestKit.Block.LandBlockId)))), options: new NavRunnerOptions { Thinking = thinking }) { BodyFeed = this };
        }

        public ActionHarness H { get; }

        public S5KinematicBody Body { get; }

        public NavRunner Runner { get; }

        public PortalKeepOff? Keep { get; init; }

        public int FeedReads { get; private set; }

        public List<int> FeedThreads { get; } = [];

        public void Fill(Vector2 from, float maxMetres, List<NavBody> into)
        {
            FeedReads++;
            FeedThreads.Add(Environment.CurrentManagedThreadId);
            into.Clear();
            if (_npc is { } npc && Vector2.Distance(npc.Centre, from) <= maxMetres)
            {
                into.Add(npc);
            }
        }

        public void Frame(ThinkingThread? thinking)
        {
            if (!_started)
            {
                _started = true;
                Runner.KeepOff = Keep;
                Runner.Start(NavGoal.ToPoint(NavPoint.At(MovementTestKit.Block.LandBlockId, 130f, 96.5f)), Body.Now);
            }

            Body.Advance(S5Rig.Dt);
            if (thinking is null)
            {
                Runner.Step(Body.Now);
            }
            else
            {
                thinking.Pump();
                if (!thinking.Computing)
                {
                    try
                    {
                        Runner.Step(Body.Now);
                    }
                    finally
                    {
                        thinking.Start(Budget);
                    }
                }
            }

            H.Tick(S5Rig.Dt);
        }
    }
}

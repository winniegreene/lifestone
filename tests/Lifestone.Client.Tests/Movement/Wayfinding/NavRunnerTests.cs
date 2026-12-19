using System.Numerics;
using Lifestone.Client.Movement.Routes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>
/// P5a lane S5, the runner on a scripted body (<see cref="S5KinematicBody"/> bound to an offline session's <see cref="MoveIntents"/>):
/// each state, the stuck ladder rung by rung on a body that does not move, the human's key, the server's MoveTo, the intents' outcomes,
/// and keys sent only when they change.
/// </summary>
public sealed class NavRunnerTests(ITestOutputHelper output)
{
    [Fact]
    public void A_walk_retry_is_local_to_the_failed_tight_bend_and_releases_on_the_straight()
    {
        Vector3 turn = new(1, 0, 0);
        Vector3 end = new(1, 10, 0);
        Vector3[] tight = [Vector3.Zero, turn, end];
        Assert.Equal(turn, GhostPilot.ConfinedTurn(tight, Vector3.Zero));
        Assert.Null(GhostPilot.ConfinedTurn(tight, end));
        Assert.Null(GhostPilot.ConfinedTurn(tight, turn + (Vector3.UnitZ * 4)));
        Assert.Null(GhostPilot.ConfinedTurn([Vector3.Zero, turn, turn * 2], turn));
        Assert.Null(GhostPilot.ConfinedTurn([turn * -8, turn, end], turn));
        var slow = GhostPilot.CornerBrakeDistance(6f, 1.0 / 30);
        var fast = GhostPilot.CornerBrakeDistance(12f, 1.0 / 30);
        Assert.False(GhostPilot.WalkAtCorner(turn, Vector3.Zero, slow, false));
        Assert.True(GhostPilot.WalkAtCorner(turn, Vector3.Zero, fast, false));
        var boundary = turn + (Vector3.UnitY * (fast + 0.2f));
        Assert.False(GhostPilot.WalkAtCorner(turn, boundary, fast, false));
        Assert.True(GhostPilot.WalkAtCorner(turn, boundary, fast, true));
        Assert.False(GhostPilot.WalkAtCorner(turn, end, fast, true));
    }

    [Fact]
    public void A_speed_change_during_a_leg_discards_the_old_measured_top_before_the_next_turn()
    {
        var rig = new S5Rig();
        rig.Body.RunRate = 1.5f;
        rig.Runner.Start(S5Rig.To(50f, 150f), rig.Body.Now);
        rig.RunFor(2);
        Assert.Equal(6f, rig.Runner.PredictTop(), 1);
        rig.Body.RunRate = 3f;
        rig.Frame();
        Assert.Equal(12f, rig.Runner.PredictTop(), 1);
        rig.Body.RunRate = 2f;
        rig.Frame();
        Assert.Equal(8f, rig.Runner.PredictTop(), 1);
        Assert.Equal(NavRunState.Arrived, rig.RunFor(20));
        Assert.Equal(0, rig.Runner.Rungs);
    }

    [Theory]
    [InlineData(4, 5, 9)]
    [InlineData(48, 95, 96)]
    [InlineData(4, 153, null)]
    [InlineData(96, 145, null)]
    [InlineData(96, 446, null)]
    public void A_standing_plan_retries_only_when_the_next_lead_can_cover_the_observed_delay(int current, int elapsed, int? next)
    {
        Assert.Equal(next, NavRunner.LongerStandingLead(current, elapsed));
    }

    [Fact]
    public void A_doorway_within_tolerance_still_needs_a_turn_when_the_body_hits_the_jamb_head_on()
    {
        // Holtburg, leaving the shop in cell A9B30107 for A9B3010B. The 4 degree
        // heading held through two collisions half a metre short of the doorway.
        var rig = new S5Rig(180.552f, 83.322f, heading: 4f);
        var position = rig.Body.Position;
        var here = NavMap.FromCellFrame(position);
        var door = new NavPoint(here.LandblockId, new Vector3(181f, 83.9f, here.Z));
        Assert.True(NavRunner.Passes(here, position, door, NavRunner.DoorwayPassMetres));
        Assert.False(NavRunner.Passes(here, position, door, NavRunner.DoorwayPassMetres, -Vector3.UnitY));
        Assert.True(NavRunner.Passes(here, position, door, NavRunner.DoorwayPassMetres, -Vector3.UnitX));
        Assert.True(NavRunner.Passes(here, position, door, NavRunner.DoorwayPassMetres, Vector3.UnitZ));
    }

    [Fact]
    public void A_straight_run_arrives_within_the_stop_tolerance_walking_the_last_metres_and_sends_keys_only_on_change()
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        rig.Runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);

        var state = rig.RunFor(30);

        output.WriteLine($"{state}: {rig.Runner.VerdictFields()}; keys {rig.Runner.KeyChanges}, max {rig.Runner.MaxKeysPerSecond}/s; {string.Join(", ", rig.Body.Calls)}");
        Assert.Equal(NavRunState.Arrived, state);
        Assert.Null(rig.Runner.FailureReason);
        Assert.True(Vector2.Distance(rig.Body.Xy, new Vector2(50f, 80f)) <= NavGoal.DefaultStopTolerance + 0.15f, $"stopped at {rig.Body.Xy}");
        Assert.Equal(["run-key on", "forward on", "run-key off", "forward off"], rig.Body.Calls);
        Assert.Equal(1, rig.Runner.Plans);
        Assert.Equal(0, rig.Runner.Rungs);
        Assert.InRange(rig.Runner.MaxKeysPerSecond, 1, 19);
        Assert.Contains("plans=1 replans=0 rungs=0 blocked=0 corrections=none where_max_m=none", rig.Runner.VerdictFields(), StringComparison.Ordinal);
        Assert.InRange(rig.Runner.RouteMetres, 29f, 31f);
    }

    [Fact]
    public void Beyond_60_degrees_the_body_turns_in_place_first_then_runs()
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        rig.Runner.Start(S5Rig.To(50f, 20f), rig.Body.Now); // behind it

        rig.Frame();
        rig.Frame();
        Assert.Equal(["turn-right on", "run-key on"], rig.Body.Calls);
        Assert.False(rig.Body.Holds(MotionCommands.WalkForward));

        var state = rig.RunFor(30);
        Assert.Equal(NavRunState.Arrived, state);
        var forwardAt = rig.Body.Calls.IndexOf("forward on");
        Assert.True(forwardAt > 0);
        Assert.Equal(0, rig.Runner.Rungs); // a turn in place longer than the stuck time is not stuck: the clock starts when forward is pressed
        output.WriteLine(string.Join(", ", rig.Body.Calls));
    }

    [Fact]
    public void A_body_that_does_not_move_climbs_the_ladder_rung_by_rung_and_is_Blocked_after_three_plans()
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        rig.Body.Frozen = true;
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);

        var rungsSeen = new List<int>();
        while (!rig.Runner.IsDone && rig.Body.Now < 200)
        {
            var before = rig.Runner.Rungs;
            rig.Frame();
            if (rig.Runner.Rungs != before)
            {
                rungsSeen.Add(rig.Runner.Rungs);
            }
        }

        var calls = rig.Body.Calls;
        output.WriteLine($"{rig.Runner.State} at {rig.Body.Now:F1} s: {rig.Runner.FailureReason}");
        output.WriteLine(string.Join(", ", calls));
        Assert.Equal(NavRunState.Blocked, rig.Runner.State);
        Assert.Equal(12, rig.Runner.Rungs);
        Assert.Equal(Enumerable.Range(1, 12), rungsSeen);
        Assert.Equal(3, rig.Runner.Plans);
        Assert.Equal(2, rig.Runner.Replans);
        Assert.Equal(3, rig.Paths.PlanCalls);
        Assert.Equal(2, rig.Paths.ScarsSeen); // the third plan saw both scars
        Assert.Equal(2, rig.Runner.Scars.All.Count);
        Assert.Contains("stuck after 3 plans and 12 rungs; nearest no physics world to name the nearest static", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.StartsWith("run 'run' to ", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.Contains("player in cell 0x", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.Contains("blocked=1", rig.Runner.VerdictFields(), StringComparison.Ordinal);

        // Rung by rung, in order, three times: back off, sidestep left then right, a charged jump (the fourth rung replans).
        var order = new[] { "back on", "back off", "side-left on", "side-left off", "side-right on", "side-right off", "charge-jump", "jump" };
        var at = 0;
        for (var cycle = 0; cycle < 3; cycle++)
        {
            foreach (var call in order)
            {
                var next = calls.IndexOf(call, at);
                Assert.True(next >= at, $"cycle {cycle}: '{call}' after call {at}");
                at = next + 1;
            }
        }

        Assert.False(rig.Body.Holds(MotionCommands.WalkForward)); // Blocked releases every key
        Assert.False(rig.Body.HoldRun);
    }

    /// <summary>
    /// The live loop at Kryst's shore (journey-bind-101, step3-levelup.log 05:46 to 06:20 UTC; Dora's journey-bind-45 at the same cell): the body walks, is turned back off the route, replans and walks again, so every plan makes progress
    /// on its own route and the stuck clock never runs out. The run never comes nearer its goal than its first few metres, so it ends Blocked by name within <see cref="NavRunner.NoGainSeconds"/>, with every key released.
    /// </summary>
    [Fact]
    public void A_walk_that_replans_and_never_comes_nearer_its_goal_ends_Blocked_by_name_within_its_bound()
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        rig.Runner.Start(S5Rig.To(50f, 150f), rig.Body.Now);

        var pushes = 0;
        while (!rig.Runner.IsDone && rig.Body.Now < NavRunner.NoGainSeconds + 30)
        {
            rig.Frame();
            if (rig.Body.Xy.Y > 55f)
            {
                rig.Body.Xy = new Vector2(pushes++ % 2 == 0 ? 46f : 54f, 50f); // the shore turns her back, off the route, under the teleport bound
            }
        }

        output.WriteLine($"{rig.Runner.State} at {rig.Body.Now:F1} s after {pushes} pushes: {rig.Runner.FailureReason}; {rig.Runner.VerdictFields()}");
        Assert.True(pushes > 10, $"{pushes} pushes"); // the loop ran: walks, replans and walks again
        Assert.True(rig.Runner.Replans > 10, rig.Runner.VerdictFields());
        Assert.Equal(NavRunState.Blocked, rig.Runner.State);
        Assert.Contains("no-gain: ", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.InRange(rig.Body.Now, NavRunner.NoGainSeconds, NavRunner.NoGainSeconds + 1);
        Assert.False(rig.Body.Holds(MotionCommands.WalkForward));
        Assert.False(rig.Body.HoldRun);
    }

    [Fact]
    public void A_long_walk_that_keeps_coming_nearer_its_goal_is_not_ended_by_the_gain_bound()
    {
        var rig = new S5Rig(10f, 10f, heading: 0f);
        rig.Body.RunRate = 0.2f; // 0.8 m/s: the walk to the goal takes longer than the bound
        rig.Runner.Start(S5Rig.To(10f, 180f), rig.Body.Now);

        var state = rig.RunFor(NavRunner.NoGainSeconds + 60);

        output.WriteLine($"{state} at {rig.Body.Now:F1} s: {rig.Runner.FailureReason}");
        Assert.True(rig.Body.Now > NavRunner.NoGainSeconds, $"{rig.Body.Now:F1} s");
        Assert.DoesNotContain("no-gain", rig.Runner.FailureReason ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MoveForward", MotionCommands.WalkForward)]
    [InlineData("TurnLeft", MotionCommands.TurnLeft)] // the key the runner holds too: its own entry must go
    [InlineData("TurnRight", MotionCommands.TurnRight)] // the opposite key
    public void A_person_pressing_a_movement_key_interrupts_the_run_and_the_body_stops_when_the_person_lets_go(string key, uint command)
    {
        // P5a-R1: the controller's command lists are stacks (CommandList.Add never dedupes), so a runner entry left under the person's press
        // would resume as the head when the person lets go. The scripted body counts presses per command the same way.
        var rig = new S5Rig(50f, 50f, heading: 30f);
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);
        rig.Frame();
        rig.Frame();
        Assert.Equal(1, rig.Body.Depth(MotionCommands.TurnLeft));
        Assert.Equal(1, rig.Body.Depth(MotionCommands.WalkForward));
        var before = rig.Body.Calls.Count;

        rig.Body.HandleCommand(command, true); // the person's press is applied first (MovementBindings.OnInputAction), then reported
        rig.H.Api.Move.ReportHumanKey(key);
        Assert.Equal(NavRunState.Interrupted, rig.Runner.State);
        rig.Frame();
        rig.Frame();

        var after = rig.Body.Calls.Skip(before).ToList();
        output.WriteLine(string.Join(", ", after) + "; " + rig.Runner.FailureReason);
        Assert.Contains("forward off", after);
        Assert.Contains("turn-left off", after);
        Assert.Contains("run-key off", after);
        Assert.Equal(1, rig.Body.Depth(command)); // the person's entry alone: the runner's own entry for the same key is gone
        Assert.Equal(1, rig.Body.TotalDepth); // only the person's press is left
        Assert.Contains("a person pressed " + key + " (the human's key wins)", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.Equal(NavRunState.Interrupted, rig.Runner.Step(rig.Body.Now));

        rig.Body.HandleCommand(command, false); // the person lets go
        rig.Frame();
        Assert.Equal(0, rig.Body.TotalDepth);
        var rest = (rig.Body.Xy, rig.Body.Heading);
        for (var i = 0; i < 90; i++)
        {
            rig.Frame();
        }

        Assert.Equal(rest, (rig.Body.Xy, rig.Body.Heading)); // the body stands: nothing of the runner's is left held
    }

    [Fact]
    public void Dispose_releases_every_key_in_every_state_even_after_an_arrival_that_kept_its_keys()
    {
        var rig = new S5Rig(50f, 50f, options: new NavRunnerOptions { Stop = false });
        rig.Runner.Start(S5Rig.To(50f, 70f), rig.Body.Now);
        Assert.Equal(NavRunState.Arrived, rig.RunFor(30));
        rig.H.Tick(S5Rig.Dt);
        Assert.True(rig.Body.TotalDepth > 0); // a pass goal leaves the keys held

        rig.Runner.Dispose();
        rig.H.Tick(S5Rig.Dt);
        Assert.Equal(0, rig.Body.TotalDepth);

        var interrupted = new S5Rig(50f, 50f);
        interrupted.Runner.Start(S5Rig.To(50f, 90f), interrupted.Body.Now);
        interrupted.Frame();
        interrupted.Frame();
        interrupted.H.Api.Move.ReportHumanKey("MoveBackward");
        interrupted.Runner.Dispose();
        interrupted.H.Tick(S5Rig.Dt);
        Assert.Equal(0, interrupted.Body.TotalDepth);
    }

    [Fact]
    public void While_the_server_drives_the_player_the_runner_yields_and_presses_nothing_then_runs_on()
    {
        var rig = new S5Rig(50f, 50f);
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);
        rig.RunFor(1);
        Assert.Equal(NavRunState.Running, rig.Runner.State);

        rig.Body.ServerDriving = true;
        Assert.Equal(NavRunState.Yielding, rig.Frame());
        rig.Frame();
        var released = rig.Body.Calls.Count;
        Assert.False(rig.Body.Holds(MotionCommands.WalkForward));
        for (var i = 0; i < 90; i++)
        {
            Assert.Equal(NavRunState.Yielding, rig.Frame());
        }

        Assert.Equal(released, rig.Body.Calls.Count); // nothing pressed while ACE's MoveTo runs

        rig.Body.ServerDriving = false;
        Assert.Equal(NavRunState.Arrived, rig.RunFor(30));
        Assert.Equal(0, rig.Runner.Rungs);
    }

    public static TheoryData<string> Outcomes => new() { "DryRun", "Refused", "Cancelled", "NotImplemented" };

    [Theory]
    [MemberData(nameof(Outcomes))]
    public void An_intent_not_taken_ends_the_run_Blocked_naming_the_outcome(string outcome)
    {
        var rig = new S5Rig(50f, 50f);
        switch (outcome)
        {
            case "DryRun":
                rig.H.Api.DryRun = true;
                break;
            case "Refused":
                rig.H.Api.KillSwitch = true;
                break;
            case "NotImplemented":
                rig.H.Api.Move.Unbind();
                break;
        }

        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);
        rig.Body.Advance(S5Rig.Dt);
        rig.Runner.Step(rig.Body.Now); // the keys are queued
        if (outcome == "Cancelled")
        {
            rig.H.Api.KillSwitch = true; // the queued keys are withdrawn
        }

        var state = rig.RunFor(2);

        output.WriteLine(rig.Runner.FailureReason);
        Assert.Equal(NavRunState.Blocked, state);
        Assert.Contains("ended " + outcome, rig.Runner.FailureReason, StringComparison.Ordinal);
    }

    [Fact]
    public void Pause_releases_the_keys_and_keeps_the_route_and_Resume_replans_when_three_metres_off()
    {
        var rig = new S5Rig(50f, 50f);
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);
        rig.RunFor(1);
        var route = rig.Runner.Path;

        rig.Runner.Pause();
        Assert.Equal(NavRunState.Waiting, rig.Runner.State);
        rig.Frame();
        Assert.False(rig.Body.Holds(MotionCommands.WalkForward));
        rig.Body.Xy += new Vector2(15f, 0f); // a station moved the player aside (over 10 m: not a failure while paused)
        for (var i = 0; i < 60; i++)
        {
            Assert.Equal(NavRunState.Waiting, rig.Frame());
        }

        Assert.Same(route, rig.Runner.Path);
        rig.Runner.Resume(rig.Body.Now);
        rig.Frame();
        Assert.Equal(1, rig.Runner.Replans);
        Assert.Equal(NavRunState.Arrived, rig.RunFor(30));
    }

    [Fact]
    public void A_cancelled_run_writes_its_end_line_once_and_a_resumed_one_ends_again()
    {
        var log = new RecordingLogSink();
        var rig = new S5Rig(50f, 50f, log: log);
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);
        rig.RunFor(1);

        rig.Runner.Cancel("the leg was cancelled");
        Assert.Equal(NavRunState.Waiting, rig.Runner.State);
        rig.Frame();
        Assert.False(rig.Body.Holds(MotionCommands.WalkForward));
        rig.Runner.Cancel("the leg was cancelled"); // a second cancel, and a pause before one, write nothing more
        var line = Assert.Single(log.Lines, l => l.Contains("run ended Cancelled", StringComparison.Ordinal));
        Assert.Contains("the leg was cancelled", line, StringComparison.Ordinal);
        Assert.Contains("turn_reversals=", line, StringComparison.Ordinal); // the steering counters, as on any end line
        Assert.Contains("moved_m=", line, StringComparison.Ordinal);

        rig.Runner.Resume(rig.Body.Now);
        Assert.Equal(NavRunState.Arrived, rig.RunFor(30));
        Assert.Single(log.Lines, l => l.Contains("run ended Arrived", StringComparison.Ordinal));

        rig.Runner.Dispose(); // an ended run is not cancelled by its disposal
        Assert.Single(log.Lines, l => l.Contains("run ended Cancelled", StringComparison.Ordinal));
    }

    [Fact]
    public void A_run_paused_and_then_dropped_writes_its_end_line()
    {
        var log = new RecordingLogSink();
        var rig = new S5Rig(50f, 50f, log: log);
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);
        rig.RunFor(1);
        rig.Runner.Pause();
        rig.Runner.Dispose();
        var line = Assert.Single(log.Lines, l => l.Contains("run ended Cancelled", StringComparison.Ordinal));
        Assert.Contains("the run was dropped before it ended", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Resume_after_the_player_was_moved_during_Pause_replans_and_does_not_fail()
    {
        // P5a-R3: a station pauses, recalls the player (more than 10 m), and resumes without a Step in between.
        var rig = new S5Rig(20f, 20f);
        rig.Runner.Start(S5Rig.To(20f, 100f), rig.Body.Now);
        rig.RunFor(1);
        rig.Runner.Pause();
        rig.Frame();
        rig.Body.Xy += new Vector2(60f, 0f);

        rig.Runner.Resume(rig.Body.Now);
        Assert.Equal(NavRunState.Running, rig.Frame());
        Assert.Equal(NavRunState.Running, rig.Runner.State);
        Assert.Equal(NavRunState.Arrived, rig.RunFor(30));
        Assert.Equal(1, rig.Runner.Replans);
    }

    [Fact]
    public void A_horizon_wait_that_never_ends_is_Blocked_naming_the_landblock()
    {
        // P5a-R2: the next tiles never attach.
        var rig = new S5Rig(50f, 50f);
        var map = S2TileKit.Map(S2TileKit.Flat(MovementTestKit.Block.LandBlockId & 0xFFFF0000u));
        rig.Paths.Map = map;
        rig.Paths.HorizonAt = new Vector2(50f, 70f);
        rig.Runner.Start(S5Rig.To(50f, 120f), rig.Body.Now);

        var state = rig.RunFor(NavRunner.HorizonWaitSeconds + 20);

        output.WriteLine(rig.Runner.FailureReason);
        Assert.Equal(NavRunState.Blocked, state);
        Assert.Contains("horizon:landblock 0x", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.Contains("not attached within", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.InRange(rig.Body.Now, NavRunner.HorizonWaitSeconds, NavRunner.HorizonWaitSeconds + 10);
        Assert.Equal(0, rig.Body.TotalDepth);
    }

    [Fact]
    public void A_jump_of_over_ten_metres_in_one_step_fails_the_run()
    {
        var rig = new S5Rig(50f, 50f);
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);
        rig.RunFor(0.5);
        rig.Body.Xy += new Vector2(0f, 12f);

        Assert.Equal(NavRunState.Failed, rig.Frame());
        Assert.Contains("in one step (a teleport or a server correction)", rig.Runner.FailureReason, StringComparison.Ordinal);
    }

    [Fact]
    public void No_path_is_Blocked_with_the_planners_reason()
    {
        var rig = new S5Rig(50f, 50f);
        rig.Paths.FailWith = "no-path";
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);

        Assert.Equal(NavRunState.Blocked, rig.Frame());
        Assert.Contains("no path: no-path", rig.Runner.FailureReason, StringComparison.Ordinal);
    }

    /// <summary>
    /// M6 7 N (the live round 1c, <c>no path: no-path</c> 168 ms after the hop into the island): the streamer's kept corridor landblock left the goal's tile attached alone beside the ring round the body. m6-long-walk-horizon (sprint run 10,
    /// 2026-11-21 09:05:16 UTC: the same shape 1,505 m from the Holding's entry, the goal's 0xEA7B attached and four tiles between missing, failed in 0.3 s): the planner plans the horizon it plans for a goal off the map, on the edge the body
    /// reaches toward the goal, and names the tiles between (<see cref="NavPlanResult.HorizonNote"/>). With no goal tile the same map plans the same horizon; with the tile between it, the whole way.
    /// </summary>
    [Fact]
    public void A_goal_tile_attached_alone_plans_a_horizon_toward_it_until_the_tile_between_comes()
    {
        var (here, between, ground) = Blocks();
        var from = NavPoint.At(here, 50.5f, 50.5f);
        var goal = NavGoal.ToPoint(NavPoint.At(ground, 50.5f, 50.5f));

        var off = new PathPlanner(S2TileKit.Map(S2TileKit.Flat(here))).Plan(from, goal);
        Assert.Equal(NavStatus.Horizon, off.Status);
        Assert.Null(off.HorizonNote); // the goal's own tile is missing: the old rule's horizon, no cut-off goal
        var lone = S2TileKit.Map(S2TileKit.Flat(here), S2TileKit.Flat(ground));
        var cut = new PathPlanner(lone).Plan(from, goal);
        Assert.Equal(NavStatus.Horizon, cut.Status); // master: NoPath "no-path"
        Assert.NotNull(cut.Route);
        Assert.Equal(here, cut.HorizonPoint!.Value.Normalized().LandblockId & 0xFFFF0000u); // the horizon stands on the body's own tile
        Assert.InRange(cut.HorizonPoint.Value.Normalized().Local.X, 190f, 192f); // on its edge toward the goal
        Assert.Equal(off.HorizonPoint!.Value.Global, cut.HorizonPoint.Value.Global); // the same point the goal off the map gives
        Assert.Contains("0x" + (between >> 16).ToString("X4", System.Globalization.CultureInfo.InvariantCulture) + " between are missing", cut.HorizonNote, StringComparison.Ordinal);
        Assert.Equal([between], NavRunner.MissingTiles(lone, from.Global, goal.Point.Global));
        lone.Attach(S2TileKit.Flat(between));
        Assert.Equal(NavStatus.Found, new PathPlanner(lone).Plan(from, goal).Status);
        Assert.Empty(NavRunner.MissingTiles(lone, from.Global, goal.Point.Global));
    }

    /// <summary>
    /// m6-long-walk-horizon: the rule is for a way not on the map yet, not for a goal walled off on the tiles that are there: a goal whose tile is attached and joined, inside a closed ring of blocked nodes with every tile between attached, is
    /// still <c>no-path</c> (no horizon is planned toward it).
    /// </summary>
    [Fact]
    public void A_goal_walled_off_on_attached_tiles_is_still_no_path()
    {
        var (here, between, ground) = Blocks();
        var walled = S2TileKit.Flat(ground).Box(40, 40, 60, 40).Box(40, 60, 60, 60).Box(40, 40, 40, 60).Box(60, 40, 60, 60); // a closed ring of statics round the goal
        var map = S2TileKit.Map(S2TileKit.Flat(here), S2TileKit.Flat(between), walled);
        var plan = new PathPlanner(map).Plan(NavPoint.At(here, 50.5f, 50.5f), NavGoal.ToPoint(NavPoint.At(ground, 50.5f, 50.5f)));

        Assert.Equal((NavStatus.NoPath, "no-path"), (plan.Status, plan.Reason));
        Assert.Null(plan.HorizonNote);
    }

    /// <summary>
    /// m6-long-walk-horizon, the runner over the real planner (the run 10 shape): the goal's tile attached alone two landblocks east, the tile between missing. The run plans a horizon and runs toward it at once: no tile wait, the body moves,
    /// and the plan's map line names the attached landblocks, the goal's tile attached and the tile missing on the line. On master the plan fails <c>no-path</c> and the body stands in the tile wait.
    /// </summary>
    [Fact]
    public void The_run_to_a_goal_tile_attached_alone_runs_toward_its_horizon_and_logs_the_plans_map()
    {
        var (here, between, ground) = Blocks();
        var map = S2TileKit.Map(S2TileKit.Flat(here), S2TileKit.Flat(ground));
        var h = new Lifestone.Client.Tests.Session.ActionHarness(offline: true);
        var body = new S5KinematicBody(50f, 50f, 0f);
        h.Api.Move.Bind(body, false);
        var runner = new NavRunner(h.Api.Move, body, new OutdoorPathSource(new PathPlanner(map)), log: h.Log);
        runner.Start(NavGoal.ToPoint(NavPoint.At(ground, 50f, 50f)), body.Now);
        var end = body.Now + 2.0;
        while (body.Now < end && !runner.IsDone)
        {
            body.Advance(S5Rig.Dt);
            runner.Step(body.Now);
            h.Tick(S5Rig.Dt);
        }

        Assert.Equal(NavRunState.Running, runner.State);
        Assert.Equal(0, runner.TileWaits); // master: 1, the body standing
        Assert.Equal(NavPathStatus.Horizon, runner.Path!.Status);
        Assert.True(body.TotalDepth > 0, "the body runs toward the horizon");
        var line = Assert.Single(h.Log.Lines, l => l.Contains("the plan's map", StringComparison.Ordinal));
        var hex = (uint id) => "0x" + (id >> 16).ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("attached=2", line, StringComparison.Ordinal);
        Assert.Contains(hex(here) + " " + hex(ground), line, StringComparison.Ordinal);
        Assert.Contains("goal_tile=attached", line, StringComparison.Ordinal);
        Assert.Contains("missing_on_line=" + hex(between), line, StringComparison.Ordinal);
        Assert.Contains("between are missing", line, StringComparison.Ordinal);
    }

    /// <summary>M6 7 N: a plan that fails <c>no-path</c> with a tile missing on the way waits, keys released, one wait and no plan a frame; the map's change plans again and the run goes on.</summary>
    [Fact]
    public void A_no_path_with_a_tile_missing_waits_for_the_tile_and_plans_again()
    {
        var (rig, map, between) = LoneGoal();

        Assert.Equal(NavRunState.Running, rig.RunFor(1.0));
        Assert.Equal((1, 1, 0), (rig.Paths.PlanCalls, rig.Runner.TileWaits, rig.Body.TotalDepth));
        Assert.Null(rig.Runner.Path);

        map.Attach(S2TileKit.Flat(between));
        rig.Paths.FailWith = null;
        Assert.Equal(NavRunState.Running, rig.Frame());
        Assert.Equal((2, 1), (rig.Paths.PlanCalls, rig.Runner.Replans));
        Assert.NotNull(rig.Runner.Path);

        Assert.Equal(NavRunState.Running, rig.RunFor(1.0));
        Assert.True(rig.Body.TotalDepth > 0, "the body runs on");
        Assert.Equal(1, rig.Runner.TileWaits);
    }

    /// <summary>M6 7 N: a genuine no-path stays a failure: the tiles never come: Blocked at the bound, the reason the planner's, the tiles named.</summary>
    [Fact]
    public void A_no_path_whose_tiles_never_come_is_Blocked_at_the_bound_naming_them()
    {
        var (rig, _, between) = LoneGoal();

        var state = rig.RunFor(NavRunner.HorizonWaitSeconds + 10);

        output.WriteLine(rig.Runner.FailureReason);
        Assert.Equal(NavRunState.Blocked, state);
        Assert.Contains("no path: no-path; the tiles 0x" + (between >> 16).ToString("X4", System.Globalization.CultureInfo.InvariantCulture) + " between the body and the goal were not attached within 30 s", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.InRange(rig.Body.Now, NavRunner.HorizonWaitSeconds, NavRunner.HorizonWaitSeconds + 1);
        Assert.Equal(2, rig.Paths.PlanCalls); // the first plan and the one at the bound: nothing changed between
        Assert.Equal(0, rig.Body.TotalDepth);
    }

    /// <summary>M6 7 N: the tiles came and the plan still fails: a genuine no-path, at once, with no wait for the bound.</summary>
    [Fact]
    public void A_no_path_with_every_tile_attached_ends_the_wait_at_once()
    {
        var (rig, map, between) = LoneGoal();
        rig.RunFor(1.0);

        map.Attach(S2TileKit.Flat(between));

        Assert.Equal(NavRunState.Blocked, rig.Frame());
        Assert.Contains("no path: no-path", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.DoesNotContain("not attached within", rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.InRange(rig.Body.Now, 1.0, 2.0);
    }

    /// <summary>M6 7 N: with every tile on the way attached a no-path never waits (today's reading).</summary>
    [Fact]
    public void A_no_path_with_no_tile_missing_is_Blocked_on_the_first_frame()
    {
        var rig = new S5Rig(50f, 50f);
        rig.Paths.Map = S2TileKit.Map(S2TileKit.Flat(MovementTestKit.Block.LandBlockId & 0xFFFF0000u));
        rig.Paths.FailWith = "no-path";
        rig.Runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);

        Assert.Equal(NavRunState.Blocked, rig.Frame());
        Assert.Equal(0, rig.Runner.TileWaits);
    }

    /// <summary>M6 7 N: the wait is <c>no-path</c>'s and <c>no-horizon</c>'s: another failure with a tile missing means something else and fails at once, by its own name.</summary>
    [Theory]
    [InlineData("no-tile:0xA9B30000: the start room's landblock has no tile")]
    [InlineData("start-not-attached")]
    [InlineData("goal-blocked")]
    [InlineData("indoor-start-unreachable:0xA9B40141")]
    public void Another_failure_with_a_tile_missing_does_not_wait(string reason)
    {
        var (rig, _, _) = LoneGoal();
        rig.Paths.FailWith = reason;

        Assert.Equal(NavRunState.Blocked, rig.Frame());
        Assert.Contains("no path: " + reason, rig.Runner.FailureReason, StringComparison.Ordinal);
        Assert.Equal(0, rig.Runner.TileWaits);
    }

    /// <summary>M6 7 N: <c>no-horizon</c> (no open edge the body reaches yet) waits as <c>no-path</c> does.</summary>
    [Fact]
    public void No_horizon_with_a_tile_missing_waits_too()
    {
        var (rig, _, _) = LoneGoal();
        rig.Paths.FailWith = "no-horizon";

        Assert.Equal(NavRunState.Running, rig.RunFor(0.5));
        Assert.Equal(1, rig.Runner.TileWaits);
    }

    /// <summary>M6 7 N: a replan under a running body has the same rule (the corridor's goal tile can attach before the tile between): the keys go up, the route is dropped, and the map's change plans the run on.</summary>
    [Fact]
    public void A_replan_that_fails_with_a_tile_missing_stands_the_body_and_plans_on()
    {
        var (rig, map, between) = LoneGoal();
        rig.Paths.FailWith = null;
        Assert.Equal(NavRunState.Running, rig.RunFor(1.0));
        Assert.True(rig.Body.TotalDepth > 0);

        rig.Paths.FailWith = "no-path";
        rig.Body.Xy += new Vector2(0f, NavRunner.OffRouteMetres + 1f);
        Assert.Equal(NavRunState.Running, rig.RunFor(0.5));
        Assert.Equal((1, 0), (rig.Runner.TileWaits, rig.Body.TotalDepth));
        Assert.Null(rig.Runner.Path);

        map.Attach(S2TileKit.Flat(between));
        rig.Paths.FailWith = null;
        Assert.Equal(NavRunState.Running, rig.RunFor(0.5));
        Assert.NotNull(rig.Runner.Path);
        Assert.True(rig.Body.TotalDepth > 0);
    }

    /// <summary>M6 7 N: the wait begins again for a resumed run: the time a station held the run is not the tiles' bound.</summary>
    [Fact]
    public void A_pause_does_not_spend_the_tile_wait()
    {
        var (rig, _, _) = LoneGoal();
        rig.RunFor(1.0);
        rig.Runner.Pause();
        rig.Body.Advance(NavRunner.HorizonWaitSeconds + 5);
        rig.Runner.Resume(rig.Body.Now);

        Assert.Equal(NavRunState.Running, rig.RunFor(1.0));
        Assert.Equal(2, rig.Runner.TileWaits);
    }

    /// <summary>The body's landblock, the next one east and the one after it (the goal's).</summary>
    private static (uint Here, uint Between, uint Ground) Blocks()
    {
        var here = MovementTestKit.Block.LandBlockId & 0xFFFF0000u;
        return (here, here + 0x01000000u, here + 0x02000000u);
    }

    /// <summary>A rig whose goal's tile is attached alone, one landblock past the body's, the source failing <c>no-path</c>, the run started.</summary>
    private static (S5Rig Rig, NavMap Map, uint Between) LoneGoal()
    {
        var (here, between, ground) = Blocks();
        var rig = new S5Rig(50f, 50f);
        var map = S2TileKit.Map(S2TileKit.Flat(here), S2TileKit.Flat(ground));
        rig.Paths.Map = map;
        rig.Paths.FailWith = "no-path";
        rig.Runner.Start(NavGoal.ToPoint(NavPoint.At(ground, 50f, 50f)), rig.Body.Now);
        return (rig, map, between);
    }

    [Fact]
    public void An_object_goal_arrives_within_range_and_without_physics_its_sight_is_a_loud_todo()
    {
        var plain = new S5Rig(50f, 50f);
        plain.Runner.Start(NavGoal.ToObject(0x80000001, NavPoint.At(MovementTestKit.Block.LandBlockId, 50f, 90f), range: 10f, needSight: false), plain.Body.Now);
        Assert.Equal(NavRunState.Arrived, plain.RunFor(30));
        Assert.InRange(plain.Body.Xy.Y, 79.5f, 80.5f);

        var sight = new S5Rig(50f, 50f);
        sight.Runner.Start(NavGoal.ToObject(0x80000001, NavPoint.At(MovementTestKit.Block.LandBlockId, 50f, 90f), range: 10f, needSight: true), sight.Body.Now);
        Assert.Equal(NavRunState.ArrivedWithoutSight, sight.RunFor(30));
        Assert.Contains("TODO(nav-sight-no-physics)", sight.Runner.FailureReason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pass_goal_arrives_within_its_pass_tolerance_and_keeps_the_keys()
    {
        var rig = new S5Rig(50f, 50f, options: new NavRunnerOptions { Stop = false });
        rig.Runner.Start(S5Rig.To(50f, 70f), rig.Body.Now);

        Assert.Equal(NavRunState.Arrived, rig.RunFor(30));
        Assert.True(rig.Body.Holds(MotionCommands.WalkForward));
        Assert.True(Vector2.Distance(rig.Body.Xy, new Vector2(50f, 70f)) <= NavGoal.DefaultPassTolerance);
        Assert.DoesNotContain("run-key off", rig.Body.Calls); // no walking near a pass goal
    }

    [Fact]
    public void A_horizon_route_stands_at_its_end_and_plans_to_the_real_goal_once_the_map_changes()
    {
        var rig = new S5Rig(50f, 50f);
        var map = S2TileKit.Map(S2TileKit.Flat(MovementTestKit.Block.LandBlockId & 0xFFFF0000u));
        rig.Paths.Map = map;
        rig.Paths.HorizonAt = new Vector2(50f, 70f);
        rig.Paths.HorizonUntilVersion = map.Version + 1;
        rig.Runner.Start(S5Rig.To(50f, 120f), rig.Body.Now);

        rig.RunFor(10);
        Assert.Equal(NavRunState.Running, rig.Runner.State);
        Assert.Equal(NavPathStatus.Horizon, rig.Runner.Path!.Status);
        Assert.InRange(rig.Body.Xy.Y, 68.5f, 70.5f);
        Assert.False(rig.Body.Holds(MotionCommands.WalkForward)); // standing at the horizon, no rung
        Assert.Equal(0, rig.Runner.Rungs);

        map.Attach(S2TileKit.Flat(S2TileKit.Block(0x40, 0x41)));
        Assert.Equal(NavRunState.Arrived, rig.RunFor(30));
        Assert.Equal(2, rig.Runner.Plans);
        Assert.Equal(1, rig.Runner.Replans);
        Assert.Equal(0, rig.Runner.Rungs);
    }

    [Fact]
    public void The_audit_counts_the_runners_plans_replans_and_rungs()
    {
        var rig = new S5Rig(50f, 50f);
        rig.Body.Frozen = true;
        using var audit = new MovementAudit(new RecordingMovementSink(), rig.H.R.Bus, () => rig.Body.Now, "s5-ladder");
        var runner = new NavRunner(rig.H.Api.Move, rig.Body, rig.Paths, audit: audit);
        runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);
        while (!runner.IsDone && rig.Body.Now < 200)
        {
            rig.Body.Advance(S5Rig.Dt);
            runner.Step(rig.Body.Now);
            rig.H.Tick(S5Rig.Dt);
        }

        Assert.Equal(3, audit.Plans);
        Assert.Equal(2, audit.Replans);
        Assert.Equal(12, audit.LadderRungs);
        Assert.Equal((3, 2, 12), (audit.Summary.Plans, audit.Summary.Replans, audit.Summary.LadderRungs));
        Assert.Equal("movement route=s5-ladder laps=0 corrections=0 where_max_m=none result=FAIL", audit.SummaryLine()); // the verdict line unchanged
        Assert.Contains("corrections=0 where_max_m=none", runner.VerdictFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_route_of_one_waypoint_steers_at_the_goal_and_arrives_without_indexing_past_the_list()
    {
        // m5-nav-one-waypoint: the start and the goal snapped to one lattice point leave one waypoint, and Steer used to index waypoints[1] every frame.
        var rig = new S5Rig(50f, 50f);
        var paths = new OneWaypointPaths(count: 1);
        using var runner = new NavRunner(rig.H.Api.Move, rig.Body, paths);
        runner.Start(S5Rig.To(50f, 53f), rig.Body.Now);

        var state = runner.State;
        while (!runner.IsDone && rig.Body.Now < 20)
        {
            rig.Body.Advance(S5Rig.Dt);
            state = runner.Step(rig.Body.Now);
            rig.H.Tick(S5Rig.Dt);
        }

        output.WriteLine($"{state}: {runner.VerdictFields()}; {string.Join(", ", rig.Body.Calls)}");
        Assert.Equal(NavRunState.Arrived, state);
        Assert.Null(runner.FailureReason);
        Assert.Equal(1, paths.PlanCalls);
        Assert.True(Vector2.Distance(rig.Body.Xy, new Vector2(50f, 53f)) <= NavGoal.DefaultStopTolerance + 0.15f, $"stopped at {rig.Body.Xy}");
        Assert.Equal(0, runner.Rungs);
    }

    [Fact]
    public void A_route_of_zero_waypoints_is_Blocked_naming_the_empty_path_and_does_not_throw()
    {
        var rig = new S5Rig(50f, 50f);
        using var runner = new NavRunner(rig.H.Api.Move, rig.Body, new OneWaypointPaths(count: 0));
        runner.Start(S5Rig.To(50f, 90f), rig.Body.Now);

        rig.Body.Advance(S5Rig.Dt);
        var state = runner.Step(rig.Body.Now);

        Assert.Equal(NavRunState.Blocked, state);
        Assert.Contains("no path: empty-path", runner.FailureReason, StringComparison.Ordinal);
        Assert.Contains("no waypoints", runner.FailureReason, StringComparison.Ordinal);
    }

    // M5 item 5, d1: doors on the routes. The scripted body walks north from (50, 50); a door stands in a doorway at y 65 (the crossing is given, the unit rig has no tile and no rooms).
    private const float DoorY = 65f;

    /// <summary>A door across the walk north; it faces south, toward her (ACE's front quadrant), so a lock bars her (a locked door used from behind opens: <see cref="DoorCrossings.Behind"/>).</summary>
    private static ScriptedDoors DoorAhead(S5Rig rig, bool open = false, bool? locked = null, bool unusable = false)
    {
        var block = MovementTestKit.Block.LandBlockId;
        var facingHer = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI);
        var door = new NavDoor(0x7A000001, new CellFrame(block | 0x29, new AcFrame(new Vector3(50f, DoorY, 0f), facingHer)), 1f, open, locked, unusable);
        var doors = new ScriptedDoors { FixedCrossings = d => [new DoorCrossing(d[0], block, block | 0x29, new Vector3(50f, DoorY, 0f), new Vector2(0f, 1f), null, 0f)] }.With(door);
        doors.Where = () => rig.Body.Position;
        return doors;
    }

    private static NavRunState RunDoors(S5Rig rig, NavRunner runner, ScriptedDoors doors, double seconds)
    {
        var end = rig.Body.Now + seconds;
        while (rig.Body.Now < end && !runner.IsDone)
        {
            rig.Body.Advance(S5Rig.Dt);
            doors.Now = rig.Body.Now;
            runner.Step(rig.Body.Now);
            rig.H.Tick(S5Rig.Dt);
        }

        return runner.State;
    }

    [Fact]
    public void A_closed_door_on_the_route_stops_the_body_before_the_doorway_uses_it_waits_for_it_to_open_and_runs_on()
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        var doors = DoorAhead(rig);
        var log = new RecordingLogSink();
        using var runner = new NavRunner(rig.H.Api.Move, rig.Body, rig.Paths, log: log) { Doors = doors };
        runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);

        var state = RunDoors(rig, runner, doors, 40);

        output.WriteLine($"{state}: {runner.VerdictFields()}; used at y {doors.UsedAt.Select(p => p.Origin.Y).FirstOrDefault():F2}; {string.Join(", ", rig.Body.Calls)}");
        Assert.Equal(NavRunState.Arrived, state);
        Assert.Equal([0x7A000001u], doors.Used);
        Assert.InRange(doors.UsedAt[0].Origin.Y, DoorY - runner.Options.DoorStandOffMetres - 0.6f, DoorY - runner.Options.DoorStandOffMetres + 0.3f); // stopped a metre before the doorway
        Assert.False(rig.Body.Holds(MotionCommands.WalkForward));
        Assert.InRange(rig.Body.Xy.Y, 79f, 80.7f); // and walked on through to the goal
        Assert.Equal(1, runner.DoorUses);
        Assert.Equal(1, runner.DoorsOpened);
        Assert.Equal(0, runner.Rungs); // the wait at the door is not a stall
        Assert.Contains(log.Lines, l => l.Contains("stopped at a closed door: using it", StringComparison.Ordinal) && l.Contains("purpose=door", StringComparison.Ordinal));
        Assert.Contains("door_steps=1 door_uses=1 doors_opened=1 doors_found_open=0", runner.VerdictFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_door_that_does_not_open_ends_the_leg_Blocked_door_closed_timeout_after_one_more_use_and_the_body_never_crosses()
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        var doors = DoorAhead(rig);
        doors.NeverOpens = true;
        using var runner = new NavRunner(rig.H.Api.Move, rig.Body, rig.Paths) { Doors = doors };
        runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);

        var state = RunDoors(rig, runner, doors, 40);

        Assert.Equal(NavRunState.Blocked, state);
        Assert.Contains("door-closed-timeout: door 0x7A000001 did not open within 5.0 s of 2 Use(s)", runner.FailureReason, StringComparison.Ordinal);
        Assert.Equal(2, doors.Used.Count);
        Assert.InRange(doors.UsedAtSeconds[1] - doors.UsedAtSeconds[0], runner.Options.DoorRetrySeconds, runner.Options.DoorRetrySeconds + 0.1);
        Assert.True(rig.Body.Xy.Y < DoorY, $"stopped at {rig.Body.Xy}");
        Assert.InRange(rig.Body.Now, runner.Options.DoorOpenSeconds, runner.Options.DoorOpenSeconds + 6.0);
    }

    [Fact]
    public void An_open_door_is_run_through_without_a_use_and_a_run_without_a_door_feed_ignores_doors()
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        var doors = DoorAhead(rig, open: true);
        using var runner = new NavRunner(rig.H.Api.Move, rig.Body, rig.Paths) { Doors = doors };
        runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);

        Assert.Equal(NavRunState.Arrived, RunDoors(rig, runner, doors, 40));
        Assert.Empty(doors.Used);
        Assert.Equal(1, runner.DoorsFoundOpen);
        Assert.Equal(0, runner.DoorUses);
        Assert.Single(runner.DoorSteps);

        var plain = new S5Rig(50f, 50f, heading: 0f);
        plain.Runner.Start(S5Rig.To(50f, 80f), plain.Body.Now);
        Assert.Equal(NavRunState.Arrived, plain.RunFor(40));
        Assert.Empty(plain.Runner.DoorSteps);
        Assert.DoesNotContain("door_steps", plain.Runner.VerdictFields(), StringComparison.Ordinal); // a run with no feed prints today's fields
    }

    [Fact]
    public void A_door_that_closes_again_mid_crossing_is_used_once_more_and_the_second_closing_is_the_named_failure()
    {
        var once = new S5Rig(50f, 50f, heading: 0f);
        var doors = DoorAhead(once);
        doors.CloseWhen = (_, _) => once.Body.Xy.Y >= DoorY - 0.4f;
        doors.MaxCloses = 1;
        using var runner = new NavRunner(once.H.Api.Move, once.Body, once.Paths) { Doors = doors };
        runner.Start(S5Rig.To(50f, 80f), once.Body.Now);
        Assert.Equal(NavRunState.Arrived, RunDoors(once, runner, doors, 60));
        Assert.Equal(2, runner.DoorUses); // the first open, and the one more after it closed again
        Assert.Equal(2, runner.DoorsOpened);

        var twice = new S5Rig(50f, 50f, heading: 0f);
        var shutting = DoorAhead(twice);
        shutting.CloseWhen = (_, _) => twice.Body.Xy.Y >= DoorY - 0.4f;
        using var failing = new NavRunner(twice.H.Api.Move, twice.Body, twice.Paths) { Doors = shutting };
        failing.Start(S5Rig.To(50f, 80f), twice.Body.Now);
        Assert.Equal(NavRunState.Blocked, RunDoors(twice, failing, shutting, 60));
        Assert.Contains("door-closed-timeout", failing.FailureReason, StringComparison.Ordinal);
        Assert.Contains("closed again before the body was through, twice", failing.FailureReason, StringComparison.Ordinal);
        Assert.Equal(2, shutting.Used.Count);
    }

    [Fact]
    public void A_door_the_server_says_is_locked_blocks_the_plan_outright_named_and_a_refused_use_ends_the_leg_named()
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        var locked = DoorAhead(rig, locked: true);
        using var runner = new NavRunner(rig.H.Api.Move, rig.Body, rig.Paths) { Doors = locked };
        runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);

        Assert.Equal(NavRunState.Blocked, RunDoors(rig, runner, locked, 10));
        Assert.Contains("door-locked: the route crosses the closed door 0x7A000001", runner.FailureReason, StringComparison.Ordinal);
        Assert.Empty(locked.Used);
        Assert.Equal(50f, rig.Body.Xy.Y, 0.01f); // it never moved

        // A Use the kill switch or the dry run refuses is no wait: the leg ends at once, naming the outcome.
        var dry = new S5Rig(50f, 50f, heading: 0f);
        var doors = DoorAhead(dry);
        doors.UseOutcome = ActionOutcomeKind.DryRun;
        using var refused = new NavRunner(dry.H.Api.Move, dry.Body, dry.Paths) { Doors = doors };
        refused.Start(S5Rig.To(50f, 80f), dry.Body.Now);
        Assert.Equal(NavRunState.Blocked, RunDoors(dry, refused, doors, 40));
        Assert.Contains("door-use-refused", refused.FailureReason, StringComparison.Ordinal);
        Assert.Contains("DryRun", refused.FailureReason, StringComparison.Ordinal);
        Assert.Single(doors.Used);
    }

    /// <summary>
    /// M6 4 w6a, <c>TODO(door-lever)</c>: a shut door whose CreateObject says it cannot be used (Usable No: Fort Tethana's gate door 0x72581042, "This door cannot be activated from here.",
    /// opened only by its lever) is never Used: the plan that crosses it ends Blocked <c>door-lever</c> naming the door, and so does the stop before one that turned unusable after the plan.
    /// The same door open is walked through.
    /// </summary>
    [Fact]
    public void A_door_that_cannot_be_used_is_never_used_and_the_walk_stops_named_door_lever()
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        var lever = DoorAhead(rig, unusable: true);
        using var runner = new NavRunner(rig.H.Api.Move, rig.Body, rig.Paths) { Doors = lever };
        runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);
        Assert.Equal(NavRunState.Blocked, RunDoors(rig, runner, lever, 10));
        Assert.Contains("door-lever: the route crosses the closed door 0x7A000001", runner.FailureReason, StringComparison.Ordinal);
        Assert.Contains("TODO(door-lever)", runner.FailureReason, StringComparison.Ordinal);
        Assert.Empty(lever.Used);
        Assert.Equal(50f, rig.Body.Xy.Y, 0.01f); // it never moved

        // Usable when planned, unusable by the time the body stands at the stop: the check before the act stops it there, unused.
        var late = new S5Rig(50f, 50f, heading: 0f);
        var turning = DoorAhead(late);
        using var stopping = new NavRunner(late.H.Api.Move, late.Body, late.Paths) { Doors = turning };
        stopping.Start(S5Rig.To(50f, 80f), late.Body.Now);
        var end = late.Body.Now + 40;
        var turned = false;
        while (late.Body.Now < end && !stopping.IsDone)
        {
            if (!turned && late.Body.Xy.Y > 55f)
            {
                turning.With(new NavDoor(0x7A000001, new CellFrame(MovementTestKit.Block.LandBlockId | 0x29, new AcFrame(new Vector3(50f, DoorY, 0f), Quaternion.Identity)), 1f, false, null, Unusable: true));
                turned = true;
            }

            late.Body.Advance(S5Rig.Dt);
            turning.Now = late.Body.Now;
            stopping.Step(late.Body.Now);
            late.H.Tick(S5Rig.Dt);
        }

        Assert.Equal(NavRunState.Blocked, stopping.State);
        Assert.Contains("door-lever: stopped at the closed door 0x7A000001", stopping.FailureReason, StringComparison.Ordinal);
        Assert.Empty(turning.Used);
        Assert.InRange(late.Body.Xy.Y, 55f, DoorY - 0.5f);

        // Open (its lever pulled), it is walked through without a Use.
        var open = new S5Rig(50f, 50f, heading: 0f);
        var pulled = DoorAhead(open, open: true, unusable: true);
        using var through = new NavRunner(open.H.Api.Move, open.Body, open.Paths) { Doors = pulled };
        through.Start(S5Rig.To(50f, 80f), open.Body.Now);
        Assert.Equal(NavRunState.Arrived, RunDoors(open, through, pulled, 60));
        Assert.Empty(pulled.Used);
    }

    /// <summary>
    /// The lever step's rule, one row a case (docs/wayfinding.md, "Lever doors"): a shut door that cannot be Used and has a lever sends the walk to the lever, which is Used once she stands within its
    /// use radius, and the walk goes on through the open door. The door itself is never Used. Each way the step fails ends the run by name.
    /// </summary>
    /// <param name="what">The case.</param>
    /// <param name="state">How the run ends.</param>
    /// <param name="reason">What the failure reason holds (null: none).</param>
    /// <param name="trips">Walks to a lever.</param>
    /// <param name="leverUses">Uses of the lever.</param>
    [Theory]
    [InlineData("lever-opens", NavRunState.Arrived, null, 1, 1)]
    [InlineData("door-open", NavRunState.Arrived, null, 0, 0)]
    [InlineData("no-lever", NavRunState.Blocked, "door-lever: the route crosses the closed door 0x7A000001", 0, 0)]
    [InlineData("first-use-dropped", NavRunState.Arrived, null, 1, 2)]
    [InlineData("never-opens", NavRunState.Blocked, NavRunner.LeverNoOpenFailure + ": door 0x7A000001 did not open within 5.0 s of each of 2 Uses of its lever 0x7A000002", 1, 2)]
    [InlineData("beyond-use-radius", NavRunState.Blocked, NavRunner.LeverUnreachableFailure + ": where the way to lever 0x7A000002 ends she stands 4.00 m from it", 1, 0)]
    [InlineData("lever-beyond-the-door", NavRunState.Blocked, NavRunner.LeverUnreachableFailure + ": the walk to lever 0x7A000002, which opens the shut door 0x7A000001, ended Blocked: the way to the lever crosses the shut door 0x7A000001 it opens", 1, 0)]
    [InlineData("shuts-again", NavRunState.Blocked, NavRunner.LeverShutAgainFailure + ": stopped at door 0x7A000001, which its lever 0x7A000002 opened and which shut again before she was through", 1, 1)]
    public void A_shut_door_that_cannot_be_used_is_opened_by_its_lever_or_the_walk_stops_by_name(string what, NavRunState state, string? reason, int trips, int leverUses)
    {
        var rig = new S5Rig(50f, 50f, heading: 0f);
        var doors = DoorAhead(rig, open: what == "door-open", unusable: true);
        var block = MovementTestKit.Block.LandBlockId;
        if (what != "no-lever")
        {
            // On her side of the door, 0.5 m off her line; beyond the door for the case that names it. The use radius is the big lever's (weenie 2609, PropertyFloat 54 = 2.5, door-levers.json).
            var leverY = what == "lever-beyond-the-door" ? DoorY + 7f : DoorY - 5f;
            doors.Levers[0x7A000001] = [new NavLever(0x7A000002, new CellFrame((block & 0xFFFF0000u) | 0x13, new AcFrame(new Vector3(50.5f, leverY, 0f), Quaternion.Identity)), 2.5f)];
        }

        doors.NeverOpens = what == "never-opens";
        doors.LeverUsesDropped = what == "first-use-dropped" ? 1 : 0;
        doors.LeverGapMetres = what == "beyond-use-radius" ? 4f : 1f;
        if (what == "shuts-again")
        {
            (doors.CloseWhen, doors.MaxCloses) = ((_, now) => now >= doors.OpenedAt + 0.5, 1);
        }

        using var runner = new NavRunner(rig.H.Api.Move, rig.Body, rig.Paths) { Doors = doors };
        runner.Start(S5Rig.To(50f, 80f), rig.Body.Now);

        Assert.Equal(state, RunDoors(rig, runner, doors, 60));
        if (reason is null)
        {
            Assert.Null(runner.FailureReason);
            Assert.InRange(rig.Body.Xy.Y, 79f, 81f);
        }
        else
        {
            Assert.Contains(reason, runner.FailureReason, StringComparison.Ordinal);
            Assert.True(rig.Body.Xy.Y < DoorY, $"she stopped before the door, at y {rig.Body.Xy.Y}");
        }

        Assert.Empty(doors.Used); // the door itself is never Used
        Assert.Equal(trips, runner.LeverTrips);
        Assert.Equal(leverUses, doors.LeversUsed.Count);
        Assert.Equal(leverUses, runner.LeverUses);
        Assert.Equal(what is "lever-opens" or "first-use-dropped" or "shuts-again" ? 1 : 0, runner.LeverDoorsOpened);
        if (trips > 0)
        {
            Assert.Contains($"lever_trips={trips} lever_uses={leverUses}", runner.VerdictFields(), StringComparison.Ordinal);
        }
        else
        {
            Assert.DoesNotContain("lever_trips", runner.VerdictFields(), StringComparison.Ordinal);
        }
    }

    /// <summary>A path source that answers a Found path of <c>count</c> waypoints: 0 (empty), or 1 (the goal alone, the snapped start and goal).</summary>
    private sealed class OneWaypointPaths(int count) : INavPathSource
    {
        // A lattice, so Steer takes the straight run (the clause that indexed waypoints[next]); no planner, the source answers the path itself.
        public NavMap? Map { get; } = S2TileKit.Map(S2TileKit.Flat(MovementTestKit.Block.LandBlockId));

        public PathPlanner? Planner => null;

        public int PlanCalls { get; private set; }

        public NavPath Plan(in CellFrame from, NavGoal goal, NavScars scars)
        {
            PlanCalls++;
            IReadOnlyList<NavWaypoint> waypoints = count == 0 ? [] : [new NavWaypoint(NavMap.ToCellFrame(goal.Point), false)];
            return new NavPath(NavPathStatus.Found, waypoints, null, []);
        }
    }
}

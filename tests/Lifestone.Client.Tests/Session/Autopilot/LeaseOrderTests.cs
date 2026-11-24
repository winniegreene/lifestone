using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.LeaseLadderTests;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The hunt order end to end over the climb (docs/instructions.md section 3, the hunt row; section 16, the hunt lease): the real runner over the real dial, the scenario's take, the lease's two rung changes, a restart of the
/// process mid-lease over the order book, a person's stop and the kill switch, and two seams of the scenario's side (a run's first check after a lease ended at the known state, and a take in a run a move-on started). Every
/// ground, level and count is a test argument over the scripted world.
/// </summary>
public sealed class LeaseOrderTests(ITestOutputHelper output)
{
    private const long Boot = 1_764_000_000_000; // the book's boot stamp: a placeholder

    private static OrderBookBinding Book(AutopilotMoveOnLoopTests.Climb c, MemoryCheckpointStore store, long boot = Boot) => new(store, c.World.Trip.View.State.Self.Name!, boot);

    private static OrderBookData Stored(AutopilotMoveOnLoopTests.Climb c, MemoryCheckpointStore store) =>
        OrderBookData.Parse(store.Json ?? throw new InvalidOperationException("no book was written"), c.World.Trip.View.State.Self.Name!, out var why) ?? throw new InvalidOperationException("the stored book does not read: " + why);

    /// <summary>The stored book's one item, or null while none is written.</summary>
    private static OrderBookItem? StoredItem(AutopilotMoveOnLoopTests.Climb c, MemoryCheckpointStore store) => store.Json is null ? null : Stored(c, store).Items is [var one] ? one : null;

    private static CommandEntry Hunt(CommandRunner runner, string id, string ground, HuntUntilKind kind, int n) =>
        runner.Submit($"hunt {ground} {kind.ToString().ToLowerInvariant()} {n}", "desk", id, by: "director", kind: "hunt");

    /// <summary>The kills each ground's fights made, read from the fights' own counts (a new fight starts its own count).</summary>
    private sealed class KillsByGround
    {
        private IStoppableFight? _fight;
        private int _seen;

        public Dictionary<string, int> Kills { get; } = new(StringComparer.Ordinal);

        public void Read(AutopilotMoveOnLoopTests.Climb c)
        {
            if (c.Logic.Scenario?.CurrentRun is not IStoppableFight fight)
            {
                return;
            }

            if (!ReferenceEquals(fight, _fight))
            {
                (_fight, _seen) = (fight, 0);
            }

            if (fight.Kills > _seen)
            {
                Kills[c.Ground.Key] = Kills.GetValueOrDefault(c.Ground.Key) + fight.Kills - _seen;
                _seen = fight.Kills;
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ proof 2: through both rung changes

    [Fact]
    public void A_hunt_the_runner_holds_lives_through_both_rung_changes_is_never_cut_and_counts_only_its_own_grounds_kills()
    {
        const int n = 3;
        var c = Climb(output);
        var runner = LeaseOrderRig.Orders(c);
        c.Press();
        c.Run(x => x.FightsOn(Abode), each: _ => runner.Tick());
        Assert.True(c.FightsOn(Abode), "she fights on the Abode, her own rung");

        var entry = Hunt(runner, "h1", Quarters, HuntUntilKind.Kills, n);
        var kills = new KillsByGround();
        var names = new List<string> { entry.Name };
        HuntLease? lease = null;
        c.Run(x => entry.Final && x.FightsOn(Abode), frames: 12000, each: x =>
        {
            runner.Tick();
            kills.Read(x);
            lease ??= runner.Lease;
            if (names.Count == 0 || names[^1] != entry.Name)
            {
                names.Add(entry.Name);
            }
        });
        c.Print();

        Assert.True(entry.Final, "the hunt never ended: " + entry.Name + ": " + entry.Detail);
        Assert.Equal((CommandEntryState.Done, $"hunt:{Quarters}:kills", 0), (entry.State, entry.Name, entry.Cuts)); // done:hunt:<ground>:kills, never cut by its own rung changes
        Assert.Equal(["waiting", "lease-armed:" + Quarters, "lease-on:" + Quarters, $"hunt:{Quarters}:kills"], names);
        Assert.Equal([Abode, Quarters, Abode], c.Grounds);
        Assert.Equal(2, Count(c, "autopilot stop=rung-moved:"));
        Assert.Empty(c.Stopped);
        Assert.DoesNotContain(c.Lines, l => l.Contains(CommandRunner.CutAgainSuffix, StringComparison.Ordinal));
        Assert.Null(runner.Lease); // read and cleared
        Assert.Null(runner.Active);

        // the kills: every Quarters kill is the lease's, and none of the Abode's is
        Assert.NotNull(lease);
        Assert.InRange(lease.Kills, n, n + 1); // ended in the first lull past the n-th kill
        Assert.Equal(kills.Kills[Quarters], lease.Kills);
        Assert.True(kills.Kills.GetValueOrDefault(Abode) > 0, "no kill on the Abode after the hunt");
    }

    // ------------------------------------------------------------------------------------------------ proof 3: a restart mid-lease

    [Fact]
    public void A_restart_mid_lease_holds_resume_through_the_start_checks_then_re_arms_the_lease_from_its_saved_kills_and_ends_at_its_count()
    {
        const int n = 6;
        var store = new MemoryCheckpointStore();

        // the first process: the hunt taken, a few kills on its ground, the book saved with them
        var first = Climb(output);
        var runner = LeaseOrderRig.Orders(first, Book(first, store));
        first.Press();
        first.Run(x => x.FightsOn(Abode), each: _ => runner.Tick());
        var entry = Hunt(runner, "h1", Quarters, HuntUntilKind.Kills, n);
        first.Run(x => StoredItem(x, store) is { Lease.Kills: >= 2 } && runner.Lease is { Steers: true }, frames: 8000, each: _ => runner.Tick());
        var saved = Assert.Single(Stored(first, store).Items);
        var k = saved.Lease!.Kills;
        Assert.InRange(k, 2, n - 1);
        Assert.Equal((CommandEntryState.Running, "lease-on:" + Quarters), (saved.State, saved.Name));

        // the second process: a new climb and a new runner over the same book; the first is never stepped again
        var second = Climb(output);
        var again = LeaseOrderRig.Orders(second, Book(second, store, Boot + 1));
        var back = Assert.Single(again.Queued);
        Assert.Equal(("h1", 0, false, k), (back.Id, back.Cuts, back.MayHaveBegun, back.SavedLease!.Kills)); // a restart is no cut for a lease: its progress is its evidence

        second.Press();
        var held = false;
        int? rearmed = null;
        var kills = new KillsByGround();
        second.Run(x => back.Final && x.FightsOn(Abode), frames: 12000, each: x =>
        {
            again.Tick();
            kills.Read(x);
            held |= x.Logic.Scenario is { AuditDone: false } && back.Name == "held:resume";
            rearmed ??= again.Lease?.Kills;
        });
        second.Print();

        Assert.True(held, "the hunt was not held for her start checks");
        Assert.Equal(k, rearmed); // the take re-armed the lease from the saved kills
        Assert.Equal((CommandEntryState.Done, $"hunt:{Quarters}:kills", 0), (back.State, back.Name, back.Cuts));
        Assert.Equal([Abode, Quarters, Abode], second.Grounds);
        var end = int.Parse(back.Detail.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture); // "kills <k> of <n>"
        Assert.StartsWith($"kills {end} of {n}", back.Detail, StringComparison.Ordinal);
        Assert.InRange(end, n, n + 1);
        Assert.Equal(end - k, kills.Kills[Quarters]); // the end counts from the saved kills: only the rest were made here
        Assert.Empty(Stored(second, store).Items);
    }

    // ------------------------------------------------------------------------------------------------ proof 4: a person's stop and the kill switch

    [Theory]
    [InlineData(false, "person-stopped")]
    [InlineData(true, "kill-switch")]
    public void A_persons_stop_and_the_kill_switch_end_the_hunt_cancelled_save_the_empty_book_at_once_and_the_next_rung_ask_carries_no_order(bool kill, string name)
    {
        var c = Climb(output);
        var store = new MemoryCheckpointStore();
        var runner = LeaseOrderRig.Orders(c, Book(c, store));
        c.Press();
        c.Run(x => x.FightsOn(Abode), each: _ => runner.Tick());
        var entry = Hunt(runner, "h1", Quarters, HuntUntilKind.Kills, 50);
        c.Run(x => x.FightsOn(Quarters) && StoredItem(x, store) is { Lease: not null }, frames: 8000, each: _ => runner.Tick());
        var lease = runner.Lease!;
        Assert.Equal(LeasePhase.On, lease.Phase);

        // the host's rung ask names the order while it steers
        var view = c.World.Trip.View;
        var log = c.World.Trip.Context().Log;
        Assert.Equal(Quarters, AutopilotHostLogic.StartGround(view, out _, log, c.Options)?.Key);
        Assert.Contains($" ordered=h1@{Quarters}:steers", c.Lines.Last(l => l.StartsWith("ladder: rung: asked by ", StringComparison.Ordinal)), StringComparison.Ordinal);

        if (kill)
        {
            view.Actions.KillSwitch = true;
            runner.Tick();
        }
        else
        {
            runner.Submit("/stop", "chat", person: true); // their /stop: the runner's StopByPerson
        }

        Assert.Equal((CommandEntryState.Cancelled, name), (entry.State, entry.Name));
        Assert.Equal((LeasePhase.Ended, "cancelled:" + name), (lease.Phase, lease.Outcome));
        Assert.Empty(Stored(c, store).Items); // saved at once: a crash after the stop never resumes the hunt
        Assert.Null(c.Options.Leases.Steering);
        Assert.Null(runner.Lease);

        // the next rung ask carries no order: her own rung's ground, and no ordered part on its line
        Assert.Equal(Abode, AutopilotHostLogic.StartGround(view, out _, log, c.Options)?.Key);
        Assert.DoesNotContain(" ordered=", c.Lines.Last(l => l.StartsWith("ladder: rung: asked by ", StringComparison.Ordinal)), StringComparison.Ordinal);
        view.Actions.KillSwitch = false;
    }

    /// <summary>A person's stop or the kill switch on the hunt's ground, then their /auto: the hand-back's first check takes her own rung by the lease's rung change back, not a wrong ground and not a move-on level.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hand_back_after_a_persons_stop_or_the_kill_switch_on_the_hunts_ground_moves_her_back_by_the_leases_rung_change(bool kill)
    {
        var c = Climb(output);
        var runner = LeaseOrderRig.Orders(c);
        c.Press();
        c.Run(x => x.FightsOn(Abode), each: _ => runner.Tick());
        var entry = Hunt(runner, "h1", Quarters, HuntUntilKind.Kills, 50);
        c.Run(x => x.FightsOn(Quarters) && runner.Lease is { Phase: LeasePhase.On }, frames: 8000, each: _ => runner.Tick());
        Assert.True(c.FightsOn(Quarters), "she fights on the hunt's ground");

        var view = c.World.Trip.View;
        if (kill)
        {
            view.Actions.KillSwitch = true;
            c.Run(x => x.Logic.Mode == AutopilotMode.Halted, frames: 40, each: _ => runner.Tick());
            view.Actions.KillSwitch = false;
        }
        else
        {
            runner.Submit("/stop", "chat", person: true);
        }

        Assert.Equal(kill ? AutopilotMode.Halted : AutopilotMode.Interrupted, c.Logic.Mode);
        Assert.Equal(CommandEntryState.Cancelled, entry.State);
        Assert.Null(runner.Lease);

        c.Logic.Toggle(view); // their /auto: the hand-back
        c.Run(x => x.FightsOn(Abode), frames: 8000, each: _ => runner.Tick());
        c.Print();

        Assert.True(c.FightsOn(Abode), "she fights on the Abode, her own rung");
        Assert.Equal([Abode, Quarters, Quarters, Abode], c.Grounds); // the hand-back's run is built on the hunt's ground, and its first check moves her
        Assert.Equal(kill ? ["halt:kill-switch"] : [], c.Stopped); // the switch's own halt, and no stop after the hand-back
        Assert.DoesNotContain(c.Lines, l => l.Contains("rung-ground-mismatch", StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l.StartsWith($"ladder: move-on: level {Level}: the ordered hunt on {Quarters} is over: back to her own rung: ", StringComparison.Ordinal));
        Assert.Null(c.Options.Leases.EndedGround); // she left it: a later run there is no lease's way back
    }

    /// <summary>A hunt whose end is met already at a fresh take ends with the name every already-true item ends with, through the runner's own read of the scenario's take.</summary>
    [Fact]
    public void A_hunt_whose_end_is_met_at_a_fresh_take_ends_done_already_as_every_already_true_item_does()
    {
        var c = Climb(output);
        var runner = LeaseOrderRig.Orders(c);
        c.Press();
        c.Run(x => x.FightsOn(Abode), each: _ => runner.Tick());

        var entry = Hunt(runner, "a1", Quarters, HuntUntilKind.Level, Level);
        c.Run(x => entry.Final, frames: 4000, each: _ => runner.Tick());

        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (entry.State, entry.Name));
        Assert.Contains($"level {Level} of {Level} (PropertyInt 25)", entry.Detail, StringComparison.Ordinal);
        Assert.Null(runner.Lease);
        Assert.Equal([Abode], c.Grounds);
    }

    /// <summary>
    /// A lease whose end is asked as the move-on to its ground restarts the dial: the run that restart started reaches its first known state inside its first second (the rig's appraised casters), and the end waits there out that
    /// second, so the move back is no move-on loop.
    /// </summary>
    [Fact]
    public void A_lease_end_due_in_the_first_second_of_a_run_a_move_on_started_waits_out_that_second_and_its_move_back_is_no_loop()
    {
        var c = Climb(output);
        LeaseOrderRig.Appraised(c);
        var home = GroundCatalog.Get(Quarters).Home;
        c.World.Trip.Vendor.StandAt(home.LifestoneCell, home.LifestonePoint);
        c.World.Trip.Vendor.R.Tick();
        c.Press();
        var order = LeaseLadderTests.Hunt("m1", Quarters, HuntUntilKind.Kills, 50);
        Assert.Null(c.Logic.Scenario!.AskOrder(order));

        AutopilotScenario? restarted = null;
        HuntLease? lease = null;
        double? endedAt = null;
        c.Run(x => x.Grounds.Count >= 3 && x.FightsOn(Abode), frames: 8000, each: x =>
        {
            if (restarted is null && x.Logic.MoveOns == 1)
            {
                (restarted, lease) = (x.Logic.Scenario, x.Options.Leases.Current);
                Assert.Equal(0, restarted!.SecondsUsed);
                lease!.AskEnd("cancelled:at-lull", "the test's cancel, as the move-on restarts");
            }

            if (endedAt is null && lease is { Phase: LeasePhase.Ended })
            {
                endedAt = restarted!.SecondsUsed;
            }
        });
        c.Print();

        Assert.Equal((ScenarioOrderState.Done, "lease-armed:" + Quarters, "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.NotNull(lease);
        Assert.Equal((LeasePhase.Ended, "cancelled:at-lull"), (lease.Phase, lease.Outcome));
        Assert.Empty(c.Stopped);
        Assert.Null(c.Logic.MoveOnRefusal);
        Assert.DoesNotContain(c.Lines, l => l.Contains(AutopilotHostLogic.MoveOnLoopStop, StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l.StartsWith("autopilot order: m1 hunt tusker-quarters: cancelled:at-lull is due: it waits at the known state: the run a move-on started is under its first second (", StringComparison.Ordinal)); // its first safe point came inside that second
        Assert.True(endedAt >= AutopilotHostLogic.MoveOnLoopSeconds, $"ended at {endedAt} s of the restarted run, inside its first second");
        Assert.Equal([Abode, Quarters, Abode], c.Grounds);
        Assert.Single(c.Lines, l => l.StartsWith($"ladder: move-on: level {Level}: the ordered hunt on {Quarters} is over: back to her own rung: ", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------------------------------------ the scenario's two unproved seams

    /// <summary>
    /// The climber at home with a lease on the Quarters armed by hand whose saved kills already meet its end (<paramref name="n"/>): the dial's start builds the first run on its ground, and the run's first known state at home,
    /// after its start checks, ends it there.
    /// </summary>
    private (AutopilotMoveOnLoopTests.Climb Climb, HuntLease Lease) EndsAtHome(string id, int n)
    {
        var c = Climb(output);
        var home = GroundCatalog.Get(Quarters).Home;
        c.World.Trip.Vendor.StandAt(home.LifestoneCell, home.LifestonePoint);
        c.World.Trip.Vendor.R.Tick();
        var at = c.World.Trip.View.Clock.Time.GetUtcNow();
        var lease = new HuntLease(id, Quarters, new HuntUntil(HuntUntilKind.Kills, n), at, new LeaseProgress(n, 0, at, at, null));
        c.Options.Leases.Arm(lease);
        return (c, lease);
    }

    /// <summary>
    /// A run built on the lease's ground whose lease ends at its first known state: its first check moves her back by the lease's own line, and no rung-ground mismatch. Over this rig her rung's gate reads open at that check,
    /// which by itself keeps the mismatch away (<see cref="RungChoice.Opened"/>); what fails without the lease's read of its own end is the move's line.
    /// </summary>
    [Fact]
    public void A_runs_first_check_after_its_lease_ended_at_the_known_state_moves_her_back_and_is_no_rung_ground_mismatch()
    {
        var (c, lease) = EndsAtHome("b1", 5);
        c.Press();
        c.Run(x => x.FightsOn(Abode), frames: 4000);
        c.Print();

        Assert.True(c.FightsOn(Abode), "she fights on the Abode, her own rung");
        Assert.Equal((LeasePhase.Ended, $"done:hunt:{Quarters}:kills"), (lease.Phase, lease.Outcome));
        Assert.Equal([Quarters, Abode], c.Grounds);
        Assert.Empty(c.Stopped);
        Assert.DoesNotContain(c.Lines, l => l.Contains("rung-ground-mismatch", StringComparison.Ordinal));
        var lines = c.Lines.ToList();
        var ended = lines.FindIndex(l => l.StartsWith($"autopilot order: b1 hunt {Quarters}: lease end: done:hunt:{Quarters}:kills: ", StringComparison.Ordinal));
        var first = lines.FindIndex(l => l.StartsWith("ladder: check before (cycle ", StringComparison.Ordinal));
        Assert.True(ended >= 0 && ended < first, "the lease ended at the known state before the run's first check");
        Assert.EndsWith("(the run's first check)", lines[first], StringComparison.Ordinal);
        Assert.StartsWith("autopilot stop=rung-moved:abode", lines.Skip(first).First(l => l.StartsWith("autopilot stop=", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Single(lines, l => l.StartsWith($"ladder: move-on: level {Level}: the ordered hunt on {Quarters} is over: back to her own rung: ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The nearest proof of the move-on wait (the take's guard on a run a move-on started, under its first second): over this rig the run's start checks hold its first safe point past that second, at the rig's frame and at a
    /// host's finer one alike, so a hunt asked before the run's first frame is taken once the second is over, and its rung change is no move-on loop. The wait's own line is not reached here (the report names the gap).
    /// </summary>
    [Theory]
    [InlineData(0.25)] // the rig's frame
    [InlineData(0.02)] // a host's finer frame: a test argument
    public void A_hunt_asked_of_a_run_a_move_on_started_before_its_first_frame_is_taken_past_its_first_second_and_its_rung_change_is_no_loop(double frame)
    {
        var (c, _) = EndsAtHome("w1", 5); // its end at home is a rung change from home: the next run starts at home, where its first known state is a safe point
        c.Press();

        ScenarioOrder? order = null;
        AutopilotScenario? restarted = null;
        double? takenAt = null;
        c.Run(x => order is { Ended: true } && x.FightsOn(Quarters), frames: 12000, each: x =>
        {
            if (order is null && x.Logic.MoveOns == 1)
            {
                (order, restarted, x.FrameSeconds) = (LeaseLadderTests.Hunt("w2", Quarters, HuntUntilKind.Kills, 50), x.Logic.Scenario, frame);
                Assert.Equal(0, restarted!.SecondsUsed);
                Assert.Null(restarted.AskOrder(order));
            }

            if (order is { Ended: true } && takenAt is null)
            {
                (takenAt, x.FrameSeconds) = (restarted!.SecondsUsed, 0.25);
            }
        });
        c.Print();

        Assert.NotNull(order);
        Assert.Equal((ScenarioOrderState.Done, "lease-armed:" + Quarters, "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.True(takenAt >= AutopilotHostLogic.MoveOnLoopSeconds, $"taken at {takenAt} s of the restarted run, inside its first second");
        output.WriteLine($"the restarted run's first safe point: {takenAt} s of session time at a frame of {frame} s");
        Assert.Equal([Quarters, Abode, Quarters], c.Grounds);
        Assert.Empty(c.Stopped);
        Assert.Null(c.Logic.MoveOnRefusal);
        Assert.DoesNotContain(c.Lines, l => l.Contains(AutopilotHostLogic.MoveOnLoopStop, StringComparison.Ordinal));
        Assert.True(c.FightsOn(Quarters), "she fights on the second hunt's ground");
    }
}

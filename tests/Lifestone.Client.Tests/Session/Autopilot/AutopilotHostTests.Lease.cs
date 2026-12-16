using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The runner's side of a hunt (docs/instructions.md section 3, the hunt row): the order it asks, the lease it keeps on the entry once the take armed it, the names the entry reads while the lease runs, its end by the lease's
/// outcome, a cancel that ends it at the next lull, the stops and the kill switch that end it at once, its life, a run that ended outside a move-on, the order book's progress and a restart with no cut, and what is already true at
/// a resumed take. The scenario's take is not built here: each test arms the lease holder by hand and writes the take's end on the order, as the take writes it. The ground is the catalog's first the fight can hunt; every
/// count is a placeholder.
/// </summary>
public sealed partial class AutopilotHostTests
{
    private static string HuntGround => GroundCatalog.All.First(g => AutopilotScenario.GroundRefusal(g.Key) is null).Key;

    private (ApWorld World, LeaseDial Dial) LeaseRig()
    {
        var w = new ApWorld(Den, output);
        var options = new AutopilotOptions();
        return (w, new LeaseDial(w.Autopilot(options), options.Leases));
    }

    private static CommandRunner LeaseRunner(ICommandDial dial, ILogSink log, IAutopilotCheckpointStore? store = null) =>
        new(CommandRegistry.Default, dial, log, store is null ? null : new OrderBookBinding(store, BookName, BookBoot));

    /// <summary>Stands for the scenario's take: the lease armed on the holder from the order's ask, the take's warnings, and the order ended <c>lease-armed:&lt;ground&gt;</c>; then one runner frame.</summary>
    private static HuntLease Take(LeaseDial dial, CommandRunner runner, CommandEntry entry, params string[] warnings)
    {
        var order = Assert.IsType<ScenarioOrder>(entry.Order);
        Assert.Equal((ScenarioOrderKind.Hunt, CommandEntryState.Waiting), (order.Kind, entry.State));
        var ask = order.Hunt!;
        var lease = new HuntLease(order.Id, ask.Ground, ask.Until, dial.Utc, ask.Saved, ask.Tries);
        dial.Leases!.Arm(lease);
        foreach (var warning in warnings)
        {
            order.Warn(warning);
        }

        (order.State, order.Outcome, order.Detail) = (ScenarioOrderState.Done, "lease-armed:" + ask.Ground, "check before passed: the lease steers her rung choice to " + ask.Ground);
        runner.Tick();
        return lease;
    }

    private static OrderBookItem SavedHunt(string id, string line, CommandEntryState state, string name, LeaseProgress? lease, int cuts = 0) =>
        new(id, 1, line, "hunt", "hunt", "desk", false, "director", null, 0, CommandRunner.OnFailStopGroup, null, null, null, null, null, state, name, state == CommandEntryState.Running ? 1 : 0, cuts, lease);

    // ------------------------------------------------------------------------------------------------ the order, the lease, the names, the end

    [Fact]
    public void A_hunt_asks_a_hunt_order_and_once_armed_keeps_the_lease_on_the_entry_through_its_names_to_its_end()
    {
        var (w, dial) = LeaseRig();
        var log = w.Context().Log;
        var runner = LeaseRunner(dial, log);
        var g = HuntGround;
        var entry = runner.Submit($"hunt {g} kills 5", "desk", "h1", by: "director", kind: "hunt");
        var behind = runner.Submit("trip", "desk", "t1", by: "director", kind: "trip");

        Assert.Equal((CommandEntryState.Waiting, "waiting"), (entry.State, entry.Name));
        Assert.Equal(new HuntAsk(g, new HuntUntil(HuntUntilKind.Kills, 5), null), entry.Order!.Hunt);
        Assert.Equal(("hunt:" + g, g), (entry.Order.KindToken, entry.Order.Arg));

        var lease = Take(dial, runner, entry, "gate-shut:rung-x: the lines read shut (a placeholder)");
        Assert.Equal((CommandEntryState.Running, "lease-armed:" + g), (entry.State, entry.Name));
        Assert.Same(lease, entry.Lease);
        Assert.Null(entry.Order); // the order ended at the take: a replaced run never cuts the lease
        Assert.EndsWith("; warning gate-shut:rung-x: the lines read shut (a placeholder)", entry.Detail, StringComparison.Ordinal);
        Assert.Contains(w.Lines, l => l.Contains("(h1): warning gate-shut:rung-x", StringComparison.Ordinal));
        Assert.Same(entry, runner.Active);
        Assert.Equal(CommandEntryState.Queued, behind.State); // one active: the trip waits behind the lease

        var version = runner.QueueVersion;
        runner.Tick();
        Assert.Equal(version, runner.QueueVersion); // no move of the lease, no change

        lease.Reached(log);
        lease.Kill(2, dial.Utc, log);
        runner.Tick();
        Assert.Equal((CommandEntryState.Running, "lease-on:" + g), (entry.State, entry.Name));
        Assert.StartsWith("kills 2 of 5", entry.Detail, StringComparison.Ordinal);
        Assert.True(runner.QueueVersion > version, "a kill did not move the queue's version (the book would not save it)");

        lease.Kill(3, dial.Utc, log);
        lease.End($"done:hunt:{g}:kills", "kills 5 of 5", log);
        runner.Tick();
        Assert.Equal((CommandEntryState.Done, $"hunt:{g}:kills"), (entry.State, entry.Name)); // done:hunt:<ground>:kills
        Assert.StartsWith("kills 5 of 5", entry.Detail, StringComparison.Ordinal);
        Assert.Null(dial.Leases!.Current); // read and cleared
        Assert.Same(behind, runner.Active); // the queue goes on
    }

    [Fact]
    public void A_hunt_order_that_ends_another_way_finishes_as_every_order_does()
    {
        var (w, dial) = LeaseRig();
        var runner = LeaseRunner(dial, w.Context().Log);
        var g = HuntGround;
        var already = runner.Submit($"hunt {g} level 1", "desk", "h1", by: "director", kind: "hunt");
        (already.Order!.State, already.Order.Outcome, already.Order.Detail) = (ScenarioOrderState.Done, CommandRunner.AlreadyName, "level 1 of 1 (PropertyInt 25)");
        runner.Tick();
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (already.State, already.Name));
        Assert.Null(already.Lease);

        var refused = runner.Submit($"hunt {g} kills 5", "desk", "h2", by: "director", kind: "hunt");
        (refused.Order!.State, refused.Order.Outcome, refused.Order.Detail) = (ScenarioOrderState.Failed, "refused:trial-steers", "the trial of a ground steers (a placeholder)");
        runner.Tick();
        Assert.Equal((CommandEntryState.Failed, "refused:trial-steers"), (refused.State, refused.Name));
        Assert.Null(dial.Leases!.Current);

        var unarmed = runner.Submit($"hunt {g} kills 6", "desk", "h3", by: "director", kind: "hunt");
        (unarmed.Order!.State, unarmed.Order.Outcome) = (ScenarioOrderState.Done, "lease-armed:" + g); // ended armed, yet the holder holds no lease of its id
        runner.Tick();
        Assert.Equal((CommandEntryState.Failed, "failed:hunt:" + g + ":lease-unread"), (unarmed.State, unarmed.Name));
    }

    [Fact]
    public void A_hunts_intent_is_its_whole_line_so_only_a_true_repeat_is_refused_and_its_kind_token_names_the_ground()
    {
        var (w, dial) = LeaseRig();
        var runner = LeaseRunner(dial, w.Context().Log);
        var g = HuntGround;
        var first = runner.Submit($"hunt {g} item 2 1234", "desk", "h1", by: "director", kind: "hunt");
        Assert.Equal($"hunt|{g}|item|2|1234", first.Intent);
        Assert.Equal(("refused", "same-intent:h1"), (runner.Submit($"hunt {g} item 2 1234", "desk", "h2", by: "director", kind: "hunt").State.ToString().ToLowerInvariant(), runner.History[^1].Name));
        Assert.Equal($"hunt|{g}|kills|30|", runner.Submit($"hunt {g} kills 30", "desk", "h3", by: "director", kind: "hunt").Intent); // another end is another goal

        var cut = LeaseRunner(dial, NullLogSink.Instance, BookOf(0x50000001, SavedHunt("h9", $"hunt {g} kills 5", CommandEntryState.Queued, "queued", null, cuts: 2)));
        cut.Tick();
        Assert.Equal((CommandEntryState.Failed, $"hunt:{g}{CommandRunner.CutAgainSuffix}"), (cut.History[^1].State, cut.History[^1].Name));
    }

    // ------------------------------------------------------------------------------------------------ the cancel at the lull, the stops, the life, the run's end

    [Fact]
    public void A_cancel_of_a_running_hunt_answers_at_lull_asks_the_end_and_the_lease_end_cancels_it_and_the_rest_of_its_group()
    {
        var (w, dial) = LeaseRig();
        var log = w.Context().Log;
        var runner = LeaseRunner(dial, log);
        var g = HuntGround;
        var group = runner.SubmitGroup([new CommandItem($"hunt {g} kills 5", "g.1", "hunt"), new CommandItem("trip", "g.2", "trip")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        var (hunt, trip) = (group.Entries[0], group.Entries[1]);
        var lease = Take(dial, runner, hunt);

        Assert.Equal(CommandRunner.AtLull, runner.CancelItem("g.1", "director", owner: false));
        Assert.Equal(("cancelled:at-lull", CommandEntryState.Queued), (lease.EndAsked, trip.State)); // the rest of the group waits for the lease's end
        runner.Tick();
        Assert.Equal((CommandEntryState.Running, "lease-ending:at-lull"), (hunt.State, hunt.Name));

        var chat = runner.Submit("cancel g.1", "chat", person: true);
        Assert.Contains("ends at the next lull (at-lull)", chat.Detail, StringComparison.Ordinal); // a person's /cancel says the same
        Assert.Equal("cancelled:at-lull", lease.EndAsked); // asked once

        lease.End("cancelled:at-lull", "cancelled by director: it ended at a lull", log);
        runner.Tick();
        Assert.Equal((CommandEntryState.Cancelled, CommandRunner.AtLull), (hunt.State, hunt.Name));
        Assert.Equal((CommandEntryState.Cancelled, "group-failed:g.1"), (trip.State, trip.Name)); // the group's stop rule, as for every other cancel
        Assert.Null(dial.Leases!.Current);
    }

    [Fact]
    public void A_persons_stop_and_the_kill_switch_end_a_lease_cancelled_at_once_and_save_the_empty_book()
    {
        foreach (var kill in new[] { false, true })
        {
            var (w, dial) = LeaseRig();
            var store = new MemoryCheckpointStore();
            var runner = LeaseRunner(dial, w.Context().Log, store);
            runner.Tick(); // her guid settles: the book is bound
            var entry = runner.Submit($"hunt {HuntGround} kills 5", "desk", "h1", by: "director", kind: "hunt");
            var lease = Take(dial, runner, entry);
            if (kill)
            {
                dial.KillSwitch = true;
                runner.Tick();
            }
            else
            {
                runner.StopByPerson("test");
            }

            var name = kill ? "kill-switch" : "person-stopped";
            Assert.Equal((CommandEntryState.Cancelled, name), (entry.State, entry.Name));
            Assert.Equal((LeasePhase.Ended, "cancelled:" + name), (lease.Phase, lease.Outcome));
            Assert.Null(dial.Leases!.Steering); // the next rung ask carries no order
            Assert.Empty(Stored(store).Items); // at once: a crash after the stop never resumes the hunt
        }
    }

    [Fact]
    public void A_models_stop_spares_a_persons_lease_and_ends_its_own()
    {
        var (w, dial) = LeaseRig();
        var runner = LeaseRunner(dial, w.Context().Log);
        var person = runner.Submit($"hunt {HuntGround} kills 5", "chat", person: true);
        var lease = Take(dial, runner, person);
        runner.StopAll("director", "test");
        Assert.Equal((CommandEntryState.Running, LeasePhase.Armed), (person.State, lease.Phase)); // a model's stop never ends a person's work
        Assert.NotNull(dial.Leases!.Steering);
    }

    [Fact]
    public void A_lease_past_its_life_asks_its_end_once_and_ends_expired_at_the_lull()
    {
        var (w, dial) = LeaseRig();
        var log = w.Context().Log;
        var runner = LeaseRunner(dial, log);
        var entry = runner.Submit($"hunt {HuntGround} kills 5", "desk", "h1", by: "director", kind: "hunt", lifeUtc: dial.Utc.AddMinutes(10));
        var lease = Take(dial, runner, entry);
        dial.Utc = dial.Utc.AddMinutes(10);
        runner.Tick();
        Assert.Equal(("expired", CommandEntryState.Running, "lease-ending:expired"), (lease.EndAsked, entry.State, entry.Name)); // a taken lease is not cut by its life: it ends at a lull

        var revision = lease.Revision;
        dial.Utc = dial.Utc.AddMinutes(1);
        runner.Tick();
        Assert.Equal(revision, lease.Revision); // asked once

        lease.End("expired", "its life ended; it ended at a lull", log);
        runner.Tick();
        Assert.Equal((CommandEntryState.Cancelled, "expired"), (entry.State, entry.Name));
    }

    [Fact]
    public void A_lease_lives_through_a_move_ons_wait_and_a_replaced_run_and_ends_run_ended_when_the_run_ends_outside_one()
    {
        var (w, dial) = LeaseRig();
        var runner = LeaseRunner(dial, w.Context().Log);
        var g = HuntGround;
        var entry = runner.Submit($"hunt {g} kills 5", "desk", "h1", by: "director", kind: "hunt");
        var lease = Take(dial, runner, entry);

        (dial.Mode, dial.MoveOnWaiting) = (AutopilotMode.Done, true); // a rung move's restart waits for its kits
        runner.Tick();
        (dial.Mode, dial.MoveOnWaiting, dial.Scenario) = (AutopilotMode.Running, false, w.Autopilot(new AutopilotOptions())); // the fresh run on the lease's ground
        runner.Tick();
        Assert.Equal((CommandEntryState.Running, "lease-armed:" + g, 0), (entry.State, entry.Name, entry.Cuts));
        Assert.True(lease.Steers);

        (dial.Mode, dial.LastDecision) = (AutopilotMode.Done, "the run ended: rung-moved:somewhere (a placeholder)");
        runner.Tick();
        Assert.Equal((CommandEntryState.Failed, $"failed:hunt:{g}:run-ended"), (entry.State, entry.Name));
        Assert.Contains("the run ended: rung-moved:somewhere", entry.Detail, StringComparison.Ordinal);
        Assert.Equal((LeasePhase.Ended, $"failed:hunt:{g}:run-ended"), (lease.Phase, lease.Outcome));
        Assert.Null(dial.Leases!.Current);
    }

    [Fact]
    public void A_persons_pause_holds_a_lease_its_life_still_runs_and_the_run_going_on_keeps_it()
    {
        var (w, dial) = LeaseRig();
        var runner = LeaseRunner(dial, w.Context().Log);
        var g = HuntGround;
        var entry = runner.Submit($"hunt {g} kills 5", "desk", "h1", by: "director", kind: "hunt", lifeUtc: dial.Utc.AddMinutes(10));
        var lease = Take(dial, runner, entry);

        (dial.Mode, dial.LastDecision) = (AutopilotMode.Interrupted, "a person pressed a movement key (a placeholder)");
        var version = runner.QueueVersion;
        runner.Tick();
        Assert.Equal((CommandEntryState.Running, "lease-armed:" + g, LeasePhase.Armed), (entry.State, entry.Name, lease.Phase)); // a pause is no end: the lease holds
        Assert.True(lease.Steers);
        Assert.Equal(version, runner.QueueVersion); // nothing moved while she is paused

        dial.Utc = dial.Utc.AddMinutes(10);
        runner.Tick();
        Assert.Equal(("expired", "lease-ending:expired"), (lease.EndAsked, entry.Name)); // its life runs through the pause

        dial.Mode = AutopilotMode.Running; // the controls handed back
        runner.Tick();
        Assert.Equal((CommandEntryState.Running, LeasePhase.Armed), (entry.State, lease.Phase));
        Assert.Same(lease, dial.Leases!.Current);
    }

    [Theory]
    [InlineData(AutopilotMode.Off)]
    [InlineData(AutopilotMode.Stopping)]
    [InlineData(AutopilotMode.Done)]
    public void A_run_that_ends_or_stops_outside_a_move_ons_wait_ends_its_lease_run_ended(AutopilotMode mode)
    {
        var (w, dial) = LeaseRig();
        var runner = LeaseRunner(dial, w.Context().Log);
        var g = HuntGround;
        var entry = runner.Submit($"hunt {g} kills 5", "desk", "h1", by: "director", kind: "hunt");
        var lease = Take(dial, runner, entry);

        (dial.Mode, dial.MoveOnWaiting, dial.LastDecision) = (mode, false, "the run ended (a placeholder)");
        runner.Tick();
        Assert.Equal((CommandEntryState.Failed, $"failed:hunt:{g}:run-ended"), (entry.State, entry.Name));
        Assert.Contains($"({mode.ToString().ToLowerInvariant()}: the run ended (a placeholder))", entry.Detail, StringComparison.Ordinal);
        Assert.Equal(LeasePhase.Ended, lease.Phase);
        Assert.Null(dial.Leases!.Current);
    }

    // ------------------------------------------------------------------------------------------------ the book and the restart

    [Fact]
    public void The_book_saves_the_leases_progress_and_a_restart_brings_it_back_with_no_cut_for_the_take_to_re_arm()
    {
        var (w, dial) = LeaseRig();
        var log = w.Context().Log;
        var store = new MemoryCheckpointStore();
        var runner = LeaseRunner(dial, log, store);
        runner.Tick();
        var g = HuntGround;
        var entry = runner.Submit($"hunt {g} kills 5", "desk", "h1", by: "director", kind: "hunt");
        var lease = Take(dial, runner, entry);
        lease.Reached(log);
        lease.Kill(3, dial.Utc, log);
        runner.Tick();
        dial.Now = 2; // past the coalesce
        runner.Tick();
        var saved = Assert.Single(Stored(store).Items);
        Assert.Equal((CommandEntryState.Running, "lease-on:" + g, lease.Progress), (saved.State, saved.Name, saved.Lease));
        Assert.Equal(3, saved.Lease!.Kills);

        var (w2, again) = LeaseRig(); // the process ends with the lease taken; a new one reads the book
        var after = LeaseRunner(again, w2.Context().Log, store);
        var back = Assert.Single(after.Queued);
        Assert.Equal((0, false, lease.Progress), (back.Cuts, back.MayHaveBegun, back.SavedLease)); // a restart is no cut for a lease: its progress is its evidence

        after.Tick();
        Assert.Equal(CommandEntryState.Waiting, back.State); // read first (kills 3 of 5: not already), then asked
        Assert.Equal(new HuntAsk(g, new HuntUntil(HuntUntilKind.Kills, 5), lease.Progress), back.Order!.Hunt); // the take re-arms from the saved progress
        var rearmed = Take(again, after, back);
        Assert.Equal(3, rearmed.Kills);
    }

    [Theory]
    [InlineData("cancelled:at-lull", CommandRunner.AtLull)]
    [InlineData("expired", "expired")]
    public void A_saved_lease_whose_end_was_asked_ends_by_that_name_when_the_book_binds(string asked, string name)
    {
        var (w, dial) = LeaseRig();
        var progress = new LeaseProgress(2, 0, null, dial.Utc, asked);
        var runner = LeaseRunner(dial, w.Context().Log, BookOf(0x50000001, SavedHunt("h1", $"hunt {HuntGround} kills 5", CommandEntryState.Running, "lease-ending:x", progress)));
        runner.Tick();
        var ended = runner.History[^1];
        Assert.Equal(("h1", CommandEntryState.Cancelled, name), (ended.Id, ended.State, ended.Name));
        Assert.Empty(runner.Queued);
        Assert.Null(runner.Active);
        Assert.Null(dial.Leases!.Current); // never armed again
    }

    [Fact]
    public void A_resumed_hunt_reads_each_until_kind_already_true_from_its_saved_progress_her_level_or_her_pack()
    {
        var (w, dial) = LeaseRig();
        var g = HuntGround;
        var at = dial.Utc;
        dial.Level = 7;
        w.Run(dial.Scenario!, frames: 1); // one frame: the run holds her session, so her pack is read
        var wcid = GroundCatalog.Get(Den).Supplies.Stock[0].Wcid;
        var held = dial.Scenario!.HeldCountOf(wcid);
        Assert.True(held > 0, "the rig's pack holds none of its first stock line");
        foreach (var (line, lease, already, evidence) in new (string, LeaseProgress?, bool, string)[]
        {
            ($"hunt {g} kills 5", new(5, 0, at, at, null), true, "kills 5 of 5"),
            ($"hunt {g} kills 5", new(4, 0, at, at, null), false, string.Empty),
            ($"hunt {g} kills 5", null, false, string.Empty),
            ($"hunt {g} minutes 2", new(9, 120, at, at, null), true, "fight 120 s of 120 s from the first kill"),
            ($"hunt {g} minutes 2", new(9, 119, at, at, null), false, string.Empty),
            ($"hunt {g} level 7", null, true, "level 7 of 7 (PropertyInt 25)"),
            ($"hunt {g} level 8", null, false, string.Empty),
            ($"hunt {g} item {held} {wcid}", null, true, $"held {held} of {held} of {wcid}"),
            ($"hunt {g} item {held + 1} {wcid}", null, false, string.Empty),
        })
        {
            var runner = LeaseRunner(dial, NullLogSink.Instance, BookOf(0x50000001, SavedHunt("h1", line, CommandEntryState.Waiting, "waiting", lease)));
            runner.Tick();
            var entry = runner.History.Count > 0 ? null : runner.Active;
            if (already)
            {
                Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (runner.History[^1].State, runner.History[^1].Name));
            }
            else
            {
                Assert.Equal(CommandEntryState.Waiting, entry?.State); // not already: asked of the run
                dial.Scenario.CancelOrder("the next row");
            }

            if (already)
            {
                Assert.Contains("read first: " + evidence, Assert.Single(runner.BookDeskEntries).Detail, StringComparison.Ordinal);
            }
        }
    }
}

/// <summary>A dial over one scenario the test never steps unless it says so, every reading settable, with the scenario's own lease holder.</summary>
internal sealed class LeaseDial(AutopilotScenario scenario, OrderLeases leases) : ICommandDial
{
    public AutopilotScenario? Scenario { get; set; } = scenario;

    public AutopilotMode Mode { get; set; } = AutopilotMode.Running;

    public bool PersonHold { get; private set; }

    public bool InterruptedByOrder => false;

    public bool KillSwitch { get; set; }

    public AutopilotTask Task => AutopilotTask.Job;

    public int Seats => 0;

    public double Now { get; set; }

    public DateTimeOffset Utc { get; set; } = new(2026, 11, 22, 18, 0, 0, TimeSpan.Zero);

    public int Level { get; set; } = 1;

    public uint CharacterGuid => 0x50000001;

    public string? CharacterName => MageTemplate.CharacterName;

    public bool AuditDone => true;

    public string LastDecision { get; set; } = "the lease dial";

    public OrderLeases? Leases { get; } = leases;

    public OrderPolicy? Policy { get; set; }

    /// <summary>The items she holds by guid, with their names and whether worn (<see cref="ICommandDial.Held"/>): empty unless the test fills it.</summary>
    public Dictionary<uint, (string Name, bool Worn)> HeldItems { get; } = [];

    public (string Name, bool Worn)? Held(uint guid) => HeldItems.TryGetValue(guid, out var held) ? held : null;

    public bool MoveOnWaiting { get; set; }

    public string? UseTask(AutopilotTask task) => null;

    public string Start(bool person) => "started";

    public string StopHere(string via)
    {
        (PersonHold, Mode) = (true, AutopilotMode.Interrupted);
        return "stopped where she stands";
    }

    public bool PauseByOrder(string via) => false;

    public void StopHome(string via) => Mode = AutopilotMode.Stopping;

    public string? AskSeat(AutopilotTask task, string why) => "seat-rate";
}

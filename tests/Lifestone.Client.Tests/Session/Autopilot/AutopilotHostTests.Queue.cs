using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S3 (docs/instructions.md section 4): the runner's one queue over the dial. Orders that cannot run yet are held, not drained, and a queued ladder starts the run past them; an instruction's items are one group, queued
/// all or none and started in order; a model's repeat is refused by name and a person's never; the cap, an item's life, the stops and the kill switch, the queue's edits, its membership version and its history.
/// </summary>
public sealed partial class AutopilotHostTests
{
    private static CommandItem[] QueueItems(string group, params string[] lines) => [.. lines.Select((line, i) => new CommandItem(line, group + "." + (i + 1).ToString(CultureInfo.InvariantCulture)))];

    /// <summary>A rig whose dial runs and fights, with its runner.</summary>
    private Rig QueueRigFighting(out CommandRunner runner, List<string>? lines = null)
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        runner = Runner(rig, lines);
        rig.Host.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting()));
        return rig;
    }

    private static void QueueTicks(Rig rig, CommandRunner runner, int frames)
    {
        for (var i = 0; i < frames; i++)
        {
            rig.Frame();
            runner.Tick();
        }
    }

    [Fact]
    public void A_held_head_stays_queued_and_is_not_held_again_every_frame()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var lines = new List<string>();
        var runner = Runner(rig, lines);

        var trip = runner.Submit("trip", "chat", person: true); // the dial is off; no order is active, and the join must not throw
        Assert.Equal((CommandEntryState.Queued, "held:not-running", true), (trip.State, trip.Name, trip.IsHeld));
        Assert.Contains("it waits in the queue until she runs again", trip.Detail, StringComparison.Ordinal);
        Assert.Contains(lines, l => l.Contains("held:not-running", StringComparison.Ordinal));
        Assert.Null(runner.Active);

        var (queue, membership, version, said) = (runner.QueueVersion, runner.MembershipVersion, trip.Version, lines.Count);
        QueueTicks(rig, runner, 60);
        Assert.Equal((queue, membership, version, said), (runner.QueueVersion, runner.MembershipVersion, trip.Version, lines.Count)); // a held head is held once, not every frame
        Assert.Equal(AutopilotMode.Off, rig.Host.Mode);

        var held = new Dictionary<string, int> { ["stale"] = 9 };
        runner.CountHeld(held);
        Assert.Equal(new Dictionary<string, int> { ["not-running"] = 1 }, held);
        Assert.Contains("queued 1 (1 held)", runner.StatusLine(), StringComparison.Ordinal);
        Assert.Contains("(held:not-running)", runner.Submit("/queue", "chat", person: true).Detail, StringComparison.Ordinal);
        rig.Host.Dispose();
    }

    [Fact]
    public void Trip_then_ladder_queued_while_done_holds_the_trip_the_ladder_starts_the_run_and_then_the_trip_is_taken()
    {
        var rig = QueueRigFighting(out var runner);
        rig.Host.Toggle(rig.View); // a clean stop: the run ends done
        Assert.True(RunOrders(rig, runner, () => rig.Host.Mode == AutopilotMode.Done));

        var trip = runner.Submit("trip", "desk", "t", by: "lead");
        Assert.Equal((CommandEntryState.Queued, "held:not-running"), (trip.State, trip.Name));
        var ladder = runner.Submit("ladder", "desk", "l", by: "lead"); // it passes its checks from done, past the held head
        Assert.Same(ladder, runner.Active);
        Assert.Equal([trip], runner.Queued);

        Assert.True(RunOrders(rig, runner, () => trip.State != CommandEntryState.Queued), "the held trip was never taken");
        Assert.Equal((CommandEntryState.Done, "ladder"), (ladder.State, ladder.Name));
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode);
        Assert.True(RunOrders(rig, runner, () => trip.Final), "the trip never ended");
        Assert.Equal((CommandEntryState.Done, "trip-done"), (trip.State, trip.Name));
        Assert.Equal(["l", "t"], runner.History.Select(h => h.Id));
        rig.Host.Dispose();
    }

    [Fact]
    public void Home_then_ladder_then_trip_still_runs_in_order()
    {
        var rig = QueueRigFighting(out var runner);
        var home = runner.Submit("home", "desk", "h", by: "lead");
        var ladder = runner.Submit("ladder", "desk", "l", by: "lead");
        var trip = runner.Submit("trip", "desk", "t", by: "lead");
        Assert.Equal((CommandEntryState.Running, "recalling"), (home.State, home.Name));
        Assert.Equal(["queued", "queued"], runner.Queued.Select(e => e.Name)); // behind an active order nothing is marked held

        Assert.True(RunOrders(rig, runner, () => trip.Final), "the trip never ended");
        Assert.Equal((CommandEntryState.Done, "home"), (home.State, home.Name));
        Assert.Equal((CommandEntryState.Done, "ladder"), (ladder.State, ladder.Name));
        Assert.Equal((CommandEntryState.Done, "trip-done"), (trip.State, trip.Name));
        Assert.Equal(["h", "l", "t"], runner.History.Select(h => h.Id));
        rig.Host.Dispose();
    }

    [Fact]
    public void A_model_trip_under_another_task_is_held_not_job_and_taken_once_a_ladder_runs_the_job()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        Assert.Null(rig.Host.UseTask(AutopilotTask.Errand));

        var trip = runner.Submit("trip", "desk", "t", by: "director");
        Assert.Equal((CommandEntryState.Queued, "held:not-job"), (trip.State, trip.Name)); // not-job is read before the mode
        var held = new Dictionary<string, int>();
        runner.CountHeld(held);
        Assert.Equal(new Dictionary<string, int> { ["not-job"] = 1 }, held);

        var ladder = runner.Submit("ladder", "desk", "l", by: "director");
        Assert.Same(ladder, runner.Active);
        Assert.True(RunOrders(rig, runner, () => trip.State != CommandEntryState.Queued), "the held trip was never taken");
        Assert.Equal((CommandEntryState.Done, "ladder"), (ladder.State, ladder.Name));
        Assert.Equal(AutopilotTaskKind.Job, rig.Host.Task.Kind);
        Assert.Contains(trip.State, new[] { CommandEntryState.Waiting, CommandEntryState.Running, CommandEntryState.Done });
        rig.Host.Dispose();
    }

    [Fact]
    public void After_a_persons_stop_their_own_trip_is_held_until_their_auto_and_a_models_is_refused()
    {
        var rig = QueueRigFighting(out var runner);
        runner.StopByPerson("/stop");
        Assert.Equal((AutopilotMode.Interrupted, true), (rig.Host.Mode, rig.Host.PersonHold));

        var trip = runner.Submit("trip", "chat", person: true);
        Assert.Equal((CommandEntryState.Queued, "held:not-running"), (trip.State, trip.Name));
        Assert.Contains("a person stopped it", trip.Detail, StringComparison.Ordinal);
        var model = runner.Submit("rebuff", "desk", "r", by: "director");
        Assert.Equal((CommandEntryState.Refused, "person-stopped"), (model.State, model.Name));

        rig.Host.PersonPressed(); // their /auto
        rig.Host.Toggle(rig.View, reason: AutopilotHostLogic.ResumeReason);
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode);
        runner.Tick();
        Assert.Same(trip, runner.Active);
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (trip.State, trip.Name));
        rig.Host.Dispose();
    }

    [Fact]
    public void The_intent_keys_join_the_trips_four_names_and_split_rebuff_quest_and_the_tasks()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        string? Intent(string line)
        {
            var entry = runner.Submit(line, "desk", dryRun: true);
            Assert.True(entry.State is CommandEntryState.Checked or CommandEntryState.Answered, $"{line}: {entry.State} {entry.Name}: {entry.Detail}");
            return entry.Intent;
        }

        Assert.Equal(["trip", "trip", "trip", "trip", "trip"], new[] { "trip", "sell", "restock", "learn", "learn plan" }.Select(Intent));
        Assert.Equal(["rebuff|self", "rebuff|self", "rebuff|bot"], new[] { "rebuff", "rebuff SELF", "rebuff bot" }.Select(Intent));
        Assert.Equal(["home", "home", "ladder", "den"], new[] { "home", "recall", "ladder", "den" }.Select(Intent));
        Assert.Equal("quest|tusk-female", Intent("quest tusk-female"));
        Assert.Equal("quest|tusk-female|1", Intent("quest-step tusk-female 1"));
        Assert.Null(Intent("status"));
        Assert.Empty(runner.Queued); // dry runs queue nothing
        Assert.Empty(runner.History); // and are not kept
        rig.Host.Dispose();
    }

    [Fact]
    public void A_models_repeat_of_a_live_order_is_refused_same_intent_and_a_persons_never_is()
    {
        var rig = QueueRigFighting(out var runner);
        var first = runner.Submit("trip", "desk", "d1", by: "director");
        Assert.Equal(CommandEntryState.Waiting, first.State);

        var again = runner.Submit("trip", "desk", "d2", by: "lead"); // whoever wrote it
        Assert.Equal((CommandEntryState.Refused, "same-intent:d1"), (again.State, again.Name));
        Assert.Equal("same-intent:d1", runner.Submit("sell", "desk", "d3", by: "director").Name); // the trip's four names are one act
        Assert.Equal("same-intent:d1", runner.Submit("trip", "desk", "d4", by: "director", dryRun: true).Name); // a dry run does every check

        var person = runner.Submit("trip", "chat", person: true);
        Assert.Equal(CommandEntryState.Queued, person.State); // a person's order is never refused for it
        Assert.Equal("person", person.By);

        var rebuff = runner.Submit("rebuff", "desk", "r1", by: "director");
        Assert.Equal(CommandEntryState.Queued, rebuff.State);
        Assert.Equal("same-intent:r1", runner.Submit("rebuff self", "desk", "r2", by: "director").Name);
        Assert.Equal(CommandEntryState.Queued, runner.Submit("rebuff bot", "desk", "r3", by: "director").State); // the bot's is another act

        runner.Submit("clear", "chat", person: true); // the person's /clear takes every queued order off
        Assert.Null(runner.Cancel(first, "test"));
        var later = runner.Submit("trip", "desk", "d5", by: "director"); // the first has ended: a new one is taken
        Assert.Equal(CommandEntryState.Waiting, later.State);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_group_is_queued_whole_in_order_and_its_items_start_one_after_another()
    {
        var rig = QueueRigFighting(out var runner);
        var result = runner.SubmitGroup(QueueItems("g", "trip", "rebuff"), "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Null(result.Refusal);
        Assert.Null(result.FailedItem);
        var (trip, rebuff) = (result.Entries[0], result.Entries[1]);
        Assert.Equal(("g.1", "g", 1, "director", CommandRunner.OnFailStopGroup), (trip.Id, trip.Group, trip.Item, trip.By, trip.OnFail));
        Assert.Equal(("g.2", "g", 2, false), (rebuff.Id, rebuff.Group, rebuff.Item, rebuff.Person));
        Assert.Equal((CommandEntryState.Waiting, CommandEntryState.Queued), (trip.State, rebuff.State));
        Assert.Same(trip, runner.Active);

        Assert.True(RunOrders(rig, runner, () => rebuff.Final), "the group never ended");
        Assert.Equal((CommandEntryState.Done, CommandEntryState.Done), (trip.State, rebuff.State));
        Assert.Equal(["g.1", "g.2"], runner.History.Select(h => h.Id));
        Assert.All(runner.History, h => Assert.Equal(("g", "director"), (h.Group, h.By)));
        rig.Host.Dispose();
    }

    [Fact]
    public void A_ladder_item_starts_the_run_its_held_earlier_items_wait_for_and_any_other_item_never_overtakes()
    {
        var rig = QueueRigFighting(out var runner);
        rig.Host.Toggle(rig.View); // a clean stop: the run ends done
        Assert.True(RunOrders(rig, runner, () => rig.Host.Mode == AutopilotMode.Done));

        var never = runner.SubmitGroup(QueueItems("r", "trip", "rebuff"), "r", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        var (first, rebuff) = (never.Entries[0], never.Entries[1]);
        Assert.Equal(("held:not-running", "queued"), (first.Name, rebuff.Name)); // the rebuff passes no check of its own here, and waits for item 1: skipped, not marked
        QueueTicks(rig, runner, 40);
        Assert.Null(runner.Active);
        Assert.Equal(AutopilotMode.Done, rig.Host.Mode);
        Assert.Equal([first, rebuff], runner.Queued);
        Assert.Null(runner.CancelItem("r.1", "director", owner: false));
        Assert.Equal((CommandEntryState.Cancelled, "group-failed:r.1"), (rebuff.State, rebuff.Name));

        var result = runner.SubmitGroup(QueueItems("g", "trip", "ladder"), "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        var (trip, ladder) = (result.Entries[0], result.Entries[1]);
        Assert.Equal((CommandEntryState.Queued, "held:not-running"), (trip.State, trip.Name));
        Assert.Same(ladder, runner.Active); // item 1 is only held: the ladder starts the run it waits for
        Assert.True(RunOrders(rig, runner, () => trip.Final), "the held trip was never taken");
        Assert.Equal((CommandEntryState.Done, "ladder"), (ladder.State, ladder.Name));
        Assert.Equal((CommandEntryState.Done, "trip-done"), (trip.State, trip.Name));
        Assert.Equal(["g.2", "g.1"], runner.History.Where(h => h.Group == "g").Select(h => h.Id));
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode);
        rig.Host.Dispose();
    }

    [Fact]
    public void Home_is_never_held_for_the_mode_so_home_ladder_trip_from_done_goes_on_and_a_persons_home_never_stops_a_later_start()
    {
        var rig = QueueRigFighting(out var runner);
        rig.Host.Toggle(rig.View); // a clean stop: the run ends done
        Assert.True(RunOrders(rig, runner, () => rig.Host.Mode == AutopilotMode.Done));

        var group = runner.SubmitGroup(QueueItems("g", "home", "ladder", "trip"), "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        var (home, ladder, trip) = (group.Entries[0], group.Entries[1], group.Entries[2]);
        Assert.Equal((CommandEntryState.Done, "already"), (home.State, home.Name)); // nothing runs to recall: done at once, and the group goes on
        Assert.Contains("nothing runs to recall", home.Detail, StringComparison.Ordinal);
        Assert.Same(ladder, runner.Active);
        Assert.True(RunOrders(rig, runner, () => trip.Final), "the trip never ended");
        Assert.Equal((CommandEntryState.Done, "ladder"), (ladder.State, ladder.Name));
        Assert.Equal((CommandEntryState.Done, "trip-done"), (trip.State, trip.Name));
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode); // the run the ladder started was never recalled by the home
        rig.Host.Dispose();

        var off = new Rig(output, Den, new AutopilotOptions());
        var orders = Runner(off);
        var mine = orders.Submit("home", "chat", person: true);
        Assert.Equal((CommandEntryState.Done, "already"), (mine.State, mine.Name));
        Assert.Empty(orders.Queued);
        off.Host.Toggle(off.View); // their /auto, later
        QueueTicks(off, orders, 20);
        Assert.Equal(AutopilotMode.Running, off.Host.Mode); // a person's /home has no life and waits for no start to stop it
        off.Host.Dispose();
    }

    [Fact]
    public void A_refused_group_queues_nothing_and_names_its_failing_item()
    {
        var rig = QueueRigFighting(out var runner);
        var membership = runner.MembershipVersion;
        var bad = runner.SubmitGroup(QueueItems("g", "trip", "quest no-such-quest", "rebuff"), "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("unknown-quest", 2), (bad.Refusal, bad.FailedItem));
        Assert.Equal(["group-refused:g.2", "unknown-quest", "group-refused:g.2"], bad.Entries.Select(e => e.Name));
        Assert.All(bad.Entries, e => Assert.Equal(CommandEntryState.Refused, e.State));
        Assert.Empty(runner.Queued);
        Assert.Null(runner.Active);
        Assert.Equal(membership, runner.MembershipVersion);

        var twice = runner.SubmitGroup(QueueItems("h", "trip", "sell"), "h", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("same-intent:h.1", 2), (twice.Refusal, twice.FailedItem)); // two equal items refuse the whole group
        var control = runner.SubmitGroup(QueueItems("c", "trip", "status"), "c", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("not-an-item", 2), (control.Refusal, control.FailedItem));
        var stub = runner.SubmitGroup(QueueItems("s", "trip", "heal"), "s", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("not-built", 2), (stub.Refusal, stub.FailedItem)); // a stub command refuses its whole group
        var villa = runner.SubmitGroup(QueueItems("v", "villa sometimes"), "v", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("bad-args", 1), (villa.Refusal, villa.FailedItem)); // the villa row's line check: step or owned
        var until = runner.SubmitGroup(QueueItems("u", "trip", "hunt " + Den), "u", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("until-required", 2), (until.Refusal, until.FailedItem)); // a hunt with no end refuses its whole group

        var none = runner.SubmitGroup([], "e", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("bad-args", (int?)null, 0), (none.Refusal, none.FailedItem, none.Entries.Count));
        Assert.Equal("bad-args", runner.SubmitGroup(QueueItems("o", "trip"), "o", "director", "desk", dryRun: false, "sometimes", front: false, lifeUtc: null).Refusal);
        Assert.Empty(runner.Queued);

        var live = runner.SubmitGroup(QueueItems("g2", "trip"), "g2", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Null(live.Refusal);
        Assert.Equal("bad-id", runner.SubmitGroup(QueueItems("g2", "home"), "g2", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null).Refusal);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_group_dry_run_does_every_check_says_what_would_be_held_and_queues_nothing()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var dry = runner.SubmitGroup(QueueItems("d", "trip", "ladder"), "d", "director", "desk", dryRun: true, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Null(dry.Refusal);
        Assert.All(dry.Entries, e => Assert.Equal((CommandEntryState.Checked, "dry-run"), (e.State, e.Name)));
        Assert.Equal(["would be held: not-running", "every check passed; nothing was done"], dry.Entries.Select(e => e.Detail));
        Assert.Empty(runner.Queued);
        Assert.Empty(runner.History);

        var lone = runner.Submit("trip", "desk", "x", by: "director", dryRun: true);
        Assert.Equal((CommandEntryState.Checked, "would be held: not-running"), (lone.State, lone.Detail));

        rig.View.Actions.KillSwitch = true;
        var killed = runner.SubmitGroup(QueueItems("k", "trip"), "k", "director", "desk", dryRun: true, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("kill-switch", 1), (killed.Refusal, killed.FailedItem));
        rig.View.Actions.KillSwitch = false;
        rig.Host.Dispose();
    }

    [Fact]
    public void A_failed_item_ends_the_rest_of_a_stop_group_group_and_next_lets_the_rest_go_on()
    {
        var rig = QueueRigFighting(out var runner);
        var stop = runner.SubmitGroup(QueueItems("s", "rebuff bot", "home"), "s", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal((CommandEntryState.Refused, "bot-off"), (stop.Entries[0].State, stop.Entries[0].Name)); // the run refuses the bot's order at its turn
        Assert.Equal((CommandEntryState.Cancelled, "group-failed:s.1"), (stop.Entries[1].State, stop.Entries[1].Name));

        var next = runner.SubmitGroup(QueueItems("n", "rebuff bot", "trip"), "n", "director", "desk", dryRun: false, CommandRunner.OnFailNext, front: false, lifeUtc: null);
        Assert.Equal("bot-off", next.Entries[0].Name);
        Assert.Equal(CommandEntryState.Waiting, next.Entries[1].State); // on_fail next: the rest goes on
        Assert.Same(next.Entries[1], runner.Active);

        var cancel = runner.SubmitGroup(QueueItems("c", "rebuff", "home"), "c", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Null(runner.CancelItem("c.1", "director", owner: false)); // a queued item cancelled is an end that is not done
        Assert.Equal((CommandEntryState.Cancelled, "cancelled"), (cancel.Entries[0].State, cancel.Entries[0].Name));
        Assert.Equal((CommandEntryState.Cancelled, "group-failed:c.1"), (cancel.Entries[1].State, cancel.Entries[1].Name));
        rig.Host.Dispose();
    }

    [Fact]
    public void A_taken_item_cannot_be_cancelled_and_the_rest_of_its_group_is_taken_off()
    {
        var rig = QueueRigFighting(out var runner);
        var group = runner.SubmitGroup(QueueItems("g", "trip", "rebuff", "home"), "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        var trip = group.Entries[0];
        Assert.True(RunOrders(rig, runner, () => trip.State == CommandEntryState.Running), "the trip was never taken");

        Assert.Equal("too-late", runner.CancelItem("g.1", "director", owner: false));
        Assert.Equal(CommandEntryState.Running, trip.State); // a taken station is never cut
        Assert.Equal(["group-cancelled:g.1", "group-cancelled:g.1"], group.Entries.Skip(1).Select(e => e.Name));
        Assert.Empty(runner.Queued);
        Assert.True(RunOrders(rig, runner, () => trip.Final));
        Assert.Equal((CommandEntryState.Done, "trip-done"), (trip.State, trip.Name));
        Assert.Equal("too-late", runner.CancelItem("g.1", "director", owner: false)); // ended: in the history
        rig.Host.Dispose();
    }

    [Fact]
    public void An_item_still_queued_or_held_past_its_life_ends_expired()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var person = runner.Submit("rebuff bot", "chat", person: true); // no life: the desk's own rules (held: a home is never held, it is done at once)
        var life = rig.View.Clock.Time.GetUtcNow().AddSeconds(5);
        var group = runner.SubmitGroup(QueueItems("g", "trip", "rebuff"), "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, life);
        Assert.Equal([life, life], group.Entries.Select(e => e.LifeUtc!.Value));
        Assert.Equal(("held:not-running", "queued"), (group.Entries[0].Name, group.Entries[1].Name));

        Assert.True(RunOrders(rig, runner, () => group.Entries[0].Final, frames: 400), "the items never expired");
        Assert.True(rig.View.Clock.Time.GetUtcNow() >= life);
        Assert.All(group.Entries, e => Assert.Equal((CommandEntryState.Cancelled, "expired"), (e.State, e.Name))); // each its own end, none named for another's
        Assert.Equal([person], runner.Queued);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_models_stop_takes_off_the_models_entries_and_a_persons_stay()
    {
        var rig = QueueRigFighting(out var runner);
        var trip = runner.Submit("trip", "chat", person: true);
        var rebuff = runner.Submit("rebuff", "desk", "r", by: "director");
        var home = runner.Submit("home", "chat", person: true);
        Assert.Same(trip, runner.Active);

        var stop = runner.StopAll("director", "order-x");
        Assert.Equal((1, false, true), (stop.Cancelled, stop.WasRunning, stop.PersonRuns)); // a person's order runs: the run is not asked to stop
        Assert.Contains("the run is not stopped while it runs; a person stops it with /stop", stop.Line, StringComparison.Ordinal);
        Assert.Equal((CommandEntryState.Cancelled, "stopped-by-director"), (rebuff.State, rebuff.Name));
        Assert.Same(trip, runner.Active);
        Assert.Equal([home], runner.Queued);
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode);

        Assert.True(RunOrders(rig, runner, () => trip.Final), "the person's trip never ended");
        Assert.Equal((CommandEntryState.Done, "trip-done"), (trip.State, trip.Name)); // a model's stop never ends a person's work: it ran on to its own end
        Assert.True(RunOrders(rig, runner, () => home.Final), "the person's home never ended");
        Assert.Equal((CommandEntryState.Done, "home"), (home.State, home.Name)); // and their queued order after it too

        var fresh = QueueRigFighting(out var orders);
        var model = orders.Submit("trip", "desk", "t", by: "director");
        var person = orders.Submit("rebuff", "chat", person: true);
        Assert.Equal(CommandEntryState.Waiting, model.State);
        var recall = orders.StopAll("director", "order-y");
        Assert.Equal((1, true, false), (recall.Cancelled, recall.WasRunning, recall.PersonRuns)); // a model's order was active: the run stops and recalls home
        Assert.Equal((CommandEntryState.Cancelled, "stopped-by-director"), (model.State, model.Name)); // waiting, not taken: cancelled
        Assert.Null(fresh.Host.Scenario!.Order);
        Assert.Equal(AutopilotMode.Stopping, fresh.Host.Mode);
        Assert.True(RunOrders(fresh, orders, () => fresh.Host.Mode == AutopilotMode.Done), "the run never ended at home");
        QueueTicks(fresh, orders, 5);
        Assert.Equal([person], orders.Queued); // a person's queued order stays, held until she runs again
        Assert.Equal((CommandEntryState.Queued, "held:not-running"), (person.State, person.Name));
        rig.Host.Dispose();
        fresh.Host.Dispose();
    }

    [Fact]
    public void A_models_exit_ends_every_models_entry_exited_by_its_writer_keeps_a_persons_and_asks_the_dial_for_nothing()
    {
        // M7 slice S3 (the desk's exit, the owner's ruling of 2026-11-22): the models' entries end by the exit's own name; unlike StopAll the run is not asked to stop here (the desk's leave does that next).
        var rig = QueueRigFighting(out var runner);
        var trip = runner.Submit("trip", "desk", "t", by: "director");
        var person = runner.Submit("rebuff", "chat", person: true);
        var home = runner.Submit("home", "desk", "h", by: "helper");
        Assert.Same(trip, runner.Active);
        Assert.Equal(CommandEntryState.Waiting, trip.State);

        var n = runner.ExitBy("owner", "steer-x");
        Assert.Equal(2, n);
        Assert.Equal((CommandEntryState.Cancelled, "exited-by-owner"), (trip.State, trip.Name)); // waiting, not taken: cancelled
        Assert.Equal((CommandEntryState.Cancelled, "exited-by-owner"), (home.State, home.Name)); // every model's, not only the writer's own
        Assert.Null(runner.Active);
        Assert.Equal([person], runner.Queued);
        Assert.Equal((CommandEntryState.Queued, "queued"), (person.State, person.Name));
        Assert.Null(rig.Host.Scenario!.Order); // the trip asked of the run was taken back
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode); // no stop asked
        Assert.Contains(runner.History, h => h is { Id: "t", Name: "exited-by-owner", State: CommandEntryState.Cancelled });

        Assert.Equal(0, runner.ExitBy("owner", "steer-y")); // a repeat ends nothing more, and a person's order still stays
        Assert.Equal([person], runner.Queued);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_desk_stop_is_done_whether_or_not_she_runs_and_takes_off_only_the_models_entries()
    {
        // M7 slice S3: a desk stop while not running was refused not-running after it had emptied the queue; it is one StopAll now, done either way.
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var trip = runner.Submit("trip", "desk", "t", by: "lead");
        var person = runner.Submit("rebuff", "chat", person: true);
        var stop = runner.Submit("stop", "desk", "s", by: "lead");
        Assert.Equal((CommandEntryState.Done, "stopped"), (stop.State, stop.Name));
        Assert.Contains("1 order(s) taken off", stop.Detail, StringComparison.Ordinal);
        Assert.Equal((CommandEntryState.Cancelled, "stopped-by-lead"), (trip.State, trip.Name));
        Assert.Equal([person], runner.Queued);
        Assert.Equal(AutopilotMode.Off, rig.Host.Mode);
        rig.Host.Dispose();

        var running = QueueRigFighting(out var orders);
        var desk = orders.Submit("stop", "desk", "s2", by: "lead");
        Assert.Equal((CommandEntryState.Done, "stopping"), (desk.State, desk.Name));
        Assert.Equal(AutopilotMode.Stopping, running.Host.Mode);
        running.Host.Dispose();

        var theirs = QueueRigFighting(out var held);
        var trip2 = held.Submit("trip", "chat", person: true);
        var kept = held.Submit("stop", "desk", "s3", by: "lead");
        Assert.Equal((CommandEntryState.Done, CommandRunner.PersonOrderRuns), (kept.State, kept.Name)); // the answer says the run goes on while a person's order runs
        Assert.Contains("a person stops it with /stop", kept.Detail, StringComparison.Ordinal);
        Assert.Equal(AutopilotMode.Running, theirs.Host.Mode);
        Assert.Same(trip2, held.Active);
        theirs.Host.Dispose();
    }

    [Fact]
    public void The_kill_switch_empties_the_queue_once_each_time_it_is_turned_on()
    {
        var rig = QueueRigFighting(out var runner);
        var trip = runner.Submit("trip", "desk", "t", by: "director");
        var rebuff = runner.Submit("rebuff", "chat", person: true);
        var home = runner.Submit("home", "desk", "h", by: "director");
        Assert.Equal(CommandEntryState.Waiting, trip.State);

        rig.View.Actions.KillSwitch = true;
        runner.Tick();
        Assert.All(new[] { trip, rebuff, home }, e => Assert.Equal((CommandEntryState.Cancelled, "kill-switch"), (e.State, e.Name))); // the person's too
        Assert.Empty(runner.Queued);
        Assert.Null(runner.Active);
        var version = runner.QueueVersion;
        runner.Tick();
        Assert.Equal(version, runner.QueueVersion); // once per switch-on
        var refused = runner.Submit("rebuff", "desk", "r", by: "director");
        Assert.Equal((CommandEntryState.Refused, "kill-switch"), (refused.State, refused.Name));

        rig.View.Actions.KillSwitch = false;
        runner.Tick();
        var again = runner.Submit("rebuff", "chat", person: true);
        var later = runner.Submit("home", "desk", "h2", by: "director");
        Assert.Equal((CommandEntryState.Waiting, CommandEntryState.Queued), (again.State, later.State));
        rig.View.Actions.KillSwitch = true;
        runner.Tick();
        Assert.Equal(("kill-switch", "kill-switch"), (again.Name, later.Name)); // off and on again: it drops again
        rig.View.Actions.KillSwitch = false;
        rig.Host.Dispose();
    }

    [Fact]
    public void A_persons_stop_names_every_dropped_entry_person_stopped()
    {
        var rig = QueueRigFighting(out var runner);
        var trip = runner.Submit("trip", "desk", "t", by: "director");
        var group = runner.SubmitGroup(QueueItems("g", "rebuff", "home"), "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        var mine = runner.Submit("rebuff bot", "chat", person: true);
        runner.StopByPerson("/stop");
        Assert.All(new[] { trip, group.Entries[0], group.Entries[1], mine }, e => Assert.Equal((CommandEntryState.Cancelled, "person-stopped"), (e.State, e.Name)));
        rig.Host.Dispose();
    }

    [Fact]
    public void The_queue_edits_cancel_move_and_clear_only_their_own_writers_entries()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var a1 = runner.Submit("trip", "desk", "a1", by: "a");
        var a2 = runner.Submit("rebuff", "desk", "a2", by: "a");
        var a4 = runner.Submit("quest-step tusk-female 1", "desk", "a4", by: "a");
        var b1 = runner.Submit("rebuff bot", "desk", "b1", by: "b");
        var p1 = runner.Submit("rebuff", "chat", person: true);
        var a3 = runner.Submit("quest tusk-female", "desk", "a3", by: "a");
        Assert.All(new[] { a1, a2, a4, b1, p1, a3 }, e => Assert.True(e.IsHeld, $"{e.Label}: {e.Name}"));

        Assert.Equal("not-yours", runner.CancelItem("b1", "a", owner: false));
        Assert.Equal("not-yours", runner.CancelItem(p1.Id, "a", owner: true)); // a person's entry is never a model's to edit
        Assert.Equal("unknown-order", runner.CancelItem("zz", "a", owner: false));
        Assert.Null(runner.CancelItem("a1", "a", owner: false));
        Assert.Equal((CommandEntryState.Cancelled, "cancelled"), (a1.State, a1.Name));
        Assert.Equal("too-late", runner.CancelItem("a1", "a", owner: false));
        Assert.Equal([a2, a4, b1, p1, a3], runner.Queued);

        // A writer reorders only among its own entries: never past a person's entry nor another writer's (decision 1: FIFO across a person's and a model's items).
        var membership = runner.MembershipVersion;
        Assert.Null(runner.Move("a3", 0, "a", owner: false));
        Assert.Null(runner.Move("b1", 0, "b", owner: false));
        Assert.Null(runner.Move("a4", 99, "a", owner: false));
        Assert.Equal([a2, a4, b1, p1, a3], runner.Queued); // each clamped back to where it stood
        Assert.Equal(membership, runner.MembershipVersion);
        Assert.Null(runner.Move("a4", 0, "a", owner: false));
        Assert.Equal([a4, a2, b1, p1, a3], runner.Queued); // past its own entry
        Assert.True(runner.MembershipVersion > membership);
        Assert.Null(runner.Move("a4", 99, "a", owner: false));
        Assert.Equal([a2, a4, b1, p1, a3], runner.Queued); // back behind its own, and no further
        Assert.Equal("not-yours", runner.Move("a2", 0, "b", owner: false));
        Assert.Equal("not-yours", runner.Move(p1.Id, 0, "a", owner: true));

        // The owner moves any model's entry, past other writers', but never ahead of a person's entry.
        Assert.Null(runner.Move("a3", 0, "x", owner: true));
        Assert.Equal([a2, a4, b1, p1, a3], runner.Queued);
        Assert.Null(runner.Move("b1", -3, "x", owner: true));
        Assert.Equal([b1, a2, a4, p1, a3], runner.Queued);
        Assert.Null(runner.Move("b1", 99, "x", owner: true)); // behind a person's entry is allowed
        Assert.Equal([a2, a4, p1, a3, b1], runner.Queued);
        Assert.Null(runner.Move("b1", 0, "x", owner: true));
        Assert.Equal([a2, a4, p1, b1, a3], runner.Queued); // and ahead of it again is not
        Assert.Equal("unknown-order", runner.Move("zz", 0, "a", owner: false));
        Assert.Equal("too-late", runner.Move("a1", 0, "a", owner: false));

        Assert.Equal(3, runner.ClearBy("a", owner: false));
        Assert.Equal([p1, b1], runner.Queued);
        Assert.Equal(1, runner.ClearBy("x", owner: true)); // the owner clears every model's entry
        Assert.Equal([p1], runner.Queued);
        Assert.Equal((CommandEntryState.Cancelled, "cancelled"), (b1.State, b1.Name));
        rig.Host.Dispose();
    }

    [Fact]
    public void A_models_cancel_and_clear_lines_keep_its_writers_ownership_never_take_a_persons_entry_and_a_dry_run_changes_nothing()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var p1 = runner.Submit("trip", "chat", person: true);
        var p2 = runner.Submit("rebuff", "chat", person: true);
        var a1 = runner.Submit("quest tusk-female", "desk", "a1", by: "a");
        var b1 = runner.Submit("rebuff bot", "desk", "b1", by: "b");
        Assert.All(new[] { p1, p2, a1, b1 }, e => Assert.True(e.IsHeld, $"{e.Label}: {e.Name}"));

        var dryClear = runner.Submit("clear", "desk", "c0", dryRun: true, by: "a"); // the desk's command kind, as a dry run
        Assert.Equal((CommandEntryState.Checked, "dry-run"), (dryClear.State, dryClear.Name));
        Assert.Contains("would take off 1 queued order(s) (a1)", dryClear.Detail, StringComparison.Ordinal);
        var dryTheirs = runner.Submit("cancel " + p1.Id, "desk", "c1", dryRun: true, by: "a");
        Assert.Equal((CommandEntryState.Refused, "not-yours"), (dryTheirs.State, dryTheirs.Name));
        var dryMine = runner.Submit("cancel a1", "desk", "c2", dryRun: true, by: "a");
        Assert.Equal((CommandEntryState.Checked, "dry-run"), (dryMine.State, dryMine.Name));
        Assert.Contains("would cancel", dryMine.Detail, StringComparison.Ordinal);
        Assert.Equal([p1, p2, a1, b1], runner.Queued); // nothing was done
        Assert.Empty(runner.History);

        Assert.Equal((CommandEntryState.Refused, "not-yours"), Ended(runner.Submit("cancel " + p1.Id, "desk", "c3", by: "a")));
        Assert.Equal((CommandEntryState.Refused, "not-yours"), Ended(runner.Submit("cancel #" + p2.Number.ToString(CultureInfo.InvariantCulture), "desk", "c4", by: CommandRunner.OwnerBy))); // not even the owner's
        Assert.Equal((CommandEntryState.Refused, "not-yours"), Ended(runner.Submit("cancel b1", "desk", "c5", by: "a")));
        Assert.Equal((CommandEntryState.Refused, "unknown-order"), Ended(runner.Submit("cancel zz", "desk", "c6", by: "a")));
        var last = runner.Submit("cancel", "desk", "c7", by: "a"); // no argument: its own last entry, never the person's last
        Assert.Equal((CommandEntryState.Answered, "cancel"), (last.State, last.Name));
        Assert.Equal((CommandEntryState.Cancelled, "cancelled"), (a1.State, a1.Name));
        Assert.Contains("nothing to cancel", runner.Submit("cancel", "desk", "c8", by: "a").Detail, StringComparison.Ordinal);

        var cleared = runner.Submit("clear", "desk", "c9", by: "a");
        Assert.Equal((CommandEntryState.Answered, "clear"), (cleared.State, cleared.Name));
        Assert.Contains("0 queued order(s) taken off", cleared.Detail, StringComparison.Ordinal);
        Assert.Contains("1 queued order(s) taken off", runner.Submit("clear", "desk", "c10", by: CommandRunner.OwnerBy).Detail, StringComparison.Ordinal); // the owner's: every model's
        Assert.Equal((CommandEntryState.Cancelled, "cancelled"), (b1.State, b1.Name));
        Assert.Equal([p1, p2], runner.Queued); // a person's entries stay

        runner.Submit("/clear", "chat", person: true); // the person's own /clear keeps today's rule: every queued order
        Assert.Empty(runner.Queued);
        Assert.Equal((CommandEntryState.Cancelled, CommandEntryState.Cancelled), (p1.State, p2.State));
        rig.Host.Dispose();

        static (CommandEntryState, string) Ended(CommandEntry e) => (e.State, e.Name);
    }

    [Fact]
    public void A_models_order_is_refused_while_a_person_has_the_controls_by_their_own_reconnect_and_a_persons_is_held()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var foreign = 0;
        rig.Host.ForeignReconnects = () => foreign;
        rig.Host.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting()));
        foreign = 1; // the person pressed the disconnected screen's Reconnect: the dial yields, with no person's stop and no order's pause
        rig.Frame();
        Assert.Equal((AutopilotMode.Interrupted, false, false), (rig.Host.Mode, rig.Host.PersonHold, rig.Host.InterruptedByOrder));

        foreach (var line in new[] { "trip", "rebuff", "quest tusk-female", "home", "pause" })
        {
            var model = runner.Submit(line, "desk", "m-" + line.Replace(' ', '-'), by: "director");
            Assert.Equal((CommandEntryState.Refused, "person-stopped"), (model.State, model.Name)); // never held to wait out the person
            Assert.Contains("a person has the controls", model.Detail, StringComparison.Ordinal);
        }

        var mine = runner.Submit("trip", "chat", person: true);
        Assert.Equal((CommandEntryState.Queued, "held:not-running"), (mine.State, mine.Name));
        Assert.Equal([mine], runner.Queued);

        rig.Host.PersonPressed(); // their /auto
        rig.Host.Toggle(rig.View, reason: AutopilotHostLogic.ResumeReason);
        Assert.Equal(AutopilotMode.Running, rig.Host.Mode);
        runner.Tick();
        Assert.Same(mine, runner.Active);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_move_never_puts_an_item_before_an_earlier_item_of_its_group_nor_after_a_later_one()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var lone = runner.Submit("rebuff bot", "desk", "x", by: "director");
        var group = runner.SubmitGroup(QueueItems("g", "trip", "rebuff", "quest tusk-female"), "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        var (g1, g2, g3) = (group.Entries[0], group.Entries[1], group.Entries[2]);
        Assert.Equal([lone, g1, g2, g3], runner.Queued);

        Assert.Null(runner.Move("g.2", 0, "director", owner: false));
        Assert.Equal([lone, g1, g2, g3], runner.Queued); // not before item 1
        Assert.Null(runner.Move("g.2", 3, "director", owner: false));
        Assert.Equal([lone, g1, g2, g3], runner.Queued); // nor after item 3
        Assert.Null(runner.Move("x", 3, "director", owner: false));
        Assert.Equal([g1, g2, g3, lone], runner.Queued); // any other entry moves freely
        rig.Host.Dispose();
    }

    [Fact]
    public void The_membership_version_rises_only_when_an_entry_joins_leaves_moves_or_becomes_active()
    {
        var rig = QueueRigFighting(out var runner);
        var trip = runner.Submit("trip", "desk", "t", by: "director");
        Assert.Equal(CommandEntryState.Waiting, trip.State);
        var (membership, queue) = (runner.MembershipVersion, runner.QueueVersion);

        Assert.True(RunOrders(rig, runner, () => trip.State == CommandEntryState.Running), "the trip was never taken");
        Assert.True(runner.QueueVersion > queue); // waiting to taken is a change of state
        Assert.Equal(membership, runner.MembershipVersion); // and not of membership
        runner.Submit("status", "chat", person: true);
        Assert.Equal(membership, runner.MembershipVersion);

        var rebuff = runner.Submit("rebuff", "desk", "r", by: "director");
        Assert.Equal(membership + 1, runner.MembershipVersion); // it joined
        Assert.Null(runner.Cancel(rebuff, "test"));
        Assert.Equal(membership + 2, runner.MembershipVersion); // it left
        rig.Host.Dispose();
    }

    [Fact]
    public void The_history_keeps_the_newest_ended_entries_and_never_answers_or_dry_runs()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var quest = runner.Submit("quest no-such-quest", "desk", "q", by: "director");
        var first = Assert.Single(runner.History);
        Assert.Equal(new CommandHistoryEntry("q", "quest", null, "director", CommandEntryState.Refused, "unknown-quest", rig.View.Clock.Time.GetUtcNow()), first);
        Assert.Equal(CommandEntryState.Refused, quest.State);

        runner.Submit("status", "chat", person: true);
        runner.Submit("trip", "desk", "dry", dryRun: true);
        Assert.Single(runner.History);

        var refusedDry = runner.Submit("quest no-such-quest", "desk", "dq", dryRun: true, by: "director"); // a dry run refused is not kept either
        Assert.Equal((CommandEntryState.Refused, "unknown-quest", true), (refusedDry.State, refusedDry.Name, refusedDry.DryRun));
        var refusedGroup = runner.SubmitGroup(QueueItems("dg", "trip", "quest no-such-quest", "rebuff"), "dg", "director", "desk", dryRun: true, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("unknown-quest", 2), (refusedGroup.Refusal, refusedGroup.FailedItem));
        Assert.All(refusedGroup.Entries, e => Assert.Equal(CommandEntryState.Refused, e.State));
        rig.View.Actions.KillSwitch = true;
        Assert.Equal("kill-switch", runner.Submit("rebuff", "desk", "dk", dryRun: true, by: "director").Name);
        rig.View.Actions.KillSwitch = false;
        Assert.Single(runner.History);
        Assert.Equal("unknown-order", runner.CancelItem("dq", "director", owner: false)); // never kept, so never ended: unknown, not too-late

        var extra = InstructionLimits.HistoryCap + 5;
        for (var i = 1; i <= extra; i++)
        {
            runner.Submit("fly", "desk", "f" + i.ToString(CultureInfo.InvariantCulture));
        }

        Assert.Equal(InstructionLimits.HistoryCap, runner.History.Count);
        Assert.Equal("f" + (extra - InstructionLimits.HistoryCap + 1).ToString(CultureInfo.InvariantCulture), runner.History[0].Id); // the oldest kept
        Assert.Equal(("f" + extra.ToString(CultureInfo.InvariantCulture), (string?)null, "desk", "unknown-command"), (runner.History[^1].Id, runner.History[^1].Kind, runner.History[^1].By, runner.History[^1].Name)); // newest last
        rig.Host.Dispose();
    }

    [Fact]
    public void The_cap_counts_every_queued_entry_and_refuses_a_group_that_would_pass_it_whole()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        for (var i = 0; i < InstructionLimits.QueueCap - 1; i++)
        {
            Assert.Equal(CommandEntryState.Queued, runner.Submit("rebuff bot", "chat", person: true).State); // a person's entries count too (held while she is off)
        }

        var group = runner.SubmitGroup(QueueItems("g", "trip", "rebuff"), "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("queue-full", 2), (group.Refusal, group.FailedItem)); // item 2 would pass the cap
        Assert.Equal(["group-refused:g.2", "queue-full"], group.Entries.Select(e => e.Name));
        Assert.Equal(InstructionLimits.QueueCap - 1, runner.Queued.Count);

        Assert.Equal(CommandEntryState.Queued, runner.Submit("trip", "desk", "t", by: "director").State); // the last place
        var full = runner.Submit("rebuff", "chat", person: true);
        Assert.Equal((CommandEntryState.Refused, "queue-full"), (full.State, full.Name));
        Assert.Contains("TODO(m7-queue-cap)", full.Detail, StringComparison.Ordinal);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_group_at_the_front_goes_before_the_queue_and_behind_the_active_order()
    {
        var rig = QueueRigFighting(out var runner);
        var trip = runner.Submit("trip", "chat", person: true);
        var rebuff = runner.Submit("rebuff", "desk", "r", by: "lead");
        var front = runner.SubmitGroup(QueueItems("o", "home"), "o", "owner", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: true, lifeUtc: null);
        Assert.Same(trip, runner.Active);
        Assert.Equal([front.Entries[0], rebuff], runner.Queued);
        rig.Host.Dispose();
    }

    [Fact]
    public void A_den_run_that_ended_on_a_stop_that_was_asked_owes_the_ladder_nothing_and_one_that_ended_by_itself_starts_it_again()
    {
        // The real run ends, read through a dial whose modes the test sets (the den run's own task is not scripted in this rig).
        var (askedRig, asked) = EndedRun(new AutopilotOptions(), stop: true);
        var (ownRig, own) = EndedRun(new AutopilotOptions { Minutes = 0.5 }, stop: false);
        Assert.StartsWith("request:", asked.StopName, StringComparison.Ordinal);
        Assert.False(own.StopName?.StartsWith("request:", StringComparison.Ordinal) ?? true, own.StopName);

        foreach (var (run, owed) in new[] { (asked, false), (own, true) })
        {
            var dial = new SetDial();
            var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance);
            var den = runner.Submit("den", "chat", person: true);
            Assert.Equal((CommandEntryState.Waiting, "starting", 1), (den.State, den.Name, dial.Starts));
            runner.Tick();
            Assert.Equal((CommandEntryState.Running, "running", AutopilotTaskKind.DenRun), (den.State, den.Name, dial.Task.Kind)); // the den run's task began

            dial.Mode = AutopilotMode.Done; // the run ended: the dial asks the runner to claim it
            Assert.True(runner.ClaimEnd(run));
            Assert.Equal(run.Ok ? run.StopName : "failed:" + run.StopName, den.Name);
            runner.Tick();
            Assert.Equal((owed ? 2 : 1, owed ? AutopilotTaskKind.Job : AutopilotTaskKind.DenRun), (dial.Starts, dial.Task.Kind)); // only the den run's own end starts the ladder again
            Assert.Contains(owed ? "the ladder starts again" : "the ladder does not start again", den.Detail, StringComparison.Ordinal);
        }

        askedRig.Host.Dispose();
        ownRig.Host.Dispose();
    }

    [Fact]
    public void The_help_says_what_the_stops_take_off_and_that_orders_are_held_not_refused_while_she_is_not_running()
    {
        var runner = new CommandRunner(CommandRegistry.Default, new SetDial(), NullLogSink.Instance);
        string Help(string name) => string.Join(" ", runner.Submit("/help " + name, "chat", person: true).Lines);

        var stop = Help("stop");
        Assert.Contains("A person's /stop: she stops where she stands, the controls are theirs (only their /auto gives it back) and the queue is emptied", stop, StringComparison.Ordinal);
        Assert.Contains("the kill switch empties it as well", stop, StringComparison.Ordinal);
        Assert.Contains("A model's stop (from the desk) takes off the models' orders only: a person's stay", stop, StringComparison.Ordinal);
        Assert.Contains("recalls home unless a person's order runs", stop, StringComparison.Ordinal);
        Assert.Contains(CommandRunner.PersonOrderRuns, stop, StringComparison.Ordinal);
        Assert.DoesNotContain("Either way the queue is emptied", stop, StringComparison.Ordinal);

        var trip = Help("trip");
        Assert.Contains("held:not-running", trip, StringComparison.Ordinal);
        Assert.Contains("held:not-job", trip, StringComparison.Ordinal);
        Assert.DoesNotContain("else refused not-running", trip, StringComparison.Ordinal);
        Assert.Contains("already: nothing runs to recall", Help("home"), StringComparison.Ordinal);
        Assert.Contains("a pause is never held", Help("pause"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_dial_reads_the_character_guid_and_the_audit_of_the_run_in_hand()
    {
        // M7 slice S4: the two reads the order book's guid check and its held:resume gate take from the dial.
        var rig = new Rig(output, Den, new AutopilotOptions());
        IGameSessionView? session = null;
        var dial = new DialCommandTarget(rig.Host, () => session, _ => "pressed", _ => "stopped");
        Assert.Equal((0u, false), (dial.CharacterGuid, dial.AuditDone)); // no session yet, and no run in hand

        session = rig.View;
        Assert.Equal((ReducerHarness.PlayerGuid, false), (dial.CharacterGuid, dial.AuditDone));

        rig.Host.Toggle(rig.View); // the run begins: its start checks have not run
        Assert.NotNull(rig.Host.Scenario);
        Assert.False(dial.AuditDone);
        Assert.True(rig.RunUntil(() => rig.Host.Scenario!.Audits > 0), "the start audit never finished");
        Assert.True(dial.AuditDone);

        rig.Host.Toggle(rig.View); // a clean stop: the stopped run reads as audited, so a reader pairs it with the mode
        Assert.True(rig.RunUntil(() => rig.Host.Mode == AutopilotMode.Done), "the run never ended");
        Assert.Equal((AutopilotMode.Done, true), (dial.Mode, dial.AuditDone));
        rig.Host.Dispose();

        rig.World.LeaveWorld(); // a reconnect's reset: she is out of the world, with no guid
        Assert.Equal(0u, dial.CharacterGuid);
        rig.World.Relogin();
        Assert.Equal(ReducerHarness.PlayerGuid, dial.CharacterGuid);
    }

    [Fact]
    public void The_dial_reads_a_held_item_by_guid_and_the_process_policy()
    {
        // A pin's not-held check is the dial's, as the runner reads no game state (docs/instructions.md section 4, "Pins and keeps"). A ring (a test weenie and guid) in the pack, then worn.
        var options = new AutopilotOptions();
        var rig = new Rig(output, Den, options);
        IGameSessionView? session = null;
        var dial = new DialCommandTarget(rig.Host, () => session, _ => "pressed", _ => "stopped");
        Assert.Same(options.Policy, dial.Policy); // the process's one policy object, as the leases
        var ring = rig.World.Trip.Own("Test Ring", 9_001, 0x8, 10);
        rig.World.Trip.Vendor.Tick();
        Assert.Null(dial.Held(ring)); // no session: nothing is held

        session = rig.View;
        Assert.Equal(("Test Ring", false), dial.Held(ring));
        Assert.Null(dial.Held(0x80FFFFFF)); // not hers

        rig.World.Trip.Vendor.R.Server((p, s) => Lifestone.Tests.Shared.Net.AceM3Writers.WieldObject(p, s, ring, (int)EquipMask.FingerWearRight));
        rig.World.Trip.Vendor.Tick();
        Assert.Equal(("Test Ring", true), dial.Held(ring));
        rig.Host.Dispose();
    }

    [Fact]
    public void A_policy_order_with_no_order_book_is_refused_no_book_and_stores_nothing()
    {
        // Pins and keeps are a character's, saved in her order book; a run that binds none (another client holds the book) stores none.
        var log = new RecordingLogSink();
        var dial = new SetDial { Policy = new OrderPolicy() };
        dial.HeldItems[0x80000101] = ("Test Ring", true);
        var runner = new CommandRunner(CommandRegistry.Default, dial, log);
        runner.Tick();
        foreach (var (set, value) in new[] { ("pin", "0x80000101"), ("unpin", "0x80000101"), ("keep", "2434"), ("unkeep", "2434") })
        {
            var answer = runner.Policy(set, value, 1, "o1", person: false, dryRun: false);
            Assert.Equal((false, "no-book", 0L), (answer.Stored, answer.Name, answer.Revision));
            Assert.EndsWith("nothing was stored", answer.Detail, StringComparison.Ordinal);
        }

        Assert.Empty(dial.Policy.Pins);
        Assert.Empty(dial.Policy.Keeps);
        Assert.Equal(4, log.Entries.Count(e => e.Severity == LogSeverity.Warning && e.Message.Contains("refused no-book", StringComparison.Ordinal)));
        Assert.Empty(runner.Queued); // never a queue entry
        Assert.Empty(runner.History);
    }

    [Fact]
    public void The_policy_read_the_person_wear_guard_and_the_pinned_side_answer_with_no_pin_standing()
    {
        // The ring's mask (both finger bits, 0xC0000) and the guids are test arguments.
        var w = new AutopilotRig.ApWorld(Den, output);
        var run = w.Autopilot(new AutopilotOptions());
        run.ReadPolicy(w.Trip.View, "known state"); // built: an empty policy states nothing (PolicyReadTests)
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot policy: ", StringComparison.Ordinal));
        Assert.Equal(0, run.PolicyRead);

        // the guard's and the side plan's reads of pins are built (WearPlanSideTests, QuestStationCompiledTests): a person's wear of no piece the guard can read takes nothing off, a pinned side counts as taken
        var state = w.Trip.Vendor.State;
        var guard = CompiledWearGuard.Judge(state, w.Trip.Ground, new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>(), 0x80000101, personWear: true);
        Assert.Null(guard.Refusal);
        Assert.Empty(guard.TakeOff);
        Assert.Equal((uint)EquipMask.FingerWearLeft, WieldSlotChoice.Choose(state.Self.Inventory, 0xC0000, blocked: (uint)EquipMask.FingerWearRight));
        var plan = PathwardenWear.Plan(0x80000101, [], 0, 0xC0000, new HashSet<uint>(), _ => false);
        Assert.Empty(plan.TakeOff);
        Assert.Null(plan.Blocker);
    }

    [Fact]
    public void A_chat_or_desk_command_lives_six_hours_and_its_take_by_only_bounds_the_inbox()
    {
        // M7 slice S4, the life split: every entry that joins the queue has a life, its writer's or InstructionLimits.DefaultItemLife from its submission. A desk command no longer lives by its envelope's take-by
        // (the desk's take-by arm reads a null life only); an entry that never joins has none, so a queue edit's pause keeps its take-by.
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var utc = rig.View.Clock.Time.GetUtcNow();
        var chat = runner.Submit("trip", "chat", person: true); // the dial is off: each waits held not-running
        var desk = runner.Submit("rebuff", "desk", "c", by: "director", kind: "command");
        var named = runner.Submit("rebuff", "chat", person: true, lifeUtc: utc + TimeSpan.FromMinutes(5));
        Assert.All(new[] { chat, desk, named }, e => Assert.Equal((CommandEntryState.Queued, "held:not-running"), (e.State, e.Name)));
        Assert.Equal(utc + InstructionLimits.DefaultItemLife, chat.LifeUtc);
        Assert.Equal(utc + InstructionLimits.DefaultItemLife, desk.LifeUtc);
        Assert.Equal(utc + TimeSpan.FromMinutes(5), named.LifeUtc);
        Assert.Null(chat.Kind); // the chat names no report kind
        Assert.Equal("command", desk.Kind);

        var answered = runner.Submit("status", "chat", person: true);
        var dry = runner.Submit("trip", "chat", person: true, dryRun: true);
        var pause = runner.Submit("pause", "desk", "p", by: "director");
        Assert.All(new[] { answered, dry, pause }, e => Assert.True(e.Final && e.LifeUtc is null, $"{e.Id} {e.State}:{e.Name} has a life"));

        rig.World.Trip.Vendor.R.Tick(TimeSpan.FromMinutes(5).TotalSeconds + 1); // past the named life only
        runner.Tick();
        Assert.Equal((CommandEntryState.Cancelled, "expired"), (named.State, named.Name));
        Assert.Equal([chat, desk], runner.Queued);

        rig.World.Trip.Vendor.R.Tick(InstructionLimits.DefaultItemLife.TotalSeconds); // past the default life
        runner.Tick();
        Assert.All(new[] { chat, desk }, e => Assert.Equal((CommandEntryState.Cancelled, "expired"), (e.State, e.Name)));
        Assert.Empty(runner.Queued);
        Assert.Equal([named.Id, chat.Id, desk.Id], runner.History.Where(h => h.Name == "expired").Select(h => h.Id)); // each ended once, in the queue's order within a frame
        rig.Host.Dispose();
    }

    private (Rig Rig, AutopilotScenario Run) EndedRun(AutopilotOptions options, bool stop)
    {
        var rig = new Rig(output, Den, options);
        rig.Host.Toggle(rig.View);
        if (stop)
        {
            Assert.True(rig.RunUntil(() => rig.Fighting()));
            rig.Host.Stop("steer-x"); // a stop asked of the run (stop_home's road): it ends request:steer-x
        }

        Assert.True(rig.RunUntil(() => rig.Host.Mode == AutopilotMode.Done), "the run never ended");
        return (rig, rig.Host.Scenario!);
    }

    /// <summary>A dial whose mode the test sets: a start runs it, a choice of task takes, a stop and recall stops it.</summary>
    private sealed class SetDial : ICommandDial
    {
        public AutopilotMode Mode { get; set; } = AutopilotMode.Off;

        public bool PersonHold { get; set; }

        public bool InterruptedByOrder { get; set; }

        public bool KillSwitch { get; set; }

        public AutopilotScenario? Scenario => null;

        public AutopilotTask Task { get; set; } = AutopilotTask.Job;

        public int Seats => 0;

        public double Now { get; set; }

        public DateTimeOffset Utc { get; set; } = DateTimeOffset.UnixEpoch;

        public int Level { get; set; } = 1;

        public uint CharacterGuid { get; set; } = 0x50000001;

        public string? CharacterName { get; set; } = Lifestone.Client.Session.Mage.MageTemplate.CharacterName; // the book rigs' character (BookName)

        public bool AuditDone { get; set; } = true;

        public string LastDecision => "set by the test";

        public OrderLeases? Leases { get; set; }

        public OrderPolicy? Policy { get; set; }

        /// <summary>The items she holds by guid, with their names and whether worn (<see cref="ICommandDial.Held"/>): empty unless the test fills it.</summary>
        public Dictionary<uint, (string Name, bool Worn)> HeldItems { get; } = [];

        public (string Name, bool Worn)? Held(uint guid) => HeldItems.TryGetValue(guid, out var held) ? held : null;

        public bool MoveOnWaiting { get; set; }

        public int Starts { get; private set; }

        public string? UseTask(AutopilotTask task)
        {
            Task = task;
            return null;
        }

        public string Start(bool person)
        {
            Starts++;
            Mode = AutopilotMode.Running;
            return "started";
        }

        public string StopHere(string via) => "stopped where she stands";

        public bool PauseByOrder(string via) => false;

        public void StopHome(string via) => Mode = AutopilotMode.Stopping;

        public string? AskSeat(AutopilotTask task, string why) => "seat-rate";
    }
}

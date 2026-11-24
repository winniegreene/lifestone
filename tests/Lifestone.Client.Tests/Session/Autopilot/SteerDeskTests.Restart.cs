using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S4 (docs/instructions.md sections 4 and 5, checklist items B19 and B20): the desk after a restart and after a reopen. A second desk over the same folder takes over the runner's desk entries (the order book's,
/// here a live runner's: the book's load is the runner's own, tested beside it), keeps their ids and posts each one's current report; a desk closed on a fault no longer hears the dial and hands what it followed to the next
/// desk of the process, whose events and pictures go on numbering where it stopped.
/// </summary>
public sealed partial class SteerDeskTests
{
    /// <summary>The desk's <c>desk.waiting</c> list, as (id, kind).</summary>
    private static List<(string, string)> Waiting(DeskRig rig) =>
        [.. rig.Status.GetProperty("desk").GetProperty("waiting").EnumerateArray().Select(r => (r.GetProperty("id").GetString()!, r.GetProperty("kind").GetString()!))];

    /// <summary>Every event line's <c>seq</c>, in the file's order.</summary>
    private static List<long> Seqs(DeskRig rig) => [.. rig.Events.Select(e => JsonDocument.Parse(e).RootElement.GetProperty("seq").GetInt64())];

    // ------------------------------------------------------------------------------------------------ a fresh process (B19)

    [Fact]
    public void A_second_desk_over_the_same_disk_re_posts_the_runners_desk_items_and_keeps_their_ids()
    {
        // the first process: a model's instruction and two lone orders while the dial is off (every item held), an old Control order left running, an item's last report lost in the crash, an order never answered
        var first = InstructRig();
        Send(first, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        Send(first, "q", SteerKinds.RunQuest, new JsonObject { ["key"] = TuskKey }, 2);
        Send(first, "z.1", SteerKinds.Command, new JsonObject { ["line"] = "rebuff bot" }, 3);
        first.Turn();
        Assert.Equal(("running", "accepted"), first.Result("m1"));
        Assert.Equal(("running", "held:not-running"), first.Result("m1.1"));
        Assert.Equal(("running", "queued"), first.Result("m1.2"));
        Assert.Equal(("running", "held:not-running"), first.Result("q"));
        Assert.Equal(("running", "held:not-running"), first.Result("z.1"));
        first.Disk.Files["outbox/old.json"] = RunningReport("old", SteerKinds.StopHome, "asked");
        Assert.True(first.Disk.Files.Remove("outbox/m1.2.json"));
        Send(first, "late", SteerKinds.Ping, null, 4);

        // the review (desk-spool#4): a lone order's and an envelope's reports lost too, and an inbox file of each id left from before the restart (their takes lost with them)
        Assert.True(first.Disk.Files.Remove("outbox/q.json"));
        Assert.True(first.Disk.Files.Remove("outbox/m1.json"));
        Send(first, "q", SteerKinds.RunQuest, new JsonObject { ["key"] = TuskKey }, 8);
        Send(first, "m1", SteerKinds.Instruct, Body(Item("trip")), 9);

        // the second process: its runner holds the same entries (as its order book gives them), its desk is handed them, its spool keeps their ids
        var entries = first.Orders.Queued.ToList();
        Assert.Equal(["m1.1", "m1.2", "q", "z.1"], entries.Select(e => e.Id));
        var start = first.View.Clock.Time.GetUtcNow().AddSeconds(1);
        var keep = Ids([.. entries.Select(e => e.Id), .. entries.Select(e => e.Group).OfType<string>()]);
        var handover = DeskHandover.FromEntries(entries);
        Assert.Equal((3, 0L, 0L), (handover.Count, handover.EventsSeq, handover.PictureSeq)); // two lone orders and one group
        Assert.Equal(["m1", "q", "z.1"], handover.Answered.Order(StringComparer.Ordinal));
        var second = new DeskRig(output, observeOnly: true, orders: true, disk: first.Disk, start: start, runner: first.Orders, handover: handover, keep: keep);
        second.Advance((start - second.View.Clock.Time.GetUtcNow()).TotalSeconds + 1); // its clock past its own start
        Send(second, "m1.2", SteerKinds.Ping, null, 5); // read in the first poll, before the item's report is on the disk again
        second.Turn();

        // each kept id has its current report, not restarted; the others are restarted
        Assert.Equal(("running", "accepted"), second.Result("m1"));
        Assert.Equal(("running", "held:not-running"), second.Result("m1.1"));
        Assert.Equal(("running", "queued"), second.Result("m1.2")); // the lost report is posted again
        Assert.Equal("rebuff", second.Report("m1.2").GetProperty("kind").GetString());
        Assert.Equal(("running", "held:not-running"), second.Result("q"));
        Assert.Equal(SteerKinds.RunQuest, second.Report("q").GetProperty("kind").GetString());
        Assert.Equal(("running", "held:not-running"), second.Result("z.1"));
        Assert.Equal(("refused", "restarted"), second.Result("old"));
        Assert.Equal(("refused", "restarted"), second.Result("late"));
        Assert.Equal([("q", SteerKinds.RunQuest), ("z.1", SteerKinds.Command), ("m1.1", "trip"), ("m1.2", "rebuff")], Waiting(second));

        // an order with an adopted item's id is refused bad-id, and the item's report stands
        Assert.Contains(second.Events, e => e.Contains("m1.2 ping: refused:bad-id", StringComparison.Ordinal));
        Assert.Equal("rebuff", second.Report("m1.2").GetProperty("kind").GetString());

        // an old inbox file with an adopted lone or envelope id is a duplicate of the adopted order: its report is the desk's, never refused restarted over it, and the file is taken
        Assert.Contains(second.Events, e => e.Contains("q: duplicate", StringComparison.Ordinal));
        Assert.Contains(second.Events, e => e.Contains("m1: duplicate", StringComparison.Ordinal));
        Assert.Contains(second.Orders.Queued, e => e.Id == "q");
        Assert.DoesNotContain("8-q.json", second.Disk.Inbox.Keys);
        Assert.DoesNotContain("9-m1.json", second.Disk.Inbox.Keys);

        // an instruction whose item id is an adopted order's is refused bad-id; an adopted order is followed again
        Send(second, "z", SteerKinds.Instruct, Body(Item("trip")), 6);
        Send(second, "e1", SteerKinds.QueueEdit, Edit("cancel", first.Orders.MembershipVersion, "q"), 7);
        second.Turn();
        Assert.Equal(("refused", "bad-id"), second.Result("z"));
        Assert.Equal(("running", "held:not-running"), second.Result("z.1"));
        Assert.Equal(("done", "cancelled"), second.Result("e1"));
        Assert.Equal(("cancelled", "cancelled"), second.Result("q"));
        second.Advance(OrderDesk.StatusMinSeconds); // the next picture is due
        second.Turn();
        Assert.Equal([("z.1", SteerKinds.Command), ("m1.1", "trip"), ("m1.2", "rebuff")], Waiting(second));
    }

    [Fact]
    public void An_adopted_group_with_an_ended_item_posts_each_items_report_and_a_group_ended_whole_is_posted_final_and_not_followed()
    {
        var first = InstructRig(); // the dial is off: every item is held
        var next = Body(Item("trip"), Item("rebuff"));
        next["on_fail"] = InstructBody.Next;
        Send(first, "m1", SteerKinds.Instruct, next, 1);
        Send(first, "m2", SteerKinds.Instruct, Body(Item("quest", TuskKey)), 2);
        first.Turn();
        var entries = first.Orders.Queued.ToList();
        Send(first, "e", SteerKinds.QueueEdit, Edit("cancel", first.Orders.MembershipVersion, "m1.1", "m2.1"), 3);
        first.Turn();
        Assert.Equal(("cancelled", "cancelled"), first.Result("m1.1"));
        Assert.Equal(("failed", "m2.1:cancelled:cancelled"), first.Result("m2"));
        var waits = Assert.Single(first.Orders.Queued);
        Assert.Equal("m1.2", waits.Id);

        // a desk over a fresh folder, handed the three entries (the book keeps a live group's ended items)
        var second = new DeskRig(output, observeOnly: true, orders: true, runner: first.Orders, handover: DeskHandover.FromEntries(entries));
        second.Turn();
        Assert.Equal(("cancelled", "cancelled"), second.Result("m1.1"));
        Assert.Equal(("running", waits.Name), second.Result("m1.2"));
        Assert.Equal(("running", "accepted"), second.Result("m1"));
        Assert.Equal(("cancelled", "cancelled"), second.Result("m2.1"));
        Assert.Equal(("failed", "m2.1:cancelled:cancelled"), second.Result("m2"));
        Assert.Contains(second.Events, e => e.Contains("m2 instruct: failed:m2.1:cancelled:cancelled", StringComparison.Ordinal));
        Assert.Contains(second.Events, e => e.Contains("m1.1 trip: cancelled:cancelled", StringComparison.Ordinal)); // each item's report is told once
        Assert.Equal([("m1.2", "rebuff")], Waiting(second));

        // the live item is followed to its end, and its envelope with it
        Send(second, "e2", SteerKinds.QueueEdit, Edit("cancel", first.Orders.MembershipVersion, "m1.2"), 1);
        second.Turn();
        Assert.Equal(("cancelled", "cancelled"), second.Result("m1.2"));
        Assert.Equal(("failed", "m1.1:cancelled:cancelled"), second.Result("m1"));
        Assert.Single(second.Events, e => e.Contains("m2 instruct:", StringComparison.Ordinal)); // the group ended whole is never followed
    }

    [Fact]
    public void A_desk_handed_nothing_takes_nothing_over()
    {
        var rig = new DeskRig(output, orders: true, handover: DeskHandover.FromEntries([]));
        rig.Turn();
        Assert.Equal(0, DeskHandover.Empty.Count);
        Assert.Empty(Waiting(rig));
        Assert.DoesNotContain(rig.Disk.Ops, o => o.StartsWith("replace outbox/", StringComparison.Ordinal));
        Assert.Equal(1, Seqs(rig)[0]);
    }

    // ------------------------------------------------------------------------------------------------ the reopen (B20)

    /// <summary>How many handlers each of the dial's three events has.</summary>
    private static (int Changed, int Stopped, int Notice) Hearers(AutopilotHostLogic logic)
    {
        static int Count(AutopilotHostLogic logic, string name)
        {
            var field = typeof(AutopilotHostLogic).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(field); // the event's own field: renaming it must fail here, not pass with nothing counted
            return (field.GetValue(logic) as Delegate)?.GetInvocationList().Length ?? 0;
        }

        return (Count(logic, nameof(AutopilotHostLogic.Changed)), Count(logic, nameof(AutopilotHostLogic.Stopped)), Count(logic, nameof(AutopilotHostLogic.ChatNotice)));
    }

    [Fact]
    public void A_closed_desk_no_longer_hears_the_dial()
    {
        var rig = new DeskRig(output);
        var before = Hearers(rig.Logic);
        rig.Turn(); // the desk attaches on its first frame
        Assert.Equal((before.Changed + 1, before.Stopped + 1, before.Notice + 1), Hearers(rig.Logic));
        rig.Desk.Close("drill", rig.View);
        Assert.Equal(before, Hearers(rig.Logic));
        Assert.True(rig.Desk.ClosedByFault);

        var calm = new DeskRig(output);
        calm.Turn();
        calm.Desk.Close("the game is closing", calm.View, fault: false);
        Assert.False(calm.Desk.ClosedByFault);
    }

    [Fact]
    public void A_screenshot_still_being_saved_when_the_desk_faults_is_ended_by_name_on_the_reopened_desk()
    {
        var camera = new FakeCamera();
        var rig = new DeskRig(output, camera: camera);
        rig.Drop("shot", SteerKinds.Capture, "\"name\":\"look-1\"");
        rig.Turn();
        Assert.Equal(("running", "saving"), rig.Result("shot"));
        rig.Desk.Close("drill", rig.View);

        rig.Reopen();
        rig.Turn();
        Assert.Equal(("failed", "desk-fault"), rig.Result("shot")); // never left running for ever: the new desk cannot follow the old one's save
        camera.Last!.MarkSaved();
        camera.Last.FrameMilliseconds = 20;
        rig.Turn();
        Assert.Equal(("failed", "desk-fault"), rig.Result("shot"));
    }

    [Fact]
    public void A_desk_reopened_from_a_handover_answers_again_re_posts_every_report_and_continues_the_event_seq()
    {
        // a start that never runs (a running Control order), a model's instruction and a command, while the dial is off
        var withdrawn = 0;
        var rig = new DeskRig(output, press: _ => { }, withdraw: () => withdrawn++, orders: true, boot: 7);
        rig.Drop("s", SteerKinds.Start, expires: 600);
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip")), 2);
        Send(rig, "c", SteerKinds.Command, new JsonObject { ["line"] = "rebuff" }, 3);
        rig.Turn();
        Assert.Equal(("running", "asked"), rig.Result("s"));
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        Assert.Equal(("running", "held:not-running"), rig.Result("m1.1"));
        Assert.Equal(("running", "held:not-running"), rig.Result("c"));
        Assert.Throws<InvalidOperationException>(() => rig.Desk.Handover()); // an open desk hands nothing over: two desks would follow the same orders
        var landed = Seqs(rig);

        // the folder fails: an order answered meanwhile does not reach the disk (its report and its take wait in the spool), then the spool gives up and the desk closes on the fault
        rig.Disk.WriteFails = _ => true;
        Send(rig, "c2", SteerKinds.Command, new JsonObject { ["line"] = "quest " + TuskKey }, 4);
        rig.Turn();
        Assert.False(rig.Disk.Files.ContainsKey("outbox/c2.json"));
        Assert.Contains("4-c2.json", rig.Disk.Inbox.Keys);
        rig.Spool.Step(1000);
        rig.Spool.Step(1000 + SteerSpool.GiveUpSeconds);
        rig.Desk.Tick(rig.View, rig.Logic);
        Assert.False(rig.Desk.Open);
        Assert.True(rig.Desk.ClosedByFault);
        var closed = rig.Desk;

        // the queue moves while the desk is closed
        Assert.Null(rig.Orders.CancelItem("c", "director", owner: false));

        // the reopen: a new spool carrying the closed one's unwritten writes, and a new desk handed the closed one's orders, ids and sequences
        rig.Disk.WriteFails = _ => false;
        var handover = rig.Reopen();
        Assert.Equal(["c", "c2", "m1", "s"], handover.Answered.Order(StringComparer.Ordinal));
        Assert.True(handover.EventsSeq > landed[^1], "the events written while the folder failed keep their numbers");
        rig.Turn();
        Assert.False(closed.Open); // the old desk stays closed

        // every report posted again: the one that waited in the closed spool, the move made while closed, the ones that stand
        Assert.Equal(("running", "held:not-running"), rig.Result("c2"));
        Assert.Equal(("cancelled", "cancelled"), rig.Result("c"));
        Assert.Equal(("running", "asked"), rig.Result("s"));
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        Assert.Equal(("running", "held:not-running"), rig.Result("m1.1"));

        // the file answered while the folder failed is taken once, by the carried take, and is not judged twice
        Assert.Single(rig.Orders.Queued, e => e.Id == "c2");
        Assert.Single(rig.Disk.Taken, n => n == "4-c2.json");
        Assert.DoesNotContain(rig.Events, e => e.Contains("c2: duplicate", StringComparison.Ordinal));
        Assert.Empty(rig.Disk.Inbox);

        // the events and the pictures go on numbering: (boot, seq) stays unique, and the events written while the folder failed land first, so the stream has no hole
        var seqs = Seqs(rig);
        Assert.Equal(landed, seqs[..landed.Count]);
        Assert.Equal(Enumerable.Range(1, seqs.Count).Select(i => (long)i), seqs);
        Assert.Contains(handover.EventsSeq + 1, seqs);
        Assert.All(rig.Events, e => Assert.Equal(7, JsonDocument.Parse(e).RootElement.GetProperty("boot").GetInt64()));
        Assert.Equal(handover.PictureSeq + 1, rig.Status.GetProperty("seq").GetInt64());

        // it answers again, and follows the running Control order to its end
        Send(rig, "p", SteerKinds.Ping, null, 5);
        rig.Turn();
        Assert.Equal(("done", "pong"), rig.Result("p"));
        rig.Advance(601);
        rig.Turn();
        Assert.Equal(("failed", "not-started"), rig.Result("s"));
        Assert.Equal(1, withdrawn);
    }

    // ------------------------------------------------------------------------------------------------ the review: the closed spool's carry (desk-spool#1, #3, #5)

    /// <summary>The texts of the events of the given kinds, in the stream's order.</summary>
    private static List<string> EventTexts(DeskRig rig, params string[] kinds) =>
        [.. rig.Events.Select(e => JsonDocument.Parse(e).RootElement).Where(e => kinds.Contains(e.GetProperty("kind").GetString())).Select(e => e.GetProperty("text").GetString()!)];

    [Fact]
    public void A_desk_reopened_after_its_spool_gave_up_lands_the_closed_spools_writes_first_so_an_order_that_ended_and_a_ping_answered_meanwhile_keep_their_reports()
    {
        var rig = new DeskRig(output, orders: true, boot: 7);
        Send(rig, "c", SteerKinds.Command, new JsonObject { ["line"] = "rebuff" }, 1);
        rig.Turn();
        Assert.Equal(("running", "held:not-running"), rig.Result("c"));

        // the folder fails: the command ends (taken off in the chat) and a ping is answered; both reports and the ping's take wait in the spool, which gives up, and the desk closes on the fault
        rig.Disk.WriteFails = _ => true;
        Assert.Null(rig.Orders.CancelItem("c", "director", owner: false));
        Send(rig, "p0", SteerKinds.Ping, null, 2);
        rig.Turn();
        Assert.Equal(("running", "held:not-running"), rig.Result("c"));
        Assert.False(rig.Disk.Files.ContainsKey("outbox/p0.json"));
        rig.Spool.Step(1000);
        rig.Spool.Step(1000 + SteerSpool.GiveUpSeconds);
        rig.Desk.Tick(rig.View, rig.Logic);
        Assert.False(rig.Desk.Open);

        // the reopen carries the closed spool's unwritten writes: they land first, then the reopened desk's
        var closed = rig.Spool;
        rig.Disk.WriteFails = _ => false;
        var handover = rig.Reopen();
        Assert.Equal(["c", "p0"], handover.Answered.Order(StringComparer.Ordinal));
        rig.Turn();
        Assert.True(rig.Disk.Files.ContainsKey("outbox/p0.json"), "the ping answered while the folder failed has no report");
        Assert.Equal(("cancelled", "cancelled"), rig.Result("c")); // the end made in the failing window, never 'running' for ever
        Assert.Equal(("done", "pong"), rig.Result("p0"));
        Assert.Equal(["1-c.json", "2-p0.json"], rig.Disk.Taken); // each inbox file taken once
        Assert.Empty(rig.Disk.Inbox);
        Assert.DoesNotContain(rig.Events, e => e.Contains("duplicate", StringComparison.Ordinal));

        // the closed spool writes nothing more: its writes were the reopen's to make
        var ops = rig.Disk.Ops.Count;
        closed.Step(5000);
        Assert.Equal(ops, rig.Disk.Ops.Count);

        // the stream has no hole: the events written while the folder failed land before the reopened desk's
        var seqs = Seqs(rig);
        Assert.Equal(Enumerable.Range(1, seqs.Count).Select(i => (long)i), seqs);
        Assert.Contains(handover.EventsSeq + 1, seqs);
    }

    [Fact]
    public void A_closed_spools_unwritten_writes_go_first_in_the_reopens_spool_and_a_file_they_take_is_not_read_again()
    {
        var disk = new FakeDisk();
        var started = Issued.AddMinutes(-5);
        disk.Drop("1-a.json", Envelope("a"));
        var spool = new SteerSpool(disk, started);
        spool.Step(0);
        Assert.Equal("a", Assert.Single(Taken(spool)).Id);

        // the desk's answer waits behind a failing head; the spool is given up
        disk.WriteFails = op => op == "replace outbox/a.json";
        spool.Post(new SteerWrite(SteerWriteKind.Replace, "outbox/a.json", "A"));
        spool.Post(new SteerWrite(SteerWriteKind.Take, "1-a.json"));
        spool.Post(new SteerWrite(SteerWriteKind.Append, SteerSpool.EventsFile, "e\n"));
        spool.Step(1);
        spool.Fail("drill");
        var carry = spool.Unwritten();
        Assert.Equal([(SteerWriteKind.Replace, "outbox/a.json"), (SteerWriteKind.Take, "1-a.json"), (SteerWriteKind.Append, SteerSpool.EventsFile)], carry.Writes.Select(w => (w.Kind, w.Target))); // the one under way first, then the queue
        Assert.True(carry.Swept);

        // the reopen's spool: the carried writes before its own desk's; while the folder still fails, the file the carried take is for is not read again
        var reopened = new SteerSpool(disk, started, seen: Ids("a"), recover: false, carry: carry);
        reopened.Post(new SteerWrite(SteerWriteKind.Replace, "outbox/a.json", "B")); // the reopened desk's newer report
        reopened.Step(10);
        Assert.Empty(Taken(reopened));
        Assert.Empty(disk.Ops);
        disk.WriteFails = _ => false;
        reopened.Step(11);
        Assert.Equal(["replace outbox/a.json", "take 1-a.json", "append events.ndjson", "replace outbox/a.json"], disk.Ops);
        Assert.Equal("B", disk.Files["outbox/a.json"]); // the newer report lands last and wins
        Assert.Equal(["1-a.json"], disk.Taken);
        reopened.Step(20);
        Assert.Empty(Taken(reopened));

        // a spool whose writes were handed over makes none of them itself
        var other = new FakeDisk();
        var handed = new SteerSpool(other, started);
        handed.Post(new SteerWrite(SteerWriteKind.Replace, "outbox/x.json", "X"));
        Assert.Single(handed.Unwritten().Writes);
        handed.Step(0);
        Assert.Empty(other.Ops);
    }

    [Fact]
    public void A_reopens_spool_makes_the_start_sweep_with_the_carried_keep_list_when_the_closed_spool_never_made_it()
    {
        var disk = new FakeDisk();
        var started = Issued.AddMinutes(-5);
        disk.Files["outbox/old.json"] = RunningReport("old", SteerKinds.StopHome, "asked");
        var kept = RunningReport("k", SteerKinds.Trip, "held:resume");
        disk.Files["outbox/k.json"] = kept;
        disk.WriteFails = op => op == "replace outbox/old.json"; // the old report stays held for the whole give-up: the sweep never finishes
        var first = new SteerSpool(disk, started, keep: Ids("k"));
        first.Post(new SteerWrite(SteerWriteKind.Append, SteerSpool.EventsFile, "e\n")); // the first desk's frame
        first.Step(0);
        first.Step(SteerSpool.GiveUpSeconds);
        Assert.NotNull(first.Fault);
        var carry = first.Unwritten();
        Assert.False(carry.Swept);
        Assert.Equal(["k"], carry.Keep);

        disk.WriteFails = _ => false;
        var reopened = new SteerSpool(disk, started, recover: false, carry: carry);
        reopened.Step(100);
        using var old = JsonDocument.Parse(disk.Files["outbox/old.json"]);
        Assert.Equal(("refused", "restarted"), (old.RootElement.GetProperty("state").GetString(), old.RootElement.GetProperty("name").GetString()));
        Assert.Equal(kept, disk.Files["outbox/k.json"]); // the carried keep list is kept
        Assert.True(disk.Ops.IndexOf("replace outbox/old.json") < disk.Ops.IndexOf("append events.ndjson"), "a carried write landed ahead of the sweep");
    }

    [Fact]
    public void A_reopened_desk_tells_no_line_its_predecessor_told_and_its_sec_counters_go_on_from_the_predecessors()
    {
        var rig = new DeskRig(output);
        var bus = (EventBus)rig.View.Events;
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting), "the run never fought");
        rig.Logic.Stop("drill");
        Assert.True(rig.RunUntil(() => rig.Logic.Lines.Count > 0), "the run told no line");
        rig.Turn(); // the desk subscribes, and tells the run's lines
        var told = EventTexts(rig, "cycle", "ladder");
        Assert.NotEmpty(told);
        bus.Publish(new InventoryChanged(InventoryChangeKind.Added, 0x70000001));
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var before = Counters(rig);
        Assert.True(before["inv"] > 0, "the inventory counter never rose");

        rig.Desk.Close("drill", rig.View);
        rig.Reopen();
        rig.Turn();
        Assert.Equal(told, EventTexts(rig, "cycle", "ladder")); // nothing told again
        var after = Counters(rig);
        Assert.All(before, b => Assert.Equal(b.Value + 1, after[b.Key])); // each one step above its predecessor's: what changed while the desk was closed was not counted, so the gap reads as a change

        bus.Publish(new InventoryChanged(InventoryChangeKind.Added, 0x70000002));
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        Assert.Equal(before["inv"] + 2, Counters(rig)["inv"]);
    }
}

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S4, the lead's integration (checklist item B33; docs/instructions.md section 16, slice S4): a whole restart across the three lanes. A process is the scripted world, the real dial, a command runner bound to one order
/// book (a <see cref="MemoryCheckpointStore"/>) and a desk over one run folder (an in-memory disk), wired as the host wires them (the spool's keep list is the runner's <see cref="CommandRunner.BookDeskIds"/>, the desk is handed
/// <see cref="DeskHandover.FromEntries"/> of its <see cref="CommandRunner.BookDeskEntries"/>). A process is "killed" by dropping it with no flush and no close; the next one is built over the same store and the same disk, its
/// clock past the first one's. The lanes' own tests prove each piece over one runner or one desk; these follow one order from the first process's queue to its end in the second.
/// </summary>
public sealed class AutopilotRestartBookTests(ITestOutputHelper output)
{
    private const string Character = "BSD Mage";
    private const uint Her = VendorRig.Player; // the scripted world's player: what she buys lands in her pack
    private const uint Another = 0x50000A13;
    private const string TuskKey = "tusk-female";

    private static JsonObject Body(params JsonObject[] items) => new() { ["iv"] = InstructBody.Version, ["items"] = new JsonArray(items) };

    private static JsonObject Item(string kind) => new() { ["do"] = kind };

    private static OrderBookData Book(MemoryCheckpointStore store) =>
        OrderBookData.Parse(store.Json ?? throw new InvalidOperationException("no book was written"), Character, out var why) ?? throw new InvalidOperationException("the stored book does not read: " + why);

    private static OrderBookItem? Saved(MemoryCheckpointStore store, string id) => store.Json is null ? null : Book(store).Items.FirstOrDefault(i => i.Id == id);

    /// <summary>The desk's <c>desk.waiting</c> list, as (id, kind).</summary>
    private static List<(string, string)> Waiting(Process p) =>
        [.. p.Status.GetProperty("desk").GetProperty("waiting").EnumerateArray().Select(r => (r.GetProperty("id").GetString()!, r.GetProperty("kind").GetString()!))];

    /// <summary>Every event line's <c>seq</c>, in the file's order.</summary>
    private static List<long> Seqs(Process p) => [.. p.Events.Select(e => JsonDocument.Parse(e).RootElement.GetProperty("seq").GetInt64())];

    /// <summary>The texts of the events of one kind, in the stream's order.</summary>
    private static List<string> EventTexts(Process p, string kind) =>
        [.. p.Events.Select(e => JsonDocument.Parse(e).RootElement).Where(e => e.GetProperty("kind").GetString() == kind).Select(e => e.GetProperty("text").GetString()!)];

    /// <summary>The scripted world's supply lines under their trip line (the order book tests' short pack): the start checks make a supply trip of their own.</summary>
    private static Func<StockLine, int> ShortPack()
    {
        var ground = GroundCatalog.Get(Den);
        return l => ground.IsCarried(l.Wcid) ? l.Keep : Math.Max(l.StopUnder, l.TripUnder - 1);
    }

    // ------------------------------------------------------------------------------------------------ 1. the full restart

    [Fact]
    public void A_killed_runner_and_desk_restart_over_one_book_and_one_run_folder_and_each_saved_item_reads_the_world_first()
    {
        // the first process: a watched run; a model's instruction (a trip, then a rebuff) is accepted and its trip taken
        var store = new MemoryCheckpointStore();
        var disk = new BookDisk();
        var first = new Process(output, store, disk, boot: 1);
        first.Logic.Toggle(first.View);
        Assert.True(first.RunUntil(() => first.Fighting), "the first run never fought");
        first.Send("m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        first.Turn();
        Assert.Equal(("running", "accepted"), first.Result("m1"));
        Assert.True(first.Frames(() => first.Result("m1.1") == ("running", "taken") && Saved(store, "m1.1")?.State == CommandEntryState.Running), "the trip was never taken and saved");
        Assert.Equal(("running", "queued"), first.Result("m1.2"));
        var saved = Book(store);
        Assert.Equal([("m1.1", CommandEntryState.Running, 1), ("m1.2", CommandEntryState.Queued, 0)], saved.Items.Select(i => (i.Id, i.State, i.Attempts))); // the active entry first
        Assert.Equal((Her, 1L), (saved.CharacterGuid, saved.Boot));

        // what the crash leaves: an order of the first process that is no book entry (a running Control order), an item's last report lost, an order dropped after the last frame and never read
        disk.Files["outbox/old.json"] = "{\"v\":1,\"id\":\"old\",\"kind\":\"stop_home\",\"state\":\"running\",\"name\":\"asked\"}";
        Assert.True(disk.Files.Remove("outbox/m1.2.json"));
        first.Send("late", SteerKinds.Ping, null, 2);
        var kept = new[] { "m1", "m1.1" }.ToDictionary(id => id, id => disk.Files[$"outbox/{id}.json"]);
        var (lastUtc, lastNow, firstEvents) = (first.Utc, first.World.Now, first.Events.Length);

        // the kill: no flush, no close; the second process over the same book and the same folder, its clock past the first one's, the same character; its pack short, so its start checks make a supply trip
        var second = new Process(output, store, disk, boot: 2, after: lastUtc, held: ShortPack());
        Assert.True(second.Utc > lastUtc && second.World.Now > lastNow, "the second process's clock is not past the first one's");
        Assert.True(second.Started > lastUtc, "the second process started before the first one's last file");
        var orders = second.Orders;
        Assert.Equal(["m1", "m1.1", "m1.2"], orders.BookDeskIds.Order(StringComparer.Ordinal));
        Assert.Equal(["m1.1", "m1.2"], orders.Queued.Select(e => e.Id));
        var (trip, rebuff) = (orders.Queued[0], orders.Queued[1]);
        Assert.All(orders.Queued, e => Assert.Equal((CommandEntryState.Queued, "held:resume", true), (e.State, e.Name, e.Resumed)));
        Assert.Equal([(1, 1), (0, 0)], orders.Queued.Select(e => (e.Cuts, e.Attempts))); // the taken trip was cut by the crash, once

        // an order with an item's id, read in the first poll while that item's report is lost
        second.Send("m1.2", SteerKinds.Ping, null, 3);

        // the start sweep: the kept ids' reports are left as they were, every other unfinished one is rewritten restarted
        second.Pump();
        Assert.All(kept, k => Assert.Equal(k.Value, disk.Files[$"outbox/{k.Key}.json"]));
        Assert.Equal(("refused", "restarted"), second.Result("old"));

        // the desk's first frame: each kept id's current report posted again, the envelope still accepted
        second.Turn();
        Assert.Equal(("running", "accepted"), second.Result("m1"));
        Assert.Equal(("running", "held:resume"), second.Result("m1.1"));
        Assert.Equal(("running", "held:resume"), second.Result("m1.2")); // the lost report is posted again
        Assert.Equal("rebuff", second.Report("m1.2").GetProperty("kind").GetString());
        Assert.Contains(second.Events, e => e.Contains("m1.2 ping: refused:bad-id", StringComparison.Ordinal));
        Assert.Equal(("refused", "restarted"), second.Result("late")); // older than this client: never replayed
        Assert.Equal([("m1.1", "trip"), ("m1.2", "rebuff")], Waiting(second));
        Assert.Contains(EventTexts(second, "notice"), t => t.StartsWith("order book: read: 2 item(s), 0 ended", StringComparison.Ordinal));
        var secondEvents = second.Events[firstEvents..].Select(e => JsonDocument.Parse(e).RootElement).ToList(); // the same stream, appended to
        Assert.All(secondEvents, e => Assert.Equal(2, e.GetProperty("boot").GetInt64()));
        Assert.Equal(1, secondEvents[0].GetProperty("seq").GetInt64()); // a new boot numbers from 1: (boot, seq) stays unique

        // a new order reusing a kept id whose report is on the disk is a duplicate: the earlier report stands and nothing is queued
        second.Send("m1.1", SteerKinds.Ping, null, 4);
        second.Send("m1", SteerKinds.Instruct, Body(Item("trip")), 5);
        second.Frame();
        Assert.Contains(second.Events, e => e.Contains("m1.1: duplicate", StringComparison.Ordinal));
        Assert.Contains(second.Events, e => e.Contains("m1: duplicate", StringComparison.Ordinal));
        Assert.Equal(("running", "held:resume"), second.Result("m1.1"));
        Assert.Equal(("running", "accepted"), second.Result("m1"));
        Assert.Equal([trip, rebuff], orders.Queued);

        // off: nothing resumed starts the dial
        second.Frames(() => false, frames: 8);
        Assert.Equal(AutopilotMode.Off, second.Logic.Mode);
        Assert.Equal(("held:resume", "held:resume"), (trip.Name, rebuff.Name));
        Assert.Contains("the autopilot is off", trip.Detail, StringComparison.Ordinal);
        Assert.Equal(Her, Book(store).CharacterGuid); // bound to her guid at the first frame, written by the second boot
        Assert.Equal(2L, Book(store).Boot);

        // a person's start: while the run checks itself both stay held:resume; then each reads the world first
        second.Logic.Toggle(second.View);
        var auditing = 0;
        var early = new List<string>();
        Assert.True(
            second.Frames(
                () => second.Result("m1").State != "running",
                () =>
                {
                    if (second.Logic.Mode == AutopilotMode.Running && second.Logic.Scenario is { AuditDone: false })
                    {
                        auditing++;
                        foreach (var e in new[] { trip, rebuff }.Where(e => e.Name != "held:resume"))
                        {
                            early.Add($"{e.Id} {e.State}:{e.Name}");
                        }

                        if (second.Result("m1.1") != ("running", "held:resume"))
                        {
                            early.Add("m1.1's report " + second.Result("m1.1"));
                        }
                    }
                }),
            "the envelope never ended");
        Assert.True(auditing > 0, "no frame ran her start checks");
        Assert.Empty(early);
        Assert.True(second.Logic.Scenario!.TripsMade > 0, "the second run's start checks made no supply trip");

        // the trip: already made by the start checks' own trip, so it ends done:already and is never asked again; the rebuff is not already true, so it is taken and runs
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName, 1, 1), (trip.State, trip.Name, trip.Attempts, trip.Cuts));
        Assert.Equal(("done", CommandRunner.AlreadyName), second.Result("m1.1"));
        Assert.Contains("read first", second.Report("m1.1").GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal((CommandEntryState.Done, "rebuff-done", 1), (rebuff.State, rebuff.Name, rebuff.Attempts));
        Assert.Equal(("done", "rebuff-done"), second.Result("m1.2"));
        Assert.Equal(("done", "done"), second.Result("m1"));
        Assert.Contains(second.Events, e => e.Contains("m1 instruct: done:done", StringComparison.Ordinal));

        // the book: nothing left to resume; its history holds both ends
        Assert.True(second.Frames(() => Book(store).Items.Count == 0, frames: 40), "the book still holds the ended group");
        var ended = Book(store).History.Where(h => h.Group == "m1").Select(h => (h.Id, h.State, h.Name));
        Assert.Equal([("m1.1", CommandEntryState.Done, CommandRunner.AlreadyName), ("m1.2", CommandEntryState.Done, "rebuff-done")], ended);
    }

    // ------------------------------------------------------------------------------------------------ 2. a re-created character

    [Fact]
    public void A_re_created_characters_restart_sets_the_book_aside_and_every_kept_desk_id_ends_refused_guard_character()
    {
        // the first process: an instruction and a lone quest order, held while she is off; the book is written with her guid
        var store = new MemoryCheckpointStore();
        var disk = new BookDisk();
        var first = new Process(output, store, disk, boot: 1);
        first.Send("m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        first.Send("q", SteerKinds.RunQuest, new JsonObject { ["key"] = TuskKey }, 2);
        first.Frame();
        first.Frame();
        Assert.Equal(("running", "held:not-running"), first.Result("q"));
        Assert.Equal(("running", "accepted"), first.Result("m1"));
        Assert.Equal((Her, 3), (Book(store).CharacterGuid, Book(store).Items.Count));
        var (text, writes) = (store.Json, store.Writes);

        // the second process: the same name, another guid (a character re-created under it)
        var second = new Process(output, store, disk, boot: 2, guid: Another, after: first.Utc);
        Assert.Equal(["m1", "m1.1", "m1.2", "q"], second.Orders.BookDeskIds.Order(StringComparer.Ordinal));
        second.Turn(); // the desk's first frame, before the runner's: the kept reports posted again, held
        Assert.Equal(("running", "held:resume"), second.Result("m1.1"));
        Assert.Equal(("running", "held:resume"), second.Result("q"));
        Assert.Equal((writes, text), (store.Writes, store.Json)); // nothing is written over the book before her guid is read

        second.Frame(); // her guid is read: not the book's
        Assert.Equal([text!], store.Aside); // moved aside, never deleted
        foreach (var id in new[] { "m1.1", "m1.2", "q" })
        {
            Assert.Equal(("refused", "guard-character"), second.Result(id));
            Assert.Equal($"the saved queue was another character's (guid 0x{Her:X8} in the file, 0x{Another:X8} now)", second.Report(id).GetProperty("detail").GetString());
        }

        Assert.Equal(("failed", "m1.1:refused:guard-character"), second.Result("m1")); // the envelope ends by its items
        Assert.Contains(second.Events, e => e.Contains("q run_quest: refused:guard-character", StringComparison.Ordinal));
        Assert.Empty(second.Orders.Queued);
        Assert.Empty(second.Orders.History); // another character's orders and ends are not hers

        // the next write is a fresh book, hers
        var fresh = Book(store);
        Assert.Equal((Another, 0, 0, 2L), (fresh.CharacterGuid, fresh.Items.Count, fresh.History.Count, fresh.Boot));
        second.Advance(OrderDesk.StatusSeconds);
        second.Frame();
        Assert.Empty(Waiting(second));
    }

    // ------------------------------------------------------------------------------------------------ 3. held:desk-closed and the reopen

    [Fact]
    public void A_desk_closed_on_a_fault_holds_its_queued_items_desk_closed_while_the_active_one_finishes_and_its_reopen_re_posts_and_releases_them()
    {
        var store = new MemoryCheckpointStore();
        var disk = new BookDisk();
        var rig = new Process(output, store, disk, boot: 7);
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting), "the run never fought");
        rig.Send("m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        rig.Turn();
        var orders = rig.Orders;
        var trip = orders.Active!;
        var rebuff = Assert.Single(orders.Queued);
        Assert.Equal(("m1.1", "m1.2"), (trip.Id, rebuff.Id));
        Assert.True(rig.Frames(() => trip.State == CommandEntryState.Running), "the trip was never taken");
        var landed = Seqs(rig);

        // the run folder stops taking writes: the spool gives up and the desk closes on the fault, the trip still taken
        disk.WriteFails = _ => true;
        Assert.True(rig.Frames(() => !rig.Desk.Open, frames: 400), "the desk never closed on the fault");
        var closed = rig.Desk;
        Assert.True(closed.ClosedByFault);
        Assert.NotNull(rig.Spool.Fault);
        Assert.Equal(CommandEntryState.Running, trip.State);
        Assert.Equal(landed, Seqs(rig)); // nothing landed since

        // the host's part (its lane builds it): the steer thread stopped, the runner told the desk is closed; frames of the dial and the runner only
        orders.DeskClosed = "desk-closed: " + closed.ClosedWhy;
        var asked = new List<string>();
        Assert.True(
            rig.Frames(
                () => trip.Final,
                () =>
                {
                    if (rebuff.Attempts > 0 || rebuff.Name != "held:desk-closed")
                    {
                        asked.Add($"{rebuff.State}:{rebuff.Name} attempts {rebuff.Attempts}");
                    }
                },
                desk: false),
            "the active trip never finished");
        Assert.Equal((CommandEntryState.Done, "trip-done"), (trip.State, trip.Name)); // the active one finishes
        Assert.Empty(asked); // held from the first frame the runner read the desk closed, and never asked
        rig.Frames(() => false, frames: 20, desk: false);
        Assert.Equal((CommandEntryState.Queued, "held:desk-closed", 0), (rebuff.State, rebuff.Name, rebuff.Attempts)); // nobody can follow it: it waits
        Assert.Null(orders.Active);
        Assert.Contains(closed.ClosedWhy!, rebuff.Detail, StringComparison.Ordinal);
        Assert.Equal(AutopilotMode.Running, rig.Logic.Mode); // the run carries on

        // the reopen: a fresh spool with no start sweep, the answered ids seen and the closed spool's unwritten writes carried, a desk handed the closed one's orders, ids and sequences
        disk.WriteFails = _ => false;
        var handover = rig.Reopen();
        Assert.Contains("m1", handover.Answered);
        Assert.True(handover.EventsSeq > landed[^1], "the events written while the folder failed keep their numbers");
        rig.Turn();
        Assert.False(closed.Open);
        Assert.Equal(("done", "trip-done"), rig.Result("m1.1")); // it ended while the desk was closed: posted again
        Assert.Equal(("running", "held:desk-closed"), rig.Result("m1.2"));
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        var seqs = Seqs(rig);
        Assert.Equal(landed, seqs[..landed.Count]);
        Assert.Equal(Enumerable.Range(1, seqs.Count).Select(i => (long)i), seqs); // the event seq goes on with no hole: the carried events land first, then the reopened desk's from handover.EventsSeq + 1
        Assert.Contains(handover.EventsSeq + 1, seqs);
        Assert.All(rig.Events, e => Assert.Equal(7, JsonDocument.Parse(e).RootElement.GetProperty("boot").GetInt64()));

        // the host clears its part: the held item goes, and the envelope ends by its items
        orders.DeskClosed = null;
        Assert.True(rig.Frames(() => rig.Result("m1").State != "running"), "the envelope never ended");
        Assert.Equal(("done", "rebuff-done"), rig.Result("m1.2"));
        Assert.Equal(("done", "done"), rig.Result("m1"));
        Assert.Contains(rig.Events, e => e.Contains("m1 instruct: done:done", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------------------------------------ 3b. an ended sibling's report (the review, desk-spool#6)

    [Fact]
    public void An_adopted_groups_ended_sibling_keeps_its_final_report_and_is_told_again_only_when_the_report_is_missing()
    {
        // the first process: an instruction whose items go on when one fails; its first item is taken off while she is off, the second stays held
        var store = new MemoryCheckpointStore();
        var disk = new BookDisk();
        var first = new Process(output, store, disk, boot: 1);
        var body = Body(Item("trip"), Item("rebuff"));
        body["on_fail"] = InstructBody.Next;
        first.Send("m1", SteerKinds.Instruct, body, 1);
        first.Frame();
        first.Send("e", SteerKinds.QueueEdit, new JsonObject { ["op"] = "cancel", ["expect_version"] = first.Orders.MembershipVersion, ["ids"] = new JsonArray("m1.1") }, 2);
        first.Frame();
        Assert.Equal(("cancelled", "cancelled"), first.Result("m1.1"));
        Assert.True(first.Frames(() => Saved(store, "m1.1")?.State == CommandEntryState.Cancelled, frames: 40), "the book never saved the ended sibling");
        Assert.Equal(CommandEntryState.Queued, Saved(store, "m1.2")?.State);
        var ended = disk.Files["outbox/m1.1.json"];

        // the second process: the ended sibling's report on the disk is the truth, so nothing is posted over it and its end is not told again
        var second = new Process(output, store, disk, boot: 2, after: first.Utc);
        Assert.Contains("m1.1", second.Orders.BookDeskIds);
        var firstEvents = first.Events.Length;
        second.Turn();
        Assert.Equal(ended, disk.Files["outbox/m1.1.json"]);
        Assert.Equal(("running", "held:resume"), second.Result("m1.2"));
        Assert.Equal(("running", "accepted"), second.Result("m1"));
        var told = second.Events[firstEvents..].Select(e => JsonDocument.Parse(e).RootElement).Where(e => e.GetProperty("kind").GetString() == OrderDesk.ItemEvent).Select(e => e.GetProperty("text").GetString()!).ToList();
        Assert.DoesNotContain(told, t => t.StartsWith("m1.1 ", StringComparison.Ordinal));
        Assert.Contains(told, t => t.StartsWith("m1.2 rebuff: running:held:resume", StringComparison.Ordinal));

        // a third process over the same book, the sibling's report lost: it is posted from the book and told once
        Assert.True(disk.Files.Remove("outbox/m1.1.json"));
        var thirdFrom = disk.Files.GetValueOrDefault(SteerSpool.EventsFile, string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        var third = new Process(output, store, disk, boot: 3, after: second.Utc);
        third.Turn();
        Assert.Equal(("cancelled", "cancelled"), third.Result("m1.1"));
        Assert.Single(third.Events[thirdFrom..], e => e.Contains("m1.1 trip: cancelled:cancelled", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------------------------------------ 4. the book's note, and after

    [Fact]
    public void The_desk_tells_the_saved_queues_note_in_an_event()
    {
        var store = new MemoryCheckpointStore();
        var disk = new BookDisk();
        var first = new Process(output, store, disk, boot: 1);
        first.Send("m1", SteerKinds.Instruct, Body(Item("trip")), 1);
        first.Frame();
        first.Frame();
        Assert.NotNull(store.Json);

        // the next process opens before her login (no guid yet): the desk tells the book's read at open, once
        var second = new Process(output, store, disk, boot: 2, guid: 0, after: first.Utc);
        var read = second.Orders.BookNote;
        Assert.StartsWith("order book: read: 1 item(s), 0 ended", read, StringComparison.Ordinal);
        for (var i = 0; i < 4; i++)
        {
            second.Frame();
        }

        Assert.Equal([read!], EventTexts(second, "notice").Where(t => t.StartsWith("order book:", StringComparison.Ordinal)));

        // the character that logs in is another one under the same name: the set-aside is a later note, told once
        second.View.State.Self.Guid = Another;
        for (var i = 0; i < 4; i++)
        {
            second.Frame();
        }

        var notes = EventTexts(second, "notice").Where(t => t.StartsWith("order book:", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, notes.Count);
        Assert.Equal(second.Orders.BookNote, notes[1]);
        Assert.StartsWith($"order book: set aside: another character (guid 0x{Her:X8} in the file, 0x{Another:X8} now", notes[1], StringComparison.Ordinal);
        Assert.Equal(2, second.Orders.BookNotes);
    }

    [Fact]
    public void An_instruct_after_an_unknown_id_is_refused_dependency_unknown()
    {
        var store = new MemoryCheckpointStore();
        var rig = new Process(output, store, new BookDisk(), boot: 1);
        var body = Body(Item("trip"), Item("rebuff"));
        body["after"] = "nobody";
        rig.Send("m1", SteerKinds.Instruct, body, 1);
        rig.Frame();
        Assert.Equal(("refused", CommandRunner.DependencyUnknownPrefix + "nobody"), rig.Result("m1"));
        Assert.Contains("nothing was queued", rig.Report("m1").GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Contains(rig.Events, e => e.Contains("m1 instruct: refused:dependency-unknown:nobody", StringComparison.Ordinal));
        Assert.False(rig.Disk.HasReport("m1.1"));
        Assert.Empty(rig.Orders.Queued);
        Assert.Null(store.Json); // nothing joined, so no book
    }

    [Fact]
    public void An_instruct_after_a_live_order_reports_its_items_held_after()
    {
        var store = new MemoryCheckpointStore();
        var rig = new Process(output, store, new BookDisk(), boot: 1);
        rig.Send("t1", SteerKinds.Trip, null, 1);
        var body = Body(Item("rebuff"));
        body["after"] = "t1";
        rig.Send("m1", SteerKinds.Instruct, body, 2);
        rig.Frame();
        Assert.Equal(("running", "held:not-running"), rig.Result("t1"));
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        Assert.Equal(("running", "held:after:t1"), rig.Result("m1.1"));
        Assert.Equal(1, rig.Status.GetProperty("queue").GetProperty("held").GetProperty("after").GetInt32()); // every after:<id> counts as after
        rig.Orders.Tick(); // the runner's next frame writes the book
        Assert.Equal("t1", Saved(store, "m1.1")?.After); // the book keeps it

        rig.Logic.Toggle(rig.View);
        Assert.True(rig.Frames(() => rig.Result("m1").State != "running"), "the envelope never ended");
        Assert.Equal(("done", "trip-done"), rig.Result("t1"));
        Assert.Equal(("done", "rebuff-done"), rig.Result("m1.1"));
        Assert.Equal(("done", "done"), rig.Result("m1"));
        var events = rig.Events.ToList();
        var tripDone = events.FindIndex(e => e.Contains("t1 trip: done:trip-done", StringComparison.Ordinal));
        var released = events.FindIndex(e => e.Contains("m1.1 rebuff: running:", StringComparison.Ordinal) && !e.Contains("held:after:t1", StringComparison.Ordinal));
        Assert.True(tripDone >= 0 && released > tripDone, $"the item was not released after the trip ended done (trip done at {tripDone}, released at {released})");
    }

    // ------------------------------------------------------------------------------------------------ 5. a person's stop before a crash

    [Fact]
    public void A_persons_stop_before_a_crash_leaves_the_empty_book_and_the_restart_resumes_nothing()
    {
        var store = new MemoryCheckpointStore();
        var disk = new BookDisk();
        var first = new Process(output, store, disk, boot: 1);
        first.Send("m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        first.Turn();
        var chat = first.Orders.Submit("rebuff bot", "chat", person: true);
        first.Frame();
        Assert.Equal(["m1.1", "m1.2", chat.Id], Book(store).Items.Select(i => i.Id));

        // a person's /stop, inside the coalesce: the empty book is written at once
        var writes = store.Writes;
        var stop = first.Orders.Submit("stop", "chat", person: true);
        Assert.Equal((CommandEntryState.Done, "stopped"), (stop.State, stop.Name));
        Assert.Equal(writes + 1, store.Writes);
        var stopped = Book(store);
        Assert.Empty(stopped.Items);
        Assert.Equal(new[] { "m1.1", "m1.2", chat.Id }.Order(StringComparer.Ordinal), stopped.History.Where(h => h.Name == "person-stopped").Select(h => h.Id).Order(StringComparer.Ordinal));

        // the crash right after it: no frame, so the desk never wrote the items' ends
        Assert.Equal(("running", "held:not-running"), first.Result("m1.1"));

        var second = new Process(output, store, disk, boot: 2, after: first.Utc);
        Assert.Empty(second.Orders.Queued);
        Assert.Empty(second.Orders.BookDeskIds);
        Assert.Empty(second.Orders.BookDeskEntries);
        Assert.Equal(stopped.History.Select(h => h.Id), second.Orders.History.Select(h => h.Id)); // the ends come back, as history
        second.Frame();
        foreach (var id in new[] { "m1", "m1.1", "m1.2" })
        {
            Assert.Equal(("refused", "restarted"), second.Result(id)); // not kept: their true end is in the history
        }

        second.Logic.Toggle(second.View);
        Assert.True(second.Frames(() => second.Fighting), "the second run never fought");
        Assert.Null(second.Orders.Active);
        Assert.Empty(second.Orders.Queued);
        Assert.Empty(Book(store).Items);
    }

    /// <summary>One process of the game: the scripted world, the dial, the command runner bound to the order book, and the desk over the run folder, as the host wires them (lane C, B26 and B28).</summary>
    private sealed class Process
    {
        private readonly QuestTimers _timers = new(Character);
        private double _pump;

        /// <param name="output">The test's output.</param>
        /// <param name="store">The order book's store (one per character, kept across processes).</param>
        /// <param name="disk">The run folder (kept across processes).</param>
        /// <param name="boot">This process's boot id.</param>
        /// <param name="guid">The character in the world's guid (0: not logged in yet).</param>
        /// <param name="after">The last process's last clock: this one's world is moved past it, and its client starts after it; null: the first process.</param>
        /// <param name="held">The world's pack (<see cref="ApWorld"/>); null: its own.</param>
        public Process(ITestOutputHelper output, MemoryCheckpointStore store, BookDisk disk, long boot, uint guid = Her, DateTimeOffset? after = null, Func<StockLine, int>? held = null)
        {
            World = new ApWorld(Den, output, held: held);
            if (after is { } last)
            {
                World.Trip.Vendor.R.Tick(Math.Max(0, (last - Utc).TotalSeconds) + 2); // a process started after the last one died
                Started = last.AddSeconds(1);
            }
            else
            {
                Started = Utc.AddMinutes(-5);
            }

            var options = new AutopilotOptions();
            Logic = new AutopilotHostLogic(
                carry =>
                {
                    var scenario = new AutopilotScenario(carry.Remaining(options), World.Factory, World.Trip.Context(), null, null, carry.Seed);
                    carry.Apply(scenario);
                    return scenario;
                },
                World.Trip.Context().Log,
                options,
                World.Ground);
            Disk = disk;
            Boot = boot;
            Orders = new CommandRunner(
                CommandRegistry.Default,
                new DialCommandTarget(Logic, () => View, person => { Logic.Toggle(View, person ? null : "steer"); return "pressed"; }, via => Logic.StopHere(View, via)),
                World.Trip.Context().Log,
                new OrderBookBinding(store, Character, boot));
            Spool = new SteerSpool(disk, Started, keep: Orders.BookDeskIds);
            Desk = MakeDesk(Spool, DeskHandover.FromEntries(Orders.BookDeskEntries));
            View.State.Self.Guid = guid;
            View.State.Self.Name = Character; // the review fix host-threads#3: the book binds only to its own character's name (the scripted world names its player "Tester")
        }

        public ApWorld World { get; }

        public AutopilotHostLogic Logic { get; }

        public CommandRunner Orders { get; }

        public BookDisk Disk { get; }

        public long Boot { get; }

        /// <summary>The client's start (the spool's <c>clientStarted</c>).</summary>
        public DateTimeOffset Started { get; }

        public SteerSpool Spool { get; private set; }

        public OrderDesk Desk { get; private set; }

        public IGameSessionView View => World.Trip.View;

        public DateTimeOffset Utc => View.Clock.Time.GetUtcNow();

        public bool Fighting => Logic.Scenario is { State: AutopilotState.Fight, CurrentRun: Lifestone.Client.Session.Scenarios.IStoppableFight { Kills: >= 1 } };

        public string[] Events => Disk.Files.GetValueOrDefault(SteerSpool.EventsFile, string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        public JsonElement Status => JsonDocument.Parse(Disk.Files[SteerSpool.StatusFile]).RootElement;

        public JsonElement Report(string id) => JsonDocument.Parse(Disk.Files[$"outbox/{id}.json"]).RootElement;

        public (string? State, string? Name) Result(string id) => (Report(id).GetProperty("state").GetString(), Report(id).GetProperty("name").GetString());

        /// <summary>
        /// The host's reopen after a desk fault, by hand: the closed desk's handover, a fresh spool over the same folder with no start sweep, the answered ids seen and the closed spool's unwritten writes carried (they land
        /// first), a desk built from the handover.
        /// </summary>
        public DeskHandover Reopen()
        {
            var handover = Desk.Handover();
            Spool = new SteerSpool(Disk, Started, seen: handover.Answered, recover: false, carry: Spool.Unwritten());
            Desk = MakeDesk(Spool, handover);
            return handover;
        }

        /// <summary>Drops an order file the MCP's own builder wrote, issued now, for the character in the world.</summary>
        public void Send(string id, string kind, JsonNode? args, int sequence)
        {
            var now = Utc;
            Disk.Drop($"{sequence}-{id}.json", SteerEnvelope.Text(id, kind, args, "director", "the restart tests", now, 60, View.State.Self.Guid, boot: null, dryRun: false), now);
        }

        public void Advance(double seconds) => World.Trip.Vendor.R.Tick(seconds);

        /// <summary>One turn of the spool's thread.</summary>
        public void Pump() => Spool.Step(_pump += 2);

        /// <summary>A desk frame between two turns of the spool.</summary>
        public void Turn()
        {
            Pump();
            Desk.Tick(View, Logic);
            Pump();
        }

        /// <summary>One frame as the host runs it: the world and the dial, the runner, then the desk (unless the host stopped the steer thread).</summary>
        public void Frame(bool desk = true)
        {
            var t = World.Trip;
            t.Vendor.R.Tick(0.25);
            t.Shops.Pump();
            t.Xp.Pump();
            t.Vendor.R.Tick();
            Logic.Tick(View, World.Now);
            Orders.Tick();
            if (desk)
            {
                Turn();
            }
        }

        public bool Frames(Func<bool> until, Action? each = null, int frames = 40000, bool desk = true)
        {
            for (var i = 0; i < frames && !until(); i++)
            {
                Frame(desk);
                each?.Invoke();
            }

            return until();
        }

        /// <summary>Frames of the world and the dial only, as the desk rig's <c>RunUntil</c>.</summary>
        public bool RunUntil(Func<bool> reached, int frames = 40000)
        {
            for (var i = 0; i < frames && !reached(); i++)
            {
                var t = World.Trip;
                t.Vendor.R.Tick(0.25);
                t.Shops.Pump();
                t.Xp.Pump();
                t.Vendor.R.Tick();
                Logic.Tick(View, World.Now);
            }

            return reached();
        }

        private OrderDesk MakeDesk(SteerSpool spool, DeskHandover handover) =>
            new(spool, "run-1", "test-build", 300, () => _timers, World.Trip.Context().Log, startedBy => Logic.Toggle(View, startedBy), null, null, observeOnly: true, null, Orders, ordersOn: true, Boot, handover);
    }

    /// <summary>The run folder in memory (the desk tests' fake disk, its parts these tests use): the inbox, the files, and a switch that fails every write.</summary>
    private sealed class BookDisk : ISteerDisk
    {
        private readonly Dictionary<string, byte[]> _inbox = new(StringComparer.Ordinal);
        private readonly Dictionary<string, DateTimeOffset> _written = new(StringComparer.Ordinal);

        public Dictionary<string, string> Files { get; } = new(StringComparer.Ordinal);

        public Func<string, bool> WriteFails { get; set; } = _ => false;

        public void Drop(string name, string text, DateTimeOffset written)
        {
            _inbox[name] = Encoding.UTF8.GetBytes(text);
            _written[name] = written;
        }

        public IReadOnlyList<string> InboxNames() => [.. _inbox.Keys];

        public long InboxSize(string name) => _inbox[name].Length;

        public DateTimeOffset InboxWritten(string name) => _written[name];

        public byte[] ReadInbox(string name) => _inbox[name];

        public void TakeInbox(string name)
        {
            Guard("take " + name);
            _inbox.Remove(name);
        }

        public bool HasReport(string id) => Files.ContainsKey($"outbox/{id}.json");

        public void Replace(string path, string text)
        {
            Guard("replace " + path);
            Files[path] = text;
        }

        public void Append(string path, string text)
        {
            Guard("append " + path);
            Files[path] = Files.GetValueOrDefault(path, string.Empty) + text;
        }

        public void SetAside(string path)
        {
            Guard("aside " + path);
            if (Files.Remove(path, out var text))
            {
                Files[path + ".aside"] = text;
            }
        }

        /// <summary>A report with no stamp set reads as written after everything (inside the sweep's lookback, never old enough to tidy).</summary>
        public Dictionary<string, DateTimeOffset> ReportWritten { get; } = new(StringComparer.Ordinal);

        public int ReportReads { get; private set; }

        public IReadOnlyList<SteerReportStamp> ReportStamps() => [.. Files.Keys.Where(k => k.StartsWith("outbox/", StringComparison.Ordinal)).Select(k => k["outbox/".Length..^".json".Length]).Select(id => new SteerReportStamp(id, ReportWritten.GetValueOrDefault(id, DateTimeOffset.MaxValue)))];

        public void DeleteReport(string id) => Files.Remove($"outbox/{id}.json");

        public string ReadReport(string id)
        {
            ReportReads++;
            return Files[$"outbox/{id}.json"];
        }

        private void Guard(string op)
        {
            if (WriteFails(op))
            {
                throw new UnauthorizedAccessException("read-only: " + op);
            }
        }
    }
}

using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S4 (docs/instructions.md sections 4 and 5): the runner's saved queue. The book is read at the runner's construction and every live item comes back held <c>resume</c> (a running one cut once), written on change at most
/// once a coalesce and at once after a person's stop or the kill switch, never before her guid is settled; another character's book is set aside and its items refused <c>guard-character</c>. A resumed item waits for her start
/// checks and reads the world first at its take (<c>done:already</c>, or <c>cut-again</c> past its one retry); <c>after</c>, the desk's closed hold and a waiting head kept on a stop.
/// </summary>
public sealed partial class AutopilotHostTests
{
    private const string BookName = "BSD Mage";
    private const long BookBoot = 1_764_000_000_000;

    private static CommandRunner BookRunner(ICommandDial dial, IAutopilotCheckpointStore store, ILogSink? log = null, List<string>? lines = null)
    {
        var runner = new CommandRunner(CommandRegistry.Default, dial, log ?? NullLogSink.Instance, new OrderBookBinding(store, BookName, BookBoot));
        if (lines is not null)
        {
            runner.Line += lines.Add;
        }

        return runner;
    }

    private static OrderBookData Stored(MemoryCheckpointStore store) =>
        OrderBookData.Parse(store.Json ?? throw new InvalidOperationException("no book was written"), BookName, out var why) ?? throw new InvalidOperationException("the stored book does not read: " + why);

    private static OrderBookItem Saved(string id, string line, CommandEntryState state, string name, string source = "desk", int number = 1, int cuts = 0, string? group = null, int item = 0, string? after = null, DateTimeOffset? accepted = null, DateTimeOffset? life = null) =>
        new(id, number, line, line.Split(' ')[0], source == "desk" ? "command" : null, source, source == "chat", source == "chat" ? CommandRunner.PersonBy : "director", group, item, CommandRunner.OnFailStopGroup, after, null, accepted, null, life, state, name, state == CommandEntryState.Running ? 1 : 0, cuts);

    private static MemoryCheckpointStore BookOf(uint guid, params OrderBookItem[] items) =>
        new() { Json = new OrderBookData(OrderBookData.CurrentSchema, BookName, guid, BookBoot - 1, DateTimeOffset.UnixEpoch, 20, 30, 10, items, []).ToJson() };

    // ------------------------------------------------------------------------------------------------ the restore (B7) and the stamps (B16)

    [Fact]
    public void A_restarted_runner_brings_the_saved_queue_back_held_resume_with_a_running_one_cut_once_its_history_and_numbers_past_the_book()
    {
        var store = new MemoryCheckpointStore();
        var first = new SetDial { Utc = new DateTimeOffset(2026, 11, 22, 15, 0, 0, TimeSpan.Zero) };
        var before = BookRunner(first, store);
        before.Tick(); // her guid settles with no file: nothing changed, so nothing is written
        Assert.Equal(0, store.Writes);
        var den = before.Submit("den", "chat", person: true); // from off the den run starts the dial (the set dial runs at once)
        before.Tick();
        Assert.Equal((CommandEntryState.Running, "running"), (den.State, den.Name));
        before.Submit("trip", "desk", "d1", by: "director", kind: "trip");
        var group = before.SubmitGroup([new CommandItem("rebuff", "g.1", "rebuff"), new CommandItem("quest tusk-female", "g.2", "quest")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Null(group.Refusal);
        before.Submit("quest no-such-quest", "chat", person: true); // refused: kept in the history
        Assert.Equal(1, store.Writes); // the den run's start was written at once; the rest waits for the coalesce
        first.Now = 1;
        before.Tick();

        Assert.Equal(2, store.Writes);
        var saved = Stored(store);
        Assert.Equal(["chat-1", "d1", "g.1", "g.2"], saved.Items.Select(i => i.Id)); // the active entry first, then the queue in order
        Assert.Equal((first.Utc, first.Utc, 1), (saved.Items[0].AcceptedUtc, saved.Items[0].StartedUtc, saved.Items[0].Attempts)); // the stamps: accepted at the join, started and counted at the act
        Assert.Equal((first.Utc, (DateTimeOffset?)null, 0), (saved.Items[1].AcceptedUtc, saved.Items[1].StartedUtc, saved.Items[1].Attempts));
        Assert.Equal((CommandEntryState.Running, "den", "trip"), (saved.Items[0].State, saved.Items[0].Command, saved.Items[1].Kind));
        Assert.Equal((0x50000001u, BookBoot, 5), (saved.CharacterGuid, saved.Boot, saved.NextNumber));

        var second = new SetDial();
        var after = BookRunner(second, store);
        Assert.Equal(["chat-1", "d1", "g.1", "g.2"], after.Queued.Select(e => e.Id));
        Assert.All(after.Queued, e => Assert.Equal((CommandEntryState.Queued, "held:resume", true), (e.State, e.Name, e.Resumed)));
        Assert.Equal([1, 0, 0, 0], after.Queued.Select(e => e.Cuts)); // the running one was cut by the restart, once; the queued ones were not
        Assert.Equal(before.History, after.History);
        Assert.Equal(["d1", "g", "g.1", "g.2"], after.BookDeskIds.Order(StringComparer.Ordinal)); // the spool's keep list: the desk's ids, its group's and its items'
        Assert.Equal(["d1", "g.1", "g.2"], after.BookDeskEntries.Select(e => e.Id));
        Assert.Equal(("g", 2, "quest", "quest|tusk-female", first.Utc), (after.Queued[3].Group, after.Queued[3].Item, after.Queued[3].Kind, after.Queued[3].Intent, after.Queued[3].AcceptedUtc)); // the line re-read: its intent comes back
        Assert.True(after.MembershipVersion > saved.EditVersion && after.QueueVersion > saved.QueueVersion, "a version did not rise past the book's");
        Assert.StartsWith("order book: read: 4 item(s), 1 ended", after.BookNote, StringComparison.Ordinal);
        Assert.Equal(1, after.BookNotes);

        after.Tick();
        Assert.Equal(0, second.Starts); // nothing resumed starts the dial
        Assert.All(after.Queued, e => Assert.Equal("held:resume", e.Name));
        var chat = after.Submit("trip", "chat", person: true);
        Assert.Equal("chat-6", chat.Id); // numbered past the book's: a chat id never repeats a saved one
        Assert.DoesNotContain(chat.Id, saved.Items.Select(i => i.Id).Concat(saved.History.Select(h => h.Id)));
    }

    [Fact]
    public void A_live_groups_ended_items_are_saved_beside_it_and_come_back_final_for_the_desk()
    {
        var store = new MemoryCheckpointStore();
        var before = BookRunner(new SetDial(), store);
        var group = before.SubmitGroup([new CommandItem("home", "g.1", "home"), new CommandItem("trip", "g.2", "trip")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal((CommandEntryState.Done, "held:not-running"), (group.Entries[0].State, group.Entries[1].Name)); // home is done at once while she is off; the trip waits
        before.Tick();
        Assert.Equal([("g.2", CommandEntryState.Queued), ("g.1", CommandEntryState.Done)], Stored(store).Items.Select(i => (i.Id, i.State))); // the queue, then the live group's ended item

        var dial = new SetDial();
        var after = BookRunner(dial, store);
        Assert.Equal(["g.2"], after.Queued.Select(e => e.Id));
        Assert.Equal(["g.2", "g.1"], after.BookDeskEntries.Select(e => e.Id));
        var ended = after.BookDeskEntries[1];
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName, true, 1), (ended.State, ended.Name, ended.Final, ended.Item)); // final, outside the queue: the desk reports it
        Assert.Equal(["g", "g.1", "g.2"], after.BookDeskIds.Order(StringComparer.Ordinal));

        after.Tick(); // bound: written again with the same two
        Assert.Equal(["g.2", "g.1"], Stored(store).Items.Select(i => i.Id));
        after.Cancel(after.Queued[0], "the test");
        dial.Now = 1; // past the coalesce
        after.Tick(); // the group has no live item: it is forgotten, and its ended items with it
        Assert.Empty(Stored(store).Items);
    }

    [Fact]
    public void An_item_whose_line_no_longer_reads_ends_refused_by_that_name_once_her_guid_is_read()
    {
        var store = BookOf(0x50000001, Saved("q9", "quest no-such-quest", CommandEntryState.Queued, "held:not-running"), Saved("t1", "trip", CommandEntryState.Queued, "queued", number: 2));
        var runner = BookRunner(new SetDial(), store);
        Assert.Equal(["t1"], runner.Queued.Select(e => e.Id)); // never queued: its checks would read a request that is not there
        var gone = runner.BookDeskEntries[0];
        Assert.Equal(("q9", CommandEntryState.Queued), (gone.Id, gone.State));

        runner.Tick();
        Assert.Equal((CommandEntryState.Refused, "unknown-quest"), (gone.State, gone.Name));
        Assert.Contains("(re-read from the order book)", gone.Detail, StringComparison.Ordinal);
        Assert.Equal("q9", Assert.Single(runner.History).Id);
    }

    // ------------------------------------------------------------------------------------------------ the writes (B8)

    [Fact]
    public void Two_changes_in_one_second_write_the_book_once_and_a_later_one_writes_again()
    {
        var store = new MemoryCheckpointStore();
        var dial = new SetDial();
        var runner = BookRunner(dial, store);
        runner.Tick();
        Assert.Equal(0, store.Writes); // no file and no change: no book yet
        runner.Submit("trip", "chat", person: true);
        runner.Tick();
        Assert.Equal(1, store.Writes); // the first change writes at once

        dial.Now = 0.3;
        runner.Submit("rebuff", "chat", person: true);
        runner.Tick();
        dial.Now = 0.9;
        runner.Submit("home", "chat", person: true); // done at once (nothing runs to recall): into the history
        runner.Tick();
        Assert.Equal(1, store.Writes); // both inside the coalesce
        dial.Now = 1.0;
        runner.Tick();
        Assert.Equal(2, store.Writes); // one write carries both
        Assert.Equal(["chat-1", "chat-2"], Stored(store).Items.Select(i => i.Id));
        Assert.Equal("chat-3", Assert.Single(Stored(store).History).Id);

        dial.Now = 5;
        runner.Submit("status", "chat", person: true); // answered: only its number and the queue's version move, and the book saves them (the review: a restart starts past both)
        runner.Tick();
        Assert.Equal(3, store.Writes);
        runner.SaveNow(); // nothing moved since: the same text is no write
        Assert.Equal(3, store.Writes);
        runner.Submit("learn", "chat", person: true);
        runner.Tick();
        Assert.Equal(3, store.Writes); // inside the coalesce of the last write
        dial.Now = 6;
        runner.Tick();
        Assert.Equal(4, store.Writes); // a later change writes again

        dial.Now = 0.1; // a fresh session's clock starts again: a step backwards is due at once
        runner.Submit("quest tusk-female", "chat", person: true);
        runner.Tick();
        Assert.Equal(5, store.Writes);
    }

    [Fact]
    public void A_persons_stop_and_the_kill_switch_write_the_empty_book_at_once()
    {
        var store = new MemoryCheckpointStore();
        var dial = new SetDial();
        var runner = BookRunner(dial, store);
        runner.Submit("trip", "chat", person: true);
        runner.Submit("rebuff", "desk", "d1", by: "director", kind: "command");
        runner.Tick();
        Assert.Equal((1, 2), (store.Writes, Stored(store).Items.Count));

        dial.Now = 0.2; // inside the coalesce
        runner.StopByPerson("the test's stop");
        Assert.Equal(2, store.Writes); // at once, not at the next frame: a crash after the stop never resumes the stopped work
        var stopped = Stored(store);
        Assert.Empty(stopped.Items);
        Assert.Equal(["person-stopped", "person-stopped"], stopped.History.Select(h => h.Name));

        runner.Submit("trip", "chat", person: true);
        dial.Now = 0.4;
        runner.Tick();
        Assert.Equal(2, store.Writes); // an ordinary change waits for the coalesce
        dial.KillSwitch = true;
        runner.Tick();
        Assert.Equal(3, store.Writes);
        Assert.Empty(Stored(store).Items);
        Assert.Equal("kill-switch", Stored(store).History[^1].Name);
    }

    [Fact]
    public void A_failing_store_is_noted_once_and_the_queue_goes_on()
    {
        var store = new MemoryCheckpointStore { FailWrites = true };
        var log = new RecordingLogSink(LogSeverity.Info);
        var dial = new SetDial();
        var runner = BookRunner(dial, store, log);
        var a = runner.Submit("trip", "chat", person: true);
        runner.Tick();
        dial.Now = 2;
        var b = runner.Submit("rebuff", "chat", person: true);
        runner.Tick();
        dial.Now = 4;
        runner.Tick(); // the change is still unsaved: tried again, still failing
        Assert.Equal(0, store.Writes);
        Assert.Equal([a, b], runner.Queued); // the queue goes on
        static bool Failed(RecordedLogEntry e) => e.Severity == LogSeverity.Warning && e.Message.Contains("order book: could not be written", StringComparison.Ordinal);
        Assert.Single(log.Entries, Failed);

        store.FailWrites = false;
        dial.Now = 6;
        runner.Tick();
        Assert.Equal(1, store.Writes);
        Assert.Contains(log.Entries, e => e.Severity == LogSeverity.Info && e.Message.Contains("order book: written again", StringComparison.Ordinal));
        Assert.Equal(["chat-1", "chat-2"], Stored(store).Items.Select(i => i.Id));

        store.FailWrites = true;
        dial.Now = 8;
        runner.Submit("home", "chat", person: true);
        runner.Tick();
        Assert.Equal(2, log.Entries.Count(Failed)); // a new run of failures is noted again
    }

    // ------------------------------------------------------------------------------------------------ the guid (B9)

    [Fact]
    public void A_book_of_a_re_created_character_is_set_aside_and_its_desk_ids_refused_guard_character()
    {
        var store = new MemoryCheckpointStore();
        var before = BookRunner(new SetDial(), store);
        before.Submit("trip", "desk", "d1", by: "director", kind: "trip");
        before.SubmitGroup([new CommandItem("rebuff", "g.1", "rebuff"), new CommandItem("quest tusk-female", "g.2", "quest")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        before.Submit("home", "chat", person: true); // ended: in the history
        before.Tick();
        var text = store.Json;
        Assert.NotNull(text);

        var lines = new List<string>();
        var after = BookRunner(new SetDial { CharacterGuid = 0x50000002 }, store, lines: lines);
        Assert.Equal(3, after.Queued.Count); // held until her guid is read
        Assert.Single(after.History);
        after.Tick();

        Assert.Equal([text], store.Aside); // moved aside, never deleted
        Assert.Empty(after.Queued);
        Assert.Empty(after.History); // another character's ends are not hers
        Assert.Equal(["d1", "g.1", "g.2"], after.BookDeskEntries.Select(e => e.Id)); // the desk still reports each of its ids
        Assert.All(after.BookDeskEntries, e => Assert.Equal((CommandEntryState.Refused, "guard-character"), (e.State, e.Name)));
        Assert.All(after.BookDeskEntries, e => Assert.Equal("the saved queue was another character's (guid 0x50000001 in the file, 0x50000002 now)", e.Detail));
        Assert.StartsWith("order book: set aside: another character (guid 0x50000001 in the file, 0x50000002 now", after.BookNote, StringComparison.Ordinal);
        Assert.Equal(2, after.BookNotes); // the read, then the set aside
        Assert.Contains(lines, l => l.StartsWith(CommandRunner.Prefix + "order book: set aside: another character", StringComparison.Ordinal));

        var fresh = Stored(store); // the next write is a fresh book, hers
        Assert.Equal((0x50000002u, 0, 0), (fresh.CharacterGuid, fresh.Items.Count, fresh.History.Count));
    }

    [Fact]
    public void A_book_written_before_login_binds_to_the_first_guid()
    {
        var store = BookOf(0, Saved("d1", "trip", CommandEntryState.Queued, "held:not-running"));
        var dial = new SetDial { CharacterGuid = 0 };
        var runner = BookRunner(dial, store);
        runner.Tick();
        runner.Tick();
        Assert.Equal(0, store.Writes); // nothing is written before her guid is settled
        var entry = Assert.Single(runner.Queued);
        Assert.Equal("held:resume", entry.Name);
        Assert.Contains("not in the world yet", entry.Detail, StringComparison.Ordinal);

        dial.CharacterGuid = 0x50000001;
        runner.Tick();
        Assert.Empty(store.Aside);
        Assert.Equal(1, store.Writes); // bound: the book is written with her guid
        Assert.Equal(0x50000001u, Stored(store).CharacterGuid);
        Assert.Equal(["d1"], Stored(store).Items.Select(i => i.Id));
    }

    // ------------------------------------------------------------------------------------------------ the held:resume gate (B10)

    [Fact]
    public void A_resumed_ladder_never_starts_the_dial_and_waits_held_resume()
    {
        var store = BookOf(0x50000001, Saved("l1", "ladder", CommandEntryState.Queued, "queued"), Saved("t1", "trip", CommandEntryState.Queued, "held:not-running", number: 2));
        var dial = new SetDial();
        var runner = BookRunner(dial, store);
        for (var i = 0; i < 3; i++)
        {
            runner.Tick();
        }

        Assert.Equal(0, dial.Starts); // a restored ladder never launches the dial with no person's press
        Assert.Equal(["held:resume", "held:resume"], runner.Queued.Select(e => e.Name));
        var held = new Dictionary<string, int>();
        runner.CountHeld(held);
        Assert.Equal(2, held[CommandRunner.ResumeHold]);

        dial.Mode = AutopilotMode.Running; // a person's own start
        runner.Tick();
        var ladder = runner.History.Single(h => h.Id == "l1");
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (ladder.State, ladder.Name)); // read first: the job already runs
        Assert.Equal(0, dial.Starts);
    }

    [Fact]
    public void A_resumed_home_while_she_is_not_running_is_already_true_and_one_while_she_runs_waits_for_the_audit()
    {
        var off = BookRunner(new SetDial(), BookOf(0x50000001, Saved("h1", "home", CommandEntryState.Running, "recalling")));
        off.Tick();
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (off.History[^1].State, off.History[^1].Name)); // home is never held for the mode: nothing runs to recall

        var dial = new SetDial { Mode = AutopilotMode.Running, AuditDone = false };
        var running = BookRunner(dial, BookOf(0x50000001, Saved("h1", "home", CommandEntryState.Running, "recalling")));
        running.Tick();
        Assert.Equal("held:resume", running.Queued[0].Name);
        Assert.Equal(AutopilotMode.Running, dial.Mode);
        dial.AuditDone = true;
        running.Tick();
        Assert.Equal((CommandEntryState.Running, "recalling", AutopilotMode.Stopping), (running.Active!.State, running.Active.Name, dial.Mode)); // read first: she runs, so the recall is asked again
    }

    [Fact]
    public void A_resumed_item_waits_for_the_start_audit()
    {
        var store = BookOf(0x50000001, Saved("t1", "trip", CommandEntryState.Waiting, "waiting"));
        var dial = new SetDial { Mode = AutopilotMode.Running, AuditDone = false };
        var runner = BookRunner(dial, store);
        runner.Tick();
        var entry = Assert.Single(runner.Queued);
        Assert.Equal(("held:resume", 0), (entry.Name, entry.Attempts));
        Assert.Contains("her start checks run", entry.Detail, StringComparison.Ordinal);

        dial.AuditDone = true;
        runner.Tick();
        Assert.Equal(1, entry.Attempts); // asked (the set dial has no run in hand to take it)
        Assert.Equal((CommandEntryState.Refused, "not-running"), (entry.State, entry.Name));
    }

    // ------------------------------------------------------------------------------------------------ the take of a resumed item (B11)

    [Fact]
    public void A_twice_cut_item_ends_cut_again_unless_already_true()
    {
        var running = new SetDial { Mode = AutopilotMode.Running };
        var ladder = BookRunner(running, BookOf(0x50000001, Saved("l1", "ladder", CommandEntryState.Running, "starting", cuts: 1)));
        Assert.Equal(2, ladder.Queued[0].Cuts); // cut once before, and once by the restart
        ladder.Tick();
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (ladder.History[^1].State, ladder.History[^1].Name)); // already true wins

        var den = BookRunner(new SetDial { Mode = AutopilotMode.Running }, BookOf(0x50000001, Saved("n1", "den", CommandEntryState.Running, "running", cuts: 1)));
        den.Tick();
        Assert.Equal((CommandEntryState.Failed, "den" + CommandRunner.CutAgainSuffix), (den.History[^1].State, den.History[^1].Name)); // a proof kind has no already: past its one retry it fails by name
        Assert.Null(den.Active);
    }

    [Fact]
    public void A_resumed_quest_completed_since_it_was_accepted_ends_done_already()
    {
        var w = new ApWorld(Den, output) { Quests = new QuestTimers(BookName) };
        var autopilot = w.Autopilot(new AutopilotOptions());
        var accepted = w.Trip.View.Clock.Time.GetUtcNow().AddMinutes(-5);
        w.Quests.Complete(QuestCatalog.Get("tusk-female"), accepted.AddMinutes(2), QuestTimers.HowReply); // done after it was accepted, before the restart
        var dial = new ScenarioDial(w) { Scenario = autopilot };
        var runner = BookRunner(dial, BookOf(0, Saved("q1", "quest tusk-female", CommandEntryState.Waiting, "waiting", accepted: accepted)));
        var entry = Assert.Single(runner.Queued);
        var held = false;

        w.Run(autopilot, a => entry.Final || a.StopName is not null, 20000, a =>
        {
            runner.Tick();
            held |= !a.AuditDone && entry.Name == "held:resume";
        });

        Assert.True(held, "the item was not held for her start checks");
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName, 0), (entry.State, entry.Name, entry.Attempts)); // never asked of the dial
        Assert.Contains("completed since it was accepted", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_resumed_trip_after_the_audits_own_trip_ends_done_already_and_without_one_runs_once()
    {
        var ground = GroundCatalog.Get(Den);
        var short_ = new ApWorld(Den, output, held: l => ground.IsCarried(l.Wcid) ? l.Keep : Math.Max(l.StopUnder, l.TripUnder - 1)); // supply lines under their trip line: the start audit makes a supply trip
        var audited = short_.Autopilot(new AutopilotOptions());
        var runner = BookRunner(new ScenarioDial(short_) { Scenario = audited }, BookOf(0, Saved("t1", "trip", CommandEntryState.Waiting, "waiting")));
        var entry = runner.Queued[0];
        short_.Run(audited, a => entry.Final || a.StopName is not null, 20000, _ => runner.Tick());
        Assert.True(audited.TripsMade > 0, "the start audit made no trip");
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName, 0), (entry.State, entry.Name, entry.Attempts));

        var w = new ApWorld(Den, output);
        var plain = w.Autopilot(new AutopilotOptions());
        var again = BookRunner(new ScenarioDial(w) { Scenario = plain }, BookOf(0, Saved("t1", "trip", CommandEntryState.Running, "taken")));
        var trip = again.Queued[0];
        w.Run(plain, a => trip.Final || a.StopName is not null, 20000, _ => again.Tick());
        Assert.Equal((CommandEntryState.Done, "trip-done", 2, 1), (trip.State, trip.Name, trip.Attempts, trip.Cuts)); // no trip made since the restart: it runs once more (asked once before it, once now)
        Assert.Equal(1, plain.TripsMade);
    }

    [Theory]
    [InlineData(0.0, CommandEntryState.Done, CommandRunner.AlreadyName, 0)] // a margin of 0 s: a line down has 0 s left, which is not under it, so no line is due
    [InlineData(Lifestone.Client.Session.Mage.BuffOptions.DefaultRebuffMarginSeconds, CommandEntryState.Done, "rebuff-done", 1)] // the lines are down in the scripted world: due, so her pass runs once more
    public void A_resumed_rebuff_with_no_line_due_ends_done_already(double margin, CommandEntryState state, string name, int attempts)
    {
        var w = new ApWorld(Den, output);
        Lifestone.Client.Session.Mage.ArmourBuffLedger.For(w.Trip.View.State).MarkSeeded(); // the lines are judged one by one (unseeded, the read gives none and nothing is already true)
        var autopilot = w.Autopilot(new AutopilotOptions { Buff = new Lifestone.Client.Session.Mage.BuffOptions { RebuffMarginSeconds = margin } });
        var runner = BookRunner(new ScenarioDial(w) { Scenario = autopilot }, BookOf(0, Saved("r1", "rebuff", CommandEntryState.Waiting, "waiting")));
        var entry = runner.Queued[0];
        int? due = null;
        w.Run(autopilot, a => entry.Final || a.StopName is not null, 20000, a =>
        {
            if (entry.Name == "held:resume")
            {
                due = a.RebuffLinesDue(); // the read at the frame the gate opens
            }

            runner.Tick();
        });

        Assert.NotNull(due);
        Assert.Equal(margin == 0, due == 0); // the read itself: none due with no margin, some due with the default one
        Assert.Equal((state, name, attempts), (entry.State, entry.Name, entry.Attempts));
    }

    // ------------------------------------------------------------------------------------------------ one retry after a cut (B12)

    [Fact]
    public void A_scenario_replaced_while_taken_is_a_cut_and_retries_once()
    {
        var w = new ApWorld(Den, output);
        var dial = new ScenarioDial(w) { Scenario = w.Autopilot(new AutopilotOptions()) };
        var runner = BookRunner(dial, new MemoryCheckpointStore());
        var entry = runner.Submit("trip", "desk", "t1", by: "director", kind: "trip");
        Assert.Equal((CommandEntryState.Waiting, 1), (entry.State, entry.Attempts));
        w.Run(dial.Scenario!, _ => entry.State == CommandEntryState.Running || entry.Final, 20000, _ => runner.Tick());
        Assert.Equal((CommandEntryState.Running, "taken"), (entry.State, entry.Name));

        var fresh = w.Autopilot(new AutopilotOptions());
        dial.Scenario = fresh; // replaced while taken (a re-seat, a rung move): the first cut
        runner.Tick();
        Assert.Equal((CommandEntryState.Queued, "held:resume", 1, true), (entry.State, entry.Name, entry.Cuts, entry.Resumed)); // back at the head: the fresh run's start checks first
        Assert.Equal([entry], runner.Queued);

        w.Run(fresh, _ => entry.State == CommandEntryState.Running || entry.Final, 20000, _ => runner.Tick());
        Assert.Equal(0, fresh.TripsMade); // the fresh run made no trip of its own, so the trip it was asked is not made yet
        Assert.Equal((CommandEntryState.Running, 2), (entry.State, entry.Attempts)); // taken again once

        dial.Scenario = w.Autopilot(new AutopilotOptions()); // the second cut
        runner.Tick();
        Assert.Equal((CommandEntryState.Failed, "trip" + CommandRunner.CutAgainSuffix, 2), (entry.State, entry.Name, entry.Cuts));
        Assert.Empty(runner.Queued);
    }

    // ------------------------------------------------------------------------------------------------ a waiting head kept on a stop (B13)

    [Fact]
    public void A_waiting_order_stays_queued_when_the_run_stops_and_a_taken_one_fails_stopping()
    {
        var rig = QueueRigFighting(out var runner);
        var waiting = runner.Submit("trip", "desk", "t1", by: "director", kind: "trip");
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (waiting.State, waiting.Name));
        rig.Host.Stop("stop-file"); // the stop file's road: the run stops at its next safe point and recalls home
        runner.Tick();
        Assert.Equal((CommandEntryState.Queued, "held:not-running", 0), (waiting.State, waiting.Name, waiting.Cuts)); // never taken: back at the head, held, with no cut
        Assert.Equal([waiting], runner.Queued);
        Assert.Null(runner.Active);
        rig.Host.Dispose();

        var second = QueueRigFighting(out var other);
        var taken = other.Submit("trip", "desk", "t2", by: "director", kind: "trip");
        Assert.True(RunOrders(second, other, () => taken.State == CommandEntryState.Running || taken.Final), "the trip was never taken");
        Assert.Equal(CommandEntryState.Running, taken.State);
        second.Host.Stop("stop-file");
        other.Tick();
        Assert.Equal((CommandEntryState.Failed, "stopping"), (taken.State, taken.Name)); // a taken one keeps its end
        second.Host.Dispose();
    }

    [Fact]
    public void A_waiting_order_on_a_run_that_ended_goes_back_to_the_queue_uncut()
    {
        var w = new ApWorld(Den, output);
        var dial = new ScenarioDial(w) { Scenario = w.Autopilot(new AutopilotOptions()) };
        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance);
        var entry = runner.Submit("trip", "desk", "t1", by: "director", kind: "trip");
        Assert.Equal(CommandEntryState.Waiting, entry.State);

        (dial.Scenario, dial.Mode) = (null, AutopilotMode.Done); // the run ended and none is in hand: the order was never taken
        runner.Tick();
        Assert.Equal((CommandEntryState.Queued, "held:not-running", 0, false), (entry.State, entry.Name, entry.Cuts, entry.Resumed));
        Assert.Null(entry.Order); // a new order is asked at its next take
    }

    // ------------------------------------------------------------------------------------------------ after (B14)

    [Fact]
    public void An_item_after_an_order_waits_for_it_to_end_done()
    {
        var rig = new Rig(output, Den, new AutopilotOptions());
        var runner = Runner(rig);
        var trip = runner.Submit("trip", "desk", "t1", by: "director", kind: "trip"); // held: she is not running
        var group = runner.SubmitGroup([new CommandItem("rebuff", "g.1", "rebuff")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "t1");
        Assert.Null(group.Refusal);
        var item = group.Entries[0];
        Assert.Equal(("held:not-running", "held:after:t1", "t1"), (trip.Name, item.Name, item.After));
        var held = new Dictionary<string, int>();
        runner.CountHeld(held);
        Assert.Equal(1, held["after"]); // every after:<id> counts as after

        rig.Host.Toggle(rig.View);
        Assert.True(RunOrders(rig, runner, () => item.Final), "the item never ended");
        Assert.Equal((CommandEntryState.Done, "trip-done"), (trip.State, trip.Name));
        Assert.Equal((CommandEntryState.Done, "rebuff-done"), (item.State, item.Name)); // taken once the trip ended done
        rig.Host.Dispose();
    }

    [Fact]
    public void An_item_after_a_failed_order_is_refused_dependency_failed()
    {
        var dial = new SetDial();
        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance);
        var done = runner.Submit("home", "chat", person: true); // done at once: nothing runs to recall
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (done.State, done.Name));
        var trip = runner.Submit("trip", "desk", "t1", by: "director", kind: "trip");
        var group = runner.SubmitGroup([new CommandItem("home", "g.1", "home")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "t1");
        Assert.Equal("held:after:t1", group.Entries[0].Name); // home is never held for the mode, but it waits for what it comes after

        dial.Mode = AutopilotMode.Running;
        runner.Tick(); // the trip is asked: the set dial has no run to take it
        Assert.Equal((CommandEntryState.Refused, "not-running"), (trip.State, trip.Name));
        Assert.Equal((CommandEntryState.Refused, CommandRunner.DependencyFailedPrefix + "t1"), (group.Entries[0].State, group.Entries[0].Name));
        Assert.Contains("t1 ended refused:not-running", group.Entries[0].Detail, StringComparison.Ordinal);

        var late = runner.SubmitGroup([new CommandItem("rebuff", "h.1", "rebuff")], "h", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "t1");
        Assert.Equal((CommandRunner.DependencyFailedPrefix + "t1", 0), (late.Refusal, late.Entries.Count)); // known failed: refused at once, whole
        var unknown = runner.SubmitGroup([new CommandItem("rebuff", "u.1", "rebuff")], "u", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "nobody");
        Assert.Equal(CommandRunner.DependencyUnknownPrefix + "nobody", unknown.Refusal);
        var self = runner.SubmitGroup([new CommandItem("rebuff", "s.1", "rebuff")], "s", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "s");
        Assert.Equal("bad-args", self.Refusal);
        Assert.Null(runner.SubmitGroup([new CommandItem("rebuff", "v.1", "rebuff")], "v", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: done.Id).Refusal);
    }

    [Fact]
    public void After_survives_a_restart_through_the_saved_history()
    {
        var store = new MemoryCheckpointStore();
        var before = BookRunner(new SetDial(), store);
        var home = before.Submit("home", "desk", "h1", by: "director", kind: "command"); // done at once
        before.Submit("trip", "desk", "t1", by: "director", kind: "trip"); // held
        before.SubmitGroup([new CommandItem("rebuff", "a.1", "rebuff")], "a", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "h1");
        before.SubmitGroup([new CommandItem("quest tusk-female", "b.1", "quest")], "b", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "t1");
        before.Tick();
        Assert.Equal(CommandEntryState.Done, home.State);

        var dial = new SetDial { Mode = AutopilotMode.Running };
        var after = BookRunner(dial, store);
        Assert.Equal(["t1", "a.1", "b.1"], after.Queued.Select(e => e.Id));
        Assert.Equal(((string?)null, (string?)"t1"), (after.Queued[1].After, after.Queued[2].After)); // h1 had ended done when a came: released at once, so the book keeps no after for it; t1 was live
        after.Tick();
        // t1 is read again and asked (no run in hand: refused), and its end refuses b.1 at once; a.1 waits for nothing more, so it is asked too
        Assert.Equal((CommandEntryState.Refused, "not-running"), (after.History.Single(h => h.Id == "t1").State, after.History.Single(h => h.Id == "t1").Name));
        Assert.Equal("not-running", after.History.Single(h => h.Id == "a.1").Name);
        Assert.Equal(CommandRunner.DependencyFailedPrefix + "t1", after.History.Single(h => h.Id == "b.1").Name);
    }

    // ------------------------------------------------------------------------------------------------ the desk closed (B15)

    [Fact]
    public void Desk_items_not_started_hold_desk_closed_and_the_active_one_finishes()
    {
        var dial = new SetDial { Mode = AutopilotMode.Running };
        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance);
        var active = runner.Submit("home", "desk", "d1", by: "director", kind: "command"); // recalls: the set dial stops
        var queued = runner.Submit("trip", "desk", "d2", by: "director", kind: "trip");
        var chat = runner.Submit("rebuff", "chat", person: true);
        Assert.Equal((CommandEntryState.Running, "recalling"), (active.State, active.Name));

        runner.DeskClosed = "the desk faulted (a test)";
        runner.Tick();
        Assert.Equal((CommandEntryState.Running, "recalling"), (active.State, active.Name)); // the active one is never touched
        Assert.Equal(("held:desk-closed", "queued"), (queued.Name, chat.Name)); // a chat item is not held
        Assert.Contains("the desk faulted (a test)", queued.Detail, StringComparison.Ordinal);

        dial.Mode = AutopilotMode.Done;
        runner.Tick();
        Assert.Equal((CommandEntryState.Done, "home"), (active.State, active.Name)); // it finishes
        Assert.Equal(("held:desk-closed", "held:not-running"), (queued.Name, chat.Name));
        var held = new Dictionary<string, int>();
        runner.CountHeld(held);
        Assert.Equal(1, held[CommandRunner.DeskClosedHold]);

        runner.DeskClosed = null; // the desk opened again
        runner.Tick();
        Assert.Equal("held:not-running", queued.Name);
    }

    // ------------------------------------------------------------------------------------------------ the S4 review's fixes (the runner's lane)

    [Fact]
    public void A_book_of_another_guid_that_cannot_be_moved_aside_is_never_overwritten_and_the_move_is_tried_again()
    {
        var inner = BookOf(0x50000001, Saved("t1", "trip", CommandEntryState.Queued, "queued"));
        var text = inner.Json!;
        var store = new StuckStore(inner);
        var dial = new SetDial { CharacterGuid = 0x50000002 }; // her name, another guid: re-created under the same name
        var runner = BookRunner(dial, store);
        runner.Tick(); // the guid check: the move fails
        var t1 = runner.BookDeskEntries[0];
        Assert.Equal((CommandEntryState.Refused, "guard-character"), (t1.State, t1.Name)); // the guid rule still ends its items
        Assert.Contains("it could not be moved aside", runner.BookNote, StringComparison.Ordinal);
        Assert.Contains("nothing is written until it is", runner.BookNote, StringComparison.Ordinal);
        var notes = runner.BookNotes;

        runner.Submit("trip", "chat", person: true);
        dial.Now = 0.5;
        runner.Tick();
        runner.SaveNow();
        Assert.Equal((text, 0, 1), (inner.Json, inner.Writes, store.Tries)); // never written over, and not tried again inside the second
        dial.Now = 2;
        runner.Tick();
        runner.StopByPerson("the test's stop"); // its at-once write is held too
        Assert.Equal((text, 0, 2), (inner.Json, inner.Writes, store.Tries)); // tried again once the second passed: it failed again
        Assert.Equal(notes, runner.BookNotes); // noted once

        store.Fails = false;
        dial.Now = 3.5;
        runner.Tick();
        Assert.Equal([text], inner.Aside); // moved at last, never deleted
        Assert.Equal(1, inner.Writes); // then hers is written
        Assert.Equal((0x50000002u, 0), (Stored(inner).CharacterGuid, Stored(inner).Items.Count));
        Assert.Contains("moved to memory aside #1", runner.BookNote, StringComparison.Ordinal);
    }

    [Fact]
    public void A_torn_book_that_cannot_be_moved_aside_is_never_overwritten_until_it_is_moved_or_gone()
    {
        var inner = new MemoryCheckpointStore { Json = "{" };
        var store = new StuckStore(inner);
        var dial = new SetDial();
        var runner = BookRunner(dial, store);
        Assert.Equal(1, store.Tries); // the load's own move
        Assert.StartsWith("order book: set aside: torn:", runner.BookNote, StringComparison.Ordinal);
        Assert.Contains("it could not be moved aside", runner.BookNote, StringComparison.Ordinal);
        Assert.Contains("nothing is written until it is", runner.BookNote, StringComparison.Ordinal);
        runner.Tick(); // bound at once (nothing was read): still nothing is written
        runner.Submit("trip", "chat", person: true);
        dial.Now = 2;
        runner.Tick();
        dial.Now = 4;
        runner.Tick();
        Assert.Equal(("{", 0, 3), (inner.Json, inner.Writes, store.Tries)); // tried at load, then at most once a second

        inner.Json = null; // the file was taken away: the move still fails (nothing to move), and the store reads no file
        dial.Now = 6;
        runner.Tick();
        Assert.Equal(1, inner.Writes);
        Assert.Equal(["chat-1"], Stored(inner).Items.Select(i => i.Id));
        Assert.Empty(inner.Aside);
    }

    [Fact]
    public void Another_characters_login_leaves_the_book_unbound_and_untouched_and_each_new_login_is_judged_again()
    {
        var store = BookOf(0x50000001, Saved("t1", "trip", CommandEntryState.Queued, "queued"));
        var text = store.Json;
        var dial = new SetDial { CharacterGuid = 0x50000002, CharacterName = "Holtburg Hunter" };
        var runner = BookRunner(dial, store);
        runner.Tick();
        runner.Submit("rebuff", "chat", person: true); // that character's own order: held not-running, never written into her book
        dial.Now = 2;
        runner.Tick();
        runner.SaveNow();
        Assert.Equal((text, 0), (store.Json, store.Writes));
        Assert.Empty(store.Aside); // nothing set aside
        var t1 = runner.Queued.Single(e => e.Id == "t1");
        Assert.Equal((CommandEntryState.Queued, "held:resume"), (t1.State, t1.Name)); // not refused guard-character: it waits for her
        Assert.Contains("another character is in the world (Holtburg Hunter)", t1.Detail, StringComparison.Ordinal);
        Assert.StartsWith("order book: not bound: the character in the world is Holtburg Hunter, not BSD Mage", runner.BookNote, StringComparison.Ordinal);
        var notes = runner.BookNotes;
        runner.Tick();
        Assert.Equal(notes, runner.BookNotes); // one note for the login

        (dial.CharacterGuid, dial.CharacterName) = (0, null); // that character leaves the world
        runner.Tick();
        (dial.CharacterGuid, dial.CharacterName) = (0x50000001, null); // her PlayerCreate: her name follows in her own CreateObject
        dial.Now = 4;
        runner.Tick();
        Assert.Equal(0, store.Writes); // not judged before her name is read
        dial.CharacterName = BookName;
        runner.Tick();
        Assert.Empty(store.Aside); // her own book, her own guid: bound, never set aside
        Assert.Equal(1, store.Writes);
        Assert.Equal(0x50000001u, Stored(store).CharacterGuid);
        Assert.Contains("t1", Stored(store).Items.Select(i => i.Id));
        Assert.Contains("the autopilot is off", t1.Detail, StringComparison.Ordinal); // it waits for her start checks now

        (dial.CharacterGuid, dial.CharacterName) = (0, null); // she logs off to the character list
        runner.Tick();
        (dial.CharacterGuid, dial.CharacterName) = (0x50000002, "Holtburg Hunter"); // and another logs in, in the same process
        runner.Submit("home", "chat", person: true); // done at once: the queue moved
        dial.Now = 6;
        runner.Tick();
        Assert.Equal(1, store.Writes); // judged again at the new login: unbound, nothing written
        Assert.Empty(store.Aside);
        Assert.Contains("another character is in the world (Holtburg Hunter)", t1.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_resumed_home_while_an_unattended_start_is_pending_waits_for_the_run_and_its_audit_then_recalls()
    {
        var dial = new SetDial(); // off: the unattended start's press waits for the kit
        var runner = BookRunner(dial, BookOf(0x50000001, Saved("h1", "home", CommandEntryState.Running, "recalling")));
        runner.StartPending = true;
        runner.Tick();
        var h1 = Assert.Single(runner.Queued);
        Assert.Equal("held:resume", h1.Name);
        Assert.Contains("the run starts by itself", h1.Detail, StringComparison.Ordinal);
        (dial.Mode, dial.AuditDone) = (AutopilotMode.Running, false); // the run started: her start checks run
        runner.Tick();
        Assert.Equal("held:resume", h1.Name);
        dial.AuditDone = true;
        runner.Tick();
        Assert.Equal((CommandEntryState.Running, "recalling", AutopilotMode.Stopping), (h1.State, h1.Name, dial.Mode)); // it holds her: the recall is asked of the run that started

        var other = BookRunner(new SetDial(), BookOf(0x50000001, Saved("h1", "home", CommandEntryState.Running, "recalling")));
        other.StartPending = true;
        other.Tick();
        Assert.Equal("held:resume", other.Queued[0].Name);
        other.StartPending = false; // no start is pending (it was refused): nothing runs to recall
        other.Tick();
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (other.History[^1].State, other.History[^1].Name));
    }

    [Fact]
    public void An_after_that_ended_done_is_released_at_its_end_and_never_judged_again_from_the_history()
    {
        var dial = new SetDial { Mode = AutopilotMode.Running };
        var runner = BookRunner(dial, new MemoryCheckpointStore());
        var a = runner.SubmitGroup([new CommandItem("home", "a.1", "home")], "a", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal((CommandEntryState.Running, "recalling"), (a.Entries[0].State, a.Entries[0].Name)); // the group's only item is the active order
        var b = runner.SubmitGroup([new CommandItem("rebuff", "b.1", "rebuff")], "b", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "a");
        var item = b.Entries[0];
        dial.Mode = AutopilotMode.Done; // the recall ends: the group a ended done
        runner.Tick();
        Assert.Equal((CommandEntryState.Done, "home"), (a.Entries[0].State, a.Entries[0].Name));
        Assert.Equal(("held:not-running", (string?)null), (item.Name, item.After)); // released at its end: it waits only for the run now

        dial.Mode = AutopilotMode.Off;
        var home = runner.Submit("home", "desk", "h2", by: "director", kind: "command"); // done at once: nothing runs to recall
        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (home.State, home.Name));
        var late = runner.SubmitGroup([new CommandItem("quest tusk-female", "k.1", "quest")], "k", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "h2");
        Assert.Null(late.Refusal);
        Assert.Null(late.Entries[0].After); // it ended done before the group came: released at once

        for (var i = 0; i < InstructionLimits.HistoryCap; i++)
        {
            runner.Submit("quest no-such-quest", "chat", person: true); // refused: each end pushes the oldest out of the history
        }

        Assert.DoesNotContain(runner.History, h => h.Id is "a.1" or "h2");
        runner.Tick();
        dial.Now = 2;
        runner.Tick();
        Assert.Equal(("held:not-running", "held:not-running"), (item.Name, late.Entries[0].Name)); // neither is refused dependency-failed for an end the history no longer holds
    }

    [Fact]
    public void An_after_that_ended_any_other_way_refuses_its_dependents_at_its_end()
    {
        var dial = new SetDial { Mode = AutopilotMode.Running };
        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance);
        var home = runner.Submit("home", "desk", "h1", by: "director", kind: "command"); // recalls: the active order
        var group = runner.SubmitGroup([new CommandItem("rebuff", "g.1", "rebuff"), new CommandItem("trip", "g.2", "trip")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "h1");
        dial.Mode = AutopilotMode.Off; // the dial left the stop before it ended: the recall fails
        runner.Tick();
        Assert.Equal((CommandEntryState.Failed, "off"), (home.State, home.Name));
        Assert.Equal((CommandEntryState.Refused, CommandRunner.DependencyFailedPrefix + "h1"), (group.Entries[0].State, group.Entries[0].Name));
        Assert.Contains("h1 ended failed:off, not done", group.Entries[0].Detail, StringComparison.Ordinal);
        Assert.Equal((CommandEntryState.Cancelled, "group-failed:g.1"), (group.Entries[1].State, group.Entries[1].Name)); // the group stops on its first item's refusal
    }

    [Fact]
    public void A_change_of_only_the_numbers_is_written_so_no_chat_id_or_version_repeats_after_a_restart()
    {
        var store = new MemoryCheckpointStore();
        var dial = new SetDial();
        var before = BookRunner(dial, store);
        before.Submit("trip", "chat", person: true);
        before.Tick();
        Assert.Equal(1, store.Writes);
        dial.Now = 2;
        var status = before.Submit("status", "chat", person: true); // answered: only the numbers and the queue's version move
        before.Tick();
        Assert.Equal(2, store.Writes);
        Assert.Equal((status.Number, before.QueueVersion), (Stored(store).NextNumber, Stored(store).QueueVersion));

        var after = BookRunner(new SetDial(), store);
        Assert.True(after.QueueVersion > before.QueueVersion, "the queue's version did not rise past the last one shown");
        var next = after.Submit("rebuff", "chat", person: true);
        Assert.Equal("chat-3", next.Id); // never the answered line's chat-2 again
    }

    [Fact]
    public void An_item_after_the_active_order_reads_held_after_and_is_counted()
    {
        var dial = new SetDial { Mode = AutopilotMode.Running };
        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance);
        var home = runner.Submit("home", "desk", "h1", by: "director", kind: "command"); // recalls: the active order
        Assert.Equal((CommandEntryState.Running, "recalling"), (home.State, home.Name));
        var group = runner.SubmitGroup([new CommandItem("rebuff", "g.1", "rebuff")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "h1");
        var item = group.Entries[0];
        Assert.Equal((CommandEntryState.Queued, "held:after:h1"), (item.State, item.Name)); // said at once, behind the active order
        runner.Tick();
        Assert.Equal("held:after:h1", item.Name);
        var held = new Dictionary<string, int>();
        runner.CountHeld(held);
        Assert.Equal(1, held["after"]);

        dial.Mode = AutopilotMode.Done;
        runner.Tick();
        Assert.Equal((CommandEntryState.Done, "home"), (home.State, home.Name));
        Assert.Equal("held:not-running", item.Name); // released: it waits only for the run now
    }

    [Fact]
    public void A_persons_hold_refuses_a_models_resumed_and_after_items_and_keeps_a_persons_own_held()
    {
        var dial = new SetDial { PersonHold = true, Mode = AutopilotMode.Interrupted }; // a person's stop holds the dial
        var runner = BookRunner(dial, BookOf(0x50000001, Saved("d1", "trip", CommandEntryState.Queued, "queued"), Saved("chat-2", "rebuff", CommandEntryState.Queued, "queued", source: "chat", number: 2)));
        runner.Tick();
        var model = runner.History.Single(h => h.Id == "d1");
        Assert.Equal((CommandEntryState.Refused, "person-stopped"), (model.State, model.Name)); // a model's resumed item never waits out a person's hold
        var person = Assert.Single(runner.Queued);
        Assert.Equal(("chat-2", "held:resume"), (person.Id, person.Name)); // a person's own waits for their press

        var group = runner.SubmitGroup([new CommandItem("quest tusk-female", "g.1", "quest")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null, after: "chat-2");
        Assert.Null(group.Refusal);
        Assert.Equal((CommandEntryState.Refused, "person-stopped"), (group.Entries[0].State, group.Entries[0].Name)); // nor does a model's item after an order
    }

    [Fact]
    public void A_resumed_trip_waits_while_the_run_owes_a_trip_and_then_reads_it_made()
    {
        var w = new ApWorld(Den, output);
        var run = w.Autopilot(new AutopilotOptions(), seed: new AutopilotSeed(1, 0, PendingTrip: Lifestone.Client.Session.Scenarios.Journey.JourneyStations.TripByCounters)); // a hand-back that owes a trip
        var runner = BookRunner(new ScenarioDial(w) { Scenario = run }, BookOf(0, Saved("t1", "trip", CommandEntryState.Waiting, "waiting")));
        var entry = runner.Queued[0];
        var owed = false;
        var askedWhileOwed = false;
        w.Run(run, a => entry.Final || a.StopName is not null, 20000, a =>
        {
            var (pending, attempts) = (a.TripPending, entry.Attempts);
            runner.Tick();
            owed |= a.AuditDone && a.TripPending && entry.Name == "held:resume" && entry.Detail.Contains("the run owes a trip", StringComparison.Ordinal);
            askedWhileOwed |= attempts == 0 && entry.Attempts > 0 && pending; // the frame it is first asked (its own trip owes one after that)
        });

        Assert.True(owed, "the resumed trip was not held while the run owed its own");
        Assert.False(askedWhileOwed, "the resumed trip was asked while the run owed its own");
        Assert.Equal(1, run.TripsMade); // the run's own trip found none due (its station ends skipped=no-trip-due) and made none, so the order's trip is the one made
        Assert.Equal((CommandEntryState.Done, "trip-done", 1), (entry.State, entry.Name, entry.Attempts)); // read first after the owed one: not made, so asked once
    }

    [Fact]
    public void A_resumed_item_past_its_saved_life_ends_expired_at_the_first_tick()
    {
        var now = new DateTimeOffset(2026, 11, 22, 18, 0, 0, TimeSpan.Zero);
        var dial = new SetDial { Utc = now, CharacterGuid = 0 }; // the game was down past its life; she is not in the world yet
        var runner = BookRunner(dial, BookOf(0x50000001, Saved("t1", "trip", CommandEntryState.Queued, "held:not-running", life: now.AddMinutes(-1)), Saved("t2", "rebuff", CommandEntryState.Queued, "queued", number: 2, life: now.AddHours(1))));
        Assert.Equal([now.AddMinutes(-1), now.AddHours(1)], runner.Queued.Select(e => e.LifeUtc!.Value)); // the saved lives come back
        runner.Tick();
        var t1 = runner.History.Single(h => h.Id == "t1");
        Assert.Equal((CommandEntryState.Cancelled, "expired"), (t1.State, t1.Name));
        Assert.Equal(("t2", "held:resume"), (runner.Queued.Single().Id, runner.Queued.Single().Name));
    }

    [Fact]
    public void A_resumed_once_quest_recorded_done_ends_done_already()
    {
        const string Key = "tusk-female";
        var w = new ApWorld(Den, output) { Prime = c => c.Facts.MarkQuestDone(Key) }; // a station saw it done
        var autopilot = w.Autopilot(new AutopilotOptions());
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale() with { Ladder = new QuestLadder(0, 1000, Once: true) }]; // a one-time climbing errand
        var runner = BookRunner(new ScenarioDial(w) { Scenario = autopilot }, BookOf(0, Saved("q1", "quest " + Key, CommandEntryState.Waiting, "waiting")));
        var entry = Assert.Single(runner.Queued);
        w.Run(autopilot, a => entry.Final || a.StopName is not null, 20000, _ => runner.Tick());

        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName, 0), (entry.State, entry.Name, entry.Attempts)); // never asked of the dial
        Assert.Contains("is recorded done, and it runs once", entry.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_den_item_never_overtakes_an_earlier_item_of_its_group_held_resume()
    {
        var w = new ApWorld(Den, output);
        var run = w.Autopilot(new AutopilotOptions(), seed: new AutopilotSeed(1, 0, PendingTrip: Lifestone.Client.Session.Scenarios.Journey.JourneyStations.TripByCounters));
        var runner = BookRunner(new ScenarioDial(w) { Scenario = run }, BookOf(0, Saved("g.1", "trip", CommandEntryState.Queued, "queued", group: "g", item: 1), Saved("g.2", "den", CommandEntryState.Queued, "queued", number: 2, group: "g", item: 2)));
        var (trip, den) = (runner.Queued[0], runner.Queued[1]);
        var owed = false;
        var overtook = false;
        w.Run(run, a => trip.Final || a.StopName is not null, 20000, a =>
        {
            runner.Tick();
            owed |= a.AuditDone && a.TripPending && trip.Name == "held:resume";
            overtook |= !trip.Final && den.Attempts > 0;
        });

        Assert.True(owed, "the trip item was not held for the run's own trip");
        Assert.False(overtook, "the den item was asked while its group's trip item was held resume");
    }

    [Fact]
    public void A_persons_cancel_and_clear_write_the_book_at_once()
    {
        var store = new MemoryCheckpointStore();
        var dial = new SetDial();
        var runner = BookRunner(dial, store);
        runner.Submit("trip", "chat", person: true);
        runner.Submit("rebuff", "chat", person: true);
        runner.Submit("quest tusk-female", "chat", person: true);
        runner.Tick();
        Assert.Equal((1, 3), (store.Writes, Stored(store).Items.Count));

        dial.Now = 0.2; // inside the coalesce
        runner.Submit("cancel", "chat", person: true); // the newest
        Assert.Equal((2, 2), (store.Writes, Stored(store).Items.Count)); // at once: a crash after it never resumes what the person took off
        dial.Now = 0.4;
        runner.Submit("clear", "chat", person: true);
        Assert.Equal((3, 0), (store.Writes, Stored(store).Items.Count));
    }

    /// <summary>A store whose set-aside fails while <see cref="Fails"/> holds (a file held by a scanner or an editor without delete sharing), over a memory store.</summary>
    private sealed class StuckStore(MemoryCheckpointStore inner) : IAutopilotCheckpointStore
    {
        public bool Fails { get; set; } = true;

        public int Tries { get; private set; }

        public string Describe => "stuck";

        public string? Read() => inner.Read();

        public void Write(string json) => inner.Write(json);

        public string SetAside()
        {
            Tries++;
            return Fails ? throw new IOException("the file is in use") : inner.SetAside();
        }
    }
}

/// <summary>An <see cref="ICommandDial"/> over one scenario the test steps by hand (<see cref="ApWorld.Run"/>), which the test may replace: running unless told otherwise, the job's task, her guid and the run's own audit.</summary>
internal sealed class ScenarioDial(ApWorld world) : ICommandDial
{
    public AutopilotScenario? Scenario { get; set; }

    public AutopilotMode Mode { get; set; } = AutopilotMode.Running;

    public bool PersonHold => false;

    public bool InterruptedByOrder => false;

    public bool KillSwitch => false;

    public AutopilotTask Task => AutopilotTask.Job;

    public int Seats => 0;

    public double Now => world.Now;

    public DateTimeOffset Utc => world.Trip.View.Clock.Time.GetUtcNow();

    public int Level { get; set; } = 1;

    public uint CharacterGuid => world.Trip.View.State.Self.Guid;

    /// <summary>The book's character while she is in the world (the scripted world names its player otherwise); null outside it.</summary>
    public string? CharacterName => world.Trip.View.State.Self.Guid == 0 ? null : Lifestone.Client.Session.Mage.MageTemplate.CharacterName;

    public bool AuditDone => Scenario?.AuditDone == true;

    public string LastDecision => "the scenario dial";

    public OrderLeases? Leases { get; set; }

    public OrderPolicy? Policy { get; set; }

    /// <summary>The items she holds by guid, with their names and whether worn (<see cref="ICommandDial.Held"/>): empty unless the test fills it.</summary>
    public Dictionary<uint, (string Name, bool Worn)> HeldItems { get; } = [];

    public (string Name, bool Worn)? Held(uint guid) => HeldItems.TryGetValue(guid, out var held) ? held : null;

    public bool MoveOnWaiting { get; set; }

    public string? UseTask(AutopilotTask task) => null;

    public string Start(bool person) => "started";

    public string StopHere(string via) => "stopped where she stands";

    public bool PauseByOrder(string via) => false;

    public void StopHome(string via) => Scenario?.RequestStop(via);

    public string? AskSeat(AutopilotTask task, string why) => "seat-rate";
}

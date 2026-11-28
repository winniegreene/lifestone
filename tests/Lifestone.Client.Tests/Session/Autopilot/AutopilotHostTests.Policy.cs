using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The runner's pins and keeps (docs/instructions.md section 4, "Pins and keeps"): a policy order is stored at once, saved in the order book at once and never an entry; its checks
/// refuse by name in order; the book carries it across a restart and drops it with a re-created character's book; the stops leave it. An order's buy, get and hunt with <c>until item</c> claim their keeps at their ask (the hunt at
/// its lease's arm) and keep them at any end once taken; an item never taken gives them back. The chat lines are answered at once. Every guid, weenie and count is a test argument; the errand's ware and vendor are the catalog's.
/// </summary>
public sealed partial class AutopilotHostTests
{
    private const uint PinnedRing = 0x80000101;
    private const uint KeptWare = 2434;

    /// <summary>The scripted scenario's dial with a policy, a runner over a book (bound at its first frame), and the log.</summary>
    private (LeaseDial Dial, CommandRunner Runner, MemoryCheckpointStore Store, RecordingLogSink Log) PolicyRig(bool book = true)
    {
        var (_, dial) = LeaseRig();
        dial.Policy = new OrderPolicy();
        var store = new MemoryCheckpointStore();
        var log = new RecordingLogSink();
        var runner = LeaseRunner(dial, log, book ? store : null);
        runner.Tick(); // her guid and name settle: the book binds, and the policy with it
        return (dial, runner, store, log);
    }

    /// <summary>Stands for the scenario's end of an errand order: taken at the known state or not, and its one item's result.</summary>
    private static void ErrandEnd(CommandRunner runner, CommandEntry entry, bool taken, bool ok, string name)
    {
        var order = Assert.IsType<ScenarioOrder>(entry.Order);
        order.TakenAt = taken ? "known-state" : null;
        (order.State, order.Outcome, order.Detail) = (ok ? ScenarioOrderState.Done : ScenarioOrderState.Failed, ok ? "done" : (taken ? "failed:" : "refused:") + name, "scripted by the test");
        order.Results = [new ErrandItemResult(entry.Id, ok, ok ? "done" : name, "scripted by the test")];
        runner.Tick();
    }

    // ------------------------------------------------------------------------------------------------ the store and its checks

    [Fact]
    public void A_pin_and_a_keep_are_stored_at_once_saved_in_the_book_and_never_an_entry()
    {
        var (dial, runner, store, log) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", true);
        var policy = dial.Policy!;
        var (version, writes) = (runner.QueueVersion, store.Writes);

        var pin = runner.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: false);
        Assert.Equal((true, "stored", policy.Revision), (pin.Stored, pin.Name, pin.Revision));
        Assert.Equal("pin 0x80000101 'Test Ring': pinned (worn); in force at her next safe point", pin.Detail);
        Assert.True(runner.QueueVersion > version, "the policy's change did not move the queue's version (the picture and the book follow it)");
        Assert.Equal(writes + 1, store.Writes); // saved at once
        var saved = Assert.Single(Stored(store).Policy!.Pins);
        Assert.Equal((PinnedRing, "o1", dial.Utc), (saved.Guid, saved.By.Single(), saved.Utc));
        Assert.Contains(log.Entries, e => e.Severity == LogSeverity.Info && e.Message.StartsWith("autopilot policy: o1 pin 0x80000101: stored, revision ", StringComparison.Ordinal));

        var again = runner.Policy("pin", "0x80000101", 1, "o9", person: false, dryRun: false);
        Assert.Equal((false, "already", "pin 0x80000101 'Test Ring': already pinned (by o1); o9 joins its claimants, so it stands until an unpin or until none of them claims it"), (again.Stored, again.Name, again.Detail));
        Assert.Equal(writes + 2, store.Writes); // the new claimant is saved at once
        Assert.Equal(["o1", "o9"], policy.Pins.Single().By);
        Assert.Equal("already", runner.Policy("pin", "0x80000101", 1, "o9", person: false, dryRun: false).Name);
        Assert.Equal(writes + 2, store.Writes); // nothing changed, nothing written

        Assert.Equal("stored", runner.Policy("keep", "2434", 5, "o2", person: false, dryRun: false).Name);
        var joined = runner.Policy("keep", "2434", 3, "o3", person: false, dryRun: false); // a new claimant joins; the count stays the larger
        Assert.Equal((true, "keep 2434 (5): kept from the sale, a drop for room and the bank (by o2, o3); in force at her next safe point"), (joined.Stored, joined.Detail));
        Assert.Equal((KeptWare, 5, "o2,o3"), (policy.Keeps[0].Wcid, policy.Keeps[0].Have, string.Join(",", policy.Keeps[0].By)));
        var notKept = runner.Policy("unkeep", "9999", 1, "o4", person: false, dryRun: false);
        Assert.Equal(("already", "unkeep 9999: it is not kept"), (notKept.Name, notKept.Detail));
        Assert.Equal("already", runner.Policy("unpin", "0x80000102", 1, "o4", person: false, dryRun: false).Name);

        Assert.Empty(runner.Queued); // never an entry: no queue slot, no active, no history
        Assert.Null(runner.Active);
        Assert.Empty(runner.History);

        Assert.Equal("stored", runner.Policy("unpin", "0x80000101", 1, "o5", person: false, dryRun: false).Name);
        Assert.Equal("stored", runner.Policy("unkeep", "2434", 1, "o5", person: false, dryRun: false).Name); // the whole keep, every claimant
        Assert.Empty(policy.Pins);
        Assert.Empty(policy.Keeps);
        Assert.Null(Stored(store).Policy); // a book with none writes none
    }

    [Theory]
    [InlineData("worn", new[] { 0x80000101u }, new[] { 0x80000102u, 0x80000103u })]
    [InlineData("carried", new[] { 0x80000102u, 0x80000103u }, new[] { 0x80000101u })]
    [InlineData("all", new[] { 0x80000101u, 0x80000102u, 0x80000103u }, new uint[0])]
    public void An_unpin_of_a_scope_ends_the_pins_on_the_worn_pieces_the_rest_or_all(string scope, uint[] ended, uint[] left)
    {
        // 0x...101 is worn, 0x...102 is in her pack, 0x...103 was pinned and is no longer held: carried counts it.
        var (dial, runner, store, _) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", true);
        dial.HeldItems[0x80000102] = ("Test Amulet", false);
        dial.HeldItems[0x80000103] = ("Test Gloves", false);
        foreach (var guid in new[] { "0x80000101", "0x80000102", "0x80000103" })
        {
            Assert.Equal("stored", runner.Policy("pin", guid, 1, "o1", person: false, dryRun: false).Name);
        }

        dial.HeldItems.Remove(0x80000103);
        var policy = dial.Policy!;
        var dry = runner.Policy("unpin", scope, 1, "o2", person: false, dryRun: true);
        Assert.Equal("dry-run", dry.Name);
        Assert.Equal(3, policy.Pins.Count);

        var writes = store.Writes;
        var answer = runner.Policy("unpin", scope, 1, "o2", person: false, dryRun: false);
        Assert.Equal((true, "stored"), (answer.Stored, answer.Name));
        Assert.StartsWith(string.Create(CultureInfo.InvariantCulture, $"unpin {scope}: {ended.Length} pins end at her next safe point: "), answer.Detail, StringComparison.Ordinal);
        Assert.All(ended, g => Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"0x{g:X8}"), answer.Detail, StringComparison.Ordinal));
        Assert.Equal(left.Order(), policy.Pins.Select(p => p.Guid).Order());
        Assert.Equal(writes + 1, store.Writes); // saved at once, once

        var again = runner.Policy("unpin", scope, 1, "o3", person: false, dryRun: false);
        Assert.Equal((false, "already"), (again.Stored, again.Name));
    }

    [Fact]
    public void Each_check_of_a_policy_order_refuses_by_name_in_order_and_stores_nothing()
    {
        var (dial, runner, store, log) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", false);
        var policy = dial.Policy!;
        for (uint i = 1; i <= InstructionLimits.PolicyCap; i++)
        {
            policy.Keep(10_000 + i, 1, "filler", dial.Utc); // the keeps at the cap
        }

        var (revision, writes) = (policy.Revision, store.Writes);
        foreach (var (set, value, have, name) in new[]
        {
            ("default", "ladder", 1, "unknown-value"), // the desk's alone
            ("pin", "2434", 1, "bad-args"),
            ("keep", "0x80000101", 1, "bad-args"),
            ("keep", "2434", 0, "bad-args"),
            ("pin", "0x80000999", 1, "not-held"),
            ("keep", "2434", 1, "policy-full"),
        })
        {
            var answer = runner.Policy(set, value, have, "o1", person: false, dryRun: false);
            Assert.Equal((false, name), (answer.Stored, answer.Name));
            Assert.EndsWith("nothing was stored", answer.Detail, StringComparison.Ordinal);
        }

        Assert.Equal("stored", runner.Policy("keep", "10001", 1, "o1", person: false, dryRun: false).Name); // a standing keep takes no room
        revision = policy.Revision;
        writes = store.Writes;

        var dry = runner.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: true);
        Assert.Equal((false, "dry-run", "every check passed; nothing was stored"), (dry.Stored, dry.Name, dry.Detail));
        Assert.Equal((revision, writes), (policy.Revision, store.Writes));
        Assert.Empty(policy.Pins);
        Assert.Equal(6, log.Entries.Count(e => e.Severity == LogSeverity.Warning && e.Message.StartsWith("autopilot policy: o1 ", StringComparison.Ordinal)));

        // the book: unbound before her guid and name are read; none at all in a run that keeps none; no holder in the dial
        var (_, early) = LeaseRig();
        early.Policy = new OrderPolicy();
        early.HeldItems[PinnedRing] = ("Test Ring", false);
        var unbound = LeaseRunner(early, NullLogSink.Instance, new MemoryCheckpointStore()); // no frame yet
        Assert.Equal("book-unbound", unbound.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: false).Name);
        unbound.Tick();
        Assert.Equal("stored", unbound.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: false).Name);
        early.Policy = null;
        Assert.Equal("no-policy-holder", unbound.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: false).Name);
    }

    // ------------------------------------------------------------------------------------------------ the book across a restart, and another character's

    [Fact]
    public void Pins_and_keeps_come_back_from_the_book_and_a_re_created_characters_book_drops_them_with_its_note()
    {
        var store = new MemoryCheckpointStore();
        var first = new SetDial { Policy = new OrderPolicy(), Utc = new DateTimeOffset(2026, 11, 22, 15, 0, 0, TimeSpan.Zero) };
        first.HeldItems[PinnedRing] = ("Test Ring", true);
        var before = BookRunner(first, store);
        before.Tick();
        Assert.True(before.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: false).Stored);
        Assert.True(before.Policy("keep", "2434", 4, "o2", person: false, dryRun: false).Stored);

        var second = new SetDial { Policy = new OrderPolicy() };
        var after = BookRunner(second, store); // a second process: the book is read at the runner's construction
        Assert.Equal((PinnedRing, "o1", first.Utc), (second.Policy.Pins[0].Guid, second.Policy.Pins[0].By.Single(), second.Policy.Pins[0].Utc));
        Assert.Equal((KeptWare, 4, "o2"), (second.Policy.Keeps[0].Wcid, second.Policy.Keeps[0].Have, second.Policy.Keeps[0].By.Single()));
        Assert.Equal(0x50000001u, second.Policy.CharacterGuid); // the file's guid, before the bind
        Assert.NotNull(second.Policy.For(0x50000001));
        Assert.Null(second.Policy.For(0x50000002));
        after.Tick();
        Assert.Equal(0x50000001u, second.Policy.CharacterGuid);

        var third = new SetDial { Policy = new OrderPolicy(), CharacterGuid = 0x50000002 }; // her name under another guid: re-created
        var recreated = BookRunner(third, store);
        Assert.Single(third.Policy.Pins); // restored under the file's guid, which is not hers
        Assert.Null(third.Policy.For(0x50000002));
        recreated.Tick();
        Assert.Empty(third.Policy.Pins);
        Assert.Empty(third.Policy.Keeps);
        Assert.Equal(0x50000002u, third.Policy.CharacterGuid); // bound to her: her own pins may be stored now
        Assert.Contains("1 pin(s) and 1 keep(s) dropped", recreated.BookNote, StringComparison.Ordinal);
        Assert.Single(store.Aside); // the old book is kept aside, never deleted
        Assert.NotNull(OrderBookData.Parse(store.Aside[0], BookName, out _)?.Policy);
    }

    [Fact]
    public void A_persons_stop_the_kill_switch_a_models_stop_an_exit_and_clear_leave_the_pins_and_keeps()
    {
        var store = new MemoryCheckpointStore();
        var dial = new SetDial { Policy = new OrderPolicy() };
        dial.HeldItems[PinnedRing] = ("Test Ring", true);
        var runner = BookRunner(dial, store);
        runner.Tick();
        runner.Policy("pin", "0x80000101", 1, "o1", person: false, dryRun: false);
        runner.Policy("keep", "2434", 2, "o2", person: false, dryRun: false);
        var revision = dial.Policy.Revision;

        var n = 0;
        foreach (var (name, stop) in new (string, Action)[]
        {
            ("a person's /stop", () => runner.StopByPerson("chat")),
            ("the kill switch", () =>
            {
                dial.KillSwitch = true;
                runner.Tick();
                dial.KillSwitch = false;
            }),
            ("a model's stop", () => runner.StopAll("director", "steer-s1")),
            ("a model's exit", () => runner.ExitBy("owner", "steer-x1")),
            ("a person's /clear", () => runner.Submit("clear", "chat", person: true)),
        })
        {
            runner.Submit("trip", "desk", "t" + (++n).ToString(CultureInfo.InvariantCulture), by: "director", kind: "trip"); // something for the stop to take off
            stop();
            runner.SaveNow();
            Assert.Equal(revision, dial.Policy.Revision);
            var saved = Stored(store).Policy;
            Assert.True(saved is { Pins.Count: 1, Keeps.Count: 1 }, $"{name} took the policy off the book");
        }
    }

    // ------------------------------------------------------------------------------------------------ an order's claims

    [Fact]
    public void A_buy_claims_its_keep_at_the_ask_and_keeps_it_through_a_done_end_and_a_taken_failure()
    {
        var (_, vendor, w1, w2) = ErrandFacts();
        var (dial, runner, _, log) = PolicyRig();
        var buy = runner.Submit($"buy {w1} 2 {vendor}", "desk", "b1", by: "director", kind: "buy");
        Assert.Equal(CommandEntryState.Waiting, buy.State);
        var keep = Assert.Single(dial.Policy!.Keeps);
        Assert.Equal((w1, 2, "b1"), (keep.Wcid, keep.Have, keep.By.Single())); // claimed at the ask, by the item's id
        Assert.Contains(log.Entries, e => e.Message.Contains($"autopilot policy: claimed at the ask of b1: keep {w1} (2) by b1", StringComparison.Ordinal));
        ErrandEnd(runner, buy, taken: true, ok: true, "done");
        Assert.Equal(CommandEntryState.Done, buy.State);
        Assert.Single(dial.Policy.Keeps); // a done end keeps it

        var failed = runner.Submit($"buy {w2} 1 {vendor}", "desk", "b2", by: "director", kind: "buy");
        ErrandEnd(runner, failed, taken: true, ok: false, "buy:purse-short");
        Assert.Equal((CommandEntryState.Failed, "buy:purse-short"), (failed.State, failed.Name));
        Assert.Equal([w1, w2], dial.Policy.Keeps.Select(k => k.Wcid)); // taken: it may have bought some, so the keep stays
    }

    [Fact]
    public void An_item_never_taken_gives_its_claims_back_at_a_refusal_at_the_take_and_at_a_cancel_before_it()
    {
        var (_, vendor, w1, w2) = ErrandFacts();
        var (dial, runner, _, log) = PolicyRig();
        var refused = runner.Submit($"buy {w1} 2 {vendor}", "desk", "b1", by: "director", kind: "buy");
        Assert.Single(dial.Policy!.Keeps);
        ErrandEnd(runner, refused, taken: false, ok: false, "not-held");
        Assert.Equal(CommandEntryState.Refused, refused.State);
        Assert.Empty(dial.Policy.Keeps);
        Assert.Contains(log.Entries, e => e.Message.Contains("(b1) ended refused and was never taken: its 1 claim(s) are withdrawn", StringComparison.Ordinal));

        dial.Policy.Keep(w2, 9, "owner-1", dial.Utc); // the owner's own keep of the same weenie
        var cancelled = runner.Submit($"buy {w2} 1 {vendor}", "desk", "b2", by: "director", kind: "buy");
        Assert.Equal(new[] { "owner-1", "b2" }, dial.Policy.Keeps.Single().By);
        Assert.Null(runner.Cancel(cancelled, "the test")); // asked, not taken
        Assert.Equal(CommandEntryState.Cancelled, cancelled.State);
        var kept = Assert.Single(dial.Policy.Keeps); // only its own claim goes: the owner's keep stands
        Assert.Equal((w2, 9, "owner-1"), (kept.Wcid, kept.Have, kept.By.Single()));
    }

    [Fact]
    public void A_claim_past_the_cap_refuses_the_item_and_its_whole_group_policy_full_at_submit()
    {
        var (_, vendor, w1, w2) = ErrandFacts();
        var (dial, runner, _, _) = PolicyRig();
        dial.Policy!.Keep(w1, 1, "owner-1", dial.Utc);
        for (uint i = 2; i <= InstructionLimits.PolicyCap; i++)
        {
            dial.Policy.Keep(20_000 + i, 1, "owner-1", dial.Utc);
        }

        var group = runner.SubmitGroup([new CommandItem($"buy {w1} 1 {vendor}", "g.1", "buy"), new CommandItem($"buy {w2} 1 {vendor}", "g.2", "buy")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("policy-full", 2), (group.Refusal, group.FailedItem)); // the second's new keep passes the cap; the first's stands already
        Assert.Equal([(CommandEntryState.Refused, "group-refused:g.2"), (CommandEntryState.Refused, "policy-full")], States(group));
        Assert.Contains($"its keep of {w2} would pass the cap of {InstructionLimits.PolicyCap} keeps", group.Detail, StringComparison.Ordinal);
        Assert.Empty(runner.Queued);

        var lone = runner.Submit($"buy {w2} 1 {vendor}", "desk", "b1", by: "director", kind: "buy");
        Assert.Equal((CommandEntryState.Refused, "policy-full"), (lone.State, lone.Name));
        var standing = runner.Submit($"buy {w1} 3 {vendor}", "desk", "b2", by: "director", kind: "buy");
        Assert.Equal(CommandEntryState.Waiting, standing.State); // a weenie kept already takes no room
        Assert.Equal(new[] { "owner-1", "b2" }, dial.Policy.Keeps[0].By);
    }

    [Fact]
    public void With_no_book_an_orders_keep_is_a_warning_on_its_report_and_its_item_runs_and_a_persons_errand_item_carries_its_person()
    {
        var (_, vendor, w1, _) = ErrandFacts();
        var (dial, runner, _, log) = PolicyRig(book: false);
        var buy = runner.Submit($"buy {w1} 2 {vendor}", "chat", person: true);
        Assert.Equal(CommandEntryState.Waiting, buy.State); // a keep not made is a risk, not a fact: it runs
        Assert.Empty(dial.Policy!.Keeps);
        var warning = $"warning no-book: its keep of {w1} (2) is not made";
        Assert.Contains(log.Entries, e => e.Severity == LogSeverity.Warning && e.Message.Contains($"({buy.Id}): {warning}", StringComparison.Ordinal));
        Assert.Contains(warning, buy.Detail, StringComparison.Ordinal);
        Assert.True(Assert.Single(buy.Order!.Errand!.Items).Person); // a person's own wear is never refused for a pin (the take reads it)
        ErrandEnd(runner, buy, taken: true, ok: true, "done");
        Assert.Equal(CommandEntryState.Done, buy.State);
        Assert.Contains(warning, buy.Detail, StringComparison.Ordinal); // the end's report names it too

        var model = runner.Submit($"buy {w1} 2 {vendor}", "desk", "b1", by: "director", kind: "buy");
        Assert.False(Assert.Single(model.Order!.Errand!.Items).Person);
        runner.Cancel(model, "the test");

        var hunt = runner.Submit($"hunt {HuntGround} item 3 {KeptWare}", "desk", "h1", by: "director", kind: "hunt");
        Take(dial, runner, hunt);
        Assert.Equal(CommandEntryState.Running, hunt.State);
        Assert.Contains($"warning no-book: its keep of {KeptWare} (3) is not made", hunt.Detail, StringComparison.Ordinal);
        Assert.Empty(dial.Policy.Keeps);
    }

    [Fact]
    public void With_no_book_an_equip_with_pin_is_refused_by_the_unbound_token_and_nothing_is_asked()
    {
        var (dial, runner, _, _) = PolicyRig(book: false);
        dial.HeldItems[PinnedRing] = ("Test Ring", false);
        var wear = runner.Submit($"/equip 0x{PinnedRing:X8} pin", "chat", person: true);
        Assert.Equal((CommandEntryState.Refused, "no-book"), (wear.State, wear.Name)); // as /pin is
        Assert.Contains("nothing was asked", wear.Detail, StringComparison.Ordinal);
        Assert.Null(wear.Order);
        Assert.Empty(dial.Policy!.Pins);
        Assert.Equal((CommandEntryState.Refused, "no-book"), (runner.Submit($"/pin 0x{PinnedRing:X8}", "chat", person: true) is var pin ? (pin.State, pin.Name) : default));
    }

    [Fact]
    public void A_hunt_until_an_item_claims_its_keep_when_its_lease_arms_and_keeps_it_at_its_end()
    {
        var (dial, runner, _, _) = PolicyRig();
        var g = HuntGround;
        var hunt = runner.Submit($"hunt {g} item 3 {KeptWare}", "desk", "h1", by: "director", kind: "hunt");
        Assert.Empty(dial.Policy!.Keeps); // a hunt claims at its arm, not at its ask
        var lease = Take(dial, runner, hunt);
        var keep = Assert.Single(dial.Policy.Keeps);
        Assert.Equal((KeptWare, 3, "h1"), (keep.Wcid, keep.Have, keep.By.Single()));

        lease.End("cancelled:at-lull", "a test's cancel", NullLogSink.Instance);
        runner.Tick();
        Assert.Equal(CommandEntryState.Cancelled, hunt.State);
        Assert.Single(dial.Policy.Keeps); // armed: taken, so it stays

        var kills = runner.Submit($"hunt {g} kills 5", "desk", "h2", by: "director", kind: "hunt");
        Take(dial, runner, kills);
        Assert.Single(dial.Policy.Keeps); // a hunt by kills claims nothing
    }

    [Theory]
    [InlineData("buy", "2434 5 shopkeeper", false, 2434u, 5)]
    [InlineData("get", "2434 2", false, 2434u, 2)]
    [InlineData("equip", "0x80000101 pin", true, 0x80000101u, 1)]
    [InlineData("equip", "0x80000101 PIN", true, 0x80000101u, 1)]
    [InlineData("hunt", "a-ground item 4 2434", false, 2434u, 4)]
    [InlineData("equip", "0x80000101", null, 0u, 0)]
    [InlineData("equip", "2434 pin", null, 0u, 0)] // a weenie names no one copy
    [InlineData("hunt", "a-ground kills 5", null, 0u, 0)]
    [InlineData("give", "a-target 2434", null, 0u, 0)] // consumed, never kept
    [InlineData("use", "a-target 2434", null, 0u, 0)]
    [InlineData("go", "a-place", null, 0u, 0)]
    public void The_claims_of_a_line_are_its_buys_gets_pinned_equip_and_hunt_until_an_item(string command, string words, bool? pin, uint value, int have)
    {
        var claims = CommandRunner.ClaimsOf(command, words.Split(' '));
        if (pin is null)
        {
            Assert.Empty(claims);
            return;
        }

        Assert.Equal(new PolicyClaim(pin.Value, value, have), Assert.Single(claims));
    }

    // ------------------------------------------------------------------------------------------------ the chat lines

    [Fact]
    public void The_chat_lines_are_answered_at_once_and_list_what_stands_and_a_models_line_is_the_owners_alone()
    {
        var store = new MemoryCheckpointStore();
        var dial = new SetDial { Policy = new OrderPolicy() };
        dial.HeldItems[PinnedRing] = ("Test Ring", false);
        var lines = new List<string>();
        var runner = new CommandRunner(CommandRegistry.Default, dial, NullLogSink.Instance, new OrderBookBinding(store, BookName, BookBoot)); // the registry the game uses
        runner.Line += lines.Add;
        runner.Tick();

        var none = runner.Submit("pin", "chat", person: true);
        Assert.Equal((CommandEntryState.Answered, "Lifestone: pins: none."), (none.State, none.Lines.Single()));
        var pin = runner.Submit("/pin 0x80000101", "chat", person: true);
        Assert.Equal((CommandEntryState.Answered, "stored"), (pin.State, pin.Name));
        Assert.Equal("Lifestone: pin 0x80000101 'Test Ring': pinned (not worn yet: in force once worn); in force at her next safe point", Assert.Single(pin.Lines));
        Assert.Contains(pin.Lines[0], lines);
        Assert.Equal(pin.Id, dial.Policy.Pins.Single().By.Single());
        Assert.Equal($"Lifestone: pins (1): 'Test Ring' 0x80000101 not worn, forever (by {pin.Id}).", runner.Submit("pin", "chat", person: true).Lines.Single());

        var keep = runner.Submit("keep 2434 5", "chat", person: true);
        Assert.Equal(("stored", KeptWare, 5), (keep.Name, dial.Policy.Keeps.Single().Wcid, dial.Policy.Keeps.Single().Have));
        Assert.Equal($"Lifestone: keeps (1): 2434 (5), held unread: no run (by {keep.Id}).", runner.Submit("keep", "chat", person: true).Lines.Single());
        var bad = runner.Submit("keep 2434 lots", "chat", person: true);
        Assert.Equal((CommandEntryState.Refused, "bad-args"), (bad.State, bad.Name));
        Assert.Equal("already", runner.Submit("pin 0x80000101", "chat", person: true).Name);
        var notHeld = runner.Submit("pin 0x80000999", "chat", person: true);
        Assert.Equal((CommandEntryState.Refused, "not-held"), (notHeld.State, notHeld.Name)); // the dial's held read
        var twoWords = runner.Submit("unkeep 2434 5", "chat", person: true);
        Assert.Equal((CommandEntryState.Refused, "bad-args"), (twoWords.State, twoWords.Name)); // the spec's counts

        var director = runner.Submit("unpin 0x80000101", "desk", "c1", by: "director", kind: "command");
        Assert.Equal((CommandEntryState.Refused, "owner-only"), (director.State, director.Name));
        var owner = runner.Submit("unpin 0x80000101", "desk", "c2", by: CommandRunner.OwnerBy, kind: "command");
        Assert.Equal((CommandEntryState.Answered, "stored"), (owner.State, owner.Name));
        var dry = runner.Submit("unkeep 2434", "chat", person: true, dryRun: true);
        Assert.Equal((CommandEntryState.Checked, "dry-run"), (dry.State, dry.Name));
        Assert.Single(dial.Policy.Keeps);
        Assert.Equal("stored", runner.Submit("unkeep 2434", "chat", person: true).Name);
        Assert.Empty(dial.Policy.Keeps);

        var group = runner.SubmitGroup([new CommandItem("pin 0x80000101", "g.1", "pin")], "g", CommandRunner.OwnerBy, "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal("not-an-item", group.Refusal); // a policy line is no item of a group
        Assert.Empty(runner.Queued); // never queued
        Assert.DoesNotContain(runner.History, h => h.State == CommandEntryState.Answered);
    }

    [Fact]
    public void A_persons_equip_with_pin_pins_its_piece_at_the_ask_and_a_persons_equip_over_the_pinned_piece_wears_warned_with_the_pin_still_listed()
    {
        const uint NewRing = 0x80000102;
        var (dial, runner, _, _) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", false);
        var wear = runner.Submit($"/equip 0x{PinnedRing:X8} pin", "chat", person: true);
        Assert.Equal(CommandEntryState.Waiting, wear.State); // two words: the guid and its pin
        var item = Assert.Single(wear.Order!.Errand!.Items);
        Assert.Equal((true, "equip", "0x80000101 pin"), (item.Person, item.Do, string.Join(' ', item.Args)));
        var pin = Assert.Single(dial.Policy!.Pins);
        Assert.Equal((PinnedRing, wear.Id), (pin.Guid, pin.By.Single())); // claimed at the ask, by the item's id
        dial.HeldItems[PinnedRing] = ("Test Ring", true); // the compiled wear put it on
        ErrandEnd(runner, wear, taken: true, ok: true, "done");
        Assert.Equal(CommandEntryState.Done, wear.State);
        Assert.Equal($"Lifestone: pins (1): 'Test Ring' 0x80000101 worn, forever (by {wear.Id}).", runner.Submit("pin", "chat", person: true).Lines.Single());

        dial.HeldItems[NewRing] = ("New Ring", false);
        var over = runner.Submit($"/equip 0x{NewRing:X8}", "chat", person: true);
        Assert.Equal(CommandEntryState.Waiting, over.State); // a person's wear is never refused for a pin
        Assert.True(Assert.Single(over.Order!.Errand!.Items).Person); // read by the take's guard and carried to the compiled wear step (ErrandSceneTests, QuestStationCompiledTests)
        var warning = $"{Lifestone.Client.Session.Scenarios.Journey.CompiledWearGuard.SlotPinned}:0x{PinnedRing:X8}: 'Test Ring' is pinned; a person's wear wins: it comes off and stays pinned, not worn";
        var order = Assert.IsType<ScenarioOrder>(over.Order);
        order.TakenAt = "known-state";
        (order.State, order.Outcome, order.Detail) = (ScenarioOrderState.Done, "done", "scripted by the test");
        order.Results = [new ErrandItemResult(over.Id, true, "done", "scripted by the test", [warning])]; // the station's person wear: the pinned ring off, warned
        (dial.HeldItems[PinnedRing], dial.HeldItems[NewRing]) = (("Test Ring", false), ("New Ring", true));
        runner.Tick();

        Assert.Equal(CommandEntryState.Done, over.State);
        Assert.Contains(warning, over.Detail, StringComparison.Ordinal); // the report names it
        Assert.Equal(PinnedRing, Assert.Single(dial.Policy.Pins).Guid); // the pin stays on the piece, now not worn
        Assert.Equal($"Lifestone: pins (1): 'Test Ring' 0x80000101 not worn, forever (by {wear.Id}).", runner.Submit("pin", "chat", person: true).Lines.Single());
        var three = runner.Submit($"/equip 0x{NewRing:X8} pin now", "chat", person: true);
        Assert.Equal((CommandEntryState.Refused, "bad-until"), (three.State, three.Name)); // after pin, only a lifetime
    }

    // ------------------------------------------------------------------------------------------------ the claims across a restart, a person's word and the roles

    [Theory]
    [InlineData(true)] // its end asked before the restart
    [InlineData(false)] // a person's /cancel while it waits held:resume after it
    public void A_hunt_armed_in_an_earlier_process_keeps_its_until_item_keep_when_it_ends_after_the_restart(bool endAsked)
    {
        var store = new MemoryCheckpointStore();
        var (_, dial) = LeaseRig();
        dial.Policy = new OrderPolicy();
        var runner = LeaseRunner(dial, NullLogSink.Instance, store);
        runner.Tick();
        var hunt = runner.Submit($"hunt {HuntGround} item 5 {KeptWare}", "desk", "h1", by: "director", kind: "hunt");
        var lease = Take(dial, runner, hunt);
        Assert.Single(dial.Policy.Keeps);
        if (endAsked)
        {
            Assert.Equal(CommandRunner.AtLull, runner.CancelItem("h1", "director", owner: false));
            Assert.Equal("cancelled:at-lull", lease.EndAsked);
        }

        runner.SaveNow();

        var (_, again) = LeaseRig(); // a second process over the same book
        again.Policy = new OrderPolicy();
        again.Mode = AutopilotMode.Off; // held:resume until the run starts
        var after = LeaseRunner(again, NullLogSink.Instance, store);
        after.Tick(); // her guid binds the book
        if (!endAsked)
        {
            Assert.Equal("held:resume", Assert.Single(after.Queued).Name);
            Assert.Equal(CommandEntryState.Answered, after.Submit("cancel h1", "chat", person: true).State);
        }

        Assert.Equal(CommandEntryState.Cancelled, after.History.Single(h => h.Id == "h1").State);
        Assert.Equal(KeptWare, Assert.Single(again.Policy.Keeps).Wcid); // armed in the earlier process: she may have picked some up, so the keep stands
    }

    [Fact]
    public void A_persons_pin_of_a_piece_an_order_pinned_stands_when_the_order_is_cancelled_before_its_take()
    {
        var (dial, runner, store, _) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", false);
        var wear = runner.Submit($"/equip 0x{PinnedRing:X8} pin", "desk", "o1", by: CommandRunner.OwnerBy, kind: "command");
        Assert.Equal(CommandEntryState.Waiting, wear.State); // asked: its pin claimed by o1
        var writes = store.Writes;
        var pin = runner.Submit($"/pin 0x{PinnedRing:X8}", "chat", person: true);
        Assert.Equal((CommandEntryState.Answered, "already"), (pin.State, pin.Name)); // it stood already: the person's claim joins it
        Assert.True(store.Writes > writes, "the person's claim on a standing pin was not saved");

        Assert.Null(runner.Cancel(wear, "the test")); // never taken: its own claim goes
        Assert.Equal(CommandEntryState.Cancelled, wear.State);
        Assert.Equal([PinnedRing], dial.Policy!.Pins.Select(p => p.Guid)); // the person's pin stands
        runner.SaveNow();
        Assert.Equal([PinnedRing], Stored(store).Policy!.Pins.Select(p => p.Guid));
    }

    [Fact]
    public void An_equip_with_pin_by_a_director_is_refused_owner_only_at_submit_and_the_owners_pins()
    {
        var (_, vendor, w1, _) = ErrandFacts();
        var (dial, runner, _, _) = PolicyRig();
        dial.HeldItems[PinnedRing] = ("Test Ring", false);
        var command = runner.Submit($"/equip 0x{PinnedRing:X8} pin", "desk", "c1", by: "director", kind: "command");
        Assert.Equal((CommandEntryState.Refused, "owner-only"), (command.State, command.Name));
        Assert.Equal($"pin is the {CommandRunner.OwnerBy} role's alone, or a person's; director may not set it; nothing was stored", command.Detail); // PolicyLine's words
        Assert.Null(command.Order); // nothing asked
        var group = runner.SubmitGroup([new CommandItem($"equip 0x{PinnedRing:X8} pin", "g.1", "equip")], "g", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("owner-only", 1), (group.Refusal, group.FailedItem));
        Assert.Empty(dial.Policy!.Pins);
        Assert.Empty(runner.Queued);

        var plain = runner.Submit($"/equip 0x{PinnedRing:X8}", "desk", "c2", by: "director", kind: "command"); // no pin: open to a director
        Assert.Equal(CommandEntryState.Waiting, plain.State);
        runner.Cancel(plain, "the test");
        var buy = runner.Submit($"buy {w1} 1 {vendor}", "desk", "b1", by: "director", kind: "buy"); // a keep claim: open to any writer
        Assert.Equal(CommandEntryState.Waiting, buy.State);
        Assert.Single(dial.Policy.Keeps);
        runner.Cancel(buy, "the test");

        var owner = runner.Submit($"/equip 0x{PinnedRing:X8} pin", "desk", "c3", by: CommandRunner.OwnerBy, kind: "command");
        Assert.Equal(CommandEntryState.Waiting, owner.State);
        Assert.Equal([PinnedRing], dial.Policy.Pins.Select(p => p.Guid));
    }

    [Theory]
    [InlineData(false)] // the take cut by a death
    [InlineData(true)] // the process ended with the buy asked
    public void A_persons_unkeep_while_a_buy_waits_for_its_retake_is_not_undone_by_the_retake(bool restart)
    {
        var (_, vendor, w1, _) = ErrandFacts();
        var store = new MemoryCheckpointStore();
        var (_, dial) = LeaseRig();
        dial.Policy = new OrderPolicy();
        var runner = LeaseRunner(dial, NullLogSink.Instance, store);
        runner.Tick();
        var buy = runner.Submit($"buy {w1} 5 {vendor}", "desk", "b1", by: "director", kind: "buy");
        Assert.Equal(CommandEntryState.Waiting, buy.State);
        Assert.Single(dial.Policy.Keeps); // claimed at its first ask

        var (live, on) = (runner, dial);
        if (restart)
        {
            runner.SaveNow();
            var (_, again) = LeaseRig();
            again.Policy = new OrderPolicy();
            again.Mode = AutopilotMode.Off; // held:resume until the run starts
            (live, on) = (LeaseRunner(again, NullLogSink.Instance, store), again);
            live.Tick(); // her guid binds the book
            Assert.Single(on.Policy!.Keeps);
        }
        else
        {
            var order = Assert.IsType<ScenarioOrder>(buy.Order);
            order.TakenAt = "known-state";
            (order.State, order.Outcome, order.Detail, order.Cut) = (ScenarioOrderState.Failed, "failed:death", "scripted by the test: a death", true);
            on.Mode = AutopilotMode.Off; // held:resume until the run starts again
            live.Tick();
            Assert.Equal(CommandEntryState.Queued, buy.State); // cut: back at the queue's head for its retake
        }

        var unkeep = live.Submit($"/unkeep {w1}", "chat", person: true);
        Assert.Equal((CommandEntryState.Answered, "stored"), (unkeep.State, unkeep.Name));
        Assert.Empty(on.Policy!.Keeps);

        on.Mode = AutopilotMode.Running;
        live.Tick();
        var retaken = Assert.IsType<CommandEntry>(live.Active ?? live.Queued.FirstOrDefault());
        Assert.Equal(("b1", CommandEntryState.Waiting, 2), (retaken.Id, retaken.State, retaken.Attempts)); // asked again
        Assert.True(on.Policy.Keeps.Count == 0, "the retake made the keep the person ended again");
    }
}

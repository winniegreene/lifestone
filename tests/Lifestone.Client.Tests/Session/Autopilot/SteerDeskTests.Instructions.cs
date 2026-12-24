using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S3 (docs/instructions.md sections 3, 4 and 8): the desk's three new kinds over the desk rig (an in-memory disk, the real desk, the real runner, the scripted ACE), every envelope written by the MCP's own builder
/// (<see cref="SteerEnvelope.Text"/>). The proof: in a watched run a model queues a trip, a rebuff and a quest as one instruction, and each item reports to its end by name while the envelope stays accepted, then ends done.
/// Then the variants: the switch, a dry run, a refused group, a repeat, a queue edit and its version, a person's stop, the kill switch, a task that is not the job, a model's stop, an item's own life, and the desk's routing.
/// </summary>
public sealed partial class SteerDeskTests
{
    private const string TuskKey = "tusk-female";
    private const uint TurnInCell = 0xF682011C; // Brighteyes's room: neither the den nor home (AutopilotTaskTests)
    private static readonly Vector3 TurnInAt = new(175.994f, 30.9674f, 63.605f);

    /// <summary>The proof's rig: the orders switch on (watched by default, as the live climber runs), the trophy quest the test's own copy of the tusk file, its turn-in station scripted.</summary>
    private DeskRig InstructRig(bool observeOnly = true, bool orders = true) => new(
        output,
        observeOnly: observeOnly,
        orders: orders,
        trophies: [TrophyQuestTests.TuskFemale()],
        setUp: w => w.Factory.Script = spec => spec.Kind == StationKinds.Quest ? TurnIn(spec, w) : null);

    /// <summary>The scripted turn-in (AutopilotTaskTests): the mage left at the turn-in place, the station's fields saying the quest is done.</summary>
    private static ScriptedRun TurnIn(StationSpec spec, ApWorld w) => new(
        spec.Name,
        _ =>
        {
            w.Trip.Vendor.StandAt(TurnInCell, TurnInAt);
            return ScenarioStatus.Succeeded;
        },
        () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from={spec.Arguments[JourneyPlans.FromArgument]} steps=3/3 done=yes xp=+100000 reward_line=100000 timer=saved ok=yes fail=none");

    private static JsonObject Body(params JsonObject[] items) => new() { ["iv"] = InstructBody.Version, ["items"] = new JsonArray(items) };

    private static JsonObject Item(string kind, string? key = null)
    {
        var item = new JsonObject { ["do"] = kind };
        if (key is not null)
        {
            item["key"] = key;
        }

        return item;
    }

    private static JsonObject Edit(string op, long expect, params string[] ids)
    {
        var edit = new JsonObject { ["op"] = op, ["expect_version"] = expect };
        if (ids.Length > 0)
        {
            var list = new JsonArray();
            foreach (var id in ids)
            {
                list.Add(id);
            }

            edit["ids"] = list;
        }

        return edit;
    }

    /// <summary>Drops an order file the MCP's own builder wrote, issued now, for the rig's character.</summary>
    private static void Send(DeskRig rig, string id, string kind, JsonNode? args, int sequence, string by = "director", bool dryRun = false, int expires = 60)
    {
        var now = rig.View.Clock.Time.GetUtcNow();
        rig.Disk.Drop($"{sequence}-{id}.json", SteerEnvelope.Text(id, kind, args, by, "the desk's instruction tests", now, expires, DeskRig.Self, boot: null, dryRun), now);
    }

    /// <summary>Frames of the world, the dial, the runner and the desk, as the play host runs them, until <paramref name="until"/>.</summary>
    private static bool Frames(DeskRig rig, Func<bool> until, int frames = 40000)
    {
        for (var i = 0; i < frames && !until(); i++)
        {
            rig.DialFrame();
            rig.Orders.Tick();
            rig.Turn();
        }

        return until();
    }

    /// <summary>The <c>item</c> events' texts, in the stream's order.</summary>
    private static List<string> ItemEvents(DeskRig rig) =>
    [
        .. rig.Events.Select(e => JsonDocument.Parse(e).RootElement).Where(e => e.GetProperty("kind").GetString() == OrderDesk.ItemEvent).Select(e => e.GetProperty("text").GetString()!),
    ];

    private static List<string> ItemEvents(DeskRig rig, string id) => [.. ItemEvents(rig).Where(t => t.StartsWith(id + " ", StringComparison.Ordinal))];

    private static long EditVersion(DeskRig rig, string id) => rig.Report(id).GetProperty("evidence").GetProperty("edit_version").GetInt64();

    /// <summary>A queue edit's per-id results, from its report's evidence.</summary>
    private static List<(string?, string?)> Results(DeskRig rig, string id) =>
        [.. rig.Report(id).GetProperty("evidence").GetProperty("results").EnumerateArray().Select(r => (r.GetProperty("id").GetString(), r.GetProperty("result").GetString()))];

    // ------------------------------------------------------------------------------------------------ the proof

    [Fact]
    public void The_proof_a_model_queues_a_trip_a_rebuff_and_a_quest_in_a_watched_run_and_each_item_reports_to_its_end_by_name()
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff"), Item("quest", TuskKey)), 1);
        rig.Turn();

        // the first reports: the envelope accepted, the trip waiting for its safe point, the rest queued behind it in order
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        Assert.Equal(("running", "waiting"), rig.Result("m1.1"));
        Assert.Equal(("running", "queued"), rig.Result("m1.2"));
        Assert.Equal(("running", "queued"), rig.Result("m1.3"));
        var accepted = rig.Report("m1").GetProperty("evidence");
        Assert.Equal(["m1.1", "m1.2", "m1.3"], accepted.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()));
        Assert.Equal(["trip", "rebuff", "quest"], accepted.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("do").GetString()));
        Assert.Equal(["running", "running", "running"], accepted.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("state").GetString()));
        Assert.Equal(rig.Orders.MembershipVersion, accepted.GetProperty("edit_version").GetInt64());
        Assert.Equal(rig.Orders.QueueVersion, accepted.GetProperty("queue_version").GetInt64());
        Assert.Equal(("m1", 3, "director"), (rig.Report("m1.3").GetProperty("evidence").GetProperty("group").GetString(), rig.Report("m1.3").GetProperty("evidence").GetProperty("item").GetInt32(), rig.Report("m1.3").GetProperty("evidence").GetProperty("by").GetString()));

        var status = rig.Status;
        Assert.True(status.GetProperty("observe_only").GetBoolean());
        Assert.True(status.GetProperty("orders").GetBoolean());
        var waiting = status.GetProperty("desk").GetProperty("waiting").EnumerateArray().Select(r => (r.GetProperty("id").GetString(), r.GetProperty("kind").GetString(), r.GetProperty("line").GetString(), r.GetProperty("name").GetString())).ToList();
        Assert.Equal([("m1.1", "trip", "trip", "waiting"), ("m1.2", "rebuff", "rebuff self", "queued"), ("m1.3", "quest", "quest " + TuskKey, "queued")], waiting);
        Assert.Equal(2, status.GetProperty("queue").GetProperty("queued_n").GetInt32());
        Assert.Equal(rig.Orders.MembershipVersion, status.GetProperty("queue").GetProperty("edit_version").GetInt64());

        // frames until the envelope ends: every item by its own proof, in order
        Assert.True(Frames(rig, () => rig.Result("m1").State != "running"), "the envelope never ended: " + string.Join(" | ", ItemEvents(rig)));
        Assert.Equal(("done", "trip-done"), rig.Result("m1.1"));
        Assert.Equal("lull", rig.Report("m1.1").GetProperty("evidence").GetProperty("taken_at").GetString());
        Assert.Equal(("done", "rebuff-done"), rig.Result("m1.2"));
        Assert.Equal(("done", "task-done:quest:" + TuskKey), rig.Result("m1.3"));
        Assert.Equal(("done", "done"), rig.Result("m1"));
        Assert.Equal(["done", "done", "done"], rig.Report("m1").GetProperty("evidence").GetProperty("items").EnumerateArray().Select(i => i.GetProperty("state").GetString()));
        Assert.Contains(rig.Events, e => e.Contains("m1 instruct: done:done", StringComparison.Ordinal));

        // an item event for each move: the trip's three exactly; each item from its first state to its end, no move said twice, and the items end in their order
        Assert.Equal(["m1.1 trip: running:waiting", "m1.1 trip: running:taken", "m1.1 trip: done:trip-done"], ItemEvents(rig, "m1.1"));
        foreach (var (id, kind, end) in new[] { ("m1.2", "rebuff", "done:rebuff-done"), ("m1.3", "quest", "done:task-done:quest:" + TuskKey) })
        {
            var moves = ItemEvents(rig, id);
            Assert.Equal($"{id} {kind}: running:queued", moves[0]);
            Assert.Contains($"{id} {kind}: running:waiting", moves);
            Assert.Equal($"{id} {kind}: {end}", moves[^1]);
            Assert.Single(moves, m => m.EndsWith(end, StringComparison.Ordinal));
            Assert.All(moves.Zip(moves.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
        }

        var all = ItemEvents(rig);
        Assert.True(all.IndexOf("m1.1 trip: done:trip-done") < all.IndexOf("m1.2 rebuff: running:waiting"), "the rebuff waited before the trip ended");
        Assert.True(all.IndexOf("m1.2 rebuff: done:rebuff-done") < all.IndexOf("m1.3 quest: running:waiting"), "the quest waited before the rebuff ended");

        // the queue sheet's history lists the three in order, the queue is empty, and the mirror is written
        rig.Advance(OrderDesk.StatusSeconds);
        Send(rig, "q", SteerKinds.Sheet, new JsonObject { ["section"] = SteerPicture.QueueSection }, 2);
        rig.Turn();
        Assert.Equal(("done", "sheet:queue"), rig.Result("q"));
        foreach (var path in new[] { "sheets/queue.json", OrderDesk.QueueFile })
        {
            var sheet = JsonDocument.Parse(rig.Disk.Files[path]).RootElement;
            var history = sheet.GetProperty("history").EnumerateArray().Where(h => h.GetProperty("group").GetString() == "m1").Select(h => (h.GetProperty("id").GetString(), h.GetProperty("kind").GetString(), h.GetProperty("by").GetString(), h.GetProperty("state").GetString(), h.GetProperty("name").GetString())).ToList();
            Assert.Equal([("m1.1", "trip", "director", "done", "trip-done"), ("m1.2", "rebuff", "director", "done", "rebuff-done"), ("m1.3", "quest", "director", "done", "task-done:quest:" + TuskKey)], history);
            Assert.Equal(0, sheet.GetProperty("queued").GetArrayLength());
        }

        var after = rig.Status;
        Assert.Equal(0, after.GetProperty("queue").GetProperty("queued_n").GetInt32());
        Assert.Equal(JsonValueKind.Null, after.GetProperty("queue").GetProperty("active").ValueKind);
        Assert.Equal(0, after.GetProperty("desk").GetProperty("waiting").GetArrayLength());
        Assert.Equal(AutopilotMode.Running, rig.Logic.Mode); // the watched run goes on
        Assert.Null(rig.Logic.UnattendedEnd);
    }

    // ------------------------------------------------------------------------------------------------ the variants

    [Fact]
    public void Without_the_orders_switch_a_watched_run_refuses_the_instruction_observe_only_and_queues_nothing()
    {
        var rig = InstructRig(orders: false);
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff"), Item("quest", TuskKey)), 1);
        rig.Turn();
        Assert.Equal(("refused", "observe-only"), rig.Result("m1"));
        Assert.False(rig.Disk.Files.ContainsKey("outbox/m1.1.json"));
        Assert.Empty(rig.Orders.Queued);
        Assert.Null(rig.Orders.Active);
        Assert.False(rig.Status.GetProperty("orders").GetBoolean());
    }

    [Fact]
    public void A_dry_run_answers_checked_for_the_envelope_and_each_item_and_queues_nothing()
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff"), Item("quest", TuskKey)), 1, dryRun: true);
        rig.Turn();
        Assert.Equal(("checked", "dry-run"), rig.Result("m1"));
        foreach (var id in new[] { "m1.1", "m1.2", "m1.3" })
        {
            Assert.Equal(("checked", "dry-run"), rig.Result(id));
        }

        Assert.Empty(rig.Orders.Queued);
        Assert.Null(rig.Orders.Active);
        Assert.DoesNotContain(rig.Orders.History, h => h.Group == "m1"); // a dry run is not kept
    }

    [Fact]
    public void An_unknown_quest_refuses_the_whole_envelope_by_the_failing_item_and_queues_nothing()
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        var version = rig.Orders.MembershipVersion;
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("quest", "no-such-quest")), 1);
        rig.Turn();
        Assert.Equal(("refused", "unknown-quest"), rig.Result("m1"));
        Assert.Equal(2, rig.Report("m1").GetProperty("evidence").GetProperty("failed_item").GetInt32());
        Assert.False(rig.Disk.Files.ContainsKey("outbox/m1.1.json"));
        Assert.Empty(rig.Orders.Queued);
        Assert.Null(rig.Orders.Active);
        Assert.Equal(version, rig.Orders.MembershipVersion);
    }

    [Fact]
    public void A_second_trip_while_the_first_is_live_is_refused_same_intent_naming_the_first_item()
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        Send(rig, "m2", SteerKinds.Instruct, Body(Item("trip")), 2);
        rig.Turn();
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        Assert.Equal(("refused", "same-intent:m1.1"), rig.Result("m2"));
        Assert.Equal(1, rig.Report("m2").GetProperty("evidence").GetProperty("failed_item").GetInt32());
        Assert.False(rig.Disk.Files.ContainsKey("outbox/m2.1.json"));
    }

    [Fact]
    public void A_queue_edit_at_the_current_edit_version_is_done_and_at_an_old_one_is_refused_stale_queue_naming_the_version_now()
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff"), Item("quest", TuskKey)), 1);
        rig.Turn();
        var seen = EditVersion(rig, "m1");
        Assert.Equal(rig.Orders.MembershipVersion, seen);

        Send(rig, "e1", SteerKinds.QueueEdit, Edit("cancel", seen, "m1.3"), 2);
        rig.Turn();
        Assert.Equal(("done", "cancelled"), rig.Result("e1"));
        Assert.Equal("cancelled", rig.Report("e1").GetProperty("evidence").GetProperty("results")[0].GetProperty("result").GetString());
        Assert.Equal(("cancelled", "cancelled"), rig.Result("m1.3"));
        Assert.Equal(("running", "queued"), rig.Result("m1.2")); // the last item went: nothing after it to stop
        Assert.True(rig.Orders.MembershipVersion > seen);

        Send(rig, "e2", SteerKinds.QueueEdit, Edit("cancel", seen, "m1.2"), 3);
        rig.Turn();
        Assert.Equal(("refused", "stale-queue:" + rig.Orders.MembershipVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)), rig.Result("e2"));
        Assert.Equal(("running", "queued"), rig.Result("m1.2"));

        Send(rig, "e3", SteerKinds.QueueEdit, Edit("cancel", EditVersion(rig, "e2"), "m1.2", "no-such-item"), 4);
        rig.Turn();
        Assert.Equal(("done", "partly-cancelled"), rig.Result("e3")); // it acted, so it is no refusal: each id's result names each refusal
        Assert.Equal([("m1.2", "cancelled"), ("no-such-item", "unknown-order")], Results(rig, "e3"));
        Assert.Equal(("cancelled", "cancelled"), rig.Result("m1.2"));

        Send(rig, "e3b", SteerKinds.QueueEdit, Edit("cancel", EditVersion(rig, "e3"), "m1.3", "no-such-item"), 5);
        rig.Turn();
        Assert.Equal(("refused", "too-late"), rig.Result("e3b")); // nothing was done: refused by the first refusal's name
        Assert.Equal([("m1.3", "too-late"), ("no-such-item", "unknown-order")], Results(rig, "e3b"));

        Send(rig, "e4", SteerKinds.QueueEdit, Edit("stop", EditVersion(rig, "e3b")), 6);
        rig.Turn();
        Assert.Equal(("done", "stopping"), rig.Result("e4"));
        Assert.Equal(("cancelled", "stopped-by-director"), rig.Result("m1.1"));
        Assert.Equal(AutopilotMode.Stopping, rig.Logic.Mode);
        Assert.Equal(("failed", "m1.1:cancelled:stopped-by-director"), rig.Result("m1"));
    }

    [Theory]
    [InlineData("m1.2", "m1.3")]
    [InlineData("m1.3", "m1.2")]
    public void A_queue_edit_cancel_counts_an_item_its_own_groups_stop_took_off_as_cancelled_whatever_the_ids_order(string first, string second)
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff"), Item("quest", TuskKey)), 1); // on_fail stop-group, the default
        rig.Turn();
        Assert.Equal(("running", "waiting"), rig.Result("m1.1"));

        Send(rig, "e1", SteerKinds.QueueEdit, Edit("cancel", EditVersion(rig, "m1"), first, second), 2);
        rig.Turn();
        Assert.Equal(("done", "cancelled"), rig.Result("e1")); // every id ended as asked: never refused too-late for the item the first cancel's group stop took off
        Assert.Equal([(first, "cancelled"), (second, "cancelled")], Results(rig, "e1"));
        Assert.Equal(("cancelled", "cancelled"), rig.Result("m1.2"));
        Assert.Equal(("cancelled", first == "m1.2" ? "group-failed:m1.2" : "cancelled"), rig.Result("m1.3"));
        if (first == "m1.2")
        {
            Assert.Contains("m1.3 cancelled (group-failed:m1.2)", rig.Report("e1").GetProperty("detail").GetString(), StringComparison.Ordinal);
        }

        Assert.Empty(rig.Orders.Queued);
        Assert.Equal(("running", "waiting"), rig.Result("m1.1")); // the item before them stays
    }

    /// <summary>
    /// A running hunt's cancel ends it at the next lull (<see cref="CommandRunner.AtLull"/>): the queue edit counts it as taken, whether alone (done <c>at-lull</c>) or beside a refusal (done <c>partly-cancelled</c>, its result
    /// <c>at-lull</c>). The runner stands over a dial whose lease the test arms as the take arms it; the ground is the catalog's first the fight can hunt, and the counts are placeholders.
    /// </summary>
    [Fact]
    public void A_queue_edit_cancel_of_a_running_hunt_is_taken_at_the_next_lull_alone_and_inside_a_partly_cancelled_answer()
    {
        var world = new ApWorld(Den, output);
        var options = new AutopilotOptions();
        var dial = new LeaseDial(world.Autopilot(options), options.Leases);
        var log = world.Context().Log;
        var runner = new CommandRunner(CommandRegistry.Default, dial, log);
        var rig = new DeskRig(output, observeOnly: true, orders: true, runner: runner);
        var ground = Lifestone.Client.Session.Grounds.GroundCatalog.All.First(g => AutopilotScenario.GroundRefusal(g.Key) is null).Key;

        HuntLease Taken(string group, int n)
        {
            var submitted = runner.SubmitGroup([new CommandItem($"hunt {ground} kills {n}", group + ".1", "hunt"), new CommandItem("trip", group + ".2", "trip")], group, "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
            Assert.Null(submitted.Refusal);
            var order = Assert.IsType<ScenarioOrder>(submitted.Entries[0].Order);
            var lease = new HuntLease(order.Id, ground, order.Hunt!.Until, dial.Utc);
            dial.Leases!.Arm(lease);
            (order.State, order.Outcome) = (ScenarioOrderState.Done, "lease-armed:" + ground); // the take's end, as the take writes it
            runner.Tick();
            Assert.Equal((CommandEntryState.Running, "lease-armed:" + ground), (submitted.Entries[0].State, submitted.Entries[0].Name));
            return lease;
        }

        var first = Taken("m1", 5);
        Send(rig, "e1", SteerKinds.QueueEdit, Edit("cancel", runner.MembershipVersion, "m1.1", "no-such-item"), 1);
        rig.Turn();
        Assert.Equal(("done", "partly-cancelled"), rig.Result("e1")); // the hunt's cancel is taken, so the answer is no refusal
        Assert.Equal([("m1.1", CommandRunner.AtLull), ("no-such-item", "unknown-order")], Results(rig, "e1"));
        Assert.Contains("m1.1 ends at the next lull (at-lull)", rig.Report("e1").GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal("cancelled:at-lull", first.EndAsked);

        first.End("cancelled:at-lull", "it ended at a lull", log);
        runner.Tick();
        Assert.Equal(CommandRunner.AtLull, runner.History.Single(h => h.Id == "m1.1").Name);

        var second = Taken("m2", 6);
        Send(rig, "e2", SteerKinds.QueueEdit, Edit("cancel", runner.MembershipVersion, "m2.1"), 2);
        rig.Turn();
        Assert.Equal(("done", CommandRunner.AtLull), rig.Result("e2")); // alone: done at-lull, never refused:at-lull
        Assert.Equal([("m2.1", CommandRunner.AtLull)], Results(rig, "e2"));
        Assert.Equal("cancelled:at-lull", second.EndAsked);
    }

    [Fact]
    public void A_directors_command_stop_through_the_desk_names_the_models_items_stopped_by_the_director()
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        rig.Turn();
        Assert.Equal(("running", "waiting"), rig.Result("m1.1"));

        Send(rig, "s", SteerKinds.Command, new JsonObject { ["line"] = "stop" }, 2); // the desk's own path: the envelope's by, not the desk's source
        rig.Turn();
        Assert.Equal(("done", "stopping"), rig.Result("s"));
        Assert.Equal(("cancelled", "stopped-by-director"), rig.Result("m1.1"));
        Assert.Equal(("cancelled", "stopped-by-director"), rig.Result("m1.2"));
        Assert.Equal(("failed", "m1.1:cancelled:stopped-by-director"), rig.Result("m1"));
        Assert.Contains(rig.Orders.History, h => h is { Id: "s", By: "director", State: CommandEntryState.Done });
        Assert.Equal(AutopilotMode.Stopping, rig.Logic.Mode);
    }

    [Fact]
    public void A_writers_own_trip_quest_and_command_orders_are_its_own_to_cancel_and_no_other_writers()
    {
        var rig = InstructRig(); // the dial is off: every order holds not-running
        Send(rig, "t", SteerKinds.Trip, null, 1);
        Send(rig, "q", SteerKinds.RunQuest, new JsonObject { ["key"] = TuskKey }, 2);
        Send(rig, "c", SteerKinds.Command, new JsonObject { ["line"] = "rebuff" }, 3);
        rig.Turn();
        string[] ids = ["t", "q", "c"];
        foreach (var id in ids)
        {
            Assert.Equal(("running", "held:not-running"), rig.Result(id));
        }

        Assert.Equal(["director", "director", "director"], rig.Orders.Queued.Select(e => e.By));

        foreach (var (edit, by, sequence) in new[] { ("e1", "helper", 4), ("e2", "desk", 5) }) // another writer, and one whose by is the desk's own source
        {
            Send(rig, edit, SteerKinds.QueueEdit, Edit("cancel", rig.Orders.MembershipVersion, ids), sequence, by: by);
            rig.Turn();
            Assert.Equal(("refused", "not-yours"), rig.Result(edit));
        }

        Send(rig, "e3", SteerKinds.QueueEdit, Edit("cancel", rig.Orders.MembershipVersion, ids), 6);
        rig.Turn();
        Assert.Equal(("done", "cancelled"), rig.Result("e3"));
        foreach (var id in ids)
        {
            Assert.Equal(("cancelled", "cancelled"), rig.Result(id));
        }

        Assert.Empty(rig.Orders.Queued);
    }

    [Fact]
    public void An_order_with_an_instruction_items_id_is_refused_bad_id_and_the_items_report_stands_and_the_other_way_too()
    {
        var rig = InstructRig(); // the dial is off: the item holds, not final
        Send(rig, "a", SteerKinds.Instruct, Body(Item("rebuff")), 1);
        Send(rig, "a.1", SteerKinds.Ping, null, 2); // read in the same poll as the instruction, before the item's report is on the disk
        rig.Turn();
        Assert.Equal(("running", "held:not-running"), rig.Result("a.1")); // the item's report, not a pong
        Assert.Equal("rebuff", rig.Report("a.1").GetProperty("kind").GetString());
        Assert.Contains(rig.Events, e => e.Contains("a.1 ping: refused:bad-id", StringComparison.Ordinal));
        Assert.Empty(rig.Disk.Inbox); // both files taken
        Assert.Equal(("running", "accepted"), rig.Result("a"));

        // the other way: an instruction whose item id an answered order holds
        Send(rig, "b.1", SteerKinds.Ping, null, 3);
        rig.Turn();
        Assert.Equal(("done", "pong"), rig.Result("b.1"));
        Send(rig, "b", SteerKinds.Instruct, Body(Item("trip")), 4);
        rig.Turn();
        Assert.Equal(("refused", "bad-id"), rig.Result("b"));
        Assert.Equal(("done", "pong"), rig.Result("b.1"));
    }

    [Fact]
    public void A_persons_stop_mid_queue_ends_every_item_cancelled_person_stopped()
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff"), Item("quest", TuskKey)), 1);
        rig.Turn();
        Assert.Equal(("running", "waiting"), rig.Result("m1.1"));

        rig.Orders.Submit("/stop", "chat", person: true); // their /stop: the runner's StopByPerson
        rig.Turn();
        foreach (var id in new[] { "m1.1", "m1.2", "m1.3" })
        {
            Assert.Equal(("cancelled", "person-stopped"), rig.Result(id));
        }

        Assert.Equal(("failed", "m1.1:cancelled:person-stopped"), rig.Result("m1"));
        Assert.Equal(AutopilotMode.Interrupted, rig.Logic.Mode);
        Assert.True(rig.Logic.PersonHold);
    }

    [Fact]
    public void The_kill_switch_ends_every_item_cancelled_kill_switch_once()
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff"), Item("quest", TuskKey)), 1);
        rig.Turn();

        rig.View.Actions.KillSwitch = true;
        for (var i = 0; i < 3; i++)
        {
            rig.Orders.Tick();
            rig.Turn();
        }

        foreach (var (id, kind) in new[] { ("m1.1", "trip"), ("m1.2", "rebuff"), ("m1.3", "quest") })
        {
            Assert.Equal(("cancelled", "kill-switch"), rig.Result(id));
            Assert.Single(ItemEvents(rig, id), e => e == $"{id} {kind}: cancelled:kill-switch");
        }

        Assert.Equal(("failed", "m1.1:cancelled:kill-switch"), rig.Result("m1"));
        Assert.Empty(rig.Orders.Queued);
        rig.View.Actions.KillSwitch = false;
    }

    [Fact]
    public void Under_an_errand_task_the_items_hold_not_job()
    {
        var rig = InstructRig();
        Assert.Null(rig.Logic.UseTask(AutopilotTask.Errand));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        rig.Turn();
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        Assert.Equal(("running", "held:not-job"), rig.Result("m1.1"));
        Assert.Equal(("running", "queued"), rig.Result("m1.2")); // an item never overtakes an earlier item of its group
        var held = rig.Status.GetProperty("queue").GetProperty("held");
        Assert.Equal(1, held.GetProperty("not-job").GetInt32());
        Assert.Equal(AutopilotMode.Off, rig.Logic.Mode);
    }

    [Fact]
    public void Stop_home_keeps_its_request_name_and_cancels_the_models_items()
    {
        var rig = InstructRig(observeOnly: false); // a control: refused under observe-only
        rig.Logic.Toggle(rig.View, OrderDesk.StartedBy);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        rig.Turn();
        Assert.Equal(("running", "waiting"), rig.Result("m1.1"));

        Send(rig, "h", SteerKinds.StopHome, null, 2);
        rig.Turn();
        Assert.Equal(("running", "asked"), rig.Result("h"));
        Assert.Equal(("cancelled", "stopped-by-director"), rig.Result("m1.1"));
        Assert.Equal(("cancelled", "stopped-by-director"), rig.Result("m1.2"));
        Assert.Equal(("failed", "m1.1:cancelled:stopped-by-director"), rig.Result("m1"));
        Assert.Equal(AutopilotMode.Stopping, rig.Logic.Mode);

        Assert.True(rig.RunUntil(() => rig.Logic.Mode == AutopilotMode.Done));
        rig.Turn();
        Assert.Equal(("done", "request:steer-h"), rig.Result("h"));
        Assert.Null(rig.Logic.UnattendedEnd);
    }

    [Fact]
    public void A_models_stop_while_a_persons_order_runs_takes_off_the_models_items_answers_at_once_and_never_stops_the_run()
    {
        var rig = InstructRig(observeOnly: false);
        rig.Logic.Toggle(rig.View, OrderDesk.StartedBy);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        var persons = rig.Orders.Submit("trip", "chat", person: true); // a person's order, active
        Assert.Same(persons, rig.Orders.Active);
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("rebuff")), 1);
        rig.Turn();
        Assert.Equal(("running", "queued"), rig.Result("m1.1"));

        Send(rig, "h", SteerKinds.StopHome, null, 2);
        rig.Turn();
        Assert.Equal(("done", CommandRunner.PersonOrderRuns), rig.Result("h")); // answered at once: the run is not asked to stop, so no end is waited for
        Assert.Equal(("cancelled", "stopped-by-director"), rig.Result("m1.1"));
        Assert.Equal(AutopilotMode.Running, rig.Logic.Mode);
        Assert.Same(persons, rig.Orders.Active); // a person's work goes on

        Send(rig, "e", SteerKinds.QueueEdit, new JsonObject { ["op"] = "stop", ["expect_version"] = rig.Orders.MembershipVersion }, 3); // the version after the stop_home took the item off
        rig.Turn();
        Assert.Equal(("done", CommandRunner.PersonOrderRuns), rig.Result("e"));
        Assert.Equal(AutopilotMode.Running, rig.Logic.Mode);
    }

    [Fact]
    public void An_instruction_or_a_command_whose_take_by_passes_while_held_is_not_expired_and_each_past_its_own_life_is()
    {
        var rig = InstructRig(); // the dial is off: every order is held not-running
        var body = Body(Item("trip"));
        body["life_s"] = 60;
        Send(rig, "m1", SteerKinds.Instruct, body, 1, expires: 5);
        Send(rig, "c", SteerKinds.Command, new JsonObject { ["line"] = "rebuff" }, 2, expires: 5); // an old kind: from slice S4 (the life split) its take-by bounds only the inbox, and it lives by the default life
        rig.Turn();
        Assert.Equal(("running", "held:not-running"), rig.Result("m1.1"));
        Assert.Equal(("running", "held:not-running"), rig.Result("c"));

        rig.Advance(10); // past both take-bys
        rig.Orders.Tick();
        rig.Turn();
        Assert.Equal(("running", "held:not-running"), rig.Result("m1.1"));
        Assert.Equal(("running", "accepted"), rig.Result("m1"));
        Assert.Equal(("running", "held:not-running"), rig.Result("c"));

        rig.Advance(60); // past the item's own life
        rig.Orders.Tick();
        rig.Turn();
        Assert.Equal(("expired", "expired"), rig.Result("m1.1"));
        Assert.Equal(("failed", "m1.1:expired:expired"), rig.Result("m1"));
        Assert.Contains(rig.Orders.History, h => h is { Id: "m1.1", State: CommandEntryState.Cancelled, Name: "expired" });
        Assert.Equal(("running", "held:not-running"), rig.Result("c")); // the command's life is the default, not the item's

        rig.Advance(InstructionLimits.DefaultItemLife.TotalSeconds); // past the command's own life
        rig.Orders.Tick();
        rig.Turn();
        Assert.Equal(("expired", "expired"), rig.Result("c"));
        Assert.Contains(rig.Orders.History, h => h is { Id: "c", State: CommandEntryState.Cancelled, Name: "expired" });
    }

    [Fact]
    public void Each_new_kind_under_observe_only_with_the_orders_switch_is_answered_by_its_own_branch_and_nothing_moves_the_dial()
    {
        var rig = InstructRig();
        Assert.Equal(
            [OrderDesk.DeskBranch.Instruct, OrderDesk.DeskBranch.QueueEdit, OrderDesk.DeskBranch.Policy],
            new[] { SteerKinds.Instruct, SteerKinds.QueueEdit, SteerKinds.Policy }.Select(OrderDesk.BranchOf));
        Send(rig, "i", SteerKinds.Instruct, Body(Item("rebuff")), 1);
        Send(rig, "p", SteerKinds.Policy, new JsonObject { ["set"] = "default", ["value"] = PolicyBody.Ladder }, 2);
        Send(rig, "k", SteerKinds.Policy, new JsonObject { ["set"] = "pin", ["value"] = "0x80000001" }, 3);
        rig.Turn();
        Assert.Equal(("running", "accepted"), rig.Result("i"));
        Assert.Equal(("done", "in-force"), rig.Result("p"));
        Assert.Equal(("refused", "owner-only"), rig.Result("k")); // a pin is the owner's alone
        Assert.Contains("director may not set it; nothing was stored", rig.Report("k").GetProperty("detail").GetString(), StringComparison.Ordinal);

        Send(rig, "e", SteerKinds.QueueEdit, Edit("clear", EditVersion(rig, "i")), 4);
        rig.Turn();
        Assert.Equal(("done", "cleared"), rig.Result("e"));
        Assert.Equal(1, rig.Report("e").GetProperty("evidence").GetProperty("count").GetInt32());
        Assert.Equal(("cancelled", "cancelled"), rig.Result("i.1"));
        Assert.Equal(("failed", "i.1:cancelled:cancelled"), rig.Result("i"));

        Assert.Equal(AutopilotMode.Off, rig.Logic.Mode);
        Assert.Null(rig.Logic.UnattendedEnd);
        Assert.Contains(rig.Events, e => e.Contains("i.1 rebuff: running:held:not-running", StringComparison.Ordinal));
    }

    [Fact]
    public void A_kind_the_desk_does_not_route_is_refused_no_route_and_every_built_kind_has_a_branch()
    {
        Assert.All(SteerKinds.All.Keys.Where(SteerKinds.IsBuilt), k => Assert.NotEqual(OrderDesk.DeskBranch.None, OrderDesk.BranchOf(k)));
        Assert.Equal(OrderDesk.DeskBranch.None, OrderDesk.BranchOf("fly"));

        var rig = InstructRig();
        var now = rig.View.Clock.Time.GetUtcNow();
        var order = new SteerOrder("x", "fly", default, "director", string.Empty, now, 60, new SteerGuard(DeskRig.Self, null, null, null), DryRun: false);
        var report = rig.Desk.Route(order, rig.View, rig.Logic, now);
        Assert.Equal(("refused", "no-route"), (report.State, report.Name));
        Assert.Equal(AutopilotMode.Off, rig.Logic.Mode);
        Assert.Null(rig.Logic.UnattendedEnd);
    }

    [Fact]
    public void A_queue_edit_moves_only_its_own_writers_item_and_the_owners_role_any_models()
    {
        var rig = InstructRig(); // the dial is off: every item is held, nothing is taken
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip")), 1);
        Send(rig, "m2", SteerKinds.Instruct, Body(Item("rebuff")), 2, by: "helper");
        rig.Turn();
        Assert.Equal(["m1.1", "m2.1"], rig.Orders.Queued.Select(e => e.Id));

        var move = new JsonObject { ["op"] = "move", ["ids"] = new JsonArray("m2.1"), ["to"] = 0, ["expect_version"] = EditVersion(rig, "m2") };
        Send(rig, "e1", SteerKinds.QueueEdit, move, 3);
        rig.Turn();
        Assert.Equal(("refused", "not-yours"), rig.Result("e1")); // the director's edit, the helper's item

        move["expect_version"] = EditVersion(rig, "e1");
        Send(rig, "e2", SteerKinds.QueueEdit, move.DeepClone(), 4, by: "owner");
        rig.Turn();
        Assert.Equal(("done", "moved"), rig.Result("e2"));
        Assert.Equal(["m2.1", "m1.1"], rig.Orders.Queued.Select(e => e.Id));
        Assert.True(EditVersion(rig, "e2") > EditVersion(rig, "e1"));
    }

    [Fact]
    public void The_queue_mirror_is_written_when_the_queue_moved_and_at_most_at_the_pictures_cadence()
    {
        var rig = InstructRig();
        int Writes() => rig.Disk.Ops.Count(o => o == "replace " + OrderDesk.QueueFile);
        rig.Turn();
        Assert.Equal(1, Writes()); // the first picture carries the first mirror
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        Assert.Equal(1, Writes()); // a picture with no move of the queue: no new mirror

        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip")), 1);
        rig.Turn();
        Assert.Equal(1, Writes()); // the queue moved, and the last picture was just written: the mirror waits for the picture's cadence
        rig.Advance(OrderDesk.StatusMinSeconds);
        rig.Turn();
        Assert.Equal(2, Writes());
        var mirror = JsonDocument.Parse(rig.Disk.Files[OrderDesk.QueueFile]).RootElement;
        Assert.Equal((SteerPicture.QueueSection, rig.Orders.QueueVersion, rig.Orders.MembershipVersion), (mirror.GetProperty("section").GetString(), mirror.GetProperty("version").GetInt64(), mirror.GetProperty("edit_version").GetInt64()));
        var queued = Assert.Single(mirror.GetProperty("queued").EnumerateArray());
        Assert.Equal(("m1.1", "m1", 1, "director", "trip", "held:not-running"), (queued.GetProperty("id").GetString(), queued.GetProperty("group").GetString(), queued.GetProperty("item").GetInt32(), queued.GetProperty("by").GetString(), queued.GetProperty("intent").GetString(), queued.GetProperty("name").GetString()));
        Assert.Equal(JsonValueKind.String, queued.GetProperty("life_utc").ValueKind);
        Assert.Equal(1, mirror.GetProperty("held").GetProperty("not-running").GetInt32());
    }

    // ------------------------------------------------------------------------------------------------ M7 slice S4: what the desk threads into the runner (B22)

    [Fact]
    public void A_lone_desk_orders_entry_carries_its_envelopes_kind_and_a_queue_edits_pause_carries_queue_edit()
    {
        var rig = InstructRig();
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "t", SteerKinds.Trip, null, 1);
        Send(rig, "q", SteerKinds.RunQuest, new JsonObject { ["key"] = TuskKey }, 2);
        Send(rig, "c", SteerKinds.Command, new JsonObject { ["line"] = "rebuff" }, 3);
        rig.Turn();
        var live = rig.Orders.Queued.Append(rig.Orders.Active!).ToDictionary(e => e.Id, StringComparer.Ordinal);
        Assert.Equal((SteerKinds.Trip, SteerKinds.RunQuest, SteerKinds.Command), (live["t"].Kind, live["q"].Kind, live["c"].Kind)); // the order book saves it, so a restarted desk names the same kind

        Send(rig, "p", SteerKinds.QueueEdit, new JsonObject { ["op"] = "pause", ["expect_version"] = rig.Orders.MembershipVersion }, 4);
        rig.Turn();
        Assert.Equal(("running", "waiting"), rig.Result("p"));
        Assert.Equal(("p", SteerKinds.QueueEdit), (rig.Orders.Paused?.Id, rig.Orders.Paused?.Kind));
    }

    [Fact]
    public void An_instruct_after_a_live_order_threads_after_and_each_items_do_into_its_entries_and_reports_the_runners_answer()
    {
        var rig = InstructRig(); // the dial is off: every item is held
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip")), 1);
        var body = Body(Item("rebuff"), Item("quest", TuskKey));
        body["after"] = "m1";
        Send(rig, "m2", SteerKinds.Instruct, body, 2);
        rig.Turn();
        Assert.Equal(("running", "accepted"), rig.Result("m2"));
        var first = Assert.Single(rig.Orders.Queued, e => e.Group == "m1");
        Assert.Equal(("trip", (string?)null), (first.Kind, first.After));
        var items = rig.Orders.Queued.Where(e => e.Group == "m2").ToList();
        Assert.Equal([("m2.1", "rebuff", "m1"), ("m2.2", "quest", "m1")], items.Select(e => (e.Id, e.Kind!, e.After!)));
        foreach (var item in items)
        {
            Assert.Equal(("running", item.Name), rig.Result(item.Id)); // the runner judges the wait (its hold's name is the runner's), and the item's report says what it answered
        }
    }

    [Fact]
    public void An_instruction_needs_room_for_its_item_ids_and_a_runner_and_a_queue_edit_a_runner()
    {
        var rig = InstructRig();
        var longest = new string('a', 63); // a legal order id, and <id>.1 is 65 characters: past an order id's 64
        Send(rig, longest, SteerKinds.Instruct, Body(Item("trip")), 1);
        rig.Turn();
        Assert.Equal(("refused", "bad-id"), rig.Result(longest));

        var bare = new DeskRig(output, observeOnly: true, orders: true, deskRunner: false);
        Send(bare, "m1", SteerKinds.Instruct, Body(Item("trip")), 1);
        Send(bare, "e1", SteerKinds.QueueEdit, Edit("clear", 0), 2);
        Send(bare, "p1", SteerKinds.Policy, new JsonObject { ["set"] = "default", ["value"] = PolicyBody.Ladder }, 3);
        bare.Turn();
        Assert.Equal(("refused", "no-runner"), bare.Result("m1"));
        Assert.Equal(("refused", "no-runner"), bare.Result("e1"));
        Assert.Equal(("done", "in-force"), bare.Result("p1")); // a standing rule needs no runner
    }

    // ------------------------------------------------------------------------------------------------ the owner's exit (the owner's ruling of 2026-11-22)

    /// <summary>A watched run fighting, with a model's instruction of two items (the trip waiting for its safe point, the rebuff queued) and a person's order queued behind them.</summary>
    private (DeskRig Rig, CommandEntry Persons) ExitRig()
    {
        var rig = InstructRig(); // observe-only with the orders switch, as the live climber runs
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip"), Item("rebuff")), 1);
        rig.Turn();
        Assert.Equal(("running", "waiting"), rig.Result("m1.1"));
        Assert.Equal(("running", "queued"), rig.Result("m1.2"));
        var persons = rig.Orders.Submit("rebuff", "chat", person: true);
        Assert.Equal((CommandEntryState.Queued, "queued"), (persons.State, persons.Name));
        return (rig, persons);
    }

    [Fact]
    public void An_owners_exit_in_a_watched_run_ends_the_models_items_exited_by_owner_keeps_a_persons_and_leaves_by_the_stop_files_road_to_done_leaving()
    {
        var (rig, persons) = ExitRig();
        Send(rig, "x", SteerKinds.Exit, null, 2, by: "owner");
        rig.Turn();

        // asked: the models' two items ended by the exit's own name before the leave, a person's order untouched, the run stopping
        Assert.Equal(("running", "asked"), rig.Result("x"));
        Assert.Equal(2, rig.Report("x").GetProperty("evidence").GetProperty("exited").GetInt32());
        Assert.Equal(("cancelled", "exited-by-owner"), rig.Result("m1.1"));
        Assert.Equal(("cancelled", "exited-by-owner"), rig.Result("m1.2"));
        Assert.Equal(("failed", "m1.1:cancelled:exited-by-owner"), rig.Result("m1"));
        Assert.Equal((CommandEntryState.Queued, "queued"), (persons.State, persons.Name));
        Assert.Equal([persons], rig.Orders.Queued);
        Assert.Null(rig.Orders.Active);
        Assert.Equal(AutopilotMode.Stopping, rig.Logic.Mode);
        Assert.Null(rig.Logic.UnattendedEnd); // running: the end waits for the run's stop at home

        // the run ends on the stop file's request, the end is set as for the stop file, and the report follows it to done:leaving
        Assert.True(rig.RunUntil(() => rig.Logic.Mode == AutopilotMode.Done), "the run never ended");
        rig.Turn();
        Assert.Equal(("done", "leaving"), rig.Result("x"));
        Assert.Equal("request:" + AutopilotHostLogic.StopFileReason, rig.Logic.Scenario!.StopName);
        var end = rig.Logic.UnattendedEnd!;
        Assert.Contains("stop=request:" + AutopilotHostLogic.StopFileReason, end.Decision, StringComparison.Ordinal);
        Assert.Equal(end.Decision, rig.Report("x").GetProperty("detail").GetString());
        Assert.Contains(rig.Events, e => e.Contains("x exit: done:leaving", StringComparison.Ordinal));
        Assert.Equal([persons], rig.Orders.Queued); // a person's order is never the exit's: it stays as it was while the game closes
        Assert.Equal((CommandEntryState.Queued, "queued"), (persons.State, persons.Name));
        Assert.DoesNotContain(rig.Orders.History, h => h.By == CommandRunner.PersonBy && h.Name == "exited-by-owner");
    }

    [Fact]
    public void A_directors_exit_is_refused_owner_only_and_nothing_changes()
    {
        var (rig, persons) = ExitRig();
        var version = rig.Orders.MembershipVersion;
        Send(rig, "x", SteerKinds.Exit, null, 2); // the director's
        rig.Turn();
        Assert.Equal(("refused", "owner-only"), rig.Result("x"));
        Assert.Equal(("running", "waiting"), rig.Result("m1.1"));
        Assert.Equal(("running", "queued"), rig.Result("m1.2"));
        Assert.Equal(version, rig.Orders.MembershipVersion);
        Assert.Equal(CommandEntryState.Queued, persons.State);
        Assert.Equal(AutopilotMode.Running, rig.Logic.Mode);
        Assert.Null(rig.Logic.UnattendedEnd);
        Assert.Contains(rig.Events, e => e.Contains("x exit: refused:owner-only", StringComparison.Ordinal));
    }

    [Fact]
    public void A_dry_run_exit_answers_checked_and_changes_nothing()
    {
        var (rig, persons) = ExitRig();
        var version = rig.Orders.MembershipVersion;
        Send(rig, "x", SteerKinds.Exit, null, 2, by: "owner", dryRun: true);
        rig.Turn();
        Assert.Equal(("checked", "dry-run"), rig.Result("x"));
        Assert.Equal(("running", "waiting"), rig.Result("m1.1"));
        Assert.Equal(("running", "queued"), rig.Result("m1.2"));
        Assert.Equal(version, rig.Orders.MembershipVersion);
        Assert.Equal(CommandEntryState.Queued, persons.State);
        Assert.Equal(AutopilotMode.Running, rig.Logic.Mode);
        Assert.Null(rig.Logic.UnattendedEnd);
    }

    [Fact]
    public void A_person_wins_the_kill_switch_a_persons_stop_and_a_way_out_already_under_way_refuse_an_owners_exit_by_name()
    {
        var switched = InstructRig();
        switched.View.Actions.KillSwitch = true;
        Send(switched, "x", SteerKinds.Exit, null, 1, by: "owner");
        switched.Turn();
        Assert.Equal(("refused", "kill-switch"), switched.Result("x"));
        Assert.Null(switched.Logic.UnattendedEnd);
        switched.View.Actions.KillSwitch = false;

        var (rig, _) = ExitRig();
        rig.Orders.Submit("/stop", "chat", person: true); // their /stop
        rig.Turn();
        Send(rig, "x", SteerKinds.Exit, null, 2, by: "owner");
        rig.Turn();
        Assert.Equal(("refused", "person-stopped"), rig.Result("x"));
        Assert.Equal(AutopilotMode.Interrupted, rig.Logic.Mode);
        Assert.Null(rig.Logic.UnattendedEnd);

        var leaving = InstructRig();
        Send(leaving, "x1", SteerKinds.Exit, null, 1, by: "owner");
        leaving.Turn();
        Assert.Equal(("done", "leaving"), leaving.Result("x1"));
        var end = leaving.Logic.UnattendedEnd;
        Send(leaving, "x2", SteerKinds.Exit, null, 2, by: "owner");
        leaving.Turn();
        Assert.Equal(("refused", "leaving"), leaving.Result("x2"));
        Assert.Same(end, leaving.Logic.UnattendedEnd);
    }

    [Fact]
    public void An_exit_is_never_a_control_a_watched_run_refuses_leave_takes_exit_and_while_off_she_logs_off_where_she_stands()
    {
        Assert.Equal(SteerClass.Job, SteerKinds.All[SteerKinds.Exit]);
        Assert.Equal(OrderDesk.DeskBranch.Exit, OrderDesk.BranchOf(SteerKinds.Exit));

        var rig = InstructRig(); // the dial is off: a model's item and a person's order are held
        Send(rig, "m1", SteerKinds.Instruct, Body(Item("trip")), 1);
        rig.Turn();
        Assert.Equal(("running", "held:not-running"), rig.Result("m1.1"));
        var persons = rig.Orders.Submit("rebuff", "chat", person: true);

        Send(rig, "l", SteerKinds.Leave, null, 2, by: "owner"); // the control: refused in a watched run
        rig.Turn();
        Assert.Equal(("refused", "observe-only"), rig.Result("l"));
        Assert.Null(rig.Logic.UnattendedEnd);
        Assert.Equal(("running", "held:not-running"), rig.Result("m1.1"));

        Send(rig, "x", SteerKinds.Exit, null, 3, by: "owner");
        rig.Turn();
        Assert.Equal(("done", "leaving"), rig.Result("x")); // off: the end is set at once, and the dial's mode is the one leave leaves it in
        Assert.Equal(AutopilotMode.Off, rig.Logic.Mode);
        var end = rig.Logic.UnattendedEnd!;
        Assert.Equal(0, end.ExitCode);
        Assert.StartsWith("autopilot: asked to leave (steer-x) while off", end.Decision, StringComparison.Ordinal);
        Assert.Equal(end.Decision, rig.Report("x").GetProperty("detail").GetString());
        Assert.Equal(("cancelled", "exited-by-owner"), rig.Result("m1.1"));
        Assert.Equal([persons], rig.Orders.Queued);
        Assert.False(persons.Final);
    }

    // ------------------------------------------------------------------------------------------------ pins and keeps

    /// <summary>Drops a <c>policy</c> order the MCP's own builder wrote, issued now, guarded by the scripted player's guid.</summary>
    private static void PolicySend(DeskRig rig, string id, JsonObject args, string by, int sequence, bool dryRun = false)
    {
        var now = rig.View.Clock.Time.GetUtcNow();
        rig.Disk.Drop($"{sequence}-{id}.json", SteerEnvelope.Text(id, SteerKinds.Policy, args, by, "the desk's policy tests", now, 60, VendorRig.Player, boot: null, dryRun), now);
    }

    /// <summary>An order's reply and its lines go by the gender the server sent, as the panel does. The settings page's kept-out lines too.</summary>
    [Theory]
    [InlineData(1, "his", "he")]
    [InlineData(2, "her", "she")]
    [InlineData(0, "her", "she")]
    public void The_replies_go_by_the_gender_the_server_sent(int gender, string whose, string who)
    {
        var text = "[Settings]\r\nmana_potions = 3\r\n";
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        AutopilotGroundRules Build(AutopilotSettings s) => AutopilotGroundRules.Of("Autopilot-Test.ini", s);
        var live = new AutopilotSettingsLive("Autopilot-Test.ini", () => text, t => text = t, catalog, Build, Build(AutopilotSettingsFile.Parse(text, catalog).Settings));
        var rig = AsPlayer(new DeskRig(output, observeOnly: true, orders: true, book: new OrderBookBinding(new MemoryCheckpointStore(), ErrandCharacter, 1), settings: live));
        rig.View.State.Self.Qualities.Ints[PlayerQualities.GenderProperty] = gender;
        var ring = rig.World.Trip.Own("Test Ring", 9_001, 0x8, 10);
        rig.World.Trip.Vendor.Tick();
        rig.Orders.Tick();

        PolicySend(rig, "p1", new JsonObject { ["set"] = "pin", ["value"] = $"0x{ring:X8}" }, CommandRunner.OwnerBy, 1);
        rig.Turn();
        Assert.EndsWith($"in force at {whose} next safe point", rig.Report("p1").GetProperty("detail").GetString(), StringComparison.Ordinal);

        using var sheet = JsonDocument.Parse(SteerPicture.SettingsSheet(live, gender));
        var kept = Assert.Single(sheet.RootElement.GetProperty("problems").EnumerateArray());
        Assert.EndsWith($"potions_to_carry is the count {who} carries: 'mana_potions = 3'", kept.GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_pin_or_keep_is_the_owners_alone_stored_by_the_runner_at_once_and_shown_in_the_picture()
    {
        // the ring and the kept weenie are test arguments; the book binds to the scripted player
        var store = new MemoryCheckpointStore();
        var rig = AsPlayer(new DeskRig(output, observeOnly: true, orders: true, book: new OrderBookBinding(store, ErrandCharacter, 1)));
        var ring = rig.World.Trip.Own("Test Ring", 9_001, 0x8, 10);
        rig.World.Trip.Vendor.Tick();
        rig.Orders.Tick(); // her guid and name are read: the book binds
        var value = $"0x{ring:X8}";

        PolicySend(rig, "p1", new JsonObject { ["set"] = "pin", ["value"] = value }, "director", 1);
        PolicySend(rig, "p2", new JsonObject { ["set"] = "pin", ["value"] = value }, CommandRunner.OwnerBy, 2);
        PolicySend(rig, "p3", new JsonObject { ["set"] = "keep", ["value"] = "2434", ["have"] = 3 }, CommandRunner.OwnerBy, 3, dryRun: true);
        PolicySend(rig, "p4", new JsonObject { ["set"] = "keep", ["value"] = "2434", ["have"] = 3 }, CommandRunner.OwnerBy, 4);
        PolicySend(rig, "p5", new JsonObject { ["set"] = "pin", ["value"] = value }, CommandRunner.OwnerBy, 5);
        PolicySend(rig, "p6", new JsonObject { ["set"] = "pin", ["value"] = "0x80FFFFFF" }, CommandRunner.OwnerBy, 6);
        PolicySend(rig, "p7", new JsonObject { ["set"] = "keep", ["value"] = "lots" }, CommandRunner.OwnerBy, 7);
        rig.Turn();

        Assert.Equal(("refused", "owner-only"), rig.Result("p1"));
        Assert.Equal(("done", "stored"), rig.Result("p2"));
        Assert.Equal($"pin {value} 'Test Ring': pinned (not worn yet: in force once worn); in force at her next safe point", rig.Report("p2").GetProperty("detail").GetString());
        var evidence = rig.Report("p2").GetProperty("evidence");
        Assert.Equal(("pin", value, 1), (evidence.GetProperty("set").GetString(), evidence.GetProperty("value").GetString(), evidence.GetProperty("have").GetInt32()));
        Assert.Equal(("checked", "dry-run"), rig.Result("p3"));
        Assert.Equal(("done", "stored"), rig.Result("p4"));
        Assert.Equal(("done", "already"), rig.Result("p5"));
        Assert.Equal(("refused", "not-held"), rig.Result("p6"));
        Assert.Equal(("refused", "bad-args"), rig.Result("p7"));

        var policy = rig.Logic.Options.Policy;
        Assert.Equal((ring, "p2,p5"), (policy.Pins.Single().Guid, string.Join(",", policy.Pins.Single().By))); // p5 joined its claimants
        Assert.Equal((2434u, 3, "p4"), (policy.Keeps.Single().Wcid, policy.Keeps.Single().Have, policy.Keeps.Single().By.Single()));
        Assert.Equal(policy.Revision, rig.Report("p5").GetProperty("evidence").GetProperty("revision").GetInt64()); // the last change: p5 joined the pin
        Assert.Empty(rig.Orders.Queued); // never an entry
        var saved = OrderBookData.Parse(store.Json!, ErrandCharacter, out _)!.Policy!;
        Assert.Equal((1, 1), (saved.Pins.Count, saved.Keeps.Count)); // saved at once

        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var shown = rig.Status.GetProperty("queue").GetProperty("policy");
        Assert.Equal(policy.Revision, shown.GetProperty("revision").GetInt64());
        var pin = shown.GetProperty("pins")[0];
        Assert.Equal((value, "Test Ring", false, "p2"), (pin.GetProperty("guid").GetString(), pin.GetProperty("name").GetString(), pin.GetProperty("worn").GetBoolean(), pin.GetProperty("by")[0].GetString()));
        var keep = shown.GetProperty("keeps")[0];
        Assert.Equal((2434u, 3, 0, "p4"), (keep.GetProperty("wcid").GetUInt32(), keep.GetProperty("have").GetInt32(), keep.GetProperty("held").GetInt32(), keep.GetProperty("by")[0].GetString()));
    }

    [Fact]
    public void A_pin_with_no_runner_is_refused_no_orders_and_the_built_default_stays_any_writers()
    {
        var rig = AsPlayer(new DeskRig(output, observeOnly: true, orders: true, deskRunner: false));
        PolicySend(rig, "p1", new JsonObject { ["set"] = "pin", ["value"] = "0x80000101" }, CommandRunner.OwnerBy, 1);
        PolicySend(rig, "p2", new JsonObject { ["set"] = "default", ["value"] = PolicyBody.Ladder }, "director", 2);
        rig.Turn();
        Assert.Equal(("refused", "no-orders"), rig.Result("p1"));
        Assert.Equal(("done", "in-force"), rig.Result("p2"));
    }
}

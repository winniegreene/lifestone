using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>M7 slice S2 (docs/instructions.md section 6): what the live picture and the event stream gained, over the desk rig (an in-memory disk, the real desk, the real runner).</summary>
public sealed partial class SteerDeskTests
{
    private const long Boot = 1_764_000_000_000;

    private static readonly Vector3 Somewhere = new(84, 30, 12);

    [Fact]
    public void The_live_picture_carries_the_boot_the_queue_the_threat_the_counters_the_cursors_and_the_registry()
    {
        var rig = new DeskRig(output, boot: Boot);
        rig.Turn();
        var status = rig.Status;
        Assert.Equal(Boot, status.GetProperty("boot").GetInt64());
        Assert.Equal(JsonValueKind.Null, status.GetProperty("audit_done").ValueKind); // no run in hand yet

        var queue = status.GetProperty("queue");
        Assert.Equal(rig.Orders.QueueVersion, queue.GetProperty("version").GetInt64());
        Assert.Equal(JsonValueKind.Null, queue.GetProperty("active").ValueKind);
        Assert.Equal(0, queue.GetProperty("queued_n").GetInt32());
        Assert.Equal(0, queue.GetProperty("next").GetArrayLength());
        Assert.Empty(queue.GetProperty("held").EnumerateObject()); // M7 S3: the held entries by their reason; none here
        Assert.Equal(rig.Orders.MembershipVersion, queue.GetProperty("edit_version").GetInt64()); // M7 S3: what a queue edit's expect_version names
        Assert.False(status.GetProperty("orders").GetBoolean()); // M7 S3: the rig's orders switch is off
        Assert.Equal(JsonValueKind.Null, queue.GetProperty("default").ValueKind); // S9
        Assert.Equal(JsonValueKind.Null, queue.GetProperty("lease").ValueKind); // S6

        var threat = status.GetProperty("threat");
        Assert.Equal(rig.Logic.Options.AggroReachMetres, threat.GetProperty("reach_m").GetDouble());
        Assert.Equal(HostileReach.DefaultMetres, threat.GetProperty("attack_reach_m").GetDouble());
        Assert.Equal(HostileWatch.AttackQuietSeconds, threat.GetProperty("window_s").GetDouble());
        Assert.Equal(0, threat.GetProperty("recent_hits").GetInt32());
        Assert.Equal(JsonValueKind.Null, threat.GetProperty("last_hit_s").ValueKind); // no hit heard: null, never 0

        var sec = status.GetProperty("sec");
        foreach (var counter in new[] { "inv", "eq", "spells", "bars", "buffs", "skills", "quests" })
        {
            Assert.Equal(JsonValueKind.Number, sec.GetProperty(counter).ValueKind);
        }

        var cursors = status.GetProperty("cursors");
        Assert.Equal(Boot, cursors.GetProperty("boot").GetInt64());
        Assert.Equal(rig.View.State.Chat.Total, cursors.GetProperty("chat_total").GetInt64());
        Assert.Equal(rig.View.ActionLog.Total, cursors.GetProperty("actions_total").GetInt64());
        Assert.Equal(rig.View.State.Version, cursors.GetProperty("state_version").GetInt64());
        Assert.Equal(rig.Orders.QueueVersion, cursors.GetProperty("queue_version").GetInt64());
        Assert.True(cursors.GetProperty("events_seq").GetInt64() >= 0);

        var registry = status.GetProperty("registry");
        Assert.Equal(InstructionKinds.Version, registry.GetProperty("version").GetInt32()); // M7 S3: the instruction registry's version
        var built = registry.GetProperty("built").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Equal(CommandRegistry.Default.All.Where(s => s.Built).Select(s => s.Name), built);
        Assert.Contains("trip", built);
        Assert.Contains("buy", built); // a town errand, built
        Assert.Contains("hunt", built); // the hunt's lease, built
        Assert.Contains("villa", built); // the villa order, built
        Assert.DoesNotContain("heal", built); // a stub is not built
    }

    [Fact]
    public void The_place_says_where_she_stands_without_a_run_by_the_travel_files_place_and_the_grounds_profile()
    {
        var rig = new DeskRig(output);
        var holtburg = TravelRoutes.Default.PlaceOf("holtburg")!;
        var cell = ((uint)holtburg.Landblocks[0] << 16) | 0x0001u;
        rig.View.State.Self.Position = new CellFrame(cell, new AcFrame(Somewhere, Quaternion.Identity));
        rig.Turn();
        var place = rig.Status.GetProperty("place");
        Assert.Equal("unknown", place.GetProperty("class").GetString()); // the run's class needs a run; the rest does not
        Assert.Equal(SteerJson.Guid(cell), place.GetProperty("cell").GetString());
        Assert.Equal(SteerJson.Landblock(holtburg.Landblocks[0]), place.GetProperty("landblock").GetString());
        Assert.Equal([84d, 30d, 12d], place.GetProperty("xyz").EnumerateArray().Select(e => e.GetDouble()));
        Assert.False(place.GetProperty("indoors").GetBoolean()); // cell 1 is outdoors (LandDefs.IsOutdoorCell)
        Assert.Equal("holtburg", place.GetProperty("place_key").GetString());
        Assert.Equal(holtburg.Name, place.GetProperty("place_name").GetString());
        Assert.Equal(JsonValueKind.Null, place.GetProperty("ground_key").ValueKind);

        var den = GroundCatalog.Get(AutopilotRig.Den);
        var inside = ((uint)den.Landblocks[0] << 16) | 0x0100u;
        rig.View.State.Self.Position = new CellFrame(inside, new AcFrame(Somewhere, Quaternion.Identity));
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        place = rig.Status.GetProperty("place");
        Assert.True(place.GetProperty("indoors").GetBoolean());
        Assert.Equal(AutopilotRig.Den, place.GetProperty("ground_key").GetString());

        rig.View.State.Self.Position = null;
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        place = rig.Status.GetProperty("place");
        foreach (var field in new[] { "cell", "landblock", "xyz", "indoors", "place_key", "place_name", "ground_key" })
        {
            Assert.Equal(JsonValueKind.Null, place.GetProperty(field).ValueKind); // no position: null, never a guess
        }
    }

    [Fact]
    public void Every_landblock_of_the_travel_file_answers_the_same_place_from_the_table_as_from_the_scan()
    {
        var routes = TravelRoutes.Default;
        foreach (var place in routes.Places)
        {
            foreach (var landblock in place.Landblocks)
            {
                Assert.Same(routes.PlaceOf(RungRoute.Hex(landblock)), routes.PlaceAt(landblock));
            }
        }

        var known = routes.Places.SelectMany(p => p.Landblocks).ToHashSet();
        var none = Enumerable.Range(0, ushort.MaxValue).Select(i => (ushort)i).First(lb => !known.Contains(lb));
        Assert.Null(routes.PlaceAt(none));
        Assert.Null(routes.PlaceOf(RungRoute.Hex(none)));
    }

    [Fact]
    public void Every_grounds_landblock_names_its_own_profile_and_the_runs_ground_is_asked_first()
    {
        foreach (var ground in GroundCatalog.All)
        {
            foreach (var landblock in ground.Landblocks)
            {
                var cell = ((uint)landblock << 16) | 0x0100u;
                Assert.Equal(ground.Key, SteerPicture.GroundAt(cell, null)?.Key);
                Assert.Same(ground, SteerPicture.GroundAt(cell, ground));
            }
        }

        var holtburg = TravelRoutes.Default.PlaceOf("holtburg")!;
        Assert.Null(SteerPicture.GroundAt(((uint)holtburg.Landblocks[0] << 16) | 1u, GroundCatalog.Get(AutopilotRig.Den))); // the run's ground answers only inside its own landblocks
    }

    [Fact]
    public void Free_slots_is_the_packs_own_read_with_no_run_and_null_before_the_lists_arrive()
    {
        var rig = new DeskRig(output);
        Assert.True(rig.View.State.Self.Inventory.IsKnown);
        rig.Turn();
        Assert.Equal(PackView.MainPackFree(rig.View.State), rig.Status.GetProperty("free_slots").GetInt32());

        rig.View.State.Self.Inventory.IsKnown = false; // as before the description's lists: the read would answer the whole capacity
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        Assert.Equal(JsonValueKind.Null, rig.Status.GetProperty("free_slots").ValueKind);
    }

    [Fact]
    public void The_queue_version_rises_with_every_change_of_the_queue_and_rests_when_nothing_moves()
    {
        var rig = new DeskRig(output);
        var runner = rig.Orders;
        var v0 = runner.QueueVersion;
        runner.Tick();
        Assert.Equal(v0, runner.QueueVersion); // an idle frame moves nothing

        runner.Submit("status", "chat", person: true); // answered at once: a change of an entry's state
        var v1 = runner.QueueVersion;
        Assert.True(v1 > v0);

        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        var trip = runner.Submit("trip", "chat", person: true); // waits for its safe point
        Assert.Equal(CommandEntryState.Waiting, trip.State);
        var v2 = runner.QueueVersion;
        Assert.True(v2 > v1);
        var rebuff = runner.Submit("rebuff", "chat", person: true); // queued behind the trip: no Changed is raised for it, the join bumps the version
        Assert.Equal(CommandEntryState.Queued, rebuff.State);
        var v3 = runner.QueueVersion;
        Assert.True(v3 > v2);
        Assert.Null(runner.Cancel(rebuff, "test"));
        Assert.True(runner.QueueVersion > v3);
    }

    [Fact]
    public void A_command_queued_behind_another_writes_the_picture_at_the_quick_cadence_and_shows_it_queued()
    {
        var rig = new DeskRig(output, boot: Boot);
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        rig.Orders.Submit("trip", "chat", person: true);
        rig.Turn();
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn(); // a full write: the trip is active
        var before = rig.Status.GetProperty("seq").GetInt64();
        rig.Orders.Submit("rebuff", "chat", person: true);
        rig.Advance(OrderDesk.StatusMinSeconds);
        rig.Turn();
        var status = rig.Status;
        Assert.True(status.GetProperty("seq").GetInt64() > before); // the queue moved: written at the 0.25 s cadence, not after 2 s
        var queue = status.GetProperty("queue");
        Assert.Equal("trip", queue.GetProperty("active").GetProperty("kind").GetString());
        Assert.Equal(1, queue.GetProperty("queued_n").GetInt32());
        Assert.Equal("rebuff", queue.GetProperty("next")[0].GetProperty("kind").GetString());
        Assert.Equal("queued", queue.GetProperty("next")[0].GetProperty("name").GetString());
    }

    [Fact]
    public void Desk_waiting_lists_a_desk_order_until_it_is_final()
    {
        var rig = new DeskRig(output, observeOnly: true, orders: true);
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        rig.Drop("t", "trip");
        rig.Turn();
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var waiting = rig.Status.GetProperty("desk").GetProperty("waiting");
        var row = Assert.Single(waiting.EnumerateArray());
        Assert.Equal(("t", "trip", "trip", "waiting"), (row.GetProperty("id").GetString(), row.GetProperty("kind").GetString(), row.GetProperty("line").GetString(), row.GetProperty("name").GetString()));

        for (var i = 0; i < 40000 && rig.Result("t").State == "running"; i++)
        {
            rig.DialFrame();
            rig.Orders.Tick();
            rig.Turn();
        }

        Assert.Equal(("done", "trip-done"), rig.Result("t"));
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        Assert.Equal(0, rig.Status.GetProperty("desk").GetProperty("waiting").GetArrayLength());
    }

    [Fact]
    public void Each_counter_rises_with_its_own_bus_event_and_the_others_stay()
    {
        var rig = new DeskRig(output);
        var bus = (EventBus)rig.View.Events;
        rig.Turn(); // the desk subscribes on its first frame
        rig.Turn();
        rig.Turn(); // and only then: a frame that subscribed again would count each event more than once

        void Check(string name, Action publish, params string[] moved)
        {
            var before = Counters(rig);
            publish();
            rig.Advance(OrderDesk.StatusSeconds);
            rig.Turn();
            var after = Counters(rig);
            foreach (var (key, value) in after)
            {
                Assert.True(value == before[key] + (moved.Contains(key) ? 1 : 0), $"{name}: sec.{key} {before[key]} -> {value}");
            }
        }

        const uint Loose = 0x70000001;
        Check("added", () => bus.Publish(new InventoryChanged(InventoryChangeKind.Added, Loose)), "inv");
        Check("moved in the packs", () => bus.Publish(new InventoryChanged(InventoryChangeKind.Moved, Loose)), "inv");
        Check("removed from a pack", () => bus.Publish(new InventoryChanged(InventoryChangeKind.Removed, Loose)), "inv");
        Check("a stack of a pack item", () => bus.Publish(new InventoryChanged(InventoryChangeKind.StackChanged, Loose, StackSize: 3)), "inv");
        Check("wielded", () => bus.Publish(new InventoryChanged(InventoryChangeKind.Wielded, Loose, Location: 1)), "inv", "eq");
        Check("unwielded", () => bus.Publish(new InventoryChanged(InventoryChangeKind.Unwielded, Loose, FromLocation: 1)), "inv", "eq");
        Check("a whole description", () => bus.Publish(new InventoryChanged(InventoryChangeKind.Reset, 0)), "inv", "eq");
        Check("dropped from a worn place", () => bus.Publish(new InventoryChanged(InventoryChangeKind.Dropped, Loose, FromLocation: 1)), "eq");
        Check("learned anew", () => bus.Publish(new SpellbookChanged(SpellbookChange.Learned, 27, 1, IsNew: true)), "spells");
        Check("learned again (not new)", () => bus.Publish(new SpellbookChanged(SpellbookChange.Learned, 27, 1, IsNew: false)));
        Check("favourite", () => bus.Publish(new SpellbookChanged(SpellbookChange.Favorites, 27, 1, IsNew: false)), "bars");
        Check("the spellbook's description", () => bus.Publish(new SpellbookChanged(SpellbookChange.Description, 0, 0, IsNew: false)), "spells", "bars");
        Check("shortcut", () => bus.Publish(new ShortcutsChanged(ShortcutChange.Added, 0, Loose, 0)), "bars");
        Check("enchantments (buffs, and the skills' buffed values)", () => bus.Publish(new QualitiesChanged(QualityChange.Enchantments, 0)), "buffs", "skills");
        Check("skill", () => bus.Publish(new QualitiesChanged(QualityChange.Skill, 34)), "skills");
        Check("attribute", () => bus.Publish(new QualitiesChanged(QualityChange.Attribute, 1)), "skills");
        Check("vital ranks", () => bus.Publish(new QualitiesChanged(QualityChange.Vital, 1)), "skills");
        Check("skill credits", () => bus.Publish(new QualitiesChanged(QualityChange.Int, PlayerQualities.AvailableSkillCreditsProperty)), "skills");
        Check("another int (experience, level)", () => bus.Publish(new QualitiesChanged(QualityChange.Int, PlayerQualities.LevelProperty)));
        Check("vital current (a fight's every hit)", () => bus.Publish(new QualitiesChanged(QualityChange.VitalCurrent, 2)));
        Check("description", () => bus.Publish(new QualitiesChanged(QualityChange.Description, 0)), "buffs", "skills");

        rig.Desk.Close("test", rig.View, fault: false);
        rig.Spool.Step(1e6);
        var writes = rig.Disk.Ops.Count;
        bus.Publish(new InventoryChanged(InventoryChangeKind.Added, Loose)); // the closed desk unsubscribed (its handlers would stand aside anyway): nothing throws and no picture follows
        bus.Publish(new QualitiesChanged(QualityChange.Skill, 34));
        rig.Turn();
        Assert.Equal(writes, rig.Disk.Ops.Count);
    }

    [Fact]
    public void A_hotbar_items_arrival_or_departure_raises_the_bars_counter()
    {
        var rig = new DeskRig(output);
        var bus = (EventBus)rig.View.Events;
        const uint Potion = 0x70000002;
        rig.View.State.Self.Shortcuts.Set(0, new ShortcutSlot(Potion, 0));
        rig.Turn();
        var before = Counters(rig);
        bus.Publish(new InventoryChanged(InventoryChangeKind.Removed, Potion));
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var after = Counters(rig);
        Assert.Equal(before["bars"] + 1, after["bars"]);
        Assert.Equal(before["inv"] + 1, after["inv"]);
    }

    [Fact]
    public void The_quests_counter_follows_the_timers_own_version_and_a_new_copy_of_them()
    {
        var rig = new DeskRig(output);
        rig.Turn();
        long Quests()
        {
            rig.Advance(OrderDesk.StatusSeconds);
            rig.Turn();
            return Counters(rig)["quests"];
        }

        var start = Counters(rig)["quests"];
        rig.Timers = new QuestTimers("Test"); // another copy at the same version (0): only the instance tells them apart (the run's own copy, after the file's)
        Assert.Equal(start + 1, Quests());
        rig.Timers.Complete(QuestCatalog.All[0], rig.View.Clock.Time.GetUtcNow(), QuestTimers.HowReply);
        Assert.Equal(start + 2, Quests());
        Assert.Equal(start + 2, Quests()); // nothing moved
        rig.Timers = null; // none known
        Assert.Equal(start + 3, Quests());
        rig.Timers = new QuestTimers("Test");
        Assert.Equal(start + 4, Quests());
    }

    [Fact]
    public void Quest_timers_raise_their_version_at_a_completion_and_at_a_bind_that_drops_another_characters_records()
    {
        var timers = new QuestTimers("Test");
        Assert.Equal(0, timers.Version);
        Assert.Null(timers.BindTo(0x50000A12)); // nothing held: the guid is taken silently
        Assert.Equal(0, timers.Version);
        timers.Complete(QuestCatalog.All[0], DateTimeOffset.UnixEpoch, QuestTimers.HowItem);
        Assert.Equal(1, timers.Version);
        Assert.Null(timers.BindTo(0x50000A12)); // the same character: nothing changes
        Assert.Equal(1, timers.Version);
        Assert.True(timers.BindTo(0x50000A13)!.Dropped);
        Assert.Equal(2, timers.Version);
    }

    [Fact]
    public void Every_event_carries_the_boot_and_seq_still_counts_from_1()
    {
        var rig = new DeskRig(output, boot: Boot);
        rig.Turn();
        Assert.True(rig.Logic.Start(rig.View));
        rig.Turn();
        var events = rig.Events.Select(e => JsonDocument.Parse(e).RootElement).ToList();
        Assert.NotEmpty(events);
        Assert.All(events, e => Assert.Equal(Boot, e.GetProperty("boot").GetInt64()));
        Assert.Equal(Enumerable.Range(1, events.Count).Select(i => (long)i), events.Select(e => e.GetProperty("seq").GetInt64()));
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn(); // the events of a frame are written before its picture
        Assert.Equal(rig.Events.Length, rig.Status.GetProperty("cursors").GetProperty("events_seq").GetInt64());
    }

    [Fact]
    public void Entering_and_leaving_a_travel_place_are_place_events_and_the_first_frame_only_notes_where_she_is()
    {
        var rig = new DeskRig(output);
        var holtburg = TravelRoutes.Default.PlaceOf("holtburg")!;
        var town = ((uint)holtburg.Landblocks[0] << 16) | 1u;
        var den = ((uint)GroundCatalog.Get(AutopilotRig.Den).Landblocks[0] << 16) | 0x0100u;
        rig.View.State.Self.Position = new CellFrame(town, new AcFrame(Somewhere, Quaternion.Identity));
        rig.Turn();
        Assert.DoesNotContain(rig.Events, e => e.Contains("\"kind\":\"place\"", StringComparison.Ordinal));
        rig.View.State.Self.Position = new CellFrame(den, new AcFrame(Somewhere, Quaternion.Identity));
        rig.Turn();
        rig.View.State.Self.Position = new CellFrame(town, new AcFrame(Somewhere, Quaternion.Identity));
        rig.Turn();
        var places = rig.Events.Select(e => JsonDocument.Parse(e).RootElement).Where(e => e.GetProperty("kind").GetString() == "place").Select(e => e.GetProperty("text").GetString()).ToList();
        Assert.Equal(["left holtburg", "arrived holtburg"], places);
    }

    [Fact]
    public void A_sheets_since_and_limit_must_be_whole_numbers_and_a_second_nearby_inside_its_minimum_is_too_soon()
    {
        var rig = new DeskRig(output);
        rig.Drop("a", "sheet", "\"section\":\"chat\",\"since\":\"later\"");
        rig.Drop("b", "sheet", "\"section\":\"chat\",\"limit\":0", sequence: 2);
        rig.Drop("c", "sheet", "\"section\":\"chat\",\"since\":-1", sequence: 3);
        rig.Drop("d", "sheet", "\"section\":\"chat\",\"since\":0,\"limit\":5", sequence: 4);
        rig.Drop("e", "sheet", "\"section\":\"nearby\"", sequence: 5);
        rig.Drop("f", "sheet", "\"section\":\"nearby\"", sequence: 6);
        rig.Turn();
        Assert.Equal(("refused", "bad-args"), rig.Result("a"));
        Assert.Equal(("refused", "bad-args"), rig.Result("b"));
        Assert.Equal(("refused", "bad-args"), rig.Result("c"));
        Assert.Equal(("done", "sheet:chat"), rig.Result("d"));
        Assert.Equal(("done", "sheet:nearby"), rig.Result("e")); // the first ask is never refused
        Assert.Equal(("refused", "too-soon"), rig.Result("f"));
        Assert.Contains("TODO(m7-nearby-s)", rig.Report("f").GetProperty("detail").GetString(), StringComparison.Ordinal);

        rig.Advance(SteerLimits.NearbyMinSeconds);
        rig.Drop("g", "sheet", "\"section\":\"nearby\"", sequence: 7);
        rig.Turn();
        Assert.Equal(("done", "sheet:nearby"), rig.Result("g"));
    }

    [Fact]
    public void A_run_in_hand_reports_its_audit_as_not_done_until_the_start_checks_end()
    {
        var rig = new DeskRig(output);
        Assert.True(rig.Logic.Start(rig.View));
        rig.Turn();
        Assert.False(rig.Status.GetProperty("audit_done").GetBoolean()); // the run has not begun its checks
        Assert.True(rig.RunUntil(() => rig.Logic.Scenario?.AuditDone == true));
        Assert.True(rig.Logic.Scenario!.Audits > 0);
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        Assert.True(rig.Status.GetProperty("audit_done").GetBoolean());
    }

    [Fact]
    public void The_desk_names_its_undecided_limits_once_when_it_opens()
    {
        var rig = new DeskRig(output);
        var line = Assert.Single(rig.World.Trip.Lines, l => l.Contains("limits the owner has not set yet", StringComparison.Ordinal));
        foreach (var todo in new[] { "TODO(m7-queue-next-cap)", "TODO(m7-sheet-page)", "TODO(m7-sheet-rows-max)", "TODO(m7-nearby-cap)", "TODO(m7-nearby-s)", "TODO(m7-policy-cap)" })
        {
            Assert.Contains(todo, line, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Tier", "Timing")] // m7-s2-status-cost: a wall-clock measure of the live picture's build; a busy machine stretches it (rerun alone, then report the numbers)
    public void The_live_picture_builds_within_the_desks_budget()
    {
        var rig = new DeskRig(output, boot: Boot);
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        rig.Orders.Submit("trip", "chat", person: true);
        rig.Orders.Submit("rebuff", "chat", person: true);
        rig.Turn();
        var times = new List<double>();
        for (var i = 0; i < 200; i++)
        {
            rig.Advance(OrderDesk.StatusSeconds);
            var started = Stopwatch.GetTimestamp();
            rig.Desk.Tick(rig.View, rig.Logic); // a frame that writes the picture (its build is the frame's whole cost here: the inbox is empty)
            times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        times.Sort();
        var median = times[times.Count / 2];
        var worst = times[^1];
        rig.Spool.Step(1e6);
        var chars = rig.Disk.Files[SteerSpool.StatusFile].Length;
        output.WriteLine($"status build: median {median:0.###} ms, 95th {times[(int)(times.Count * 0.95)]:0.###} ms, worst {worst:0.###} ms, {chars} chars");
        Assert.True(median < 1.0, $"the median status build took {median:0.###} ms (design section 9: the desk inside about 4 ms)");
    }

    [Fact]
    public void A_hit_the_board_hears_fills_the_threat_block_and_the_window_empties_after_its_seconds()
    {
        var rig = new DeskRig(output);
        rig.Turn(); // the picture's first write builds the board, which hears from then on
        const string Foe = "Male Tusker";
        ((EventBus)rig.View.Events).Publish(new CombatEvent(CombatEventKind.DefenseHit, Foe, 4, 5, 0.1, false, 4, false, 0, Foe + " grazes your lower arm for 5 points of bludgeoning damage!"));
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var threat = rig.Status.GetProperty("threat");
        output.WriteLine(threat.GetRawText());
        var board = Lifestone.Client.Session.Threat.ThreatBoard.For(rig.View);
        var now = rig.View.Clock.Now;
        Assert.Equal(Foe, threat.GetProperty("last_hit_by").GetString());
        Assert.Equal(Math.Round(now - board.LastHitAt, 1), threat.GetProperty("last_hit_s").GetDouble());
        Assert.True(threat.GetProperty("recent_hits").GetInt32() >= 1);
        // the rig draws no body near her, so the two counts are the board's own answers (a creature that hit her and stands in reach is what "attackers" counts)
        Assert.Equal(board.Ask(rig.View, Lifestone.Client.Session.Threat.ThreatQuery.OnHer(HostileReach.DefaultMetres, HostileWatch.AttackQuietSeconds), now).Count, threat.GetProperty("attackers").GetInt32());
        Assert.Equal(board.Ask(rig.View, Lifestone.Client.Session.Threat.ThreatQuery.AwakeNear(rig.Logic.Options.AggroReachMetres), now).Count, threat.GetProperty("in_reach").GetInt32());

        rig.Advance(HostileWatch.AttackQuietSeconds + 1);
        rig.Turn();
        threat = rig.Status.GetProperty("threat");
        Assert.Equal(0, threat.GetProperty("recent_hits").GetInt32()); // a lull: no hit within the window
        Assert.True(threat.GetProperty("last_hit_s").GetDouble() > HostileWatch.AttackQuietSeconds);
    }

    [Fact]
    public void The_desk_hands_the_sheet_its_since_its_limit_and_its_runner()
    {
        var rig = new DeskRig(output);
        var chat = rig.View.State.Chat;
        for (var i = 0; i < 5; i++)
        {
            chat.Add(new ChatLine(rig.View.Clock.Now, ChatKind.System, 0, null, 0, "line " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        var since = chat.Total - 3;
        rig.Drop("c", "sheet", $"\"section\":\"chat\",\"since\":{since},\"limit\":2");
        rig.Drop("q", "sheet", "\"section\":\"queue\"", sequence: 2);
        rig.Turn();
        Assert.Equal(("done", "sheet:chat"), rig.Result("c"));
        var sheet = JsonDocument.Parse(rig.Disk.Files["sheets/chat.json"]).RootElement;
        Assert.Equal(since, sheet.GetProperty("since").GetInt64());
        Assert.Equal(since + 2, sheet.GetProperty("next").GetInt64());
        Assert.True(sheet.GetProperty("more").GetBoolean());
        Assert.Equal([since, since + 1], sheet.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("n").GetInt64()));
        Assert.True(sheet.GetProperty("data").GetBoolean());

        var queue = JsonDocument.Parse(rig.Disk.Files["sheets/queue.json"]).RootElement;
        Assert.True(queue.GetProperty("runner").GetBoolean());
        Assert.Equal(rig.Orders.QueueVersion, queue.GetProperty("version").GetInt64());
    }

    [Fact]
    public void The_status_queue_lists_only_the_first_few_queued_and_a_desk_with_no_runner_writes_null()
    {
        var rig = new DeskRig(output);
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        rig.Orders.Submit("trip", "chat", person: true);
        for (var i = 0; i < SteerLimits.QueueNext + 2; i++)
        {
            rig.Orders.Submit("rebuff", "chat", person: true);
        }

        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var queue = rig.Status.GetProperty("queue");
        Assert.Equal(SteerLimits.QueueNext + 2, queue.GetProperty("queued_n").GetInt32());
        Assert.Equal(SteerLimits.QueueNext, queue.GetProperty("next").GetArrayLength());

        var bare = new DeskRig(output, deskRunner: false);
        bare.Turn();
        var status = bare.Status;
        Assert.Equal(JsonValueKind.Null, status.GetProperty("queue").ValueKind);
        Assert.Equal(JsonValueKind.Null, status.GetProperty("cursors").GetProperty("queue_version").ValueKind);
        Assert.Equal(CommandRegistry.Default.All.Where(s => s.Built).Select(s => s.Name), status.GetProperty("registry").GetProperty("built").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public void A_move_from_one_travel_place_into_another_is_one_place_event_naming_both()
    {
        var rig = new DeskRig(output);
        var holtburg = TravelRoutes.Default.PlaceOf("holtburg")!;
        var other = TravelRoutes.Default.Places.First(p => p.Key != holtburg.Key && p.Landblocks.Count > 0);
        rig.View.State.Self.Position = new CellFrame(((uint)holtburg.Landblocks[0] << 16) | 1u, new AcFrame(Somewhere, Quaternion.Identity));
        rig.Turn();
        rig.View.State.Self.Position = null; // a reconnect: no position for a while
        rig.Turn();
        rig.View.State.Self.Position = new CellFrame(((uint)other.Landblocks[0] << 16) | 1u, new AcFrame(Somewhere, Quaternion.Identity));
        rig.Turn();
        var places = rig.Events.Select(e => JsonDocument.Parse(e).RootElement).Where(e => e.GetProperty("kind").GetString() == "place").Select(e => e.GetProperty("text").GetString()).ToList();
        Assert.Equal([$"holtburg to {other.Key}"], places); // the frame with no position was no move
    }

    [Fact]
    [Trait("Tier", "Timing")] // m7-s2-sheet-cost: a wall-clock measure of the largest sheets; a busy machine stretches it (rerun alone, then report the numbers)
    public void The_largest_sheets_build_within_their_budget()
    {
        var rig = new DeskRig(output);
        for (var i = 0; i < ChatLog.Capacity; i++)
        {
            rig.View.State.Chat.Add(new ChatLine(rig.View.Clock.Now, ChatKind.Speech, 2, "A speaker", 0x50000002, "a line of chat of an ordinary length, said in town " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        for (var i = 0; i < ActionLog.Capacity; i++)
        {
            rig.View.ActionLog.Add(new ActionLogEntry(i, default, default, "an action's summary " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), new ActionOutcome(ActionOutcomeKind.Confirmed), rig.View.Clock.Now, rig.View.Clock.Now));
        }

        foreach (var (section, limit) in new[] { ("chat", Math.Min(ChatLog.Capacity, SteerLimits.SheetRowsMax)), ("actions", Math.Min(ActionLog.Capacity, SteerLimits.SheetRowsMax)), ("inventory", 0), ("quests", 0), ("nearby", SteerLimits.NearbyRowsMax) })
        {
            var times = new List<double>();
            var chars = 0;
            for (var i = 0; i < 30; i++)
            {
                var started = Stopwatch.GetTimestamp();
                chars = SteerPicture.Sheet(section, rig.View, rig.Timers, new SteerSheetArgs(rig.Orders, limit > 0 ? 0 : null, limit > 0 ? limit : null)).Length;
                times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }

            times.Sort();
            output.WriteLine($"sheet {section}: median {times[times.Count / 2]:0.###} ms, worst {times[^1]:0.###} ms, {chars} chars");
            Assert.True(times[times.Count / 2] < 2.0, $"the {section} sheet's median build took {times[times.Count / 2]:0.###} ms (design section 9: a sheet at most 2 ms)");
        }
    }

    private static Dictionary<string, long> Counters(DeskRig rig)
    {
        var sec = rig.Status.GetProperty("sec");
        return new[] { "inv", "eq", "spells", "bars", "buffs", "skills", "quests" }.ToDictionary(k => k, k => sec.GetProperty(k).GetInt64());
    }
}

using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using static Lifestone.Client.Tests.Session.Grounds.TwoStoreyGround;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The respawn schedule (M5 item 2 g6, D25, D46): a kill paired to its slot by wcid and cell, an unpaired kill named; a slot due at its death plus ITS generator's delay up to that generator's next tick, the phase learned
/// from the first create that brings a slot back and the due time one tick later while it is unknown; two generators with their own delays and ticks; a slot seen again stands; the queries allocate nothing. Over the
/// synthetic <see cref="TwoStoreyGround"/> and the den's and Tusker Temple's profiles.
/// </summary>
public sealed class RespawnScheduleTests
{
    [Fact]
    public void A_kill_pairs_with_a_standing_slot_of_its_wcid_in_its_cell_and_an_unpaired_kill_is_named()
    {
        var log = new RecordingLogSink();
        var s = new RespawnSchedule(Build(), log);

        Assert.Equal(1, s.Killed(Slave, T(2), 10)); // the first of the two slots in T(2)
        Assert.Equal(2, s.Killed(Slave, T(2), 11)); // then the second
        Assert.Equal(-1, s.Killed(Slave, T(2), 12)); // both dead: unpaired
        Assert.Equal(-1, s.Killed(Guard, T(1), 13)); // T(1) holds a Slave's slot, not a Guard's
        Assert.Equal(0, s.Killed(Slave, T(1), 14));

        Assert.Equal((3, 2), (s.Paired, s.Unpaired));
        Assert.False(s.IsStanding(0));
        Assert.Equal(2, log.Lines.Count(l => l.Contains("pairs with no standing slot", StringComparison.Ordinal)));
        Assert.Equal(6, s.HuntedCount); // the Ghost's slot is avoided
        Assert.Equal(3, s.StandingHunted); // 6 hunted less 3 dead
    }

    [Fact]
    public void A_kill_pairs_by_the_creatures_spawn_wherever_it_dies_and_the_slot_gets_its_due_time()
    {
        // 2-R1: three Slaves seen created in their slots' cells (T(2) holds two, T(1) one); the second of T(2)'s dies two rooms away, in a cell that holds no slot.
        var log = new RecordingLogSink();
        var s = new RespawnSchedule(Build(), log);
        Assert.Equal(-1, s.Created(Slave, T(2), 0, 100));
        Assert.Equal(-1, s.Created(Slave, T(2), 0, 101));
        Assert.Equal(-1, s.Created(Slave, T(1), 0, 102));
        Assert.Equal((1, 2, 0), (s.SlotOfGuid(100), s.SlotOfGuid(101), s.SlotOfGuid(102))); // in the profile's order, one creature a slot

        Assert.Equal(2, s.Killed(Slave, T(5), 50, 101)); // died in T(5): the death-cell rule would find no slot there
        Assert.False(s.IsStanding(2));
        Assert.Equal(50 + 600 + 60, s.DueAt(2)); // its due time, not "standing for good"
        Assert.Equal((1, 0, 1), (s.Paired, s.Unpaired, s.PairedBySpawn));
        Assert.Contains(log.Lines, l => l.Contains("paired by its spawn in 0x0A0A0102", StringComparison.Ordinal) && l.Contains("died away from the slot's cell", StringComparison.Ordinal));
        Assert.Equal(-1, s.SlotOfGuid(101)); // forgotten with its death

        // A creature that died in a neighbour cell holding another Slave's slot takes its own slot, not the neighbour's.
        Assert.Equal(0, s.Killed(Slave, T(2), 60, 102)); // 102 was T(1)'s, died in T(2), where slot 1 (creature 100's) stands
        Assert.True(s.IsStanding(1)); // 100's slot stands untouched
        Assert.Equal(1, s.Killed(Slave, T(2), 61, 100));
        Assert.Equal(3, s.StandingHunted); // the three Slaves' slots dead of the six hunted: the three Guards' stand
    }

    [Fact]
    public void A_guid_first_seen_elsewhere_falls_back_to_the_cell_it_died_in_named_and_never_takes_a_slot_another_creature_holds()
    {
        var log = new RecordingLogSink();
        var s = new RespawnSchedule(Build(), log);
        s.Created(Slave, T(2), 0, 100); // slot 1's creature
        s.Created(Slave, T(2), 0, 101); // slot 2's

        Assert.Equal(-1, s.Killed(Slave, T(2), 10, 999)); // 999 was never seen created in a slot's cell, and both slots of T(2) have a creature of their own
        Assert.Equal(0, s.Killed(Slave, T(1), 11, 998)); // T(1)'s slot has none remembered: the death-cell fallback
        Assert.Equal((1, 1, 1), (s.Paired, s.Unpaired, s.PairedByCell));
        Assert.Contains(log.Lines, l => l.Contains("paired by the cell it died in", StringComparison.Ordinal));
        Assert.Contains(log.Lines, l => l.Contains("pairs with no standing slot", StringComparison.Ordinal));
        Assert.Equal(1, s.SlotOfGuid(100));

        // With no guid at all the death-cell rule alone holds, and it too leaves a slot another creature holds alone.
        Assert.Equal(-1, s.Killed(Slave, T(2), 12));
        Assert.Equal(2, s.Unpaired);
    }

    [Fact]
    public void A_create_that_brings_a_dead_slot_back_remembers_its_new_creature_and_a_creature_seen_again_changes_nothing()
    {
        var s = new RespawnSchedule(Build(), NullLogSink.Instance);
        s.Created(Slave, T(1), 0, 100);
        Assert.Equal(0, s.Killed(Slave, T(1), 100, 100));
        Assert.Equal(0, s.Created(Slave, T(1), 715, 200)); // the respawn: slot 0 stands again, and 200 is its creature
        Assert.Equal(0, s.SlotOfGuid(200));
        Assert.Equal(-1, s.Created(Slave, T(1), 720, 200)); // seen again: nothing
        Assert.Equal(0, s.Killed(Slave, T(4), 800, 200)); // died away from the cell: the slot is dead again
        Assert.Equal(1435, s.DueAt(0), 6); // ready at 1400; the phase learned at 715 (55 s of 60) puts the next tick at 1435
    }

    [Fact]
    public void A_seed_remembers_each_creature_standing_in_a_slots_cell_so_its_kill_pairs_by_its_spawn_and_leaves_the_rest_to_the_named_fallback()
    {
        // F4: creatures already standing when the schedule is made were created before it existed. T(2) holds two Slave slots, T(1) one, L(1) a Guard's. 100, 101 and 103 stand in T(2) (the third has no slot left), 102 in T(1);
        // 104 (a Slave) stands in T(5), where no slot is; 105 (a Guard) stands in T(1), which holds a Slave's slot; 106 (a Ghost) stands in T(3), whose slot is not hunted but is a slot all the same (the seed follows the create's rule).
        var log = new RecordingLogSink();
        var s = new RespawnSchedule(Build(), log);
        (uint Wcid, uint Cell, uint Guid)[] known = [(Slave, T(2), 100), (Slave, T(2), 101), (Slave, T(1), 102), (Slave, T(2), 103), (Slave, T(5), 104), (Guard, T(1), 105), (Ghost, T(3), 106)];

        Assert.Equal(4, s.Seed(known, 0));

        Assert.Equal((1, 2, 0, -1, -1, -1, 3), (s.SlotOfGuid(100), s.SlotOfGuid(101), s.SlotOfGuid(102), s.SlotOfGuid(103), s.SlotOfGuid(104), s.SlotOfGuid(105), s.SlotOfGuid(106)));
        Assert.Equal(4, s.Seeded);
        Assert.Contains(log.Lines, l => l.Contains("7 of a slot's wcid, 0 remembered for their slots already, 4 created in a slot's cell", StringComparison.Ordinal));
        Assert.Equal(6, s.StandingHunted); // a seed kills nothing

        // A seeded creature's kill pairs by its spawn wherever it dies, and its slot gets its due time.
        Assert.Equal(2, s.Killed(Slave, T(5), 50, 101));
        Assert.Equal(50 + 600 + 60, s.DueAt(2));
        Assert.Equal((1, 1, 0), (s.Paired, s.PairedBySpawn, s.PairedByCell));
        Assert.Contains(log.Lines, l => l.Contains("paired by its spawn in 0x0A0A0102", StringComparison.Ordinal));

        // Creatures the seed did not remember keep the fallback, named, and it never takes a slot another creature holds.
        Assert.Equal(-1, s.Killed(Slave, T(2), 60, 103)); // T(2)'s slots: one held by 100, one dead: unpaired
        Assert.Equal(4, s.Killed(Guard, L(1), 61, 105)); // 105 stood in T(1), which has no Guard slot; it dies in L(1), whose Guard slot has no creature of its own
        Assert.Equal((2, 1, 1, 1), (s.Paired, s.PairedBySpawn, s.PairedByCell, s.Unpaired));
        Assert.Contains(log.Lines, l => l.Contains("paired by the cell it died in: its guid was not seen created in a slot's cell", StringComparison.Ordinal));
        Assert.Equal(0, s.Seed(known, 70)); // the same creatures offered again claim nothing: the held ones stay, the dead slot is not yet due
    }

    [Fact]
    public void The_due_time_is_one_tick_late_while_the_phase_is_unknown_and_on_the_generators_tick_once_seen()
    {
        var s = new RespawnSchedule(Build(), NullLogSink.Instance);

        Assert.Equal(1, s.Killed(Slave, T(2), 100));
        Assert.False(s.PhaseKnown(1));
        Assert.Equal(100 + 600 + 60, s.DueAt(1)); // phase unknown: death + delay + one tick

        // The generator's creates come at its ticks: one at 715 brings the slot back (inside 700..760) and teaches the phase, 715 mod 60 = 55.
        Assert.Equal(1, s.Created(Slave, T(2), 715));
        Assert.True(s.IsStanding(1));
        Assert.Equal(55, s.PhaseOf(Top), 6);

        Assert.Equal(1, s.Killed(Slave, T(2), 1000));
        Assert.Equal(1615, s.DueAt(1), 6); // ready at 1600; the ticks fall at 55 + 60 k: 1555, 1615
        Assert.Equal(0, s.Killed(Slave, T(1), 1555));
        Assert.Equal(2155, s.DueAt(0), 6); // ready at 2155, exactly on a tick
    }

    [Fact]
    public void Two_generators_keep_their_own_delays_ticks_and_phases()
    {
        var s = new RespawnSchedule(Build(), NullLogSink.Instance);

        Assert.Equal(0, s.Killed(Slave, T(1), 50));
        Assert.Equal(4, s.Killed(Guard, L(1), 50));
        Assert.Equal(50 + 600 + 60, s.DueAt(0)); // Top: 600 s and 60 s
        Assert.Equal(50 + 300 + 30, s.DueAt(4)); // Low: 300 s and 30 s

        Assert.Equal(4, s.Created(Guard, L(1), 362)); // Low's phase 362 mod 30 = 2
        Assert.Equal(2, s.PhaseOf(Low), 6);
        Assert.True(double.IsNaN(s.PhaseOf(Top))); // a create of the other generator teaches Top nothing
        Assert.Equal(50 + 600 + 60, s.DueAt(0));

        Assert.Equal(5, s.Killed(Guard, L(3), 400));
        Assert.Equal(722, s.DueAt(5), 6); // ready at 700; Low's ticks at 2 + 30 k: 692, 722
        Assert.Equal(0, s.EarliestDueOn(-1)); // 0 is due at 710, 5 at 722
        Assert.Equal(0, s.EarliestDueOn(0));
        Assert.Equal(5, s.EarliestDueOn(1));
    }

    [Fact]
    public void A_creature_seen_again_makes_its_slot_standing_but_not_before_its_delay_and_a_late_sighting_teaches_no_phase()
    {
        var s = new RespawnSchedule(Build(), NullLogSink.Instance);
        Assert.Equal(0, s.Killed(Slave, T(1), 100));

        Assert.Equal(-1, s.Created(Slave, T(1), 300)); // a Slave seen in T(1) before 700 is not this slot's (another creature came into sight)
        Assert.False(s.IsStanding(0));
        Assert.Equal(-1, s.Created(Slave, T(2), 800)); // another cell
        Assert.Equal(-1, s.Created(Guard, T(1), 800)); // another wcid

        Assert.Equal(0, s.Created(Slave, T(1), 900)); // past 700 + 60: the creature came into sight after its tick
        Assert.True(s.IsStanding(0));
        Assert.True(double.IsNaN(s.PhaseOf(Top))); // outside the window: no phase from it
        Assert.True(double.IsNaN(s.DueAt(0)));
        Assert.Equal(-1, s.Created(Slave, T(1), 901)); // a standing slot: a sighting changes nothing
    }

    [Fact]
    public void A_dead_slot_is_back_by_ACEs_rule_at_its_due_time_whether_or_not_its_create_was_seen()
    {
        // m6-respawn-ace-rule: ACE's generator creates every available slot at its tick, and sends the create only to a player whose view holds the cell; the schedule waited 60 s more (TODO(ground-respawn-unseen)).
        var log = new RecordingLogSink();
        var s = new RespawnSchedule(Build(), log);
        s.Killed(Slave, T(1), 100); // due 760 (phase unknown: the latest tick)
        var back = new List<uint>();

        Assert.Equal(0, s.Expire(760 + RespawnSchedule.CreateEarlySlackSeconds - 0.01, back)); // a create sent at the tick reaches her first when her view holds the cell
        Assert.False(s.IsStanding(0));
        Assert.Equal(1, s.Expire(760 + RespawnSchedule.CreateEarlySlackSeconds, back));
        Assert.True(s.IsStanding(0));
        Assert.Equal(1, s.Expired);
        Assert.Equal([T(1)], back);
        Assert.Contains(log.Lines, l => l.Contains("slot 0", StringComparison.Ordinal) && l.Contains("is back by ACE's rule", StringComparison.Ordinal) && l.Contains("m6-respawn-ace-rule", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, l => l.Contains("ground-respawn-unseen", StringComparison.Ordinal));

        // With the phase known, the due time is the tick itself: a kill at 1000 is ready at 1600 and back at the tick of 1615 (phase 55 of 60).
        Assert.Equal(1, s.Killed(Slave, T(2), 100));
        Assert.Equal(1, s.Created(Slave, T(2), 715)); // phase 55
        Assert.Equal(1, s.Killed(Slave, T(2), 1000));
        Assert.Equal(0, s.Expire(1615.5));
        Assert.Equal(1, s.Expire(1616));
        Assert.True(s.IsStanding(1));
    }

    [Fact]
    public void A_slot_whose_creature_lies_dead_in_the_table_is_not_seen_empty_so_its_kill_notice_pairs_by_its_spawn()
    {
        // m6-respawn-kill-race (run 11, 14:49:34.194-.199 UTC): the look took slot 44 as seen empty in the frame its creature 0x80003FFC died, and the kill notice 5 ms later paired with no slot (56 of the run's 66 unpaired kills).
        var log = new RecordingLogSink();
        var s = new RespawnSchedule(Build(), log);
        Assert.Equal(-1, s.Created(Slave, T(1), 0, 0x80003FFC)); // slot 0's creature
        var dying = GroundTourPurposeTests.Creature(0x80003FFC, Slave, T(4)); // it chased her three rooms off
        var table = GroundTourPurposeTests.Table(dying);
        HashSet<uint> view = [T(1)];
        Assert.Equal(0, s.Look(view, table, 10));
        Assert.Equal(0, s.Look(view, table, 12.5)); // alive elsewhere: its own creature
        dying.Health = 0f; // the blow lands; the kill notice is on its way
        Assert.Equal(0, s.Look(view, table, 13));
        Assert.False(s.IsSeenEmpty(0));
        Assert.True(s.IsStanding(0));

        Assert.Equal(0, s.Killed(Slave, T(4), 13, 0x80003FFC));
        Assert.Equal((1, 1, 0), (s.Paired, s.PairedBySpawn, s.Unpaired));
        Assert.DoesNotContain(log.Lines, l => l.Contains("pairs with no standing slot", StringComparison.Ordinal));

        // Destroyed with no kill told (a neighbour's notice), it leaves the table: the slot in view is then seen empty, as before.
        var other = new RespawnSchedule(Build(), NullLogSink.Instance);
        other.Created(Slave, T(1), 0, 0x80000E10);
        other.Look(view, new WorldObjectTable(), 20);
        Assert.Equal(1, other.Look(view, new WorldObjectTable(), 23));
        Assert.True(other.IsSeenEmpty(0));
    }

    [Fact]
    public void The_seed_and_a_kill_read_a_creatures_own_create_cell_not_the_cell_it_stands_in_now()
    {
        // m6-respawn-create-cell: run 11's seeds after a buff pass in the ground read "7 of a slot's wcid, 0 standing in a slot's cell": the creatures had chased her out of their cells. Their creates were in them.
        var log = new RecordingLogSink();
        var s = new RespawnSchedule(Build(), log);
        var chaser = CreatedIn(0x80000E20, Slave, T(1), standsIn: L(5), createdAt: 40);
        Assert.Equal(T(1), RespawnSchedule.CreateCellOf(chaser));

        Assert.Equal(1, s.Seed(GroundTourPurposeTests.Table(chaser), 100));
        Assert.Equal(0, s.SlotOfGuid(0x80000E20));
        Assert.Equal(0, s.Killed(Slave, L(5), 120, 0x80000E20)); // dies where it chased her: paired by its spawn
        Assert.Equal((1, 0), (s.PairedBySpawn, s.Unpaired));

        // A creature whose create no fight heard: its kill reads the create from the object table first (the tour's own table, from its looks).
        var tour = new GroundTour(Build(), Metres, log);
        var unheard = CreatedIn(0x80000E21, Slave, T(2), standsIn: L(4), createdAt: 50);
        tour.Look(L(4), GroundTourPurposeTests.Table(unheard), 60);
        tour.Killed(Slave, L(4), 61, 0x80000E21);
        Assert.Equal((1, 1, 0), (tour.Schedule.PairedBySpawn, tour.Schedule.LateCreates, tour.Schedule.Unpaired));
        Assert.False(tour.Schedule.IsStanding(1)); // T(2)'s first slot
        Assert.Contains(log.Lines, l => l.Contains("0x80000E21's create in 0x0A0A0102", StringComparison.Ordinal) && l.Contains("m6-respawn-create-cell", StringComparison.Ordinal));
    }

    /// <summary>A creature whose CreateObject placed it in <paramref name="created"/> and that stands in <paramref name="standsIn"/> now.</summary>
    internal static WorldObject CreatedIn(uint guid, uint wcid, uint created, uint standsIn, double createdAt)
    {
        var weenie = new WeenieDesc { Header = WeenieHeaderFlags.None, Name = "creature", WeenieClassId = wcid, IconId = 0x06000001, ItemType = 0x10, ObjectDescriptionFlags = 0x10 };
        var physics = new PhysicsDesc { Flags = PhysicsDescFlags.Position, State = PhysicsState.None, Position = new AcPosition(created, Vector3.Zero, Quaternion.Identity), Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1) };
        return new WorldObject(new CreateObjectMsg(guid, ModelData.Empty, physics, weenie), isSelf: false, createdAt: createdAt)
        {
            Position = new CellFrame(standsIn, new AcFrame(Vector3.Zero, Quaternion.Identity)),
        };
    }

    [Fact]
    public void A_feed_gap_longer_than_ACEs_unload_with_none_of_its_creatures_left_is_a_reload_every_slot_stands_and_the_phase_is_unknown()
    {
        // m6-respawn-reload (run 11): the trips home took 9.2-10.4 min; on the return the 15 Tusker Guards had new guids, and the creates fell at 21.4 s of the minute against 16.4-16.7 s before.
        var log = new RecordingLogSink();
        var tour = new GroundTour(Build(), Metres, log);
        var first = GroundTourPurposeTests.Creature(0x80000E30, Slave, T(1));
        tour.Seed(GroundTourPurposeTests.Table(first), 0);
        Assert.Equal(0, tour.Schedule.SlotOfGuid(0x80000E30));
        tour.Killed(Slave, T(2), 10);
        tour.Created(Slave, T(2), 10 + 600 + 15); // phase 25 of 60 (inside the slot's window)
        Assert.Equal(25, tour.Schedule.PhaseOf(Top), 6);
        tour.Killed(Guard, L(1), 700);
        Assert.False(tour.Schedule.IsStanding(4));

        // Away for a trip: the look comes back after more than 305 s, and none of the remembered creatures is in the table.
        tour.Look(Arrival, new WorldObjectTable(), 700 + RespawnSchedule.UnloadSeconds + 1);
        Assert.Equal(1, tour.Schedule.Reloads);
        Assert.True(tour.Schedule.IsStanding(4));
        Assert.Equal(-1, tour.Schedule.SlotOfGuid(0x80000E30));
        Assert.True(double.IsNaN(tour.Schedule.PhaseOf(Top)));
        Assert.Contains(log.Lines, l => l.Contains("taken as reloaded", StringComparison.Ordinal) && l.Contains("m6-respawn-reload", StringComparison.Ordinal));

        // A gap as long with a remembered creature still in the table is no reload (she stayed in the ground); nor is a shorter gap.
        var stayed = new GroundTour(Build(), Metres, NullLogSink.Instance);
        var near = GroundTourPurposeTests.Creature(0x80000E31, Slave, T(1));
        stayed.Seed(GroundTourPurposeTests.Table(near), 0);
        stayed.Killed(Guard, L(1), 1);
        stayed.Look(Arrival, GroundTourPurposeTests.Table(near), 400);
        Assert.Equal(0, stayed.Schedule.Reloads);
        Assert.Equal(0, stayed.Schedule.SlotOfGuid(0x80000E31));
        var brief = new GroundTour(Build(), Metres, NullLogSink.Instance);
        brief.Seed(new WorldObjectTable(), 0);
        brief.Killed(Guard, L(1), 1);
        brief.Seed(new WorldObjectTable(), RespawnSchedule.UnloadSeconds - 1);
        Assert.Equal(0, brief.Schedule.Reloads);
        Assert.False(brief.Schedule.IsStanding(4));
    }

    [Fact]
    public void The_queries_allocate_nothing()
    {
        var s = new RespawnSchedule(Build(), NullLogSink.Instance);
        s.Killed(Slave, T(1), 10);
        s.Killed(Guard, L(3), 20);
        var sink = 0.0;
        for (var i = 0; i < 2; i++)
        {
            sink += Query(s);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            sink += Query(s);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(sink > 0);

        static double Query(RespawnSchedule s)
        {
            var sum = 0.0;
            for (var i = 0; i < s.Count; i++)
            {
                sum += s.IsStanding(i) ? 1 : s.DueAt(i);
                sum += s.IsHunted(i) ? s.StoreyOf(i) : 0;
            }

            return sum + s.StandingOn(0) + s.StandingOn(1) + s.StandingHunted + s.EarliestDueOn(-1) + s.EarliestDueOn(1) + (s.PhaseKnown(0) ? 1 : 2);
        }
    }

    [Theory]
    [InlineData("black-spawn-den-aluvian", 78, 900, 60)]
    [InlineData("tusker-temple-fort-tethana", -1, 300, 60)]
    public void Any_dungeon_profiles_slots_are_scheduled_with_their_generators_delay(string key, int hunted, double delay, double tick)
    {
        var ground = GroundCatalog.Get(key);
        var s = new RespawnSchedule(ground, NullLogSink.Instance);
        Assert.Equal(ground.Respawn.Slots.Count, s.Count);
        if (hunted >= 0)
        {
            Assert.Equal(hunted, s.HuntedCount); // the den: 19 Slaves and 59 Guards in walkable cells (g2's count)
        }

        Assert.True(s.HuntedCount > 0);
        var first = Enumerable.Range(0, s.Count).First(s.IsHunted);
        var slot = s.Slot(first);
        Assert.Equal(first, s.Killed(slot.Wcid, slot.Cell, 1000));
        Assert.Equal(1000 + delay + tick, s.DueAt(first), 6);
        Assert.Equal(s.HuntedCount - 1, s.StandingHunted);
    }

    [Fact]
    public void A_slot_in_view_with_no_creature_of_its_own_after_the_settle_is_seen_empty_and_due_at_the_latest_at_the_moment_seen_plus_its_delay_and_tick()
    {
        // F5 (D47): TODO(ground-slot-dead-at-start) narrowed: a slot whose creature died before the schedule began is learned from what the player sees.
        var log = new RecordingLogSink();
        var s = new RespawnSchedule(Build(), log);
        var empty = new WorldObjectTable();
        HashSet<uint> view = [T(1), T(2)];

        Assert.Equal(0, s.Look(view, empty, 10)); // in view from 10
        Assert.Equal(0, s.Look(view, empty, 10 + RespawnSchedule.SeenEmptySettleSeconds - 0.1)); // not before the settle
        Assert.Equal(0, s.Look(new HashSet<uint> { T(0) }, empty, 11)); // out of view: the settle starts again
        Assert.Equal(0, s.Look(view, empty, 12));
        Assert.Equal(3, s.Look(view, empty, 12 + RespawnSchedule.SeenEmptySettleSeconds)); // T(1)'s and T(2)'s three Slave slots
        Assert.Equal(3, s.SeenEmpty);
        Assert.True(s.IsSeenEmpty(0) && !s.IsStanding(0));
        Assert.Equal(0, s.Look(view, empty, 30)); // learned once
        Assert.Equal(3, log.Lines.Count(l => l.Contains("is seen empty at", StringComparison.Ordinal)));
        Assert.Equal(14 + 600 + 60, s.DueAt(0), 6); // the phase unknown: the moment seen, the delay and one tick (the latest it can be)
        Assert.Equal(0, s.Look(view, empty, 31)); // nothing more
        Assert.False(s.IsSeenEmpty(3)); // the Ghost's slot is not hunted: never looked at

        // A create of its wcid in its cell before the moment seen plus the delay brings it back (its real death was earlier) and teaches no phase.
        Assert.Equal(0, s.Created(Slave, T(1), 40, 0x80000E01));
        Assert.True(s.IsStanding(0));
        Assert.False(s.IsSeenEmpty(0));
        Assert.True(double.IsNaN(s.PhaseOf(Top)));

        // Unseen, the seen-empty slot is back by ACE's rule at its latest due time, as a dead one is (m6-respawn-ace-rule).
        Assert.Equal(2, s.Expire(14 + 600 + 60 + RespawnSchedule.CreateEarlySlackSeconds));
        Assert.False(s.IsSeenEmpty(1));
    }

    [Fact]
    public void A_creature_of_its_own_keeps_a_slot_in_view_standing_and_with_the_phase_known_the_seen_empty_due_time_is_rounded_to_the_tick()
    {
        var s = new RespawnSchedule(Build(), NullLogSink.Instance);
        var slave = GroundTourPurposeTests.Creature(0x80000E02, Slave, T(2));
        var dead = GroundTourPurposeTests.Creature(0x80000E03, Slave, T(2));
        dead.Health = 0f;
        var table = GroundTourPurposeTests.Table(slave, dead);
        HashSet<uint> view = [T(1), T(2)];

        s.Look(view, table, 0);
        Assert.Equal(2, s.Look(view, table, 5)); // T(1)'s slot and one of T(2)'s: the living Slave in T(2) is claimed for the other (the seed's rule), the dead one counts for none
        Assert.Equal(1, s.SlotOfGuid(0x80000E02));
        Assert.True(s.IsStanding(1));
        Assert.True(s.IsSeenEmpty(0) && s.IsSeenEmpty(2));
        Assert.Equal(-1, s.SlotOfGuid(0x80000E03));

        // The Slave walks off (it chases the player) but lives: its slot is still its own, whatever cell it stands in.
        slave.Position = new Lifestone.Data.World.CellFrame(L(1), slave.Position!.Value.Frame);
        Assert.Equal(0, s.Look(view, table, 30));
        Assert.True(s.IsStanding(1));

        // With the Top generator's phase learned (a create inside a killed slot's window), a seen-empty slot's latest due time is the next tick after the moment seen plus the delay.
        var other = new RespawnSchedule(Build(), NullLogSink.Instance);
        other.Killed(Slave, T(1), 0);
        other.Created(Slave, T(1), 630); // phase 30 of 60
        Assert.Equal(30, other.PhaseOf(Top), 6);
        other.Look(new HashSet<uint> { T(2) }, new WorldObjectTable(), 98);
        other.Look(new HashSet<uint> { T(2) }, new WorldObjectTable(), 100);
        Assert.True(other.IsSeenEmpty(1));
        Assert.Equal(750, other.DueAt(1), 6); // 100 + 600 = 700, up to the tick at 30 + 12 x 60 = 750 (at most one tick past it)
    }
}

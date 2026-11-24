using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 sprint (<c>m6-session-top-up</c>, docs/session.md section 191; section 149's open item, run 7): her measured use survives a relaunch in the checkpoint (as the bind's proof does, <see cref="AutopilotCheckpoint.ReadBindProof"/>),
/// and the session's first audit tops up what would not last: with no measure, to each line's keep; with one, to its line and 75 minutes of that use, at most its keep. Run 7 (<c>cache/m6/sprint/run7/step3-levelup.log</c>,
/// 2026-11-20 UTC) started at home with 665 of 850 Prismatic Tapers, its audit called nothing at 17:51:59.885, and its taper trip came 36.6 minutes in. Over the scripted ACE of <see cref="AutopilotRig"/> on the den, whose taper
/// line is keep 1000, trip_under 200 and stop_under 12 (clear count 600): the pack starts at 700, over both lines.
/// </summary>
public sealed class AutopilotSupplyUseTests(ITestOutputHelper output)
{
    private const string Character = "BSD Mage";
    private const uint Taper = GearKit.PrismaticTaperWcid;

    private static void Proven(JourneyContext c, string key)
    {
        c.Facts.LifestoneTied = true;
        c.Facts.SetPortalTie(key, PortalTie.Tied);
    }

    private static AutopilotCheckpoint Stored(MemoryCheckpointStore store) =>
        AutopilotCheckpoint.Parse(store.Json!, Character, out var why) ?? throw new InvalidOperationException("the stored checkpoint does not parse: " + why);

    private static MemoryCheckpointStore FileWith(uint guid, SupplyUse use) => new()
    {
        Json = new AutopilotCheckpoint { Character = Character, CharacterGuid = guid, Ground = Den, State = "stopped", Completed = true, Stop = "request:stop-file", SupplyUse = CheckpointSupplyUse.From(use) }.ToJson(),
    };

    private ApWorld Run7Shape() => new(Den, output, held: l => l.Wcid == Taper ? 700 : l.Keep) { Prime = c => Proven(c, Den) };

    private static void RunToTheFightAndStop(ApWorld w, AutopilotScenario autopilot)
    {
        w.Run(autopilot, a => a.State == AutopilotState.Fight);
        autopilot.RequestStop("test");
        w.Run(autopilot);
    }

    [Fact]
    public void M6_sprint_the_checkpoint_gives_her_use_back_to_the_same_guid_only_and_says_why_otherwise()
    {
        var use = new SupplyUse(Den, 53, 228.3, new Dictionary<uint, int> { [Taper] = 1700, [690] = 16 }, 10);
        var store = FileWith(0x50000001, use);

        var read = AutopilotCheckpoint.ReadSupplyUse(store, Character, 0x50000001, out var why);
        Assert.Equal((Den, 53, 228.3, 10, 1700, 16), (read!.Ground, read.Level, read.Minutes, read.Visits, read.UseOf(Taper), read.UseOf(690)));
        Assert.StartsWith("the checkpoint of character 0x50000001 (written in the stopped state, stop=request:stop-file)", why, StringComparison.Ordinal);

        Assert.Null(AutopilotCheckpoint.ReadSupplyUse(store, Character, 0x50000002, out why)); // a character re-created under the same name
        Assert.Contains("another character's", why, StringComparison.Ordinal);
        Assert.Null(AutopilotCheckpoint.ReadSupplyUse(new MemoryCheckpointStore(), Character, 0x50000001, out why));
        Assert.StartsWith("no checkpoint file is there", why, StringComparison.Ordinal);
        var older = new MemoryCheckpointStore { Json = new AutopilotCheckpoint { Character = Character, CharacterGuid = 0x50000001 }.ToJson() }; // a file written before the record was kept
        Assert.Null(AutopilotCheckpoint.ReadSupplyUse(older, Character, 0x50000001, out why));
        Assert.StartsWith("the checkpoint holds no measure of her use", why, StringComparison.Ordinal);
        Assert.Null(AutopilotCheckpoint.ReadSupplyUse(FileWith(0x50000001, use with { Minutes = 0 }), Character, 0x50000001, out why));
        Assert.StartsWith("the checkpoint's measure of her use names no ground, no minutes", why, StringComparison.Ordinal);
    }

    [Fact]
    public void M6_sprint_run7s_start_with_no_measure_carried_tops_up_from_home_first_and_checks_it_after()
    {
        var w = Run7Shape();
        w.OwnKit();
        var autopilot = w.Autopilot(new AutopilotOptions(), new MemoryCheckpointStore());
        RunToTheFightAndStop(w, autopilot);

        Assert.Equal("logistics", Kinds(w)[0]);
        Assert.Equal(JourneyPlans.TripTopUp, w.Factory.Made[0].Arguments[JourneyPlans.TripArgument]);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot supplies: no measure of her use is carried: no checkpoint file is there", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l == "autopilot audit supplies: check before: the session's first audit (m6-session-top-up): no measure of her use is carried (a first session, a checkpoint written before the record, or no visit measured yet): each line's keep is the target; under the target: Prismatic Taper 700<1000 (its keep: no measure of her use); fix=a trip first (below), unless the counters' own trip is due");
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot audit supplies: short of the session's start target: Prismatic Taper 700<1000; fix=a trip to Holtburg first (trigger=session-top-up", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("trigger=session-top-up", StringComparison.Ordinal) && l.Contains("logistics", StringComparison.Ordinal) && !l.StartsWith("autopilot audit", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot audit supplies: check after the top-up's trip: Prismatic Taper 700 -> 1000 (target 1000); fix=none", StringComparison.Ordinal));
        Assert.Equal(1, autopilot.Audits);
        Assert.Contains(" kit=ok ", autopilot.LastAudit, StringComparison.Ordinal);
        Assert.Equal(1, w.Lines.Count(l => l.StartsWith("autopilot audit supplies: check before:", StringComparison.Ordinal))); // the session's first audit reads it once, also on its pass after the trip
    }

    [Fact]
    public void M6_sprint_with_a_light_use_carried_the_audit_makes_no_trip_and_the_checkpoint_carries_the_record_on()
    {
        var w = Run7Shape();
        w.OwnKit();
        var guid = w.Trip.Vendor.State.Self.Guid;
        var light = new SupplyUse(Den, 53, 228.3, new Dictionary<uint, int> { [Taper] = 1500 }, 10); // a mean visit: 150 in 22.83 min; 200 + ceil(150 x 75 / 22.83) = 200 + 493 = 693, under the 700 held
        Assert.Equal(693, PackBudgetRule.NeedOf(200, 1000, 150, 22.83));
        var store = FileWith(guid, light);
        var autopilot = w.Autopilot(new AutopilotOptions(), store);
        RunToTheFightAndStop(w, autopilot);

        Assert.NotEqual("logistics", Kinds(w)[0]);
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot supplies: her use carried from the checkpoint of character 0x{guid:X8}", StringComparison.Ordinal) && l.Contains("on black-spawn-den-aluvian over 228.3 min (10 visit(s), level 53 at the last): used 20631 x1500", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot audit supplies: check before: the session's first audit (m6-session-top-up): her use carried from an earlier session's visits on black-spawn-den-aluvian", StringComparison.Ordinal) && l.EndsWith("every restockable line at or over its target; fix=none", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot audit supplies: short of", StringComparison.Ordinal));

        // the checkpoint written at the stop still holds the carried record (no visit of this session measured one), so the session after it reads it too
        var saved = Stored(store).SupplyUse!;
        Assert.Equal((Den, 228.3, 1500), (saved.Ground, saved.Minutes, saved.Use.Single(u => u.Wcid == Taper).Used));

        // a heavier use measured on the same ground: 170 a mean visit, 200 + ceil(170 x 75 / 22.83) = 759, over the 700 held: the top-up trip
        var heavy = Run7Shape();
        heavy.OwnKit();
        var again = heavy.Autopilot(new AutopilotOptions(), FileWith(heavy.Trip.Vendor.State.Self.Guid, light with { Use = new Dictionary<uint, int> { [Taper] = 1700 } }));
        RunToTheFightAndStop(heavy, again);
        Assert.Equal(JourneyPlans.TripTopUp, heavy.Factory.Made[0].Arguments[JourneyPlans.TripArgument]);
        Assert.Contains(heavy.Lines, l => l.StartsWith("autopilot audit supplies: short of the session's start target: Prismatic Taper 700<759", StringComparison.Ordinal));
    }

    [Fact]
    public void M6_sprint_the_sessions_own_measure_is_what_the_checkpoint_writes()
    {
        var w = new ApWorld(Den, output) { Prime = c => Proven(c, Den) };
        w.OwnKit();
        var memory = PackRoomMemory.For(w.Trip.Vendor.State);
        memory.Visited(0, new Dictionary<uint, int> { [Taper] = 1000 }, new Dictionary<uint, int>(), Den);
        memory.NoteUse(Den, 54, memory.Measure(20 * 60, [Taper], _ => 850)!); // 150 in 20 minutes
        var store = FileWith(w.Trip.Vendor.State.Self.Guid, new SupplyUse(Den, 53, 228.3, new Dictionary<uint, int> { [Taper] = 1500 }, 10));
        var autopilot = w.Autopilot(new AutopilotOptions(), store);
        RunToTheFightAndStop(w, autopilot);

        var saved = Stored(store).SupplyUse!;
        Assert.Equal((Den, 54, 20.0, 1, 150), (saved.Ground, saved.Level, saved.Minutes, saved.Visits, saved.Use.Single(u => u.Wcid == Taper).Used));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot audit supplies: check before:", StringComparison.Ordinal)); // a session with a visit of its own: its counters and its budget read her supplies
    }
}

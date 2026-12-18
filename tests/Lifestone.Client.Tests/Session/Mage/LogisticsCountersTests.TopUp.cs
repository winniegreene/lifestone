using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-session-top-up</c>, docs/session.md section 191; section 149's open item): the session's first audit reads how long her stock lasts. Run 7 (<c>cache/m6/sprint/run7/step3-levelup.log</c>, 2026-11-20 UTC, the
/// Tusker Quarters) started at home with 665 Prismatic Tapers of the keep 850, over the trip line 300 and the clear count 576; its audit at 17:51:59.885 read every line at or over its lines and its taper trip came 36.6 minutes in
/// (18:28:33.381, <c>Prismatic Taper: 279 held, under its trip line 300</c>). Run 6, the session before it, measured 1,700 tapers in 228.3 minutes over its ten visits on the Quarters (<c>run6/one-window.log</c>, the
/// <c>pack budget: measured:</c> lines of 13:55:01 to 17:48:21 UTC, 2026-11-20).
/// </summary>
public sealed partial class LogisticsCountersTests
{
    private const uint Taper = GearKit.PrismaticTaperWcid;

    /// <summary>Run 6's measure on the Quarters, summed (the class's lines): 1,700 tapers in 228.3 minutes, ten visits, level 53.</summary>
    private static SupplyUse RunSixOnTheQuarters() => new(Quarters, 53, 228.3, new Dictionary<uint, int> { [Taper] = 1700 }, 10);

    /// <summary>Run 7's start: the Quarters' stock at its keeps, the tapers at 665; the counters checked, as the audit's kit check leaves them.</summary>
    private static (LogisticsCounters Counters, Pack Pack) RunSeven()
    {
        var ground = Ground(Quarters);
        var pack = new Pack(With(ground, Taper, 665), burden: 100);
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        _ = counters.Check(pack.State);
        return (counters, pack);
    }

    [Fact]
    public void M6_sprint_run7_the_counters_alone_call_nothing_at_665_of_850_and_the_first_audit_with_no_measure_tops_up_to_the_keep()
    {
        var ground = Ground(Quarters);
        var line = ground.Supplies.Stock.Single(l => l.Wcid == Taper);
        Assert.Equal((850, 25, 25, 438), (line.Keep, line.TripUnder, line.StopUnder, LogisticsCounters.ClearOf(line))); // the profile's keep and her trip line
        var (counters, pack) = RunSeven();

        var kit = StartupAudit.ReadKit(pack.State, ground, counters);
        Assert.False(kit.TripDue); // the fault: 665 is over the trip line, and nothing else reads how long it lasts

        var memory = PackRoomMemory.For(pack.State);
        var read = SupplyTopUp.Read(counters, memory, Quarters);
        Assert.True(read.Applies);
        Assert.StartsWith("no measure of her use is carried", read.Source, StringComparison.Ordinal);
        var taper = Assert.Single(read.Short);
        Assert.Equal((Taper, 665, 850), (taper.Line.Wcid, taper.Held, taper.Target));
        Assert.Equal("Prismatic Taper 665<850 (its keep: no measure of her use)", taper.Text);

        var again = SupplyTopUp.Read(counters, memory, Quarters); // the session's first audit only
        Assert.False(again.Applies);
        Assert.Empty(again.Short);
    }

    [Fact]
    public void M6_sprint_with_run6s_use_carried_the_target_is_the_line_and_75_minutes_of_it_at_most_the_keep_and_a_light_use_calls_nothing()
    {
        // one mean visit of the record: 230 tapers in 22.83 min; 25 + ceil(230 x 75 / 22.83) = 25 + 756 = 781, under the keep 850 and over the 665 held; a keep of 700 would be the target (the pack's limit)
        Assert.Equal(781, PackBudgetRule.NeedOf(25, 850, 230, 22.83));
        Assert.Equal(700, PackBudgetRule.NeedOf(25, 700, 230, 22.83));

        var (counters, pack) = RunSeven();
        var memory = PackRoomMemory.For(pack.State);
        memory.Carry(RunSixOnTheQuarters() with { Use = new Dictionary<uint, int> { [Taper] = 2300 } });
        var read = SupplyTopUp.Read(counters, memory, Quarters);
        Assert.StartsWith("her use carried from an earlier session's visits on tusker-quarters over 228.3 min (10 visit(s), level 53 at the last): used 20631 x2300", read.Source, StringComparison.Ordinal);
        var taper = Assert.Single(read.Short);
        Assert.Equal((665, 781), (taper.Held, taper.Target));
        Assert.Equal("its line 25 and 75 min of her use, 2300 in 228.3 min, at most its keep 850", taper.Why);

        // a light use: 10 a mean visit of 22.83 min, 25 + ceil(10 x 75 / 22.83) = 58, under the 665 held: no top-up
        var (lightCounters, lightPack) = RunSeven();
        var light = PackRoomMemory.For(lightPack.State);
        light.Carry(new SupplyUse(Quarters, 53, 228.3, new Dictionary<uint, int> { [Taper] = 100 }, 10));
        var lightRead = SupplyTopUp.Read(lightCounters, light, Quarters);
        Assert.True(lightRead.Applies);
        Assert.Empty(lightRead.Short);
    }

    [Fact]
    public void M6_sprint_a_use_measured_on_another_ground_or_a_session_with_its_own_visit_reads_no_carried_target()
    {
        var (counters, pack) = RunSeven();
        var memory = PackRoomMemory.For(pack.State);
        memory.Carry(RunSixOnTheQuarters() with { Ground = "tusker-barracks" });
        var read = SupplyTopUp.Read(counters, memory, Quarters);
        Assert.Equal("her use was measured on tusker-barracks, not tusker-quarters: no measure of this ground, so each line's keep is the target", read.Source);
        Assert.Equal(850, Assert.Single(read.Short).Target);

        var (visitedCounters, visitedPack) = RunSeven();
        var visited = PackRoomMemory.For(visitedPack.State);
        visited.Visited(0, new Dictionary<uint, int>(), new Dictionary<uint, int>(), Quarters);
        var none = SupplyTopUp.Read(visitedCounters, visited, Quarters);
        Assert.False(none.Applies); // the session's own visit: its counters and its budget read her supplies
        Assert.Empty(none.Short);
    }

    [Fact]
    public void M6_sprint_a_visits_use_counts_only_for_a_stretch_on_its_ground_and_is_summed_on_that_ground()
    {
        var memory = new PackRoomMemoryHarness().Memory;
        Assert.Null(memory.UseRecord);

        memory.Visited(0, new Dictionary<uint, int> { [Taper] = 850 }, new Dictionary<uint, int>(), Quarters);
        var first = memory.Measure(25.5 * 60, [Taper], _ => 708)!; // run 6's 13:55:01 visit: 142 in 25.5 min
        Assert.StartsWith("pack budget: her use on this ground, the record the checkpoint carries (m6-session-top-up): on tusker-quarters over 25.5 min (1 visit(s), level 53 at the last): used 20631 x142", memory.NoteUse(Quarters, 53, first), StringComparison.Ordinal);

        memory.Visited(25.5 * 60, new Dictionary<uint, int> { [Taper] = 850 }, new Dictionary<uint, int>(), Quarters);
        var second = memory.Measure((25.5 + 16.3) * 60, [Taper], _ => 724)!; // its 14:17:12 visit: 126 in 16.3 min
        memory.NoteUse(Quarters, 53, second);
        Assert.Equal((Quarters, 2, 268), (memory.UseRecord!.Ground, memory.UseRecord.Visits, memory.UseRecord.UseOf(Taper)));
        Assert.Equal(41.8, memory.UseRecord.Minutes, 6);

        // a trip's second resupply over the next rung's ground (section 149) measures seconds from the first one's end on the old ground: not a stretch on the new one
        memory.Visited(50 * 60, new Dictionary<uint, int> { [Taper] = 850 }, new Dictionary<uint, int>(), Quarters);
        var next = memory.Measure((50 * 60) + 20, [Taper], _ => 850)!;
        Assert.Contains("not a stretch on this ground", memory.NoteUse("tusker-barracks", 53, next), StringComparison.Ordinal);
        Assert.Equal(Quarters, memory.UseRecord.Ground);

        // a stretch on another ground starts the record again; a carried record never stands over the session's own
        memory.Carry(RunSixOnTheQuarters());
        memory.Visited(60 * 60, new Dictionary<uint, int> { [Taper] = 850 }, new Dictionary<uint, int>(), "tusker-barracks");
        memory.NoteUse("tusker-barracks", 54, memory.Measure(80 * 60, [Taper], _ => 700)!);
        Assert.Equal(("tusker-barracks", 1, 150), (memory.UseRecord!.Ground, memory.UseRecord.Visits, memory.UseRecord.UseOf(Taper)));
        Assert.Equal(Quarters, memory.Carried!.Ground);
    }

    /// <summary>A session's pack memory on a state of its own.</summary>
    private sealed class PackRoomMemoryHarness
    {
        private readonly Pack _pack = new([], describe: false);

        public PackRoomMemory Memory => PackRoomMemory.For(_pack.State);
    }
}

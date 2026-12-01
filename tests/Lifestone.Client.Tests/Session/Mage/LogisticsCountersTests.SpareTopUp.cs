using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-spare-burn</c> with <c>m6-session-top-up</c>, docs/session.md sections 194 and 191): a spare's keep in the counters stands one burn over its line, a margin the trips that happen buy so a single burn never calls a
/// trip; the session's first audit tops up only what is short of a need. The Quarters' spares are all account-only, which she never buys (docs/autopilot-rules.md, "Components: Prismatic Tapers and scarabs only"), so the rig is
/// the Quarters with its Copper Scarab line given the spares' shape (keep 2, trip 2, stop 2, as the Orange Taper's in the profile): held at 2 with no use measured it is no top-up, though the counters' keep
/// reads 3 (merged with section 191, the margin read short on every spare and the first audit forced a trip for them: "Grey Taper 2&lt;3, Hawthorn 2&lt;3, ...", the rigs of AutopilotHourLoadTests and LadderErrandTests); burned on
/// the carried record, its target is its line plus 75 minutes of that use.
/// </summary>
public sealed partial class LogisticsCountersTests
{
    /// <summary>The Quarters with its Copper Scarab line a spare (keep 2, trip 2, stop 2), every line at its keep and the tapers at 665; the counters checked, as <see cref="RunSeven"/>.</summary>
    private static (LogisticsCounters Counters, Pack Pack) RunSevenWithACopperSpare()
    {
        var quarters = Ground(Quarters);
        var ground = quarters with { Supplies = quarters.Supplies with { Stock = [.. quarters.Supplies.Stock.Select(l => l.Wcid == CopperScarab ? l with { Keep = 2, TripUnder = 2, StopUnder = 2 } : l)] } };
        var pack = new Pack(With(ground, Taper, 665), burden: 100);
        var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        _ = counters.Check(pack.State);
        return (counters, pack);
    }

    [Fact]
    public void M6_sprint_a_spares_one_burn_margin_is_no_top_up_and_a_spare_she_burned_tops_up_to_its_line_and_75_minutes_of_that_use()
    {
        var (counters, pack) = RunSevenWithACopperSpare();
        var index = Enumerable.Range(0, counters.LineCount).Single(i => counters.LineAt(i).Wcid == CopperScarab);
        Assert.True(counters.IsSpareAt(index));
        Assert.Equal((2, 3), (counters.ProfileLineAt(index).Keep, counters.LineAt(index).Keep)); // the profile's keep, and the counters' one burn over the line
        Assert.Equal(2, counters.HeldOf(index));

        var read = SupplyTopUp.Read(counters, PackRoomMemory.For(pack.State), Quarters);
        Assert.DoesNotContain(read.Short, l => l.Line.Wcid == CopperScarab); // no measure: the margin is no need
        Assert.Equal([Taper], read.Short.Select(l => l.Line.Wcid)); // the taper alone, as section 191 reads it

        // 30 burned in 228.3 min over ten visits: the spare keep 2 + ceil(30 x 75 / 228.3) = 12, and one mean visit's need 2 + ceil(3 x 75 / 22.83) = 12
        var (burnedCounters, burnedPack) = RunSevenWithACopperSpare();
        var memory = PackRoomMemory.For(burnedPack.State);
        memory.Carry(new SupplyUse(Quarters, 53, 228.3, new Dictionary<uint, int> { [Taper] = 1700, [CopperScarab] = 30 }, 10));
        var burned = SupplyTopUp.Read(burnedCounters, memory, Quarters);
        var copper = Assert.Single(burned.Short, l => l.Line.Wcid == CopperScarab);
        Assert.Equal((2, 12), (copper.Held, copper.Target));
        Assert.Equal(12, LogisticsCounters.SpareKeep(burnedCounters.ProfileLineAt(index), 30, 228.3));
    }
}

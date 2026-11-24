using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-spare-burn</c> with <c>m6-session-top-up</c>, docs/session.md sections 194 and 191): a spare's keep in the counters stands one burn over its line, a margin the trips that happen buy so a single burn never calls a
/// trip; the session's first audit tops up only what is short of a need. On the Quarters the Orange Taper is a spare (keep 2, trip 2, stop 2 in the profile): held at 2 with no use measured it is no top-up, though the counters' keep
/// reads 3 (merged with section 191, the margin read short on every spare and the first audit forced a trip for them: "Grey Taper 2&lt;3, Hawthorn 2&lt;3, ...", the rigs of AutopilotHourLoadTests and LadderErrandTests); burned on
/// the carried record, its target is its line plus 75 minutes of that use.
/// </summary>
public sealed partial class LogisticsCountersTests
{
    private const uint OrangeTaper = 1648;

    [Fact]
    public void M6_sprint_a_spares_one_burn_margin_is_no_top_up_and_a_spare_she_burned_tops_up_to_its_line_and_75_minutes_of_that_use()
    {
        var (counters, pack) = RunSeven();
        var index = Enumerable.Range(0, counters.LineCount).Single(i => counters.LineAt(i).Wcid == OrangeTaper);
        Assert.True(counters.IsSpareAt(index));
        Assert.Equal((2, 3), (counters.ProfileLineAt(index).Keep, counters.LineAt(index).Keep)); // the profile's keep, and the counters' one burn over the line
        Assert.Equal(2, counters.HeldOf(index));

        var read = SupplyTopUp.Read(counters, PackRoomMemory.For(pack.State), Quarters);
        Assert.DoesNotContain(read.Short, l => l.Line.Wcid == OrangeTaper); // no measure: the margin is no need
        Assert.Equal([Taper], read.Short.Select(l => l.Line.Wcid)); // the taper alone, as section 191 reads it

        // 30 burned in 228.3 min over ten visits: the spare keep 2 + ceil(30 x 75 / 228.3) = 12, and one mean visit's need 2 + ceil(3 x 75 / 22.83) = 12
        var (burnedCounters, burnedPack) = RunSeven();
        var memory = PackRoomMemory.For(burnedPack.State);
        memory.Carry(new SupplyUse(Quarters, 53, 228.3, new Dictionary<uint, int> { [Taper] = 1700, [OrangeTaper] = 30 }, 10));
        var burned = SupplyTopUp.Read(burnedCounters, memory, Quarters);
        var orange = Assert.Single(burned.Short, l => l.Line.Wcid == OrangeTaper);
        Assert.Equal((2, 12), (orange.Held, orange.Target));
        Assert.Equal(12, LogisticsCounters.SpareKeep(burnedCounters.ProfileLineAt(index), 30, 228.3));
    }
}

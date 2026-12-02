using Lifestone.Client.Session.Mage;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The supply fit under the burden line (<see cref="StockFitRule.Plan"/>, docs/session.md sections 219 and 220): every line at its keep when that fits; else each cut line still one over its trip line, with what room is left
/// given out; over the line even at the trip lines, named. A fit of the state it leaves gives the same targets, so Dora's build and the run's start under <c>restock = grant</c> agree. Pure.
/// </summary>
public sealed class StockFitTests
{
    private const int Capacity = 10000, Percent = 90; // a line of 9,000

    /// <summary>The tapers (keep 1000 over the line 300) and a scarab line (keep 20 over 10) at the burdens of <see cref="GearKit"/>, and a ware of unknown burden.</summary>
    private static StockFitLine[] Lines(int tapers = 0, int copper = 0, int unknown = 0) =>
    [
        new(GearKit.PrismaticTaperWcid, "Prismatic Taper", tapers, 1000, 300, GearKit.PrismaticTaperBurden),
        new(686, "Copper Scarab", copper, 20, 10, GearKit.ComponentBurden),
        new(1, "Unknown", unknown, 5, 0, 0),
    ];

    public static TheoryData<string, long, int, StockFitVerdict, int[]> Table => new()
    {
        { "room for every keep", 1000, 0, StockFitVerdict.Within, [1000, 20, 5] },
        // room 5,000; at the trip lines 301 x 6 + 11 x 4 = 1,850; at the keeps 6,080; scale 3,150 / 4,230; 821 and 17 weigh 4,994, and the 6 left buy one more taper
        { "cut toward the trip lines, the rest given out", 4000, 0, StockFitVerdict.Cut, [822, 17, 5] },
        { "over the line even at the trip lines", 8000, 0, StockFitVerdict.Over, [301, 11, 5] },
        { "a line held over its keep weighs as held", 1000, 1200, StockFitVerdict.Within, [1200, 20, 5] },
        // room 7,260; the tapers held at 1,200 weigh 7,200, so only the scarabs are cut: 11 + 4 of their 9 over the line
        { "a line held over its keep is never cut", 1740, 1200, StockFitVerdict.Cut, [1200, 15, 5] },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void The_supplies_fit_under_the_line_each_cut_line_clear_of_its_trip_line(string name, long fixedBurden, int tapersHeld, StockFitVerdict verdict, int[] targets)
    {
        var lines = Lines(tapersHeld);
        var fit = StockFitRule.Plan(Capacity, Percent, fixedBurden + ((long)tapersHeld * GearKit.PrismaticTaperBurden), lines);

        Assert.True(verdict == fit.Verdict, name);
        Assert.Equal(targets, fit.Targets);
        Assert.Equal(9000, fit.Line);
        Assert.Equal(fixedBurden, fit.Fixed);
        Assert.Equal(verdict == StockFitVerdict.Over, fit.Planned > fit.Line);
        Assert.All(lines.Select((l, i) => (l, t: fit.Targets[i])), x => Assert.InRange(x.t, x.l.Unit > 0 ? x.l.Least : x.l.Top, x.l.Top));
        if (verdict == StockFitVerdict.Cut)
        {
            Assert.All(lines.Select((l, i) => (l, t: fit.Targets[i])).Where(x => x.l.Unit > 0 && x.t < x.l.Top), x => Assert.True(fit.Line - fit.Planned < x.l.Unit, $"{x.l.Name} could take one more")); // nothing that fits is left out
        }
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(4000)]
    [InlineData(6500)]
    [InlineData(8000)]
    public void A_fit_of_the_pack_it_leaves_gives_the_same_targets(long fixedBurden)
    {
        var first = StockFitRule.Plan(Capacity, Percent, fixedBurden, Lines());
        var granted = Lines(first.Targets[0], first.Targets[1]);
        var again = StockFitRule.Plan(Capacity, Percent, fixedBurden + ((long)first.Targets[0] * GearKit.PrismaticTaperBurden) + ((long)first.Targets[1] * GearKit.ComponentBurden), granted);

        Assert.Equal(first.Targets, again.Targets);
        Assert.Equal(first.Planned, again.Planned);
    }

    [Fact]
    public void The_cut_lines_are_named_for_the_log()
    {
        var fit = StockFitRule.Plan(Capacity, Percent, 4000, Lines());
        Assert.Equal(["Prismatic Taper (20631) 1000 -> 822 (held 0, its line 300, burden 6 each)", "Copper Scarab (686) 20 -> 17 (held 0, its line 10, burden 4 each)"], fit.CutLines());
        Assert.Equal(822, fit.TargetOf(GearKit.PrismaticTaperWcid));
        Assert.Null(fit.TargetOf(688));
        Assert.StartsWith("supply fit (Cut): capacity 10000, the burden line 90% = 9000, held outside the supplies 4000;", fit.Summary(), StringComparison.Ordinal);
    }
}

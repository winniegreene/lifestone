using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 14 pack rules (components): the account formula's stock lines (the abode's keep-2 tapers, herb, powder, potion and talisman before M6 D148 removed them; the Blue Taper's is added back here) are suspended: no stop, no trip, no buy, so the sale may sell what is held. A lost focus does not
/// bring them back (docs/autopilot-rules.md, "Components: Prismatic Tapers and scarabs only").
/// </summary>
public sealed partial class LogisticsCountersTests
{
    private static HuntingGround BlueTaperAbode() => WithAccountLine("tusker-abode", BlueTaper, "Blue Taper", 2, 2, 2);

    private static Pack AbodeWithoutBlueTaper(bool allFoci)
    {
        var ground = BlueTaperAbode();
        IReadOnlyList<uint> foci = allFoci ? GearKit.MageFociWcids : [GearKit.MageFociWcids[0], GearKit.MageFociWcids[1], GearKit.MageFociWcids[3]];
        return new Pack(With(ground, BlueTaper, 0), foci: foci);
    }

    [Fact]
    public void With_every_focus_held_an_account_formula_line_at_zero_is_no_stop_and_no_buy()
    {
        var ground = BlueTaperAbode();
        var pack = AbodeWithoutBlueTaper(allFoci: true);
        var counters = new LogisticsCounters(ground);

        var verdict = counters.Check(pack.State);

        Assert.True(counters.AllFociHeld);
        Assert.NotEqual(LogisticsKind.Stop, verdict.Kind);
        var blue = Enumerable.Range(0, counters.LineCount).Single(i => counters.LineAt(i).Wcid == BlueTaper);
        Assert.True(counters.IsSuspended(blue));
        Assert.DoesNotContain(ResupplyPlanner.BuyList(ground, counters), b => b.Line.Wcid == BlueTaper);
        Assert.All(Enumerable.Range(0, counters.LineCount).Where(counters.IsSuspended), i => Assert.True(FociComponents.IsAccountOnly(counters.LineAt(i).Wcid)));
        Assert.False(counters.IsSuspended(Enumerable.Range(0, counters.LineCount).Single(i => counters.LineAt(i).Wcid == FociComponents.PrismaticTaperWcid)));
    }

    [Fact]
    public void A_lost_focus_leaves_the_account_formula_line_suspended_with_no_trip_no_stop_and_no_buy()
    {
        var ground = BlueTaperAbode();
        var pack = AbodeWithoutBlueTaper(allFoci: false); // the Foci of Verdancy lost
        var counters = new LogisticsCounters(ground);

        var verdict = counters.Check(pack.State);

        Assert.False(counters.AllFociHeld);
        Assert.Equal(LogisticsKind.None, verdict.Kind); // every other line at its keep, and the Blue Taper is never bought
        Assert.True(counters.IsSuspended(Enumerable.Range(0, counters.LineCount).Single(i => counters.LineAt(i).Wcid == BlueTaper)));
        Assert.DoesNotContain("Blue Taper", counters.UnderStop ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain(ResupplyPlanner.BuyList(ground, counters), b => b.Line.Wcid == BlueTaper);
    }
}

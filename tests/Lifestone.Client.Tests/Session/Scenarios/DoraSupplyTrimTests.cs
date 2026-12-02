using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>
/// Dora's supply trim (<see cref="DoraBuildSteps.TrimStep"/>, <see cref="StockFitLine.Trims"/>, docs/session.md section 219) over the two live fits of her level-40 build on tusker-temple-fort-tethana, 2026-12-02. At 20:28:18 UTC
/// her first fit read "supply fit (Cut): capacity 9750, the burden line 100% = 9750, held outside the supplies 4110; the supplies weigh 6850 at their keeps, 1424 just clear of their trip lines; planned 9748"; she was
/// granted to it, her buff pass then took 56 Gold and 56 Silver Scarabs (448 burden), and at 20:30:43 UTC the fit read "held outside the supplies 4558; ... 5449 just clear of their trip lines; planned 10007" (Over),
/// because each line's count held was its floor. The lines are the logged ones: each keep, trip line and burden from that log's cut lines.
/// </summary>
public sealed class DoraSupplyTrimTests
{
    private const int Capacity = 9750;

    /// <summary>The ground's five supply lines as the live fit logged them: the Prismatic Taper (keep 1000, its line 200, burden 6), the Mana Potion (30, 5, 15), the Pyreal and Platinum Scarabs (40, 12, 4), the Copper Scarab (20, 5, 4).</summary>
    private static StockFitLine[] Lines(int[] held, bool trims) =>
    [
        new(GearKit.PrismaticTaperWcid, "Prismatic Taper", held[0], 1000, 200, 6, trims),
        new(379, "Mana Potion", held[1], 30, 5, 15, trims),
        new(690, "Pyreal Scarab", held[2], 40, 12, 4, trims),
        new(8897, "Platinum Scarab", held[3], 40, 12, 4, trims),
        new(686, "Copper Scarab", held[4], 20, 5, 4, trims),
    ];

    private static StockFit Fit(long outside, int[] held, bool trims)
    {
        var lines = Lines(held, trims);
        return StockFitRule.Plan(Capacity, StockFitRule.GameSlowsPercent, outside + lines.Sum(l => (long)l.Held * l.Unit), lines);
    }

    public static TheoryData<string, long, int[], bool, StockFitVerdict, long, long> Table => new()
    {
        { "20:28:18 the first fit", 4110, [50, 0, 0, 0, 0], false, StockFitVerdict.Cut, 1424, 9748 },
        { "20:30:43 the held counts as floors", 4558, [801, 21, 33, 33, 16], false, StockFitVerdict.Over, 5449, 10007 },
        { "20:30:43 what she holds over a target is trimmed", 4558, [801, 21, 33, 33, 16], true, StockFitVerdict.Cut, 1424, 9750 },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public void The_live_fits_read_as_logged_and_a_trimmed_fit_plans_what_she_will_hold(string name, long outside, int[] held, bool trims, StockFitVerdict verdict, long atLeast, long planned)
    {
        var fit = Fit(outside, held, trims);

        Assert.True(verdict == fit.Verdict, name);
        Assert.Equal((9750L, outside, 6850L, atLeast), (fit.Line, fit.Fixed, fit.AtKeep, fit.AtLeast));
        Assert.Equal(planned, fit.Planned);
        if (verdict == StockFitVerdict.Cut)
        {
            Assert.True(fit.Line - fit.Planned < 4, $"{name}: room left for one more scarab"); // the room is given out to the last unit that fits
        }
    }

    [Fact]
    public void The_trim_leaves_a_fixed_point_that_the_runs_own_fit_reads_the_same()
    {
        var trimmed = Fit(4558, [801, 21, 33, 33, 16], trims: true);
        var after = trimmed.Targets.ToArray();

        // Room 9750 - 4558 = 5192 between 1424 and 6850: each line from its trip line by 3768 / 5426 of the way to its keep, the 24 left buying four more tapers. So 42 tapers, two of each of the Pyreal and
        // Platinum Scarabs and one Copper Scarab are trimmed, and one Mana Potion is granted.
        Assert.Equal([759, 22, 31, 31, 15], after);

        Assert.Equal(after, Fit(4558, after, trims: true).Targets); // the build's next fit
        Assert.Equal(after, Fit(4558, after, trims: false).Targets); // the run's start under restock = grant, which only tops up
    }

    [Fact]
    public void A_ground_that_cannot_fit_even_trimmed_still_fails_by_name()
    {
        var fit = Fit(9750 - 1423, [801, 21, 33, 33, 16], trims: true); // one burden short of the 1424 the lines weigh just clear of their trip lines

        Assert.Equal(StockFitVerdict.Over, fit.Verdict);
    }

    private const uint Taper = GearKit.PrismaticTaperWcid;

    private static DoraBuildPlan Plan => new(
        DoraBuild.Default, 40, 0, [], [], [],
        [new DoraGrant(Taper, 1000, "Prismatic Taper", true), new DoraGrant(379, 30, "Mana Potion", true), new DoraGrant(687, 56, "Gold Scarab: her buff pass's need")], 0, "tusker-temple-fort-tethana");

    private static DoraSnapshot Her(IReadOnlyDictionary<uint, int>? caps, params DoraHeld[] held) =>
        new(40, 0, 0, 0, DoraBuild.Default.Start.ToDictionary(), new Dictionary<(MageStatKind, uint), DoraStat>(), [], 0, held, caps, Clear: []);

    public static TheoryData<string, int[], int, int, uint, long> Trims => new()
    {
        // the stacks she holds of the taper (guids 0x80000001 up), its target, then the step: none (0), or the stack and the amount
        { "at the target: nothing", [500, 301], 801, 0, 0, 0 },
        { "under it: nothing (the grant tops it up)", [500], 801, 0, 0, 0 },
        { "a stack no larger than what is over is dropped whole, the largest such", [700, 50, 51], 700, 1, 0x80000003, 51 },
        { "else what is over is split off the smallest stack", [700, 101], 760, 1, 0x80000002, 41 },
        { "the live taper: 801 held, trimmed to a lower target", [775, 26], 775, 1, 0x80000002, 26 },
    };

    [Theory]
    [MemberData(nameof(Trims))]
    public void A_supply_line_held_over_its_fits_target_is_trimmed_one_stack_at_a_time(string name, int[] stacks, int target, int steps, uint stack, long amount)
    {
        var held = stacks.Select((n, i) => new DoraHeld(0x80000001 + (uint)i, Taper, n, 0, 0)).ToArray();
        var step = DoraBuildSteps.TrimStep(Plan, Her(new Dictionary<uint, int> { [Taper] = target, [379] = 30 }, held));

        if (steps == 0)
        {
            Assert.True(step is null, name);
            return;
        }

        Assert.NotNull(step);
        Assert.Equal((DoraStepKind.Trim, Taper, stack, amount), (step.Kind, step.Id, step.Item, step.Amount));
    }

    [Fact]
    public void The_trim_comes_after_the_fit_and_before_any_top_up_and_never_takes_a_need_or_an_unsized_ware()
    {
        var caps = new Dictionary<uint, int> { [Taper] = 700, [379] = 24 };
        DoraHeld[] held = [new(0x80000001, Taper, 801, 0, 0), new(0x80000002, 687, 80, 0, 0)];

        Assert.Null(DoraBuildSteps.TrimStep(Plan, Her(null, held))); // no fit read: nothing to trim against
        var next = DoraBuildSteps.Next(Plan, StandInStatsTests.SyntheticTable(), Her(caps, held), played: true);
        Assert.Equal((DoraStepKind.Trim, Taper, 101L), (next.Kind, next.Id, next.Amount)); // before the Mana Potion's top-up to 24
        Assert.Null(DoraBuildSteps.TrimStep(Plan, Her(new Dictionary<uint, int> { [379] = 24 }, held))); // the taper unsized, the Gold Scarab a need: neither is trimmed
    }
}

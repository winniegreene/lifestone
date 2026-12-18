using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The light town stock (docs/autopilot-rules.md, "A town stop away from home is made for a line that is low"; docs/session.md sections 56 and 194): the stop in another town is made only for a line under its trip line, the other
/// lines of that vendor ride it to their keeps, and the trip's notes are bought at the counter the buy walk already visits.
/// </summary>
public sealed class TownStockLightTests
{
    private const uint Gold = 687;
    private const uint Pyreal = 690;

    private static readonly IReadOnlyList<TownStockLine> Uziz = [.. GroundCatalog.Get("tusker-cave").TownStock.Where(l => l.Town == "Uziz" && !l.FeeOnly)];

    private static TownStockLine GoldLine => Uziz.Single(l => l.Wcid == Gold);

    private static TownStockLine PyrealLine => Uziz.Single(l => l.Wcid == Pyreal);

    /// <summary>The buff bot's fee ware as the rung change hands it to the plan: the Platinum Scarab's keep of 100 and the stop line of 20, 15,500 at Sammam.</summary>
    private static TownStockLine PlatinumLine => GoldLine with { Wcid = BuffBotWire.FeeWcid, Name = "Platinum Scarab", Keep = 100, TripUnder = 20, Price = 15_500 };

    /// <summary>A book that burns the Gold and the Pyreal Scarab: both are in the scarab stock.</summary>
    private static ScarabStock Stock => ScarabStock.Of(new Dictionary<uint, int> { [Gold] = 1, [Pyreal] = 1 });

    [Fact]
    public void The_profile_lines_the_rule_reads_keep_50_with_a_trip_line_of_20()
    {
        Assert.Equal((50, 20, 775), (GoldLine.Keep, GoldLine.TripUnder, GoldLine.Price));
        Assert.Equal((50, 20, 1550), (PyrealLine.Keep, PyrealLine.TripUnder, PyrealLine.Price));
    }

    [Theory]
    // held, top-up (a scarab of the stock), detour, riding -> kind, token, count (Gold Scarab: keep 50, trip line 20)
    [InlineData(44, true, true, false, TownStockKind.NotDue, TownStock.LightToken, 0)] // over the trip line on a detour: no stop of its own
    [InlineData(20, true, true, false, TownStockKind.NotDue, TownStock.LightToken, 0)] // at the trip line: not under it
    [InlineData(19, true, true, false, TownStockKind.Due, "due", 31)] // under the trip line: the stop, to the keep
    [InlineData(44, true, true, true, TownStockKind.Due, "riding", 6)] // a stop another line called: topped up to the keep
    [InlineData(50, true, true, false, TownStockKind.NotDue, "holds", 0)] // at the keep: nothing to buy
    [InlineData(44, true, false, false, TownStockKind.Due, "top-up", 6)] // the rule off: under the keep calls the stop, as before
    [InlineData(44, false, true, false, TownStockKind.NotDue, "holds", 0)] // a line out of the stock holds its trip line, detour or not
    public void A_detour_is_due_only_under_the_trip_line(int held, bool topUp, bool detour, bool riding, TownStockKind kind, string token, int count)
    {
        var verdict = TownStock.Decide(GoldLine, new TownStockInput(held, 10_000_000, 0, 0, 100, null, Riding: riding, TopUp: topUp, Detour: detour));

        Assert.Equal((kind, token, count), (verdict.Kind, verdict.Token, verdict.Count));
    }

    [Fact]
    public void The_skipped_line_names_the_rule_with_its_count_trip_line_and_keep()
    {
        var verdict = TownStock.Decide(GoldLine, new TownStockInput(44, 10_000_000, 0, 0, 100, null, TopUp: true, Detour: true));

        Assert.Contains("44 Gold Scarab held, over its trip line 20 and under its keep 50", verdict.Why, StringComparison.Ordinal);
        Assert.Contains(TownStock.LightTag, verdict.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_scarab_under_its_trip_line_still_buys_what_the_budget_pays()
    {
        var verdict = TownStock.Decide(GoldLine, new TownStockInput(10, 7L * 775, 0, 0, 100, null, TopUp: true, Detour: true));

        Assert.Equal((TownStockKind.Due, 7), (verdict.Kind, verdict.Count)); // a partial buy, as the scarab stock's top-up
        Assert.Contains("a partial buy", verdict.Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// Qwinnie's sprint of 2026-12-06 (cache/m6/sprint/run-fresh-m6r5/one-window.log, each stop's "town_stock: check before" line): the Gold, Pyreal and Platinum Scarabs she held at each stop in Uziz. The first five are the stops
    /// made before level 40 only to top up Gold Scarabs. With her file's counts (50 each, the stop under 20, 100 of Platinum) the rule on makes a stop only for a line under 20.
    /// </summary>
    [Theory]
    [InlineData(95225, 99, 100, 100, false)]
    [InlineData(128900, 97, 100, 100, false)]
    [InlineData(157759, 94, 100, 100, false)]
    [InlineData(186287, 90, 100, 100, false)]
    [InlineData(213967, 94, 100, 100, false)]
    [InlineData(110076, 96, 0, 100, true)] // the Pyreal Scarab at 0 called it; the Gold rides
    [InlineData(243070, 96, 100, 0, true)] // the Platinum Scarab at 0
    [InlineData(262389, 99, 100, 13, true)] // the Platinum Scarab at 13, under the stop line of 20
    [InlineData(292957, 94, 96, 14, true)]
    [InlineData(323125, 100, 85, 22, false)]
    [InlineData(353927, 100, 86, 39, false)]
    [InlineData(368472, 100, 93, 100, false)]
    [InlineData(371649, 100, 99, 100, false)]
    public void The_sprints_stops_in_Uziz_are_made_only_for_a_line_under_its_trip_line(int logLine, int gold, int pyreal, int platinum, bool stops)
    {
        IReadOnlyList<TownStockLine> lines = [GoldLine, PyrealLine, PlatinumLine];
        int[] held = [gold, pyreal, platinum];

        var light = TownStock.Plan(lines, held, 10_000_000, 0, 0, 100, _ => null, scarabs: Stock, detour: true);
        var off = TownStock.Plan(lines, held, 10_000_000, 0, 0, 100, _ => null, scarabs: Stock, detour: false);

        Assert.True(logLine > 0);
        Assert.Equal(stops, light.Any(v => v.Kind == TownStockKind.Due));
        Assert.True(!light.Any(v => v.Kind == TownStockKind.Due) || off.Any(v => v.Kind == TownStockKind.Due)); // a stop the rule makes is a stop with the rule off too
        if (stops)
        {
            Assert.All(light.Where(v => v.Held < v.Line.Keep), v => Assert.Equal(TownStockKind.Due, v.Kind)); // once made, every line under its keep is topped up there
        }
        else
        {
            Assert.All(light.Where(v => Stock.Covers(v.Line.Wcid) && v.Held < v.Line.Keep), v => Assert.Equal(TownStock.LightToken, v.Token)); // each scarab skipped is named by the rule
        }
    }

    [Fact]
    public void The_rule_is_on_by_default_in_the_journey_and_the_autopilot()
    {
        Assert.True(new JourneyFacts().LightTownStock);
        Assert.True(new AutopilotOptions().LightTownStock);
    }

    [Theory]
    // the buy walk's vendors, the note vendor -> the fold's visit
    [InlineData(new uint[] { 2304, 30, 31 }, 2304u, 0)] // Cindrue first, the scriveners after
    [InlineData(new uint[] { 30, 2304, 31, 2304 }, 2304u, 3)] // the last visit to him
    [InlineData(new uint[] { 30, 31 }, 2304u, -1)] // not on the walk: the notes wait for the trip's end
    [InlineData(new uint[] { }, 2304u, -1)]
    public void The_notes_are_bought_at_the_walks_last_visit_to_their_vendor(uint[] walk, uint noteVendor, int at)
    {
        Assert.Equal(at, CoinNoteFold.At(walk, noteVendor));
    }

    [Theory]
    // the visits' planned spends, the fold's visit, the learn trip's towns -> the coin kept over the float
    [InlineData(new long[] { 5_000, 30_000, 12_000 }, 0, new long[] { }, 42_000L)] // the buys after his visit
    [InlineData(new long[] { 5_000 }, 0, new long[] { 60_000 }, 60_000L)] // the learn trip's one town
    [InlineData(new long[] { 5_000, 1_000 }, 0, new long[] { 60_000, 140_000 }, 141_000L)] // one town a trip: the dearest is kept
    [InlineData(new long[] { 5_000, 1_000 }, 1, new long[] { }, 0L)] // his visit is the walk's last: nothing after
    public void The_fold_keeps_as_coin_what_the_rest_of_the_trip_plans_to_spend(long[] visits, int at, long[] towns, long keep)
    {
        Assert.Equal(keep, CoinNoteFold.Keep(visits, at, towns));
    }

    [Fact]
    public void The_folds_words_name_each_part_it_keeps()
    {
        Assert.Equal("the 1 visit(s) after this one plan 1000, and the dearest of the learn trip's 2 town(s) plans 140000", CoinNoteFold.Why([5_000, 1_000], 0, [60_000, 140_000]));
    }

    [Fact]
    public void The_stop_says_why_in_a_players_words()
    {
        var alone = AutopilotPlain.TownStockStop("Uziz", "Gold Scarab", 35, 40, []);
        var riders = AutopilotPlain.TownStockStop("Uziz", "Pyreal Scarab", 0, 40, ["Gold Scarab", "Platinum Scarab"]);

        Assert.Equal("Stopping in Uziz on the way out: down to 35 Gold Scarabs, and she restocks under 40.", alone);
        Assert.Equal("Stopping in Uziz on the way out: down to 0 Pyreal Scarabs, and she restocks under 40. Topping up Gold Scarabs and Platinum Scarabs while she is there.", riders);
        Assert.Null(AutopilotPlain.Jargon(alone));
        Assert.Null(AutopilotPlain.Jargon(riders));
    }
}

using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.RetailUi.LifestonePanels;

/// <summary>
/// The HUD's "up next" and supplies (docs/session.md section 212) from the trip trigger's own judgment of each stock line (<see cref="StockOutlook"/>): which line is named, in what words, and in what order the supplies
/// read. Outlooks are built by hand; the owner's case through the real counters is in LogisticsCountersTests.HudOutlook.
/// </summary>
public sealed class AutopilotHudNextTests
{
    private static readonly StockLine Scarab = new(691, "Lead Scarab", 10, 4, 1);
    private static readonly StockLine Taper = new(FociComponents.PrismaticTaperWcid, "Prismatic Taper", 500, 300, 50);
    private static readonly StockLine Potion = new(2457, "Mana Potion", 10, 10, 0);

    private static StockOutlook O(StockLine line, int held, int under, StockRule rule = StockRule.Normal, StockCall call = StockCall.None, int? keep = null, long coin = 0) =>
        new(line, held, keep ?? line.Keep, under, rule, call, coin);

    [Theory]
    [InlineData(10, 4, 10, 0.0)] // the Lead Scarab right after town: full
    [InlineData(10, 4, 7, 0.5)] // half its room used
    [InlineData(10, 4, 4, 1.0)] // at its line
    [InlineData(10, 4, 3, 7 / 6.0)] // past it
    [InlineData(4, 4, 4, 0.0)] // no room: 0 while held at the line
    [InlineData(4, 4, 3, 1.0)] // and 1 under it
    [InlineData(10, 0, 0, 0.0)] // judged against nothing
    public void A_lines_share_used_is_measured_against_the_count_the_trigger_judges_it_by(int keep, int under, int held, double used)
    {
        Assert.Equal(used, AutopilotHostLogic.Used(O(Scarab, held, under, keep: keep)), 6);
    }

    [Fact]
    public void The_kept_potion_reads_no_room_used_while_she_holds_the_kept_count_whatever_the_profiles_keep()
    {
        // the profile keeps 10 and its trip line is 10; the trigger judges the kept Mana Potion against 1
        Assert.Equal(0, AutopilotHostLogic.Used(O(Potion, 1, 1, StockRule.KeptForRecall)));
        Assert.Equal(1, AutopilotHostLogic.Used(O(Potion, 0, 1, StockRule.KeptForRecall, StockCall.Due)));
    }

    // Each row: the taper's held count (null: no taper line), its rule, the scarab's held count and call, and up next's supply sentence.
    [Theory]
    [InlineData(480, StockRule.Normal, 10, StockCall.None, "Back to town when Prismatic Tapers drop under 300 (480 left).")] // tapers barely used: named all the same
    [InlineData(480, StockRule.Normal, 7, StockCall.None, "Back to town when Prismatic Tapers drop under 300 (480 left).")] // a scarab half used does not take their place
    [InlineData(480, StockRule.Normal, 4, StockCall.None, "Back to town when Lead Scarabs drop under 4 (4 left).")] // a scarab at its line comes first
    [InlineData(300, StockRule.Normal, 3, StockCall.None, "Back to town when Prismatic Tapers drop under 300 (300 left).")] // tapers at their line too
    [InlineData(480, StockRule.Normal, 3, StockCall.Due, "Low on Lead Scarabs (3 left): a trip to town is due.")] // the line the trigger calls is named first
    [InlineData(500, StockRule.Fills, 10, StockCall.None, "Her Prismatic Tapers are topped up for her hunt (500 held).")] // a hunt that fills them judges them against the keep
    [InlineData(480, StockRule.Carried, 10, StockCall.None, "Her supplies are stocked.")] // a carried taper line calls nothing
    [InlineData(480, StockRule.Carried, 7, StockCall.None, "Back to town when Lead Scarabs drop under 4 (7 left).")]
    [InlineData(480, StockRule.Normal, 7, StockCall.HeldBack, "Lead Scarabs are low (7 left): the trip waits until she has 1,200 pyreals.")]
    [InlineData(480, StockRule.Normal, 7, StockCall.WaitsForTrip, "Lead Scarabs are low (7 left): bought on her next trip.")]
    [InlineData(null, StockRule.Normal, 10, StockCall.None, "Her supplies are stocked.")] // no taper line (a fighter): named from half its room used
    [InlineData(null, StockRule.Normal, 7, StockCall.None, "Back to town when Lead Scarabs drop under 4 (7 left).")]
    public void Up_next_names_the_line_the_trigger_judged_short_else_the_tapers_else_the_most_used(int? taperHeld, StockRule taperRule, int scarabHeld, StockCall scarabCall, string expected)
    {
        var lines = new List<StockOutlook> { O(Scarab, scarabHeld, 4, call: scarabCall, coin: scarabCall == StockCall.HeldBack ? 1200 : 0) };
        if (taperHeld is { } held)
        {
            var under = taperRule switch { StockRule.Fills => 500, StockRule.Carried => 0, _ => 300 };
            lines.Add(O(Taper, held, under, taperRule));
        }

        var named = AutopilotHostLogic.NamedLine(lines);
        var line = named >= 0 ? AutopilotPlain.StockNext(lines[named]) : AutopilotPlain.Stocked;
        Assert.Equal(expected, line);
        Assert.Null(AutopilotPlain.Jargon(line));
    }

    [Fact]
    public void Of_the_lines_past_their_own_the_one_most_used_is_named_and_the_first_on_a_tie_and_a_due_line_before_any()
    {
        var taper = O(Taper, 480, 300);
        Assert.Equal(2, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4), O(Scarab with { Name = "Iron Scarab" }, 2, 4)]));
        Assert.Equal(1, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4), O(Scarab with { Name = "Iron Scarab" }, 3, 4)]));
        Assert.Equal(0, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4, StockRule.SkipOnly)])); // a skip-only line calls no trip
        Assert.Equal(2, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4, call: StockCall.WaitsForTrip), O(Potion, 0, 1, StockRule.KeptForRecall, StockCall.Due)]));
        Assert.Equal(1, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4, call: StockCall.HeldBack, coin: 50), O(Scarab, 3, 4, call: StockCall.WaitsForTrip)]));
        Assert.Equal(-1, AutopilotHostLogic.NamedLine([O(Potion, 1, 1, StockRule.KeptForRecall), O(Scarab, 10, 4)]));
    }

    // The jargon table: every builder's sentence, over every rule and call, every hold and every timer, reads as a player's words.
    [Fact]
    public void Every_up_next_and_supplies_sentence_is_free_of_jargon()
    {
        var sentences = new List<string>();
        foreach (var rule in Enum.GetValues<StockRule>())
        {
            foreach (var call in Enum.GetValues<StockCall>())
            {
                foreach (var (held, under) in new[] { (0, 1), (1, 1), (3, 4), (480, 300), (1, 0) })
                {
                    var o = O(held == 480 ? Taper : Scarab, held, under, rule, call, coin: 1_250);
                    sentences.Add(AutopilotPlain.StockNext(o));
                    sentences.Add(AutopilotPlain.StockHeld(o));
                }
            }
        }

        var verdicts = new[]
        {
            new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, Taper, 43, 300, 0, 0),
            new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, Taper, 480, 500, 0, 0),
            new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Burden, null, 0, 0, 91, 85),
            new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Hour, null, 61, 60, 40, 85),
            new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Cadence, null, 6, 6, 0, 0),
        };
        foreach (var v in verdicts)
        {
            foreach (var hold in Enum.GetValues<TripHold>())
            {
                sentences.Add(AutopilotPlain.TripDue(v, new PlainHold(hold)));
                sentences.Add(AutopilotPlain.TripDue(v, new PlainHold(hold, 900, 312, 4)));
            }
        }

        foreach (var seconds in new[] { 0.0, 59, 540, 3_900 })
        {
            sentences.Add(AutopilotPlain.BotVisitIn(seconds));
            sentences.Add(AutopilotPlain.RebuffIn(seconds));
            sentences.Add(AutopilotPlain.SaleTripIn(seconds));
            sentences.Add(AutopilotPlain.StopsIn(seconds));
            sentences.Add(AutopilotPlain.RebuffWhy(1, seconds));
            sentences.Add(AutopilotPlain.RebuffWhy(3, seconds));
        }

        sentences.AddRange(
        [
            AutopilotPlain.Stocked, AutopilotPlain.Counting, AutopilotPlain.AttackedOnHerWay, AutopilotPlain.ForcedTripAfter(5, 3), AutopilotPlain.LeavesAt(AutopilotPlain.Place("Crater Caves"), 42), AutopilotPlain.StopsAtLevel(80),
            AutopilotPlain.PackLine(620, 1000, 85, 31, 5), AutopilotPlain.PackLine(620, 0, 85, 1, 0), AutopilotPlain.Pyreals(48_210), AutopilotPlain.Pyreals(1), AutopilotPlain.DrinksCovered(true), AutopilotPlain.DrinksCovered(false),
            AutopilotPlain.HealthFellTo(38),
        ]);

        Assert.All(sentences, s => Assert.True(AutopilotPlain.Jargon(s) is null, $"\"{s}\" has jargon: {AutopilotPlain.Jargon(s)}"));
        Assert.All(sentences, s => Assert.EndsWith(".", s, StringComparison.Ordinal));
    }

    [Fact]
    public void Each_hold_says_what_holds_the_due_trip_with_the_scenarios_own_numbers()
    {
        var low = new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, Taper, 18, 300, 0, 0);
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left). She waits for a break in the fight.", AutopilotPlain.TripDue(low, new PlainHold(TripHold.Lull)));
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left). She hunts at least 15m between trips (5m left).", AutopilotPlain.TripDue(low, new PlainHold(TripHold.Stint, 900, 312)));
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left). A trip to sell waits until she has hunted 40m (12m left).", AutopilotPlain.TripDue(low, new PlainHold(TripHold.SaleFloor, 2400, 720)));
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left). It waits for the buff bot visit (in 9m).", AutopilotPlain.TripDue(low, new PlainHold(TripHold.BotHour, Left: 540)));
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left). Her last trips changed nothing: 4 more kills first.", AutopilotPlain.TripDue(low, new PlainHold(TripHold.Loop, Kills: 4)));
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left). Buying it failed before, so she tries again later.", AutopilotPlain.TripDue(low, new PlainHold(TripHold.FocusAside)));
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left).", AutopilotPlain.TripDue(low, new PlainHold(TripHold.None)));
    }

    [Theory]
    [InlineData(43, 300, "Low on Prismatic Tapers (43 left).")] // under a line below the keep: low
    [InlineData(480, 500, "Topping up her Prismatic Tapers (480 of 500).")] // judged against the keep itself: any use calls it, so it is no "low"
    [InlineData(480, 600, "Topping up her Prismatic Tapers (480 of 500).")]
    public void The_trip_reason_says_low_only_when_the_line_is_under_the_keep(int held, int threshold, string expected)
    {
        Assert.Equal(expected, AutopilotPlain.VerdictReason(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, Taper, held, threshold, 0, 0)));
    }

    [Fact]
    public void The_supplies_read_the_named_line_the_pack_the_rest_nearest_first_the_purse_and_the_covered_drinks()
    {
        var stock = new[]
        {
            O(Scarab with { Name = "Iron Scarab" }, 9, 4),
            O(Taper, 412, 300),
            O(Scarab, 5, 4),
            O(Potion, 1, 1, StockRule.KeptForRecall),
            O(new StockLine(2458, "Stamina Potion", 0, 0, 0), 0, 0, StockRule.DrinksCovered),
            O(new StockLine(9001, "Ink of Formation", 0, 0, 0), 0, 0, StockRule.AccountOnly),
            O(new StockLine(9002, "Hyssop", 20, 0, 2), 20, 2, StockRule.FloorOnly),
            O(new StockLine(9003, "Gypsum", 20, 0, 0), 40, 0, StockRule.Carried),
        };

        var supplies = AutopilotHostLogic.SuppliesOf(stock, AutopilotPlain.PackLine(620, 1000, 85, 31, 5), 48_210);

        Assert.Equal(
        [
            "412 Prismatic Tapers (town under 300).",
            "Pack 62% (town over 85%), 31 slots free (town under 5).",
            "5 Lead Scarabs (town under 4).",
            "9 Iron Scarabs (town under 4).",
            "1 Mana Potion (kept for her recall).",
            "20 Hyssops (the spells that use them are put away under 2).",
            "40 Gypsums (no shop she visits sells them).",
            "48,210 pyreals.",
            "Her spells refill her mana, so she buys no other potions.",
        ], supplies);
    }

    [Theory]
    [InlineData(848, "Pack 84% (town over 150%), 65 slots free.")] // rounded down, as the inventory panel's burden text beside it
    [InlineData(1500, "Pack 150% (town over 150%), 65 slots free.")] // at the line: the trip is called only over it
    [InlineData(1503, "Pack 151% (town over 150%), 65 slots free.")] // over the line, as the burden trip's own percent: never at the line while the trip is due
    public void The_pack_line_reads_as_the_inventory_panel_does_and_over_the_line_once_the_trip_is_due(int burden, string expected) =>
        Assert.Equal(expected, AutopilotPlain.PackLine(burden, 1000, 150, 65, 0));

    [Theory]
    [InlineData(AutopilotState.Fight, 0.0, true)] // the fight's own check, just made
    [InlineData(AutopilotState.Fight, 2 * AutopilotScenario.CounterCheckSeconds, true)]
    [InlineData(AutopilotState.Fight, (2 * AutopilotScenario.CounterCheckSeconds) + 1, false)] // no check since: not said as standing
    [InlineData(AutopilotState.Travel, 600.0, true)] // the way out's check before held it: nothing asks again until the fight
    [InlineData(AutopilotState.Buff, 0.0, false)]
    [InlineData(AutopilotState.Trip, 0.0, false)]
    public void A_held_trip_stands_in_the_fight_while_its_check_is_fresh_and_all_the_way_out(AutopilotState state, double age, bool stands)
    {
        var call = new TripCall(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, Taper, 18, 25, 0, 0), TripHold.Stint, 100, 100);

        Assert.Equal(stands ? call : null, AutopilotHostLogic.StandingTrip(state, call, 100 + age));
        Assert.Null(AutopilotHostLogic.StandingTrip(state, null, 100 + age));
    }

    private static readonly TownStockLine Tincture = GroundCatalog.Get("tusker-cave").TownStock.First(l => l.Name == "Mana Tincture"); // keep 30, trip line 10, at Ludora the Healer of Dryreach (TownStockTests)

    public static TheoryData<string, TownStockInput, string?, string?, int> TownRows => new()
    {
        { "holds", new TownStockInput(30, 100_000, 0, 0, 100, null), "30 Mana Tinctures (Dryreach under 10).", null, 10 },
        { "due", new TownStockInput(0, 100_000, 0, 0, 100, null), "0 Mana Tinctures (low: bought in Dryreach when she next heads out).", "Mana Tinctures are low (0 left): bought in Dryreach when she next heads out.", 10 },
        { "purse", new TownStockInput(1, 0, 0, 0, 100, null), "1 Mana Tincture (low: she cannot pay for them in Dryreach yet).", "Mana Tinctures are low (1 left): she cannot pay for them in Dryreach yet.", 10 },
        { "burden", new TownStockInput(0, 100_000, 1_000, 1_000, 100, null), "0 Mana Tinctures (low: her pack is too heavy to buy them).", "Mana Tinctures are low (0 left): her pack is too heavy to buy them.", 10 },
        { "failed", new TownStockInput(0, 100_000, 0, 0, 100, "shop: nothing bought"), "0 Mana Tinctures (low: the stop in Dryreach failed, so she tries again later).", "Mana Tinctures are low (0 left): the stop in Dryreach failed, so she tries again later.", 10 },
        { "riding", new TownStockInput(12, 100_000, 0, 0, 100, null, Riding: true), "12 Mana Tinctures (topped up in Dryreach when she next heads out).", null, 30 },
        { "not needed, none held", new TownStockInput(0, 100_000, 0, 0, 100, null, Unused: (TownStock.DitchedToken, "the stamina dance covers her mana")), null, null, 10 },
        { "not needed, some held", new TownStockInput(3, 100_000, 0, 0, 100, null, Unused: (TownStock.DitchedToken, "the stamina dance covers her mana")), "3 Mana Tinctures.", null, 10 },
    };

    [Theory]
    [MemberData(nameof(TownRows))]
    public void A_supply_of_another_town_reads_as_the_stops_rule_judges_it(string row, TownStockInput input, string? held, string? next, int under)
    {
        var verdict = TownStock.Decide(Tincture, input);

        Assert.Equal(under, verdict.Under);
        Assert.Equal(held, AutopilotPlain.TownStockHeld(verdict));
        Assert.Equal(next is not null, AutopilotHostLogic.TownLow(verdict)); // only a line under its trip line is said in up next
        if (next is not null)
        {
            Assert.Equal(next, AutopilotPlain.TownStockNext(verdict));
        }

        foreach (var text in new[] { held, next }.OfType<string>())
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"{row}: \"{text}\" has jargon: {AutopilotPlain.Jargon(text)}");
        }
    }

    [Fact]
    public void The_supplies_list_another_towns_wares_after_the_stock_the_low_ones_first_and_never_a_ware_the_stock_already_tells()
    {
        var stock = new[] { O(Taper, 412, 300), O(Scarab, 5, 4) };
        var health = GroundCatalog.Get("tusker-cave").TownStock.First(l => l.Name == "Health Tincture");
        var town = new[]
        {
            TownStock.Decide(health, new TownStockInput(12, 100_000, 0, 0, 100, null)),
            TownStock.Decide(Tincture, new TownStockInput(0, 100_000, 0, 0, 100, null)),
            TownStock.Decide(Tincture with { Wcid = Scarab.Wcid, Name = Scarab.Name }, new TownStockInput(5, 100_000, 0, 0, 100, null)), // also a stock line: told there
        };

        Assert.Equal(
        [
            "412 Prismatic Tapers (town under 300).",
            "5 Lead Scarabs (town under 4).",
            "0 Mana Tinctures (low: bought in Dryreach when she next heads out).",
            "12 Health Tinctures (Dryreach under 6).",
            "48,210 pyreals.",
        ], AutopilotHostLogic.SuppliesOf(stock, null, 48_210, town));
    }
}

using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Client.Tests.Session.Grounds;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;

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

    [Fact]
    public void A_mage_sees_tapers_one_combat_scarab_and_the_whole_purse_in_that_order()
    {
        var taper = O(Taper, 412, 300);
        Assert.Equal(
        [
            "412 Prismatic Tapers (town under 300).",
            "20 Pyreal Scarabs.",
            "48,210 pyreals (40,000 in notes).",
        ], AutopilotHostLogic.MageSupplies(taper, ("Pyreal Scarab", 20), 8_210, 40_000));
        Assert.Equal("1 Platinum Scarab.", AutopilotHostLogic.MageSupplies(taper, ("Platinum Scarab", 1), 0, 0)[1]);
        Assert.Equal("0 Platinum Scarabs.", AutopilotHostLogic.MageSupplies(taper, ("Platinum Scarab", 0), 0, 0)[1]);
        Assert.Equal(["412 Prismatic Tapers (town under 300).", "0 pyreals."], AutopilotHostLogic.MageSupplies(taper, null, 0, 0));
    }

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

    [Theory]
    [InlineData(480, StockRule.Normal, 10, StockCall.None, "480 Prismatic Tapers (town under 300).")]
    [InlineData(480, StockRule.Normal, 7, StockCall.None, "480 Prismatic Tapers (town under 300).")]
    [InlineData(480, StockRule.Normal, 4, StockCall.None, "4 Lead Scarabs (town under 4).")]
    [InlineData(300, StockRule.Normal, 3, StockCall.None, "300 Prismatic Tapers (town under 300).")]
    [InlineData(480, StockRule.Normal, 3, StockCall.Due, "3 Lead Scarabs (town under 4).")]
    [InlineData(500, StockRule.Fills, 10, StockCall.None, "500 Prismatic Tapers (hunt target 500).")]
    [InlineData(480, StockRule.Carried, 10, StockCall.None, null)]
    [InlineData(480, StockRule.Carried, 7, StockCall.None, "7 Lead Scarabs (town under 4).")]
    [InlineData(480, StockRule.Normal, 3, StockCall.HeldBack, "3 Lead Scarabs (needs 1,200 pyreals to restock).")]
    [InlineData(480, StockRule.Normal, 3, StockCall.WaitsForTrip, "3 Lead Scarabs (restock on next trip).")]
    [InlineData(null, StockRule.Normal, 10, StockCall.None, null)]
    [InlineData(null, StockRule.Normal, 7, StockCall.None, "7 Lead Scarabs (town under 4).")]
    public void Supplies_prioritize_shortages_then_tapers_and_show_the_applicable_rule(int? taperHeld, StockRule taperRule, int scarabHeld, StockCall scarabCall, string? expected)
    {
        var lines = new List<StockOutlook> { O(Scarab, scarabHeld, 4, call: scarabCall, coin: scarabCall == StockCall.HeldBack ? 1200 : 0) };
        if (taperHeld is { } held)
        {
            var under = taperRule switch { StockRule.Fills => 500, StockRule.Carried => 0, _ => 300 };
            lines.Add(O(Taper, held, under, taperRule));
        }

        var named = AutopilotHostLogic.NamedLine(lines);
        Assert.Equal(expected, named >= 0 ? AutopilotPlain.StockHeld(lines[named]) : null);
        if (expected is not null)
        {
            Assert.Equal(expected, AutopilotHostLogic.SuppliesOf(lines, null, null)[0]);
            Assert.Null(AutopilotPlain.Jargon(expected));
        }
    }

    [Fact]
    public void Of_the_lines_past_their_own_the_one_most_used_is_named_and_the_first_on_a_tie_and_a_due_line_before_any()
    {
        var taper = O(Taper, 480, 300);
        Assert.Equal(2, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4), O(Scarab with { Name = "Iron Scarab" }, 2, 4)]));
        Assert.Equal(1, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4), O(Scarab with { Name = "Iron Scarab" }, 3, 4)]));
        Assert.Equal(0, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4, StockRule.SkipOnly)])); // a skip-only line calls no trip
        Assert.Equal(2, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4, call: StockCall.WaitsForTrip), O(Potion, 0, 1, StockRule.Normal, StockCall.Due)]));
        Assert.Equal(1, AutopilotHostLogic.NamedLine([taper, O(Scarab, 3, 4, call: StockCall.HeldBack, coin: 50), O(Scarab, 3, 4, call: StockCall.WaitsForTrip)]));
        Assert.Equal(-1, AutopilotHostLogic.NamedLine([O(Potion, 1, 1, StockRule.PotionsOut), O(Scarab, 10, 4)]));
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
            AutopilotPlain.AttackedOnHerWay, AutopilotPlain.ForcedTripAfter(5, 3), AutopilotPlain.LeavesAt(AutopilotPlain.Place("Crater Caves"), 42), AutopilotPlain.StopsAtLevel(80),
            AutopilotPlain.PackLine(620, 1000, 85, 31, 5), AutopilotPlain.PackLine(620, 0, 85, 1, 0), AutopilotPlain.Pyreals(48_210), AutopilotPlain.Pyreals(1), AutopilotPlain.Pyreals(1, 1000),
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
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left). She hunts at least 15m between trips (5m 12s left).", AutopilotPlain.TripDue(low, new PlainHold(TripHold.Stint, 900, 312)));
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left). She sells after hunting for 40m (12m left).", AutopilotPlain.TripDue(low, new PlainHold(TripHold.SaleFloor, 2400, 720)));
        Assert.Equal("A trip to town is due: low on Prismatic Tapers (18 left). She can combine it with the buff bot trip in 9m.", AutopilotPlain.TripDue(low, new PlainHold(TripHold.BotHour, Left: 540)));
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
    public void The_supplies_prioritize_the_named_line_pack_and_purse_and_hide_unused_drinks()
    {
        var stock = new[]
        {
            O(Scarab with { Name = "Iron Scarab" }, 9, 4),
            O(Taper, 412, 300),
            O(Scarab, 5, 4),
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
            "48,210 pyreals.",
            "5 Lead Scarabs (town under 4).",
            "9 Iron Scarabs (town under 4).",
            "20 Hyssops (skip spells below 2).",
            "40 Gypsums (unavailable in her shops).",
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

    [Theory]
    [InlineData(0.01, "1s")]
    [InlineData(59, "59s")]
    [InlineData(59.1, "1m")]
    [InlineData(60.1, "1m 01s")]
    [InlineData(3599, "59m 59s")]
    [InlineData(3601, "1h 01m")]
    public void Countdown_never_announces_a_deadline_early(double seconds, string text)
    {
        Assert.Equal($"Time limit in {text}.", AutopilotPlain.StopsIn(seconds));
        Assert.Equal($"Buff refresh due in {text}.", AutopilotPlain.RebuffIn(seconds));
        Assert.Equal($"Sale trip due in {text}.", AutopilotPlain.SaleTripIn(seconds));
    }

    [Fact]
    public void Only_deadlines_before_the_stop_appear_in_time_order()
    {
        var lines = new List<string>();
        AutopilotHostLogic.AddTimers(lines, limit: 90, visit: 90, refresh: 15, sale: 91, buffLeft: null);
        Assert.Equal(["Buff refresh due in 15s.", "Time limit in 1m 30s."], lines);
        lines.Clear();
        AutopilotHostLogic.AddTimers(lines, limit: null, visit: 120, refresh: 75, sale: 0, buffLeft: null);
        Assert.Equal(["Sale trip due.", "Buff refresh due in 1m 15s.", "Buff bot trip due in 2m."], lines);
    }

    /// <summary>A swordsman's tapers are for the buffs he casts himself, and those wait for a moment in which nothing can attack him. Hers are for buffs she can do without, and her refresh is only due.</summary>
    [Fact]
    public void His_tapers_and_his_refresh_name_his_own_reasons()
    {
        var hers = O(Taper, 25, 0, StockRule.SkipOnly);
        Assert.Equal("25 Prismatic Tapers (only buffs she can skip use them).", AutopilotPlain.StockHeld(hers));
        Assert.Equal("25 Prismatic Tapers (only his own buffs use them).", HisWords.Of(AutopilotPlain.StockHeld(hers with { OwnBuffs = true })));

        var lines = new List<string>();
        AutopilotHostLogic.AddTimers(lines, limit: null, visit: null, refresh: 0, sale: null, buffLeft: null);
        AutopilotHostLogic.AddTimers(lines, limit: null, visit: null, refresh: 0, sale: null, buffLeft: null, refreshWaits: true);
        AutopilotHostLogic.AddTimers(lines, limit: null, visit: null, refresh: 75, sale: null, buffLeft: null, refreshWaits: true);
        Assert.Equal(["Buff refresh due.", "Buff refresh due once nothing can attack him.", "Buff refresh due in 1m 15s."], lines.Select(HisWords.Of));
    }

    [Fact]
    public void A_due_timer_says_what_is_due_and_does_not_promise_immediate_action()
    {
        Assert.Equal("Time is up. Stopping at the next safe point.", AutopilotPlain.StopsIn(0));
        Assert.Equal("Buff bot trip due. First buff expires in 46s.", AutopilotPlain.BotVisitIn(0, 45.1));
        Assert.Equal("Buff refresh due.", AutopilotPlain.RebuffIn(0));
        Assert.Equal("Sale trip due.", AutopilotPlain.SaleTripIn(0));
        Assert.Equal("Town trip after 1 kill (0 so far).", AutopilotPlain.ForcedTripAfter(1, 0));
        Assert.Equal("Kill goal reached. Town trip due.", AutopilotPlain.ForcedTripAfter(1, 2));
        Assert.Equal("Waiting for a break in combat. Recall check in 11s.", AutopilotPlain.HoldWords(new PlainHold(TripHold.Lull, Left: 10.2)));
    }

    [Fact]
    public void The_latest_count_refreshes_a_standing_shortage_and_a_restock_drops_it()
    {
        var trip = new TripCall(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, Taper, 18, 300, 0, 0), TripHold.Lull, 1, 2);
        var due = Assert.NotNull(AutopilotHostLogic.CurrentTrip(trip, trip.Verdict with { Held = 12 }));
        Assert.Equal(12, due.Verdict.Held);
        Assert.Equal(TripHold.Lull, due.Hold);
        Assert.Null(AutopilotHostLogic.CurrentTrip(trip, LogisticsVerdict.AllWell));
        Assert.Null(AutopilotHostLogic.CurrentTrip(trip, trip.Verdict with { Line = Scarab }));
    }

    [Fact]
    public void A_blocked_purchase_shows_the_same_funds_as_the_trip_budget()
    {
        var stock = O(Scarab, 1, 4, call: StockCall.HeldBack, coin: 1200);
        Assert.Equal(["1 Lead Scarab (needs 1,200 pyreals to restock).", "1,100 pyreals (1,000 in notes).", "Pack."],
            AutopilotHostLogic.SuppliesOf([stock], "Pack.", 100, notes: 1000));
    }

    private static readonly TownStockLine Tincture = TestTownStock.ManaTincture; // a test-made line: keep 30, trip line 10, at Ludora the Healer of Dryreach

    public static TheoryData<string, TownStockInput, string?, bool, int> TownRows => new()
    {
        { "holds", new TownStockInput(30, 100_000, 0, 0, 100, null), "30 Mana Tinctures (Dryreach under 10).", false, 10 },
        { "due", new TownStockInput(0, 100_000, 0, 0, 100, null), "0 Mana Tinctures (plans to buy 30 in Dryreach on the way out).", true, 10 },
        { "partial", new TownStockInput(0, Tincture.Price * 12, 0, 0, 100, null), "0 Mana Tinctures (plans to buy 12 in Dryreach on the way out).", true, 10 },
        { "purse", new TownStockInput(1, 0, 0, 0, 100, null), "1 Mana Tincture (not enough money to restock in Dryreach).", true, 10 },
        { "top-up", new TownStockInput(12, 0, 0, 0, 100, null, TopUp: true), "12 Mana Tinctures (not enough money to restock in Dryreach).", false, 30 },
        { "burden", new TownStockInput(0, 100_000, 1_000, 1_000, 100, null), "0 Mana Tinctures (too heavy to restock in Dryreach).", true, 10 },
        { "failed", new TownStockInput(0, 100_000, 0, 0, 100, "shop: nothing bought"), "0 Mana Tinctures (last stop in Dryreach failed).", true, 10 },
        { "riding", new TownStockInput(12, 100_000, 0, 0, 100, null, Riding: true), "12 Mana Tinctures (plans to buy 18 in Dryreach on the way out).", false, 30 },
        { "not needed, none held", new TownStockInput(0, 100_000, 0, 0, 100, null, Unused: (TownStock.DitchedToken, "the stamina dance covers her mana")), null, false, 10 },
        { "not needed, some held", new TownStockInput(3, 100_000, 0, 0, 100, null, Unused: (TownStock.DitchedToken, "the stamina dance covers her mana")), "3 Mana Tinctures.", false, 10 },
    };

    [Theory]
    [MemberData(nameof(TownRows))]
    public void A_supply_of_another_town_reads_as_the_stops_rule_judges_it(string row, TownStockInput input, string? held, bool low, int under)
    {
        var verdict = TownStock.Decide(Tincture, input);
        Assert.Equal(under, verdict.Under);
        Assert.Equal(held, AutopilotPlain.TownStockHeld(verdict));
        Assert.Equal(low, AutopilotHostLogic.TownLow(verdict));
        Assert.True(held is null || AutopilotPlain.Jargon(held) is null, row);
    }

    [Fact]
    public void Low_town_wares_come_before_spares_and_a_ware_in_stock_is_only_listed_once()
    {
        var stock = new[] { O(Taper, 412, 300), O(Scarab, 5, 4) };
        var health = Tincture with { Wcid = 27319, Name = "Health Tincture", Keep = 12, TripUnder = 6 }; // a test-made line: no ground buys a Health Tincture now (the owner, 2026-12-11), the list reads any town line
        var town = new[]
        {
            TownStock.Decide(health, new TownStockInput(12, 100_000, 0, 0, 100, null)),
            TownStock.Decide(Tincture, new TownStockInput(0, 100_000, 0, 0, 100, null)),
            TownStock.Decide(Tincture with { Wcid = Scarab.Wcid, Name = Scarab.Name }, new TownStockInput(5, 100_000, 0, 0, 100, null)), // also a stock line: told there
        };

        Assert.Equal(
        [
            "412 Prismatic Tapers (town under 300).",
            "0 Mana Tinctures (plans to buy 30 in Dryreach on the way out).",
            "48,210 pyreals.",
            "5 Lead Scarabs (town under 4).",
            "12 Health Tinctures (Dryreach under 6).",
        ], AutopilotHostLogic.SuppliesOf(stock, null, 48_210, town));
    }
}

public sealed class AutopilotHudScarabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void The_scarab_follows_the_highest_component_of_the_selected_bolt()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var bolt = ArenaProfile.LineNamed("Flame Bolt")!.Spells;
        Assert.Equal("Gold Scarab", AutopilotScenario.HighestScarab(spells[bolt[4].Id].Formula)?.Name);
        Assert.Equal("Pyreal Scarab", AutopilotScenario.HighestScarab(spells[bolt[5].Id].Formula)?.Name);
        Assert.Equal("Platinum Scarab", AutopilotScenario.HighestScarab(spells[bolt[6].Id].Formula)?.Name);
        Assert.Equal("Pyreal Scarab", AutopilotScenario.HighestScarab([3, 6, 188, 4])?.Name);
        Assert.Null(AutopilotScenario.HighestScarab([111, 188]));
    }
}

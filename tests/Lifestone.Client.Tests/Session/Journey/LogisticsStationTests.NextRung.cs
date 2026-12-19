using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 sprint (docs/session.md section 149): the trip makes what the next rung needs, and owes nothing to the way back.
/// <list type="bullet">
/// <item><c>m6-trip-next-rung</c>: a trip whose end reads a move-on to another ground (<see cref="JourneyFacts.NextRungGround"/>) buys to that ground's lines too, at home, and makes no way back. Run 5 (2026-11-19 15:26:15 UTC):
/// the Redoubt's trip bought its 50 Prismatic Tapers, and the Burrow's start audit 8 s later read "Prismatic Taper 27&lt;60" and made a second trip of 337 s.</item>
/// <item><c>m6-trip-owes-home</c>: an errand that starts from home after the trip (<see cref="JourneyFacts.HomeErrandDue"/>) is made before any way back. Run 8 (2026-11-20 18:57:57 UTC): the way back ran into the Quarters
/// (79.9 s) and the villa step recalled her home a second later.</item>
/// <item><c>m6-trip-check-after-bot</c>: the check after the visit reads after the buff bot's stop. Run 6 (2026-11-20 10:20:51 UTC): "burden 183% over the line 150%", read with all 28 of the bot's lines down, its Strength
/// among them.</item>
/// </list>
/// </summary>
public sealed partial class LogisticsStationTests
{
    private const string Redoubt = "holtburg-redoubt";
    private const string Burrow = "tusker-burrow";
    private const string Retreat = "tusker-retreat";

    /// <summary>The next ground's wares in the rig's shops (the same Holtburg vendors by guid; a ware the first profile did not list is added to his rows).</summary>
    private static void StockShopsFor(Trip trip, HuntingGround next)
    {
        uint row = 0x8000_9000;
        foreach (var v in next.Vendors)
        {
            var shop = trip.Ground.Vendors.Any(g => g.Guid == v.Guid) ? trip.Shops.Get(v.Guid) : null;
            if (shop is null)
            {
                trip.Vendor.PlaceAt(v.Guid, v.Name, v.Cell, v.Point, 3f, v.Wcid);
                shop = trip.Shops.Add(v.Guid, v.BuysItemTypes);
            }

            foreach (var ware in v.Sells.Where(w => !shop.Rows.Any(r => r.Wcid == w.Wcid)))
            {
                shop.Rows.Add((-1, ++row, ware.Name, ware.Wcid, MiscType, ware.Price));
            }
        }
    }

    [Fact]
    public void The_Redoubt_quote_uses_the_next_grounds_actual_material_deficit_and_travel_spells()
    {
        var trip = Make(Redoubt);
        var state = trip.Vendor.State;
        // At 150 Item Enchantment the three cheaper travel lines qualify,
        // while Primary Portal Tie falls below the purchase chance.
        var h = trip.Vendor.H;
        h.R.Reducer.OnPlayerDescription(h.R.Context, new GameEventHeader(ActionHarness.Amy, 2, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg
        {
            Attributes = [new AttributeDesc(MageTemplate.Focus, 0, 100, 0), new AttributeDesc(MageTemplate.Self, 0, 100, 0)],
            Skills = [new SkillDesc(MageTemplate.ItemEnchantment, 100, 1, 2u, 0, 0u, 0, 0)],
        });
        h.Tick();
        state.Self.Spellbook.IsKnown = true;
        var home = TripDesk.For(state).Reading(trip.Ground);
        var gate = new Lifestone.Client.Session.Autopilot.QuestCashWant(null);
        var before = home.NextGateCash(state, 10, gate, out var why);
        Assert.True(before.HasValue, why);
        Assert.Contains(before.Value.Lines, s => s.StartsWith("Lifestone Tie ", StringComparison.Ordinal));
        Assert.Contains(before.Value.Lines, s => s.StartsWith("Primary Portal Recall ", StringComparison.Ordinal));
        Assert.DoesNotContain(before.Value.Lines, s => s.StartsWith("Primary Portal Tie ", StringComparison.Ordinal));
        var next = GroundCatalog.Get(Retreat);
        var counters = TripDesk.For(state).Reading(next);
        var list = ResupplyPlanner.BuyList(next, counters, -1, null, ScarabStock.Of(state, null));
        Assert.Equal(ResupplyPlanner.Price(list), before.Value.Supplies);
        Assert.True(before.Value.Supplies > 0);
        var lodge = GroundCatalog.Get("tusker-lodge");
        var early = home.NextGateCash(state, 10, gate, out _, early: lodge);
        var moreTapers = lodge.Supplies.StockOf(GearKit.PrismaticTaperWcid)!.Keep - next.Supplies.StockOf(GearKit.PrismaticTaperWcid)!.Keep;
        Assert.Equal(before.Value.Supplies + moreTapers * next.PriceOf(GearKit.PrismaticTaperWcid)!.Value, early!.Value.Supplies);

        state.Self.Spellbook.Learn(BindStation.LifestoneTieSpell);
        var after = home.NextGateCash(state, 10, gate, out _);
        Assert.Equal(before.Value.Scrolls - 1000, after!.Value.Scrolls);
    }

    [Fact]
    public void A_move_read_before_the_buys_makes_the_trips_one_visit_the_next_grounds_with_its_lines_its_plan_and_its_sale()
    {
        // m6-trip-one-ground: Qwinnie's trip of 2026-12-07 11:51:43 UTC read the move from the Lodge to the Burrow before the buys; the Lodge's visit sold 68 items to Renald, and the Burrow's visit walked 124.7 m back to him to sell
        // 7 more (11:53:10) that the Lodge's keep had held for "the next visit's review". The same shape here: the Redoubt (rung outskirts) to the Tusker Burrow, both hunted from Holtburg.
        var next = GroundCatalog.Get(Burrow);
        var taper = next.Supplies.StockOf(GearKit.PrismaticTaperWcid)!;
        var redoubtTaper = GroundCatalog.Get(Redoubt).Supplies.StockOf(GearKit.PrismaticTaperWcid)!;
        Assert.True(taper.Keep > redoubtTaper.Keep); // the Burrow keeps more tapers than the Redoubt
        var trip = Make(Redoubt);
        StockShopsFor(trip, next);
        var context = trip.Context();
        var asked = 0;
        context.Facts.NextRungGround = _ =>
        {
            asked++;
            return next;
        };
        var run = new LogisticsStation(forced: true, new ResupplyOptions(Loot: true)).Start(context);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        var lines = trip.Lines.ToList();
        Assert.Equal(1, asked); // read once, at home before the buys: the move it finds is the trip's
        Assert.True(trip.Logged("logistics: the rung read before the buys moves her to tusker-burrow: the trip's one visit is made over it"));
        Assert.Single(lines, l => l.Contains("] resupply: done: ", StringComparison.Ordinal)); // one visit, not one over each ground
        Assert.Single(lines, l => l.Contains("sale: the trip's one sale, by the keep of tusker-burrow (m6-trip-sale-once)", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("sale: none again", StringComparison.Ordinal));
        Assert.True(GearInventory.CountOf(trip.Vendor.State, [], GearKit.PrismaticTaperWcid) >= taper.TripUnder, "the Burrow's taper line is bought on this trip");
        var after = TripDesk.For(trip.Vendor.State).On(next).Check(trip.Vendor.State);
        Assert.False(after.IsTrip || after.IsStop, $"the Burrow's counters still say {after.Kind}: {after.Reason}");
        Assert.True(trip.Logged("logistics: check after the visit: the counters of tusker-burrow, the ground she goes to, say None"), string.Join("\n", lines.Where(l => l.Contains("check after", StringComparison.Ordinal))));
        Assert.DoesNotContain(lines, l => l.Contains("the next rung's ground is tusker-burrow: check before:", StringComparison.Ordinal)); // no second visit
        Assert.DoesNotContain(trip.Travel.Requests, r => r.Purpose == TravelPurpose.Ground); // no way back to the Redoubt: the next check moves her on
        Assert.True(trip.Logged("there is no way back to holtburg-redoubt; the autopilot's next cycle's check at home makes the move"));
        Assert.Equal("tusker-burrow", Field(run.VerdictFields(), "next_rung"));
    }

    [Fact]
    public void A_trip_whose_rung_moves_before_the_buys_makes_its_one_learn_plan_for_the_next_rung_and_none_for_the_old()
    {
        // m6-learn-plan-once with m6-trip-one-ground: Qwinnie's trip of 2026-12-06 19:20:20 UTC planned its scrolls for the Barracks' rung, read the move to the Armory's (both Holtburg) only after the buys, and the Armory's visit
        // planned again and made a second Stonehold trip for one scroll. The read is made before the buys now, and the plan is the next ground's: the Redoubt (rung outskirts) to the Tusker Retreat (rung burrow).
        var next = GroundCatalog.Get(Retreat);
        Assert.Equal(GroundCatalog.Get(Redoubt).Home.Town, next.Home.Town);
        var trip = Make(Redoubt);
        StockShopsFor(trip, next);
        var context = trip.Context();
        context.Facts.NextRungGround = _ => next;
        var run = new LogisticsStation(forced: true).Start(context);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        var lines = trip.Lines.ToList();
        output.WriteLine(string.Join(Environment.NewLine, lines.Where(l => l.Contains("learn", StringComparison.Ordinal))));
        Assert.DoesNotContain(lines, l => l.Contains("learn: plan: rung outskirts", StringComparison.Ordinal)); // the old rung's plan is not made
        Assert.Contains(lines, l => l.Contains("learn: plan: rung burrow", StringComparison.Ordinal));
        Assert.Single(lines, l => l.Contains("learn: plan: the trip's one plan, for tusker-retreat (m6-learn-plan-once)", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("learn: plan: waits for", StringComparison.Ordinal));
        Assert.Equal("tusker-retreat", Field(run.VerdictFields(), "next_rung"));
    }

    [Theory]
    [InlineData("the burrow gate, which the visit's scrolls and casts can open")] // a gate ground the rung read found
    [InlineData("the ladder errand's ground, on the way to holtburg-redoubt")] // an errand ground the rung read found
    public void A_move_found_only_after_the_buys_makes_no_second_walk_because_its_ground_was_in_the_visits_union(string why)
    {
        // The next rung's resupply waited on the union: the gate or errand ground the read found is bought for in the trip's one walk (JourneyFacts.ReachGrounds), so the read after the buys finds nothing owed and walks to no vendor.
        var next = GroundCatalog.Get(Burrow);
        var taper = next.Supplies.StockOf(GearKit.PrismaticTaperWcid)!;
        var trip = Make(Redoubt);
        StockShopsFor(trip, next);
        var context = trip.Context();
        var asked = 0;
        context.Facts.NextRungGround = _ => ++asked == 1 ? null : next; // the read before the buys keeps her; the read after them moves her
        context.Facts.ReachGrounds = () => [new ReachGround(next, why)];
        var run = new LogisticsStation(forced: true, new ResupplyOptions(Loot: true)).Start(context);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        var lines = trip.Lines.ToList();
        Assert.Equal(2, asked);
        Assert.Single(lines, l => l.Contains("] resupply: done: ", StringComparison.Ordinal)); // one visit, one walk
        Assert.True(trip.Logged($"town visit: the buys are for the union of 2 ground(s): holtburg-redoubt"));
        Assert.True(trip.Logged($"{next.Key} ({why})"));
        Assert.True(GearInventory.CountOf(trip.Vendor.State, [], GearKit.PrismaticTaperWcid) >= taper.TripUnder, "the Burrow's taper line is bought in the one visit");
        Assert.True(trip.Logged("logistics: the next rung's ground is tusker-burrow: check: its counters say"));
        Assert.True(trip.Logged("no line stands under its keep: the one visit's union stocked it, no second walk"));
        Assert.False(trip.Logged("TODO(next-rung-owed)"));
        Assert.Equal("tusker-burrow", Field(run.VerdictFields(), "next_rung"));
    }

    [Fact]
    public void A_move_found_after_the_buys_recovers_the_missing_stock_before_departure()
    {
        var next = GroundCatalog.Get(Burrow);
        var trip = Make(Redoubt);
        StockShopsFor(trip, next);
        var context = trip.Context();
        var asked = 0;
        context.Facts.NextRungGround = _ => ++asked == 1 ? null : next;
        var run = new LogisticsStation(forced: true, new ResupplyOptions(Loot: true)).Start(context);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        Assert.Equal(2, trip.Lines.Count(l => l.Contains("] resupply: done: ", StringComparison.Ordinal)));
        Assert.True(trip.Logged("the destination changed to tusker-burrow"));
        var counters = TripDesk.For(trip.Vendor.State).On(next);
        Assert.False(counters.Check(trip.Vendor.State).IsStockDue);
        Assert.Empty(ResupplyPlanner.BuyList(next, counters));
    }

    [Fact]
    public void M6_sprint_a_trip_whose_rung_stays_buys_its_own_lines_and_goes_back()
    {
        var trip = Make(Redoubt);
        var context = trip.Context();
        context.Facts.NextRungGround = _ => null;
        var run = new LogisticsStation(forced: true).Start(context);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        Assert.Contains(trip.Travel.Requests, r => r.Purpose == TravelPurpose.Ground);
        Assert.False(trip.Logged("the next rung's ground is"));
        Assert.Equal("none", Field(run.VerdictFields(), "next_rung"));
    }

    [Fact]
    public void M6_sprint_an_errand_from_home_after_the_trip_comes_before_any_way_back()
    {
        var trip = Make(Den);
        var context = trip.Context();
        context.Facts.HomeErrandDue = _ => "the villa step writ-fetch (open) starts from home after the trip";
        var run = new LogisticsStation(forced: true).Start(context);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        Assert.DoesNotContain(trip.Travel.Requests, r => r.Purpose == TravelPurpose.Ground); // run 8: 79.9 s into the Quarters, then a recall home a second later
        Assert.True(trip.Logged("logistics: the villa step writ-fetch (open) starts from home after the trip: there is no way back; the errand starts where she stands"));
    }

    [Fact]
    public void M6_sprint_the_check_after_the_visit_reads_after_the_buff_bots_stop()
    {
        var trip = Make(Den);
        var context = trip.Context();
        context.Facts.BuffBotOn = () => true; // no line of the bot stands on her: the stop is due (and fails in the rig: no bot stands at his place)
        var run = new LogisticsStation(forced: true).Start(context);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run, 8000));

        var lines = trip.Lines.ToList();
        var bot = lines.FindIndex(l => l.Contains("logistics: the buff bot before the way back", StringComparison.Ordinal));
        var check = lines.FindIndex(l => l.Contains("logistics: check after the visit:", StringComparison.Ordinal));
        Assert.True(bot >= 0, "the bot's stop was due");
        Assert.True(check > bot, $"the check after (line {check}) reads after the bot's stop (line {bot}): what she carries with is read with the bot's lines up again");
    }

    [Fact]
    public void Past_the_cut_over_a_set_waiting_on_a_piece_in_the_bots_bank_stops_at_him_for_the_bank_alone()
    {
        // Live 2026-11-30 from 08:29 UTC: she cast all 28 of the bot's lines herself, so no trip stopped at him, and four trips planned 'armour set: fetch' with the Leather Shorts in his bank (#9): never asked back.
        var trip = Make(Den);
        var context = trip.Context();
        context.Facts.BuffBotOn = () => false; // past the cut-over
        context.Facts.BuffBotBankOn = () => true;
        var shorts = new OwnedArmour(new GearCandidate(0x80005EE3, "Leather Shorts", 0x2, 0x400, 0x800, 220, null), ArmourPlace.Koji, BankNumber: 9);
        var memory = ArmourSetMemory.For(trip.Vendor.State);
        memory.Plan = new ArmourSetPlan(ArmourSetKind.Fetch, [shorts], [], 1, "the test's set");
        var run = new LogisticsStation(forced: true).Start(context);

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run, 8000));
        Assert.True(trip.Logged("logistics: the buff bot's bank before the way back: she buffs herself, but the armour set waits on 1 piece(s) he holds"));
        Assert.True(trip.Logged("logistics: the bank-only stop ended"));
        Assert.False(trip.Logged("logistics: the buff bot before the way back")); // no buff stop: no word, no credit

        // nothing of the set in his bank: no stop at all
        var quiet = Make(Den);
        var qc = quiet.Context();
        qc.Facts.BuffBotOn = () => false;
        qc.Facts.BuffBotBankOn = () => true;
        Assert.Equal(ScenarioStatus.Succeeded, quiet.Run(new LogisticsStation(forced: true).Start(qc), 8000));
        Assert.False(quiet.Logged("the buff bot's bank before the way back"));
    }
}

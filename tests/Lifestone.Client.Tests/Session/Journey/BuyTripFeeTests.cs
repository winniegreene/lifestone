using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.ServerTools;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The owner's ruling of 2026-11-23 (she carries a lot of Platinum Scarabs): the buy-trip's fee mode (<see cref="BuyTripRule.FeeDecide"/>, <see cref="BuyTripStation.FeeArgument"/>), the stop the bot's stop makes for the fee's
/// scarabs: due under the fee line's trip line from the fee's level, to the keep a buy reads, never into the villa's reserve, at the line's own archmage (Archmage Sammam al-Ashiz of Uziz, 15,500 each). The station over
/// the scripted shops of <see cref="LogisticsStationTests.Trip"/>: a built character's budgeted teleport buys to the keep and recalls home; the climber's way is the Town Network to the line's archmage alone.
/// </summary>
public sealed class BuyTripFeeTests(ITestOutputHelper output)
{
    private const string Outskirts = "holtburg-outskirts";
    private const uint Sammam = 1824;
    private const uint MiscType = 0x80;

    private static TownStockLine Line => GroundCatalog.Get(Outskirts).TownStockOf(BuffBotWire.FeeWcid)!;

    private static FeeKeep Keep(long purse, long villa = 2_100_000) => BuffBotFee.KeepNow(15_500, purse, 25_000, villa + 1_566_091, villa);

    [Fact]
    public void Under_the_trip_line_from_level_60_the_fee_stop_buys_to_the_keep_at_the_lines_own_archmage()
    {
        var rich = BuffBotRule.Pays(74) ? BuyTripRule.FeeDecide(Line, 0, Keep(19_014_255), 74, ScrivenerCatalog.Default) : null; // run 17's purse at its trip's end (the villa line, 01:43:57.481 UTC)
        output.WriteLine(rich!.Why);
        Assert.Equal((BuyTripKind.Due, "fee:due", 0, BuffBotFee.Lot, BuffBotFee.RichKeep, Sammam, "Uziz", 15_500), (rich.Kind, rich.Token, rich.Held, rich.Want, rich.Line!.Keep, rich.Seller!.Wcid, rich.Place!.Town, rich.CatalogPrice)); // one lot toward the keep of 250
        Assert.Null(rich.Arrival); // no ground calls Uziz home: the catalog's places are the town

        var plain = BuyTripRule.FeeDecide(Line, 3, Keep(6_000_000), 74, ScrivenerCatalog.Default);
        Assert.Equal((BuyTripKind.Due, BuffBotFee.Lot, BuffBotFee.BaseKeep), (plain.Kind, plain.Want, plain.Line!.Keep)); // spare under the test: one lot toward the keep of 100
    }

    [Fact]
    public void At_the_trip_line_under_the_fees_level_or_with_no_town_line_no_stop_is_due()
    {
        var keep = Keep(19_014_255);
        Assert.Equal((BuyTripKind.NotDue, "fee:holds"), Tok(BuyTripRule.FeeDecide(Line, Line.TripUnder, keep, 74, ScrivenerCatalog.Default)));
        Assert.Equal((BuyTripKind.NotDue, "fee:under-level"), Tok(BuyTripRule.FeeDecide(Line, 0, keep, BuffBotWire.FeeLevel - 1, ScrivenerCatalog.Default)));
        Assert.Equal((BuyTripKind.NotDue, "fee:no-line"), Tok(BuyTripRule.FeeDecide(null, 0, keep, 74, ScrivenerCatalog.Default)));
    }

    [Fact]
    public void A_budget_that_does_not_reach_the_trip_line_past_the_villas_reserve_is_the_stop_purse_short()
    {
        // The purse less the coin floor and the villa's 2,100,000 leaves 50,000: three at 15,500, one short of the trip line 4.
        var keep = Keep(25_000 + 2_100_000 + 50_000);
        Assert.Equal(50_000, keep.Budget);
        var d = BuyTripRule.FeeDecide(Line, 0, keep, 74, ScrivenerCatalog.Default);
        Assert.Equal((BuyTripKind.Stop, "purse-short"), Tok(d));
        Assert.Contains("the budget 50000 pays 3 at 15500, fewer than the 4 to the trip line", d.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_built_character_with_no_scarab_goes_to_Sammam_buys_to_the_keep_and_recalls_home()
    {
        var trip = Make(coins: 2_000_000);
        var run = new BuyTripStation(memory: new BuyTripMemory(), fee: true).Start(Context(trip, teleports: 1));

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        var line = Assert.Single(trip.Lines, l => l.Contains(BuyTripStation.LinePrefix + " ", StringComparison.Ordinal));
        output.WriteLine(line);
        var want = BuffBotFee.Lot; // one lot a visit, toward this purse's keep of 100
        Assert.EndsWith(string.Create(CultureInfo.InvariantCulture, $"scarab=Platinum_Scarab town=Uziz vendor=1824 want={want} bought={want} price=15500 purse_before=2000000 purse_after={2_000_000 - (want * 15_500)} travel=budgeted-teleport ok=yes reason=bought left=yes"), line, StringComparison.Ordinal);
        Assert.Equal([TravelPurpose.Ground, TravelPurpose.Vendor, TravelPurpose.Home], trip.Travel.Requests.Select(r => r.Purpose));
        Assert.Equal(want, GearInventory.CountOf(trip.Vendor.State, [], BuffBotWire.FeeWcid));
        Assert.True(trip.Logged("buy-trip: decide: Due fee:due: Platinum Scarab: 0 held, the trip line 4; keep 100: her spare money "));
    }

    [Fact]
    public void The_climbers_fee_stop_goes_by_the_Town_Network_to_the_lines_own_archmage()
    {
        var trip = Make(coins: 2_000_000);
        var run = new BuyTripStation(memory: new BuyTripMemory(), fee: true).Start(Context(trip, teleports: 0));

        Assert.Equal(ScenarioStatus.Failed, trip.Run(run)); // this rig has no portal object: the first hop fails by name

        Assert.True(trip.Logged("buy-trip: by the Town Network (no teleport budget, D40): chose Archmage Sammam al-Ashiz in Uziz: hops holtburg-to-network,network-to-uziz"), string.Join(" | ", trip.Lines.Where(l => l.Contains("buy-trip", StringComparison.Ordinal))));
        Assert.StartsWith("buy-trip:hop:holtburg-to-network:", run.Failure, StringComparison.Ordinal);
        Assert.DoesNotContain(trip.Travel.Requests, r => r.Purpose == TravelPurpose.Ground); // no teleport for the climber (D40)
    }

    [Fact]
    public void The_factory_makes_the_fee_mode_from_the_autopilots_spec()
    {
        var catalog = JourneyStations.Create(JourneyPlans.Mage, [], null);
        Assert.True(Assert.IsType<BuyTripStation>(catalog.Create(Lifestone.Client.Session.Autopilot.AutopilotScenario.FeeTripSpec)).Fee);
        Assert.False(Assert.IsType<BuyTripStation>(catalog.Create(Lifestone.Client.Session.Autopilot.AutopilotScenario.BuyTripSpec)).Fee);
    }

    private static (BuyTripKind, string) Tok(BuyTripDecision d) => (d.Kind, d.Token);

    /// <summary>The 250,000 trade note (<c>PurseNotes.All</c>).</summary>
    private static PurseNote Big => PurseNotes.All.Single(n => n.Value == 250_000);

    /// <summary>Junk in the main pack until her packs have <paramref name="free"/> free slots, as ACE counts them.</summary>
    private static void FreeSlots(LogisticsStationTests.Trip trip, int free)
    {
        var now = Lifestone.Client.Session.Quartermaster.PackView.AllPacksLessFociFree(trip.Vendor.State) ?? Lifestone.Client.Session.Quartermaster.PackView.MainPackFree(trip.Vendor.State);
        for (var i = 0; i < now - free; i++)
        {
            trip.Own("Pea", 99_000 + (uint)i, MiscType, 1);
        }

        trip.Vendor.R.Tick();
        Assert.Equal(free, Lifestone.Client.Session.Quartermaster.PackView.AllPacksLessFociFree(trip.Vendor.State));
    }

    [Fact]
    public void A_lot_paid_from_trade_notes_goes_in_chunks_her_free_slots_carry()
    {
        // No coin, 18 notes of 250,000 and 14 free slots: a note pays out 10 coin stacks, so the lot of 25 (387,500, 16 stacks at once) goes as 16 and then 9, one note each.
        var trip = Make(coins: 0, mask: VendorStock.PromissoryNoteType);
        for (var i = 0; i < 18; i++)
        {
            trip.Own(Big.Name, Big.Wcid, VendorStock.PromissoryNoteType, (uint)Big.Value);
        }

        FreeSlots(trip, 14);
        var run = new BuyTripStation(memory: new BuyTripMemory(), fee: true).Start(Context(trip, teleports: 1));

        Assert.Equal(ScenarioStatus.Succeeded, trip.Run(run));

        Assert.Equal(BuffBotFee.Lot, GearInventory.CountOf(trip.Vendor.State, [], BuffBotWire.FeeWcid));
        Assert.Equal(2, trip.Shops.Buys);
        Assert.Equal(0, trip.Shops.SlotRefusals); // no sale was refused for its payout
        Assert.True(trip.Logged("buy-trip: chunk 1: note: the coin 0 and one note of at most 250000 (10 coin stack(s) and its split) pay 16 of the 25 left (248000)"));
        Assert.True(trip.Logged("buy-trip: chunk 2: note: the coin 2000 and one note of at most 250000 (10 coin stack(s) and its split) pay 9 of the 9 left (139500)"));
        Assert.True(trip.Logged("buy-trip: check before leaving: the first chunk fits: "));
    }

    [Fact]
    public void With_no_room_for_a_notes_payout_the_fee_stop_is_named_before_she_leaves()
    {
        var trip = Make(coins: 0, mask: VendorStock.PromissoryNoteType);
        for (var i = 0; i < 18; i++)
        {
            trip.Own(Big.Name, Big.Wcid, VendorStock.PromissoryNoteType, (uint)Big.Value);
        }

        FreeSlots(trip, 2); // the smallest note held, the purse's 10,000, needs 3: its payout, its split and one stack of the ware
        var run = new BuyTripStation(memory: new BuyTripMemory(), fee: true).Start(Context(trip, teleports: 1));

        Assert.Equal(ScenarioStatus.Failed, trip.Run(run));

        Assert.StartsWith("buy-trip:pack-full: before leaving for Uziz: the coin 0 pays none at 15500, and the smallest note held, 10000, pays out 1 coin stack(s) of 25000: with its split and one stack of the ware it needs 3 free slots, and 2 are free", run.Failure, StringComparison.Ordinal);
        Assert.Empty(trip.Travel.Requests); // no trip is made
        Assert.EndsWith(" left=no", run.VerdictFields().Split(" why=")[0], StringComparison.Ordinal);
    }

    /// <summary>The outskirts' trip world at its home with no scarab, and Sammam at his catalog place with his two scarabs at his price (their MaxStackSize 100 on his rows; <paramref name="mask"/>: what his counter buys).</summary>
    private LogisticsStationTests.Trip Make(int coins, uint mask = 0)
    {
        var trip = new LogisticsStationTests.Trip(Outskirts, coins, inGround: false).WithOutput(output);
        trip.Vendor.R.PrivateInt(PlayerQualities.LevelProperty, 74);
        var seller = ScrivenerCatalog.Default.ScarabSellers.Single(s => s.Wcid == Sammam);
        var place = seller.Places.Single();
        trip.Vendor.PlaceAt(place.Guid, seller.Name, place.Cell, place.Point, 3f, seller.Wcid);
        var shop = trip.Shops.Add(place.Guid, mask);
        shop.MaxStacks[BuffBotWire.FeeWcid] = 100;
        uint row = 0x80009000;
        foreach (var sale in seller.Sells)
        {
            shop.Rows.Add((-1, ++row, sale.Name, sale.ScarabWcid, MiscType, seller.PriceOf(sale.Value)));
        }

        trip.Vendor.R.Tick();
        return trip;
    }

    private static JourneyContext Context(LogisticsStationTests.Trip trip, int teleports) => new()
    {
        Facts = new JourneyFacts { TeleportBudget = teleports },
        Character = MageTemplate.ClimberName,
        Account = "test",
        Log = trip.Vendor.H.Log,
        Travel = trip.Travel,
        Spells = new Dictionary<uint, SpellInfo>(),
        Dungeon = trip.Ground,
    };
}

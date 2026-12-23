using System.Numerics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// The bot's trip for tapers (<see cref="BotShopTrip"/>) on the scripted vendor (<see cref="VendorRig"/>, <see cref="ScriptedShop"/>: ACE's own writers and the real decoder) with a scripted walker: to the shop, the buy up to
/// <see cref="BuffBotWire.RestockTo"/>, a trade note changed when the coin is short, and back; whatever fails, he still walks back and the trip names it.
/// </summary>
public sealed class BotShopTripTests
{
    private const uint TaperRow = 0x80006001, Tapers = 0x80007001, Notes = 0x80007002, Pack = 0x80007003;
    private const uint ComponentType = 0x1000;
    private const uint CindrueMask = 831488; // her MerchandiseItemTypes (world weenie 2304, a read-only SELECT): components and trade notes among them
    private const int Price = 30; // the scripted shop sells at rate 1.0, so the row's Value is the price

    private sealed class Leg(string? failure) : ITravelLeg
    {
        public TravelMeans Means => TravelMeans.Run;

        public TravelStatus Step(IGameSessionView session, double now) => failure is null ? TravelStatus.Arrived : TravelStatus.Failed;

        public string? Failure => failure;

        public string Fields => string.Empty;

        public void Pause()
        {
        }

        public void Resume(double now)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class Bot
    {
        public Bot(int coins, int tapers, int notes = 0, bool vendorInView = true)
        {
            Rig = new VendorRig(coins);
            Shops = new ScriptedShop(Rig);
            var shop = Shops.Add(BuffBotWire.CindrueGuid, CindrueMask);
            shop.Rows.Add((-1, TaperRow, "Prismatic Taper", BuffBotWire.TaperWcid, ComponentType, Price));
            shop.MaxStacks[BuffBotWire.TaperWcid] = 1000;
            if (vendorInView)
            {
                Rig.Place(BuffBotWire.CindrueGuid, BuffBotWire.CindrueName, x: 8, y: 20);
            }

            Rig.Arrive(Tapers, "Prismatic Taper", BuffBotWire.TaperWcid, ComponentType, (uint)tapers, (ushort)tapers, 1000);
            Rig.Put(Tapers);
            if (notes > 0)
            {
                Rig.Arrive(Pack, "Pack", BotKit.PackWcid, 0x200, 65);
                Rig.Put(Pack, containerType: 1);
                Rig.Arrive(Notes, "Trade Note (250,000)", BotKit.NoteWcid, VendorStock.PromissoryNoteType, (uint)(250_000 * notes), (ushort)notes, 250);
                Rig.Put(Notes, Pack);
            }

            Rig.Tick();
            View = new J3aView(Rig.R);
            Trip = new BotShopTrip(Walk, BotPost.Koji.Destination, BotPost.WalkRange, Lines.Add);
        }

        public VendorRig Rig { get; }

        public ScriptedShop Shops { get; }

        public J3aView View { get; }

        public BotShopTrip Trip { get; }

        public List<string> Lines { get; } = [];

        public List<TravelRequest> Walks { get; } = [];

        /// <summary>The walk (0 the first) that fails, or -1.</summary>
        public int FailedWalk { get; set; } = -1;

        public int Held(uint wcid) => GearInventory.CountOf(Rig.State, [], wcid);

        public ScenarioStatus Run()
        {
            for (var i = 0; i < 2000; i++)
            {
                var status = Trip.Step(View, View.Clock.Now);
                if (status != ScenarioStatus.Running)
                {
                    return status;
                }

                Rig.Tick(0.25);
                Shops.Pump();
                Rig.Tick();
            }

            Assert.Fail("the trip did not end in 2000 frames: " + string.Join(" | ", Lines));
            return ScenarioStatus.Failed;
        }

        private Leg Walk(IGameSessionView session, TravelRequest request, double now)
        {
            Walks.Add(request);
            return new Leg(Walks.Count - 1 == FailedWalk ? "travel:run:stuck" : null);
        }
    }

    [Fact]
    public void Wren_rechecks_the_pack_shortfall_at_Renald_and_returns_to_her_post()
    {
        var rig = new VendorRig();
        var vendor = WrenStorage.Shop;
        rig.Place(vendor.Guid, vendor.Name, x: 8, y: 20);
        var shops = new ScriptedShop(rig);
        var shop = shops.Add(vendor.Guid, VendorRig.RenaldMask);
        var ware = vendor.Sells.Single(w => w.Wcid == BotKit.PackWcid);
        shop.Rows.Add((-1, TaperRow, ware.Name, ware.Wcid, 0x200, ware.Price));
        shop.ContainerTypes[ware.Wcid] = 1;
        rig.Arrive(Pack, "Sack", 166, 0x200, 65);
        rig.Put(Pack, containerType: 1);
        rig.Tick();
        Assert.Equal(5, WrenStorage.Order(rig.State)!.Count);

        var walks = new List<TravelRequest>();
        var post = BotPost.Wren.Destination;
        var trip = new BotShopTrip((_, request, _) =>
        {
            walks.Add(request);
            return new Leg(null);
        }, post, BotPost.WalkRange, _ => { }) { Order = new(WrenStorage.Shop, WrenStorage.Order) };

        for (var i = 0; i < 4; i++)
        {
            var pack = rig.NextGuid();
            rig.Arrive(pack, ware.Name, ware.Wcid, 0x200, 65);
            rig.Put(pack, containerType: 1);
        }
        rig.Tick();
        var view = new J3aView(rig.R);
        var result = ScenarioStatus.Running;
        for (var i = 0; i < 400 && result == ScenarioStatus.Running; i++)
        {
            result = trip.Step(view, view.Clock.Now);
            rig.Tick(0.25);
            shops.Pump();
            rig.Tick();
        }

        Assert.Equal(ScenarioStatus.Succeeded, result);
        Assert.Equal(2, walks.Count);
        Assert.Equal(post, walks[1].Destination);
        Assert.Equal(BotPost.WalkRange, walks[1].Range);
        Assert.Equal(1, trip.Bought);
        Assert.Equal(10_000 - ware.Price, rig.State.Self.Qualities.CoinValue);
        Assert.Null(WrenStorage.Order(rig.State));
    }

    private static void AssertThereAndBack(Bot bot)
    {
        Assert.Equal(2, bot.Walks.Count);
        Assert.Equal((TravelPurpose.Vendor, BuffBotWire.ShopCell), (bot.Walks[0].Purpose, bot.Walks[0].Destination.Location.Position.CellId));
        Assert.Equal(new Vector3(BuffBotWire.ShopX, BuffBotWire.ShopY, BuffBotWire.ShopZ), bot.Walks[0].Destination.Location.Position.Local);
        Assert.Equal((TravelPurpose.Spot, BuffBotWire.Cell), (bot.Walks[1].Purpose, bot.Walks[1].Destination.Location.Position.CellId));
        Assert.Equal(BotPost.Koji.Destination, bot.Walks[1].Destination);
        Assert.Equal(BotPost.WalkRange, bot.Walks[1].Range);
    }

    [Fact]
    public void Under_the_line_he_walks_to_the_shop_buys_up_to_a_stack_and_walks_back()
    {
        var bot = new Bot(coins: 50_000, tapers: BuffBotWire.RestockUnder - 1);

        Assert.Equal(ScenarioStatus.Succeeded, bot.Run());

        AssertThereAndBack(bot);
        Assert.Equal((751, BuffBotWire.RestockTo), (bot.Trip.Bought, bot.Held(BuffBotWire.TaperWcid)));
        Assert.Equal(50_000 - (751 * Price), bot.Rig.State.Self.Qualities.CoinValue);
        Assert.Null(bot.Trip.Failure);
    }

    [Fact]
    public void With_his_coin_short_one_trade_note_is_changed_and_the_rest_are_kept()
    {
        var bot = new Bot(coins: 1_000, tapers: BuffBotWire.RestockUnder - 1, notes: BotKit.NoteCount);

        Assert.Equal(ScenarioStatus.Succeeded, bot.Run());

        Assert.Equal((BuffBotWire.RestockTo, BotKit.NoteCount - 1), (bot.Held(BuffBotWire.TaperWcid), bot.Held(BotKit.NoteWcid)));
        Assert.Equal(1_000 + 250_000 - (751 * Price), bot.Rig.State.Self.Qualities.CoinValue);
    }

    [Theory]
    [InlineData(0, "the walk to the shop failed")]
    [InlineData(1, "the walk back failed")]
    public void A_failed_walk_is_named_and_he_still_walks_back(int failed, string why)
    {
        var bot = new Bot(coins: 50_000, tapers: 100) { FailedWalk = failed };

        Assert.Equal(ScenarioStatus.Failed, bot.Run());

        AssertThereAndBack(bot);
        Assert.StartsWith(why, bot.Trip.Failure, StringComparison.Ordinal);
        Assert.Equal(bot.Trip.Failure, bot.Trip.Summary);
        Assert.Equal(failed == 0 ? 0 : 900, bot.Trip.Bought);
    }

    [Fact]
    public void With_the_vendor_not_in_view_nothing_is_bought_and_he_walks_back()
    {
        var bot = new Bot(coins: 50_000, tapers: 100, vendorInView: false);

        Assert.Equal(ScenarioStatus.Failed, bot.Run());

        AssertThereAndBack(bot);
        Assert.Contains(BuffBotWire.CindrueName + " is not in view", bot.Trip.Failure, StringComparison.Ordinal);
        Assert.Equal((0, 100), (bot.Trip.Bought, bot.Held(BuffBotWire.TaperWcid)));
    }
}

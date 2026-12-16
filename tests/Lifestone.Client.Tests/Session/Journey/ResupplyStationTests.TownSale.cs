using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The town stop's sale (docs/session.md section 149, "The town stop's sale"): the catalog's station for it is the trip's own sale with no count and no buys, walks only to the vendors of the home town that buy what the verdict sells,
/// and walks nowhere when none does. The station is made from the catalog by its kind's name, as the autopilot asks for it.
/// </summary>
public sealed partial class ResupplyStationTests
{
    /// <summary>
    /// A Black Garnet (weenie 2394, a gem: of Holtburg's vendors only Monyra's mask takes it) of <paramref name="burden"/> with a guid of this file's own range: the rigs' guid counters give every test the same guids, so each test's gems keep to a range of this file's own.
    /// </summary>
    private static uint OwnGem(Home home, uint index, ushort burden)
    {
        var guid = 0x8F7E0000 + index;
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Black Garnet", itemType: 0x800);
        home.Vendor.H.R.Reducer.OnCreateObject(
            home.Vendor.H.R.Context,
            basis with { Weenie = basis.Weenie with { Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.Value | WeenieHeaderFlags.Burden, WeenieClassId = 2394, ContainerId = VendorRig.Player, Value = 373, Burden = burden } },
            isUpdate: false);
        home.Vendor.Put(guid);
        return guid;
    }

    /// <summary>
    /// The catalog's town stop station with looting on, as the autopilot's run asks for it: the trip's own sale (the session's sale memory, gear and loot on) with the stop named by the spec. The test's session is its own,
    /// so the memory the stop reads is the test's alone.
    /// </summary>
    private static ResupplyRun TownStop(Home home, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo>? spells = null)
    {
        var station = Assert.IsType<ResupplyStation>(JourneyStations.Create(JourneyPlans.Mage, ["--fight-loot=on"], null).Create(new StationSpec(StationKinds.TownSale, StationKinds.TownSale, null, 600)));
        Assert.Equal((StationKinds.TownSale, true, true, null), (station.Options.Stop, station.Options.Loot, station.Options.Gear, station.Options.Kit));
        Assert.True(station.Options.SessionMemory);
        Assert.Null(station.Options.Memory);
        return spells is null ? home.Start(station) : home.Start(station.Options, spells);
    }

    [Theory]
    [InlineData(StationKinds.Resupply)]
    [InlineData(StationKinds.TownSale)]
    [InlineData(StationKinds.Logistics)]
    public void The_journeys_visits_share_the_sessions_memory(string kind)
    {
        var station = JourneyStations.Create(JourneyPlans.Mage, ["--fight-loot=on"], null).Create(new StationSpec(kind, kind, null, 600));
        var options = station is LogisticsStation logistics ? logistics.Resupply : Assert.IsType<ResupplyStation>(station).Options;
        Assert.True(options.SessionMemory);
        Assert.Null(options.Memory);

        var home = new Home(Barracks, 1_000);
        var run = home.Start(new ResupplyStation(options));
        home.Run(run, 1);

        Assert.Same(Lifestone.Client.Session.Quartermaster.SaleDesk.For(home.Vendor.H.State).Memory, run.Memory);
    }

    [Fact]
    public void A_visit_with_no_memory_and_no_flag_remembers_for_itself_alone_and_an_explicit_memory_wins()
    {
        var home = new Home(Barracks, 1_000);
        var run = home.Start(new ResupplyOptions());
        home.Run(run, 1);
        Assert.NotSame(Lifestone.Client.Session.Quartermaster.SaleDesk.For(home.Vendor.H.State).Memory, run.Memory);
        Assert.Same(run.Memory, run.Memory);

        var own = new SaleMemory();
        var explicitHome = new Home(Barracks, 1_000);
        var explicitRun = explicitHome.Start(new ResupplyOptions(Memory: own, SessionMemory: true));
        explicitHome.Run(explicitRun, 1);
        Assert.Same(own, explicitRun.Memory);
    }

    [Fact]
    public void A_town_stop_sells_what_the_verdict_sells_at_the_one_home_vendor_that_buys_it_and_buys_nothing()
    {
        var home = new Home(Barracks, 1_000, held: l => l.TripUnder - 1); // every stock line under its trip line: a trip would buy here
        var garnets = Enumerable.Range(0, 3).Select(i => OwnGem(home, (uint)i, 10)).ToList();
        var odd = home.Own("Odd Thing", 9_999, 0x4000000, 50); // a type no vendor of Holtburg buys
        var run = TownStop(home);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1_200));

        var visit = Assert.Single(run.Visits);
        Assert.Equal("Monyra the Jeweler", visit.Vendor.Name);
        Assert.True(visit.Sell);
        Assert.Empty(visit.Buys);
        Assert.Equal(3, run.Sold);
        Assert.Equal(0, run.Bought);
        Assert.Empty(run.BuyList);
        Assert.All(home.Travel.Requests, r => Assert.True(r.Purpose == TravelPurpose.Bind || r.Destination.Name == visit.Vendor.Name, r.Destination.Name)); // the step off the lifestone, or the one buyer
        Assert.All(garnets, g => Assert.False(home.Vendor.State.Self.Inventory.Contains(g)));
        Assert.True(home.Vendor.State.Self.Inventory.Contains(odd));
        Assert.True(home.Logged("town sale: town-sale: the trip's own sale at the vendors of Holtburg, with no count and no buys"));
        Assert.False(home.Logged("resupply: buy list"), "no stock is counted or planned");
    }

    /// <summary>
    /// A town stop's coin over the float becomes notes after its sale, as a trip's does (<c>ResupplyRun.ConvertCoin</c>). Reload m6r16i (2026-12-14 22:44:27 UTC): a town stop sold 19 items for 303,467 pyreals and she
    /// left with 332,241 in coin, 14 stacks of 25,000.
    /// </summary>
    [Fact]
    public void A_town_stop_turns_the_coin_over_the_float_into_notes_after_its_sale()
    {
        var home = new Home(Barracks, 400_000, held: l => l.TripUnder - 1);
        OwnGem(home, 0, 10);
        var run = TownStop(home);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1_200));

        Assert.Equal(1, run.Sold);
        Assert.True(run.NotesBought > 0, run.VerdictFields());
        Assert.Equal(0, run.Bought); // no stock is bought at a town stop: the notes are the purse, not a buy
        Assert.True(home.Logged("purse: done at "));
    }

    /// <summary>
    /// Every stop that sells wears after its sale (<c>ResupplyRun.WearAfterSale</c>), the town stop as the trip's resupply (the trip's is proved by
    /// <see cref="M6_2_b_a_one_caster_climber_buys_the_floor_Wand_at_Cindrue_beside_the_kit_and_the_equip_pass_reads_casters_2"/>). Run m6r11 (2026-12-11 02:07:53 UTC): the town stop's outfit search picked two rings for her
    /// empty ring places, the keep held them "as worn", no equip pass followed, and the bot's stop banked them at 02:10:42.
    /// </summary>
    [Fact]
    public void A_town_stop_runs_the_equip_pass_after_its_sale_as_the_trip_does()
    {
        var home = new Home(Barracks, 1_000, held: l => l.TripUnder - 1);
        OwnGem(home, 0, 10);
        var run = TownStop(home);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1_200));

        Assert.StartsWith("equip pass: worn=", run.EquipLine, StringComparison.Ordinal);
        Assert.True(home.Logged("equip pass: worn="));
    }

    [Fact]
    public void A_town_stop_where_no_vendor_of_the_town_buys_anything_sells_nothing_and_walks_nowhere()
    {
        var home = new Home(Barracks, 1_000, held: l => l.TripUnder - 1);
        var odd = home.Own("Odd Thing", 9_999, 0x4000000, 50);
        var run = TownStop(home);

        Assert.Equal(ScenarioStatus.Succeeded, home.Run(run, 1_200));

        Assert.Empty(run.Visits);
        Assert.Empty(home.Travel.Requests);
        Assert.Equal((0, 0L, 0), (run.Sold, run.Bought, home.Shops.Sells));
        Assert.True(home.Vendor.State.Self.Inventory.Contains(odd));
        Assert.True(home.Logged("town sale: town-sale: nothing for a vendor of Holtburg: no walk"));
    }

    /// <summary>
    /// The live log's shape (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>, 18:11:32 UTC: "burden=19298 sell_loot=3845 ... capacity=18300"; 18:14:05: the audit's "burden 108% of the capacity" at home): Strength 122 (150 x 122 = 18,300,
    /// <c>EncumbranceSystem.EncumbranceCapacity</c>), 19,764 burden (108%), of which 3,845 is gems the verdict sells.
    /// </summary>
    [Fact]
    public void The_stops_read_names_the_buyer_its_distance_and_the_load_before_and_after_and_sells_nothing_from_another_town()
    {
        var home = new Home(Barracks, 1_000, description: new PlayerDescriptionMsg { Attributes = [new AttributeDesc(1, 0, 122, 0)] });
        for (var i = 0u; i < 5; i++)
        {
            OwnGem(home, 0x10 + i, 769); // 5 x 769 = 3,845
        }

        home.Vendor.R.PrivateInt(PlayerInventory.EncumbranceProperty, 19_764);
        var state = home.Vendor.State;

        var plan = TownSale.Read(state, home.Ground, "home after recall-home");

        Assert.True(plan.Sells, plan.Line);
        var buyer = Assert.Single(plan.Buyers);
        Assert.Equal(("Monyra the Jeweler", 5, 3_845L), (buyer.Vendor.Name, buyer.Items, buyer.Burden));
        var lifestone = ResupplyPlanner.WorldMetres(home.Ground.Home.LifestoneCell, home.Ground.Home.LifestonePoint);
        Assert.Equal(Vector2.Distance(lifestone, ResupplyPlanner.WorldMetres(buyer.Vendor.Cell, buyer.Vendor.Point)), buyer.Metres, 3);
        Assert.Equal((19_764L, 18_300L, 108, 87), (plan.Burden, plan.Capacity, plan.LoadPercent, plan.LoadAfterPercent)); // 15,919 of 18,300 after
        Assert.StartsWith("town-sale-shadow: stop=home after recall-home town=Holtburg items=5 burden=3845 load=108%->87% (19764 of 18300 -> 15919) ", plan.ShadowLine, StringComparison.Ordinal);
        Assert.Contains($"Monyra the Jeweler (5 items, burden 3845, {buyer.Metres:0} m)", plan.ShadowLine, StringComparison.Ordinal);

        home.Vendor.StandAt(0x7D640013, new Vector3(12, 12, 0)); // another town's landblock
        var away = TownSale.Read(state, home.Ground, "elsewhere");
        Assert.False(away.Sells);
        Assert.Empty(away.Buyers);
        Assert.Contains("not in Holtburg: no vendor of another town is asked", away.NoSale, StringComparison.Ordinal);
    }
}

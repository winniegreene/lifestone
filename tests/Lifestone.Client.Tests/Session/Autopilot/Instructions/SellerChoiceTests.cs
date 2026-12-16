using System.Collections.Immutable;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Xunit.Abstractions;
using Kinds = Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>
/// Which seller an errand stands at (docs/instructions.md section 4, the buy and get rows). A vendor's stand carries his world guid, so the town trip's lever-door check (<see cref="TownNetworkTrip.Judge"/>, lever-doors.json) sees
/// him: a vendor behind a door that opens only by its lever is never the default seller, and a named one is refused <c>lever-door:&lt;key&gt;</c>. Among the sellers, her run's ground's home place comes first, then where she stands.
/// Every vendor, ware, door, ground and place is read from the catalogs; the purse and the character's level are placeholders.
/// </summary>
public sealed class SellerChoiceTests(ITestOutputHelper output)
{
    private static TravelRoutes Routes => TravelRoutes.Default;

    [Fact]
    public void A_vendors_stand_carries_his_guid_and_no_default_seller_stands_behind_a_lever_door()
    {
        Assert.All(PlaceStands.Vendors.Where(v => v.Stand is not null), v => Assert.Equal(v.Guid, v.Stand!.Guid));
        Assert.All(PlaceStands.Targets.Where(t => t.Stand is not null), t => Assert.Equal(0u, t.Stand!.Guid)); // a quest target is named by its weenie: no guid

        var gated = PlaceStands.Vendors.Where(v => v.Stand is not null && LeverDoors.Default.Before(v.Guid) is not null).ToList();
        Assert.NotEmpty(gated); // Fort Tethana's Grand Masters (lever-doors.json fort-tethana-gate's behind list)
        foreach (var ware in PlaceStands.Vendors.SelectMany(v => v.Sells).Select(w => w.Wcid).Distinct())
        {
            Assert.All(PlaceStands.VendorsSelling(ware), s => Assert.Null(LeverDoors.Default.Before(s.Guid)));
        }
    }

    [Fact]
    public void The_default_seller_of_every_level_VI_scroll_is_one_she_can_reach()
    {
        var sixes = ScrivenerCatalog.Default.Spells.Where(s => s.Level == 6).ToList();
        Assert.NotEmpty(sixes);
        foreach (var spell in sixes)
        {
            var stand = PlaceStands.VendorsSelling(spell.ScrollWcid).FirstOrDefault();
            output.WriteLine($"{spell.Name} ({spell.ScrollWcid}): {stand?.Key ?? "no routed seller"} 0x{stand?.Guid ?? 0:X8}");
            if (stand is not null)
            {
                Assert.Null(LeverDoors.Default.Before(stand.Guid));
            }
        }
    }

    [Fact]
    public void A_named_vendor_behind_a_lever_door_is_refused_lever_door_at_the_check_and_at_the_take()
    {
        var door = LeverDoors.Default.Doors[0];
        var vendor = PlaceStands.Vendors.First(v => v.Stand is not null && door.Behind.Contains(v.Guid) && v.Sells.Count > 0);
        var scroll = vendor.Sells[0].Wcid;
        var rig = new Rig();
        rig.At(Routes.StartLifestone.Cell);

        Assert.Equal("lever-door:" + door.Key, PlaceStands.VendorRefusal(vendor.Key)!.Refusal);
        Assert.Equal("lever-door:" + door.Key, Kinds.Buy.Instance.Before(rig.Turn(Town(recall: true)), Item($"buy {scroll} 1 {vendor.Key}"))!.Token); // her book holds the recall: the walked list is the vendor and the hops out
    }

    [Fact]
    public void Her_grounds_home_place_comes_first_among_the_sellers_then_the_rest_in_the_catalog_order()
    {
        var (ground, home, ware) = HomeAwayFromTheStart();

        var sellers = PlaceStands.VendorsSelling(ware, [home]).ToList();
        Assert.Equal(home, sellers[0].PlaceKey);
        Assert.NotEqual(home, PlaceStands.VendorsSelling(ware).First().PlaceKey); // the catalog-only order (no run known) starts at the travel file's start
        Assert.Equal(PlaceStands.VendorsSelling(ware).OrderBy(s => s.PlaceKey == home ? 0 : 1).Select(s => s.Key), sellers.Select(s => s.Key));
        Assert.Equal(home, ItemSources.OfPreferring(ware, null, [home], out var refusal)!.Vendor!.PlaceKey);
        Assert.Null(refusal);

        var rig = new Rig();
        rig.At(Routes.StartLifestone.Cell);
        var order = Kinds.Go.SellerOrder(rig.Turn(Town(recall: false, homeIsStart: false), ground));
        Assert.Equal([home, Routes.StartPlace], order); // her ground's home, then the body's place
        Assert.Equal(home, PlaceStands.VendorsSelling(ware, order).First().PlaceKey);
    }

    [Fact]
    public void At_the_take_on_her_grounds_home_a_buy_and_a_get_naming_no_vendor_stand_at_the_seller_there()
    {
        var (ground, home, ware) = HomeAwayFromTheStart();
        var rig = new Rig();
        rig.At(ground.Home.LifestoneCell); // the take reads her at home
        var turn = rig.Turn(Town(recall: false, homeIsStart: false), ground); // no recall and a home off the travel start: a trip to the start's seller has no way home

        foreach (var line in new[] { $"buy {ware} 1", $"get {ware} 1", $"get {ware} 1 vendor" })
        {
            var item = Item(line);
            IErrandKind kind = item.Do == "buy" ? Kinds.Buy.Instance : Kinds.Get.Instance;
            Assert.Null(kind.Before(turn, item));
            var go = kind.Plan(turn, item)[0];
            Assert.Equal(home, Routes.PlaceAt((ushort)(go.Place!.Cell >> 16))?.Key);
            Assert.Equal(PlaceStands.VendorsSelling(ware, [home]).First().Wcid, go.Target!.Wcid);
        }
    }

    [Fact]
    public void After_a_go_a_buy_or_a_get_that_names_no_vendor_stands_in_the_gos_place_for_every_home_or_the_group_is_refused()
    {
        var homes = GroundCatalog.All.GroupBy(g => Routes.PlaceAt((ushort)(g.Home.LifestoneCell >> 16))?.Key).Where(g => g.Key is not null).Select(g => g.First()).ToList();
        Assert.True(homes.Count > 1, "the profiles hold one home place: the seller order cannot differ from the catalog's");
        var rig = new Rig();
        var wares = PlaceStands.Vendors.SelectMany(v => v.Sells).Select(w => w.Wcid).Distinct().Where(w => PlaceStands.VendorsSelling(w).Any()).ToList();
        var (accepted, refused) = (0, 0);
        var strays = new List<string>();
        foreach (var ground in homes)
        {
            rig.At(ground.Home.LifestoneCell);
            var turn = rig.Turn(Town(recall: true), ground);
            foreach (var ware in wares)
            {
                foreach (var place in PlaceStands.VendorsSelling(ware).Select(s => s.PlaceKey).Distinct())
                {
                    foreach (var act in new[] { $"buy {ware} 1", $"get {ware} 1" })
                    {
                        if (Kinds.Go.GroupRefusal([new InstructItem(1, "go", "go " + place, default), new InstructItem(2, act.Split(' ')[0], act, default)]) is { } refusal)
                        {
                            Assert.Equal("go-alone:no-purpose", refusal.Refusal);
                            refused++;
                            continue;
                        }

                        accepted++;
                        var item = Item(act);
                        IErrandKind kind = item.Do == "buy" ? Kinds.Buy.Instance : Kinds.Get.Instance;
                        var stands = Routes.PlaceAt((ushort)(kind.Plan(turn, item)[0].Place!.Cell >> 16))?.Key;
                        if (stands != place)
                        {
                            strays.Add($"[go {place}, {act}] on {ground.Key}: the take stands in {stands}");
                        }
                    }
                }
            }
        }

        output.WriteLine($"{accepted} accepted, {refused} refused over {homes.Count} home places and {wares.Count} wares");
        Assert.True(accepted > 0 && refused > 0, $"{accepted} accepted, {refused} refused");
        Assert.True(strays.Count == 0, string.Join("\n", strays.Take(10)));
    }

    [Fact]
    public void A_go_before_a_buy_naming_no_vendor_of_a_ware_sold_in_several_places_is_refused_and_names_the_vendor_there()
    {
        var (_, home, ware) = HomeAwayFromTheStart(); // sold at the start and at a ground's home
        var start = Routes.StartPlace;
        var there = PlaceStands.VendorsSelling(ware, [start]).First();

        var refusal = Kinds.Go.GroupRefusal([new InstructItem(1, "go", "go " + start, default), new InstructItem(2, "buy", $"buy {ware} 1", default)]);
        Assert.NotNull(refusal);
        Assert.Equal(("go-alone:no-purpose", 1), (refusal.Value.Refusal, refusal.Value.Item));
        Assert.Contains("names no vendor", refusal.Value.Detail, StringComparison.Ordinal);
        Assert.Contains(home, refusal.Value.Detail, StringComparison.Ordinal);
        Assert.Contains($"buy {ware} 1 {there.Key}", refusal.Value.Detail, StringComparison.Ordinal);
        Assert.Null(Kinds.Go.GroupRefusal([new InstructItem(1, "go", "go " + start, default), new InstructItem(2, "buy", $"buy {ware} 1 {there.Key}", default)]));
        Assert.Null(Kinds.Go.GroupRefusal([new InstructItem(1, "buy", $"buy {ware} 1", default)])); // a buy alone goes by its own go

        var single = PlaceStands.Vendors.SelectMany(v => v.Sells).Select(w => w.Wcid).First(w => PlaceStands.VendorsSelling(w).Select(s => s.PlaceKey).Distinct().Count() == 1);
        Assert.Null(Kinds.Go.GroupRefusal([new InstructItem(1, "go", "go " + PlaceStands.VendorsSelling(single).First().PlaceKey, default), new InstructItem(2, "get", $"get {single} 1", default)]));
    }

    [Fact]
    public void A_ware_no_seller_she_can_reach_sells_is_refused_by_its_first_listers_own_refusal()
    {
        var unsold = PlaceStands.Vendors.SelectMany(v => v.Sells).Select(w => w.Wcid).Distinct().Where(w => !PlaceStands.VendorsSelling(w).Any()).ToList();
        Assert.NotEmpty(unsold); // the scriveners no travel place holds (TODO(m7-place-a9b3))
        foreach (var ware in unsold)
        {
            var why = PlaceStands.VendorRefusal(PlaceStands.ListedBy(ware)[0].Key)!;
            var refused = Kinds.Buy.LineRefusal([ware.ToString(System.Globalization.CultureInfo.InvariantCulture), "1"])!;
            Assert.Equal(why.Refusal, refused.Refusal);
            Assert.EndsWith(why.Detail, refused.Detail, StringComparison.Ordinal);
            Assert.Equal(why.Refusal, ItemSources.Of(ware, "vendor", out var source) is null ? source!.Refusal : null); // the get row's read, the same rule
        }
    }

    /// <summary>A ground whose home lifestone is in a travel place other than the travel file's start, and a ware a reachable vendor there and one at the start both list.</summary>
    private static (HuntingGround Ground, string Home, uint Ware) HomeAwayFromTheStart()
    {
        foreach (var ground in GroundCatalog.All)
        {
            if (Routes.PlaceAt((ushort)(ground.Home.LifestoneCell >> 16))?.Key is not { } home || home == Routes.StartPlace)
            {
                continue;
            }

            var ware = PlaceStands.Vendors.Where(v => v.PlaceKey == home).SelectMany(v => v.Sells).Select(w => w.Wcid)
                .FirstOrDefault(w => PlaceStands.VendorsSelling(w).Any(s => s.PlaceKey == home) && PlaceStands.VendorsSelling(w).First().PlaceKey == Routes.StartPlace);
            if (ware != 0)
            {
                return (ground, home, ware);
            }
        }

        throw new InvalidOperationException("no ground's home outside the travel start shares a ware with the start's vendors");
    }

    private static ErrandItem Item(string line)
    {
        Assert.True(CommandLine.TryParse(line, out var request, out var error), error);
        return new ErrandItem("t.1", request!.Name, request.Args, line);
    }

    private static TownTripInput Town(bool recall, bool homeIsStart = true) => new(Routes.StartPlace, 50, recall, homeIsStart);

    /// <summary>A described climber with a purse and the main pack, standing where the test puts her.</summary>
    private sealed class Rig
    {
        private const int Level = 30;
        private readonly VendorRig _vendor = new(100_000, new PlayerDescriptionMsg { IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, Level) });

        public Rig()
        {
            _vendor.State.Self.Name = MageTemplate.ClimberName;
            _vendor.State.Policy = Policies.Climber();
        }

        public void At(uint cell) => _vendor.StandAt(cell, new Vector3(100f, 100f, 0f));

        public OrderTurn Turn(TownTripInput town, HuntingGround? ground = null)
        {
            var context = new JourneyContext { Character = MageTemplate.ClimberName, Account = "test", Log = NullLogSink.Instance, Travel = new PlaceTravel(), Spells = new Dictionary<uint, SpellInfo>() };
            context = ground is null ? context : context.WithDungeon(ground);
            return new OrderTurn { State = _vendor.State, Level = Level, Now = DateTimeOffset.UnixEpoch, Ground = context.Dungeon, Context = context, Town = town, Reserve = 0 };
        }
    }
}

using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Terrain;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Data.World.Cells;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 villa, on the retail dats: the walks the villa's steps make, each planned and confirmed as the journey's leg plans it (<see cref="Walk"/>): the three minor-stone runs from their portal's drop to the stone
/// (the Smoldering one is <see cref="The_run_from_the_yinar_drop_reaches_the_minor_smoldering_stones_cave"/>), Holtburg's lifestone to the Agent of the Arcanum and to the Crude Lockpick's Merchant, Holtburg's
/// lifestone to the Crude Lockpick's Merchant, the purchase's last walk to each listed house's guardian, and each house's storage walks: the guardian (the house recall's arrival) to the house portal, the basement's
/// arrival to its two storage chests, and each chest back to the basement's way out. A walk no plan reaches is green only while it is pinned with its TODO (<see cref="VillaKnown"/>, or the house's own <see cref="VillaHouse.PortalWalkTodo"/>); a pin fails once the walk
/// reaches, so a fix removes it.
/// </summary>
public sealed partial class TownNetworkWalkDatTests
{
    /// <summary>
    /// The villa walks no plan reaches on this base, each with its TODO (the cause is in the test's output); none now. The Stinging cave's rooms (the stone's room 0xBA600100 lies 6 m under the mouth's 0xBA600103) are reached since the stair
    /// search's ground probe tries again from other heights (docs/wayfinding.md, "The other entrance caves"). The Shivering Stone's point lies on the land behind the igloo's inner wall, not in the room its world row names
    /// (<see cref="WritFacts.Caves"/>), so its run is outdoors. A house's walk to its portal is pinned in its own facts (<see cref="VillaHouse.PortalWalkTodo"/>).
    /// </summary>
    private static readonly Dictionary<string, string> VillaKnown = new(StringComparer.Ordinal);

    /// <summary>The outdoor approach of a cave whose last steps no plan reaches: a point outside its mouth (the guards' outdoor spots, writ-caves.md), which the run must reach, so the pin names only the way in.</summary>
    private static readonly Dictionary<string, (uint Cell, Vector3 At)> Approach = new(StringComparer.Ordinal)
    {
        ["minor-stinging-stone"] = (0xBA600000, new Vector3(131.7f, 149.0f, 6.0f)), // 2.4 m south of a Mosswart Soul Trapper's spot (guid 0x7BA60021)
    };

    /// <summary>
    /// A stone cave the villa passes by is exactly one whose route a dat pin holds: its run in <see cref="VillaKnown"/>, or its drop edge's hop in <see cref="Known"/>. Each cave's <see cref="StoneCave.RouteTodo"/> and its
    /// quest file's go step name that pin's TODO, and a cave with no pin carries none, so a walk the dats establish is fetched.
    /// </summary>
    [Fact]
    public void Each_villa_stone_cave_carries_a_route_todo_exactly_while_the_dats_pin_its_walk()
    {
        foreach (var cave in WritFacts.Caves)
        {
            var pin = VillaKnown.GetValueOrDefault(cave.QuestKey) ?? Known.Where(k => k.Key.Edge == cave.DropEdge).Select(k => k.Value).FirstOrDefault();
            var go = QuestCatalog.Get(cave.QuestKey).Steps.First(s => s.Kind == QuestStepKind.Go).Todo;
            Assert.Equal((cave.QuestKey, pin), (cave.QuestKey, cave.RouteTodo?.Split(':')[0]));
            Assert.Equal((cave.QuestKey, pin), (cave.QuestKey, go?.Split(':')[0]));
        }

        Assert.Equal(["minor-shivering-stone", "minor-stinging-stone", "minor-smoldering-stone", "minor-sparking-stone"], WritFacts.Caves.Where(c => c.RouteTodo is null).Select(c => c.QuestKey));
    }

    /// <summary>
    /// Each villa's house object stands in the cell its row names. The HouseData names the cell the server's physics put the object in (ACE <c>WorldObject.SyncLocation</c>), and <see cref="VillaFacts.HouseAt"/> looks it up by the row's.
    /// </summary>
    [RequiresDatsFact]
    public void Each_villas_house_object_stands_in_the_cell_its_row_names() => Assert.All(VillaFacts.Houses, house =>
    {
        var cells = LandblockCellSet.Load(new CellStructureLibrary(Dats), LandblockCoord.FromId(house.House.Cell));
        Assert.Equal(house.House.Cell, Assert.Single(cells.Ids, id => cells.Contains(cells.GetCell(id)!, house.House.Point)));
    });

    /// <summary>The run from each stone's drop (its travel edge's destination) to the stone (<see cref="WritFacts.Caves"/>), planned and confirmed outdoors and into the cave's room.</summary>
    /// <param name="key">The stone's fetch key.</param>
    [RequiresDatsTheory]
    [InlineData("minor-stinging-stone")]
    [InlineData("minor-shivering-stone")]
    [InlineData("minor-sparking-stone")]
    public void The_run_from_the_drop_reaches_the_minor_stone(string key)
    {
        var cave = WritFacts.Caves.Single(c => c.QuestKey == key);
        var drop = Routes.Edge(cave.DropEdge);
        var from = new CellFrame(drop.DestCell, new AcFrame(drop.DestOrigin, Quaternion.Identity));
        using var rig = Rig(from);
        var walk = Walk(rig, from, rig.PointGoal(cave.StandCell ?? cave.StoneCell, cave.StonePoint));
        Pinned(key, string.Create(CultureInfo.InvariantCulture, $"quest-walk name={key} from=0x{drop.DestCell:X8} to=0x{cave.StoneCell:X8} metres={walk.Metres:0.0} pass={(walk.Ok ? "yes" : "no")}"), walk);
        if (walk.Ok)
        {
            Assert.Equal(cave.StandCell ?? cave.StoneCell, walk.End.CellId);
            Assert.True(Vector2.Distance(new Vector2(walk.End.Origin.X, walk.End.Origin.Y), new Vector2(cave.StonePoint.X, cave.StonePoint.Y)) <= PathwardenRun.UseRange + 0.5 && MathF.Abs(walk.End.Origin.Z - cave.StonePoint.Z) <= 1f, $"the walk ended at {walk.End}, not at the stone {cave.StonePoint}");
            return;
        }

        if (Approach.TryGetValue(key, out var approach))
        {
            var outside = Walk(rig, from, rig.PointGoal(PortalCell(approach.Cell, approach.At), approach.At));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"quest-walk name={key}-approach to=({approach.At.X}, {approach.At.Y}) metres={outside.Metres:0.0} pass={(outside.Ok ? "yes" : "no")} {outside.Why}"));
            Assert.True(outside.Ok, $"{key}: the outdoor approach failed too: {outside.Why}");
        }
    }

    /// <summary>From Holtburg's lifestone to an NPC the villa's steps use, within the use reach: the Agent of the Arcanum and the Crude Lockpick's Merchant.</summary>
    /// <param name="name">The walk's name.</param>
    [RequiresDatsTheory]
    [InlineData("agent-of-the-arcanum")]
    [InlineData("lockpick-merchant")]
    public void Holtburgs_lifestone_reaches_the_villa_steps_npc(string name)
    {
        var (guid, cell, at) = name switch
        {
            "agent-of-the-arcanum" => (WritFacts.HoltburgAgent.Guid, WritFacts.HoltburgAgent.Cell, WritFacts.HoltburgAgent.Point),
            _ => (LockpickFacts.Merchant.Guid, LockpickFacts.Merchant.Cell, LockpickFacts.Merchant.Point),
        };
        var start = new CellFrame(PortalCell(Routes.StartLifestone.Cell, Routes.StartLifestone.Origin), new AcFrame(Routes.StartLifestone.Origin, Quaternion.Identity));
        using var rig = Rig(start);
        var target = PortalCell(cell, at);
        var walk = Walk(rig, start, rig.ObjectGoal(guid, target, at, PathwardenRun.UseRange));
        Pinned(name, string.Create(CultureInfo.InvariantCulture, $"villa-walk name={name} from=0x{start.CellId:X8} to=0x{target:X8} metres={walk.Metres:0.0} pass={(walk.Ok ? "yes" : "no")}"), walk);
        if (walk.Ok)
        {
            Assert.True(Vector2.Distance(new Vector2(walk.End.Origin.X, walk.End.Origin.Y), new Vector2(at.X, at.Y)) <= PathwardenRun.UseRange + 0.5, $"the walk ended at {walk.End}");
        }
    }

    /// <summary>Every listed house, for the tables below.</summary>
    public static IEnumerable<object[]> VillaHouses() => VillaFacts.Houses.Select(h => new object[] { h.HouseId });

    /// <summary>Every listed house with each of its storage walks.</summary>
    public static IEnumerable<object[]> VillaStorageWalks() =>
        VillaFacts.Houses.SelectMany(h => new[] { "recall-to-house-portal", "basement-to-chest-0", "basement-to-chest-1" }.Select(w => new object[] { h.HouseId, w }));

    /// <summary>Every listed house with each of its storage chests.</summary>
    public static IEnumerable<object[]> VillaChests() => VillaFacts.Houses.SelectMany(h => h.Chests.Select((_, n) => new object[] { h.HouseId, n }));

    /// <summary>
    /// The purchase's last walk, to the guardian within the use reach, from where <c>HouseLeg.TripToPlaceOf</c> leaves the body: the drop of the travel file's hop into the guardian's place (1423 and 1422: the Mire Hill Portal's), or
    /// Holtburg's lifestone for a house no place holds (the 0x9DAF houses, about 2.5 km WSW of Holtburg).
    /// </summary>
    /// <param name="houseId">The house.</param>
    [RequiresDatsTheory]
    [MemberData(nameof(VillaHouses))]
    public void The_purchase_walks_to_the_guardian_from_the_trips_end(uint houseId)
    {
        var house = VillaFacts.Houses.Single(h => h.HouseId == houseId);
        var guardian = house.Guardian;
        var into = Routes.PlaceAt((ushort)(guardian.Cell >> 16)) is { } place ? Routes.Edges.Single(e => e.To == place.Key) : null;
        var (fromCell, fromAt) = into is null ? (Routes.StartLifestone.Cell, Routes.StartLifestone.Origin) : (into.DestCell, into.DestOrigin);
        var start = new CellFrame(PortalCell(fromCell, fromAt), new AcFrame(fromAt, Quaternion.Identity));
        using var rig = Rig(start);
        start = rig.RealRoom(start);
        var target = PortalCell(guardian.Cell, guardian.Point);
        var walk = Walk(rig, start, rig.ObjectGoal(guardian.Guid, target, guardian.Point, PathwardenRun.UseRange));
        var name = string.Create(CultureInfo.InvariantCulture, $"villa-guardian-{houseId}");
        Pinned(name, string.Create(CultureInfo.InvariantCulture, $"villa-walk name={name} from=0x{start.CellId:X8} ({(into is null ? "holtburg's lifestone" : "the drop of " + into.Key)}) to=0x{target:X8} metres={walk.Metres:0.0} pass={(walk.Ok ? "yes" : "no")}"), walk);
        if (walk.Ok)
        {
            Assert.True(Vector2.Distance(new Vector2(walk.End.Origin.X, walk.End.Origin.Y), new Vector2(guardian.Point.X, guardian.Point.Y)) <= PathwardenRun.UseRange + 0.5, $"the walk ended at {walk.End}");
        }
    }

    /// <summary>
    /// The storage trip's walks of each listed house: from the guardian (where the house recall lands, ACE <c>HandleActionTeleToHouse</c>: the SlumLord's location) to the house portal, and from the basement's arrival to each
    /// storage chest. The portal walk is pinned by the house's own <see cref="VillaHouse.PortalWalkTodo"/>, which the storage trip reads (<c>StorageTripStation.WalkEstablished</c>).
    /// </summary>
    /// <param name="houseId">The house.</param>
    /// <param name="name">The walk's name.</param>
    [RequiresDatsTheory]
    [MemberData(nameof(VillaStorageWalks))]
    public void The_storage_trip_walks_reach_the_house_portal_and_the_chests(uint houseId, string name)
    {
        var house = VillaFacts.Houses.Single(h => h.HouseId == houseId);
        var (fromCell, fromAt, guid, cell, at, range) = name switch
        {
            "recall-to-house-portal" => (house.Guardian.Cell, house.Guardian.Point, house.HousePortal.Guid, house.HousePortal.Cell, house.HousePortal.Point, DenTravelStation.PortalRangeMetres),
            "basement-to-chest-0" => (house.BasementArrival.Cell, house.BasementArrival.Point, house.Chests[0].Guid, house.Chests[0].Cell, house.Chests[0].Point, PathwardenRun.UseRange),
            _ => (house.BasementArrival.Cell, house.BasementArrival.Point, house.Chests[1].Guid, house.Chests[1].Cell, house.Chests[1].Point, PathwardenRun.UseRange),
        };
        var start = new CellFrame(PortalCell(fromCell, fromAt), new AcFrame(fromAt, Quaternion.Identity));
        using var rig = Rig(start);
        start = rig.RealRoom(start);
        var target = PortalCell(cell, at);
        var clock = Stopwatch.StartNew();
        var walk = Walk(rig, start, rig.ObjectGoal(guid, target, at, range));
        var line = string.Create(CultureInfo.InvariantCulture, $"villa-walk house={houseId} name={name} from=0x{start.CellId:X8} to=0x{target:X8} metres={walk.Metres:0.0} plan_ms={clock.Elapsed.TotalMilliseconds:0} pass={(walk.Ok ? "yes" : "no")}");
        if (name != "recall-to-house-portal")
        {
            Pinned(name, line, walk);
        }
        else
        {
            output.WriteLine(line);
            if (!walk.Ok)
            {
                output.WriteLine($"the walk failed: {walk.Why}");
                Assert.True(house.PortalWalkTodo is not null, line + " " + walk.Why);
                output.WriteLine($"pinned: {house.PortalWalkTodo}");
                return;
            }

            Assert.True(house.PortalWalkTodo is null, $"{line}: reached, so house {houseId}'s pin {house.PortalWalkTodo} is stale: set its PortalWalkTodo to null in VillaFacts");
        }

        if (walk.Ok)
        {
            Assert.True(Vector2.Distance(new Vector2(walk.End.Origin.X, walk.End.Origin.Y), new Vector2(at.X, at.Y)) <= range + 0.5, $"the walk ended at {walk.End}");
        }
    }

    /// <summary>
    /// From each storage chest, where the walk to it ends, back to the basement's way out: a House Portal stands on the point the body arrives at (<c>VillaFactsSqlTests</c> holds it against the world's rows).
    /// </summary>
    /// <param name="houseId">The house.</param>
    /// <param name="chest">The chest's place in the house's list.</param>
    [RequiresDatsTheory]
    [MemberData(nameof(VillaChests))]
    public void A_storage_chest_walks_back_to_the_basements_way_out(uint houseId, int chest)
    {
        var house = VillaFacts.Houses.Single(h => h.HouseId == houseId);
        var (cell, at) = (house.BasementArrival.Cell, house.BasementArrival.Point);
        var start = new CellFrame(cell, new AcFrame(at, Quaternion.Identity));
        using var rig = Rig(start);
        start = rig.RealRoom(start);
        var toChest = Walk(rig, start, rig.ObjectGoal(house.Chests[chest].Guid, house.Chests[chest].Cell, house.Chests[chest].Point, PathwardenRun.UseRange));
        Assert.True(toChest.Ok, toChest.Why);

        var back = Walk(rig, toChest.End, rig.PointGoal(start.CellId, at));
        var name = string.Create(CultureInfo.InvariantCulture, $"chest-{chest}-to-the-way-out");
        Pinned(name, string.Create(CultureInfo.InvariantCulture, $"villa-walk house={houseId} name={name} from=0x{toChest.End.CellId:X8} to=0x{start.CellId:X8} metres={back.Metres:0.0} pass={(back.Ok ? "yes" : "no")}"), back);
        Assert.True(Vector2.Distance(new Vector2(back.End.Origin.X, back.End.Origin.Y), new Vector2(at.X, at.Y)) <= DenTravelStation.PortalRangeMetres, $"the walk ended at {back.End}");
    }

    /// <summary>
    /// The Sawato place admits the town's scarab seller to the trip rule: Archmage Tawa Matema (2290, 0x7C95B01C, the catalog's third seller of the Pyreal and Platinum Scarabs, after Zisaha and Sammam). The buy trip's walk to her
    /// from the Network's drop, planned whole and confirmed within the reach a vendor not yet in view is walked to (her way home is Lifestone Recall: Sawato has no portal way back).
    /// </summary>
    [RequiresDatsFact]
    public void The_sawato_drop_reaches_archmage_tawa_matema()
    {
        var tawa = ScrivenerCatalog.Default.ScarabSellers.Single(s => s.Wcid == 2290).Places.Single();
        Assert.Equal("sawato", Routes.PlaceAt((ushort)(tawa.Cell >> 16))!.Key);
        var into = Routes.Edge("network-to-sawato");
        var drop = new CellFrame(into.DestCell, new AcFrame(into.DestOrigin, Quaternion.Identity));
        using var rig = Rig(drop);
        var cell = PortalCell(tawa.Cell, tawa.Point);
        var walk = Walk(rig, drop, rig.VendorGoal(cell, tawa.Point, ShopLeg.UnseenVendorReachMetres));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"vendor-walk name=sawato-drop-to-tawa from=0x{drop.CellId:X8} to=0x{cell:X8} metres={walk.Metres:0.0} pass={(walk.Ok ? "yes" : "no")} {walk.Why}"));
        Assert.True(walk.Ok, walk.Why);
        Assert.Equal(cell >> 16, walk.End.CellId >> 16);
        Assert.True(Vector3.Distance(walk.End.Origin, tawa.Point) <= ShopLeg.UnseenVendorReachMetres + 0.5, $"the walk ended at {walk.End}");
    }

    /// <summary>
    /// The Minor Stinging Stone's flag: from the Facility Hub's drop to the Warden within the use reach (the quest file's first go step, its place and its NPC), then from where that walk ends to the Blackmire Temple portal
    /// within the portal's reach. The Warden stands 6.4 m from the portal, within <c>PortalHopLeg.HopNearMetres</c>, so the hop after the talk is the seek alone. His landblock guid is 0x78A020DD (landblock_instance, a
    /// generator's child: the server sends him with a dynamic guid, and the talk finds him by his class).
    /// </summary>
    [RequiresDatsFact]
    public void The_facility_hubs_drop_reaches_the_warden_and_his_stand_the_blackmire_temple_portal()
    {
        var go = QuestCatalog.Get("minor-stinging-stone").Steps[0];
        Assert.Equal((QuestStepKind.Go, 42126u), (go.Kind, go.Target!.Wcid!.Value));
        var into = Routes.Edge("network-to-facility-hub");
        var drop = new CellFrame(into.DestCell, new AcFrame(into.DestOrigin, Quaternion.Identity));
        using var rig = Rig(drop);
        drop = rig.RealRoom(drop);
        var at = go.Place!.Point!.Value;
        var cell = PortalCell(go.Place.Cell, at);
        var toWarden = Walk(rig, drop, rig.ObjectGoal(0x78A020DD, cell, at, PathwardenRun.UseRange));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"villa-walk name=hub-drop-to-warden from=0x{drop.CellId:X8} to=0x{cell:X8} metres={toWarden.Metres:0.0} pass={(toWarden.Ok ? "yes" : "no")} {toWarden.Why}"));
        Assert.True(toWarden.Ok, toWarden.Why);
        Assert.True(Vector2.Distance(new Vector2(toWarden.End.Origin.X, toWarden.End.Origin.Y), new Vector2(at.X, at.Y)) <= PathwardenRun.UseRange + 0.5, $"the walk ended at {toWarden.End}");

        var portal = RungPortal.Of(Routes.Edge("facility-hub-to-blackmire"), Routes);
        var portalCell = PortalCell(portal.Cell, portal.Origin);
        Assert.True(Vector2.Distance(new Vector2(toWarden.End.Origin.X, toWarden.End.Origin.Y), new Vector2(portal.Origin.X, portal.Origin.Y)) <= PortalHopLeg.HopNearMetres, "the talk's end is within the hop's near reach");
        var seek = Walk(rig, toWarden.End, rig.ObjectGoal(portal.Guid, portalCell, portal.Origin, DenTravelStation.PortalRangeMetres));
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"villa-walk name=warden-to-blackmire-portal from=0x{toWarden.End.CellId:X8} to=0x{portalCell:X8} metres={seek.Metres:0.0} pass={(seek.Ok ? "yes" : "no")} {seek.Why}"));
        Assert.True(seek.Ok, seek.Why);
        Assert.True(Vector2.Distance(new Vector2(seek.End.Origin.X, seek.End.Origin.Y), new Vector2(portal.Origin.X, portal.Origin.Y)) <= DenTravelStation.PortalRangeMetres + 0.5, $"the seek ended at {seek.End}");
    }

    /// <summary>One line a walk; a failed walk passes only while <see cref="VillaKnown"/> pins it, and a pin fails once the walk reaches.</summary>
    private void Pinned(string name, string line, WalkResult walk)
    {
        output.WriteLine(line);
        if (!walk.Ok)
        {
            output.WriteLine($"the walk failed: {walk.Why}");
            Assert.True(VillaKnown.TryGetValue(name, out var todo), line + " " + walk.Why);
            output.WriteLine($"pinned: {todo}");
            return;
        }

        Assert.False(VillaKnown.ContainsKey(name), $"{line}: reached, so the pin {VillaKnown.GetValueOrDefault(name)} is stale: remove it from VillaKnown");
    }
}

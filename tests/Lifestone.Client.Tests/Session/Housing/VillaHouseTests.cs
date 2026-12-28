using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Journey;

namespace Lifestone.Client.Tests.Session.Housing;

/// <summary>
/// Whose villa is meant, where two stand side by side: 1422 and 1423 share the landblock 0xCB64 (docs/session.md sections 117 and 118). Each station runs over a server that has every listed villa in view
/// (<see cref="VillaServer"/>), once for the owner of each: the chests opened, the rent paid and the portal used are the owner's own. The purchase takes the order's first free villa, or the one that is wanted and no other.
/// </summary>
public sealed class VillaHouseTests
{
    private const uint Find = 0x80003001;
    private static readonly HousePrice Rent = new(VillaFacts.RentPyreals, VillaFacts.RentWrits, 0);

    /// <summary>The two at Mire Hill, then the two that share 0x9DAF: 1425's storage is held back by its named TODO.</summary>
    public static TheoryData<uint> Owned => [1423, 1422, 1426];

    private static VillaHouse House(uint id) => VillaFacts.Houses.Single(h => h.HouseId == id);

    /// <summary>The owner of <paramref name="house"/> (null: of none) at Mire Hill's portal drop, level 50, every other villa somebody else's.</summary>
    private static VillaServer AtMireHill(uint? house, params uint[] free)
    {
        var world = new VillaServer(new VendorRig(1000), house is { } id ? House(id) : null);
        foreach (var other in VillaFacts.Houses.Where(h => h.HouseId != house && !free.Contains(h.HouseId)))
        {
            world.OwnedBy(other, "Somebody");
        }

        var drop = TravelRoutes.Default.Edge("sawato-to-mire-hill");
        world.Rig.StandAt(drop.DestCell, drop.DestOrigin);
        world.Rig.R.PrivateInt(PlayerQualities.LevelProperty, 50);
        world.Rig.Tick();
        return world;
    }

    private static string Dump(VillaServer world) => string.Join(" | ", world.Lines.Where(l => l.Contains("villa", StringComparison.Ordinal) || l.Contains("storage", StringComparison.Ordinal) || l.Contains("rent", StringComparison.Ordinal)));

    [Fact]
    public void A_house_is_found_by_its_own_cell_or_any_cell_of_its_basement_and_never_by_the_landblock_it_shares()
    {
        foreach (var house in VillaFacts.Houses)
        {
            Assert.Same(house, VillaFacts.HouseAt(house.House.Cell));
            Assert.Same(house, VillaFacts.HouseAt(house.BasementArrival.Cell));
            Assert.All(house.Chests, c => Assert.Same(house, VillaFacts.HouseAt(c.Cell)));
            Assert.Null(VillaFacts.HouseAt(house.Guardian.Cell)); // the yard's cell is the landblock's
            Assert.Null(VillaFacts.HouseAt(house.House.Cell >> 16));
        }

        Assert.Equal(House(1423).House.Cell >> 16, House(1422).House.Cell >> 16);
        Assert.Equal(House(1426).House.Cell >> 16, House(1425).House.Cell >> 16);
    }

    /// <summary>The landblock names no house, so nothing asks by it: the one read of the owned house is <see cref="VillaReads.OwnedVilla"/>.</summary>
    [Fact]
    public void Only_the_one_read_of_the_owned_house_looks_a_house_up()
    {
        var source = RepositoryFiles.PathOf("src");
        var callers = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.ReadAllText(f).Contains("VillaFacts.HouseAt(", StringComparison.Ordinal))
            .Select(Path.GetFileName);
        Assert.Equal(["VillaSchedule.cs"], callers);
    }

    /// <summary>The trip reads each chest it has not seen before it stores anything, so the piece goes into the last of them.</summary>
    [Theory]
    [MemberData(nameof(Owned))]
    public void The_storage_trip_goes_into_the_owners_own_basement_and_opens_no_other_chest(uint id)
    {
        var house = House(id);
        var world = AtMireHill(id);
        world.Rig.Arrive(Find, "Ring", 3_000_000, 0x08, 3300);
        world.Rig.Put(Find);
        world.Rig.Tick();

        var status = world.Run(VillaStations.Create(VillaStations.Spec(VillaStep.Storage, items: [Find], fetch: true)));

        Assert.True(status == ScenarioStatus.Succeeded, Dump(world));
        Assert.Equal([house.HousePortal.Guid, .. house.Chests.Select(c => c.Guid)], world.Used);
        Assert.Equal([Find], world.Holds(house.Chests[^1]));
        Assert.True(world.LineOf($"villa_storage: house={id} asked=1 moved=1 refused=0 left=0 taken=0 take_refused=0 chests=2 ok=yes reason=stored") >= 0, Dump(world));
        Assert.Equal([Find], VillaChestMemory.For(world.Rig.State).Holding(house.Chests[^1].Guid).Select(t => t.Guid));
    }

    /// <summary>ACE lets anyone pay an owned house's rent, so a wrong guardian would take the money and leave the owner's own rent owed.</summary>
    [Theory]
    [MemberData(nameof(Owned))]
    public void The_rent_is_paid_at_the_owners_own_guardian_and_at_no_other(uint id)
    {
        var house = House(id);
        var world = AtMireHill(id);
        world.Give(Rent);
        world.Rig.Tick();

        var status = world.Run(VillaStations.Create(VillaStations.Spec(VillaStep.Rent)));

        Assert.True(status == ScenarioStatus.Succeeded, Dump(world));
        Assert.Equal([house.Guardian.Guid], world.Used);
        Assert.Equal([id], VillaFacts.Houses.Where(world.RentPaid).Select(h => h.HouseId));
        Assert.True(world.Rig.State.House is { IsRentPaid: true }, Dump(world));
        Assert.Contains(world.Lines, l => l.Contains(RentStation.LinePrefix, StringComparison.Ordinal) && l.Contains($" house={id} ", StringComparison.Ordinal) && l.EndsWith(" ok=yes reason=paid", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Owned))]
    public void The_room_the_quest_material_and_the_picture_are_read_from_the_owners_own_chests(uint id)
    {
        var world = AtMireHill(id);
        world.TellHouse();
        var (state, mine) = (world.Rig.State, House(id));
        var memory = VillaChestMemory.For(state);
        Assert.Same(mine, VillaReads.OwnedVilla(state));

        // The other villas' chests seen full of a wanted thing: neither the room nor the material is the owner's.
        var mote = new ChestThing(0x80002000, 6353, "Pyreal Mote", 2);
        ChestThing[] full = [.. Enumerable.Range(0, VillaFacts.ChestItems).Select(n => new ChestThing(0x80005000u + (uint)n, 3_000_000, "Ring", 1))];
        foreach (var other in VillaFacts.Houses.Where(h => h != mine).SelectMany(h => h.Chests))
        {
            memory.Saw(other.Guid, [mote, .. full], at: 1);
        }

        var materials = QuestMaterials.Of([QuestCatalog.Get("atlan-wand")]);
        Assert.True(VillaReads.ChestRoom(state));
        Assert.Equal("chest-unread", StorageRule.FetchDue(VillaReads.OwnedVilla(state), memory, materials, lookUnread: true).Token);

        memory.Saw(mine.Chests[0].Guid, [mote], at: 2);
        memory.Saw(mine.Chests[1].Guid, full, at: 2);
        Assert.True(VillaReads.ChestRoom(state));
        var due = StorageRule.FetchDue(VillaReads.OwnedVilla(state), memory, materials, lookUnread: false);
        Assert.Contains($"the chest 0x{mine.Chests[0].Guid:X8} holds 'Pyreal Mote' x2", due.Why, StringComparison.Ordinal);

        var view = new LogisticsStationTests.TripView(world.Rig.R);
        var sheet = Json(SteerPicture.Sheet("house", view, null, new SteerSheetArgs(Run: null)));
        Assert.Equal(id, sheet.GetProperty("house_id").GetUInt32());
        Assert.Equal(mine.Chests.Select(c => SteerJson.Guid(c.Guid)), sheet.GetProperty("chests").EnumerateArray().Select(c => c.GetProperty("guid").GetString()));
        Assert.Equal(id, Json(SteerPicture.Goals(view, null, null)).GetProperty("goals").GetProperty("villa").GetProperty("house_id").GetUInt32());

        memory.Saw(mine.Chests[0].Guid, full, at: 3);
        Assert.False(VillaReads.ChestRoom(state));
    }

    private static JsonElement Json(string text)
    {
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    [Fact]
    public void The_purchase_tries_the_villas_in_their_order_or_only_the_one_that_is_wanted()
    {
        Assert.Same(VillaFacts.Block1401, VillaFacts.BlockFor(null));
        Assert.Equal([1423u, 1426u, 1425u], VillaFacts.BlockFor(null).Houses.Select(h => h.HouseId));
        foreach (var house in VillaFacts.Houses)
        {
            var one = VillaFacts.BlockFor(house.HouseId);
            Assert.Same(house, Assert.Single(one.Houses));
            Assert.Equal(VillaFacts.Block1401, one with { Houses = VillaFacts.Block1401.Houses }); // the guardian's price, kind and level are the block's
        }

        // The argument is there only for a wanted villa: a character that names none has the arguments every purchase had.
        Assert.Equal(["opens-at", "step"], VillaStations.Spec(VillaStep.Purchase, opensAt: VillaFacts.ClimberAccountOpensVillas).Arguments.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["step", "walk-only"], VillaStations.WalkOnlySpec().Arguments.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("1422", VillaStations.Spec(VillaStep.Purchase, house: 1422).Arguments[VillaStations.HouseArgument]);
        Assert.Equal("1422", VillaStations.WalkOnlySpec(1422).Arguments[VillaStations.HouseArgument]);
        foreach (var step in new[] { VillaStep.WritHandIn, VillaStep.LockpickBuy, VillaStep.Storage, VillaStep.Rent })
        {
            Assert.False(VillaStations.Spec(step, house: 1422).Arguments.ContainsKey(VillaStations.HouseArgument)); // the rest follow the house that is owned
        }
    }

    /// <summary>
    /// The purchase from its spec to the server's deed: what is wanted, which villas are free, the one bought (0: none) with the stop, and the guardians opened on the way.
    /// </summary>
    [Theory]
    [InlineData(null, new uint[] { 1422, 1423, 1425, 1426 }, 1423, "bought", new uint[] { 1423 })]
    [InlineData(null, new uint[] { 1422, 1425, 1426 }, 1426, "bought", new uint[] { 1423, 1426 })]
    [InlineData(null, new uint[] { 1422 }, 0, "block-owned", new uint[] { 1423, 1426, 1425 })]
    [InlineData(1422, new uint[] { 1422, 1423, 1425, 1426 }, 1422, "bought", new uint[] { 1422 })]
    [InlineData(1422, new uint[] { 1422 }, 1422, "bought", new uint[] { 1422 })]
    [InlineData(1422, new uint[] { 1423, 1425, 1426 }, 0, "house-owned", new uint[] { 1422 })]
    [InlineData(1423, new uint[] { 1422, 1425, 1426 }, 0, "house-owned", new uint[] { 1423 })]
    public void The_purchase_buys_the_wanted_villa_or_none(int? wanted, uint[] free, int bought, string reason, uint[] opened)
    {
        var world = AtMireHill(null, free);
        world.Give(VillaFacts.Block1401.Price);
        world.Rig.Tick();

        var status = world.Run(VillaStations.Create(VillaStations.Spec(VillaStep.Purchase, house: (uint?)wanted)));

        Assert.True(status == (bought > 0 ? ScenarioStatus.Succeeded : ScenarioStatus.Failed), Dump(world));
        Assert.Equal(opened.Select(id => House(id).Guardian.Guid), world.Used);
        Assert.Equal(bought > 0 ? House((uint)bought) : null, world.Mine);
        Assert.Equal(bought > 0 ? [House((uint)bought).Guardian.Guid] : [], world.Rig.H.Net.Of(FakeSendKind.BuyHouse).Select(s => s.Guid));
        Assert.Contains(world.Lines, l => l.Contains($"{VillaPurchaseStation.LinePrefix} block=slumlordvilla1401-1440 house={bought} ", StringComparison.Ordinal) && l.EndsWith($" tried={opened.Length} ok={(bought > 0 ? "yes" : "no")} reason={reason}", StringComparison.Ordinal));
        var held = VillaReads.Price(world.Rig.State, []);
        Assert.Equal(bought > 0 ? (0L, 0, 0) : (VillaFacts.PricePyreals, VillaFacts.PriceWrits, VillaFacts.PriceLockpicks), (held.Money, held.Writs, held.Lockpicks));
        if (reason == VillaPurchaseStation.HouseOwned)
        {
            Assert.Contains(world.Lines, l => l.Contains($"house {wanted} is the one wanted and belongs to Somebody: no other is bought", StringComparison.Ordinal));
        }
        else if (bought == 0)
        {
            Assert.Contains(world.Lines, l => l.Contains("houses 1423, 1426, 1425 of slumlordvilla1401-1440, the purchase's order, are all owned", StringComparison.Ordinal)); // 1422 is free and is not said to be owned
        }
    }

    /// <summary>1422 and 1423 stand in one place of the travel file, and the trip's lines log a place by its name: no name says whose villa the trip goes to.</summary>
    [Fact]
    public void No_place_of_the_travel_file_is_named_after_one_villa()
    {
        Assert.Same(TravelRoutes.Default.PlaceAt((ushort)(House(1422).Guardian.Cell >> 16)), TravelRoutes.Default.PlaceAt((ushort)(House(1423).Guardian.Cell >> 16)));
        Assert.All(TravelRoutes.Default.Places, p => Assert.All(VillaFacts.Houses, h => Assert.DoesNotContain($"{h.HouseId}", p.Name, StringComparison.Ordinal)));
    }

    /// <summary>The check after the purchase reads the house's own cell: the neighbour's, in the same landblock, is not it.</summary>
    [Fact]
    public void A_purchase_the_server_answers_with_the_neighbours_house_fails_its_check()
    {
        var world = AtMireHill(null, free: 1422);
        world.Give(VillaFacts.Block1401.Price);
        world.Named = House(1423);
        world.Rig.Tick();

        Assert.Equal(ScenarioStatus.Failed, world.Run(VillaStations.Create(VillaStations.Spec(VillaStep.Purchase, house: 1422))));
        Assert.Contains(world.Lines, l => l.Contains("the HouseData says a Villa at 0xCB640127 (want a Villa at 0xCB640143)", StringComparison.Ordinal));
    }
}

using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session;

public sealed class WrenStorageTests
{
    [Fact]
    public void Field_shopping_uses_her_cash_and_rechecks_the_kit_after_each_purchase()
    {
        var rig = new VendorRig(9560);
        rig.Tick();
        var purchases = new List<uint>();
        var coins = 9560;
        for (var i = 0; i < 12 && WrenSupplies.Next(rig.State) is { } visit; i++)
        {
            var request = WrenSupplies.Order(rig.State, visit.Vendor)!;
            Assert.False(request.ChangeNotes);
            coins -= request.CataloguePrice!.Value * request.Count;
            Assert.True(coins >= 0);
            purchases.Add(request.Wcid);
            for (var j = 0; j < request.Count; j++)
            {
                var id = rig.NextGuid();
                rig.Arrive(id, request.WareName!, request.Wcid, 0x80, 10);
                rig.Put(id);
            }
            rig.Coins(coins);
            rig.Tick();
        }
        Assert.Equal([628u, 377u, 331u, 91u, 46u, 42u, 63u, 84u, 89u, 38u, 59u], purchases);
        Assert.Null(WrenSupplies.Next(rig.State));
        var broke = new VendorRig(0);
        broke.Tick();
        Assert.Null(WrenSupplies.Next(broke.State));
    }

    [Fact]
    public void Caster_reserve_opens_at_twenty_only_on_paired_climbs()
    {
        Assert.False(WrenCasters.Active(true, 19));
        Assert.False(WrenCasters.Active(false, 65));
        Assert.True(WrenCasters.Active(true, 20));
    }

    [Theory]
    [InlineData(31823, 16, 6, 1, 0, 0, 0, true)]
    [InlineData(31821, 4, 5, 1, 0, 0, 0, true)]
    [InlineData(29260, 4, 5, 3, 0, 0, 0, true)]
    [InlineData(37225, 4, 5, 7, 0, 0, 0, true)]
    [InlineData(37225, 4, 5, 6, 0, 0, 0, false)]
    [InlineData(31821, 16, 5, 4, 8, 6, 0, false)]
    [InlineData(31823, 4, 5, 4, 8, 6, 0, false)]
    [InlineData(29262, 16, 1, 0, 8, 6, 1, false)]
    [InlineData(29262, 16, 7, 3, 7, 5, 0, true)]
    [InlineData(31823, 16, 7, 2, 7, 6, 0, false)]
    [InlineData(31823, 16, 8, 2, 8, 6, 0, true)]
    [InlineData(31823, 16, 8, 2, 7, 6, 1, true)]
    [InlineData(31823, 16, 9, 6, 10, 8, 1, false)]
    [InlineData(37220, 16, 10, 7, 8, 6, 0, true)]
    [InlineData(37220, 16, 1, 6, 10, 8, 1, false)]
    [InlineData(2472, 0, 5, 0, 10, 8, 0, true)]
    [InlineData(2472, 0, 6, 0, 10, 8, 0, false)]
    [InlineData(2472, 32, 2, 0, 10, 8, 0, false)]
    [InlineData(12748, 0, 2, 0, 10, 8, 0, false)]
    public void Only_qualifying_bases_enter_the_reserve(int wcid, int element, int work, int bonus, int defence, int mana, int useful, bool keep)
    {
        Assert.Equal(keep, WrenCasters.Rate(1, (uint)wcid, element, work, bonus, defence, mana, useful) != null);
    }

    [Fact]
    public void Blunt_spares_can_displace_fire_even_when_the_fire_shortlist_is_full()
    {
        var fire = Enumerable.Range(1, 10).Select(i => WrenCasters.Rate((uint)i, 31823, 16, 3, 8, 8, 6, 1)!);
        var blunt = Enumerable.Range(11, 10).Select(i => WrenCasters.Rate((uint)i, 31821, 4, 5, 2, 2, 1, 0)!);
        var mixed = WrenCasters.Best(fire.Concat(blunt));
        Assert.Equal(10, mixed.Count);
        Assert.Equal(5, mixed.Count(c => c.Element == WrenCasters.Bludgeon));
        Assert.Equal(9, WrenCasters.Best(fire.Append(blunt.First())).Count(c => c.Element == WrenCasters.Fire));
        Assert.Equal(mixed, WrenCasters.Best(blunt.Concat(fire)));
    }

    [Theory]
    [InlineData(6, 6, 329)]
    [InlineData(7, 6, 393)]
    [InlineData(7, 7, 361)]
    [InlineData(7, 8, 353)]
    public void Fire_rolls_use_the_unrounded_quarter_chance_threshold(int work, int bag, int minimum)
    {
        Assert.True(WrenCasters.Chance(minimum - 1, work, bag) < 0.25);
        Assert.True(WrenCasters.Chance(minimum, work, bag) >= 0.25);
        Assert.Equal(0, WrenCasters.Chance(500, work, 0));
    }

    [Fact]
    public void Only_the_best_ten_distinct_casters_go_into_the_sixth_pack_in_score_order()
    {
        var rig = new VendorRig();
        for (var i = 0; i < 5; i++) Pack(rig);
        var roster = new List<WrenCasters.Candidate>();
        for (var i = 1; i <= 12; i++)
        {
            var id = rig.NextGuid();
            rig.Arrive(id, "Fire Baton", 31823, 32768, 1);
            rig.Put(id);
            roster.Add(WrenCasters.Rate(id, 31823, 16, 5, i, 8, 6, 0)!);
        }
        rig.Tick();
        var state = rig.State;
        Assert.Null(WrenCasters.File(state, roster));
        Pack(rig);
        var sixth = PackLayout.SidePacks(state)[5].Guid;
        var expected = roster.Skip(2).Reverse().Select(c => c.Id).ToList();
        roster.Add(roster[^1]);
        Assert.Equal(expected, WrenCasters.Best(roster).Select(c => c.Id));
        var inv = state.Self.Inventory;
        var moves = 0;
        while (WrenCasters.File(state, roster) is { } move)
        {
            Assert.True(++moves <= 10);
            Assert.Equal(sixth, move.Container);
            inv.PutInContainer(move.Item, 0, move.Container, (int)move.Slot);
        }
        Assert.Equal(expected, inv.ItemsIn(sixth).Select(e => e.Guid));
        Assert.Null(WrenCasters.File(state, roster));
    }

    private static WrenArmor.Piece WorkPiece(uint id, uint location, uint line, int points, int lore = 0) =>
        new(id, 100 + id, location, location, lore, 0, 100, new() { [line] = points });

    [Fact]
    public void Wren_saves_a_lower_lore_alternative_without_stockpiling_duplicate_cantrips()
    {
        var easy = WorkPiece(1, 1, WrenScenario.Weapon, 5, 20);
        var stronger = WorkPiece(2, 2, WrenScenario.Weapon, 25, 160);
        var duplicate = WorkPiece(3, 2, WrenScenario.Weapon, 25, 180);
        var pair = WorkPiece(4, 4, WrenArmor.Focus, 15);
        pair.Bonuses.Add(WrenArmor.Strength, 15);
        var list = WrenArmor.Best([easy, stronger, duplicate, pair, easy]);
        Assert.Equal([1u, 2u, 4u], list.Select(p => p.Id));
        var replacement = WorkPiece(5, 2, WrenScenario.Weapon, 35, 10);
        Assert.Equal([4u, 5u], WrenArmor.Best(list.Append(replacement)).Select(p => p.Id));
    }

    [Theory]
    [InlineData(WrenScenario.Weapon, WrenArmor.Strength)]
    [InlineData(WrenScenario.Armor, WrenArmor.Endurance)]
    [InlineData(WrenScenario.Item, WrenArmor.Coordination)]
    [InlineData(WrenScenario.MagicItem, WrenArmor.Focus)]
    public void Wren_chooses_only_the_cantrips_used_by_the_recipe(uint skill, uint other)
    {
        WrenArmor.Piece[] clothes =
        [
            WorkPiece(1, 1, skill, 5), WorkPiece(2, 2, WrenArmor.Focus, 15), WorkPiece(3, 4, WrenArmor.Strength, 25),
            WorkPiece(4, 8, WrenArmor.Endurance, 25), WorkPiece(5, 16, WrenArmor.Coordination, 25),
            WorkPiece(6, 32, WrenArmor.Focus, 5),
        ];
        var outfit = WrenArmor.Outfit(clothes, skill, 0, 0);
        Assert.Equal(new[] { skill, WrenArmor.Focus, other }.Distinct().Order(), outfit.SelectMany(p => p.Bonuses.Keys).Order());
        Assert.Contains(clothes[1], outfit);
        Assert.DoesNotContain(clothes[5], outfit);
    }

    [Fact]
    public void Outfit_uses_a_compatible_combination_and_leaves_other_worn_pieces_alone()
    {
        var skill = WrenScenario.Armor;
        var direct = WorkPiece(1, 1, skill, 15);
        var focus = WorkPiece(2, 1, WrenArmor.Focus, 25);
        var alternative = WorkPiece(3, 2, WrenArmor.Focus, 15);
        var boots = WorkPiece(4, 4, WrenArmor.Endurance, 5);
        var pieces = WrenArmor.Best([direct, focus, alternative, boots]);
        Assert.Equal([1u, 3u, 4u], WrenArmor.Outfit(pieces, skill, 0, 0).Select(p => p.Id));
        Assert.Equal([3u], WrenArmor.Outfit(pieces, skill, 1, 4).Select(p => p.Id));
    }

    [Fact]
    public void Work_jewellery_can_use_both_fingers_without_displacing_a_pinned_ring()
    {
        var rig = new VendorRig();
        const uint fingers = 0xC0000, left = 0x40000, right = 0x80000;
        var id = rig.NextGuid();
        rig.Arrive(id, "Armor tinkering ring", 9301, 0x8, 100, validLocations: fingers);
        rig.Put(id);
        rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, id,
            new AceAppraisal { Success = true, SpellBook = [2503] }));
        rig.Tick();
        Assert.True(rig.State.Objects.TryGet(id, out var ring));
        Assert.True(rig.State.Appraisals.TryGet(id, out var face));
        var direct = Assert.IsType<WrenArmor.Piece>(WrenArmor.Read(ring, face));
        var focus = WorkPiece(id + 1, fingers, WrenArmor.Focus, 15) with { Coverage = 0 };
        var outfit = WrenArmor.Outfit([direct, focus], WrenScenario.Armor, 0, 0);
        Assert.Equal([left, right], outfit.Select(p => p.Location).Order());
        Assert.Equal(right, Assert.Single(WrenArmor.Outfit([direct], WrenScenario.Armor, left, 0)).Location);
        Assert.Empty(WrenArmor.Outfit([direct, focus], WrenScenario.Armor, fingers, 0));
    }

    [Fact]
    public void Workshop_leaves_pinned_work_clothes_on_and_changes_outfit_after_unpinning()
    {
        const uint head = 1;
        const uint majorMagicItemTinkering = 2523, majorArmorTinkering = 2503;
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var worn = Piece("Magic item tinkering helm", WrenScenario.MagicItem, majorMagicItemTinkering);
        var replacement = Piece("Armor tinkering helm", WrenScenario.Armor, majorArmorTinkering);
        var roster = new[] { worn, replacement };
        rig.R.Server((p, s) => AceM3Writers.WieldObject(p, s, worn.Id, (int)head));
        rig.Tick();
        Assert.True(rig.State.Objects.TryGet(replacement.Id, out var helm));
        Assert.True(rig.State.Appraisals.TryGet(replacement.Id, out var appraisal));
        Assert.NotNull(WrenArmor.Wearable(helm, appraisal, new QualitiesSkills(rig.State.Self.Qualities)));
        var wardrobe = Wardrobe.For(rig.State);
        var workshop = new WrenWorkshop(NullLogSink.Instance);

        wardrobe.StatePins(new HashSet<uint> { worn.Id }, 1);
        Assert.Null(workshop.Dress(session, session.Clock.Now, WrenScenario.Armor, roster));
        Assert.True(rig.State.Self.Inventory.TryGetEquipped(worn.Id, out _));

        wardrobe.StatePins(new HashSet<uint>(), 2);
        var off = workshop.Dress(session, session.Clock.Now, WrenScenario.Armor, roster);
        Assert.NotNull(off);
        Assert.Equal((ActionKind.MoveToPack, ActionSource.Automation), (off.Kind, off.Source));
        Assert.Contains($"item=0x{worn.Id:X8}", off.Summary, StringComparison.OrdinalIgnoreCase);
        rig.Put(worn.Id);
        rig.Tick();
        Assert.False(rig.State.Self.Inventory.TryGetEquipped(worn.Id, out _));

        var on = workshop.Dress(session, session.Clock.Now, WrenScenario.Armor, roster);
        Assert.NotNull(on);
        Assert.Equal((ActionKind.Wield, ActionSource.Automation), (on.Kind, on.Source));
        Assert.Contains($"item=0x{replacement.Id:X8}", on.Summary, StringComparison.OrdinalIgnoreCase);

        WrenArmor.Piece Piece(string name, uint skill, uint spell)
        {
            var piece = WorkPiece(rig.NextGuid(), head, skill, 15) with { Wcid = 9301 };
            rig.Arrive(piece.Id, name, piece.Wcid, VendorRig.ArmorType, 100, validLocations: head, priority: head);
            rig.Put(piece.Id);
            rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, piece.Id,
                new AceAppraisal { Success = true, SpellBook = [spell] }));
            return piece;
        }
    }

    private static uint Pack(VendorRig rig, byte capacity = 24, uint type = 1)
    {
        var guid = rig.NextGuid();
        rig.Arrive(guid, "Pack", 136, 0x200, 65, itemsCapacity: capacity);
        rig.Put(guid, containerType: type);
        rig.Tick();
        return guid;
    }

    private static uint Bag(VendorRig rig, string name, uint container, float workmanship = 8, ushort units = 100)
    {
        var guid = rig.NextGuid();
        var material = SalvageMaterials.ByName(name)!;
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name, itemType: SalvageRules.TinkeringMaterialType);
        rig.H.R.Reducer.OnCreateObject(rig.H.R.Context, basis with
        {
            Weenie = basis.Weenie with
            {
                Header = WeenieHeaderFlags.Container, WeenieClassId = material.BagWcid,
                ContainerId = container, Structure = units, Workmanship = workmanship, MaterialType = material.Id,
            },
        }, isUpdate: false);
        rig.Put(guid, container);
        return guid;
    }

    private static int Sort(GameState state)
    {
        var inv = state.Self.Inventory;
        var stock = WrenWorkshop.Stock(state);
        var before = WrenWorkshop.Manifest(stock);
        var moves = 0;
        while (WrenStorage.Next(state, stock) is { } move)
        {
            Assert.True(++moves < 300, "sort did not converge");
            if (move.Container != inv.Owner && inv.Find(move.Item).Container != move.Container)
                Assert.True(PackLayout.SidePacks(state).Single(p => p.Guid == move.Container).Free > 0);
            inv.PutInContainer(move.Item, 0, move.Container, (int)move.Slot);
            stock = WrenWorkshop.Stock(state);
            Assert.Equal(before, WrenWorkshop.Manifest(stock));
        }
        return moves;
    }

    [Fact]
    public void Rending_uses_only_a_full_bag_of_the_matching_material()
    {
        var rig = new VendorRig();
        var red = Bag(rig, "Red Garnet", VendorRig.Player, 10);
        Bag(rig, "Sapphire", VendorRig.Player, 10);
        Bag(rig, "White Sapphire", VendorRig.Player, 10, 99);
        rig.Tick();
        Assert.Equal(0u, WrenCasters.BestBag(WrenWorkshop.Stock(rig.State), 4).Guid);
        Bag(rig, "White Sapphire", VendorRig.Player, 6);
        var white = Bag(rig, "White Sapphire", VendorRig.Player, 8);
        rig.Tick();
        var stock = WrenWorkshop.Stock(rig.State);
        Assert.Equal(white, WrenCasters.BestBag(stock, 4).Guid);
        Assert.Equal(red, WrenCasters.BestBag(stock, 16).Guid);
        Assert.Equal(21086u, WrenCasters.MaterialFor(4).BagWcid);
    }

    private static uint Scrap(VendorRig rig, string name, float workmanship)
    {
        var guid = rig.NextGuid();
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Scrap", itemType: 1);
        rig.H.R.Reducer.OnCreateObject(rig.H.R.Context, basis with
        {
            Weenie = basis.Weenie with
            {
                Header = WeenieHeaderFlags.Container, WeenieClassId = 53308, ContainerId = VendorRig.Player,
                Workmanship = workmanship, MaterialType = SalvageMaterials.ByName(name)!.Id,
            },
        }, isUpdate: false);
        rig.Put(guid);
        return guid;
    }

    [Theory]
    [InlineData("Steel")]
    [InlineData("Green Garnet")]
    public void Existing_partials_only_join_their_own_tier_and_each_tier_closes_independently(string name)
    {
        var rig = new VendorRig();
        var state = rig.State;
        var id = SalvageMaterials.ByName(name)!.Id;
        var pack = Pack(rig);
        var low = Bag(rig, name, pack, 7.99f, 48);
        var high = Bag(rig, name, pack, 8, 40);
        Bag(rig, name, pack, 3, 7);
        var first = Scrap(rig, name, 4);
        var second = Scrap(rig, name, 8);
        var ignored = Scrap(rig, name, 3);
        rig.Tick();
        var goals = SalvageGoals.For(state);
        goals.State(SalvageMode.On, new Dictionary<uint, SalvageWant> { [id] = new(8, 1, 1) });
        uint[] candidates = [first, second, ignored];
        Assert.False(goals.Takes(state, id, 3.99f));
        Assert.True(goals.Takes(state, id, 4));
        var press = goals.NextPress(state, candidates)!;
        Assert.Equal([high, second], press.Listed);
        Bag(rig, name, pack, 9);
        rig.Tick();
        Assert.False(goals.Takes(state, id, 8));
        Assert.True(goals.Takes(state, id, 7));
        Assert.Equal([low, first], goals.NextPress(state, candidates)!.Listed);
        Bag(rig, name, pack, 5.75f);
        rig.Tick();
        Assert.False(goals.Open(state, id));
        Assert.Null(goals.NextPress(state, candidates));
        goals.State(SalvageMode.On, new Dictionary<uint, SalvageWant> { [id] = new(8, 3) });
        Assert.Equal([high, second], goals.NextPress(state, candidates)!.Listed);
    }

    [Fact]
    public void The_manifest_keeps_fractional_bag_work_and_deduplicates_a_handoff()
    {
        var material = SalvageMaterials.ByName("Steel")!;
        var stock = WrenWorkshop.Manifest([new(1, material, 7.999f), new(2, material, 8), new(3, material, 3)]);
        var bands = new SalvageWant(8, 16, 6).Bands.ToArray();
        Assert.Equal(1, WrenOffice.CountBags([2], 64, stock, bands[0]));
        Assert.Equal(1, WrenOffice.CountBags([], 64, stock, bands[1]));
        Assert.Equal(0, WrenOffice.CountBags([], 64, "64 2", bands[1]));
        Assert.Equal(3, WrenOffice.CountBags([], 64, stock));
    }

    [Fact]
    public void All_106_bags_fit_and_a_restart_has_nothing_to_move()
    {
        var rig = new VendorRig();
        for (var i = 0; i < 6; i++) Pack(rig);
        var focus = Pack(rig, type: 2);
        var state = rig.State;
        var partial = Bag(rig, "Steel", VendorRig.Player, units: 99);
        foreach (var (id, want) in AutopilotSettingsFile.Sprint().SalvageWants)
        {
            for (var i = 0; i < want!.FullBags; i++)
                Bag(rig, SalvageMaterials.ById(id)!.Name, VendorRig.Player, 10 - i % 3);
            for (var i = 0; i < want.LowerBags; i++)
                Bag(rig, SalvageMaterials.ById(id)!.Name, VendorRig.Player, 4 + i % 4);
        }
        rig.Tick();

        Assert.Null(WrenStorage.Order(state));
        Assert.Equal(106, WrenWorkshop.Stock(state).Count);
        Assert.Equal(106, Sort(state));
        Assert.Equal(0, Sort(state));
        var inv = state.Self.Inventory;
        Assert.Empty(inv.ItemsIn(focus));
        Assert.Equal(InventoryPlaceKind.MainPack, inv.Find(partial).Kind);
        var stock = WrenWorkshop.Stock(state).ToDictionary(b => b.Guid);
        var packs = PackLayout.SidePacks(state);
        Assert.Equal([24, 19, 20, 19, 24, 0], packs.Select(p => p.Count));
        string[] Names(int index) => [.. inv.ItemsIn(packs[index].Guid).Select(e => stock[e.Guid].Material.Name).Distinct()];
        Assert.Equal(["Peridot"], Names(0));
        Assert.Equal(["Peridot", "Yellow Topaz", "Zircon"], Names(1));
        Assert.Equal(["Red Garnet"], Names(2));
        Assert.Equal(["Green Garnet", "Opal", "White Sapphire"], Names(3));
        Assert.Equal(["Linen", "Steel"], Names(4));
        foreach (var pack in packs)
            foreach (var group in inv.ItemsIn(pack.Guid).Select(e => stock[e.Guid]).GroupBy(b => b.Material))
                Assert.Equal(group.OrderByDescending(b => b.Workmanship), group);
    }

    [Fact]
    public void A_full_pack_swap_uses_the_main_pack_and_leaves_unrelated_items_alone()
    {
        var rig = new VendorRig();
        var second = Pack(rig, 1);
        var first = Pack(rig, 2);
        var other = rig.NextGuid();
        rig.Arrive(other, "Other", 1, 0x80, 10);
        rig.Put(other, first);
        var zircon = Bag(rig, "Zircon", first);
        var peridot = Bag(rig, "Peridot", second);
        rig.Tick();
        Assert.Equal(3, Sort(rig.State));
        var inv = rig.State.Self.Inventory;
        Assert.Equal(first, inv.Find(other).Container);
        Assert.Equal(first, inv.Find(peridot).Container);
        Assert.Equal(second, inv.Find(zircon).Container);
    }

    [Fact]
    public void No_room_leaves_overflow_in_the_main_pack_and_no_money_blocks_the_order()
    {
        var rig = new VendorRig(0);
        var pack = Pack(rig, 1);
        Bag(rig, "Red Garnet", VendorRig.Player);
        Bag(rig, "Steel", VendorRig.Player);
        rig.Tick();
        Assert.Null(WrenStorage.Order(rig.State));
        Assert.Equal(1, Sort(rig.State));
        Assert.Single(rig.State.Self.Inventory.ItemsIn(pack));
        Assert.Equal(2, WrenWorkshop.Stock(rig.State).Count);
    }
}

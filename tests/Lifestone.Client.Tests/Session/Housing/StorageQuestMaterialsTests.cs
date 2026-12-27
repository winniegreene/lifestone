using System.Collections.Immutable;
using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Housing;

/// <summary>
/// The villa storage's quest materials (docs/session.md, the villa's storage section): a weenie class a quest she may still run uses never goes into a chest, and one found in a chest comes back to her packs. What these prove: the
/// rule's table over the Atlan wand's own file (a Pyreal Mote stays while the wand is to run and goes once it is done for good; an attuned item stays; an ordinary find goes); the take-back's room check and the fetch's due rule;
/// and a scripted storage trip in the basement that takes a stored mote back from the chest before it stores a find. The Pyreal Mote's burden 1 is the live loot line (cache/m6/sprint/run18/step3-levelup.log, 20:38:30 UTC:
/// "kept Pyreal Mote value 10 burden 1").
/// </summary>
public sealed class StorageQuestMaterialsTests
{
    private const uint Mote = 6353;
    private const uint Bar = 6329;
    private const string Wand = "atlan-wand";

    private static Quest WandQuest => QuestCatalog.Get(Wand);

    [Fact]
    public void Storage_leaves_a_forge_key_and_prepared_quill_in_the_pack()
    {
        var basement = new Basement();
        const uint key = 0x80002500, quill = 0x80002501;
        basement.Rig.Arrive(key, "Mana Forge Key", 38456, 0x80, 1);
        basement.Rig.Put(key);
        basement.Rig.Arrive(quill, "Inflictive Quill of Direction", 38750, 0x80, 1);
        basement.Rig.Put(quill);
        basement.Rig.Tick();

        var status = basement.Run(new StorageTripStation([key, quill], back: false));

        Assert.True(status == ScenarioStatus.Succeeded, basement.Dump);
        Assert.True(basement.Rig.State.Self.Inventory.Contains(key));
        Assert.True(basement.Rig.State.Self.Inventory.Contains(quill));
        Assert.Empty(basement.Rig.H.Net.Of(FakeSendKind.PutItemInContainer));
        Assert.Contains("reason=not-due:nothing-to-store", basement.Dump, StringComparison.Ordinal);
    }

    private static QuestMaterials MaterialsWith(bool wandDone)
    {
        var timers = new QuestTimers("Qwinnie");
        if (wandDone)
        {
            timers.Complete(WandQuest, DateTimeOffset.Parse("2026-11-23T20:00:00Z", System.Globalization.CultureInfo.InvariantCulture), QuestTimers.HowItem);
        }

        return QuestMaterials.Of(new[] { WandQuest }.Where(q => QuestMaterials.StillToRun(q, timers)));
    }

    [Fact]
    public void The_storage_rule_keeps_a_quests_materials_and_attuned_items_and_stores_an_ordinary_find()
    {
        Assert.Equal(Wand, QuestMaterials.Of([WandQuest]).QuestOf(Mote)); // the hunt-until's product
        Assert.Equal(Wand, QuestMaterials.Of([WandQuest]).QuestOf(Bar)); // a combine's product and the next combine's input

        (string Case, bool WandDone, uint Wcid, bool Attuned, string? Token)[] table =
        [
            ("a mote with the wand to run", false, Mote, false, StorageRule.QuestToken),
            ("the same mote with the wand done", true, Mote, false, null),
            ("an attuned item", false, 46128 + 999_000, true, "attuned"),
            ("an ordinary find", false, 3_000_000, false, null),
        ];
        foreach (var row in table)
        {
            var materials = MaterialsWith(row.WandDone);
            var item = new KeepItem(0x80000001, row.Case, false, row.Attuned, Held: true, Worn: false, materials.QuestOf(row.Wcid));
            var (moves, refused) = StorageRule.Plan([item], 0, 0);
            Assert.True(row.Token is null ? moves.Count == 1 && refused.Count == 0 : moves.Count == 0 && refused.Single().Token == row.Token, row.Case);
        }

        var mote = new KeepItem(0x80000002, "Pyreal Mote", false, false, true, false, Wand);
        Assert.Equal("the quest atlan-wand uses it", StorageRule.StaysWhy(mote, StorageRule.QuestToken));
    }

    [Fact]
    public void The_take_back_fits_her_slots_and_burden_and_the_fetch_is_due_for_a_material_seen_in_a_chest()
    {
        ChestItem a = new(1, "Pyreal Mote", Mote, 1, Wand), b = new(2, "Pyreal Bar", Bar, 4, Wand);
        var (takes, refused) = StorageRule.TakeBack([a, b], freeSlots: 1, burden: 0, capacity: 100);
        Assert.Equal([a], takes);
        Assert.Equal("no-slot", refused.Single().Token);
        (takes, refused) = StorageRule.TakeBack([a, b], freeSlots: 5, burden: 98, capacity: 100);
        Assert.Equal([a], takes); // 98 + 1 fits, then 99 + 4 is past the capacity
        Assert.Equal("too-heavy", refused.Single().Token);

        var house = VillaFacts.HouseAt(0xCB64)!;
        var memory = new VillaChestMemory();
        var materials = MaterialsWith(wandDone: false);
        Assert.Equal("chest-unread", StorageRule.FetchDue(house, memory, materials, lookUnread: true).Token);
        Assert.Equal("none-in-chest", StorageRule.FetchDue(house, memory, materials, lookUnread: false).Token);
        memory.Saw(house.Chests[0].Guid, [new ChestThing(0x80002000, Mote, "Pyreal Mote", 2)]);
        memory.Saw(house.Chests[1].Guid, []);
        var due = StorageRule.FetchDue(house, memory, materials, lookUnread: false);
        Assert.True(due.May);
        Assert.Equal("in-chest", due.Token);
        Assert.Contains("the chest 0x70389000 holds 'Pyreal Mote' x2: the quest atlan-wand uses it", due.Why, StringComparison.Ordinal);
        Assert.Equal("no-quest-material", StorageRule.FetchDue(house, memory, MaterialsWith(wandDone: true), lookUnread: true).Token); // the wand done for good: nothing is kept, so nothing is fetched
        Assert.Equal("walk-missing", StorageRule.FetchDue(VillaFacts.HouseAt(0x038B), memory, materials, lookUnread: true).Token);
        Assert.Equal("no-house", StorageRule.FetchDue(null, memory, materials, lookUnread: true).Token);

        var spec = VillaStations.Spec(VillaStep.Storage, items: [0x80001234u], materials: materials, fetch: true);
        var station = Assert.IsType<StorageTripStation>(VillaStations.Create(spec));
        Assert.True(station.Fetch);
        Assert.Equal(Wand, station.Materials.QuestOf(Bar));
    }

    private const uint Sliver = 6355, Nugget = 6354, Ingot = 6331;

    /// <summary>
    /// The fetch before an errand reads her packs with the resume's own logic (<see cref="QuestResume.Covers"/>): no trip when what she holds covers the quest from where it would start, even with a chest unseen; when she is
    /// short, the rule is the chests' as before. Held 4 motes, 1 sliver, 1 nugget and 1 bar are 18 mote equivalents (2^i a link, <see cref="QuestCombineChain"/>) against the hunt's 16, the live case
    /// (cache/m6/sprint/run18/step3-levelup.log, 22:07:53 UTC: "18 Pyreal Mote equivalents" after the take-back); without the bar, 10.
    /// </summary>
    [Fact]
    public void The_fetch_before_an_errand_is_due_only_when_her_packs_are_short_of_the_quest()
    {
        var house = VillaFacts.HouseAt(0xCB64)!;
        var materials = QuestMaterials.Of([WandQuest]);
        Dictionary<uint, int> covers = new() { [Mote] = 4, [Sliver] = 1, [Nugget] = 1, [Bar] = 1 }, shortOf = new() { [Mote] = 4, [Sliver] = 1, [Nugget] = 1 }, ingot = new() { [Ingot] = 1 };
        VillaChestMemory OneUnseen() { var m = new VillaChestMemory(); m.Saw(house.Chests[0].Guid, []); return m; }
        VillaChestMemory BothSeen(params ChestThing[] inFirst) { var m = new VillaChestMemory(); m.Saw(house.Chests[0].Guid, inFirst); m.Saw(house.Chests[1].Guid, []); return m; }
        (string Case, VillaChestMemory Memory, Dictionary<uint, int> Held, bool May, string Token, string Why)[] table =
        [
            ("packs cover it, a chest unseen", OneUnseen(), covers, false, "packs-cover", "the run starts at step 5 (recall: home by Lifestone Recall, the motes in the pack)"),
            ("packs cover it, a seen chest holding a mote", BothSeen(new ChestThing(0x80002000, Mote, "Pyreal Mote", 1)), covers, false, "packs-cover", "6353 x4 of 2"),
            ("past the hunt and the combines: the ingot held", new VillaChestMemory(), ingot, false, "packs-cover", "the run starts at step 10"),
            ("short, a chest unseen", OneUnseen(), shortOf, true, "chest-unread", "0x70389001"),
            ("short, both seen, none holds a material", BothSeen(), shortOf, false, "none-in-chest", "no chest of the house holds a quest material"),
            ("short, a seen chest holds a mote", BothSeen(new ChestThing(0x80002000, Mote, "Pyreal Mote", 1)), shortOf, true, "in-chest", "the chest 0x70389000 holds 'Pyreal Mote' x1"),
        ];
        foreach (var row in table)
        {
            var due = StorageRule.FetchDue(house, row.Memory, materials, lookUnread: true, WandQuest, w => row.Held.GetValueOrDefault(w));
            Assert.True(due.May == row.May && due.Token == row.Token && due.Why.Contains(row.Why, StringComparison.Ordinal), $"{row.Case}: {due.Token}: {due.Why}");
        }

        Assert.Contains("short: the hunt of step 4 holds 10 of 16 6353 equivalents", QuestResume.Covers(WandQuest, w => shortOf.GetValueOrDefault(w)).Why, StringComparison.Ordinal);
        Assert.Equal("chest-unread", StorageRule.FetchDue(house, OneUnseen(), materials, lookUnread: true).Token); // no quest named: no cover check, the chests' rule alone
    }

    /// <summary>
    /// A store trip in villa 1423's basement whose items all fit the first chest still opens the second (unseen this session), so the fetch before the errand that follows finds no chest unseen: the live case of
    /// cache/m6/sprint/run18/step3-levelup.log 22:07:53 UTC, where the trip opened 0x70389000 only and the fetch walked back for 0x70389001.
    /// </summary>
    [Fact]
    public void A_store_trip_that_fills_the_first_chest_opens_the_second_so_no_chest_is_left_unseen()
    {
        var basement = new Basement();
        const uint storedMote = 0x800024DC, find = 0x80003001;
        basement.InChest(storedMote, "Pyreal Mote", Mote, 1, 1);
        basement.Rig.Arrive(find, "Ring", 3_000_000, 0x08, 3300);
        basement.Rig.Put(find);
        basement.Rig.Tick();

        var status = basement.Run(new StorageTripStation([find], back: false, MaterialsWith(wandDone: false)));

        Assert.True(status == ScenarioStatus.Succeeded, basement.Dump);
        var memory = VillaChestMemory.For(basement.Rig.State);
        Assert.All(basement.House.Chests, ch => Assert.True(memory.Read(ch.Guid), $"0x{ch.Guid:X8} unseen: {basement.Dump}"));
        Assert.True(basement.LineOf("storage: take back: the chest 0x70389001 holds no quest material") >= 0, basement.Dump);
        Assert.True(basement.LineOf("villa_storage: house=1423 asked=1 moved=1 refused=0 left=0 taken=1 take_refused=0 chests=2 ok=yes reason=stored") >= 0, basement.Dump);
        Assert.False(StorageRule.FetchDue(basement.House, memory, MaterialsWith(wandDone: false), lookUnread: true).May); // nothing unseen, nothing held back in a chest
    }

    [Theory]
    [InlineData(26, 15, 0, "storage-ceiling")]
    [InlineData(26, 26, 0, "chests-full")]
    [InlineData(25, 15, 1, "storage-ceiling")]
    [InlineData(0, 26, 2, "stored")]
    public void A_cold_storage_trip_checks_both_chests_before_moving_anything(int a, int b, int moved, string reason)
    {
        var basement = new Basement();
        for (var i = 0; i < a + b; i++)
            basement.InChest(0x80001000u + (uint)i, "Old find", 9000, 1, 1, index: i < a ? 0 : 1);
        uint[] finds = [0x80003001, 0x80003002];
        foreach (var id in finds)
        {
            basement.Rig.Arrive(id, "Ring", 3_000_000, 0x08, 3300);
            basement.Rig.Put(id);
        }
        basement.Rig.Tick();
        var status = basement.Run(new StorageTripStation(finds, back: false));
        Assert.True(status == (moved == 0 ? ScenarioStatus.Failed : ScenarioStatus.Succeeded), basement.Dump);
        Assert.Equal(a + b + moved, VillaChestMemory.For(basement.Rig.State).Used(basement.House, liveOnly: true));
        Assert.Equal(2 - moved, finds.Count(id => basement.Rig.State.Self.Inventory.Contains(id)));
        Assert.True(basement.LineOf("reason=" + reason) >= 0, basement.Dump);
    }

    /// <summary>The basement's chest as the server answers it: its Use lists its contents (0196) and ends (UseDone), a move into or out of it is the 0022, and the close is the 0052.</summary>
    private sealed class Basement
    {
        private readonly Dictionary<uint, HashSet<uint>> _inChest = [];
        private readonly HashSet<uint> _packs = [];
        public bool RefuseEmptying { get; set; }
        private int _seen;
        private uint _event = 100;

        public Basement()
        {
            Rig = new VendorRig(1000);
            Shops = new ScriptedShop(Rig) { AnswersIdentify = true };
            House = VillaFacts.HouseAt(0xCB64)!;
            Chest = House.Chests[0];
            var state = Rig.State;
            state.House = new OwnedHouse(new HouseDataMsg(1_700_000_000, 1_700_000_000, (uint)HouseType.Villa, false, [], [], new AcPosition(House.House.Cell, House.House.Point, Quaternion.Identity)), 0);
            state.HouseStatus = HouseOwnership.Owned;
            foreach (var chest in House.Chests)
            {
                Rig.PlaceAt(chest.Guid, chest.Name, chest.Cell, chest.Point, 1f, chest.Wcid);
                _inChest[chest.Guid] = [];
            }

            Rig.StandAt(Chest.Cell, Chest.Point + new Vector3(0.5f, 0, 0)); // in the basement beside the chest: no house recall
            Rig.Tick();
        }

        public VendorRig Rig { get; }

        public ScriptedShop Shops { get; }

        public VillaHouse House { get; }

        public PlacedThing Chest { get; }

        /// <summary>An item in the chest, with its burden and stack.</summary>
        public void InChest(uint guid, string name, uint wcid, int burden, ushort stack, uint itemType = 0x80, int index = 0)
        {
            var target = House.Chests[index].Guid;
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name, itemType: itemType);
            Rig.H.R.Reducer.OnCreateObject(
                Rig.H.R.Context,
                basis with { Weenie = basis.Weenie with { Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.Burden | WeenieHeaderFlags.StackSize, WeenieClassId = wcid, ContainerId = target, Burden = (ushort)burden, StackSize = stack } },
                isUpdate: false);
            _inChest[target].Add(guid);
        }

        private void View(uint id, IEnumerable<uint> items) =>
            Rig.H.R.Reducer.OnViewContents(Rig.H.R.Context, new GameEventHeader(VendorRig.Player, ++_event, GameEventTypes.ViewContents),
                new ViewContentsEvent(id, [.. items.Select(g => new ViewContentsEntry(g, _packs.Contains(g) ? 1u : 0u))]));

        public void Pack(uint id, uint owner, params uint[] items)
        {
            _packs.Add(id);
            _inChest[id] = [.. items];
            var basis = ReducerHarness.Create(id, ReducerHarness.Stamps(), null, name: "Pack", itemType: PackSwap.ContainerType);
            Rig.H.R.Reducer.OnCreateObject(Rig.H.R.Context, basis with
            {
                Weenie = basis.Weenie with { WeenieClassId = PackSwap.PackWcid, ContainerId = owner, ItemsCapacity = PackLayout.SidePackCapacity },
            }, isUpdate: false);
            if (owner == VendorRig.Player)
            {
                Rig.Put(id, containerType: 1);
                View(id, items);
            }
            else _inChest[owner].Add(id);
            foreach (var item in items)
            {
                var content = ReducerHarness.Create(item, ReducerHarness.Stamps(), null, name: "Ring", itemType: 8);
                Rig.H.R.Reducer.OnCreateObject(Rig.H.R.Context, content with
                {
                    Weenie = content.Weenie with { WeenieClassId = 9999, ContainerId = id },
                }, isUpdate: false);
            }
            Rig.Tick();
        }

        public JourneyContext Context() => new() { Character = "Qwinnie", Account = "qwinnie", Log = Rig.H.Log, Travel = new LogisticsStationTests.TripTravel(Rig), Spells = new Dictionary<uint, SpellInfo>() };

        public void PackShop()
        {
            var vendor = VillaPacks.Seller(Context())!;
            Rig.PlaceAt(vendor.Guid, vendor.Name, vendor.Cell, vendor.Point, 2f, vendor.Wcid);
            var shop = Shops.Add(vendor.Guid, vendor.BuysItemTypes);
            shop.Rows.Add((-1, Rig.NextGuid(), "Pack", PackSwap.PackWcid, PackSwap.ContainerType, 50));
            shop.ContainerTypes[PackSwap.PackWcid] = 1;
            Rig.Tick();
        }

        public void Pump()
        {
            Shops.Pump();
            var sends = Rig.H.Net.Sends;
            for (; _seen < sends.Count; _seen++)
            {
                var send = sends[_seen];
                if (send.Kind == FakeSendKind.Use && _inChest.TryGetValue(send.Guid, out var contents))
                {
                    View(send.Guid, contents);
                    foreach (var id in contents.Where(_packs.Contains)) View(id, _inChest[id]);
                    Rig.UseDone();
                }
                else if (send.Kind == FakeSendKind.PutItemInContainer)
                {
                    var to = uint.Parse(send.Target!, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
                    if (RefuseEmptying && to == VendorRig.Player)
                    {
                        Rig.ItemRefusal(send.Guid);
                        continue;
                    }
                    foreach (var (chest, held) in _inChest)
                    {
                        if (chest == to)
                        {
                            held.Add(send.Guid);
                        }
                        else
                        {
                            held.Remove(send.Guid);
                        }
                    }

                    Rig.Put(send.Guid, to, _packs.Contains(send.Guid) ? 1u : 0u);
                }
                else if (send.Kind == FakeSendKind.NoLongerViewingContents)
                {
                    Rig.H.R.Reducer.OnCloseGroundContainer(Rig.H.R.Context, new GameEventHeader(VendorRig.Player, ++_event, GameEventTypes.CloseGroundContainer), new CloseGroundContainerEvent(send.Guid));
                }
            }
        }

        public ScenarioStatus Run(IStation station)
        {
            return new J3aStationRig(Rig.R).Run(station.Start(Context()), 300, pump: Pump);
        }

        public IEnumerable<string> Lines => Rig.H.Log.Entries.Select(e => e.Message);

        public int LineOf(string part) => Lines.ToList().FindIndex(l => l.Contains(part, StringComparison.Ordinal));

        public string Dump => string.Join(" | ", Lines.Where(l => l.Contains("storage", StringComparison.Ordinal)));
    }

    [Fact]
    public void VillaPacksFillBothEmptySlotsAndReplaceOnlyThosePacksAtHome()
    {
        var b = new Basement();
        b.PackShop();
        for (uint i = 0; i < 3; i++) b.Pack(0x80007000 + i, VendorRig.Player, 0x80008000 + i);
        var memory = VillaChestMemory.For(b.Rig.State);
        Assert.True(VillaPacks.Due(b.Context(), b.Rig.State, b.House));
        var status = b.Run(VillaStations.Create(VillaStations.Spec(VillaStep.Storage, fitPacks: true)));
        Assert.True(status == ScenarioStatus.Succeeded, b.Dump);
        Assert.Equal(2, b.Shops.Buys);
        Assert.Equal(3, PackLayout.SidePacks(b.Rig.State).Count);
        Assert.Equal(100, memory.Capacity(b.House));
        Assert.All(b.House.Chests, chest => Assert.Equal(24, Assert.Single(memory.Holding(chest.Guid)).PackSlots));
        for (uint i = 0; i < 3; i++) Assert.True(b.Rig.State.Self.Inventory.Contains(0x80008000 + i));
        Assert.False(VillaPacks.Due(b.Context(), b.Rig.State, b.House));
        Assert.Equal(0, b.Shops.Drops);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void VillaPacksSkipOccupiedSlotsAndNeverTransferContentsOnRefusal(bool refuse, int expected)
    {
        var b = new Basement { RefuseEmptying = refuse };
        b.PackShop();
        b.Pack(0x80006000, b.Chest.Guid, 0x80006001);
        for (uint i = 0; i < 3; i++) b.Pack(0x80007000 + i, VendorRig.Player, 0x80008000 + i);
        var status = b.Run(new StorageTripStation([], fetch: true, fitPacks: true));
        Assert.True(status == ScenarioStatus.Succeeded, b.Dump);
        Assert.Equal(expected, b.Shops.Buys);
        Assert.Equal(3, PackLayout.SidePacks(b.Rig.State).Count);
        var memory = VillaChestMemory.For(b.Rig.State);
        Assert.Equal(1, memory.Occupied(b.Chest.Guid));
        Assert.Contains(memory.Holding(b.Chest.Guid), item => item.Guid == 0x80006001);
        for (uint i = 0; i < 3; i++) Assert.True(b.Rig.State.Self.Inventory.Contains(0x80008000 + i));
    }

    [Fact]
    public void VillaPacksCountTheirContentsAndShareTheEightyPercentLimitAcrossChests()
    {
        var b = new Basement();
        for (var index = 0; index < 2; index++)
        {
            var start = 0x80004000u + (uint)index * 100;
            for (uint i = 0; i < VillaFacts.ChestItems; i++) b.InChest(start + i, "Chalice", 9999, 1, 1, index: index);
            b.Pack(start + 30, b.House.Chests[index].Guid, [.. Enumerable.Range(0, 13 + index).Select(i => start + 40 + (uint)i)]);
        }
        uint[] finds = [0x80007001, 0x80007002];
        foreach (var id in finds)
        {
            b.Rig.Arrive(id, "Ring", 3_000_000, 0x08, 3300);
            b.Rig.Put(id);
        }
        b.Rig.Tick();
        Assert.True(b.Run(new StorageTripStation(finds, back: false)) == ScenarioStatus.Succeeded, b.Dump);
        var memory = VillaChestMemory.For(b.Rig.State);
        Assert.Equal(100, memory.Capacity(b.House));
        Assert.Equal(80, memory.Used(b.House, liveOnly: true));
        Assert.Single(finds, b.Rig.State.Self.Inventory.Contains);
        Assert.True(b.LineOf("reason=storage-ceiling") >= 0, b.Dump);
    }

    [Fact]
    public void VillaPacksOverflowIntoTheNestedPackAndRetrieveFromItOnReopen()
    {
        var b = new Basement();
        const uint pack = 0x80007600, ring = 0x80007900;
        var chest = b.House.Chests[1].Guid;
        b.Pack(pack, chest);
        for (uint i = 0; i < VillaFacts.ChestItems; i++) b.InChest(0x80005000 + i, "Chalice", 9999, 1, 1, index: 1);
        b.Rig.Arrive(ring, "Ring", 3_000_000, 0x08, 3300);
        b.Rig.Put(ring);
        b.Rig.Tick();
        Assert.True(b.Run(new StorageTripStation([ring], back: false)) == ScenarioStatus.Succeeded, b.Dump);
        Assert.False(b.Rig.State.Self.Inventory.Contains(ring), b.Dump);
        var memory = VillaChestMemory.For(b.Rig.State);
        Assert.Equal(27, memory.Occupied(chest));
        Assert.Contains(b.Rig.H.Net.Sends, send => send.Guid == ring && send.Target == "80007600");
        Assert.True(b.Run(new StorageTripStation([], back: false, take: [ring])) == ScenarioStatus.Succeeded, b.Dump);
        Assert.True(b.Rig.State.Self.Inventory.Contains(ring), b.Dump);
        Assert.Equal(26, memory.Occupied(chest));
        Assert.Null(b.Rig.State.Containers.Viewed);
        Assert.False(b.Rig.State.Containers.TryGet(pack, out _));
    }

    [Fact]
    public void A_storage_trip_takes_a_stored_mote_back_from_the_chest_before_it_stores_a_find_and_keeps_the_motes_in_her_pack()
    {
        var basement = new Basement();
        const uint storedMote = 0x800024DC, heldMote = 0x800024AD, find = 0x80003001;
        basement.InChest(storedMote, "Pyreal Mote", Mote, 1, 1);
        basement.Rig.Arrive(heldMote, "Pyreal Mote", Mote, 0x80, 10);
        basement.Rig.Put(heldMote);
        basement.Rig.Arrive(find, "Ring", 3_000_000, 0x08, 3300);
        basement.Rig.Put(find);
        basement.Rig.Tick();

        var status = basement.Run(new StorageTripStation([heldMote, find], back: false, MaterialsWith(wandDone: false)));

        Assert.True(status == ScenarioStatus.Succeeded, basement.Dump);
        var inventory = basement.Rig.State.Self.Inventory;
        Assert.True(inventory.Contains(storedMote), basement.Dump); // the stored mote is back in her pack, so the quest's pack count is the whole count
        Assert.True(inventory.Contains(heldMote), basement.Dump); // the held mote never went in
        Assert.False(inventory.Contains(find), basement.Dump);
        var took = basement.LineOf($"storage: take back: check after: 'Pyreal Mote' 0x{storedMote:X8} is in the packs");
        var stored = basement.LineOf($"storage: check after the move: 'Ring' 0x{find:X8} is in the chest 0x{basement.House.Chests[1].Guid:X8}");
        Assert.True(took >= 0 && stored > took, basement.Dump); // the take-back comes before the store
        Assert.True(basement.LineOf($"storage: 'Pyreal Mote' 0x{heldMote:X8} stays in the packs: the quest atlan-wand uses it") >= 0, basement.Dump);
        Assert.True(basement.LineOf("storage: check before: already in the basement") >= 0, basement.Dump);
        Assert.True(basement.LineOf("villa_storage: house=1423 asked=2 moved=1 refused=1 left=0 taken=1 take_refused=0 chests=2 ok=yes reason=stored") >= 0, basement.Dump);
        var memory = VillaChestMemory.For(basement.Rig.State).Everything();
        Assert.Equal([find], memory.Select(t => t.Guid)); // the chest holds the find and no mote
    }

    /// <summary>
    /// A retrieve or discard order's pieces (<see cref="StorageTripStation.Take"/>; docs/session.md section 117, "Retrieve and discard"), check, act, check: a piece the chest lists is taken into her main pack and gone from the
    /// chest's view and memory; one no chest lists is named <c>not-in-chest</c> after every unseen chest was opened for it; one with no free slot stays in the chest, named <c>no-room</c>, and the trip still ends well.
    /// </summary>
    [Fact]
    public void An_orders_pieces_are_taken_from_the_chest_and_one_not_found_or_without_room_is_named_on_the_line()
    {
        const uint ring = 0x80003101, sword = 0x80003102, absent = 0x80003199;

        var basement = new Basement();
        basement.InChest(ring, "Ring", 3_000_000, 1, 1);
        basement.InChest(sword, "Sword", 3_000_002, 1, 1);
        basement.Rig.Tick();
        var status = basement.Run(new StorageTripStation([], back: false, take: [ring, absent]));

        Assert.True(status == ScenarioStatus.Succeeded, basement.Dump);
        Assert.True(basement.Rig.State.Self.Inventory.Contains(ring), basement.Dump);
        Assert.False(basement.Rig.State.Self.Inventory.Contains(sword), basement.Dump); // not named: it stays
        Assert.True(basement.LineOf($"storage: take back: check after: 'Ring' 0x{ring:X8} is in the packs") >= 0, basement.Dump);
        Assert.True(basement.LineOf($"storage: take: 0x{absent:X8} is in none of the 2 chests opened: not-in-chest") >= 0, basement.Dump); // unlisted: every chest unseen this session was opened for it
        Assert.True(basement.LineOf($"chests=2 ok=yes reason=fetched take=2 took=1 take_missing={absent:X8} take_no_room=- take_failed=-") >= 0, basement.Dump);
        Assert.Equal([sword], VillaChestMemory.For(basement.Rig.State).Holding(basement.Chest.Guid).Select(t => t.Guid)); // the memory struck the ring

        var full = new Basement();
        full.InChest(ring, "Ring", 3_000_000, 1, 1);
        for (uint i = 0; i < Lifestone.Client.Session.Mage.GearKit.PackCapacity; i++)
        {
            full.Rig.Arrive(0x80004000 + i, "Stone", 3_000_001, 0x80, 1);
            full.Rig.Put(0x80004000 + i);
        }

        full.Rig.Tick();
        var memory = VillaChestMemory.For(full.Rig.State);
        memory.Saw(full.House.Chests[1].Guid, []); // seen this session: the piece's chest is known, so only it is opened
        memory.Saw(full.Chest.Guid, [new ChestThing(ring, 3_000_000, "Ring", 1)]);
        status = full.Run(new StorageTripStation([], back: false, take: [ring]));

        Assert.True(status == ScenarioStatus.Succeeded, full.Dump); // an order's piece without room does not fail the trip: the order reads it
        Assert.False(full.Rig.State.Self.Inventory.Contains(ring), full.Dump);
        Assert.True(full.LineOf($"storage: take back: 'Ring' 0x{ring:X8} stays in the chest: no-slot (an order names it): no-room") >= 0, full.Dump);
        Assert.True(full.LineOf($"chests=1 ok=yes reason=looked take=1 took=0 take_missing=- take_no_room={ring:X8} take_failed=-") >= 0, full.Dump);
    }

    [Fact]
    public void A_take_back_with_no_free_slot_is_a_named_failure_and_the_mote_stays_in_the_chest()
    {
        var basement = new Basement();
        const uint storedMote = 0x800024DC;
        basement.InChest(storedMote, "Pyreal Mote", Mote, 1, 1);
        for (uint i = 0; i < Lifestone.Client.Session.Mage.GearKit.PackCapacity; i++)
        {
            basement.Rig.Arrive(0x80004000 + i, "Stone", 3_000_001, 0x80, 1);
            basement.Rig.Put(0x80004000 + i);
        }

        basement.Rig.Tick();

        var status = basement.Run(new StorageTripStation([], back: false, MaterialsWith(wandDone: false), fetch: true));

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.False(basement.Rig.State.Self.Inventory.Contains(storedMote));
        Assert.True(basement.LineOf($"storage: take back: 'Pyreal Mote' 0x{storedMote:X8} stays in the chest: no-slot (the quest atlan-wand uses it)") >= 0, basement.Dump);
        Assert.True(basement.LineOf("storage:take-back-no-room: quest materials stay in the chest, her packs have no room for them") >= 0, basement.Dump);
        Assert.True(basement.LineOf("chests=2 ok=no reason=take-back-no-room") >= 0, basement.Dump); // the fetch looked in both unseen chests
        Assert.Equal([storedMote], VillaChestMemory.For(basement.Rig.State).Holding(basement.Chest.Guid).Select(t => t.Guid)); // the memory still names it: the next fetch is due
    }

    /// <summary>
    /// What the chests never keep comes back out (<see cref="VillaSchedule.ComesBack"/>), check, act, check: a trade note and a caster seen in the open chest go to her main pack while it keeps
    /// <see cref="Lifestone.Client.Session.Quartermaster.GearKeep.TakeBackFreeSlots"/> free, and any other thing stays. With her main pack at that line they stay in the chest by name and the trip still ends well.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_storage_trip_brings_a_trade_note_and_a_caster_back_out_of_the_chest_while_her_main_pack_keeps_its_free_slots(bool packAtTheLine)
    {
        var basement = new Basement();
        const uint note = 0x80005689, baton = 0x800083D4, scroll = 0x80003002;
        basement.InChest(note, "Trade Note (50,000)", 3_000_020, 1, 2, VendorStock.PromissoryNoteType);
        basement.InChest(baton, "Nether Baton", 3_000_021, 50, 1, Lifestone.Client.Session.Mage.SelfEquipJudge.CasterType);
        basement.InChest(scroll, "Scroll of Fiery Blessing", 3_000_022, 5, 1);
        if (packAtTheLine)
        {
            for (uint i = 0; i < Lifestone.Client.Session.Mage.GearKit.PackCapacity - Lifestone.Client.Session.Quartermaster.GearKeep.TakeBackFreeSlots; i++)
            {
                basement.Rig.Arrive(0x80004000 + i, "Stone", 3_000_001, 0x80, 1);
                basement.Rig.Put(0x80004000 + i);
            }
        }

        basement.Rig.Tick();

        var status = basement.Run(new StorageTripStation([], back: false, fetch: true)); // the trip the schedule sends for them: it opens every chest unread or seen holding one

        Assert.True(status == ScenarioStatus.Succeeded, basement.Dump);
        var inventory = basement.Rig.State.Self.Inventory;
        var held = VillaChestMemory.For(basement.Rig.State).Holding(basement.Chest.Guid);
        Assert.False(inventory.Contains(scroll), basement.Dump);
        if (packAtTheLine)
        {
            Assert.False(inventory.Contains(note) || inventory.Contains(baton), basement.Dump);
            Assert.True(basement.LineOf($"storage: take back: 2 trade note(s) or caster(s) stay in the chest 0x{basement.Chest.Guid:X8}: her main pack keeps 5 free slots") >= 0, basement.Dump);
            Assert.Equal([note, baton, scroll], held.Select(t => t.Guid));
            Assert.Equal([VendorStock.PromissoryNoteType, Lifestone.Client.Session.Mage.SelfEquipJudge.CasterType, 0x80u], held.Select(t => t.ItemType)); // the memory names their kinds: the next town trip weighs the take-back
            return;
        }

        Assert.True(inventory.Contains(note) && inventory.Contains(baton), basement.Dump);
        Assert.True(basement.LineOf($"storage: take back: 'Nether Baton' 0x{baton:X8} from the chest 0x{basement.Chest.Guid:X8}: the chests never keep a trade note or a caster") >= 0, basement.Dump);
        Assert.Equal([scroll], held.Select(t => t.Guid)); // the chest keeps the scroll, and its memory no longer names the note or the caster
    }
}

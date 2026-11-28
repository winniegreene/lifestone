using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The loot table (<see cref="LootTable"/>, docs/loot-table.md): the writer's shape over a fixed draw, the floor it sets for the rest of a load cycle from fixed samples, and the loot rule's decisions on a corpse with the floor in
/// force (<see cref="MageLootVerdict.TableFloor"/>) beside the standing rules it leaves alone. Nothing here draws from luck: the draw is seeded and every assert reads fixed inputs.
/// </summary>
public sealed class LootTableTests
{
    private const uint Melee = 0x1;
    private const uint Armour = 0x2;
    private const uint Clothing = 0x4;
    private const uint Money = 0x40;
    private const uint Gem = 0x800;
    private const uint Component = 0x1000;
    private const uint Writable = 0x2000;

    /// <summary>A fixed draw of samples over five kinds, one of them left by a standing rule and one that no vendor buys.</summary>
    private static LootTable Drawn(int corpses = 400)
    {
        var random = new Random(1234);
        var kinds = new (CorpseLootKey Key, string Name, int Value, int Burden, double Chance, string? LeftBy, bool Sold)[]
        {
            (new(8326, Component, false), "Copper Pea", 5000, 10, 0.3, null, true),
            (new(30, Melee, true), "Schlager", 3200, 416, 0.8, null, true),
            (new(121, Clothing, true), "Gloves", 12000, 38, 0.2, null, true),
            (new(21152, Armour, true), "Covenant Breastplate", 30000, 1900, 0.1, "needs a defence skill", true),
            (new(273, Money, false), "Pyreal", 400, 0, 0.5, null, true),
            (new(9999, 0x80, false), "Trophy", 0, 20, 0.2, null, false),
        };
        var samples = new List<LootSample>();
        for (var corpse = 0; corpse < corpses; corpse++)
        {
            foreach (var k in kinds)
            {
                if (random.NextDouble() < k.Chance)
                {
                    var value = (long)(k.Value * (0.8 + (0.4 * random.NextDouble())));
                    samples.Add(new LootSample(corpse, k.Key, k.Name, value, k.Burden, k.Sold ? (long)Math.Floor((0.9 * value) + 0.1) : 0, k.LeftBy));
                }
            }
        }

        return LootTable.Build("test-ground", ["30 Test Creature x1"], corpses, 1234, "a fixed draw", samples);
    }

    [Fact]
    public void The_writer_keys_each_kind_by_what_the_corpse_shows_and_its_steps_and_sold_list_hold_only_what_sells()
    {
        var table = Drawn();

        Assert.Equal(6, table.Rows.Count);
        Assert.Equal(table.ItemsPerCorpse, table.Rows.Sum(r => r.PerCorpse), 9);
        Assert.Equal(table.PayoutPerCorpse, table.Rows.Sum(r => r.MeanPayout * r.Count) / table.Corpses, 6);
        Assert.True(table.Rows.Zip(table.Rows.Skip(1)).All(p => p.First.MeanPayout * p.First.Count >= p.Second.MeanPayout * p.Second.Count), "the rows go by their share of the payout, the highest first");
        Assert.Equal(1.0, table.Rows.Single(r => r.Key == "21152:0x2:magic").LeftBy);
        Assert.True(double.IsPositiveInfinity(table.Rows.Single(r => r.Name == "Pyreal").PayoutPerBurden), "money is weightless");
        Assert.Equal(LootTable.StepGrid.Count, table.Steps.Count);
        Assert.True(table.Steps.Zip(table.Steps.Skip(1)).All(p => p.First.ItemsPerCorpse >= p.Second.ItemsPerCorpse && p.First.BurdenPerCorpse >= p.Second.BurdenPerCorpse), "a higher step never yields more");

        // the sold list: neither the standing rule's leaves nor what no vendor buys; a pea and a coin take no main-pack slot
        var soldCount = table.Rows.Where(r => r.Name is "Copper Pea" or "Schlager" or "Gloves" or "Pyreal").Sum(r => r.Count);
        Assert.Equal(soldCount, table.Sold.Count);
        Assert.All(table.Sold, x => Assert.True(x[0] > 0));
        Assert.Equal(table.Rows.Single(r => r.Name == "Copper Pea").Count + table.Rows.Single(r => r.Name == "Pyreal").Count, table.Sold.Count(x => x[2] == 0));
    }

    [Fact]
    public void The_table_reads_back_from_its_file_as_written()
    {
        var table = Drawn();

        var back = LootTable.FromJson(table.ToJson());

        Assert.Equal(table.Rows, back.Rows);
        Assert.Equal(table.Steps, back.Steps);
        Assert.Equal(table.Sold.Select(x => string.Join(',', x)), back.Sold.Select(x => string.Join(',', x)));
        Assert.Equal(table.FloorFor(20_000, 80, 140), back.FloorFor(20_000, 80, 140));
    }

    private sealed class MemoryFiles(Dictionary<string, string> files) : ILootTableFiles
    {
        public string? ReadText(string ground) => files.TryGetValue(ground, out var text) ? text : null;

        public string Where(string ground) => "memory/" + ground + ".json";
    }

    [Fact]
    public void The_store_reads_the_tables_the_host_supplies_and_names_the_todo_when_it_has_none()
    {
        try
        {
            LootTableStore.Use(null);
            Assert.Null(LootTableStore.For("loot-table-test-ground", out var none));
            Assert.StartsWith(LootTableStore.MissingTodo + ": the host supplied no loot table files", none, StringComparison.Ordinal);

            LootTableStore.Use(new MemoryFiles(new() { ["loot-table-test-ground"] = Drawn(50).ToJson(), ["loot-table-test-bad"] = "{" }));
            Assert.Equal(50, LootTableStore.For("loot-table-test-ground", out var read)!.Corpses);
            Assert.Equal("read memory/loot-table-test-ground.json", read);
            Assert.Null(LootTableStore.For("loot-table-test-absent", out var absent));
            Assert.StartsWith(LootTableStore.MissingTodo + ": no memory/loot-table-test-absent.json", absent, StringComparison.Ordinal);
            Assert.Null(LootTableStore.For("loot-table-test-bad", out var bad));
            Assert.StartsWith(LootTableStore.MissingTodo + ": memory/loot-table-test-bad.json did not read", bad, StringComparison.Ordinal);
        }
        finally
        {
            LootTableStore.Use(null);
        }
    }

    [Theory]
    [InlineData("8326:0x1000:plain", 8326u, 0x1000u, false)]
    [InlineData("121:0x4:magic", 121u, 0x4u, true)]
    public void A_key_is_written_and_read_the_same(string text, uint wcid, uint itemType, bool magic)
    {
        var key = new CorpseLootKey(wcid, itemType, magic);

        Assert.Equal(text, key.ToString());
        Assert.Equal(key, CorpseLootKey.Parse(text));
    }

    /// <summary>Ten corpses, each with one of three kinds: 1000 for 10 burden, 500 for 100, 100 for 1000; every one takes a slot.</summary>
    private static LootTable ThreeKinds() => LootTable.Build("three", ["1 Test x1"], 10, 0, "fixed", [.. Enumerable.Range(0, 10).SelectMany(c => new[]
    {
        new LootSample(c, new(1, Gem, false), "Gem", 1000, 10, 1000),
        new LootSample(c, new(2, Armour, false), "Cap", 500, 100, 500),
        new LootSample(c, new(3, Melee, false), "Club", 100, 1000, 100),
    })]);

    [Fact]
    public void The_floor_fills_the_room_with_the_best_items_first_and_prices_the_first_that_does_not_fit()
    {
        var table = ThreeKinds();

        // 110 burden and 2 slots a corpse: the gems and the caps fill it exactly (1100 burden, 20 slots over the 10 corpses); the club's score sets the line:
        // 100 / (1000/110 + 1/2) = 10.43, so a burden unit is priced at 10.43/110 and a slot at 10.43/2
        var floor = table.FloorFor(roomBurden: 1100, roomSlots: 20, corpsesLeft: 10);

        Assert.NotNull(floor);
        Assert.Equal(100 / ((1000 / 110.0) + 0.5) / 110, floor!.PerBurden, 9);
        Assert.Equal(100 / ((1000 / 110.0) + 0.5) / 2, floor.PerSlot, 9);
        Assert.False(LootTable.Under(floor, 1000, 10, Gem));
        Assert.False(LootTable.Under(floor, 500, 100, Armour));
        Assert.True(LootTable.Under(floor, 99, 1000, Melee)); // the club itself sits on the line it set
        Assert.Contains("the best 20 of the table's 30 sold items fill it", floor.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void Room_for_everything_sets_no_floor_and_no_room_prices_every_item_out()
    {
        var table = ThreeKinds();

        Assert.Null(table.FloorFor(roomBurden: 20_000, roomSlots: 100, corpsesLeft: 10));
        Assert.Null(table.FloorFor(roomBurden: 1000, roomSlots: 10, corpsesLeft: 0));

        var none = table.FloorFor(roomBurden: 0, roomSlots: 0, corpsesLeft: 10);
        Assert.NotNull(none);
        Assert.True(LootTable.Under(none!, 999, 10, Gem)); // the best gem itself sets the line, and nothing under it is taken
        Assert.True(LootTable.Under(none!, 500, 100, Armour));
        Assert.False(LootTable.Under(none!, 5000, 10, Component), "a weightless, slotless share of the room is not priced: a component takes no slot");
    }

    [Fact]
    public void The_cycle_reads_no_floor_until_its_corpse_rate_is_read_then_shares_the_room_to_the_ramps_end()
    {
        var load = CycleLoad.For(new GameState());
        load.Begin("three", clock: 0, burden: 10_000, capacity: 20_000, new CycleLoadSettings(), topPercent: 150);
        var table = ThreeKinds();

        for (var i = 0; i < CycleLoad.TableFloorMinCorpses - 1; i++)
        {
            load.NoteCorpse();
        }

        Assert.Null(load.TableFloor(table, CycleLoad.TableFloorMinSeconds, 10_000, 20_000, 40, 100, hasJumps: false, out var early));
        Assert.Contains("no table floor yet", early, StringComparison.Ordinal);

        load.NoteCorpse();
        var floor = load.TableFloor(table, 600, 19_000, 20_000, 40, 100, hasJumps: false, out var why);

        // not comfortable yet, so the line at the ramp's end is the base 100%: 1000 burden of room and 40 slots for 10 corpses a 600 s over the 3000 s left, 50 corpses
        Assert.Contains("room to the line 100% then: burden 1000, 40 slot(s)", why, StringComparison.Ordinal);
        Assert.Equal(table.FloorFor(1000, 40, 50), floor);
    }

    /// <summary>A session whose last cycle on <paramref name="ground"/> read 10 corpses in 600 s, and a new cycle begun on <paramref name="next"/> at 1000 s with one corpse planned: its opening.</summary>
    private static CycleLoad Opening(string ground, string next)
    {
        var load = CycleLoad.For(new GameState());
        load.Begin(ground, clock: 0, burden: 10_000, capacity: 20_000, new CycleLoadSettings(), topPercent: 150);
        for (var i = 0; i < CycleLoad.TableFloorMinCorpses; i++)
        {
            load.NoteCorpse();
        }

        Assert.NotNull(load.TableFloor(ThreeKinds(), 600, 19_000, 20_000, 40, 100, hasJumps: false, out _));
        load.End();
        load.Begin(next, clock: 1000, burden: 19_000, capacity: 20_000, new CycleLoadSettings(), topPercent: 150);
        load.NoteCorpse();
        return load;
    }

    [Fact]
    public void The_opening_of_a_cycle_prices_the_room_with_her_last_cycles_corpse_rate_on_the_ground()
    {
        var table = ThreeKinds();
        var load = Opening("three", "three");

        var floor = load.TableFloor(table, 1010, 19_000, 20_000, 40, 100, hasJumps: false, out var why);

        // 10 corpses in 600 s carried over the 3590 s left of the new cycle's hour: 59.8 corpses share 1000 burden and 40 slots
        var expected = table.FloorFor(1000, 40, 10.0 / 600 * 3590)!;
        Assert.NotNull(floor);
        Assert.Equal(expected.PerBurden, floor!.PerBurden, 9);
        Assert.Equal(expected.PerSlot, floor.PerSlot, 9);
        Assert.StartsWith(expected.Why, floor.Why, StringComparison.Ordinal);
        Assert.Contains("the corpse rate 60 an hour, her last cycle's on this ground, until the cycle's corpse rate is read after 10 corpses and 300 s (1 in 10 s)", why, StringComparison.Ordinal);
        Assert.Contains("her last cycle's on this ground", floor.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_ground_with_no_rate_of_its_own_opens_with_the_lowest_rate_of_the_sessions_grounds_and_a_fresh_session_with_none()
    {
        var table = ThreeKinds();
        var load = Opening("three", "fast");
        for (var i = 0; i < 2 * CycleLoad.TableFloorMinCorpses - 1; i++)
        {
            load.NoteCorpse();
        }

        Assert.NotNull(load.TableFloor(table, 1600, 19_000, 20_000, 40, 100, hasJumps: false, out _)); // "fast": 20 corpses in 600 s
        load.End();
        load.Begin("new", clock: 2000, burden: 19_000, capacity: 20_000, new CycleLoadSettings(), topPercent: 150);

        Assert.Equal(10.0 / 600, load.CarriedRate("new", out var source)!.Value, 9);
        Assert.Contains("the lowest of her grounds (three)", source, StringComparison.Ordinal);
        Assert.Equal(20.0 / 600, load.CarriedRate("fast", out _)!.Value, 9);

        var fresh = CycleLoad.For(new GameState());
        fresh.Begin("three", clock: 0, burden: 19_000, capacity: 20_000, new CycleLoadSettings(), topPercent: 150);
        Assert.Null(fresh.TableFloor(table, 10, 19_000, 20_000, 40, 100, hasJumps: false, out var none));
        Assert.Contains("no table floor yet", none, StringComparison.Ordinal);
        Assert.Contains("no cycle has read one, in this session or an earlier one", none, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(10u, MageLootVerdict.Pyreals, MageLootVerdict.Pyreals)] // money is always taken
    [InlineData(11u, MageLootVerdict.TableFloor, MageLootVerdict.Keep)] // a heavy weapon: the swap's first drop once the room is short
    [InlineData(12u, MageLootVerdict.Keep, MageLootVerdict.Keep)] // a gem paying over its slot's price
    [InlineData(13u, MageLootVerdict.Keep, MageLootVerdict.Keep)] // a component takes no slot
    [InlineData(14u, MageLootVerdict.Keep, MageLootVerdict.Keep)] // light, dear clothing
    [InlineData(15u, MageLootVerdict.DefenceSkill, MageLootVerdict.DefenceSkill)] // the owner's ruling, unchanged
    [InlineData(16u, MageLootVerdict.KeepAside, MageLootVerdict.KeepAside)] // a quest's want, whatever its value
    [InlineData(17u, MageLootVerdict.KeepAside, MageLootVerdict.KeepAside)] // a scroll she reads
    [InlineData(18u, MageLootVerdict.KeepAside, MageLootVerdict.KeepAside)] // a great cantrip outranks every floor
    [InlineData(19u, MageLootVerdict.TableFloor, MageLootVerdict.Keep)] // a scroll to sell, under its slot's price
    [InlineData(20u, MageLootVerdict.ValueUnknown, MageLootVerdict.ValueUnknown)] // no Value shown: left as before
    public void The_opening_leaves_what_the_swap_would_drop_and_no_standing_rule_changes(uint guid, MageLootVerdict carried, MageLootVerdict none)
    {
        var rules = new MageLootRules();
        var opening = Opening("three", "three").TableFloor(ThreeKinds(), 1010, 19_000, 20_000, 40, 100, hasJumps: false, out _);
        var fresh = CycleLoad.For(new GameState());
        fresh.Begin("three", clock: 1000, burden: 19_000, capacity: 20_000, new CycleLoadSettings(), topPercent: 150);
        var unread = fresh.TableFloor(ThreeKinds(), 1010, 19_000, 20_000, 40, 100, hasJumps: false, out _);

        var plan = rules.WithTableFloor(opening).Plan("Corpse of Tusker Guard", "Amy", Corpse, burden: 5000, capacity: 30_000, freeSlots: 50);
        var before = rules.WithTableFloor(unread).Plan("Corpse of Tusker Guard", "Amy", Corpse, burden: 5000, capacity: 30_000, freeSlots: 50);

        Assert.Equal(carried, plan.VerdictOf(guid));
        Assert.Equal(none, before.VerdictOf(guid));
        if (carried == MageLootVerdict.TableFloor)
        {
            Assert.Contains(plan.DecisionLines(), l => l.StartsWith("loot: left ", StringComparison.Ordinal) && l.Contains("under the loot table's floor", StringComparison.Ordinal) && l.Contains("her last cycle's on this ground", StringComparison.Ordinal));
        }
    }

    private static MageLootItem Item(uint guid, string name, uint type, long? value, long burden, string? keepAside = null, bool great = false, string? defence = null) =>
        new(guid, name, type, value, burden, KeepAside: keepAside, Look: keepAside is not null && !keepAside.StartsWith(MageLootRules.QuestWantPrefix, StringComparison.Ordinal), GreatCantrip: great, DefenceSkill: defence);

    /// <summary>One corpse of the rule's table: what the floor leaves, and what it never touches.</summary>
    private static readonly MageLootItem[] Corpse =
    [
        Item(10, "Pyreal", Money, 400, 0),
        Item(11, "Flaming Schlager", Melee, 3163, 416),
        Item(12, "Amber", Gem, 1157, 5),
        Item(13, "Copper Pea", Component, 5000, 10),
        Item(14, "Gloves", Clothing, 12231, 38),
        Item(15, "Leather Boots", Armour, 12896, 378, defence: "Missile Defense 204"),
        Item(16, "Pyreal Mote", 0x80, 0, 1, keepAside: MageLootRules.QuestWantPrefix + "6353"),
        Item(17, "Scroll of Flame Bolt VI", Writable, 100, 30, keepAside: "scroll: she learns it"),
        Item(18, "Tenassa Leggings", Armour, 2000, 800, keepAside: "Major Life Magic Aptitude", great: true),
        Item(19, "Scroll of Blade Arc VI", Writable, 1000, 30),
        Item(20, "Cloak", Clothing, null, 50),
    ];

    [Theory]
    [InlineData(10u, MageLootVerdict.Pyreals, MageLootVerdict.Pyreals)] // money is always taken
    [InlineData(11u, MageLootVerdict.TableFloor, MageLootVerdict.Keep)] // 3163 under 416 x 10 + 3000: left; the floor of 1 alone keeps it
    [InlineData(12u, MageLootVerdict.TableFloor, MageLootVerdict.Keep)] // 1157 under 5 x 10 + 3000: a slot is worth more than this gem
    [InlineData(13u, MageLootVerdict.Keep, MageLootVerdict.Keep)] // a component takes no slot: 5000 over 10 x 10
    [InlineData(14u, MageLootVerdict.Keep, MageLootVerdict.Keep)] // 12231 over 38 x 10 + 3000
    [InlineData(15u, MageLootVerdict.DefenceSkill, MageLootVerdict.DefenceSkill)] // the owner's ruling, unchanged
    [InlineData(16u, MageLootVerdict.KeepAside, MageLootVerdict.KeepAside)] // a quest's want, whatever its value
    [InlineData(17u, MageLootVerdict.KeepAside, MageLootVerdict.KeepAside)] // a scroll she reads
    [InlineData(18u, MageLootVerdict.KeepAside, MageLootVerdict.KeepAside)] // a great cantrip outranks every floor
    [InlineData(19u, MageLootVerdict.TableFloor, MageLootVerdict.Keep)] // a scroll to sell: by its price like any loot
    [InlineData(20u, MageLootVerdict.ValueUnknown, MageLootVerdict.ValueUnknown)] // no Value shown: left as before
    public void The_floor_leaves_sell_loot_under_its_price_and_no_standing_rule_changes(uint guid, MageLootVerdict withFloor, MageLootVerdict without)
    {
        var floor = new LootTableFloor(PerBurden: 10, PerSlot: 3000, "a fixed floor");
        var rules = new MageLootRules();

        var plan = rules.WithTableFloor(floor).Plan("Corpse of Tusker Guard", "Amy", Corpse, burden: 5000, capacity: 30_000, freeSlots: 50);
        var before = rules.Plan("Corpse of Tusker Guard", "Amy", Corpse, burden: 5000, capacity: 30_000, freeSlots: 50);

        Assert.Equal(withFloor, plan.VerdictOf(guid));
        Assert.Equal(without, before.VerdictOf(guid));
    }

    [Fact]
    public void A_left_item_names_the_floor_and_its_numbers_and_the_summary_counts_them()
    {
        var floor = new LootTableFloor(PerBurden: 10, PerSlot: 3000, "the numbers");

        var plan = new MageLootRules().WithTableFloor(floor).Plan("Corpse of Tusker Guard", "Amy", Corpse, burden: 5000, capacity: 30_000, freeSlots: 50);

        Assert.Contains(plan.DecisionLines(), l => l.StartsWith("loot: left Flaming Schlager", StringComparison.Ordinal) && l.Contains("under the loot table's floor (payout 10 a burden unit plus 3000 a slot): the numbers", StringComparison.Ordinal));
        Assert.Contains("table_floor=3", plan.Summary(), StringComparison.Ordinal);
    }
}

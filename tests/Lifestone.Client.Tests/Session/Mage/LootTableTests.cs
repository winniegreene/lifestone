using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The loot table (<see cref="LootTable"/>, docs/loot-table.md), which only the offline tool reads: the writer's shape over a fixed draw, its file read back, and the floor it sets for a load cycle from fixed samples (the tool's
/// reference cycle). Nothing here draws from luck: the draw is seeded and every assert reads fixed inputs.
/// </summary>
public sealed class LootTableTests
{
    private const uint Melee = 0x1;
    private const uint Armour = 0x2;
    private const uint Clothing = 0x4;
    private const uint Money = 0x40;
    private const uint Gem = 0x800;
    private const uint Component = 0x1000;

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
}

using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// A piece kept for its cantrips in the field's loot rule (<see cref="MageLootRules.Plan"/>, <see cref="CantripGrade.KeptOf"/>: a useful Major or better): no floor leaves it, no swap for plain loot drops it, and when room runs out the
/// plain loot goes first and then the lowest grade. A Minor, or a great cantrip she has no use for, keeps nothing: that piece is plain loot. The spell ids are ACE's; the judge is Qwinnie's saved skills (<see cref="UsefulCantripTests.Qwinnie"/>).
/// </summary>
public sealed class CantripLootTests
{
    private const uint Armor = 0x2, Jewelry = 0x8, Melee = 0x1, Gem = 0x800;
    private const uint MajorFocus = 2574, MinorFocus = 2581, MajorHeavy = 2531, EpicWar = 4715;
    private const int Capacity = 20_000;

    private static readonly Dictionary<uint, SpellInfo> Spells = new()
    {
        [MajorFocus] = Named(MajorFocus, "Major Focus"),
        [MinorFocus] = Named(MinorFocus, "Minor Focus"),
        [MajorHeavy] = Named(MajorHeavy, "Major Heavy Weapon Aptitude"),
        [EpicWar] = Named(EpicWar, "Epic War Magic Aptitude"),
    };

    private static SpellInfo Named(uint id, string name) => WorldActionRig.Spell(id, SpellType.Enchantment) with { Name = name };

    /// <summary>The climber's rule with a value-per-burden floor of 10 and the loot table's floor given (payout 20 a burden unit plus 5000 a slot), the load line at 100%.</summary>
    private static MageLootRules Floored() =>
        new(new MageLootThresholds { MinValuePerBurden = 10, LoadLinePercent = 100, KeepAside = new KeepAsideRule(KeepAsideRule.ClimberDefault), TableFloor = new LootTableFloor(20, 5000, "a fixed floor") }, Spells);

    private static MageLootItem Piece(MageLootRules rules, uint guid, string name, uint type, uint value, ushort burden, params uint[] spells) =>
        rules.ItemFor(LootRulesTests.Item(type, value, burden, guid, name), KeepAsideRuleTests.Appraised(guid, null, spells), held: false, null, UsefulCantripTests.Qwinnie);

    /// <summary>One corpse: every kind of item the rule meets, each under every floor unless it says otherwise.</summary>
    private static MageLootItem[] Corpse(MageLootRules rules) =>
    [
        Piece(rules, 1, "Chainmail Tassets", Armor, 900, 400), // plain gear, v/b 2.25: under every floor
        Piece(rules, 2, "Ring", Jewelry, 120, 15, MinorFocus), // a useful Minor cantrip, v/b 8: plain loot under the value floor
        Piece(rules, 3, "Heavy Girth", Armor, 600, 450, MajorHeavy), // a Major cantrip she has no use for, v/b 1.3
        Piece(rules, 4, "Necklace", Jewelry, 300, 90, MajorFocus), // a useful great cantrip: the keep-aside rule's
        Piece(rules, 5, "Covenant Bracers", Armor, 9000, 600, MinorFocus) with { DefenceSkill = "Missile Defense 245" }, // needs a defence skill: never picked up
        new MageLootItem(6, "Sunstone", Gem, 9000, 5), // plain loot over every floor
        Piece(rules, 7, "Shirt", 0x4, 2000, 100), // plain clothing, v/b 20: over the value floor, under the table's (20 x 100 + 5000)
    ];

    [Theory]
    [InlineData(1u, MageLootVerdict.ValuePerBurden, false)]
    [InlineData(2u, MageLootVerdict.ValuePerBurden, false)]
    [InlineData(3u, MageLootVerdict.ValuePerBurden, false)]
    [InlineData(4u, MageLootVerdict.KeepAside, true)]
    [InlineData(5u, MageLootVerdict.DefenceSkill, false)]
    [InlineData(6u, MageLootVerdict.Keep, false)]
    [InlineData(7u, MageLootVerdict.TableFloor, false)]
    public void No_floor_leaves_a_kept_cantrip_piece_a_Minor_or_an_unused_one_is_plain_loot_and_the_standing_rules_stand(uint guid, MageLootVerdict verdict, bool cantripLine)
    {
        var rules = Floored();
        var plan = rules.Plan("Corpse of Tusker Guard", "Qwinnie", Corpse(rules), burden: 5_000, Capacity, freeSlots: 50);

        Assert.Equal(verdict, plan.VerdictOf(guid));
        var line = plan.DecisionLines().Single(l => l.Contains(" " + Corpse(rules).Single(i => i.Guid == guid).Name + " value", StringComparison.Ordinal));
        Assert.Equal(cantripLine, line.Contains("cantrip", StringComparison.Ordinal));
    }

    [Fact]
    public void The_grade_reads_the_useful_tier_first_then_any_tier_and_only_a_useful_great_one_keeps()
    {
        var judge = UsefulCantripTests.Qwinnie;
        var minor = CantripGrade.Of([judge.Judge(MinorFocus, "Minor Focus")]);
        var unused = CantripGrade.Of([judge.Judge(MajorHeavy, "Major Heavy Weapon Aptitude")]);
        var great = CantripGrade.Of([judge.Judge(MajorFocus, "Major Focus")]);

        Assert.True(great > minor && minor > unused && unused > default(CantripGrade));
        Assert.Equal("Minor Focus (useful)", minor.ToString());
        Assert.Equal("Major Heavy Weapon Aptitude (not useful)", unused.ToString());

        var corpse = Corpse(Floored());
        Assert.Equal((false, false, true), (corpse[1].Cantrips.Any, corpse[2].Cantrips.Any, corpse[3].Cantrips.Any)); // KeptOf: the Minor and the unused Major keep nothing
    }

    /// <summary>What she carries at the line: two pieces of plain loot and two kept cantrip pieces, the Epic one the higher grade.</summary>
    private static readonly List<CarriedLoot> Carried =
    [
        new(21, "Platemail Gauntlets", 900, 300),
        new(22, "Gold Platter", 3000, 300, "trade-goods"),
        new(23, "Old Girth", 4000, 400, "gear-loot", new CantripGrade(2, 1, 2, 1, "Major Focus (useful)")),
        new(24, "Old Ring", 5000, 15, "gear-loot", new CantripGrade(3, 1, 3, 1, "Epic War Magic Aptitude (useful)")),
    ];

    [Theory]
    [InlineData(600, new uint[] { 21, 22 })] // 500 over the line: the plain loot first, the lowest value per burden first
    [InlineData(1000, new uint[] { 21, 22, 23 })] // 900 over: then the cantrip piece of a lower grade
    [InlineData(1200, new uint[] { })] // 1100 over, and 1000 is all under its grade: nothing is dropped and the piece is left, loudly
    public void Room_for_a_cantrip_piece_drops_the_plain_loot_first_then_the_lowest_grade_never_a_higher_one(int burden, uint[] dropped)
    {
        var rules = new MageLootRules(new MageLootThresholds { MinValuePerBurden = 10, LoadLinePercent = 100, TableFloor = new LootTableFloor(20, 5000, "a fixed floor") }, Spells); // no keep-aside rule: the grade's own room
        var ring = Piece(rules, 31, "Bracelet", Jewelry, 500, (ushort)burden, EpicWar); // one useful Epic: over the old girth's grade, level with the old ring's
        var plan = rules.Plan("Corpse of Tusker Guard", "Qwinnie", [ring], burden: Capacity - 100, Capacity, freeSlots: 50, sellLoot: Carried);

        Assert.Equal(dropped, plan.Drops.Select(d => d.Loot.Guid));
        Assert.DoesNotContain(plan.Drops, d => d.Loot.Guid == 24); // the same grade is never dropped for it
        if (dropped.Length > 0)
        {
            Assert.Equal(MageLootVerdict.Keep, plan.VerdictOf(31));
            Assert.Contains(plan.RoomLines(), l => l.StartsWith("loot: make room for the cantrip piece 'Bracelet'", StringComparison.Ordinal));
        }
        else
        {
            Assert.Equal(MageLootVerdict.Load, plan.VerdictOf(31));
            Assert.Contains(plan.RoomLines(), l => l.StartsWith("loot: NO ROOM for the cantrip piece 'Bracelet'", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_plain_find_never_drops_a_cantrip_piece_and_never_ranks_against_one()
    {
        var rules = new MageLootRules(new MageLootThresholds { LoadLinePercent = 100 }, Spells);
        var sword = new MageLootItem(41, "Fine Sword", Melee, 90_000, 1000); // v/b 90: over every piece she carries
        var plan = rules.Plan("Corpse of Tusker Guard", "Qwinnie", [sword], burden: Capacity - 100, Capacity, freeSlots: 50, sellLoot: Carried);

        // the swap may drop only the plain loot (600 burden): not enough for its 1000, so nothing is dropped and the sword is left
        Assert.Empty(plan.Drops);
        Assert.Equal(MageLootVerdict.Load, plan.VerdictOf(41));
        Assert.Contains(plan.RoomLines(), l => l.StartsWith("loot: no swap for 'Fine Sword'", StringComparison.Ordinal) && l.Contains("dropping all 2 sell loot item(s)", StringComparison.Ordinal));
    }
}

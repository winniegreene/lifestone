using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Net.Messages;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The whole-set search (<see cref="ArmourSetRule"/>, <see cref="WearScore.JudgeSet"/>) and the robe's guard on the single-piece judge. A robe or a coat over many parts is beaten piece by piece only by one piece, so a suit of separate
/// pieces never wins that way; the search takes every legal cover of the parts asked for (no two pieces on one ClothingPriority bit) and scores each whole set by the wear pick's own terms against what she wears. The cantrip
/// ids and names are the world database's (the rows <see cref="CantripRows"/> cites); the coverage bits are ACE's <c>CoverageMask</c>.
/// </summary>
public sealed class ArmourSetRuleTests(ITestOutputHelper output)
{
    private const uint MajorCoordination = 2572, MajorQuickness = 2575, MajorEndurance = 2573, MajorFocus = 2574, MinorFocus = 2581, MinorWillpower = 2584, MinorEndurance = 2580, MinorStrength = 2583, MajorStrength = 2576, MajorWillpower = 2577;
    private const uint ArmourType = 0x2;
    private const uint Legs = 0x300, Chest = 0x400, Abdomen = 0x800, Arms = 0x3000, Head = 0x4000, Hands = 0x8000, Feet = 0x10000;
    private const uint RobeMask = 0x17F00; // the Pathwarden Robe's ClothingPriority (the sprint's log: "ClothingPriority 0x17F00")

    private static readonly Dictionary<uint, string> Names = new()
    {
        [MajorCoordination] = "Major Coordination",
        [MajorQuickness] = "Major Quickness",
        [MajorEndurance] = "Major Endurance",
        [MajorFocus] = "Major Focus",
        [MajorStrength] = "Major Strength",
        [MajorWillpower] = "Major Willpower",
        [MinorFocus] = "Minor Focus",
        [MinorWillpower] = "Minor Willpower",
        [MinorEndurance] = "Minor Endurance",
        [MinorStrength] = "Minor Strength",
    };

    /// <summary>Her numbers at level 53 (the wear pick's tests): Arcane Lore 209.</summary>
    private sealed class Qwinnie : IGearSkills
    {
        public int Level => 53;

        public int AdvancementClass(uint skill) => skill is MageTemplate.WarMagic or MageTemplate.LifeMagic ? 3 : 2;

        public int? Current(uint skill) => skill switch
        {
            MageTemplate.WarMagic => 351,
            MageTemplate.LifeMagic => 335,
            MageTemplate.CreatureEnchantment => 299,
            MageTemplate.ItemEnchantment => 294,
            MageTemplate.ManaConversion => 245,
            MageTemplate.ArcaneLore => 209,
            _ => null,
        };

        public int? Base(uint skill) => null;

        public int? VitalMax(uint vital) => vital == 5 ? 365 : vital == 1 ? 227 : null;
    }

    private static Appraisal Appraised(uint guid, int armour, int difficulty, params uint[] spells) => new(
        new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.FloatStatsTable | IdentifyResponseFlags.SpellBook,
            true,
            new Dictionary<uint, int> { [28] = armour, [5] = 40, [107] = 1_000, [108] = 1_000, [109] = difficulty }.ToImmutableDictionary(),
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty,
            new Dictionary<uint, double> { [13] = 1.0, [14] = 1.0, [15] = 1.0 }.ToImmutableDictionary(),
            ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty,
            [.. spells],
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null),
        1,
        0);

    private static WearTerms Terms()
    {
        var ladder = LadderLoader.WarMage;
        return new WearTerms(ladder.WearScore, new CasterTerms(ladder.CasterScore, new CasterBolt("Flame Bolt VI", 30, 250), CasterAuras.None), 171, ladder.RungFor(53).Health!.Hitter, ArmourLines.None) { Capacity = 17_250 };
    }

    private static GearContext Context() => new SelfEquipJudge([], 0x10, id => Names.GetValueOrDefault(id), [0x4]).WithWear(Terms()).Context(new Qwinnie());

    private static uint _next = 0x80007000;

    private static OwnedArmour Owned(string name, uint coverage, int armour, ArmourPlace place = ArmourPlace.Pack, int difficulty = 150, params uint[] spells)
    {
        var guid = ++_next;
        return new OwnedArmour(new GearCandidate(guid, name, ArmourType, coverage, coverage, 40, Appraised(guid, armour, difficulty, spells)), place, place == ArmourPlace.Koji ? (int)(guid & 0xFF) : 0, place == ArmourPlace.Villa ? 0x70389000u : 0);
    }

    private static WornPiece Worn(string name, uint coverage, int armour, params uint[] spells)
    {
        var guid = ++_next;
        return new WornPiece(guid, name, ArmourType, coverage, coverage, Appraised(guid, armour, 0, spells));
    }

    /// <summary>One shape of the table: what she wears, what she owns, the answer, the names the chosen set must hold, the worn names it takes off, and the names it must not choose.</summary>
    public sealed record Shape(string Name, WornPiece[] Worn, OwnedArmour[] Owned, ArmourSetKind Kind, string[] Chosen, string[] Off, string[]? NotChosen = null)
    {
        public override string ToString() => Name;
    }

    public static TheoryData<Shape> Shapes()
    {
        WornPiece Robe() => Worn("Pathwarden Robe", RobeMask, 50);
        return
        [
            // a robe against a five-piece suit: the cantrip gloves she wears stay, four pieces join them, the robe comes off
            new Shape(
                "robe against a five-piece suit",
                [Robe(), Worn("Cantrip Gloves", Hands, 60, MajorFocus)],
                [Owned("Coat", Chest | Abdomen | Arms, 120, spells: MajorCoordination), Owned("Leggings", Legs, 120, spells: MajorQuickness), Owned("Helm", Head, 120, spells: MajorEndurance), Owned("Boots", Feet, 120, spells: MajorWillpower)],
                ArmourSetKind.Wear,
                ["Coat", "Leggings", "Helm", "Boots", "Cantrip Gloves"],
                ["Pathwarden Robe"]),

            // the same suit missing its boots: the robe stays, the feet named
            new Shape(
                "a suit missing one part",
                [Robe(), Worn("Cantrip Gloves", Hands, 60, MajorFocus)],
                [Owned("Coat", Chest | Abdomen | Arms, 120, spells: MajorCoordination), Owned("Leggings", Legs, 120, spells: MajorQuickness), Owned("Helm", Head, 120, spells: MajorEndurance)],
                ArmourSetKind.Incomplete,
                [],
                []),

            // no robe: a coat and greaves against a breastplate and sleeves; the greaves stay, the coat comes off
            new Shape(
                "coat and greaves against breastplate and sleeves",
                [Worn("Coat", Chest | Abdomen | Arms, 100), Worn("Greaves", Legs, 100)],
                [Owned("Breastplate", Chest | Abdomen, 100, spells: MajorCoordination), Owned("Sleeves", Arms, 100, spells: MajorQuickness)],
                ArmourSetKind.Wear,
                ["Breastplate", "Sleeves", "Greaves"],
                ["Coat"]),

            // overlapping multi-slot pieces: a hauberk over chest, abdomen and arms, or a breastplate and sleeves; the hauberk's Major Coordination decides, and no two chosen pieces share a part
            new Shape(
                "overlapping multi-slot pieces",
                [Robe()],
                [
                    Owned("Hauberk", Chest | Abdomen | Arms, 120, spells: MajorCoordination), Owned("Breastplate", Chest | Abdomen, 150, spells: MajorQuickness), Owned("Sleeves", Arms, 150, spells: MajorStrength),
                    Owned("Leggings", Legs, 120, spells: MajorQuickness), Owned("Helm", Head, 120, spells: MajorEndurance), Owned("Gloves", Hands, 120, spells: MajorEndurance), Owned("Boots", Feet, 120, spells: MajorStrength),
                ],
                ArmourSetKind.Wear,
                ["Hauberk", "Leggings", "Helm", "Gloves", "Boots"],
                ["Pathwarden Robe"],
                ["Breastplate", "Sleeves"]),

            // a set whose helm is with the bot and boots in the villa: fetched first
            new Shape(
                "a set partly stored",
                [Robe(), Worn("Cantrip Gloves", Hands, 60, MajorFocus)],
                [Owned("Coat", Chest | Abdomen | Arms, 120, spells: MajorCoordination), Owned("Leggings", Legs, 120, spells: MajorQuickness), Owned("Helm", Head, 120, ArmourPlace.Koji, spells: MajorEndurance), Owned("Boots", Feet, 120, ArmourPlace.Villa, spells: MajorWillpower)],
                ArmourSetKind.Fetch,
                ["Coat", "Leggings", "Helm", "Boots"],
                ["Pathwarden Robe"]),

            // a full set only with boots her Arcane Lore 209 cannot light (ItemDifficulty 300): the robe stays, the boots named
            new Shape(
                "a set with a dark piece",
                [Robe(), Worn("Cantrip Gloves", Hands, 60, MajorFocus)],
                [Owned("Coat", Chest | Abdomen | Arms, 120, spells: MajorCoordination), Owned("Leggings", Legs, 120, spells: MajorQuickness), Owned("Helm", Head, 120, spells: MajorEndurance), Owned("Boots", Feet, 120, difficulty: 300, spells: MajorWillpower)],
                ArmourSetKind.Dark,
                [],
                []),
        ];
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void The_search_picks_the_best_legal_set_for_each_shape(Shape shape)
    {
        var plan = ArmourSetRule.Plan(shape.Owned, shape.Worn, Context(), Terms());
        output.WriteLine(plan.ToString());
        Assert.True(plan.Kind == shape.Kind, plan.ToString());
        var names = plan.Pieces.Select(p => p.Piece.Name).ToList();
        Assert.True(shape.Chosen.All(names.Contains), plan.ToString());
        Assert.True(shape.Off.Concat(shape.NotChosen ?? []).All(n => !names.Contains(n)), plan.ToString());
        if (!plan.Wanted)
        {
            return;
        }

        Assert.Equal(shape.Off.Order(), plan.TakeOff.Select(w => w.Name).Order());
        var masks = plan.Pieces.Select(p => p.Piece.Coverage).ToList();
        Assert.Equal(masks.Aggregate(0u, (m, x) => m | x), masks.Aggregate(0u, (m, x) => m + x)); // no two pieces share a ClothingPriority bit
        Assert.Contains("chosen [", plan.Why, StringComparison.Ordinal);
        Assert.Contains("runner-up", plan.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_suit_missing_a_part_names_it_and_a_dark_piece_names_its_lore()
    {
        var shapes = Shapes().Cast<object[]>().Select(s => (Shape)s[0]).ToDictionary(s => s.Name);
        var missing = ArmourSetRule.Plan(shapes["a suit missing one part"].Owned, shapes["a suit missing one part"].Worn, Context(), Terms());
        Assert.Contains("uncovered", missing.Why, StringComparison.Ordinal);
        Assert.Contains(GearFloor.PartNames(Feet), missing.Why, StringComparison.Ordinal);
        var dark = ArmourSetRule.Plan(shapes["a set with a dark piece"].Owned, shapes["a set with a dark piece"].Worn, Context(), Terms());
        Assert.Contains("'Boots'", dark.Why, StringComparison.Ordinal);
        Assert.Contains("Arcane Lore", dark.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_great_cantrip_piece_is_never_pruned_from_the_search_and_wins_its_part()
    {
        var robe = Worn("Pathwarden Robe", RobeMask, 50);
        var gloves = Worn("Cantrip Gloves", Hands, 60, MajorStrength); // not Focus: the great coat's Major Focus is what decides
        var rest = new[] { Owned("Leggings", Legs, 120, spells: MajorQuickness), Owned("Helm", Head, 120, spells: MajorEndurance), Owned("Boots", Feet, 120, spells: MajorWillpower) };

        // five coats of one shape: four with two minor cantrips and more armour rank above the one with Major Focus by every term but the great cantrip
        var coats = Enumerable.Range(1, 4).Select(i => Owned("Plain Coat " + i, Chest | Abdomen | Arms, 300, spells: [MinorStrength, MinorEndurance])).ToList();
        var great = Owned("Great Coat", Chest | Abdomen | Arms, 60, spells: MajorFocus);
        var plan = ArmourSetRule.Plan([.. coats, great, .. rest], [robe, gloves], Context(), Terms());
        output.WriteLine(plan.ToString());
        Assert.Equal(ArmourSetKind.Wear, plan.Kind);
        Assert.Contains(plan.Pieces, p => p.Guid == great.Guid);
        Assert.Contains($"pruned at {ArmourSetRule.PerMask} a ClothingPriority", plan.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void What_she_wears_stays_when_no_set_beats_it()
    {
        // no robe: a coat and greaves with Major cantrips against a plain breastplate and sleeves
        var coat = Worn("Coat", Chest | Abdomen | Arms, 100, MajorCoordination);
        var greaves = Worn("Greaves", Legs, 100, MajorQuickness);
        var plan = ArmourSetRule.Plan([Owned("Breastplate", Chest | Abdomen, 100, spells: MinorFocus), Owned("Sleeves", Arms, 100, spells: MinorWillpower)], [coat, greaves], Context(), Terms());
        Assert.True(plan.Kind == ArmourSetKind.Keep, plan.ToString());
        Assert.False(plan.Wanted);
        Assert.Empty(plan.TakeOff);
    }

    [Fact]
    public void One_piece_never_takes_the_robe_off_alone_it_is_kept_for_a_set()
    {
        var robe = Worn("Pathwarden Robe", RobeMask, 50);
        var coat = Owned("Coat", Chest | Abdomen | Arms, 120, spells: MinorFocus).Piece; // a Minor cantrip: the cantrips-first branch, which alone would take the robe off
        var pick = WearScore.Judge(coat, [robe], Context(), Terms());
        output.WriteLine(pick.Why);
        Assert.Equal(SelfEquipKind.Review, pick.Kind);
        Assert.Contains("kept for a whole set: 'Pathwarden Robe' comes off only for a full set of cantrip armour", pick.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_set_judge_refuses_a_pinned_robe_and_leaves_no_part_bare()
    {
        var robe = Worn("Pathwarden Robe", RobeMask, 50);
        var set = new[] { Owned("Coat", Chest | Abdomen | Arms, 120, spells: MajorCoordination).Piece, Owned("Leggings", Legs, 120, spells: MajorQuickness).Piece };
        var bare = WearScore.JudgeSet(set, [robe], Context(), Terms());
        Assert.False(bare.Better, bare.Why);
        Assert.Contains("unarmoured", bare.Why, StringComparison.Ordinal);

        var pinned = WearScore.JudgeSet(set, [robe], Context() with { Pinned = g => g == robe.Guid }, Terms());
        Assert.False(pinned.Better);
        Assert.Contains("never taken off", pinned.Why, StringComparison.Ordinal);
    }
    /// <summary>The suit of the robe shapes with its boots dark at <paramref name="difficulty"/> (her Arcane Lore reads 209).</summary>
    private static (WornPiece[] Worn, OwnedArmour[] Owned) DarkBootsSuit(int difficulty) =>
        ([Worn("Pathwarden Robe", RobeMask, 50), Worn("Cantrip Gloves", Hands, 60, MajorFocus)],
         [Owned("Coat", Chest | Abdomen | Arms, 120, spells: MajorCoordination), Owned("Leggings", Legs, 120, spells: MajorQuickness), Owned("Helm", Head, 120, spells: MajorEndurance), Owned("Boots", Feet, 120, difficulty: difficulty, spells: MajorWillpower)]);

    [Theory]
    [InlineData(400, ArmourSetKind.Wear, "wear (1 dark, lore wanted 300)")] // in reach: worn dark, judged as if lit
    [InlineData(300, ArmourSetKind.Wear, "wear (1 dark, lore wanted 300)")] // the ceiling itself is in reach
    [InlineData(299, ArmourSetKind.Dark, "dark")] // one point past what she can reach: never possible
    public void A_set_with_a_dark_piece_is_worn_when_her_reachable_lore_lights_it_and_held_when_it_cannot(int ceiling, ArmourSetKind kind, string token)
    {
        var (worn, owned) = DarkBootsSuit(300);
        var plan = ArmourSetRule.Plan(owned, worn, Context(), Terms(), ceiling);
        output.WriteLine(plan.ToString());
        Assert.True(plan.Kind == kind, plan.ToString());
        Assert.Equal(token, plan.Token);
        if (plan.Wanted)
        {
            Assert.Equal(["Boots"], plan.Dark.Select(p => p.Piece.Name));
            Assert.Equal(300, plan.LoreWanted);
            Assert.Contains("judged as if lit", plan.Why, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("the most Arcane Lore she can reach is 299", plan.Why, StringComparison.Ordinal);
        }

        // her reachable lore not read: no dark piece counts as possible
        Assert.Equal(ArmourSetKind.Dark, ArmourSetRule.Plan(owned, worn, Context(), Terms(), loreCeiling: null).Kind);
    }

    [Fact]
    public void The_planned_set_is_a_lore_want_of_its_highest_ItemDifficulty_with_the_sets_gain()
    {
        var (worn, owned) = DarkBootsSuit(300);
        var plan = ArmourSetRule.Plan(owned, worn, Context(), Terms(), 400);
        var want = LoreSpend.SetWant(plan);
        Assert.NotNull(want);
        Assert.Equal(300, want!.Difficulty);
        Assert.Equal(plan.Gain, want.Gain);
        Assert.Contains("the armour set's Boots (5 pieces, 1 dark)", want.Name, StringComparison.Ordinal);
        Assert.Null(LoreSpend.SetWant(ArmourSetRule.Plan(DarkBootsSuit(150).Owned, worn, Context(), Terms(), 400))); // every piece lit: no want
        Assert.Null(LoreSpend.SetWant(ArmourSetRule.Plan(owned, worn, Context(), Terms(), 299))); // never possible: no want

        // the spend weighs it by its own rules beside the single pieces
        var (h, _) = LoreSpendTests.Qwinnie62();
        var q = h.State.Self.Qualities;
        var skills = new QualitiesSkills(q);
        var judge = new SelfEquipJudge([], 0x10, id => Names.GetValueOrDefault(id), [0x4]).WithWear(Terms());
        var facts = LoreSpend.Facts(q, _ => false, judge, () => judge, [], [], 9_000, "the test's rate", plan);
        Assert.Contains(facts.Wants, w => w.Name.StartsWith("the armour set's Boots", StringComparison.Ordinal));
        var decision = LoreSpend.Decide(LoreSpendTests.Table, q, facts, 50_000_000, 0);
        output.WriteLine(decision.Line);
        Assert.Contains("the armour set's Boots", decision.Line + string.Join("\n", decision.Others), StringComparison.Ordinal);
    }

    [Fact]
    public void A_dark_set_piece_she_wears_is_a_worn_lore_want_and_lights_by_the_re_wield_once_her_lore_meets_it()
    {
        var boots = new WornPiece(++_next, "Boots", ArmourType, Feet, Feet, Appraised(_next, 120, 300, MajorWillpower));
        var set = new[] { Worn("Coat", Chest | Abdomen | Arms, 120, MajorCoordination), Worn("Leggings", Legs, 120, MajorQuickness), Worn("Helm", Head, 120, MajorEndurance), Worn("Gloves", Hands, 60, MajorFocus), boots };
        var judge = new SelfEquipJudge([], 0x10, id => Names.GetValueOrDefault(id), [0x4]).WithWear(Terms());
        var want = Assert.Single(LoreSpend.WornWants(judge, set, new Qwinnie()));
        Assert.Equal((boots.Guid, 300, true), (want.Guid, want.Difficulty, want.Worn));

        // her lore at 300: the boots are not dark any more, nothing is wanted
        Assert.Empty(LoreSpend.WornWants(judge, set, SelfEquipJudge.WithLore(new Qwinnie(), 209, 300)));
    }

    [Fact]
    public void A_better_piece_in_storage_or_the_pack_replaces_one_of_the_set_she_wears()
    {
        var helm = Worn("Helm", Head, 120, MajorEndurance);
        var set = new[] { Worn("Coat", Chest | Abdomen | Arms, 120, MajorCoordination), Worn("Leggings", Legs, 120, MajorQuickness), helm, Worn("Gloves", Hands, 60, MajorStrength), Worn("Boots", Feet, 120, MajorWillpower) }; // not Focus: the great helm's Major Focus is what decides
        var better = Owned("Great Helm", Head, 120, ArmourPlace.Koji, spells: MajorFocus);
        var plan = ArmourSetRule.Plan([better], set, Context(), Terms(), 400);
        output.WriteLine(plan.ToString());
        Assert.True(plan.Kind == ArmourSetKind.Fetch, plan.ToString());
        Assert.Equal([better.Guid], plan.At(ArmourPlace.Koji).Select(p => p.Guid));
        Assert.Equal(["Helm"], plan.TakeOff.Select(w => w.Name));

        // the same helm found in the field: the single-piece judge replaces the worn one
        var pick = WearScore.Judge(better.Piece, set, Context(), Terms());
        Assert.True(pick.Kind == SelfEquipKind.Replace, pick.Why);
        Assert.Equal([helm.Guid], pick.Displaced.Select(d => d.Guid));
    }

    [Fact]
    public void Body_armour_is_cantrip_armour_only_for_a_kept_major_and_a_minor_alone_keeps_nothing()
    {
        string? Name(uint id) => Names.GetValueOrDefault(id);
        var minorOnly = new GearCandidate(++_next, "Minor Gloves", ArmourType, Hands, Hands, 60, Appraised(_next, 120, 150, MinorFocus, MinorEndurance));
        var major = new GearCandidate(++_next, "Major Gloves", ArmourType, Hands, Hands, 60, Appraised(_next, 120, 150, MinorFocus, MajorFocus));
        var plain = new GearCandidate(++_next, "Plain Gloves", ArmourType, Hands, Hands, 60, Appraised(_next, 120, 150));
        Assert.False(ArmourStore.IsCantripArmour(minorOnly, Name)); // the owner, 2026-11-28: no Minor cantrip is kept
        Assert.True(ArmourStore.IsCantripArmour(major, Name)); // Major Focus: an attribute, useful to every mage
        Assert.False(ArmourStore.IsCantripArmour(plain, Name));
    }

    [Fact]
    public void Jewellery_she_can_light_is_worn_at_once_over_a_robe_and_the_set_rule_never_holds_it()
    {
        var robe = Worn("Pathwarden Robe", RobeMask, 50);
        var ring = new GearCandidate(++_next, "Ring", 0x8, 0x40000 | 0x80000, 0, 15, Appraised(_next, 0, 150, MinorFocus));
        var pick = WearScore.Judge(ring, [robe], Context(), Terms());
        Assert.True(pick.Kind == SelfEquipKind.Wear, pick.Why); // never the robe guard's review: it takes nothing off
        Assert.DoesNotContain("whole set", pick.Why, StringComparison.Ordinal);
        Assert.False(ArmourStore.IsCantripArmour(ring, id => Names.GetValueOrDefault(id))); // no part of the merged view, the bank's armour kind or the sale's armour keep

        // a ring her lore cannot light yet is kept for the lore review, not for a set
        var dark = new GearCandidate(++_next, "Dark Ring", 0x8, 0x40000 | 0x80000, 0, 15, Appraised(_next, 0, 260, MajorFocus));
        var review = WearScore.Judge(dark, [robe], Context(), Terms());
        Assert.Equal(SelfEquipKind.Review, review.Kind);
        Assert.Equal(260, review.LoreNeed);
    }

    [Fact]
    public void The_lore_she_can_reach_is_her_own_lore_plus_the_ranks_left_to_the_top_of_her_class()
    {
        var (h, _) = LoreSpendTests.Qwinnie62();
        var q = h.State.Self.Qualities;
        Assert.True(q.TryGetSkill(MageTemplate.ArcaneLore, out var lore));
        var list = lore.AdvancementClass >= SkillRules.SpecializedClass ? LoreSpendTests.Table.SpecializedSkillXpList : LoreSpendTests.Table.TrainedSkillXpList;
        var ceiling = ArmourSetRule.LoreCeiling(q, LoreSpendTests.Table, 222, out var why);
        Assert.Equal(222 + (list.Count - 1 - (int)lore.Ranks), ceiling);
        Assert.Contains("rank(s) left to its cap", why, StringComparison.Ordinal);
        Assert.Null(ArmourSetRule.LoreCeiling(q, null, 222, out _)); // the table not read: not guessed
        Assert.Null(ArmourSetRule.LoreCeiling(q, LoreSpendTests.Table, null, out _)); // her lore not read
    }
}

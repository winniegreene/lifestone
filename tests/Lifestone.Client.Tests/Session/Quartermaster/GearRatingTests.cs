using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;
using Xunit.Abstractions;
using S = Lifestone.Client.Tests.Session.Quartermaster.OutfitSearchTests;

namespace Lifestone.Client.Tests.Session.Quartermaster;

public sealed class GearRatingTests(ITestOutputHelper output)
{
    private static readonly OutfitVerdict Safe = new(1000, true, 0, "same fight");

    private static OutfitTerms Terms() => new(GearJudgeMode.On, "test", S.SheetOf, _ => Safe)
    {
        Exact = _ => Safe,
        Gear = new GearRating(new S.Skills(), null, [4], id => id switch
        {
            11 or 12 => WorldActionRig.Spell(id, SpellType.Enchantment, SpellFlags.Beneficial),
            13 => WorldActionRig.Spell(id, SpellType.Enchantment),
            _ => null,
        }),
    };

    private static OwnedArmour Helm(int level = 100, int work = 8, double resistance = 1, int mana = 1000, params uint[] spells)
    {
        var item = S.Armour("helm", S.Head, level);
        var a = SelfEquipTests.Appraised(item.Guid, new() { [28] = level, [AppraisalIds.Workmanship] = work, [AppraisalIds.ManaCurrent] = mana, [AppraisalIds.ManaMax] = 1000 }, new() { [15] = resistance }, spells);
        return item with { Piece = item.Piece with { Appraisal = a } };
    }

    private static WornPiece Worn(OwnedArmour item) => S.AsWorn(item, item.Piece.ValidLocations);

    [Fact]
    public void Peridot_preview_matches_the_real_imbue_without_changing_the_cached_item()
    {
        var rating = Terms().Gear!.Over(null);
        var helm = Worn(Helm());
        var actual = helm with { Appraisal = SelfEquipTests.Appraised(helm.Guid,
            new() { [28] = 100, [AppraisalIds.Workmanship] = 8, [179] = 0x400 }, new() { [15] = 1 }) };
        var before = rating.Of([helm], null);
        var preview = rating.Of([helm with { PreviewPeridot = true }], null);
        Assert.Equal(20, preview.Total - before.Total, 6);
        Assert.Equal(preview, Terms().Gear!.Of([actual], null));
        Assert.Equal(before, rating.Of([helm], null));
        Assert.False(OutfitVector.Of(Helm(level: 300).Piece, new S.Skills()).Dominates(
            OutfitVector.Of(Helm().Piece with { Appraisal = actual.Appraisal }, new S.Skills())));
        var sheet = S.SheetOf([helm], null) with { Defence = new(100, null, null), MeleeDefenceMod = 1.5, MeleeDefenceImbues = 2 };
        Assert.Equal(152, sheet.EffectiveMeleeDefence);
    }

    [Theory]
    [InlineData(ArmourPlace.Pack, 4, true)]
    [InlineData(ArmourPlace.Koji, 5, true)]
    [InlineData(ArmourPlace.Koji, 6, false)]
    [InlineData(ArmourPlace.Pack, 9, false)]
    [InlineData(ArmourPlace.Villa, 4, false)]
    public void Only_an_accessible_imbue_that_wins_the_outfit_swap_gets_a_projection(ArmourPlace place, int work, bool qualifies)
    {
        var current = Helm(level: 200, spells: S.MajorWar) with { Place = ArmourPlace.Worn };
        // A different useful line makes this a real spare, not a strictly inferior duplicate.
        var alternative = Helm(level: 100, work: work, spells: S.MajorFocus) with { Place = place };
        var losesWar = Helm(level: 300, work: 3, spells: S.MinorWar);
        var context = S.Context() with { Outfit = Terms() };
        WornPiece[] worn = [Worn(current)];
        OwnedArmour[] owned = [current, alternative, losesWar];
        var search = Search(owned, worn, context);
        Assert.Equal(current.Guid, Assert.Single(search.Profiles[0].Pick!.Pieces).Guid);
        var spares = new GearSpareTerms(300, "test", 0.1, _ => true, true) { ProjectPeridot = true };
        var plan = GearKeep.Build(search, owned, worn, context, _ => null, [], false, spares)!;
        Assert.Null(plan.Of(current.Guid)!.Peridot);
        Assert.Null(plan.Of(losesWar.Guid)!.Peridot);
        var spare = plan.Of(alternative.Guid)!;
        Assert.True(spare.IsSpare, spare.Why);
        if (!qualifies) Assert.Null(spare.Peridot);
        else Assert.True(spare.Peridot is { Profile: "now", Gain: > 0 } selected && selected.Work == work, spare.Why);
        var pinned = GearKeep.Build(search, owned, worn, context with { Pinned = id => id == current.Guid }, _ => null, [], false, spares)!;
        Assert.Null(pinned.Of(alternative.Guid)!.Peridot);
        var highMargin = GearKeep.Build(search, owned, worn, context, _ => null, [], false, spares with { Margin = 100 })!;
        Assert.Null(highMargin.Of(alternative.Guid)!.Peridot);
    }

    [Theory]
    [InlineData("reach", 369)]
    [InlineData("next 1", null)]
    [InlineData("now", 369)]
    public void A_future_outfit_cannot_authorize_a_Peridot_even_if_the_swap_wins(string profile, int? lore)
    {
        var current = Helm(level: 200, spells: S.MajorWar) with { Place = ArmourPlace.Worn };
        var spare = Helm(level: 100, work: 5, spells: S.MajorFocus) with { Place = ArmourPlace.Koji };
        var context = S.Context() with { Outfit = Terms() };
        WornPiece[] worn = [Worn(current)];
        var search = Search([current, spare], worn, context);
        var run = search.Profiles[0];
        var future = new OutfitProfileRun(run.Profile with { Name = profile, Lore = lore }) { Pick = run.Pick, Worn = run.Worn };
        List<GearKeepPiece> pieces = [new(spare, true, GearKeepReason.Spare, 1, "", GearLetGo.Worth, 1, "spare")];
        var pool = search.Pool!.Select(p => p.Guid).ToHashSet();
        PeridotUpgrade.Project(pieces, search with { Profiles = [future] }, worn, pool, search.Vectors!, null, 0.1);
        Assert.Null(pieces[0].Peridot);
        PeridotUpgrade.Project(pieces, search, worn, pool, search.Vectors!, null, 0.1);
        Assert.True(pieces[0].Peridot?.WorthDoing);
    }

    private static OutfitSearchResult Search(OwnedArmour[] owned, WornPiece[] worn, GearContext context)
    {
        var job = OutfitSearch.Prepare(owned, worn, context, S.Terms(), [new OutfitProfile("now", "test", "test", context.Outfit!, null)]);
        job.RunExact();
        return job.Finish(false);
    }

    [Fact]
    public void The_best_active_tier_counts_once_across_the_outfit()
    {
        var rating = Terms().Gear!;
        var minor = Worn(Helm(spells: S.MinorWar));
        var major = Worn(S.Jewel("neck", S.Neck, spells: S.MajorWar));
        var empty = Helm(mana: 1, spells: S.MajorFocus);
        Assert.Equal(OutfitLight.Drained, OutfitVector.Of(empty.Piece, new S.Skills()).Light);
        var dark = Worn(empty);
        var lore = Worn(S.Jewel("ring", S.Fingers, difficulty: 250, spells: S.MajorFocus));

        Assert.Equal(100, rating.Of([minor], null).Cantrips);
        Assert.Equal(200, rating.Of([major, minor, dark, lore], null).Cantrips);
        Assert.Equal(400, rating.Of([minor, major, dark, lore], 250).Cantrips);
        Assert.Equal(0, rating.Of([dark], null).Spells);
    }

    [Fact]
    public void Physical_stats_and_minor_conveniences_break_ties_even_on_a_cached_combat_sheet()
    {
        var terms = Terms();
        var memo = new OutfitFastMemo();
        OutfitVerdict Score(OwnedArmour piece) => terms.Evaluate([Worn(piece)], null, out _, memo);
        var plain = Score(Helm());
        var spell = Score(Helm(spells: 11));
        Assert.Equal(1, memo.Played);
        Assert.InRange(OutfitScore.Gain(plain, spell), 0.01, 1);
        Assert.Equal(0, OutfitScore.Gain(spell, Score(Helm(spells: [11, 12, 13]))));
        Assert.Equal(0, OutfitScore.Gain(plain, Score(Helm(mana: 0, spells: 11))));
        Assert.True(OutfitScore.Compare(Score(Helm(work: 2)), plain) > 0);
        Assert.True(OutfitScore.Compare(Score(Helm(resistance: 2)), plain) > 0);
        Assert.True(OutfitScore.Compare(Score(Helm(level: 200)), plain) > 0);
        var strong = Score(Helm(level: 500, work: 1, resistance: 2, spells: 11));
        var cantrip = Score(Helm(level: 10, spells: S.MinorWar));
        Assert.True(OutfitScore.Compare(cantrip, strong) > 0);
        Assert.True(OutfitScore.Compare(cantrip with { Survives = false }, strong) < 0);
    }

    [Fact]
    public void A_cantrip_on_unarmoured_clothing_cannot_remove_armour()
    {
        var helm = Helm() with { Place = ArmourPlace.Worn };
        var hat = Helm(level: 0, spells: S.MajorFocus);
        var context = S.Context() with { Outfit = Terms() };
        var pick = Search([helm, hat], [Worn(helm)], context).Profiles.Single().Pick!;
        Assert.Equal(helm.Guid, Assert.Single(pick.Pieces).Guid);
    }

    [Fact]
    [Trait("Tier", "Timing")]
    public void The_town_pack_gives_the_same_choices_on_one_or_several_workers()
    {
        var owned = OutfitSearchHarness.Owned();
        var worn = OutfitSearchHarness.Worn(owned);
        var profiles = OutfitSearchHarness.Profiles().Select(p => p with { Terms = p.Terms with { Gear = Terms().Gear } }).ToList();
        string[] Picks(int cores)
        {
            var search = OutfitSearch.Begin(owned, worn, S.Context(), S.Terms(), profiles, null, TimeProvider.System);
            search.Run(cores);
            var job = search.Job!;
            var result = job.Finish(false);
            output.WriteLine($"{owned.Count} items on {cores} worker(s), freeze {job.BeginMilliseconds:0.##} ms, search {job.PrepareMilliseconds:0} ms, {result.Profiles.Sum(r => r.Sheets)} sheets, {result.Profiles[0].Memo!.Played} fights");
            Assert.All(result.Profiles, r => Assert.NotNull(r.Pick!.Score.Gear));
            return [.. result.Profiles.Select(r => r.Pick!.Key)];
        }

        Assert.Equal(Picks(1), Picks(3));
    }

    [Fact]
    public void The_incoming_ring_replaces_the_matching_line_and_a_pin_is_respected()
    {
        var life = S.Jewel("life", S.Fingers, ArmourPlace.Worn, spells: S.MajorLife);
        var war = S.Jewel("war", S.Fingers, ArmourPlace.Worn, spells: S.MinorWar);
        var major = S.Jewel("better war", S.Fingers, spells: S.MajorWar);
        WornPiece[] worn = [S.AsWorn(life, 0x40000), S.AsWorn(war, 0x80000)];
        var context = S.Context() with { Outfit = Terms() };
        var choice = WearScore.Judge(major.Piece, worn, context, S.Terms()).ToChoice();
        Assert.True(choice.IsUpgrade);
        Assert.Equal(war.Guid, choice.Replaces);
        var pinned = context with { Pinned = g => g == war.Guid };
        Assert.False(WearScore.Judge(major.Piece, worn, pinned, S.Terms()).ToChoice().IsUpgrade);
        var pick = Search([life, war, major], worn, pinned).Profiles.Single().Pick!;
        Assert.Contains(war, pick.Pieces);
        Assert.Contains(life, pick.Pieces);
        Assert.DoesNotContain(major, pick.Pieces);
    }

    [Fact]
    public void A_new_ring_can_change_which_helm_is_best_after_the_cover_cut()
    {
        var old = Helm() with { Place = ArmourPlace.Worn };
        var ring = S.Jewel("ring", S.Fingers, spells: [S.MajorFocus, S.MajorLife]);
        var war = Helm(spells: S.MinorWar);
        // Distinct extra spell ids prevent dominance pruning. These covers all outrank War before adding the ring.
        var focus = Enumerable.Range(0, OutfitSearch.CoversFilled + 1).Select(i => Helm(spells: [S.MajorFocus, (uint)(50000 + i)]));
        var search = Search([old, ring, war, .. focus], [Worn(old)], S.Context() with { Outfit = Terms() });
        Assert.True(search.Profiles.Single().Covers > OutfitSearch.CoversFilled);
        var pick = search.Profiles.Single().Pick!;
        Assert.Contains(ring, pick.Pieces);
        Assert.Equal(war, Assert.Single(pick.Pieces, p => p.Piece.Coverage == S.Head));
    }

    [Fact]
    public void A_bare_part_can_be_filled_without_disturbing_a_pinned_piece()
    {
        var pinned = S.Armour("pinned", S.Coat, 100, ArmourPlace.Worn);
        var better = S.Armour("coat", S.Coat, 300, spells: S.MajorFocus);
        var head = Helm(spells: S.MinorWar);
        var context = S.Context(g => g == pinned.Guid) with { Outfit = Terms() };
        var pick = Search([pinned, better, head], [Worn(pinned)], context).Profiles.Single().Pick!;
        Assert.Contains(pinned, pick.Pieces);
        Assert.Contains(head, pick.Pieces);
        Assert.DoesNotContain(better, pick.Pieces);
    }

    [Fact]
    public void With_one_space_the_stronger_upgrade_beats_the_better_sale_price()
    {
        var context = S.Context() with { Outfit = Terms() };
        MageLootItem Find(OwnedArmour item, long value) => new(item.Guid, "helm", S.ArmourType, value, 40,
            Gear: WearScore.Judge(item.Piece, [], context, S.Terms()).ToChoice());

        var expensive = Find(Helm(level: 300, spells: S.MinorWar), 50000);
        var better = Find(Helm(level: 50, spells: S.MajorWar), 1);
        var rules = new MageLootRules();
        foreach (var items in new[] { new[] { expensive, better }, new[] { better, expensive } })
        {
            var plan = rules.Plan("corpse", "mage", items, 0, 5000, 1);
            Assert.Equal(better.Guid, Assert.Single(plan.WearCandidates));
        }
    }

    [Fact]
    public void A_town_swap_wins_loot_space_and_releases_the_old_piece_after_it_comes_off()
    {
        var old = Helm(spells: S.MajorFocus) with { Place = ArmourPlace.Worn };
        var upgrade = Helm(level: 70, spells: [S.MajorFocus, S.MinorWar]);
        var context = S.Context() with { Outfit = Terms() };
        WornPiece[] worn = [Worn(old)];
        var rules = new MageLootRules(new MageLootThresholds { MinValuePerBurden = 1000, SlotsKeptFree = 1 });
        var item = SaleVerdictTests.Item(upgrade.Guid, 9301, "better helm", S.ArmourType, 1);
        var find = new WorldObject(item.Created with { Weenie = item.Weenie with { ValidLocations = S.Head, Priority = S.Head } }, false, 0);
        var loot = rules.ItemFor(find, upgrade.Piece.Appraisal, false, c => WearScore.Judge(c, worn, context, S.Terms()).ToChoice());
        Assert.Equal(SelfEquipKind.Review, loot.Gear!.Kind);
        Assert.True(loot.IsWearUpgrade);
        Assert.False(loot.Look);
        var plan = rules.Plan("corpse", "mage", [loot], 0, 5000, 1);
        Assert.Equal([upgrade.Guid], plan.WearCandidates);
        Assert.Empty(rules.Plan("corpse", "mage", [loot], 0, 5000, 0).Kept);
        var full = rules.Plan("corpse", "mage", [loot], 50, 5000, 0, sellLoot: [new CarriedLoot(123, "trinket for sale", 300, 50)]);
        Assert.Equal(upgrade.Guid, Assert.Single(full.WearCandidates));
        Assert.Equal(123u, Assert.Single(full.Drops).Loot.Guid);

        OwnedArmour[] owned = [old, upgrade];
        var search = Search(owned, worn, context);
        Assert.Equal(upgrade.Guid, Assert.Single(search.Plan.Pieces).Guid);
        Assert.Equal(loot.Gear.UpgradeGain, search.Plan.Gain);
        var keep = GearKeep.Build(search, owned, worn, context, _ => null, [], false, new GearSpareTerms(300, "test", 0.1, _ => true, true))!;
        Assert.True(keep.Of(upgrade.Guid)!.Held);
        Assert.False(keep.Of(old.Guid)!.Held);
        var trip = new SaleVerdictTests.Trip();
        trip.Appraisals[old.Guid] = old.Piece.Appraisal!;
        trip.Memory.KeptAside.Add(old.Guid);
        trip.Packs.WearReview.Add(old.Guid);
        var book = trip.Book with { GearKeep = new GearKeepMemory { Plan = keep }.Answer };
        WorldObject Old(bool equipped) => SaleVerdictTests.Item(old.Guid, 9302, "old helm", S.ArmourType, 400, worn: equipped);
        Assert.NotEqual(PackAction.Sell, SaleVerdict.Of(old.Guid, Old(true), true, book).Action);
        Assert.Equal(PackAction.Sell, SaleVerdict.Of(old.Guid, Old(false), true, book).Action);
        trip.Pins.Add(old.Guid);
        Assert.NotEqual(PackAction.Sell, SaleVerdict.Of(old.Guid, Old(false), true, book).Action);
    }
}

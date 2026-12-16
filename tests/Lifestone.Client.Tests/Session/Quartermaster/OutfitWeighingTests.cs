using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Xunit;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>The pieces weighed as she loots them (<see cref="OutfitWeighing"/>), on the harness pack: the pool reads them as it would have weighed them, and a change to her numbers or a piece's appraisal weighs it again.</summary>
public sealed class OutfitWeighingTests
{
    /// <summary>Her numbers one level higher: every other read is the same.</summary>
    private sealed class LevelUp(IGearSkills skills) : IGearSkills
    {
        public int Level => skills.Level + 1;

        public int? Current(uint skill) => skills.Current(skill);

        public int? Base(uint skill) => skills.Base(skill);

        public int AdvancementClass(uint skill) => skills.AdvancementClass(skill);
    }

    [Fact]
    public void The_pool_reads_what_was_weighed_at_loot_as_it_would_weigh_it()
    {
        var owned = OutfitSearchHarness.Owned();
        var context = OutfitSearchTests.Context();
        var plain = OutfitSearch.Pool(owned, context, out var refused, out var dominated, out var vectors);

        var weighing = new OutfitWeighing();
        weighing.Weigh([.. owned.Where(p => p.Piece.Appraisal is not null).Select(p => p.Piece)], context.Skills);
        var weighedAtLoot = weighing.WeighedNow;
        var pool = OutfitSearch.Pool(owned, context, out var refused2, out var dominated2, out var vectors2, weighing);

        Assert.Equal(plain.Select(p => p.Guid), pool.Select(p => p.Guid));
        Assert.Equal((refused, dominated), (refused2, dominated2));
        Assert.Equal(vectors.Keys.Order(), vectors2.Keys.Order());
        foreach (var (guid, v) in vectors)
        {
            Assert.Equal((v.Light, v.LoreAt, v.Shape, v.Burden), (vectors2[guid].Light, vectors2[guid].LoreAt, vectors2[guid].Shape, vectors2[guid].Burden));
            Assert.Equal(v.Armour, vectors2[guid].Armour);
            Assert.Equal(v.Lines.OrderBy(l => l.Key), vectors2[guid].Lines.OrderBy(l => l.Key));
        }

        Assert.Equal(weighedAtLoot, weighing.WeighedNow); // the pool weighed nothing again
        Assert.Equal(vectors2.Count, weighing.Kept);
    }

    [Fact]
    public void A_change_to_her_numbers_or_to_a_piece_s_appraisal_weighs_it_again()
    {
        var piece = OutfitSearchHarness.Owned().First(p => p.Piece.Appraisal is not null).Piece;
        var skills = OutfitSearchTests.Context().Skills;
        var weighing = new OutfitWeighing();
        var first = weighing.Vector(piece, skills, OutfitWeighing.StampOf(skills));
        Assert.Same(first, weighing.Vector(piece, skills, OutfitWeighing.StampOf(skills)));

        var up = new LevelUp(skills);
        Assert.NotEqual(OutfitWeighing.StampOf(skills), OutfitWeighing.StampOf(up));
        Assert.NotSame(first, weighing.Vector(piece, up, OutfitWeighing.StampOf(up)));

        var other = OutfitSearchHarness.Owned().First(p => p.Piece.Appraisal is not null && p.Guid != piece.Guid).Piece;
        var reappraised = piece with { Appraisal = other.Appraisal };
        var before = weighing.WeighedNow;
        weighing.Vector(reappraised, up, OutfitWeighing.StampOf(up));
        Assert.Equal(before + 1, weighing.WeighedNow);
    }

    [Fact]
    public void A_second_visit_on_the_same_terms_scores_no_sheet_and_picks_the_same()
    {
        var owned = OutfitSearchHarness.Owned();
        var worn = OutfitSearchHarness.Worn(owned);
        var keyed = OutfitSearchHarness.Profiles().Select((p, i) => p with { Terms = p.Terms with { FastKey = p.Ground } }).ToList();
        var weighing = new OutfitWeighing();
        List<string> Visit()
        {
            var search = OutfitSearch.Begin(owned, worn, OutfitSearchTests.Context(), OutfitSearchTests.Terms(), keyed, null, null, GearJudgeMode.On, weighing);
            search.Run(1);
            return OutfitSearchTimingTests.Picks(search.Job!);
        }

        var first = Visit();
        var played = weighing.Scores.Played;
        Assert.True(played > 0);
        Assert.Equal(first, Visit());
        Assert.Equal(played, weighing.Scores.Played); // every sheet's score read from the first visit

        // a search on other terms drops what the first kept
        var other = keyed.Take(1).Select(p => p with { Terms = p.Terms with { FastKey = "elsewhere" } }).ToList();
        OutfitSearch.Begin(owned, worn, OutfitSearchTests.Context(), OutfitSearchTests.Terms(), other, null, null, GearJudgeMode.On, weighing).Run(1);
        Assert.True(weighing.Scores.Played > played);
        Assert.All(new[] { weighing.Scores.Scored }, n => Assert.True(n < played));
    }
}

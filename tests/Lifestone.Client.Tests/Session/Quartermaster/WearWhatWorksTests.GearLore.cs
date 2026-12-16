using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// M6 sprint (<c>m6-gear-lore</c>; docs/session.md section 146): the wear pick's guard asks of a candidate whether its own great cantrip can light now. Run 10 (<c>cache/m6/sprint/run10/step3-levelup.log</c>, 2026-11-21
/// 08:26:02.166) replaced the worn Shoes 0x80007000, whose Major Endurance was lit on her, with Shoes 0x8000DB5B, whose Major Focus her Arcane Lore 238 could not light (ItemDifficulty 268), for 0.102% of the hour of
/// armour over the swap margin 0.1. The guard stood down, because a great cantrip that cannot light yet still held a slot, and the great-cantrip compare tied, because her worn Scalemail Pauldrons 0x800044F8 cast a
/// second Major Endurance (spell 2573 on both pieces: a read-only SELECT of <c>ace_shard.biota_properties_spell_book</c>) at an ItemDifficulty of 229 (<c>biota_properties_int</c> type 109), lit. What these prove: such
/// a candidate takes no working great cantrip off; the lore spend's want of it stays (kept for the review with the lore it waits on); and a candidate kept dark by anything but her lore is refused outright.
/// </summary>
/// <remarks>The pieces are the rig's (illustrative, not world data): the shape of the live set, her Arcane Lore 275 and the pieces' ItemDifficulty above and under it.</remarks>
public sealed partial class WearWhatWorksTests
{
    private const uint Feet = 0x100, FeetCoverage = 0x10000;

    /// <summary>Run 10's set in the rig: worn Shoes casting Major Endurance she lights (lit on her when <paramref name="lit"/>), worn pauldrons casting a second Major Endurance she lights, and in her pack Shoes of eight times the armour casting Major Focus behind <paramref name="findInts"/>.</summary>
    private static (VendorRig Rig, uint Worn, uint Find) LiveShoes(Dictionary<uint, int> findInts, bool lit)
    {
        var rig = Session();
        var worn = Piece(rig, "Shoes", ArmourType, Feet, FeetCoverage, Feet, Ints(armour: 100, difficulty: 214), [MajorEndurance]);
        _ = Piece(rig, "Scalemail Pauldrons", ArmourType, Arms, ArmsCoverage, Arms, Ints(armour: 100, difficulty: 229), [MajorEndurance]);
        var find = Piece(rig, "Shoes", ArmourType, Feet, FeetCoverage, 0, findInts, [MajorFocus]);
        if (lit)
        {
            rig.R.Server((p, e) => AceM3Writers.MagicUpdateEnchantment(p, e, new AceEnchantment((ushort)MajorEndurance, 1, (ushort)MajorEndurance, 0, 1, 0, -1, worn, 0f, 0f, 0.0, 0x2000000 | 0x8000 | 0x1000 | 0x2, 1, 10f, 0)));
            rig.Tick();
        }

        return (rig, worn, find);
    }

    [Theory]
    [InlineData(true)] // lit on her, as the live Shoes 0x80007000 were
    [InlineData(false)] // not lit, but ACE would light it at a wield now
    public void A_find_whose_great_cantrip_her_Arcane_Lore_cannot_light_yet_takes_no_working_great_cantrip_off_and_the_lore_spend_still_wants_it(bool lit)
    {
        var (ground, spells, terms) = (GroundCatalog.Get("tusker-abode"), Spells(), AbodeTerms());
        var (rig, worn, find) = LiveShoes(Ints(armour: 800, difficulty: 300), lit);
        var skills = new QualitiesSkills(rig.State.Self.Qualities);
        var set = SelfEquipJudge.Worn(rig.State);
        var judge = Wardrobe.For(rig.State).JudgeOn(ground, spells).WithWear(terms);
        Assert.Equal(lit ? GreatOnBodyKind.Lit : GreatOnBodyKind.Lights, judge.Context(skills).GreatOn(worn, set.Single(w => w.Guid == worn).Appraisal).Kind);
        Assert.Equal(GreatOnBodyKind.NotYet, judge.Context(skills).GreatOn(find, Held(rig, find).Appraisal).Kind);

        // The live verdict's shape: with no guard (a judge of no session reads no keeper), the great cantrips tie (the pauldrons' Major Endurance stays) and the armour takes the working Shoes off
        var scoreAlone = new SelfEquipJudge([], 0, id => spells.TryGetValue(id, out var row) ? row.Name : null, [0x4]).WithWear(terms).Judge(Held(rig, find), set, skills);
        Assert.True(scoreAlone.Kind == SelfEquipKind.Replace, scoreAlone.Why);
        Assert.Contains("beats what it displaces by more than the swap margin", scoreAlone.Why, StringComparison.Ordinal);

        // The session's judge (the town's pick and the field's, one judge): never taken off for it now; kept for the review with the lore it waits on
        var pick = judge.Judge(Held(rig, find), set, skills);
        Assert.True(pick.Kind == SelfEquipKind.Review && pick.LoreNeed == 300, pick.Why);
        Assert.StartsWith(
            $"wear pick: the worn 'Shoes' 0x{worn:X8} casts a great cantrip useful to her that works for her now ({(lit ? "its spells are on her" : "ACE would activate it at a wield now")}) and this piece's own great cantrip cannot light now (not yet: activation: Arcane Lore 275 < 300 ",
            pick.Why,
            StringComparison.Ordinal);
        Assert.Contains("never taken off for it now; its spells would stay off (activation: Arcane Lore 275 < 300 ", pick.Why, StringComparison.Ordinal);
        Assert.Contains("kept for the review at the next visit while the experience spend raises Arcane Lore", pick.Why, StringComparison.Ordinal);
        Assert.Contains(LoreSpend.Wants(judge, [Held(rig, find)], set, skills), w => w.Guid == find && w.Difficulty == 300);

        // At its ItemDifficulty it lights, and the pick takes it: Major Focus over the doubled Major Endurance (cantrips first)
        var met = judge.Judge(Held(rig, find), set, SelfEquipJudge.WithLore(skills, 275, 300));
        Assert.True(met.Kind == SelfEquipKind.Replace, met.Why);
        Assert.Contains("great cantrips first", met.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_find_whose_great_cantrip_cannot_light_now_for_anything_but_her_lore_is_refused_outright()
    {
        // The find asks level 100 (her 82): not a "never" (her level rises), not her lore (it meets 200), so no lore review: refused, the guard's line said
        var (ground, spells, terms) = (GroundCatalog.Get("tusker-abode"), Spells(), AbodeTerms());
        var (rig, worn, find) = LiveShoes(new(Ints(armour: 800, difficulty: 200)) { [SelfEquipJudge.UseRequiresLevelInt] = 100 }, lit: true);
        var skills = new QualitiesSkills(rig.State.Self.Qualities);
        var set = SelfEquipJudge.Worn(rig.State);
        var scoreAlone = new SelfEquipJudge([], 0, id => spells.TryGetValue(id, out var row) ? row.Name : null, [0x4]).WithWear(terms).Judge(Held(rig, find), set, skills);
        Assert.True(scoreAlone.Kind == SelfEquipKind.Replace, scoreAlone.Why);

        var pick = Wardrobe.For(rig.State).JudgeOn(ground, spells).WithWear(terms).Judge(Held(rig, find), set, skills);

        Assert.True(pick.Kind == SelfEquipKind.None, pick.Why);
        Assert.StartsWith($"wear pick: the worn 'Shoes' 0x{worn:X8} casts a great cantrip useful to her that works for her now (its spells are on her) and this piece's own great cantrip cannot light now (not yet: activation: level 82 < 100 ", pick.Why, StringComparison.Ordinal);
        Assert.Contains("never taken off for it: gain ", pick.Why, StringComparison.Ordinal);
        Assert.Null(pick.LoreNeed);
    }

    [Fact]
    public void A_find_whose_great_cantrip_lights_now_still_replaces_by_the_rules_of_before()
    {
        // The guard asks nothing more of a find that works: at ItemDifficulty 250 (her lore 275) the find's Major Focus lights and takes the Shoes off, great cantrips first, as before this fix
        var (ground, spells, terms) = (GroundCatalog.Get("tusker-abode"), Spells(), AbodeTerms());
        var (rig, _, find) = LiveShoes(Ints(armour: 800, difficulty: 250), lit: true);
        var pick = Wardrobe.For(rig.State).JudgeOn(ground, spells).WithWear(terms).Judge(Held(rig, find), SelfEquipJudge.Worn(rig.State), new QualitiesSkills(rig.State.Self.Qualities));
        Assert.True(pick.Kind == SelfEquipKind.Replace, pick.Why);
        Assert.Contains("great cantrips first", pick.Why, StringComparison.Ordinal);
        Assert.DoesNotContain("never taken off", pick.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_find_whose_cantrips_can_never_light_for_her_is_not_kept_for_the_review_at_every_visit()
    {
        // engine section 6 (E5e5), engine-review-never: the Tenassa Breastplate asks Missile Defense 220 of a mage who neither trains nor plans it (hers 90), so no later visit can light it, and a piece that needs a defence skill is no keeper (KeepAsideRule.DefenceSkillNeeded); held in her pack beside plain armour of twice the level it was a Review at
        // every visit and the sale never released it. A find the same but for a lore short of it (a "not yet") is still kept for the review: that is the lore spend's want.
        var (ground, spells, terms) = (GroundCatalog.Get("tusker-abode"), Spells(), AbodeTerms());
        var rig = Session();
        _ = Piece(rig, "Plain Breastplate", ArmourType, Chest, ChestCoverage, Chest, Ints(armour: 800, difficulty: 0), null);
        var dead = Piece(rig, "Tenassa Breastplate", ArmourType, Chest, ChestCoverage, 0, LogInts((int)MissileDefense, 400), [MajorFocus]);
        var skills = new QualitiesSkills(rig.State.Self.Qualities);
        var set = SelfEquipJudge.Worn(rig.State);
        var pick = Wardrobe.For(rig.State).JudgeOn(ground, spells).WithWear(terms).Judge(Held(rig, dead), set, skills);
        Assert.True(pick.Kind == SelfEquipKind.None, pick.Why);
        Assert.Contains("can never light for her", pick.Why, StringComparison.Ordinal);

        var yet = Session();
        _ = Piece(yet, "Plain Breastplate", ArmourType, Chest, ChestCoverage, Chest, Ints(armour: 800, difficulty: 0), null);
        var later = Piece(yet, "Tenassa Breastplate", ArmourType, Chest, ChestCoverage, 0, Ints(armour: 400, difficulty: 300), [MajorFocus]);
        var notYet = Wardrobe.For(yet.State).JudgeOn(ground, spells).WithWear(terms).Judge(Held(yet, later), SelfEquipJudge.Worn(yet.State), new QualitiesSkills(yet.State.Self.Qualities));
        Assert.True(notYet.Kind == SelfEquipKind.Review, notYet.Why);
    }
}

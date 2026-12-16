using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Rating;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// A held piece her Arcane Lore alone keeps dark is a want of the lore spend when the OUTFIT score would wear it with her lore at its ItemDifficulty (live 2026-12-13: a Major Quickness pair of trousers, ItemDifficulty 274 against
/// 267 on her own, scored "spells off" and the spend said no piece waits on her lore). Scripted ground: the outfit sheet reads a piece's cantrip only when the lore it is given reaches the piece's ItemDifficulty, and a Major War
/// Magic Aptitude is worth gain over a plain piece in the same slot; the swap is the outfit judge's Review, never a Replace.
/// </summary>
public sealed class LoreWaitTests(ITestOutputHelper output)
{
    private const uint MajorWar = 2534, MajorQuickness = 2575, ArmourType = 0x2, Legs = 0x2, Cover = 0x4000, WornGuid = 0x80000601, PantsGuid = 0x80000602;

    private static readonly Dictionary<uint, string> Names = new() { [MajorWar] = "Major War Magic Aptitude" };

    private static Appraisal Appraised(uint guid, int difficulty, int mana, params uint[] spells) => new(
        new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.FloatStatsTable | IdentifyResponseFlags.SpellBook,
            true,
            new Dictionary<uint, int> { [28] = 200, [5] = 40, [107] = mana, [108] = mana, [109] = difficulty }.ToImmutableDictionary(),
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty,
            new Dictionary<uint, double> { [13] = 1.0, [14] = 1.0, [15] = 1.0 }.ToImmutableDictionary(),
            ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty,
            [.. spells],
            null, null, null, null, null, null, null, null),
        1,
        0);

    private static WornPiece Plain() => new(WornGuid, "Trousers", ArmourType, Legs, Cover, Appraised(WornGuid, 0, 0));

    private static GearCandidate Pants(int difficulty, bool great = true, uint spell = MajorWar) => new(PantsGuid, "Pants", ArmourType, Legs, Cover, 135, Appraised(PantsGuid, difficulty, 1_500, great ? [spell] : []));

    /// <summary>The scripted ground: a lit Major War Magic Aptitude raises War Magic by its figure; a piece is lit only when the lore it is read at reaches its ItemDifficulty.</summary>
    private static HerSheet SheetOf(IReadOnlyList<WornPiece> outfit, int? lore)
    {
        var litIds = outfit.Where(p => p.Appraisal is { } a && (a.Int(AppraisalIds.ArcaneLore) ?? 0) <= (lore ?? 0)).SelectMany(p => p.Appraisal!.Spells).ToList();
        var lit = litIds.Select(CantripRows.Of).OfType<CantripRow>().Sum(r => r.Mod.Value) + (litIds.Contains(MajorQuickness) ? 30 : 0); // the scripted ground: a lit Major Quickness is worth 30 War Magic points, a figure only the outfit score counts
        var her = RatingFixtures.Synthetic();
        var war = her.WarMagic + (uint)lit;
        return her with
        {
            WarMagic = war,
            ManaMax = 5000,
            HealthMax = her.HealthMax + 1300,
            Bolts = [.. her.Bolts.Select(b => b with { CastChance = GearCasts.Chance(war, b.Power) })],
            Heal = her.Heal with { CastChance = GearCasts.Chance(her.LifeMagic, 200) },
        };
    }

    private static OutfitVerdict Fast(HerSheet her) => new(her.WarMagic, true, 0, "the scripted ground");

    private static WearTerms Terms()
    {
        var ladder = LadderLoader.WarMage;
        return new WearTerms(ladder.WearScore, new CasterTerms(ladder.CasterScore, new CasterBolt("Ilservian's Flame", 35, 300), CasterAuras.None), 171, null, ArmourLines.None) { Capacity = 17_250 };
    }

    private static SelfEquipJudge Judge() => new SelfEquipJudge([], 0x10, id => Names.GetValueOrDefault(id), [0x4]).WithWear(Terms(), new OutfitTerms(GearJudgeMode.On, "scripted", SheetOf, Fast));

    private static (ActionHarness H, XpSpendRuleTests.Server Server) Her() => LoreSpendTests.Qwinnie62();

    private static int Lore(ActionHarness h) => new QualitiesSkills(h.State.Self.Qualities).Current(MageTemplate.ArcaneLore)!.Value;

    private LoreSpendFacts Facts(ActionHarness h, params GearCandidate[] held)
    {
        var q = h.State.Self.Qualities;
        var skills = new QualitiesSkills(q);
        var judge = Judge();
        WornPiece[] worn = [Plain()];
        return new LoreSpendFacts(LoreSpend.Wants(judge, held, worn, skills), StandingLore.Of(q, botApplies: false, out var why), why, judge.Context(skills), judge.Wear, 9_000, "the test's rate");
    }

    [Fact]
    public void A_held_piece_the_outfit_would_wear_with_the_lore_at_its_difficulty_is_a_want_and_the_ranks_are_bought()
    {
        var (h, _) = Her();
        var lore = Lore(h);
        var skills = new QualitiesSkills(h.State.Self.Qualities);

        // at her lore it is dark and the outfit sees no gain; at its difficulty the swap beats the margin (a Review, as the judge makes of every swap)
        var pick = Judge().Judge(Pants(lore + 10), [Plain()], skills);
        output.WriteLine(pick.ToString());
        Assert.Equal(SelfEquipKind.Review, pick.Kind);
        Assert.Equal((lore + 10, SelfEquipKind.Replace), (pick.LoreNeed, pick.LoreKind));
        Assert.True(pick.LoreGain > pick.LoreMargin);

        var facts = Facts(h, Pants(lore + 10));
        var want = Assert.Single(facts.Wants);
        Assert.Equal(lore + 10, want.Difficulty);
        var decision = LoreSpend.Decide(LoreSpendTests.Table, h.State.Self.Qualities, facts, 7_000, 0);
        output.WriteLine(decision.Line + " | " + string.Join(" | ", decision.Others));
        Assert.Equal(PantsGuid, decision.Chosen!.Guid);
        Assert.Equal(new StatTarget(MageStatKind.Skill, MageTemplate.ArcaneLore, "Arcane Lore", false, 10), decision.Target);
        Assert.Equal(1_500, decision.Cost); // the rising table: 15 x 10 x 10
    }

    [Fact]
    public void A_trip_pick_made_before_the_outfit_terms_arrived_is_not_the_judge_of_the_lore_spend()
    {
        var (h, _) = Her();
        var q = h.State.Self.Qualities;
        var held = new[] { Pants(Lore(h) + 10, spell: MajorQuickness) }; // a cantrip the scripted outfit score counts and the judge of before does not
        WornPiece[] worn = [Plain()];
        var skills = new QualitiesSkills(q);

        // the trip's pick was made while the ground's reference pack was still being worked out: it carries no outfit terms and says why
        SelfEquipJudge Early() => new SelfEquipJudge([], 0x10, id => Names.GetValueOrDefault(id), [0x4]).WithWear(Terms(), null, "outfit score (on): not judged: the reference pack of scripted is being worked out; the wear judges of before decide");
        var early = Early();
        Assert.Empty(LoreSpend.Wants(early, held, worn, skills)); // the judge of before sees no gain in a plain-armour swap: nothing waits on the lore

        // the spend re-asks the session's judge, which has the terms now: the piece is a want, and the line says which judge read it
        var facts = LoreSpend.Facts(q, [], early, Judge, held, worn, 9_000, "the test's rate");
        output.WriteLine(facts.Lore);
        var want = Assert.Single(facts.Wants);
        Assert.Equal(PantsGuid, want.Guid);
        Assert.Contains("session's wear judge", facts.Lore, StringComparison.Ordinal);

        // a trip's pick that holds the terms stays the judge, as before
        var timely = LoreSpend.Facts(q, [], Judge(), () => throw new InvalidOperationException("the trip's pick holds the terms: the session's judge is not made"), held, worn, 9_000, "the test's rate");
        Assert.Single(timely.Wants);
        Assert.Contains("trip's last wear pick", timely.Lore, StringComparison.Ordinal);

        // and when the terms are still absent the line names why, so the log never reads as "nothing waits" alone
        var still = LoreSpend.Facts(q, [], early, Early, held, worn, 9_000, "the test's rate");
        Assert.Contains("being worked out", still.Lore, StringComparison.Ordinal);
    }

    [Fact]
    public void Out_of_reach_by_experience_buys_nothing_and_says_so()
    {
        var (h, _) = Her();
        var lore = Lore(h);
        var facts = Facts(h, Pants(lore + 60));
        Assert.Single(facts.Wants);
        var decision = LoreSpend.Decide(LoreSpendTests.Table, h.State.Self.Qualities, facts, 7_000, 0); // 15 x 60 x 60 = 54,000: past the pool and the level-ups' allocations
        output.WriteLine(decision.Line + " | " + string.Join(" | ", decision.Others));
        Assert.Null(decision.Target);
        Assert.Contains(decision.Others, o => o.Contains("out of reach", StringComparison.Ordinal) && o.Contains("no rank is bought", StringComparison.Ordinal));
    }

    [Fact]
    public void A_piece_the_outfit_would_not_wear_even_with_its_spells_on_is_no_want()
    {
        var (h, _) = Her();
        var facts = Facts(h, Pants(Lore(h) + 10, great: false));
        Assert.Empty(facts.Wants);
        var decision = LoreSpend.Decide(LoreSpendTests.Table, h.State.Self.Qualities, facts, 7_000, 0);
        Assert.Null(decision.Target);
        Assert.StartsWith("no piece she holds waits on her Arcane Lore", decision.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void Her_own_lore_buff_is_the_largest_additive_Arcane_Lore_skill_mod_in_her_book()
    {
        const uint Additive = 0x9010, Multiplicative = 0x5010;
        BuffStatMod? Script(uint id) => id switch
        {
            683 => new(683, Additive, MageTemplate.ArcaneLore, 35),
            2195 => new(2195, Additive, MageTemplate.ArcaneLore, 40),
            9001 => new(9001, Additive, MageTemplate.WarMagic, 99), // another skill: ignored
            9002 => new(9002, Multiplicative, MageTemplate.ArcaneLore, 2), // multiplies: ignored
            _ => null,
        };
        Assert.Equal(40, StandingLore.OwnEnlightenmentPoints([683u, 2195u], Script));
        Assert.Equal(35, StandingLore.OwnEnlightenmentPoints([683u, 9001u, 9002u], Script));
        Assert.Equal(0, StandingLore.OwnEnlightenmentPoints([9001u, 9002u, 5u], Script));
        Assert.Equal(0, StandingLore.OwnEnlightenmentPoints([], Script));
    }

    [Fact]
    public void The_spell_table_reads_Aliesters_Blessing_at_40_and_the_sixth_level_at_35()
    {
        // ace_world.spell: 2195 and 683, stat_Mod_Type 36880 (0x9010), key 14, stat_Mod_Val 40 and 35 (BuffStatMods.BySpell)
        Assert.Equal(40, StandingLore.OwnEnlightenmentPoints([2195u]));
        Assert.Equal(35, StandingLore.OwnEnlightenmentPoints([683u]));
        Assert.Equal(40, StandingLore.OwnEnlightenmentPoints([683u, 2195u, 678u]));
    }
}

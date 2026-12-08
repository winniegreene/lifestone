using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Rating;
using Lifestone.Net.Messages;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// The outfit score (docs/rating.md, "An outfit's score") and the wear judges' branches it takes. Table tests that draw nothing: the synthetic sheet of the rating's tests (no number of it is a game fact), the bestiary's Armored Tusker,
/// and pieces written here with the world table's spell ids.
/// </summary>
public sealed class OutfitScoreTests(ITestOutputHelper output)
{
    /// <summary>The Armored Tusker (weenie 11540), the creature of her ground at level 60.</summary>
    private static readonly CreatureCapabilities Tusker = Bestiary.Find(11540)!;
    private static readonly CreatureAttackTimes NoTimes = CreatureAttackTimes.For(null);
    private static readonly CreaturePaces NoPaces = CreaturePaces.For(null);

    private static OutfitPack Pack(int count) => new("synthetic", [(Tusker, count)], "the test's");

    /// <summary>The fast score from full bars: the synthetic sheet holds no stamina dance, so the pull's own lines (<see cref="SessionStart.AtPullLines"/>) would leave it short of mana for any tusker.</summary>
    private static OutfitVerdict Fast(HerSheet her, int count) => OutfitScore.Fast(her, Pack(count).Members(her, NoTimes, NoPaces), FightStart.Full(her, 0));

    /// <summary>So many of a synthetic kind: each dies in <paramref name="killSeconds"/> and does <paramref name="perSecond"/> to her in hits of <paramref name="hit"/> (as <c>GroupRatingTests</c>' member).</summary>
    private static GroupMember Member(int count, double killSeconds, double perSecond, double hit)
    {
        var bolt = new BoltRating(default, false, 1, 1, 50, 0, killSeconds / 3, killSeconds, 20, 1000);
        var side = new HitSide(perSecond, hit > 0 ? perSecond / hit : 0, hit, hit * hit, hit);
        return new GroupMember(Tusker, count, new KindRating(Tusker.Wcid, 100, bolt, 1, null), new Incoming(Tusker.Wcid, side, default, hit, 0x4, null, 18, true, null));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_higher_tier_never_lowers_the_rate(int count)
    {
        // Minor, Major, Epic and Legendary add 5, 15, 25 and 35 to the figure (ace_world.spell stat_Mod_Val); the fight decider's opener is not in the score, so no tier can cost her rate here
        int[] tiers = [0, 5, 15, 25, 35];
        foreach (var line in new Func<HerSheet, int, HerSheet>[]
        {
            (h, add) => h with { WarMagic = h.WarMagic + (uint)add },
            (h, add) => h with { LifeMagic = h.LifeMagic + (uint)add },
            (h, add) => h with { ManaConversion = h.ManaConversion + (uint)add },
        })
        {
            OutfitVerdict? before = null;
            foreach (var add in tiers)
            {
                var her = Rebuilt(line(RatingFixtures.Synthetic(), add));
                var v = Fast(her, count);
                output.WriteLine($"+{add}: {v}");
                Assert.True(v.Survives && v.XpPerHour > 0, v.Why); // a pack she earns on, so the order is asked of real rates
                if (before is not null)
                {
                    Assert.True(OutfitScore.Compare(v, before) >= 0, $"+{add}: {v} under {before}");
                }

                before = v;
            }
        }
    }

    /// <summary>The synthetic sheet's lines priced at its own figures (a bolt's cast chance follows War Magic, as <c>HerSheet.Build</c> derives it for a read sheet), with bars deep enough for two tuskers on her: the synthetic sheet is a weak caster.</summary>
    private static HerSheet Rebuilt(HerSheet her) => her with
    {
        ManaMax = 5000,
        HealthMax = her.HealthMax + 1300,
        Bolts = [.. her.Bolts.Select(b => b with { CastChance = GearCasts.Chance(her.WarMagic, b.Power) })],
        Heal = her.Heal with { CastChance = GearCasts.Chance(her.LifeMagic, 200) },
        Vulnerabilities = [.. her.Vulnerabilities.Select(v => v with { CastChance = GearCasts.Chance(her.LifeMagic, v.Power) })],
    };

    [Fact]
    public void The_floor_ranks_a_surviving_outfit_over_a_faster_one_that_does_not()
    {
        OutfitVerdict V(double xp, bool survives, double death) => new(xp, survives, death, "the test's");
        var slow = V(10e6, true, 0.004);
        var fast = V(30e6, false, 0.02);
        Assert.True(OutfitScore.Compare(slow, fast) > 0);
        Assert.Equal(100, OutfitScore.Gain(fast, slow));
        Assert.Equal(-100, OutfitScore.Gain(slow, fast));

        // both survive: the higher rate; neither: the lower share not won
        Assert.True(OutfitScore.Compare(V(12e6, true, 0.009), V(11e6, true, 0)) > 0);
        Assert.True(OutfitScore.Compare(V(1e6, false, 0.05), V(9e6, false, 0.30)) > 0);
        Assert.Equal(50, OutfitScore.Gain(V(0, false, 0.4), V(0, false, 0.2)), 9);

        // the same from the fight: a sheet with less health and no heal loses the pack her full one wins, and ranks under it
        var her = RatingFixtures.Synthetic();
        GroupMember[] pack = [Member(2, 5, 4, 20)];
        var strong = OutfitScore.Fast(her, pack, FightStart.Full(her, 0));
        var frail = her with { HealthMax = 40, Heal = default };
        var weak = OutfitScore.Fast(frail, pack, FightStart.Full(frail, 0));
        output.WriteLine($"full health {strong.Why}; 40 health {weak.Why}");
        Assert.True(strong.Survives && !weak.Survives, $"{strong} against {weak}");
        Assert.True(OutfitScore.Compare(strong, weak) > 0);
    }

    // the world table's ids (ace_world.spell): Major War Magic Aptitude, Major Life Magic Aptitude, Major Endurance, Major Focus
    private const uint MajorWar = 2534, MajorLife = 2520, MajorEndurance = 2573, MajorFocus = 2574;
    private const uint ArmourType = 0x2, HeadWear = 0x1, Head = 0x4000;

    private static readonly Dictionary<uint, string> Names = new() { [MajorWar] = "Major War Magic Aptitude", [MajorLife] = "Major Life Magic Aptitude", [MajorEndurance] = "Major Endurance", [MajorFocus] = "Major Focus" };

    private static Appraisal Appraised(uint guid, params uint[] spells) => new(
        new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.FloatStatsTable | IdentifyResponseFlags.SpellBook,
            true,
            new Dictionary<uint, int> { [28] = 200, [5] = 40, [107] = 1_000, [108] = 1_000, [109] = 100 }.ToImmutableDictionary(),
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty,
            new Dictionary<uint, double> { [13] = 1.0, [14] = 1.0, [15] = 1.0 }.ToImmutableDictionary(),
            ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty,
            [.. spells],
            null, null, null, null, null, null, null, null),
        1,
        0);

    private sealed class Skills : IGearSkills
    {
        public int Level => 60;

        public int AdvancementClass(uint skill) => 2;

        public int? Current(uint skill) => 300;

        public int? Base(uint skill) => null;

        public int? VitalMax(uint vital) => 300;
    }

    /// <summary>
    /// A stand-in for <see cref="OutfitSheet.With"/> (proved in <c>OutfitSheetTests</c>): the synthetic sheet with each lit cantrip's figure added, Focus and Willpower reaching the magic skills by (Focus + Self) / 4 and Endurance her
    /// health by half.
    /// </summary>
    private static HerSheet SheetOf(IReadOnlyList<WornPiece> outfit)
    {
        var lines = outfit.SelectMany(p => p.Appraisal!.Spells).Select(CantripRows.Of).OfType<CantripRow>().GroupBy(r => (r.Mod.Type, r.Mod.Key)).ToDictionary(g => g.Key, g => g.Max(r => r.Mod.Value));
        double At(uint type, uint key) => lines.GetValueOrDefault((type, key));
        var school = (At(0x9001, MageTemplate.Focus) + At(0x9001, MageTemplate.Self)) / 4;
        var her = RatingFixtures.Synthetic();
        return Rebuilt(her with
        {
            WarMagic = her.WarMagic + (uint)(At(0x9010, MageTemplate.WarMagic) + school),
            LifeMagic = her.LifeMagic + (uint)(At(0x9010, MageTemplate.LifeMagic) + school),
            HealthMax = her.HealthMax + (uint)(At(0x9001, MageTemplate.Endurance) / 2),
        });
    }

    private static GearContext Context(GearJudgeMode mode)
    {
        var context = new SelfEquipJudge([], 0x10, id => Names.GetValueOrDefault(id), [0x4]).WithWear(Terms()).Context(new Skills());
        return mode == GearJudgeMode.Off ? context : context with { Outfit = new OutfitTerms(mode, "synthetic", (outfit, _) => SheetOf(outfit), her => Fast(her, 1)) };
    }

    private static WearTerms Terms()
    {
        var ladder = LadderLoader.WarMage;
        return new WearTerms(ladder.WearScore, new CasterTerms(ladder.CasterScore, new CasterBolt("Flame Bolt VI", 30, 250), CasterAuras.None), 171, null, ArmourLines.None) { Capacity = 17_250 };
    }

    [Fact]
    public void With_the_option_on_no_family_order_decides()
    {
        // the owner's family order puts one Major Focus over Majors on War, Life and Endurance together (WearScore.GreatPriority); the outfit score asks what each is worth on the ground
        var focus = new WornPiece(0x80000501, "Cap", ArmourType, HeadWear, Head, Appraised(0x80000501, MajorFocus));
        var three = new GearCandidate(0x80000502, "Helm", ArmourType, HeadWear, Head, 300, Appraised(0x80000502, MajorWar, MajorLife, MajorEndurance));
        var before = WearScore.Judge(three, [focus], Context(GearJudgeMode.Off), Terms());
        Assert.True(before.Kind == SelfEquipKind.None && before.Why.Contains("it would put out Major Focus", StringComparison.Ordinal), before.Why);

        var on = WearScore.Judge(three, [focus], Context(GearJudgeMode.On), Terms());
        output.WriteLine(on.Why);
        Assert.True(on.Kind == SelfEquipKind.Review, on.Why); // a swap the score wins is a review: the gear keep decides it, else the next visit's review
        Assert.DoesNotContain("great cantrips first", on.Why, StringComparison.Ordinal);
        Assert.Equal(["outfit", "burden"], on.Parts.Select(p => p.Name));
        Assert.True(on.Gain > 0);

        var set = WearScore.JudgeSet([three], [focus], Context(GearJudgeMode.On), Terms());
        Assert.True(set.Better, set.Why);
        Assert.False(WearScore.JudgeSet([three], [focus], Context(GearJudgeMode.Off), Terms()).Better);

        // report: the old verdict is acted on, the score's is written beside it
        var report = WearScore.Judge(three, [focus], Context(GearJudgeMode.Report), Terms());
        Assert.Equal(SelfEquipKind.None, report.Kind);
        Assert.Contains("outfit score (report): would keep for the review", report.Why, StringComparison.Ordinal);
        var reportSet = WearScore.JudgeSet([three], [focus], Context(GearJudgeMode.Report), Terms());
        Assert.False(reportSet.Better);
        Assert.Contains("outfit score (report): would put it on", reportSet.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void In_a_free_slot_any_gain_is_worn_and_none_is_not()
    {
        var helm = new GearCandidate(0x80000503, "Helm", ArmourType, HeadWear, Head, 300, Appraised(0x80000503, MajorWar));
        Assert.Equal(SelfEquipKind.Wear, WearScore.Judge(helm, [], Context(GearJudgeMode.On), Terms()).Kind);
        var plain = new GearCandidate(0x80000504, "Helm", ArmourType, HeadWear, Head, 300, Appraised(0x80000504));
        Assert.Equal(SelfEquipKind.None, WearScore.Judge(plain, [], Context(GearJudgeMode.On), Terms()).Kind); // the stand-in sheet reads no armour: no gain
    }

    [Fact]
    public void The_all_around_verdict_survives_only_on_every_ground_and_counts_each_grounds_change_alike()
    {
        OutfitVerdict V(double xp, bool survives = true, double death = 0) => new(xp, survives, death, "the test's");
        var worn = OutfitScore.AllAround([("a", V(10e6)), ("b", V(40e6))]);
        Assert.Equal(20e6, worn.XpPerHour, 3); // the geometric mean
        Assert.True(worn.Survives);

        // +10% on the poor ground counts as much as +10% on the rich one: a plain mean would favour the rich ground's
        var onA = OutfitScore.AllAround([("a", V(11e6)), ("b", V(40e6))]);
        var onB = OutfitScore.AllAround([("a", V(10e6)), ("b", V(44e6))]);
        Assert.Equal(OutfitScore.Gain(worn, onA), OutfitScore.Gain(worn, onB), 9);
        Assert.Equal((Math.Sqrt(1.1) - 1) * 100, OutfitScore.Gain(worn, onA), 9);

        // a ground she does not survive fails the whole: the floor first, the worst death figure
        var faster = OutfitScore.AllAround([("a", V(30e6, false, 0.02)), ("b", V(60e6))]);
        Assert.False(faster.Survives);
        Assert.Equal(0.02, faster.Death);
        Assert.True(OutfitScore.Compare(worn, faster) > 0);
        Assert.Contains("all-around over 2 ground(s)", faster.Why, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => OutfitScore.AllAround([]));

        // the health key reads the all-around verdict too: the sum of each ground's health lost a fight, n/a where a ground has none (Dora's report run, 2026-12-08 01:01:15 UTC, logged n/a on every all-around outfit)
        OutfitVerdict H(double health) => V(10e6) with { HealthLost = health };
        Assert.Equal(30, OutfitScore.AllAround([("a", H(10)), ("b", H(20))]).HealthLost);
        Assert.True(double.IsNaN(OutfitScore.AllAround([("a", H(10)), ("b", V(10e6))]).HealthLost));
        var tie = new OutfitHealthTie(0.1);
        Assert.True(OutfitScore.Compare(OutfitScore.AllAround([("a", H(5)), ("b", H(20))]), OutfitScore.AllAround([("a", H(10)), ("b", H(20))]), tie) > 0);
    }

    [Fact]
    public void The_options_read_off_report_and_on_and_name_a_judge_without_the_one_it_needs()
    {
        static Lifestone.Client.Session.Autopilot.AutopilotOptions Read(params string[] args) => Lifestone.Client.Session.Autopilot.AutopilotOptions.FromArguments(Lifestone.Client.Options.CommandLineArgument.ParseAll(args));
        var byDefault = Read(); // Dora's report and acting proof flipped the score and the search on; the keep reports
        Assert.Equal((GearJudgeMode.On, GearJudgeMode.On, GearJudgeMode.Report, GearJudgeMode.Off), (byDefault.OutfitScore, byDefault.OutfitSearch, byDefault.GearKeep, byDefault.OutfitOutdoor));
        var none = Read("--outfit-score=off", "--outfit-search=off", "--gear-keep=off");
        Assert.Equal((GearJudgeMode.Off, GearJudgeMode.Off, GearJudgeMode.Off), (none.OutfitScore, none.OutfitSearch, none.GearKeep));
        Assert.Empty(none.GearJudgeLines());

        var all = Read("--outfit-score=report", "--outfit-search=on", "--gear-keep=report");
        Assert.Equal((GearJudgeMode.Report, GearJudgeMode.On, GearJudgeMode.Report), (all.OutfitScore, all.OutfitSearch, all.GearKeep));
        var lines = all.GearJudgeLines();
        Assert.Contains(lines, l => l.Contains("the outfit search is on", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("the gear keep is report (--gear-keep)", StringComparison.Ordinal));
        Assert.Contains(Read("--outfit-search=off", "--gear-keep=on").GearJudgeLines(), l => l.StartsWith("TODO(gear-keep-needs-search)", StringComparison.Ordinal));
        Assert.Contains(Read("--outfit-outdoor=report").GearJudgeLines(), l => l.Contains("the all-around outfit is report (--outfit-outdoor)", StringComparison.Ordinal));
        Assert.Contains(Read("--outfit-score=off", "--outfit-outdoor=on").GearJudgeLines(), l => l.StartsWith("TODO(outfit-outdoor-needs-score)", StringComparison.Ordinal));

        // the re-check in the field: off by default (a new rule of play), read off, report or on, and it needs the search on
        Assert.Equal(GearJudgeMode.Off, byDefault.OutfitField);
        Assert.DoesNotContain(byDefault.GearJudgeLines(), l => l.Contains("--outfit-field", StringComparison.Ordinal));
        Assert.Contains(Read("--outfit-field=report").GearJudgeLines(), l => l.StartsWith("gear: the re-check in the field is report (--outfit-field)", StringComparison.Ordinal));
        Assert.Equal(GearJudgeMode.On, Read("--outfit-field=on").OutfitField);
        Assert.Contains(Read("--outfit-search=report", "--outfit-field=on").GearJudgeLines(), l => l.StartsWith("TODO(outfit-field-needs-search)", StringComparison.Ordinal));
        Assert.Contains(Read("--outfit-field=soon").Errors, e => e.Contains("--outfit-field: 'soon' is not off, report or on", StringComparison.Ordinal));
        var desk = OutfitScoreDesk.For(new Lifestone.Client.Session.Contracts.GameState());
        desk.Arm(GearJudgeMode.On, Lifestone.Client.Diagnostics.NullLogSink.Instance, () => 0, search: GearJudgeMode.Report, field: GearJudgeMode.On);
        Assert.Equal(GearJudgeMode.Off, desk.FieldMode); // the search in report plans nothing she acts on, so the field reads off
        desk.Arm(GearJudgeMode.On, Lifestone.Client.Diagnostics.NullLogSink.Instance, () => 0, search: GearJudgeMode.On, field: GearJudgeMode.Report);
        Assert.Equal(GearJudgeMode.Report, desk.FieldMode);

        var bad = Read("--outfit-score=maybe"); // a bad value keeps the default and fails the run by its error
        Assert.Equal(GearJudgeMode.On, bad.OutfitScore);
        Assert.Contains(bad.Errors, e => e.Contains("--outfit-score: 'maybe' is not off, report or on", StringComparison.Ordinal));

        // the armour key is a new rule of play: off by default, and it needs the search
        Assert.Equal(GearJudgeMode.Off, byDefault.OutfitArmour);
        Assert.DoesNotContain(byDefault.GearJudgeLines(), l => l.Contains("--outfit-armour", StringComparison.Ordinal));
        Assert.Equal(GearJudgeMode.Report, Read("--outfit-armour=report").OutfitArmour);
        Assert.Contains(Read("--outfit-armour=on").GearJudgeLines(), l => l.StartsWith("gear: the outfit armour key is on (--outfit-armour)", StringComparison.Ordinal));
        Assert.Contains(Read("--outfit-search=off", "--outfit-armour=report").GearJudgeLines(), l => l.StartsWith("TODO(outfit-armour-needs-search)", StringComparison.Ordinal));
        Assert.Contains(Read("--outfit-armour=maybe").Errors, e => e.Contains("--outfit-armour: 'maybe' is not off, report or on", StringComparison.Ordinal));
    }

    /// <summary>A verdict of this test's own: the rate, the floor and the health lost a fight are the case's, no game fact.</summary>
    private static OutfitVerdict V(double xp, bool survives, double healthLost) => new(xp, survives, survives ? 0 : 0.5, "the test's") { HealthLost = healthLost };

    public static TheoryData<string, OutfitVerdict, OutfitVerdict, int, double, int, double> HealthKeyCases => new()
    {
        // case, worn, outfit, Compare(outfit, worn) and Gain(worn, outfit) with the key, then without it; the margin is 0.1% of the hour and the cut 5%
        { "a tie on the hour with 10% less damage wins", V(1000, true, 100), V(1000, true, 90), 1, 10, 0, 0 },
        { "within the margin, a hair under on the hour", V(1000, true, 100), V(999.5, true, 80), 1, 20, -1, -0.05 },
        { "more damage on a tie loses", V(1000, true, 80), V(1000, true, 100), -1, -20, 0, 0 },
        { "a cut under the threshold is no gain", V(1000, true, 100), V(1000, true, 96), 0, 0, 0, 0 },
        { "outside the margin the hour decides", V(1000, true, 100), V(1010, true, 200), 1, 1, 1, 1 },
        { "the floor first: survives over less damage", V(1000, false, 10), V(500, true, 500), 1, 100, 1, 100 },
        { "the floor first: no damage cut saves a death", V(500, true, 500), V(1000, false, 10), -1, -100, -1, -100 },
        { "an unread figure decides nothing", V(1000, true, double.NaN), V(1000, true, 10), 0, 0, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(HealthKeyCases))]
    public void The_health_key_breaks_a_tie_on_the_hour_and_nothing_else(string name, OutfitVerdict worn, OutfitVerdict outfit, int withKey, double gainWith, int without, double gainWithout)
    {
        var tie = new OutfitHealthTie(0.1);
        Assert.True(withKey == Math.Sign(OutfitScore.Compare(outfit, worn, tie)), name);
        Assert.True(-withKey == Math.Sign(OutfitScore.Compare(worn, outfit, tie)), name + ": the order is symmetric");
        Assert.Equal(gainWith, OutfitScore.Gain(worn, outfit, tie), 6);
        Assert.True(without == Math.Sign(OutfitScore.Compare(outfit, worn)), name + ": off");
        Assert.Equal(gainWithout, OutfitScore.Gain(worn, outfit), 6);
        Assert.Equal(gainWith != gainWithout, OutfitScore.ByHealth(worn, outfit, tie));
        Assert.False(OutfitScore.ByHealth(worn, outfit, null));
    }

    [Fact]
    public void Fast_and_the_exact_scores_pack_judgment_agree_on_whether_she_survives()
    {
        // the exact score's floor is the spot ranking's judgment of a pack (SpotRanking.Judge, at the pull's lines or after the spot's idle seconds a kill, RatedSpotHer's numbers); the fast score's floor must be the same
        // one on the same sheet and pack. Sheets from short of mana to deep with a quick regeneration, packs of one to four tuskers, no idle and long enough to fill her bars
        var bar = GroundPickRule.DeathBar;
        var seen = new HashSet<bool>();
        foreach (var (mana, health) in new[] { (400u, 200u), (900u, 600u), (5000u, 1500u) })
        {
            var her = Rebuilt(RatingFixtures.Synthetic()) with { ManaMax = mana, HealthMax = health, ManaRegen = 20 };
            var spotHer = RatedSpotHer.Of(her, new RatedBody(her.Name, her.Level), [Tusker.Wcid], NoTimes, NoPaces, new HerTables(_ => null), bar);
            foreach (var count in new[] { 1, 2, 3, 4 })
            {
                foreach (var idle in new[] { 0.0, 600.0 })
                {
                    uint[] wcids = [.. Enumerable.Repeat(Tusker.Wcid, count)];
                    var exact = idle >= 1 ? spotHer.PackDeathAfterIdle!(Lifestone.Client.Session.Grounds.Maps.SpotRanking.PackKey(wcids), idle) <= bar : Lifestone.Client.Session.Grounds.Maps.SpotRanking.Survives(wcids, spotHer);
                    var fast = OutfitScore.Fast(her, Pack(count) with { IdleSeconds = idle }, NoTimes, NoPaces);
                    output.WriteLine($"mana {mana} health {health}, {count} at once, idle {idle}: exact survives {exact}, fast {fast.Why}");
                    Assert.True(exact == fast.Survives, $"mana {mana} health {health}, {count} at once, idle {idle}: the exact score's judgment {exact}, the fast score {fast.Why}");
                    seen.Add(exact);
                }
            }
        }

        Assert.Equal(2, seen.Count); // packs she survives and packs she does not, so the agreement is asked of both
    }
}

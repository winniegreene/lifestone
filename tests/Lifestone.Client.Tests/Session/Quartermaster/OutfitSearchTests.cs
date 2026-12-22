using System.Collections.Immutable;
using System.Diagnostics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Rating;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// The whole-outfit search (<see cref="OutfitSearch"/>; docs/rating.md, "The outfit search"). Table tests that draw nothing: a stand-in sheet (the synthetic sheet of the rating's tests with each lit line's extract value added, no
/// number of it a game fact) and stand-in grounds whose pack hits by her armour (melee) or by her cold resistance (a caster), scored by the real fast score (<see cref="OutfitScore.Fast(HerSheet, ReadOnlySpan{GroupMember}, FightStart)"/>).
/// The spell ids and values are the world table's extract (<see cref="AceCantripStatMods"/>); the coverage bits are ACE's <c>CoverageMask</c>, the slots its <c>EquipMask</c>.
/// </summary>
public sealed class OutfitSearchTests(ITestOutputHelper output)
{
    internal const uint MajorWar = 2534, MajorLife = 2520, MinorWar = 2569, MajorEndurance = 2573, MajorFocus = 2574, MajorFrostWard = 2612;
    internal const uint MajorStrength = 2576, MajorWillpower = 2577, MajorCoordination = 2572, MajorQuickness = 2575;
    internal const uint ArmourType = 0x2, JewelleryType = 0x8;
    internal const uint Legs = 0x300, Coat = 0x3C00, Head = 0x4000, Feet = 0x10000;
    internal const uint RobeMask = 0x17F00; // the Pathwarden Robe's ClothingPriority (the sprint's log: "ClothingPriority 0x17F00")
    internal const uint Neck = 0x8000, Fingers = 0xC0000; // EquipMask
    private const int HerLore = 209;

    /// <summary>The Armored Tusker (weenie 11540): the stand-in packs wear its name only.</summary>
    private static readonly CreatureCapabilities Tusker = Bestiary.Find(11540)!;

    internal sealed class Skills : IGearSkills
    {
        public int Level => 53;

        public int AdvancementClass(uint skill) => skill is MageTemplate.WarMagic or MageTemplate.LifeMagic ? 3 : 2;

        public int? Current(uint skill) => skill == MageTemplate.ArcaneLore ? HerLore : 300;

        public int? Base(uint skill) => null;

        public int? VitalMax(uint vital) => 300;
    }

    internal static Appraisal Appraised(uint guid, int armour, int difficulty, params uint[] spells)
    {
        var ints = new Dictionary<uint, int> { [28] = armour, [5] = 40, [107] = 1_000, [108] = 1_000 };
        if (difficulty > 0)
        {
            ints[AppraisalIds.ArcaneLore] = difficulty;
        }

        return new(
            new IdentifyResponseMsg(
                guid,
                IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.FloatStatsTable | IdentifyResponseFlags.SpellBook,
                true,
                ints.ToImmutableDictionary(),
                ImmutableDictionary<uint, long>.Empty,
                ImmutableDictionary<uint, bool>.Empty,
                new Dictionary<uint, double> { [13] = 1.0, [14] = 1.0, [15] = 1.0, [16] = 1.0, [17] = 1.0, [18] = 1.0, [19] = 1.0 }.ToImmutableDictionary(),
                ImmutableDictionary<uint, string>.Empty,
                ImmutableDictionary<uint, uint>.Empty,
                [.. spells],
                null, null, null, null, null, null, null, null),
            1,
            0);
    }

    private static uint _next = 0x80009000;

    internal static OwnedArmour Armour(string name, uint coverage, int armour, ArmourPlace place = ArmourPlace.Pack, int difficulty = 0, params uint[] spells)
    {
        var guid = ++_next;
        return new OwnedArmour(new GearCandidate(guid, name, ArmourType, coverage, coverage, 40, Appraised(guid, armour, difficulty, spells)), place, place == ArmourPlace.Koji ? (int)(guid & 0xFF) : 0);
    }

    internal static OwnedArmour Jewel(string name, uint slots, ArmourPlace place = ArmourPlace.Pack, int difficulty = 0, params uint[] spells)
    {
        var guid = ++_next;
        return new OwnedArmour(new GearCandidate(guid, name, JewelleryType, slots, 0, 10, Appraised(guid, 0, difficulty, spells)), place, place == ArmourPlace.Koji ? (int)(guid & 0xFF) : 0);
    }

    internal static WornPiece AsWorn(OwnedArmour p, uint location) => new(p.Guid, p.Piece.Name, p.Piece.ItemType, location, p.Piece.Coverage, p.Piece.Appraisal);

    internal static OwnedArmour Robe() => Armour("Pathwarden Robe", RobeMask, 50, ArmourPlace.Worn);

    /// <summary>
    /// The stand-in sheet: the synthetic sheet with the top value of each line lit at <paramref name="lore"/> (her 209 when null) added: War Magic by its aptitude, her heal's cast chance by Life Magic's (against a heal of power 300), health by half her Endurance, her cold resistance by a
    /// Frost Ward's multiplier. Her armour is the mean over the seven outer parts of the armour levels on each, kept in <see cref="HerSheet.BodyArmour"/> for the melee pack.
    /// </summary>
    internal static HerSheet SheetOf(IReadOnlyList<WornPiece> outfit, int? lore)
    {
        var at = lore ?? HerLore;
        var top = new Dictionary<(uint, uint), double>();
        foreach (var p in outfit.Where(p => (p.Appraisal!.Int(AppraisalIds.ArcaneLore) ?? 0) <= at))
        {
            foreach (var id in p.Appraisal!.Spells)
            {
                if (AceCantripStatMods.Of(id) is { } m)
                {
                    var key = (m.Type, m.Key);
                    top[key] = (m.Type & EnchantmentRules.Multiplicative) != 0 ? Math.Min(top.GetValueOrDefault(key, 1), m.Value) : Math.Max(top.GetValueOrDefault(key), m.Value);
                }
            }
        }

        double Line(uint type, uint key) => top.GetValueOrDefault((type, key));
        uint[] parts = [0x100, 0x200, 0x400, 0x800, 0x1000, 0x2000, 0x4000, 0x10000];
        var armour = parts.Average(part => outfit.Where(p => (p.Coverage & part) != 0).Sum(p => p.Appraisal!.Int(28) ?? 0));
        var her = RatingFixtures.Synthetic();
        var cold = RatingElements.IndexOf("cold");
        return her with
        {
            WarMagic = her.WarMagic + (uint)Line(0x9010, MageTemplate.WarMagic),
            LifeMagic = her.LifeMagic + (uint)Line(0x9010, MageTemplate.LifeMagic),
            HealthMax = 1500 + (uint)(Line(0x9001, MageTemplate.Endurance) / 2),
            ManaMax = 5000,
            BodyArmour = armour,
            Resistance = her.Resistance.SetItem(cold, 0.5 * top.GetValueOrDefault((0x5008u, 68u), 1)),
            Bolts = [.. her.Bolts.Select(b => b with { CastChance = 1 })],
            Heal = her.Heal with { CastChance = GearCasts.Chance(her.LifeMagic + (uint)Line(0x9010, MageTemplate.LifeMagic), 300) },
        };
    }

    /// <summary>So many of a stand-in kind: each dies in <paramref name="killSeconds"/> and does <paramref name="perSecond"/> to her in hits of <paramref name="hit"/> (as <c>OutfitScoreTests</c>' member).</summary>
    private static GroupMember Member(int count, double killSeconds, double perSecond, double hit)
    {
        var bolt = new BoltRating(default, false, 1, 1, 50, 0, killSeconds / 3, killSeconds, 20, 1000);
        var side = new HitSide(perSecond, hit > 0 ? perSecond / hit : 0, hit, hit * hit, hit);
        return new GroupMember(Tusker, count, new KindRating(Tusker.Wcid, 100, bolt, 1, null), new Incoming(Tusker.Wcid, side, default, hit, 0x4, null, 18, true, null));
    }

    /// <summary>A melee ground: three of a kind whose hits fall with her armour; her War Magic shortens each kill.</summary>
    internal static OutfitVerdict Melee(HerSheet her) => Ground(her, 60 * 100 / (100 + her.BodyArmour));

    /// <summary>A caster ground: three of a kind whose cold bolts scale with her cold resistance.</summary>
    internal static OutfitVerdict Caster(HerSheet her) => Ground(her, 120 * her.Resistance[RatingElements.IndexOf("cold")]);

    private static OutfitVerdict Ground(HerSheet her, double hit) => OutfitScore.Fast(her, [Member(3, 6.0 * 300 / her.WarMagic, hit / 2, hit)], FightStart.Full(her, 0));

    internal static WearTerms Terms()
    {
        var ladder = LadderLoader.WarMage;
        return new WearTerms(ladder.WearScore, new CasterTerms(ladder.CasterScore, new CasterBolt("Flame Bolt VI", 30, 250), CasterAuras.None), 171, null, ArmourLines.None) { Capacity = 17_250 };
    }

    internal static GearContext Context(Func<uint, bool>? pinned = null) => new SelfEquipJudge([], 0x10, _ => null, [0x4]).WithWear(Terms()).Context(new Skills()) with { Pinned = pinned };

    internal static OutfitProfile Profile(string name, Func<HerSheet, OutfitVerdict> fast, int? lore = null) =>
        new(name, name == "caster" ? "caster" : "melee", name == "caster" ? "the Caster Grounds" : "the Melee Grounds", new OutfitTerms(GearJudgeMode.On, name, SheetOf, fast), lore);

    private OutfitSearchResult Search(IReadOnlyList<OwnedArmour> owned, IReadOnlyList<OutfitProfile>? profiles = null, GearContext? context = null, GearJudgeMode armour = GearJudgeMode.Off)
    {
        var worn = owned.Where(p => p.Place == ArmourPlace.Worn).Select(p => AsWorn(p, p.Piece.ValidLocations)).ToList();
        var job = OutfitSearch.Prepare(owned, worn, context ?? Context(), Terms(), profiles ?? [Profile("now", Melee)], TimeProvider.System, armour);
        job.RunExact();
        var result = job.Finish(report: false);
        foreach (var line in result.Lines)
        {
            output.WriteLine(line);
        }

        return result;
    }

    private static string[] Names(OutfitCandidate c) => [.. c.Pieces.Select(p => p.Piece.Name).Order(StringComparer.Ordinal)];

    /// <summary>A full suit to take the robe's place: a coat, leggings, a helm and boots of <paramref name="armour"/>, the coat casting <paramref name="spells"/>.</summary>
    private static List<OwnedArmour> Suit(string name, int armour, params uint[] spells) =>
        [Armour(name + " Coat", Coat, armour, spells: spells), Armour(name + " Leggings", Legs, armour), Armour(name + " Helm", Head, armour), Armour(name + " Boots", Feet, armour)];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_worker_can_finish_the_frozen_plan_and_report(bool report)
    {
        var owned = Suit("Trial", 150);
        var expected = Search(owned);
        var search = OutfitSearch.Begin(owned, [], Context(), Terms(), [Profile("now", Melee)], null);
        owned.Clear();
        var result = await Task.Run(() => search.RunAndPick(report)).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(expected.Plan.Kind, result.Plan.Kind);
        Assert.Equal(expected.Profiles[0].Pick!.Key, result.Profiles[0].Pick!.Key);
        Assert.Contains(report ? "would choose" : "chose", result.Lines[0], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(21414411, 21414499, 23, 23, true)]
    [InlineData(21419784, 21480981, 23, 22, true)]
    [InlineData(21000000, 22000000, 23, 23, false)]
    [InlineData(21000000, 21000100, 23, 20, false)]
    public void OutfitPayback_counts_only_extra_work(double before, double after, double oldLoss, double newLoss, bool wait)
    {
        var worn = new OutfitVerdict(before, true, 0, "") { HealthLost = oldLoss };
        var pick = new OutfitVerdict(after, true, 0, "") { HealthLost = newLoss };
        Assert.Equal(wait, OutfitPayback.Wait(worn, pick, 8, 3000, out _));
        Assert.False(OutfitPayback.Wait(worn, pick, 0, 3000, out _));
        Assert.False(OutfitPayback.Wait(worn with { Survives = false }, pick, 8, 3000, out _));
        Assert.False(OutfitPayback.Wait(worn with { Death = 0.005 }, pick, 8, 3000, out _));
    }

    [Fact]
    public void OutfitPayback_preserves_the_search_and_rechecks_at_refresh()
    {
        var robe = Robe();
        var search = Search([robe, .. Suit("Plate", 200, MajorWar)]);
        Assert.Equal(ArmourSetKind.Wear, search.Plan.Kind);
        var run = search.Profiles[0];
        run.Worn.Exact = new OutfitVerdict(21414411, true, 0, "");
        run.Pick!.Exact = new OutfitVerdict(21414499, true, 0, "");
        var ledger = new ArmourBuffLedger();
        ledger.Record(robe.Guid, "Impenetrability", 123, 0, 1800);
        var later = OutfitPayback.Check(search, ledger, 10, 0, output.WriteLine, out var retry);
        Assert.Equal(ArmourSetKind.Keep, later.Plan.Kind);
        Assert.Equal(1680d, retry);
        Assert.Same(search.Profiles, later.Profiles);
        Assert.Same(search, OutfitPayback.Check(search, ledger, retry!.Value, 0, output.WriteLine, out _));
        foreach (var piece in search.Plan.Pieces)
        {
            ledger.Record(piece.Guid, "Impenetrability", 123, 0, 1800);
        }

        Assert.Same(search, OutfitPayback.Check(search, ledger, 10, null, output.WriteLine, out _));
        var mark = new OutfitField { RecheckAt = 1680 };
        Assert.True(mark.Mark(100, "new item"));
        Assert.Equal(0, mark.RecheckAt);
    }

    [Fact]
    public void Shuffled_pool_gives_the_same_outfit()
    {
        List<OwnedArmour> owned = [Robe(), .. Suit("Plate", 200, MajorWar), .. Suit("Leather", 120, MajorLife), Jewel("War Ring", Fingers, spells: MajorWar), Jewel("Life Ring", Fingers, spells: MajorLife), Jewel("Focus Necklace", Neck, spells: MajorFocus)];
        var first = Search(owned);
        var random = new Random(20261207); // a fixed seed: the same orders every run
        for (var i = 0; i < 6; i++)
        {
            var shuffled = owned.OrderBy(_ => random.Next()).ToList();
            var again = Search(shuffled);
            Assert.Equal(OutfitSearch.KeyOf(first.Profiles[0].Pick!.Pieces), OutfitSearch.KeyOf(again.Profiles[0].Pick!.Pieces));
            Assert.Equal(first.Plan.Why, again.Plan.Why);
        }
    }

    [Fact]
    public void A_dominated_piece_leaves_and_a_worn_or_pinned_one_never_does()
    {
        var both = Jewel("War and Life Necklace", Neck, spells: [MajorWar, MajorLife]);
        var warOnly = Jewel("War Necklace", Neck, spells: MajorWar);
        var wornWar = Jewel("Worn War Necklace", Neck, ArmourPlace.Worn, spells: MajorWar);
        var pinnedWar = Jewel("Pinned War Necklace", Neck, spells: MajorWar);
        var ringA = Jewel("Ring A", Fingers, spells: MajorWar);
        var ringB = Jewel("Ring B", Fingers, spells: MajorWar);
        var ringMinor = Jewel("Minor Ring", Fingers, spells: MinorWar);
        var pool = OutfitSearch.Pool([both, warOnly, wornWar, pinnedWar, ringA, ringB, ringMinor], Context(g => g == pinnedWar.Guid), out var refused, out var dominated, out _);
        var kept = pool.Select(p => p.Piece.Name).ToHashSet();
        Assert.Equal(0, refused);
        Assert.DoesNotContain(warOnly.Piece.Name, kept); // one other dominates a necklace: it goes
        Assert.Contains(wornWar.Piece.Name, kept);
        Assert.Contains(pinnedWar.Piece.Name, kept);
        Assert.DoesNotContain(ringMinor.Piece.Name, kept); // two Major rings dominate the Minor one: a pair of fingers holds both
        Assert.Contains(ringB.Piece.Name, kept); // its twin of lower guid dominates it, but one is not two: a second finger wants it
        Assert.Contains(ringA.Piece.Name, kept);
        Assert.Equal(2, dominated);
    }

    [Fact]
    public void Two_rings_of_one_line_count_once()
    {
        // the server keeps one layer of a line (GetEnchantments_TopLayer, EnchantmentManager.cs:123-129 @95ef426d): a second Major War ring adds nothing, so the second finger takes the Life ring
        var warA = Jewel("War Ring A", Fingers, spells: MajorWar);
        var warB = Jewel("War Ring B", Fingers, spells: MajorWar);
        var life = Jewel("Life Ring", Fingers, spells: MajorLife);
        var result = Search([Robe(), warA, warB, life]);
        var rings = result.Plan.Jewellery.Select(p => p.Piece.Name).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(2, rings.Length);
        Assert.Contains("Life Ring", rings);
        Assert.Single(rings, r => r.StartsWith("War Ring", StringComparison.Ordinal));
    }

    [Fact]
    public void The_robe_stays_while_it_scores_best_and_goes_for_a_cover_that_beats_it()
    {
        var weak = Search([Robe(), .. Suit("Cloth", 10)]);
        Assert.Equal(ArmourSetKind.Keep, weak.Plan.Kind);
        Assert.Contains("Pathwarden Robe", Names(weak.Profiles[0].Pick!));

        var robe = Robe();
        var strong = Search([robe, .. Suit("Plate", 200, MajorWar)]);
        Assert.Equal(ArmourSetKind.Wear, strong.Plan.Kind);
        Assert.Equal(["Plate Boots", "Plate Coat", "Plate Helm", "Plate Leggings"], strong.Plan.Pieces.Select(p => p.Piece.Name).Order(StringComparer.Ordinal));
        Assert.Equal([robe.Guid], strong.Plan.TakeOff.Select(t => t.Guid));
        Assert.True(strong.Names(strong.Plan.Pieces[0].Piece) && !strong.Names(robe.Piece));
    }

    [Fact]
    public void A_set_that_ties_the_robe_on_the_hour_and_takes_less_damage_is_worn_only_with_the_armour_key_on()
    {
        // the sprint's defect: her hour is bound by the spawns, so every outfit earns the same and the robe stayed. The stand-in exact score is that bound, one rate for every sheet; the health lost a fight is the melee
        // ground's fast score, where the plate's armour halves each hit
        var exactAt = new OutfitVerdict(1000, true, 0, "the test's: an hour bound by the spawns");
        var profile = new OutfitProfile("now", "melee", "the Melee Grounds", new OutfitTerms(GearJudgeMode.On, "now", SheetOf, Melee) { Exact = _ => exactAt }, null);
        OutfitSearchResult Run(GearJudgeMode armour, out OwnedArmour robe)
        {
            robe = Robe();
            return Search([robe, .. Suit("Plate", 200)], [profile], armour: armour);
        }

        var off = Run(GearJudgeMode.Off, out _);
        var finalists = off.Profiles[0].Finalists;
        Assert.All(finalists, f => Assert.True(f.Score.Survives && f.Score.XpPerHour == 1000 && double.IsFinite(f.Score.HealthLost), $"[{string.Join(", ", f.Pieces)}] {f.Score}")); // a tie on the hour, the health carried from the fast score
        Assert.Contains(finalists, f => f.Pieces.All(p => p.Piece.Name.StartsWith("Plate", StringComparison.Ordinal)) && f.Score.HealthLost <= off.Profiles[0].Worn.Score.HealthLost * 0.95);
        Assert.Equal(ArmourSetKind.Keep, off.Plan.Kind);
        Assert.Contains(off.Lines, l => l.StartsWith("outfit: profile=now finalists (xp_h, survives, death, health lost a fight): ", StringComparison.Ordinal) && l.Contains("health_lost_a_fight=", StringComparison.Ordinal));
        Assert.DoesNotContain(off.Lines, l => l.StartsWith("outfit armour (report)", StringComparison.Ordinal));

        var report = Run(GearJudgeMode.Report, out _);
        Assert.Equal(ArmourSetKind.Keep, report.Plan.Kind);
        Assert.Contains("Pathwarden Robe", Names(report.Profiles[0].Pick!));
        var would = Assert.Single(report.Lines, l => l.StartsWith("outfit armour (report): profile=now ground=melee would choose [", StringComparison.Ordinal));
        Assert.Contains("Plate Coat", would, StringComparison.Ordinal);
        Assert.Contains("of the health she loses a fight: health lost a fight ", would, StringComparison.Ordinal);
        Assert.DoesNotContain(report.Profiles[0].Would!.Pick!.Pieces, p => p.Piece.Name == "Pathwarden Robe");

        var on = Run(GearJudgeMode.On, out var robeOn);
        Assert.Equal(ArmourSetKind.Wear, on.Plan.Kind);
        Assert.Equal(["Plate Boots", "Plate Coat", "Plate Helm", "Plate Leggings"], on.Plan.Pieces.Select(p => p.Piece.Name).Order(StringComparer.Ordinal));
        Assert.Equal([robeOn.Guid], on.Plan.TakeOff.Select(t => t.Guid));
        Assert.True(on.Profiles[0].Changes && on.Profiles[0].GainByHealth && on.Profiles[0].Gain >= OutfitHealthTie.Cut);
        Assert.Contains("of the health she loses a fight", on.Plan.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void No_part_she_covers_goes_bare()
    {
        var robe = Robe();
        var result = Search([robe, .. Suit("Plate", 200, MajorWar), Armour("Plate Coat Two", Coat, 250, spells: MajorLife), Armour("Short Leggings", 0x100, 300, spells: MajorEndurance), Armour("Hood", Head, 5)]);
        foreach (var run in result.Profiles)
        {
            foreach (var f in run.Finalists)
            {
                var covered = f.Pieces.Aggregate(0u, (m, p) => m | p.Piece.Coverage);
                Assert.True((covered & RobeMask) == RobeMask, $"[{string.Join(", ", f.Pieces)}] leaves 0x{RobeMask & ~covered:X} bare");
            }
        }
    }

    [Fact]
    public void An_outfit_that_leaves_a_part_bare_never_beats_the_robe()
    {
        // S2's run, fight-sim matchup 11540 --her Qwinnie --wear "wcid:48": a studded leather coat in the robe's place left her legs without an armour piece, and the Armored Tusker's mean hit went from 4.7 to 9.1. Here the
        // coat lights two Major lines the robe has none of, so a score alone could prefer it; no cover leaves a part she covers now bare, so it is never a candidate
        var robe = Robe();
        var coat = Armour("Studded Leather Coat", Coat, 300, spells: [MajorWar, MajorLife]);
        var result = Search([robe, coat]);
        Assert.Equal(ArmourSetKind.Keep, result.Plan.Kind);
        Assert.All(result.Profiles[0].Finalists, f => Assert.DoesNotContain(f.Pieces, p => p.Guid == coat.Guid));
        Assert.False(result.Names(coat.Piece));
    }

    [Fact]
    public void Field_salvage_releases_only_spare_loot_after_checking_next_ground_and_growth()
    {
        var robe = Robe();
        var growth = Jewel("Dark War Necklace", Neck, difficulty: 300, spells: MajorWar);
        var ward = Jewel("Frost Ward Ring", Fingers, spells: MajorFrostWard);
        var extra = Jewel("Plain Necklace", Neck);
        var distant = Jewel("Distant Necklace", Neck, difficulty: 400, spells: MajorWar);
        var pinned = Jewel("Pinned Necklace", Neck);
        OwnedArmour[] owned = [robe, growth, ward, extra, distant, pinned, Jewel("War Ring", Fingers, spells: MinorWar), Jewel("Life Ring", Fingers, spells: MajorLife)];
        var result = Search(owned, [Profile("now", Melee), Profile("next 1", Caster), Profile("reach", Melee, lore: 320)]);
        GearKeepPlan? Keep(OutfitSearchResult search, bool report = false) =>
            GearKeep.Build(search, owned, [AsWorn(robe, robe.Piece.ValidLocations)], Context(), p => p.Guid == pinned.Guid ? "pin" : null, [], report);
        var keep = Assert.IsType<GearKeepPlan>(Keep(result));
        Assert.Equal(GearKeepReason.NextGround, keep.Of(ward.Guid)!.Reason);
        Assert.Equal(GearKeepReason.Growth, keep.Of(growth.Guid)!.Reason);
        Assert.Equal([extra.Guid], keep.SalvageReleases(result, 320));
        Assert.Empty(Keep(result, report: true)!.SalvageReleases(result, 320));
        Assert.Null(Keep(result with { Made = false }));
    }

    [Fact]
    public void A_dark_piece_makes_a_lore_plan_and_is_not_worn_for_its_cantrips()
    {
        var dark = Jewel("Dark War Necklace", Neck, difficulty: 300, spells: MajorWar);
        var result = Search([Robe(), dark], [Profile("now", Melee), Profile("reach", Melee, lore: 320)]);
        Assert.DoesNotContain(result.Profiles[0].Pick!.Pieces, p => p.Guid == dark.Guid); // dark at her 209: its cantrip counts for nothing, and it has no armour
        Assert.Contains(result.Profiles[1].Pick!.Pieces, p => p.Guid == dark.Guid);
        Assert.Equal(ArmourSetKind.Lore, result.Plan.Kind);
        Assert.Equal(300, result.Plan.LoreWanted);
        Assert.Equal([dark.Guid], result.Plan.Dark.Select(d => d.Guid));
        Assert.True(result.Plan.LoreGain > 0);
        Assert.False(result.Names(dark.Piece)); // a lore plan wears nothing yet
        Assert.True(result.Plan.Holds(dark.Guid)); // and the piece is never banked or stored while it waits
    }

    [Fact]
    public void A_ward_is_in_the_caster_grounds_outfit_and_not_the_melee_grounds()
    {
        // two rings that gain on the melee ground fill both fingers there, so the ward does not take one on a tie
        var ward = Jewel("Frost Ward Ring", Fingers, spells: MajorFrostWard);
        var result = Search([Robe(), ward, Jewel("War Ring", Fingers, spells: MajorWar), Jewel("Life Ring", Fingers, spells: MajorLife)], [Profile("caster", Caster), Profile("melee", Melee)]);
        Assert.Contains(result.Profiles[0].Pick!.Pieces, p => p.Guid == ward.Guid);
        Assert.DoesNotContain(result.Profiles[1].Pick!.Pieces, p => p.Guid == ward.Guid);
        Assert.Equal("cold", AutopilotPlain.DamageOfWard(AceCantripStatMods.Of(MajorFrostWard)!.Value.Key));
    }

    [Fact]
    public void The_bound_is_logged_when_reached()
    {
        // five pieces of each of four shapes, each with a line no other of its shape has, so none dominates another: 5^4 = 625 covers with the robe's one
        uint[] lines = [MajorFocus, MajorEndurance, MajorStrength, MajorWillpower, MajorCoordination];
        var owned = new List<OwnedArmour> { Robe() };
        foreach (var (shape, name) in new[] { (Coat, "Coat"), (Legs, "Leggings"), (Head, "Helm"), (Feet, "Boots") })
        {
            owned.AddRange(lines.Select((l, i) => Armour($"{name} {i}", shape, 100, spells: l)));
        }

        var clock = Stopwatch.StartNew();
        var result = Search(owned);
        output.WriteLine($"{owned.Count} pieces: {clock.Elapsed.TotalMilliseconds:0} ms with the stand-in sheet, {result.Profiles[0].Sheets} sheets");
        Assert.True(result.Profiles[0].Bound);
        Assert.Equal(ArmourSetRule.MaxSets, result.Profiles[0].Covers);
        Assert.Contains(result.Lines, l => l.Contains("TODO(outfit-max-sets)", StringComparison.Ordinal));
        Assert.DoesNotContain(MajorQuickness, owned.SelectMany(p => p.Piece.Appraisal!.Spells)); // the bound is reached without the sixth line
    }

    [Fact]
    public void A_piece_the_plan_names_is_worn_and_one_it_does_not_name_is_not()
    {
        var named = Jewel("Named Ring", Fingers, spells: MajorWar);
        var other = Jewel("Other Ring", Fingers, spells: MajorLife);
        var left = new WornPiece(0x80009F01, "Left Ring", JewelleryType, 0x40000, 0, Appraised(0x80009F01, 0, 0, MinorWar));
        var right = new WornPiece(0x80009F02, "Right Ring", JewelleryType, 0x80000, 0, Appraised(0x80009F02, 0, 0, MinorWar));
        var judge = new SelfEquipJudge([], 0x10, _ => null, [0x4]).WithWear(Terms()).WithOutfitNamed(c => c.Guid == named.Guid || c.Guid == right.Guid);
        Assert.Equal(SelfEquipKind.Wear, judge.Judge(named.Piece, [], new Skills()).Kind);
        Assert.Equal(SelfEquipKind.None, judge.Judge(other.Piece, [], new Skills()).Kind);
        var replace = judge.Judge(named.Piece, [left, right], new Skills());
        Assert.Equal((SelfEquipKind.Replace, left.Guid, 0x40000u), (replace.Kind, replace.Replaces, replace.Location)); // the worn ring the plan does not name gives up its finger
        Assert.Equal(SelfEquipKind.Review, judge.WithOutfitNamed(c => true).Judge(named.Piece, [left, right], new Skills()).Kind); // both fingers hold rings it names
    }

    [Fact]
    public void With_the_option_off_the_set_rule_plans_as_before()
    {
        var log = new ListLog();
        var desk = OutfitScoreDesk.For(new GameState());
        desk.Arm(GearJudgeMode.On, log, () => 0);
        Assert.Equal(GearJudgeMode.Off, desk.SearchMode);
        desk.Arm(GearJudgeMode.Off, log, () => 0, GearJudgeMode.On);
        Assert.Equal(GearJudgeMode.Off, desk.SearchMode); // it needs the score: off, and logged by name
        Assert.Contains(log.Lines, l => l.Contains("TODO(outfit-search-needs-score)", StringComparison.Ordinal));
        desk.Arm(GearJudgeMode.Report, log, () => 0, GearJudgeMode.On);
        Assert.Equal(GearJudgeMode.On, desk.SearchMode);

        // the set rule's plan carries no jewellery and no ground: what holds, what is fetched and what the HUD says are as before
        var plan = new ArmourSetPlan(ArmourSetKind.Fetch, [Armour("Banked Coat", Coat, 100, ArmourPlace.Koji)], [], 5, "the test's");
        Assert.Empty(plan.Jewellery);
        Assert.Null(plan.Ground);
        Assert.Single(plan.At(ArmourPlace.Koji));
        Assert.Equal("A full set of cantrip armour beats her robe: took back 1 piece of it from " + BuffBotWire.Name + ".", AutopilotPlain.ArmourStory(new ArmourStoreEvent(ArmourStoreEventKind.FetchedFromBot, 1)));

        // the score, the search and the keep read on by default, and the search's start line says what it does
        static AutopilotOptions Read(params string[] args) => AutopilotOptions.FromArguments(Lifestone.Client.Options.CommandLineArgument.ParseAll(args));
        Assert.Equal(GearJudgeMode.On, Read().OutfitSearch);
        Assert.Equal(GearJudgeMode.On, Read().OutfitScore);
        Assert.Equal(GearJudgeMode.On, Read().GearKeep);
        Assert.Contains(Read("--outfit-score=on", "--outfit-search=report").GearJudgeLines(), l => l.Contains("the outfit search is report", StringComparison.Ordinal));
        Assert.Contains(Read("--outfit-score=off", "--outfit-search=on").GearJudgeLines(), l => l.Contains("TODO(outfit-search-needs-score)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_plan_with_banked_jewellery_fetches_it_and_names_the_piece_that_comes_back()
    {
        var banked = Jewel("Banked War Necklace", Neck, ArmourPlace.Koji, spells: MajorWar);
        var result = Search([Robe(), banked]);
        Assert.Equal(ArmourSetKind.Fetch, result.Plan.Kind);
        Assert.Equal([banked.Guid], result.Plan.At(ArmourPlace.Koji).Select(p => p.Guid));
        Assert.DoesNotContain(result.Plan.Pieces, p => p.Place != ArmourPlace.Worn); // the set swap wears armour alone; the necklace goes on by the single-piece pass
        var back = banked.Piece with { Guid = 0x80009E01 }; // a give-back makes a new guid
        Assert.True(result.Names(back));
    }

    [Fact]
    public void The_reach_lore_is_her_lore_plus_the_ranks_ten_levels_buy_under_the_ceiling()
    {
        // a table of this test's own: 100 experience a level, a five-rank lore list
        ulong[] levels = [0, 0, 100, 200, 300, 400, 500, 600, 700, 800, 900, 1000, 1100, 1200];
        uint[] list = [0, 100, 250, 450, 700, 1000];
        Assert.Equal(100 + 5, OutfitSearch.ReachLore(2, 0, 0, 100, 500, levels, list, out var why)); // 1,000 experience from level 2 to 12 buys every rank of the list
        output.WriteLine(why);
        Assert.Contains("TODO(outfit-reach-spend-share)", why, StringComparison.Ordinal);
        Assert.Equal(100 + 2, OutfitSearch.ReachLore(2, 0, 0, 100, 500, levels[..7], list, out _)); // a table that ends at level 6: 400 experience from level 2 buys two ranks (250)
        Assert.Equal(103, OutfitSearch.ReachLore(2, 0, 0, 100, 103, levels, list, out _)); // never over the ceiling
        Assert.Null(OutfitSearch.ReachLore(new PlayerQualities(), null, 100, 500, out _));

        // further ahead and at a share of the experience (the gear keep's horizon): the same lists, read by their own figures
        var ahead = OutfitSearch.ReachLore(2, 0, 0, 100, 500, levels, list, out _, ahead: 30);
        var shared = OutfitSearch.ReachLore(2, 0, 0, 100, 500, levels, list, out var sharedWhy, ahead: 30, share: 0.1);
        Assert.True(ahead >= 100 + 5 && shared < ahead && shared >= 100, $"{ahead} at all of it, {shared} at a tenth");
        Assert.Contains("that 10% of the", sharedWhy, StringComparison.Ordinal);
        Assert.DoesNotContain(OutfitSearch.ReachShareTodo, sharedWhy, StringComparison.Ordinal);
        Assert.Equal(100, OutfitSearch.ReachLore(2, 0, 0, 100, 500, levels, list, out _, ahead: 30, share: 0));
    }

    private sealed class ListLog : ILogSink
    {
        public List<string> Lines { get; } = [];

        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) => Lines.Add(message);
    }
    [Fact]
    public void An_empty_place_takes_a_lit_piece_on_a_tie_and_never_a_plain_one()
    {
        // the stand-in sheet reads no Focus line, so the Focus ring adds nothing to her score here: a tie. An empty finger takes it (the owner, 2026-12-07: a free place asks only that her score not drop); a ring with no spell
        // never fills a place on a tie, and what she wears stays on
        var robe = Robe();
        var focus = Jewel("Focus Ring", Fingers, spells: MajorFocus);
        var plain = Jewel("Plain Ring", Fingers);
        var result = Search([robe, focus, plain]);
        var run = result.Profiles[0];
        Assert.True(run.Fills && run.Changes, string.Join(" | ", result.Lines));
        Assert.Equal(0, run.Gain);
        Assert.Equal(ArmourSetKind.Wear, result.Plan.Kind);
        Assert.Equal([robe.Guid], result.Plan.Pieces.Select(p => p.Guid)); // the robe is already on: the swap puts nothing on and takes nothing off
        Assert.Empty(result.Plan.TakeOff);
        Assert.Equal([focus.Guid], result.Plan.Jewellery.Select(p => p.Guid));
        Assert.True(result.Names(focus.Piece) && !result.Names(plain.Piece));
        Assert.Contains("for her empty places, which ask no margin", result.Lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void A_tie_never_replaces_a_worn_piece()
    {
        // both fingers hold rings: the Focus ring ties on the score, and a worn piece gives way only over the swap margin
        var left = Jewel("Left War Ring", Fingers, ArmourPlace.Worn, spells: MinorWar);
        var right = Jewel("Right War Ring", Fingers, ArmourPlace.Worn, spells: MinorWar);
        var focus = Jewel("Focus Ring", Fingers, spells: MajorFocus);
        var result = Search([Robe(), left, right, focus]);
        Assert.False(result.Profiles[0].Fills);
        Assert.Equal(ArmourSetKind.Keep, result.Plan.Kind);
        Assert.False(result.Names(focus.Piece));
    }

    [Fact]
    public void A_dark_piece_never_fills_a_place_on_a_tie()
    {
        // dark at her Arcane Lore 209, the necklace's line counts for nothing, so it ties; only a piece lit now takes a free place on a tie
        var dark = Jewel("Dark Focus Necklace", Neck, difficulty: 300, spells: MajorFocus);
        var result = Search([Robe(), dark]);
        Assert.False(result.Profiles[0].Fills);
        Assert.False(result.Names(dark.Piece));
    }
}

using System.Numerics;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// A ground's reference pack is the pack the spot ranking judges where she stands at its best spot (<see cref="SpotRanking.StandingPack"/>), not every creature that notices her there. Scripted on a made-up room of eleven
/// Armored Tuskers (weenie 11540) that all notice her and one that reaches her; the outfit score is read through the wear pick and through the outfit search.
/// </summary>
public sealed class OutfitReferencePackTests(ITestOutputHelper output)
{
    private const uint Tusker = 11540;
    private const uint Generator = 0x70001000;
    private const uint Cell = 0x57480142;
    private static readonly CreatureAttackTimes NoTimes = CreatureAttackTimes.For(null);
    private static readonly CreaturePaces NoPaces = CreaturePaces.For(null);

    // one to six at once she survives (the ranking's bar 0.005), as the simulator reads the kind; no number here is a game fact, the room is made up
    private static SpotHer Her() => new("Someone", 60, "a test", 0.005, new Dictionary<uint, SpotKill> { [Tusker] = new(Tusker, "Armored Tusker", 83_200, 6.7, 40, null, [0, 0, 0, 0, 0, 0]) });

    private static DungeonMap Room()
    {
        var slots = Enumerable.Range(0, 11).Select(i => new MapSlot(i, Generator, Tusker, "Armored Tusker", 15, 0x57480106, new Vector3(i, 0, 0), Scattered: false, [])).ToArray();
        var spot = new MapCandidate(0, Cell, new Vector3(0, 1, 0), [new MapLine(0, 30f, Clear: true), new MapLine(1, 30f, Clear: true)], [.. slots.Select(s => s.Id)], [2f], [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f], 10f, 10f) { Reaches = [0] };
        return new(
            new DungeonMapHeader("test-5748", "Test", DungeonMapJson.Version, 0x5748, 0x57480210, Vector3.Zero, 0.3f, null, null),
            [], [], [], [], [new MapWay("doorway", 0x57480210, Cell, null, Vector3.Zero, [], 10f, 2f)], [], [], [], [],
            [new MapGenerator(Generator, 1, 0x57480106, Vector3.Zero, 300, 60, null)],
            slots,
            [spot],
            []);
    }

    private static OutfitPack Pack() => OutfitScore.Pack(Her(), "made-up", Room())!;

    /// <summary>The fast score on a pack from full bars: the stand-in sheets hold no stamina dance, so the pull's own lines (<see cref="SessionStart.AtPullLines"/>) would leave them short of mana for any tusker.</summary>
    private static OutfitVerdict Fast(HerSheet her, OutfitPack pack) => OutfitScore.Fast(her, pack.Members(her, NoTimes, NoPaces), FightStart.Full(her, 0));

    private static OutfitVerdict Fast(HerSheet her) => Fast(her, Pack());

    [Fact]
    public void The_reference_pack_is_the_ones_that_reach_her_where_the_ranking_judges_it_and_her_outfits_differ_on_it()
    {
        var ranked = SpotRanking.Rank(Room(), Her()).BestSpots[0];
        Assert.Equal(11, ranked.Wakes.Count);
        Assert.Equal([0], SpotRanking.StandingPack(Room(), Her(), ranked));
        var pack = Pack();
        Assert.Equal([(Tusker, 1)], pack.Kinds.Select(k => (k.Kind.Wcid, k.Count)));

        // the eleven that notice her are a fight she loses the same on every sheet: the tie the fix removes
        var all = pack with { Kinds = [(pack.Kinds[0].Kind, ranked.Wakes.Count)] };
        var weak = OutfitSearchTests.SheetOf([], null);
        var strong = OutfitSearchTests.SheetOf([OutfitSearchTests.AsWorn(OutfitSearchTests.Jewel("War Ring", OutfitSearchTests.Fingers, ArmourPlace.Worn, spells: OutfitSearchTests.MajorWar), OutfitSearchTests.Fingers)], null);
        var tied = (Fast(weak, all), Fast(strong, all));
        output.WriteLine($"11 at once: {tied.Item1} | {tied.Item2}");
        Assert.True(!tied.Item1.Survives && !tied.Item2.Survives && tied.Item1.XpPerHour == 0 && tied.Item2.XpPerHour == 0);

        var worn = Fast(weak);
        var with = Fast(strong);
        output.WriteLine($"the standing pack: {worn} | {with}");
        Assert.True(worn.Survives && with.Survives && worn.XpPerHour > 0, worn.Why);
        Assert.True(with.XpPerHour > worn.XpPerHour, $"{with} against {worn}");
    }

    [Fact]
    public void The_wear_pick_and_the_outfit_search_take_the_better_outfit_on_that_ground()
    {
        var terms = new OutfitTerms(GearJudgeMode.On, "made-up", OutfitSearchTests.SheetOf, Fast);
        var context = OutfitSearchTests.Context() with { Outfit = terms };

        // the wear pick: a ring in a free place is worn when it gains
        var ring = OutfitSearchTests.Jewel("War Ring", OutfitSearchTests.Fingers, spells: OutfitSearchTests.MajorWar);
        var judged = WearScore.Judge(ring.Piece, [], context, OutfitSearchTests.Terms());
        output.WriteLine(judged.Why);
        Assert.Equal(SelfEquipKind.Wear, judged.Kind);

        // the outfit search: the pool's ring is in the pick
        List<OwnedArmour> owned = [OutfitSearchTests.Robe(), ring];
        var worn = owned.Where(p => p.Place == ArmourPlace.Worn).Select(p => OutfitSearchTests.AsWorn(p, p.Piece.ValidLocations)).ToList();
        var job = OutfitSearch.Prepare(owned, worn, OutfitSearchTests.Context(), OutfitSearchTests.Terms(), [new OutfitProfile("now", "melee", "made-up", terms, null)], TimeProvider.System, GearJudgeMode.Off);
        job.RunExact();
        var result = job.Finish(report: false);
        foreach (var line in result.Lines)
        {
            output.WriteLine(line);
        }

        Assert.Contains(ring.Piece.Name, result.Profiles[0].Pick!.Pieces.Select(p => p.Piece.Name));
    }
}

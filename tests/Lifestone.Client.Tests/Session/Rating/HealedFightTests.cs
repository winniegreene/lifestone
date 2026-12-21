using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// The fight with her heals played cast by cast (docs/rating.md, "A group", "The fight with her heals"), and a kind's own enchantments by the element of her bolt (section 3, "Its own magic"). The groups' numbers
/// are synthetic: none is a game fact. The synthetic sheet holds 200 health and a heal of 60 in 3 s, so the emergency's least line is 120 and its safe line 170.
/// </summary>
public sealed class HealedFightTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const double Bar = 0.01;
    private const uint Golem = RatingFixtures.Golem, VirindiExecutor = 9264, ArmoredTusker = 11540;

    /// <summary>So many creatures, each killed in <paramref name="killSeconds"/> by bolts of 3 s, each taking <paramref name="perSecond"/> a second in hits of <paramref name="hit"/>.</summary>
    internal static GroupMember Pack(int count, double perSecond, double hit, double killSeconds = 30, uint wcid = Golem, int health = 100)
    {
        var kind = Bestiary.Find(wcid)!;
        var bolt = new BoltRating(new BoltLine(0, 1, 0, "synthetic bolt", 1, 2, 1, 1.0, 1.0, 3.0), false, 1, 1, 50, 0, killSeconds / 3, killSeconds, 20, 1000);
        var side = new HitSide(perSecond, perSecond / hit, hit, hit * hit, hit) { ThirdMoment = hit * hit * hit };
        return new GroupMember(kind, count, new KindRating(kind.Wcid, health, bolt, 1, null), new Incoming(kind.Wcid, side, default, hit, 0x4, null, 18, true, null));
    }

    private static double Played(HerSheet her, GroupMember member, double start = 200) => HealedFight.DeathChance(her, [member], [0], start, her.Heal.CastSeconds);

    /// <summary>
    /// One bolt and no heal that can be cast: she dies when the hits of the bolt's 3 s, rounded to the nearest of the 64 steps of her health, take all 64. The chain's chance is the fitted distribution's own at
    /// 63.5 steps, her regeneration over the 3 s added.
    /// </summary>
    [Fact]
    public void One_cast_is_the_hits_own_tail_at_her_health()
    {
        var her = RatingFixtures.Synthetic() with { Heal = default };
        var member = Pack(1, 40, 60, killSeconds: 3);
        var (mean, variance, third) = (40 * 3.0, 40 / 60.0 * 3 * 60 * 60, 40 / 60.0 * 3 * 60 * 60 * 60);
        var level = (63.5 * 200 / HealedFight.Cells) + (her.HealthRegen * 3);
        Assert.Equal(TailMath.SkewedUpper(mean, variance, third, level), Played(her, member), 9);
        Assert.InRange(Played(her, member), 0.05, 0.5);
    }

    /// <summary>
    /// Hits of 12, 6 a second in all, for the twenty bolts of a kill. Taking every bolt as begun at the line of 120, the 36 of a bolt and a heal spread to 120 too often over twenty bolts and the worst case refuses the
    /// fight. Played from her 200, a bolt takes 18 and a heal gives 60 against 18: she is under the line only after her fifth bolt, and the fight is won with heals.
    /// </summary>
    [Fact]
    public void A_fight_the_worst_case_refuses_is_won_when_played_cast_by_cast()
    {
        var her = RatingFixtures.Synthetic();
        var member = Pack(1, 6, 12, killSeconds: 60);
        var fight = GroupRating.Of(her, [member], FightStart.Full(her, 0), Bar);
        Assert.Equal((FightVerdict.WinWithHeals, GroupRating.HealsReason), (fight.Verdict, fight.Reason));
        Assert.True(fight.DeathTail > Bar);
        Assert.Equal(Played(her, member), fight.DeathTailHealed, 12);
        Assert.InRange(fight.DeathTailHealed, 0, Bar / 2);

        // the same hits with one of 130 among what its debuffs make of them: one hit takes all the line's 120 leaves her, so the fight is not played and the worst case stands
        var oneHit = GroupRating.Of(her, [member with { Incoming = member.Incoming with { LaidLargestHit = 130 } }], FightStart.Full(her, 0), Bar);
        Assert.Equal((FightVerdict.Lose, GroupRating.TailReason), (oneHit.Verdict, oneHit.Reason));
        Assert.True(oneHit.DeathTailHealed > Bar);
    }

    /// <summary>What makes a played fight harder never makes it likelier won: more of them, her health at the start, what each spawn rolled, and their debuffs standing from the first second.</summary>
    [Fact]
    public void A_harder_fight_is_never_likelier_won()
    {
        var her = RatingFixtures.Synthetic();
        var member = Pack(1, 6, 12);
        var one = Played(her, member);
        Assert.InRange(one, 1e-9, Bar);
        Assert.True(Played(her, member with { Count = 2 }) > one);
        Assert.True(Played(her, member, start: 130) > one);
        Assert.True(Played(her, member with { Incoming = member.Incoming with { SpawnVariance = 4 } }) > one);
        Assert.True(Played(her, member with { Incoming = member.Incoming with { LaidPerSecond = 9 } }) > one);

        // nothing on her, and a pack that takes more than her heal gives back
        Assert.Equal(0, Played(her, Pack(1, 0, 20)));
        Assert.Equal(1, Played(her, Pack(4, 20, 20)), 6);
    }

    /// <summary>Drain Health Other I and VII as a sheet holds them, cast in <paramref name="seconds"/> at a cast chance of 1: the rows are ACE's (<see cref="DrainPicker.Rows"/>), the seconds synthetic.</summary>
    internal static HerSheet WithDrains(HerSheet her, double seconds = 1.0) => her with
    {
        HealthDrains = [new FillLevel(0, 1, 10, 1, seconds, DrainPicker.Rows[0], 1.0), new FillLevel(1, 7, 60, 300, seconds, DrainPicker.Rows[6], 1.0)],
    };

    /// <summary>
    /// Her health drains in the played fight. Three golems of 400 health hit her for 6 a second each. Her heal gives 60 in 3 s; Drain Health Other I gives the 60 of its cap in 1 s from a golem that does not
    /// resist it, so the emergency's pick takes it (<see cref="HealPick.ChooseNow"/>) and she dies less often. From an Armored Tusker a drain takes nothing (its ResistHealthDrain is 0, world database
    /// weenie_properties_float 125 of 11540), so the same sheet plays the fight exactly as one with no drain.
    /// </summary>
    [Fact]
    public void Her_drains_are_played_where_the_fight_s_pick_takes_them()
    {
        var plain = RatingFixtures.Synthetic();
        var drains = WithDrains(plain);
        var golems = Pack(3, 6, 12, wcid: Golem, health: 400);
        Assert.True(DrainResist.Of(Golem) > 0);
        Assert.True(ResistRoll.LandChance(drains.LifeMagic, (uint)Bestiary.Find(Golem)!.Defence.MagicDefence!.Value) * 60 / 1.0 > 60 / 3.0);
        var (without, with) = (Played(plain, golems), Played(drains, golems));
        Assert.InRange(without, 1e-6, 1);
        Assert.InRange(with, 0, without / 2);

        Assert.Equal(0.0, DrainResist.Of(ArmoredTusker));
        var tuskers = Pack(3, 6, 12, wcid: ArmoredTusker, health: 400);
        Assert.Equal(Played(plain, tuskers), Played(drains, tuskers));
    }

    /// <summary>A sheet holds every Drain Health Other level of her book with ACE's row, her cast chance and the server's seconds.</summary>
    [RequiresDatsFact]
    public void A_sheet_holds_the_drain_levels_of_her_book()
    {
        var her = HerSheet.Build(
            new HerRead("drains", 80)
            {
                LifeMagic = 390,
                HealthMax = 270,
                Knows = static id => id is 1237 or 2328,
                Armour = [.. Enumerable.Repeat(0.25, RatingElements.Count * ArmorReport.HitShares.Count)],
                RegistryResistance = RatingFixtures.Uniform(1.0),
            },
            HerTables.FromDats(fixture.Dats, string.Empty));
        Assert.Equal([(0, 1, DrainPicker.Rows[0]), (1, 7, DrainPicker.Rows[6])], her.HealthDrains.Select(d => (d.Index, d.Level, d.Row)));
        Assert.All(her.HealthDrains, d => Assert.True(d.Chance > 0.9 && d.Seconds is > 1 and < 5 && d.BaseMana > 0));
        Assert.True(her.HealthDrains[0].Seconds < her.HealthDrains[1].Seconds);
        Assert.DoesNotContain(HerSheet.CastSecondsTodo, her.Todos);
    }

    /// <summary>
    /// The Virindi Executor (9264) casts five protections and Magic Resistance on itself (<c>tools\fight-sim.ps1 matchup 9264</c>, 2026-12-01: Acid, Piercing, Bludgeoning, Fire and Blade Protection Self V and
    /// Magic Resistance Self V). A fire bolt meets its Fire Protection and its Magic Resistance, a frost bolt its Magic Resistance alone.
    /// </summary>
    [RequiresDatsFact]
    public void A_bolt_meets_the_protection_of_its_own_element_and_what_every_bolt_meets()
    {
        var kind = Bestiary.Find(VirindiExecutor)!;
        var magic = TargetMagic.Of(kind, CreatureAttackTimes.For(fixture.Dats));
        var (fire, cold) = (RatingElements.IndexOf("fire"), RatingElements.IndexOf("cold"));
        Assert.True(magic.Wards);
        Assert.True(magic.Protection(fire) < 1);
        Assert.Equal(1.0, magic.Protection(cold));
        Assert.True(magic.BuffsPerSecondOn(cold) > 0);
        Assert.True(magic.BuffsPerSecondOn(fire) > magic.BuffsPerSecondOn(cold));
        Assert.True(magic.BuffsPerSecond > magic.BuffsPerSecondOn(fire));
        var every = magic.BuffsPerSecondOn(cold);
        Assert.Equal(magic.BuffsPerSecond, every + Enumerable.Range(0, RatingElements.Count).Sum(e => magic.BuffsPerSecondOn(e) - every), 12);

        // with no fight they stand from the first second; over a fight for the mean of 1 - exp(-r t)
        Assert.Equal(1.0, magic.Standing(null, fire));
        var arrivals = magic.BuffsPerSecondOn(fire) * 10;
        Assert.Equal(1 - ((1 - Math.Exp(-arrivals)) / arrivals), magic.Standing(new FightExposure(10, 1), fire), 12);
        Assert.Equal(0.0, default(TargetMagic).Standing(null, fire));
    }

    /// <summary>The ranking's seconds a kill of a kind that wards itself are the kill's over its own seconds (<see cref="RatedSpotHer.ForFight"/>), not with its enchantments standing from the first second.</summary>
    [RequiresDatsFact]
    public void The_ranking_s_kill_of_a_warding_kind_is_rated_over_its_own_seconds()
    {
        var her = RatingFixtures.Synthetic();
        var kind = Bestiary.Find(VirindiExecutor)!;
        var (times, paces) = (CreatureAttackTimes.For(fixture.Dats), CreaturePaces.For(fixture.Dats));
        var member = GroupMember.Of(her, kind, times, paces);
        var standing = member.Rating.Best.SecondsPerKill;
        var plain = KindRating.Of(her, kind).Best.SecondsPerKill;
        var kill = RatedSpotHer.Kill(her, new RatedBody("synthetic", 50), in member, new HerTables(_ => null), Bar, null, times, paces);
        var magic = member.Magic;
        var cycle = kill.SecondsPerKill!.Value + CastGesturePlanner.RecoilSeconds;
        Assert.Equal(KindRating.With(her, kind, in magic, new FightExposure(standing, 1)).Best.SecondsPerKill, cycle, 9);
        Assert.True(plain < cycle && cycle < standing);
    }
}

/// <summary>The played fight on the rating's hot path: measured alone, as the other allocation checks are.</summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class HealedFightAllocationTests
{
    [Fact]
    public void A_played_fight_allocates_nothing()
    {
        var her = RatingFixtures.Synthetic();
        GroupMember[] members = [HealedFightTests.Pack(3, 6, 12) with { Incoming = HealedFightTests.Pack(3, 6, 12).Incoming with { SpawnVariance = 4 } }];
        int[] order = [0];
        var kept = 0.0;
        AllocationAssert.Nothing(() => kept += HealedFight.DeathChance(her, members, order, 200, 3));
        Assert.True(kept > 0);

        var drains = HealedFightTests.WithDrains(her);
        AllocationAssert.Nothing(() => kept += HealedFight.DeathChance(drains, members, order, 200, 3));
    }
}

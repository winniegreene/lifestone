using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// The skewed tail of the summed hits and what a group's rating does with it (docs/rating.md, "A group"), and the kinds whose attacks pass her magic (section 3). The group's numbers are synthetic: none is a game fact.
/// </summary>
public sealed class TailMathTests
{
    private const double Bar = 0.01;

    /// <summary>Q(a, x) at values with a closed form: Q(1, x) = e^-x, Q(3, 2) = 5 e^-2, Q(1/2, 2) = erfc(sqrt 2) = 0.0455003 (the normal's two tails past two deviations).</summary>
    [Theory]
    [InlineData(1.0, 0.5, 0.6065306597)]
    [InlineData(1.0, 7.0, 0.0009118820)]
    [InlineData(3.0, 2.0, 0.6766764162)]
    [InlineData(3.0, 9.0, 0.0062321951)]
    [InlineData(0.5, 2.0, 0.0455002639)]
    public void The_upper_incomplete_gamma_is_the_closed_form_s(double a, double x, double q) => Assert.Equal(q, TailMath.UpperGamma(a, x), 8);

    [Fact]
    public void The_skewed_tail_is_exact_for_a_gamma_and_the_normal_s_with_no_skew()
    {
        // a gamma of shape 3 and rate 1/2: mean 6, variance 12, third cumulant 48; its tail at 10 is Q(3, 5) = 18.5 e^-5
        Assert.Equal(18.5 * Math.Exp(-5), TailMath.SkewedTail(6, 12, 48, 10), 9);
        Assert.Equal(RatingMath.UpperTail(2), TailMath.SkewedTail(100, 25, 0, 110), 12);
        Assert.Equal(1.0, TailMath.SkewedTail(100, 25, 10, 100)); // a level at the mean is taken as reached
        Assert.Equal(0.0, TailMath.SkewedTail(100, 0, 0, 101));

        // a large shape reads as the cube root's normal: continuous with the series under it
        Assert.Equal(TailMath.UpperGamma(1999.9, 2070), TailMath.UpperGamma(2000.1, 2070), 3);

        // the skew makes a far level likelier than the normal says
        Assert.True(TailMath.SkewedTail(18, 2160, 259200, 120) > 2 * RatingMath.UpperTail((120 - 18) / Math.Sqrt(2160)));
    }

    /// <summary>
    /// Two creatures that take the same 3 a second for the 60 s a kill takes, 180 of the 140 she holds above her retreat line, so both fights need her heals (60 a cast of 3 s). One hits for 3 every second: the hits of
    /// a bolt and a heal (6 s) come to 18 against the 120 the emergency keeps her at, and she wins with heals. The other hits for 120 once in 40 s: one such hit in those 6 s takes the 120, a chance of
    /// 1 - e^-0.15 a bolt over the fight's 20 bolts, and the fight is lost.
    /// </summary>
    [Fact]
    public void A_burst_between_two_heals_loses_a_fight_the_mean_loss_calls_won()
    {
        var her = RatingFixtures.Synthetic();
        var kind = Bestiary.Find(RatingFixtures.Golem)!;
        GroupMember One(double hit)
        {
            var bolt = new BoltRating(new BoltLine(0, 1, 0, "synthetic bolt", 1, 2, 1, 1.0, 1.0, 3.0), false, 1, 1, 50, 0, 20, 60, 20, 1000);
            var side = new HitSide(3, 3 / hit, hit, hit * hit, hit) { ThirdMoment = hit * hit * hit };
            return new GroupMember(kind, 1, new KindRating(kind.Wcid, 100, bolt, 1, null), new Incoming(kind.Wcid, side, default, hit, 0x4, null, 18, true, null));
        }

        GroupRating Of(double hit) => GroupRating.Of(her, [One(hit)], new FightStart(her.HealthMax, her.ManaMax, 0.3), Bar);

        var steady = Of(3);
        Assert.Equal(180, steady.HealthLost, 9);
        Assert.Equal((FightVerdict.WinWithHeals, GroupRating.HealsReason), (steady.Verdict, steady.Reason));
        Assert.True(steady.DeathTail > Bar && steady.DeathTailHealed <= Bar);
        Assert.Equal(180 / (60 - (3 * 3.0)), steady.HealCasts, 9); // the whole mean loss: she starts under the line the emergency heals her back to

        var bursty = Of(120);
        Assert.Equal(180, bursty.HealthLost, 9);
        Assert.Equal((FightVerdict.Lose, GroupRating.TailReason), (bursty.Verdict, bursty.Reason));
        Assert.True(bursty.DeathTailHealed > Bar);

        // the line is the fight's own emergency line
        Assert.Equal(120, FightEmergency.Line(3, 3.0, her.HealthMax, 60, 10, 85));
    }

    /// <summary>What a normal sum has over a level, by its closed forms against the same integrals summed in small steps.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(-3, 4)]
    [InlineData(5, 9)]
    [InlineData(-40, 400)]
    [InlineData(60, 400)]
    public void The_part_of_a_normal_sum_over_a_level_is_its_integral(double over, double variance)
    {
        const int Steps = 200_000;
        var sigma = Math.Sqrt(variance);
        var step = 24 * sigma / Steps;
        var (chance, mean, square, cube) = (0.0, 0.0, 0.0, 0.0);
        for (var i = 0; i < Steps; i++)
        {
            var z = (-12 * sigma) + ((i + 0.5) * step);
            var share = step * Math.Exp(-z * z / (2 * variance)) / (sigma * Math.Sqrt(2 * Math.PI));
            var part = Math.Max(0, over + z);
            (chance, mean, square, cube) = (chance + (part > 0 ? share : 0), mean + (share * part), square + (share * part * part), cube + (share * part * part * part));
        }

        var of = TailMath.Excess(over, variance);
        Assert.Equal(chance, of.Chance, 1e-4);
        Assert.Equal(mean, of.Mean, 1e-4 * sigma);
        Assert.Equal(square - (mean * mean), of.Variance, 1e-3 * variance);
        Assert.Equal(cube - (3 * mean * square) + (2 * mean * mean * mean), of.Third, 1e-2 * variance * sigma);
        Assert.Equal((1.0, 7.0, 0.0, 0.0), TailMath.Excess(7, 0));
        Assert.Equal((0.0, 0.0, 0.0, 0.0), TailMath.Excess(-7, 0));
    }

    /// <summary>
    /// The Altered Olthoi (14872) states IgnoreMagicResist and IgnoreMagicArmor (SELECT type, value FROM weenie_properties_bool WHERE object_Id = 14872 AND type IN (65, 66): 1 and 1), the Tusker Guard (1629) neither. The
    /// synthetic sheet's armour leaves 0.25 and its resistance 0.5 of a strike, so the Olthoi's strikes are rated at eight times what the same strikes would be through both.
    /// </summary>
    [Fact]
    public void A_kind_whose_attacks_pass_her_magic_meets_no_resistance_and_no_armour()
    {
        var her = RatingFixtures.Synthetic();
        var (olthoi, guard) = (Bestiary.Find(14872)!, Bestiary.Find(1629)!);
        Assert.Equal((true, true), (olthoi.Defence.IgnoresMagicResist, olthoi.Defence.IgnoresMagicArmour));
        Assert.Equal((false, false), (guard.Defence.IgnoresMagicResist, guard.Defence.IgnoresMagicArmour));

        var hitter = olthoi.Offence.Hitter;
        var timing = new AttackTiming(olthoi.Wcid, olthoi.Identity.Name, 2.0, 1, 1, [], "pinned");
        var incoming = Incoming.Of(her, olthoi, CreatureAttackTimes.Fixed([timing]), CreaturePaces.None);
        var plain = Incoming.RoundedMean(FightLines.MaxHit(hitter) * (1 - hitter.DVar), FightLines.MaxHit(hitter));
        var mean = ((1 - hitter.CriticalChance) * plain) + (hitter.CriticalChance * Math.Round(FightLines.CriticalHit(hitter)));
        Assert.Equal(mean, incoming.Melee.MeanHit, 9);
        Assert.Contains(Incoming.PassTodo, incoming.Todo, StringComparison.Ordinal);

        var through = Incoming.Of(her, guard, CreatureAttackTimes.Fixed([timing with { Wcid = guard.Wcid }]), CreaturePaces.None);
        Assert.Null(through.Todo);
        Assert.True(through.Melee.MeanHit < FightLines.MaxHit(guard.Offence.Hitter) * 0.25 * 0.5 * 1.5);
    }
}

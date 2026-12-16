using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// A session on a ground and the cadence of a creature's hits (docs/rating.md, "A session on a ground", "Its damage on her"), on the synthetic sheet with ACE's rows of Stamina to Mana Self VI and
/// Revitalize Self VI. The sheet's own numbers are no game facts.
/// </summary>
public sealed class SessionTests
{
    private static readonly CreatureAttackTimes Times = CreatureAttackTimes.For(null);

    private static HerSheet Dancer(uint manaConversion) => RatingFixtures.Synthetic() with
    {
        ManaConversion = manaConversion,
        Presses = [new FillLevel(0, 6, 60, 250, 3.0, BuffStatMods.StaminaToMana[5])],
        Revitalizes = [new BoostLevel(0, 6, 70, 250, 3.0, BuffStatMods.Revitalize[5])],
    };

    private static GroupMember Member(HerSheet her, uint wcid, int count)
    {
        var kind = Bestiary.Find(wcid)!;
        return new GroupMember(kind, count, KindRating.Of(her, kind), Incoming.Of(her, kind, Times, CreaturePaces.None));
    }

    /// <summary>
    /// Her presses in a fight are the pool of her stamina bar, read at her own Mana Conversion: untrained, every press costs its whole base, so the pool is smaller and the same mana takes longer. Press VI
    /// takes half the stamina held and gives one and a half times that: from 300 it gives 225 for its base 60, then from 150 it gives 112 for 60, and a third would give 56 for 60, which does not net.
    /// </summary>
    [Fact]
    public void An_untrained_Mana_Conversion_presses_a_smaller_pool_and_a_fight_pays_for_it_in_seconds()
    {
        var (untrained, trained) = (Dancer(0), Dancer(200));
        var pool = untrained.Rest;

        Assert.Equal(6.0, pool.PoolSeconds, 9);
        Assert.InRange(pool.PoolMana, 225 + 112 - 120, 225 + 113 - 120);
        Assert.True(trained.Rest.PoolMana > pool.PoolMana);
        var rate = pool.PoolMana / pool.PoolSeconds;
        Assert.Equal(100 / rate, SessionStart.PressSeconds(untrained, 100, 0, 0), 9);
        Assert.Equal(0, SessionStart.PressSeconds(untrained, -5, 3, 1));

        // every second she presses the group takes health her heals must give back
        Assert.Equal(100 / (rate - (2 * 0.5)), SessionStart.PressSeconds(untrained, 100, 2, 0.5), 9);
        Assert.Equal(double.PositiveInfinity, SessionStart.PressSeconds(untrained, 100, 2, 20));

        // with no Revitalize Self the pool is one stamina bar: more than it holds, or what an earlier press of the fight has used, is not there
        var bare = untrained with { Revitalizes = [] };
        Assert.Equal(pool.PoolMana, bare.Rest.PoolMana, 9);
        Assert.Equal(double.PositiveInfinity, SessionStart.PressSeconds(bare, pool.PoolMana + 1, 0, 0));
        Assert.Equal(double.PositiveInfinity, SessionStart.PressSeconds(bare, 100, 0, 0, pool.PoolSeconds - 1));
        Assert.Equal(double.PositiveInfinity, SessionStart.PressSeconds(bare, 100, 0, 0, 0, 0));
        Assert.Equal(double.PositiveInfinity, SessionStart.PressSeconds(RatingFixtures.Synthetic(), 100, 0, 0));

        // with it, past the bar she dances: Revitalize Self refills the stamina for the press after it, at the dance's rate
        var dance = pool.PressesPerSecond;
        Assert.True(pool.Revitalizes > 0 && dance > 0 && dance < rate);
        Assert.Equal(pool.PoolSeconds + (50 / dance), SessionStart.PressSeconds(untrained, pool.PoolMana + 50, 0, 0), 9);
        Assert.Equal(100 / dance, SessionStart.PressSeconds(untrained, 100, 0, 0, pool.PoolSeconds), 9);
        Assert.Equal(100 / dance, SessionStart.PressSeconds(untrained, 100, 0, 0, 0, 0), 9);
        Assert.Equal(100 / (dance - (2 * 0.5)), SessionStart.PressSeconds(untrained, 100, 2, 0.5, 0, 0), 9);
        Assert.Equal(double.PositiveInfinity, SessionStart.PressSeconds(untrained, 100, 2, dance, 0, 0)); // the heals of what the group takes in those seconds cost all the dance gives
    }

    /// <summary>A fight that starts on a dry bar is paid by presses inside it, with every one of the group on her for their seconds; a sheet with no press does not pay it.</summary>
    [Fact]
    public void A_fight_from_a_dry_bar_takes_the_presses_seconds_with_the_group_on_her()
    {
        var her = Dancer(0);
        GroupMember[] pack = [Member(her, RatingFixtures.Golem, 1)];
        var full = GroupRating.Of(her, pack, FightStart.Full(her, 0), 0.01);
        var dry = GroupRating.Of(her, pack, new FightStart(her.HealthMax, 0, 0), 0.01);

        Assert.True(full.ManaLeft > 0);
        var missing = full.ManaForKills - (her.ManaRegen * full.Seconds);
        var presses = missing / (her.Rest.PoolMana / her.Rest.PoolSeconds);
        Assert.True(missing > 0 && presses < her.Rest.PoolSeconds);
        Assert.Equal(full.Seconds + presses, dry.Seconds, 6);
        Assert.Equal(full.HealthLost + (pack[0].Incoming.PerSecond * presses), dry.HealthLost, 6);

        var none = RatingFixtures.Synthetic();
        var lost = GroupRating.Of(none, [Member(none, RatingFixtures.Golem, 1)], new FightStart(none.HealthMax, 0, 0), 0.01);
        Assert.Equal((FightVerdict.Lose, GroupRating.ManaReason), (lost.Verdict, lost.Reason));
    }

    /// <summary>A ranked fight starts at the pull's lines, the bars her fight rests to and no further: the vitals policy's own lines for a shot at the kind, not full bars.</summary>
    [Fact]
    public void A_ranked_fight_starts_at_the_vitals_policy_s_pull_lines()
    {
        var her = Dancer(0);
        GroupMember[] pack = [Member(her, RatingFixtures.Golem, 3)];
        var lines = SessionStart.Lines(her, in pack[0]);
        var start = SessionStart.AtPullLines(her, pack, 0);

        Assert.Equal(((double)lines.PullHealth, (double)lines.PullMana, 0.0), (start.Health, start.Mana, start.StaminaShare)); // the pull's rule keeps no stamina line
        Assert.True(lines.PullMana < her.ManaMax && lines.PullMana >= lines.ManaFloor);
        Assert.True(lines.PullHealth <= her.HealthMax && lines.PullHealth >= her.HealthMax * 0.6); // the emergency's floor of 60 %
        Assert.Equal(FightStart.Full(her, 0), SessionStart.AtPullLines(her, [], 0));
    }

    /// <summary>
    /// The seconds a ground leaves her idle before a pull lift her from the lines by her regeneration alone (her rest goes to the lines and no further): her health's, her mana's less her buffs' upkeep,
    /// and her stamina's from an empty bar. Never under the lines, never over full bars.
    /// </summary>
    [Fact]
    public void Idle_seconds_lift_her_from_the_pull_s_lines_by_her_regeneration_and_no_higher_than_full()
    {
        var her = Dancer(0) with { StaminaRegen = 0.5, UpkeepManaPerSecond = 0.1 };
        GroupMember[] pack = [Member(her, RatingFixtures.Golem, 3)];
        var lines = SessionStart.AtPullLines(her, pack, 0);

        Assert.Equal(lines, SessionStart.AfterIdle(her, pack, 0, 0));
        var waited = SessionStart.AfterIdle(her, pack, 0, 40);
        Assert.Equal(Math.Min(her.HealthMax, lines.Health + (her.HealthRegen * 40)), waited.Health, 9);
        Assert.Equal(lines.Mana + ((her.ManaRegen - 0.1) * 40), waited.Mana, 9);
        Assert.Equal(0.5 * 40 / her.StaminaMax, waited.StaminaShare, 9);

        var long_ = SessionStart.AfterIdle(her, pack, 0, 1e6);
        Assert.Equal(((double)her.HealthMax, (double)her.ManaMax, 1.0), (long_.Health, long_.Mana, long_.StaminaShare));

        // buffs that cost more than she regenerates leave her mana at the line, which her rest holds, and never under it
        var dear = her with { UpkeepManaPerSecond = her.ManaRegen + 1 };
        Assert.Equal(SessionStart.AtPullLines(dear, pack, 0).Mana, SessionStart.AfterIdle(dear, pack, 0, 40).Mana, 9);

        // more idle never rates a pack worse
        var before = double.PositiveInfinity;
        foreach (var idle in new[] { 0.0, 10, 60, 300, 3000 })
        {
            var death = RatedSpotHer.Death(GroupRating.Of(her, pack, SessionStart.AfterIdle(her, pack, 0, idle), 0.01), 0.01);
            Assert.True(death <= before);
            before = death;
        }
    }

    /// <summary>
    /// Her buffs' upkeep is mana a second she owes in a fight and at rest: a fight's mana is her start, her regeneration less the upkeep over its seconds, less the kills'; her rest's rate is her
    /// dance's less the upkeep, never under 0.
    /// </summary>
    [Fact]
    public void Her_buffs_upkeep_is_taken_from_her_regeneration_in_a_fight_and_from_her_rest()
    {
        var free = Dancer(0);
        var kept = free with { UpkeepManaPerSecond = 0.75 };
        GroupMember[] pack = [Member(free, RatingFixtures.Golem, 1)];
        var (a, b) = (GroupRating.Of(free, pack, FightStart.Full(free, 0), 0.01), GroupRating.Of(kept, pack, FightStart.Full(kept, 0), 0.01));

        Assert.Equal(a.ManaLeft - (0.75 * a.Seconds), b.ManaLeft, 9);
        Assert.Equal(free.ManaRegen - 0.75, kept.ManaNetRegen, 12);
        Assert.Equal(free.RestManaPerSecond - 0.75, kept.RestManaPerSecond, 9);
        Assert.Equal(0, (free with { UpkeepManaPerSecond = free.Rest.PerSecond + 1 }).RestManaPerSecond);
    }

    /// <summary>What she keeps up is what she cast herself and that runs out: the strongest layer of a category, not a weaker one under it, another caster's, or an item's own spell (no duration).</summary>
    [Fact]
    public void She_keeps_up_her_own_casts_that_run_out_one_layer_a_category()
    {
        const uint Her = 0x50000001, Other = 0x50000002;
        static EnchantmentDesc Row(ushort spell, ushort category, uint power, double duration, uint caster) => new(spell, 0, category, 0, power, 0, duration, caster, 0, 0, 0, 0, 0, 0, 0, default);
        var kept = UpkeptSpell.Of(
            [
                Row(1, 10, 200, 1800, Her),
                Row(2, 10, 250, 2700, Her), // the stronger layer of the same category
                Row(3, 11, 250, 2700, Other), // the buff bot's
                Row(4, 12, 250, -1, Her), // no duration: nothing to recast
                Row(5, 13, 300, 3600, Her),
            ],
            Her).OrderBy(k => k.SpellId).ToArray();

        Assert.Equal([new UpkeptSpell(2, 2700), new UpkeptSpell(5, 3600)], kept);
    }

    /// <summary>
    /// The spread of landed hits on a cadence: tries a second times the variance of what one try takes, plus the spread of the seconds between two tries times the square of a try's mean. A fixed cadence
    /// (spread 0) leaves the first alone; a spread of 1 is the hits coming as they will, the hits' rate times their mean square.
    /// </summary>
    [Fact]
    public void The_spread_of_landed_hits_is_the_cadence_s_not_a_Poisson_stream_s()
    {
        var kind = Bestiary.Find(RatingFixtures.Golem)!;
        var her = RatingFixtures.Synthetic();
        var asTheyWill = Incoming.Of(her, kind, new AttackTiming(kind.Wcid, kind.Identity.Name, 2.0, 1.0, 1, [], "pinned"), CreaturePaces.None);
        var fixedCadence = Incoming.Of(her, kind, new AttackTiming(kind.Wcid, kind.Identity.Name, 2.0, 1.0, 1, [], "pinned") { PeriodSpread = 0, PeriodSkew = 0 }, CreaturePaces.None);

        const double Tries = 0.5; // one strike every 2 s
        var melee = asTheyWill.Melee;
        Assert.True(melee.HitsPerSecond > 0 && melee.HitsPerSecond <= Tries);
        var (m, e2, e3) = (melee.PerSecond / Tries, melee.HitsPerSecond * melee.SecondMoment / Tries, melee.HitsPerSecond * melee.ThirdMoment / Tries);
        Assert.Equal(melee.HitsPerSecond * melee.SecondMoment, asTheyWill.VariancePerSecond, 9);
        Assert.Equal(melee.HitsPerSecond * melee.ThirdMoment, asTheyWill.ThirdPerSecond, 9);
        Assert.Equal(Tries * (e2 - (m * m)), fixedCadence.VariancePerSecond, 9);
        Assert.Equal(Tries * (e3 - (3 * e2 * m) + (2 * m * m * m)), fixedCadence.ThirdPerSecond, 9);
        Assert.True(fixedCadence.VariancePerSecond < asTheyWill.VariancePerSecond);
        Assert.Equal(fixedCadence.PerSecond, asTheyWill.PerSecond, 12);

        // the swing at the first second: (1 + spread) / 2 tries at a try's mean
        Assert.Equal((m, m / 2), (asTheyWill.OpeningLoss, fixedCadence.OpeningLoss));
    }

    /// <summary>The moments of a ready time rounded up to the monster tick are those of the ticks it falls on, each at the share of the delay inside it.</summary>
    [Theory]
    [InlineData(0.65, 1.0)]
    [InlineData(1.0, 0.0)]
    [InlineData(0.93, 0.37)]
    [InlineData(1.2, 2.5)]
    public void The_tick_s_moments_are_the_rounded_delay_s(double anim, double powerup)
    {
        var (m1, m2, m3) = (0.0, 0.0, 0.0);
        AttackTimings.TickMoments(1, anim, powerup, ref m1, ref m2, ref m3);

        const int Steps = 200_000;
        var (b1, b2, b3) = (0.0, 0.0, 0.0);
        for (var i = 0; i < Steps; i++)
        {
            var ready = anim + (powerup * (i + 0.5) / Steps);
            var x = AttackTimings.MonsterTickSeconds * Math.Ceiling((ready / AttackTimings.MonsterTickSeconds) - 1e-9);
            (b1, b2, b3) = (b1 + (x / Steps), b2 + (x * x / Steps), b3 + (x * x * x / Steps));
        }

        Assert.Equal(AttackTimings.TickMean(anim, powerup), m1, 9);
        Assert.Equal(b1, m1, 4);
        Assert.Equal(b2, m2, 4);
        Assert.Equal(b3, m3, 3);
    }
}

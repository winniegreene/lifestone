using Lifestone.Client.Options;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>A fight against a group, the trivial judge and the train test (docs/rating.md, "A group" and "Trivial"), on synthetic numbers: none of them is a game fact.</summary>
public sealed class GroupRatingTests
{
    private const double Bar = 0.01;

    private static readonly CreatureCapabilities Kind = Bestiary.Find(RatingFixtures.Golem)!;

    /// <summary>So many of a synthetic kind: each dies in <paramref name="killSeconds"/> for <paramref name="mana"/> mana and does <paramref name="perSecond"/> to her in hits of <paramref name="hit"/> every time.</summary>
    private static GroupMember Member(int count, double killSeconds, double perSecond, double hit = 10, double mana = 20, double? pace = null, int health = 100)
    {
        var bolt = new BoltRating(default, false, 1, 1, 50, 0, killSeconds / 3, killSeconds, mana, 1000);
        var side = new HitSide(perSecond, hit > 0 ? perSecond / hit : 0, hit, hit * hit, hit);
        return new GroupMember(Kind, count, new KindRating(Kind.Wcid, health, bolt, 1, null), new Incoming(Kind.Wcid, side, default, hit, 0x4, pace, 18, true, null));
    }

    private static GroupRating Of(HerSheet her, GroupMember[] members, double? health = null, double? mana = null, double retreat = 0.3, double? share = null, NeverTrivial never = NeverTrivial.None) =>
        GroupRating.Of(her, members, new FightStart(health ?? her.HealthMax, mana ?? her.ManaMax, retreat), Bar, share, never);

    /// <summary>The kill order is <see cref="TargetSwitch.KillOrder"/>'s, pick by pick: the rating orders the kinds by the same inequality without building the sides' log lines.</summary>
    [Fact]
    public void The_kill_order_is_TargetSwitch_s_pick_by_pick()
    {
        GroupMember[] members =
        [
            Member(1, 30, 2), Member(1, 10, 2), Member(1, 10, 5), Member(1, 4, 1), Member(1, 60, 9), Member(1, 12, 0), Member(1, 10, 2), Member(1, 8, 4),
            Member(1, double.PositiveInfinity, 50) with { Rating = new KindRating(Kind.Wcid, 100, default, 1, null) }, // her bolts do nothing to it: last, whatever it does to her
        ];
        Span<int> order = stackalloc int[members.Length];
        GroupRating.KillOrder(members, order);

        var left = Enumerable.Range(0, members.Length).ToList();
        var picks = new List<int>();
        while (left.Count > 0)
        {
            var sides = left.Select(i => new SwitchSide((uint)i, "kind", 100, members[i].Rating.Rated ? 100 / members[i].Rating.Best.SecondsPerKill : 0, members[i].Incoming.PerSecond, "synthetic")).ToList();
            var pick = TargetSwitch.KillOrder(sides, out _);
            picks.Add(left[pick]);
            left.RemoveAt(pick);
        }

        Assert.Equal(picks, order.ToArray());
        Assert.Equal(8, order[^1]);
    }

    /// <summary>The health lost is each creature's damage a second times the second it dies, summed over the kill order; the variance likewise; the seconds and the mana are the kills'.</summary>
    [Fact]
    public void The_health_lost_is_the_weighted_completion_sum()
    {
        var her = RatingFixtures.Synthetic();
        // two of A (dies in 10 s, 3 a second, hits of 6) and one of B (dies in 20 s, 1 a second, hits of 10): A first (3/10 over 1/20). The A's die at 10 and 20, B at 40.
        var rating = Of(her, [Member(1, 20, 1, hit: 10), Member(2, 10, 3, hit: 6)]);
        Assert.Equal(40, rating.Seconds, 9);
        Assert.Equal((3 * 10) + (3 * 20) + (1 * 40), rating.HealthLost, 9);
        Assert.Equal((3 * 6 * 10) + (3 * 6 * 20) + (1 * 10 * 40), rating.HealthLostVariance, 9); // a second of hits of one size h at a rate r adds r x h
        Assert.Equal(60, rating.ManaForKills, 9);
        Assert.Equal(her.ManaMax + (her.ManaRegen * 40) - 60, rating.ManaLeft, 9);

        // the tail: the normal's, of the health above her retreat line (200 - 60 + her regeneration 0.1 x 40 = 144) over the mean 130 and the deviation
        var tail = RatingMath.UpperTail((144 - 130) / Math.Sqrt(rating.HealthLostVariance));
        Assert.Equal(tail, rating.DeathTail, 12);
        Assert.Equal(0, Of(her, []).HealthLost);
        Assert.Equal((FightVerdict.WinClean, GroupRating.EmptyReason), (Of(her, []).Verdict, Of(her, []).Reason));
    }

    [Theory]
    [InlineData(0.0, 0.5)]
    [InlineData(1.2815515655446004, 0.1)]
    [InlineData(1.6448536269514722, 0.05)]
    [InlineData(2.3263478740408408, 0.01)]
    [InlineData(-1.6448536269514722, 0.95)]
    public void The_normal_tail_is_the_table_s(double z, double tail) => Assert.Equal(tail, RatingMath.UpperTail(z), 6);

    /// <summary>The four verdicts and what loses a fight.</summary>
    [Fact]
    public void The_verdicts()
    {
        var her = RatingFixtures.Synthetic();

        // clean: one that takes 10 of her 140 above the line
        var clean = Of(her, [Member(1, 10, 1)]);
        Assert.Equal((FightVerdict.WinClean, GroupRating.CleanReason, 0.0), (clean.Verdict, clean.Reason, clean.HealCasts));
        Assert.True(clean.DeathTail <= Bar && clean.Won);

        // with heals: four that would take 200 of her 144 above the line; her heal gives 60 for 3 s in which the four take 24, and her mana pays it
        var healed = Of(her, [Member(4, 10, 2)]);
        Assert.Equal(200, healed.HealthLost, 9);
        Assert.Equal((FightVerdict.WinWithHeals, GroupRating.HealsReason), (healed.Verdict, healed.Reason));
        Assert.True(healed.DeathTail > Bar && healed.DeathTailHealed <= Bar);
        Assert.InRange(healed.HealCasts, (200 - 144) / 36.0, 8); // at least the mean's shortfall over a heal's net gain
        Assert.False(healed.RaceLost);

        // the same with no mana for a heal after the kills: no heal is paid, and the race at the first moment is lost
        var dry = Of(her, [Member(4, 10, 2)], mana: 90);
        Assert.Equal((FightVerdict.Lose, GroupRating.RaceReason, true), (dry.Verdict, dry.Reason, dry.RaceLost));

        // the kills alone outrun her mana
        Assert.Equal((FightVerdict.Lose, GroupRating.ManaReason), (Of(her, [Member(4, 10, 2)], mana: 20).Verdict, Of(her, [Member(4, 10, 2)], mana: 20).Reason));

        // a heal that gives less than they take in its seconds
        var swamped = Of(her, [Member(6, 10, 4)], health: 200, retreat: 0);
        Assert.Equal(FightVerdict.Lose, swamped.Verdict);
        Assert.Contains(swamped.Reason, new[] { GroupRating.HealRateReason, GroupRating.RaceReason });

        // the race at the first moment (LosingRace, no trend): thirty a second on her against a heal of 20 a second and kills that take 100 s
        var raced = Of(her, [Member(10, 10, 3)]);
        Assert.Equal((FightVerdict.Lose, true, GroupRating.RaceReason), (raced.Verdict, raced.RaceLost, raced.Reason));

        // one her bolts do nothing to
        var immune = Member(1, 10, 1) with { Rating = new KindRating(Kind.Wcid, 100, default, 1, null) };
        Assert.Equal((FightVerdict.Lose, GroupRating.UnkillableReason), (Of(her, [immune]).Verdict, Of(her, [immune]).Reason));

        // trivial: only when the caller gives the cutoff, and never a blocker or a hunted one
        var small = new[] { Member(1, 10, 0.5, hit: 2) };
        Assert.Equal(FightVerdict.WinClean, Of(her, small).Verdict);
        Assert.Equal(Trivial.NotAsked, Of(her, small).Trivial.Reason);
        Assert.Equal((FightVerdict.Trivial, GroupRating.TrivialReason), (Of(her, small, share: 0.05).Verdict, Of(her, small, share: 0.05).Reason));
        Assert.Equal(FightVerdict.WinClean, Of(her, small, share: 0.05, never: NeverTrivial.Blocker).Verdict);
        Assert.Equal(FightVerdict.WinClean, Of(her, small, share: 0.05, never: NeverTrivial.Hunted).Verdict);
    }

    /// <summary>The trivial judge (m6-plan.md D146, ruling 1): the damage over the exposure at the p95 hit against the cutoff share of her maximum health.</summary>
    [Theory]
    [InlineData(200u, 0.5, 30.0, 0.10, NeverTrivial.None, true, Trivial.Under)] // 15 of 200 is 7.5 %
    [InlineData(200u, 0.5, 40.0, 0.10, NeverTrivial.None, false, Trivial.Over)] // 20 of 200 is the cutoff itself: not under it
    [InlineData(200u, 0.5, 300.0, 0.10, NeverTrivial.None, false, Trivial.Over)] // a follower on a long walk stops being trivial
    [InlineData(200u, 0.0, 300.0, 0.10, NeverTrivial.Blocker, false, Trivial.Blocked)]
    [InlineData(200u, 0.0, 300.0, 0.10, NeverTrivial.Hunted, false, Trivial.Hunted)]
    [InlineData(200u, 0.0, 300.0, 0.10, NeverTrivial.Blocker | NeverTrivial.Hunted, false, Trivial.Blocked)]
    [InlineData(0u, 0.5, 30.0, 0.10, NeverTrivial.None, false, Trivial.Over)] // her health not read: nothing is trivial
    public void The_trivial_judge(uint healthMax, double atP95PerSecond, double exposure, double cutoff, NeverTrivial never, bool trivial, string reason)
    {
        var verdict = Trivial.Judge(healthMax, atP95PerSecond, exposure, cutoff, never);
        Assert.Equal((trivial, reason), (verdict.IsTrivial, verdict.Reason));
        Assert.Equal(atP95PerSecond * exposure, verdict.Damage, 12);

        // with no cutoff given the judge reports the share and nothing is trivial
        var reported = Trivial.Judge(healthMax, atP95PerSecond, exposure, null, NeverTrivial.None);
        Assert.Equal((false, Trivial.NotAsked, verdict.Share), (reported.IsTrivial, reported.Reason, reported.Share));
    }

    /// <summary>The p95 hit, not the mean, is what the judge multiplies: a rare big hit is not hidden. And the exposure of one she outruns ends when she has opened its wake reach.</summary>
    [Fact]
    public void The_judge_reads_the_p95_hit_and_the_exposure_of_one_she_outruns()
    {
        var her = RatingFixtures.Synthetic();
        // 1 a second on the mean, in hits of a mean 2, with a p95 hit of 40
        var incoming = new Incoming(Kind.Wcid, new HitSide(1, 0.5, 2, 4, 60), default, 40, 0x4, 3, 18, true, null);
        var verdict = Trivial.Judge(her, incoming, 10, 0.5);
        Assert.Equal((0.5 * 40 * 10, false), (verdict.Damage, verdict.IsTrivial)); // 200 of her 200, where the mean says 10
        Assert.Equal(verdict.Damage, Trivial.Judge(her, [new GroupMember(Kind, 2, default, incoming)], 5, 0.5).Damage);

        // she runs 8 m/s, it 3: she opens its 18 m in 3.6 s; one as fast as her, or of no known pace, is on her the whole walk
        Assert.Equal(18 / 5.0, Trivial.ExposureSeconds(60, incoming, her.RunSpeed), 9);
        Assert.Equal(2, Trivial.ExposureSeconds(2, incoming, her.RunSpeed));
        Assert.Equal(60, Trivial.ExposureSeconds(60, incoming with { PaceMetresPerSecond = 7.9 }, her.RunSpeed)); // within RunPast's pace margin of hers
        Assert.Equal(60, Trivial.ExposureSeconds(60, incoming with { PaceMetresPerSecond = null }, her.RunSpeed));
        Assert.Equal(60, Trivial.ExposureSeconds(60, incoming, null));
    }

    /// <summary>The train test (ruling 5): she runs on while the followers would still be a fight she wins at the far end, from what the run leaves of her.</summary>
    [Fact]
    public void The_train_test()
    {
        var her = RatingFixtures.Synthetic();
        var now = FightStart.Full(her, 0.3);

        // two slow ones: she outruns them (18 m at 8 against 3 m/s is 3.6 s of their 4 a second), and the fight at the far end is won clean
        GroupMember[] slow = [Member(2, 10, 2, pace: 3)];
        Assert.True(GroupRating.TrainStillWon(her, slow, now, 60, Bar, out var far));
        Assert.Equal(FightVerdict.WinClean, far.Verdict);

        // the same two keeping her pace for a minute take 240 of her 200: no fight is won from there
        GroupMember[] fast = [Member(2, 10, 2, pace: 8)];
        Assert.False(GroupRating.TrainStillWon(her, fast, now, 60, Bar, out far));
        Assert.Equal((FightVerdict.Lose, GroupRating.StartReason), (far.Verdict, far.Reason));

        // a short run with them is still a won fight, and a train grown to ten is not, even standing still
        Assert.True(GroupRating.TrainStillWon(her, fast, now, 5, Bar, out _));
        Assert.False(GroupRating.TrainStillWon(her, [Member(10, 10, 3, pace: 3)], now, 0, Bar, out _));
    }

    /// <summary>
    /// The walk's judge (the owner, 2026-11-30): one she outruns is judged over the seconds it is on her; one still on her when she arrives is judged as the fight she then has, with what stands at the goal. Her health is 200,
    /// so the 5 % cutoff is 10; she runs 8 m/s, and a creature's wake reach is 18 m.
    /// </summary>
    [Theory]
    [InlineData("one slow one, a long walk", 60.0, true, Trivial.Under, 1.8, 0)]
    [InlineData("the same one with the goal 2 s off", 2.0, true, Trivial.GoalUnder, 6.0, 1)]
    [InlineData("eight keeping pace, stopped at the goal", 0.0, false, Trivial.GoalOver, 1280.0, 8)]
    [InlineData("a weak one keeping pace", 60.0, true, Trivial.GoalUnder, 3.5, 1)]
    [InlineData("the same with three standing at the goal", 60.0, false, Trivial.GoalOver, 245.0, 1)]
    [InlineData("one slow one, three at the goal she reaches alone", 60.0, true, Trivial.Under, 1.8, 0)]
    [InlineData("one that does nothing and cannot be killed, keeping pace", 60.0, false, Trivial.GoalLost, 0.0, 1)]
    [InlineData("a blocker", 60.0, false, Trivial.Blocked, 1.8, 0)]
    public void The_walk_s_judge_fights_at_the_goal_what_is_still_on_her(string what, double walkSeconds, bool trivial, string reason, double damage, int arriving)
    {
        var her = RatingFixtures.Synthetic();
        var three = new[] { Member(3, 10, 2) };
        (GroupMember[] OnHer, GroupMember[] AtGoal, NeverTrivial Never) setup = what switch
        {
            "one slow one, a long walk" or "the same one with the goal 2 s off" => ([Member(1, 10, 0.5, pace: 3)], [], NeverTrivial.None),
            "eight keeping pace, stopped at the goal" => ([Member(8, 10, 2, pace: 8)], [], NeverTrivial.None),
            "a weak one keeping pace" => ([Member(1, 10, 0.05, pace: 8)], [], NeverTrivial.None),
            "the same with three standing at the goal" => ([Member(1, 10, 0.05, pace: 8)], three, NeverTrivial.None),
            "one slow one, three at the goal she reaches alone" => ([Member(1, 10, 0.5, pace: 3)], three, NeverTrivial.None),
            "one that does nothing and cannot be killed, keeping pace" => ([Member(1, 10, 0, pace: 8) with { Rating = new KindRating(Kind.Wcid, 100, default, 1, null) }], [], NeverTrivial.None),
            _ => ([Member(1, 10, 0.5, pace: 3)], [], NeverTrivial.Blocker),
        };
        var (onHer, atGoal, never) = setup;

        var verdict = Trivial.OnWalk(her, onHer, atGoal, walkSeconds, FightStart.Full(her, 0.3), Bar, Trivial.DefaultShare, never, out var goal);
        Assert.Equal((trivial, reason), (verdict.IsTrivial, verdict.Reason));
        Assert.Equal(damage, verdict.Damage, 9);
        Assert.Equal(damage / 200, verdict.Share, 9);

        var fight = GroupRating.AtGoal(her, onHer, atGoal, FightStart.Full(her, 0.3), walkSeconds, Bar, out var count);
        Assert.Equal((arriving, goal), (count, fight));
        Assert.Equal(arriving == 0 ? GroupRating.EmptyReason : goal.Reason, goal.Reason);

        // the rule before the ruling ended the exposure at arrival: the eight at the goal read as nothing
        if (walkSeconds == 0)
        {
            Assert.True(Trivial.Judge(her, onHer, Trivial.ExposureSeconds(walkSeconds, onHer[0].Incoming, her.RunSpeed), Trivial.DefaultShare).IsTrivial);
            Assert.True(Trivial.StillOnHerAtArrival(walkSeconds, onHer[0].Incoming, her.RunSpeed));
        }

        // with no cutoff the share is reported
        var reported = Trivial.OnWalk(her, onHer, atGoal, walkSeconds, FightStart.Full(her, 0.3), Bar, null, NeverTrivial.None, out _);
        Assert.Equal((false, verdict.Share), (reported.IsTrivial, reported.Share));
    }

    /// <summary>The fight at the goal starts from what the walk leaves of her: the followers' mean damage over their seconds on her, and her own regeneration.</summary>
    [Fact]
    public void The_fight_at_the_goal_starts_from_what_the_walk_leaves_of_her()
    {
        var her = RatingFixtures.Synthetic();
        GroupMember[] fast = [Member(2, 10, 2, pace: 8)];

        // 4 a second for 30 s is 120 of her 200, her regeneration gives 3 back: she arrives at 83, over her retreat line of 60, and the two are still a fight
        var near = GroupRating.AtGoal(her, fast, default, FightStart.Full(her, 0.3), 30, Bar, out _);
        Assert.NotEqual(GroupRating.StartReason, near.Reason);

        // for 40 s it is 160: she arrives at 44, under the line, and no fight is won from there
        var far = GroupRating.AtGoal(her, fast, default, FightStart.Full(her, 0.3), 40, Bar, out var arriving);
        Assert.Equal((2, FightVerdict.Lose, GroupRating.StartReason), (arriving, far.Verdict, far.Reason));
    }

    /// <summary>Rating a group allocates nothing.</summary>
    [Fact]
    public void Rating_a_group_allocates_nothing()
    {
        var her = RatingFixtures.Synthetic();
        GroupMember[] members = [Member(4, 10, 2), Member(1, 20, 1), Member(2, 5, 3)];
        var start = FightStart.Full(her, 0.3);
        var kept = 0.0;
        AllocationAssert.Nothing(() => kept += GroupRating.Of(her, members, start, Bar).DeathTailHealed);
        Assert.True(kept >= 0);
    }
}

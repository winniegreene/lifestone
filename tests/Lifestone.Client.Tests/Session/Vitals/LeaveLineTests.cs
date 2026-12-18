using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The leave line (<see cref="RecallWayOut.LeaveLine"/>, read inside <see cref="LosingRace"/> by every caller of the race). Live 2026-12-10 09:52 UTC, Dora at level 80 in the Olthoi Brood Hive 0x584B
/// (<c>cache/dora/b37-hive-584b-hunt/game-console.txt</c> of the fin-batch37 worktree): eleven Olthoi Swarm Eviscerators and three Olthoi Warriors on her. At 34.689 the retreat line read health 45.2% (118 of 261) with the hostile watch's
/// 11.7 a second, and the race was held: the heal she could sustain, 18.1 a second (the 35.018 line), was over her measured loss. She cast no heal: the opener's second try went at 35.001 for 4.93 s, the race read lost at 35.018, the
/// recall waited 3.75 s for that cast and took 2.45 s, and she died at 41.699 before ACE's recall delay ran out. Her loss here is the slope of the hit lines' health over the trend's 6 s window: 14.4 a second ending at 34.689, 13.1 ending
/// at 34.47 (the 35.018 line measured 15.6). The largest hit is the 21 of the fight's hit lines; the kill side the 35.018 line's (8140 health left at 65.3 a second).
/// </summary>
public sealed class LeaveLineTests
{
    private const double HealSustained = 18.1; // the 35.018 line: "the heal she can sustain, 18.1/s"
    private const double NextHealSeconds = 3.3; // the 33.517 line: "the next heal (3.3 s)"

    private static LosingRaceInput At(uint health, double trend, double modelled = 11.7, double busy = 0) => new(health, modelled, 21, HealSustained, NextHealSeconds, RecallWayOut.Seconds + busy)
    {
        TrendPerSecond = trend,
        BusySeconds = busy,
        Attackers = 11,
        AttackersHealth = 8140,
        KillPerSecond = 65.3,
    };

    [Fact]
    public void The_0952_death_replay_leaves_at_118_while_the_heal_she_could_sustain_holds_the_loss()
    {
        var at118 = At(118, -14.4);
        var answer = LosingRace.Decide(in at118);
        Assert.True(answer.HealHolds); // 18.1 a second over the larger of 11.7 modelled and 14.4 measured: a heal she could cast is not one she is casting
        Assert.False(answer.Losing);
        Assert.Equal(14.4 * (4.45 + 3.3 + 1), answer.LeaveLine, 6); // 126: her heal keeps up, so the margin is the slow recall's second
        Assert.True(answer.OutOfTime);
        Assert.True(answer.Lost);
        Assert.Contains("out of time: her health 118 is at or under 126, the loss of 14.4/s over the next cast (3.3 s) and the way out (4.45 s)", LosingRace.Words(in at118, in answer), StringComparison.Ordinal);

        // 34.47: 126 at 13.1 a second is over its line of 115: she fights on
        var at126 = LosingRace.Decide(At(126, -13.1));
        Assert.False(at126.OutOfTime);
        Assert.False(at126.Lost);

        // a cast in flight is part of the time to get out: 126 with the 4.93 s opener just sent leaves at once
        Assert.True(LosingRace.Decide(At(126, -13.1, busy: 4.93)).Lost);
    }

    [Fact]
    public void The_line_needs_a_fall_and_counts_a_hit_only_while_no_heal_keeps_up()
    {
        Assert.False(LosingRace.Decide(At(118, 2)).Lost); // rising
        Assert.False(LosingRace.Decide(At(118, 0)).Lost); // level

        // under the way out's own seconds with a heal that keeps up, a leave is too late: she heals
        var late = LosingRace.Decide(At(50, -14.4));
        Assert.False(late.OutOfTime || late.Lost);

        Assert.Equal(14.4 * 8.75, RecallWayOut.LeaveLine(14.4, 90, NextHealSeconds, RecallWayOut.Seconds, healKeepsUp: true), 6);
        Assert.Equal((14.4 * 7.75) + 90, RecallWayOut.LeaveLine(14.4, 90, NextHealSeconds, RecallWayOut.Seconds, healKeepsUp: false), 6);
        Assert.Equal(14.4 * 8.75, RecallWayOut.LeaveLine(14.4, 6, NextHealSeconds, RecallWayOut.Seconds, healKeepsUp: false), 6); // a small hit is inside the second
        Assert.Equal(1.0, RecallWayOut.SpreadSeconds); // the slowest live recall cast 3.392 s less the median 2.449 s, to the next tenth
    }

    /// <summary>The travel leg's walk (fight as they come) reads the same race: out of time she stands for none of them.</summary>
    [Fact]
    public void The_travel_leg_s_walk_stands_for_none_when_she_is_out_of_time()
    {
        var coming = new List<ComingCreature> { new(0x80008479, "Olthoi Swarm Eviscerator", 1.8, true, 3.76, 14, 740, 23.1, "heard attacking") };
        var answer = AsTheyCome.Decide(At(118, -14.4), coming);
        Assert.Empty(answer.Stand);
        Assert.StartsWith("the live race reads lost (lost: ", answer.Why, StringComparison.Ordinal);
        Assert.Contains("out of time: her health 118", answer.Why, StringComparison.Ordinal);

        Assert.NotEmpty(AsTheyCome.Decide(At(126, -13.1), coming).Stand); // a second earlier she stands for the one heard
    }

    /// <summary>The fight's pull on purpose reads the same race: out of time no group is woken.</summary>
    [Fact]
    public void The_pull_on_purpose_wakes_nothing_when_she_is_out_of_time()
    {
        var members = new List<ComingCreature> { new(0x80001440, "Olthoi Swarm Eviscerator", 21.6, false, 3.76, 14, 740, 23.1, "the group's waker") };
        var answer = PullOnPurpose.Decide(At(118, -14.4), members, 261);
        Assert.Equal(PullCall.Losing, answer.Call);
        Assert.Contains("out of time: her health 118", answer.Why, StringComparison.Ordinal);
    }

    /// <summary>
    /// The fight's retreat asks the race only when it may matter (<see cref="RecallWayOut.MayMatter"/>), on the larger of the modelled and the measured loss. At 34.689 the hostile watch's 11.7 alone made 21 + 11.7 x 7.77 = 112 under her
    /// 118, so the race was never asked; the measured 14.4 asks it.
    /// </summary>
    [Fact]
    public void The_fight_s_race_read_is_asked_on_the_larger_of_the_modelled_and_the_measured_loss()
    {
        Assert.True(RecallWayOut.MayMatter(118, LosingRace.Loss(11.7, -14.4), 21, 0));
        Assert.Equal(14.4, LosingRace.Loss(11.7, -14.4), 6);
        Assert.Equal(11.7, LosingRace.Loss(11.7, -0.1), 6); // a fall under a point over the trend's window is level
        Assert.False(RecallWayOut.MayMatter(200, LosingRace.Loss(11.7, -14.4), 21, 0));

        // every reading out of time is inside the read: at the leave line the check reads it
        var line = RecallWayOut.LeaveLine(14.4, 0, MeasuredHeals.SelfSecondsSeed[^1], RecallWayOut.Seconds, healKeepsUp: false);
        Assert.True(RecallWayOut.MayMatter(line, 14.4, 0, 0));
    }

    /// <summary>
    /// One rule for a walk and a hunt (the owner, 2026-12-17: she stays and fights). Kills that take too long read lost ahead, but by what has landed her health is still high: nothing sends her home. The walk stands for the one on
    /// her, the choices made before a fight still say no, and the hunt's shortcut (<see cref="RecallWayOut.MayMatter"/>) agrees with the leave.
    /// </summary>
    [Fact]
    public void Kills_that_take_too_long_do_not_send_her_home_while_her_health_is_high()
    {
        var high = new LosingRaceInput(149, 11.9, 11, 9.4, 3.8, RecallWayOut.Seconds) { TrendPerSecond = -14, Attackers = 11, AttackersHealth = 5348, KillPerSecond = 22.9 };
        Assert.True(LosingRace.Forecast(in high).Lost); // run 10, 2026-11-21 09:02:21.547 UTC: 233 s of killing against 16.5 s
        var now = LosingRace.Decide(in high);
        Assert.True(now is { Lost: false, NotYet: true, Held: true });
        Assert.False(RecallWayOut.MayMatter(high.Health, LosingRace.Loss(high.IncomingPerSecond, high.TrendPerSecond), high.BiggestHit, 0));

        // the walk: she stands for the one already on her and takes on no more
        var on = new ComingCreature(0x80008479, "Reaper", 1.8, true, 3.76, 14, 740, 23.1, "heard attacking");
        var near = new ComingCreature(0x8000847A, "Reaper", 6, false, 3.76, 14, 740, 23.1, "coming");
        var walk = AsTheyCome.Decide(in high, [on, near]);
        Assert.Equal([on.Guid], walk.Stand);
        Assert.Equal([near.Guid], walk.Left);

        // before a fight: no group is woken on top of one she cannot win
        Assert.Equal(PullCall.Losing, PullOnPurpose.Decide(high, [near], 245).Call);

        // low enough to judge: the walk and the shortcut both say go
        var low = high with { Health = 130 };
        Assert.True(LosingRace.Decide(in low).Lost);
        Assert.True(RecallWayOut.MayMatter(low.Health, LosingRace.Loss(low.IncomingPerSecond, low.TrendPerSecond), low.BiggestHit, 0));
        Assert.Empty(AsTheyCome.Decide(in low, [on, near]).Stand);
    }

    /// <summary>A creature that has hardly struck is priced by its expected damage; that alone does not send her home (live in the rig: four hits of 1 against an expected 45 a second).</summary>
    [Fact]
    public void Expected_damage_that_has_not_landed_does_not_send_her_home()
    {
        var read = new LosingRaceInput(198, 45.2, 1, 23.9, 3.3, RecallWayOut.Seconds) { TrendPerSecond = -0.2, HitsPerSecond = 0.4, Attackers = 1, AttackersHealth = 400, KillPerSecond = 14.7 };
        Assert.True(LosingRace.Forecast(in read).Lost);
        Assert.False(LosingRace.Decide(in read).Lost);
    }
}

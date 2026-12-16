using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// The escape (<see cref="RecallWayOut.EscapeDue"/>, read inside <see cref="LosingRace"/> by every caller of the race). Live 2026-12-10 09:52 UTC, Dora at level 80 in the Olthoi Brood Hive 0x584B
/// (<c>cache/dora/b37-hive-584b-hunt/game-console.txt</c> of the fin-batch37 worktree): eleven Olthoi Swarm Eviscerators and three Olthoi Warriors on her. At 34.689 the retreat line read health 45.2% (118 of 261) with the hostile watch's
/// 11.7 a second, and the race was held: the heal she could sustain, 18.1 a second (the 35.018 line), was over her measured loss. She cast no heal: the opener's second try went at 35.001 for 4.93 s, the race read lost at 35.018, the
/// recall waited 3.75 s for that cast and took 2.45 s, and she died at 41.699 before ACE's recall delay ran out. Her loss here is the slope of the hit lines' health over the trend's 6 s window: 14.4 a second ending at 34.689, 13.1 ending
/// at 34.47 (the 35.018 line measured 15.6). The largest hit is the 21 of the fight's hit lines; the kill side the 35.018 line's (8140 health left at 65.3 a second).
/// </summary>
public sealed class EscapeRuleTests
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
        Assert.True(answer.HealHolds); // 18.1 a second over the larger of 11.7 modelled and 14.4 measured: before the escape the race read held here
        Assert.False(answer.Losing);
        Assert.Equal(118 / 14.4, answer.SecondsToDeath, 6); // 8.19 s
        Assert.True(answer.EscapeDue); // 8.19 s less the margin of 4.3 s (the next heal 3.3 s and a slow recall's 1 s) is 3.89 s, under the 4.45 s way out
        Assert.True(answer.Lost);
        Assert.Contains("the escape: her time to death, 8.2 s (her health 118 over the loss 14.4/s, the larger of the measured and the modelled), less the margin of 4.3 s", LosingRace.Words(in at118, in answer), StringComparison.Ordinal);

        // 34.47: 126 at 13.1 a second is 9.62 s, less 4.3 s leaves 5.32 s, over the way out: she fights on
        var at126 = LosingRace.Decide(At(126, -13.1));
        Assert.False(at126.EscapeDue);
        Assert.False(at126.Lost);

        // a cast in flight is part of the time to get out: 126 with the 4.93 s opener just sent leaves at once
        Assert.True(LosingRace.Decide(At(126, -13.1, busy: 4.93)).EscapeDue);
    }

    [Fact]
    public void The_escape_needs_a_fall_and_a_way_out_that_still_fits()
    {
        Assert.False(LosingRace.Decide(At(118, 2)).EscapeDue); // rising: no time to death on her own trend, and the modelled 11.7 is held by her heal
        Assert.False(LosingRace.Decide(At(118, 0)).EscapeDue); // level

        // 50 at 14.4 a second is 3.5 s, under the 4.45 s way out: a leave is too late, and the race's other reads decide (here the heal holds)
        var late = LosingRace.Decide(At(50, -14.4));
        Assert.False(late.EscapeDue);
        Assert.False(late.Lost);

        // the boundary, by the rule's own sum: due at a time to death of the way out plus the margin, not a tenth over it
        var wayOut = RecallWayOut.Seconds;
        var margin = RecallWayOut.EscapeMarginSeconds(NextHealSeconds);
        Assert.True(RecallWayOut.EscapeDue(wayOut + margin, wayOut, NextHealSeconds));
        Assert.False(RecallWayOut.EscapeDue(wayOut + margin + 0.1, wayOut, NextHealSeconds));
        Assert.Equal(1.0, RecallWayOut.SpreadSeconds); // the slowest live recall cast 3.392 s less the median 2.449 s, to the next tenth
    }

    /// <summary>The travel leg's walk (fight as they come) reads the same race: with the escape due she stands for none of them.</summary>
    [Fact]
    public void The_travel_leg_s_walk_stands_for_none_when_the_escape_is_due()
    {
        var coming = new List<ComingCreature> { new(0x80008479, "Olthoi Swarm Eviscerator", 1.8, true, 3.76, 14, 740, 23.1, "heard attacking") };
        var answer = AsTheyCome.Decide(At(118, -14.4), coming);
        Assert.Empty(answer.Stand);
        Assert.StartsWith("the live race reads lost (lost: ", answer.Why, StringComparison.Ordinal);
        Assert.Contains("the escape: her time to death", answer.Why, StringComparison.Ordinal);

        Assert.NotEmpty(AsTheyCome.Decide(At(126, -13.1), coming).Stand); // a second earlier she stands for the one heard
    }

    /// <summary>The fight's pull on purpose reads the same race: with the escape due no group is woken.</summary>
    [Fact]
    public void The_pull_on_purpose_wakes_nothing_when_the_escape_is_due()
    {
        var members = new List<ComingCreature> { new(0x80001440, "Olthoi Swarm Eviscerator", 21.6, false, 3.76, 14, 740, 23.1, "the group's waker") };
        var answer = PullOnPurpose.Decide(At(118, -14.4), members, 261);
        Assert.Equal(PullCall.Losing, answer.Call);
        Assert.Contains("the escape: her time to death", answer.Why, StringComparison.Ordinal);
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

        // every escape the race can read is inside the read: at the escape's line the check reads it
        var line = 14.4 * (RecallWayOut.Seconds + RecallWayOut.EscapeMarginSeconds(MeasuredHeals.SelfSecondsSeed[^1]));
        Assert.True(RecallWayOut.MayMatter(line, 14.4, 0, 0));
    }
}

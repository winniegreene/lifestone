using Lifestone.Client.Diagnostics;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Net.Messages;
using static Lifestone.Client.Tests.Session.Grounds.TwoStoreyGround;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// M6 sprint (<c>m6-walk-worth</c>, docs/session.md section 195; the owner's rule D47: every walk has a named reason, else she holds where the next respawn is due): the tour weighs each of its own walks against the hold where she stands.
/// On, a walk whose kill comes no sooner than the next respawn in her view becomes a hold, the line naming both times; a walk whose kill comes sooner is made; the timed return is weighed the same way. Report walks as before and logs the
/// walk it would replace; off is the tour of before. Over the synthetic <see cref="TwoStoreyGround"/> (the low storey: delay 300 s, tick 30 s), with L(1) seeing L(3).
/// </summary>
public sealed class GroundTourWalkWorthTests
{
    /// <summary>A live Run skill of 278 (Run is Quickness over 1, <c>CreaturePace.RunFormula</c>: 278 Quickness, trained, no ranks), which the tour measures its walks at: 10.4 m/s.</summary>
    private static PlayerQualities RunsAt278()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Attributes[MageTemplate.Quickness] = new AttributeDesc(MageTemplate.Quickness, 0, 278, 0);
        q.Skills[MageTemplate.Run] = new SkillDesc(MageTemplate.Run, 0, 1, 2u, 0, 0u, 0, 0);
        return q;
    }

    private static GroundTour Tour(WalkWorthMode mode, ILogSink? log = null) =>
        new(Build(), Metres, log ?? NullLogSink.Instance, visible: cell => cell == L(1) ? [L(3)] : null) { WalkWorth = mode, Her = RunsAt278() };

    /// <summary>L(1)'s and L(3)'s guards killed at 0 (due at 330 s with the phase unknown: the death, the delay 300 s and one tick 30 s); L(5)'s stands, 40 m off (3.8 s at the tour's default 10.4 m/s).</summary>
    private static GroundTour TwoDeadInView(WalkWorthMode mode, ILogSink? log = null)
    {
        var tour = Tour(mode, log);
        tour.Killed(Guard, L(1), 0);
        tour.Killed(Guard, L(3), 0);
        return tour;
    }

    [Fact]
    public void On_a_walk_whose_kill_comes_no_sooner_than_a_respawn_in_view_is_a_hold_that_names_both_times()
    {
        var log = new RecordingLogSink();
        var tour = TwoDeadInView(WalkWorthMode.On, log);

        Assert.Equal(L(1), tour.Next(L(1), 328)); // L(1)'s and L(3)'s are due in 2 s; the walk to L(5) would bring its kill in 4 s
        Assert.Equal(TourPurpose.Hold, tour.Purpose);
        Assert.Contains("in her view, is due in 2 s (phase unknown: the latest tick), no later than every walk weighed in turn, the walk to 0x0A0A0205 (purpose presumed", tour.PurposeNote, StringComparison.Ordinal);
        Assert.Contains("brings its kill in 4 s (40 m at 10.4 m/s)", tour.PurposeNote, StringComparison.Ordinal);
        Assert.Contains("; the walk to 0x0A0A0101 (purpose presumed", tour.PurposeNote, StringComparison.Ordinal); // the next offers, the top's standing slots, weighed too and named
        Assert.Contains("; the walk to 0x0A0A0102 (purpose presumed", tour.PurposeNote, StringComparison.Ordinal);
        Assert.EndsWith("no walk is worth its seconds, she holds where the next respawn is due (m6-walk-worth)", tour.PurposeNote, StringComparison.Ordinal);
        Assert.Contains(log.Lines, l => l.Contains("tour: holding in 0x0A0A0201 on 'low': slot ", StringComparison.Ordinal));
        Assert.Equal((1, 0, 0), (tour.WorthHolds, tour.WorthWalks, tour.WorthPassed));
        Assert.Equal("walk worth: mode=on walks_weighed_and_made=0 held_instead=1 would_hold=0 run_mps=10.4 (m6-walk-worth)", tour.WorthFields);
    }

    [Fact]
    public void On_a_walk_whose_kill_comes_sooner_is_made()
    {
        var tour = TwoDeadInView(WalkWorthMode.On);

        Assert.Equal(L(5), tour.Next(L(1), 300)); // the respawns in view are 30 s off, the walk's kill 4 s
        Assert.Equal(TourPurpose.Presumed, tour.Purpose);
        Assert.Equal((0, 1), (tour.WorthHolds, tour.WorthWalks));
    }

    [Fact]
    public void On_with_no_dead_slot_in_view_the_walk_goes()
    {
        var tour = Tour(WalkWorthMode.On);
        tour.Killed(Guard, L(1), 0);

        Assert.Equal(L(3), tour.Next(L(5), 328)); // from L(5) she sees nothing that comes back: no hold to weigh the walk against
        Assert.Equal(TourPurpose.Presumed, tour.Purpose);
        Assert.Equal((0, 0), (tour.WorthHolds, tour.WorthWalks));
    }

    /// <summary>The top's three slaves killed at 0 (due at 660 s); the low's guards of L(1) and L(3) at 300 s (due at 630 s), and of L(5) at <paramref name="lastLow"/>.</summary>
    private static (GroundTour Off, GroundTour On) ReturnDue(double lastLow, ILogSink? log = null)
    {
        var off = Tour(WalkWorthMode.Off);
        var on = Tour(WalkWorthMode.On, log);
        foreach (var tour in new[] { off, on })
        {
            tour.Killed(Slave, T(1), 0);
            tour.Killed(Slave, T(2), 0);
            tour.Killed(Slave, T(2), 0);
            tour.Killed(Guard, L(1), 300);
            tour.Killed(Guard, L(3), 300);
            tour.Killed(Guard, L(5), lastLow);
        }

        return (off, on);
    }

    [Fact]
    public void On_a_timed_return_is_not_begun_when_as_many_come_back_on_her_own_storey_within_its_window()
    {
        var log = new RecordingLogSink();
        var (off, on) = ReturnDue(lastLow: 300, log); // the low's three due at 630 s, the top's three at 660 s: both within the return's window (to 664 s)

        Assert.Equal(T(1), off.Next(L(1), 600)); // the tour of before: the top's slot is due within the walk back plus the margin
        Assert.Equal(TourPurpose.Return, off.Purpose);

        Assert.NotEqual(TourPurpose.Return, PurposeAt(on, L(1), 600));
        Assert.False(on.Returning);
        Assert.Equal(0, on.Returns);
        Assert.Contains(log.Lines, l => l.Contains("tour: walk worth: the timed return for slot 0 in 0x0A0A0101 (due in 60 s, the walk back 4 s) is not begun: within its window of 64 s 3 hunted slot(s) of 'top' stand or come back, against 3 of 'low', where she stands (m6-walk-worth)", StringComparison.Ordinal));
    }

    [Fact]
    public void On_a_timed_return_whose_kill_comes_after_a_respawn_in_view_is_a_hold()
    {
        var (off, on) = ReturnDue(lastLow: 400); // L(5)'s due at 730 s, past the window: 3 of the top's come back in it, 2 of the low's

        Assert.Equal(T(1), off.Next(L(1), 600));
        Assert.Equal(TourPurpose.Return, off.Purpose);

        Assert.Equal(L(1), on.Next(L(1), 600)); // the return's kill comes at 660 s, the respawns in view at 630 s
        Assert.Equal(TourPurpose.Hold, on.Purpose);
        Assert.Contains("is due in 30 s (phase unknown: the latest tick), no later than the walk to 0x0A0A0101 (purpose return", on.PurposeNote, StringComparison.Ordinal);
        Assert.Contains("then 56 s for its due time", on.PurposeNote, StringComparison.Ordinal);
        Assert.Equal(1, on.WorthHolds);
    }

    [Fact]
    public void On_a_timed_return_set_aside_lets_a_living_target_in_reach_be_weighed_and_walked_to()
    {
        // Run 20, 14:15:37 UTC: the timed return lost to a respawn in view due no later, and she held while living targets stood 41 to 44 m away. Here: the top's three due at 660 s (the return's slot), the low's L(1) and
        // L(3), in her view, at 659 s, L(5)'s at 730 s; a living Guard that walked off its slot stands in L(4), 30 m away (2.9 s at 10.4 m/s).
        var tour = Tour(WalkWorthMode.On);
        tour.Killed(Slave, T(1), 0);
        tour.Killed(Slave, T(2), 0);
        tour.Killed(Slave, T(2), 0);
        tour.Killed(Guard, L(1), 329);
        tour.Killed(Guard, L(3), 329);
        tour.Killed(Guard, L(5), 400);
        tour.Look(L(1), GroundTourPurposeTests.Table(GroundTourPurposeTests.Creature(0x80000F11, Guard, L(4), "Guard")), 600);

        Assert.Equal(L(4), tour.Next(L(1), 600));
        Assert.Equal(TourPurpose.Seen, tour.Purpose);
        Assert.Equal(0x80000F11u, tour.PurposeGuid);
        Assert.StartsWith("a living Guard 0x80000F11 in 0x0A0A0204, 30 m on the room graph; weighed first and set aside", tour.PurposeNote, StringComparison.Ordinal);
        Assert.Contains("the walk to 0x0A0A0101 (purpose return: the timed return 1:", tour.PurposeNote, StringComparison.Ordinal);
        Assert.True(tour.Returning); // the return is weighed again at the next asking
        Assert.Equal((0, 1), (tour.WorthHolds, tour.WorthWalks));
    }

    private static TourPurpose PurposeAt(GroundTour tour, uint from, double now)
    {
        tour.Next(from, now);
        return tour.Purpose;
    }

    [Fact]
    public void Report_walks_as_before_and_logs_each_walk_it_would_replace()
    {
        var log = new RecordingLogSink();
        var tour = TwoDeadInView(WalkWorthMode.Report, log);

        Assert.Equal(L(5), tour.Next(L(1), 328));
        Assert.Equal(TourPurpose.Presumed, tour.Purpose);
        Assert.Contains(log.Lines, l => l.Contains("tour: walk worth (report-only): the hold would wait here in 0x0A0A0201 instead: the walk to 0x0A0A0205 (purpose presumed", StringComparison.Ordinal) && l.EndsWith("(m6-walk-worth)", StringComparison.Ordinal));
        Assert.Equal((0, 1), (tour.WorthHolds, tour.WorthPassed));
    }

    [Fact]
    public void Off_is_the_tour_of_before_and_logs_nothing_of_it()
    {
        var log = new RecordingLogSink();
        var tour = TwoDeadInView(WalkWorthMode.Off, log);
        var plain = new GroundTour(Build(), Metres, NullLogSink.Instance, visible: cell => cell == L(1) ? [L(3)] : null) { Her = RunsAt278() };
        plain.Killed(Guard, L(1), 0);
        plain.Killed(Guard, L(3), 0);

        Assert.Equal(plain.Next(L(1), 328), tour.Next(L(1), 328));
        Assert.Equal(plain.Purpose, tour.Purpose);
        Assert.Null(tour.WorthFields);
        Assert.DoesNotContain(log.Lines, l => l.Contains("m6-walk-worth", StringComparison.Ordinal));
    }

    [Fact]
    public void The_option_defaults_to_on_and_takes_off_and_report()
    {
        Assert.Equal(WalkWorthMode.On, FightOptions.FromArguments([]).WalkWorth); // the owner's ruling of 2026-11-22 (section 195.3)
        Assert.Equal(WalkWorthMode.Off, FightOptions.FromArguments(CommandLineArgument.ParseAll(["--fight-walk-worth=off"])).WalkWorth);
        Assert.Equal(WalkWorthMode.Report, FightOptions.FromArguments(CommandLineArgument.ParseAll(["--fight-walk-worth=report"])).WalkWorth);
        Assert.DoesNotContain("walk_worth", FightOptions.FromArguments([]).ToString(), StringComparison.Ordinal);
        Assert.Contains("walk_worth=report", FightOptions.FromArguments(CommandLineArgument.ParseAll(["--fight-walk-worth=report"])).ToString(), StringComparison.Ordinal);
    }
}

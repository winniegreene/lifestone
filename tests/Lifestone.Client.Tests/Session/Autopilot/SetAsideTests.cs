using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The set-aside memory (<see cref="SetAsides"/>, docs/session.md section 213), pure: a failure sets its objective aside for one buff cycle, never for the run; at the cycle's end it is handed back once; a second failure
/// counts on and starts the time again; a restart and a re-seat carry the time left and the count.
/// </summary>
public sealed class SetAsideTests
{
    private const string Key = "atlan-wand";
    private const string Stop = "failed:quest:atlan-wand:give:no-answer";
    private const double Cycle = SetAsides.CycleSeconds;

    [Fact]
    public void The_length_is_the_codes_own_buff_cycle() => Assert.Equal(BuffOptions.OneBuffCycleSeconds, SetAsides.CycleSeconds);

    [Fact]
    public void A_failure_stands_inside_the_cycle_ends_at_its_end_and_is_handed_back_once()
    {
        const double At = 1000;
        var asides = new SetAsides();
        Assert.False(asides.Stands(Key, At));
        Assert.Equal(0, asides.Failures(Key));
        Assert.Empty(asides.Texts(At));
        Assert.Null(asides.Carry(At));

        var aside = asides.Fail(Key, Stop, At);
        Assert.Equal(new SetAside(Key, Stop, At, At + Cycle, 1), aside);
        (double Now, bool Stands, int Minutes)[] table =
        [
            (At, true, 45), // the frame it failed
            (At + 1, true, 45), // rounded up: never "in 0 minutes" while it stands
            (At + (Cycle / 2), true, 23),
            (At + Cycle - 60, true, 1),
            (At + Cycle - 0.25, true, 1), // the last frame inside
            (At + Cycle, false, 0), // at its end
            (At + Cycle + 3600, false, 0),
        ];
        foreach (var (now, stands, minutes) in table)
        {
            Assert.True(asides.Stands(Key, now) == stands && aside.MinutesLeft(now) == minutes, $"at +{now - At:0.##} s: stands={asides.Stands(Key, now)} minutes={aside.MinutesLeft(now)}");
            Assert.Equal(stands, asides.Texts(now).ContainsKey(Key));
            Assert.Equal(stands ? aside : null, asides.Standing(Key, now));
        }

        Assert.Equal($"{Stop}, failure 1 of this run; set aside for one buff cycle and weighed again in 23 min", aside.Text(At + (Cycle / 2)));
        Assert.Empty(asides.TakeBack(At + Cycle - 0.25)); // nothing is handed back inside the cycle
        Assert.Equal([aside], asides.TakeBack(At + Cycle));
        Assert.Empty(asides.TakeBack(At + Cycle + 1)); // once
        Assert.Equal(1, asides.Failures(Key)); // the count stays for the run
        Assert.False(asides.Stands("another", At)); // a key that never failed
    }

    [Fact]
    public void A_second_failure_counts_on_starts_the_time_again_and_is_handed_back_again()
    {
        var asides = new SetAsides();
        asides.Fail(Key, Stop, 0);
        Assert.Single(asides.TakeBack(Cycle));

        var second = asides.Fail(Key, Stop + ":again", Cycle + 100);
        Assert.Equal((2, Cycle + 100 + Cycle, Stop + ":again"), (second.Failures, second.Until, second.Stop));
        Assert.True(asides.Stands(Key, Cycle + 100 + Cycle - 1));
        Assert.Empty(asides.TakeBack(Cycle + 200));
        Assert.Equal([second], asides.TakeBack(Cycle + 100 + Cycle));

        // a failure inside a standing set-aside (an order's one retry after a cut) counts on too
        var third = asides.Fail(Key, Stop, 3 * Cycle);
        var fourth = asides.Fail(Key, Stop, (3 * Cycle) + 10);
        Assert.Equal((3, 4), (third.Failures, fourth.Failures));
        Assert.Equal((3 * Cycle) + 10 + Cycle, fourth.Until);
    }

    [Fact]
    public void A_hand_over_carries_the_time_left_and_the_count_onto_the_next_runs_clock()
    {
        var villa = SetAsides.VillaKey(WritHandInStation.StationName);
        Assert.Equal(WritHandInStation.StationName, SetAsides.VillaStepOf(villa));
        Assert.Null(SetAsides.VillaStepOf(Key));

        var first = new SetAsides();
        first.Fail(Key, Stop, 100);
        first.Fail(Key, Stop, 200); // twice
        first.Fail(villa, "failed:villa:writ-hand-in:agent-unreached", 0);
        Assert.Single(first.TakeBack(Cycle)); // the villa step's cycle has passed; the wand's has 200 s left
        var carry = first.Carry(Cycle)!;
        Assert.Equal([new SetAsideCarry(Key, Stop, 200, 2), new SetAsideCarry(villa, "failed:villa:writ-hand-in:agent-unreached", 0, 1)], carry);

        // the next run's clock reads another time: the time left is counted from where it takes the carry
        const double Taken = 50_000;
        var next = new SetAsides();
        var standing = Assert.Single(next.Restore(carry, Taken));
        Assert.Equal((Key, Stop, Taken + 200, 2), (standing.Key, standing.Stop, standing.Until, standing.Failures));
        Assert.True(next.Stands(Key, Taken + 199.75));
        Assert.False(next.Stands(Key, Taken + 200));
        Assert.False(next.Stands(villa, Taken)); // weighed again before the hand-over: only its count came
        Assert.Equal(1, next.Failures(villa));
        Assert.Empty(next.TakeBack(Taken + 100)); // the villa step is not handed back a second time
        Assert.Equal([standing], next.TakeBack(Taken + 200));
        Assert.Equal(3, next.Fail(Key, Stop, Taken + 300).Failures); // the chain's count goes on
        Assert.Equal(2, next.Fail(villa, "failed:villa:writ-hand-in:agent-unreached", Taken + 300).Failures);

        // a key the run already holds keeps its own time: a carry never shortens or restarts it
        var own = new SetAsides();
        var held = own.Fail(Key, Stop, 10);
        Assert.Empty(own.Restore(carry, 20));
        Assert.Equal(held, own.Standing(Key, 20));
        Assert.Empty(new SetAsides().Restore(null, 0));
    }

    /// <summary>A hand-over is taken later on the same session clock than it was made: the seconds gone come off the time left, so the set-aside ends when it would have.</summary>
    [Fact]
    public void A_hand_over_taken_later_on_the_same_clock_ends_the_set_aside_when_it_would_have_ended()
    {
        var first = new SetAsides();
        var aside = first.Fail(Key, Stop, 100);
        const double Ended = 1000;
        first.Fail("soon", "failed:quest:soon:x", Ended - Cycle + 30); // 30 s left at the carry
        var carry = first.Carry(Ended)!;

        (double Gap, bool WandStands, double WandUntil, bool SoonStands)[] table =
        [
            (0, true, aside.Until, true),
            (20, true, aside.Until, true), // the wand's end does not move with the gap
            (30, true, aside.Until, false), // the short one ran out in the gap
            (400, true, aside.Until, false),
            (double.NaN, true, Ended + (aside.Until - Ended), true), // an unreadable gap takes nothing off
            (-5, true, Ended - 5 + (aside.Until - Ended), true), // a clock that reads earlier takes nothing off either
        ];
        foreach (var (gap, wandStands, wandUntil, soonStands) in table)
        {
            var taken = double.IsNaN(gap) ? Ended : Ended + gap;
            var next = new SetAsides();
            var standing = next.Restore(carry, taken, gap);
            Assert.True(next.Stands(Key, taken) == wandStands && next.Stands("soon", taken) == soonStands, $"gap {gap}: wand={next.Stands(Key, taken)} soon={next.Stands("soon", taken)}");
            Assert.Equal(wandUntil, next.Standing(Key, taken)!.Until, 6);
            Assert.Equal(soonStands ? 2 : 1, standing.Count);
            // one whose time ran out in the gap is handed back once by the next read, so its weighed-again line is written
            Assert.Equal(soonStands ? [] : ["soon"], next.TakeBack(taken).Select(a => a.Key));
            Assert.Empty(next.TakeBack(taken));
            Assert.Equal((Stop, 1), (next.Last(Key)!.Stop, next.Last(Key)!.Failures));
        }

        Assert.Null(new SetAsides().Last(Key));
    }

    [Fact]
    public void A_gated_failure_stands_past_every_buff_cycle_until_released_and_is_carried_for_one_cycle()
    {
        var asides = new SetAsides();
        var gated = asides.FailGated(Key, "failed:quest:atlan-wand:go:quest-gate:x", 1000);
        Assert.True(gated.Gated);
        foreach (var later in new[] { 1000.0, 1000 + Cycle, 1000 + (10 * Cycle) })
        {
            Assert.True(asides.Stands(Key, later), $"at +{later - 1000:0} s");
        }

        Assert.Empty(asides.TakeBack(1000 + (10 * Cycle))); // no buff cycle hands it back
        Assert.Contains("until the quest its portal asks is held", gated.Text(2000), StringComparison.Ordinal);
        Assert.Equal(Cycle, Assert.Single(asides.Carry(5000)!).SecondsLeft); // the checkpoint holds a finite time
        Assert.False(asides.Release("another"));
        Assert.True(asides.Release(Key));
        Assert.False(asides.Stands(Key, 2000));
        Assert.Empty(asides.TakeBack(2000)); // released by the caller's own line, not handed back as a passed cycle
        Assert.Equal(1, asides.Failures(Key));
        Assert.False(asides.Release(Key));
        Assert.Equal(2, asides.Fail(Key, Stop, 3000).Failures); // a later ordinary failure counts on
    }
}

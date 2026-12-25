using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>One run of swings against ACE's melee loop (<see cref="SwingScriptRig"/>): every end it can have, and that nothing is ever sent while the server holds a target.</summary>
public sealed class SwingRunTests
{
    private const float Power = 0.5f;
    private readonly SwingScriptRig _rig = new();
    private readonly SwingRun _run;

    public SwingRunTests() => _run = new SwingRun(_rig, _rig.Log);

    private bool Start(uint target = SwingScriptRig.Target) => _run.Start(new SwingRequest(target, AttackHeight.Medium, Power), _rig.Now);

    private void Until(Func<bool> reached, double seconds = 10) => _rig.Run(_run, seconds, reached);

    /// <summary>Runs to the end and checks what holds for every run: the server swallowed nothing, holds nothing any more, and the report counts the attacks on the wire.</summary>
    private SwingReport UntilEnded(SwingEnd end, int asks, int cancels, double seconds = 30)
    {
        _rig.Run(_run, seconds, () => _run.State == SwingState.Ended);
        Assert.Equal((end, asks, cancels), (_run.Report.End, _rig.Asks, _rig.Cancels));
        Assert.Equal((false, 0u, 0), (_run.ServerHolds, _rig.Held, _rig.Swallowed));
        Assert.Contains(_rig.Lines, l => l.Contains($"over, {end}: {_run.Report.Why}", StringComparison.Ordinal));
        return _run.Report;
    }

    private void UntilAskedAfterTheSecondEnd() => Until(() =>
    {
        Assert.True(_rig.SecondEnds == 1 || (_run.State == SwingState.Asked && _rig.Asks == 1));
        return _rig.Asks == 2;
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_target_is_turned_to_or_charged_and_killed_by_a_blow_that_sends_no_hit_message(bool charges)
    {
        _rig.Ways.Enqueue(charges ? Way.Charge : Way.Turn);
        _rig.Blows.Enqueue(Blow.Hit);
        _rig.Blows.Enqueue(Blow.Evaded);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.Equal(SwingState.Idle, _run.State);
        Assert.True(Start());
        var seen = new List<SwingState> { _run.State };
        Until(
            () =>
            {
                if (seen[^1] != _run.State)
                {
                    seen.Add(_run.State);
                }

                Assert.Equal(_run.State != SwingState.Ended, _run.ServerHolds);
                return _run.State == SwingState.Ended;
            },
            30);

        Assert.Equal([SwingState.Asked, SwingState.Approaching, SwingState.Swinging, SwingState.Ended], seen);
        Assert.Equal(0, _rig.Me.Taps); // a body that arrived by itself is left alone
        Assert.Equal(new SwingReport(SwingEnd.Killed, Sends: 1, Swings: 3, Hits: 1, Evades: 1, Damage: 12, ChargeCuts: 0, BusyRetries: 0, Code: 0, "dead by his blow"), UntilEnded(SwingEnd.Killed, asks: 1, cancels: 0));
    }

    [Fact]
    public void The_next_target_waits_for_the_refill_on_the_server_and_is_asked_for_once()
    {
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 2f);
        _rig.Blows.Enqueue(Blow.Kill);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        Assert.Equal((0, 0L), (UntilEnded(SwingEnd.Killed, asks: 1, cancels: 0).Hits, _run.Report.Damage));

        Assert.True(Start(SwingScriptRig.Other));
        Assert.Equal(1, UntilEnded(SwingEnd.Killed, asks: 2, cancels: 0).Sends);
        Assert.Equal(SwingScriptRig.Other, _run.Target);
    }

    [Fact]
    public void A_charge_cut_short_is_asked_for_again_only_when_it_gained_three_metres()
    {
        _rig.Step(SwingScriptRig.Target, 3.9f);
        _rig.Ways.Enqueue(Way.ChargeCut);
        _rig.ChargeLeaves = 0.8f;
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        var report = UntilEnded(SwingEnd.Killed, asks: 2, cancels: 0);
        Assert.Equal((2, 1, 1), (report.Sends, report.ChargeCuts, report.Swings));
    }

    [Fact]
    public void A_charge_cut_short_that_gained_less_is_out_of_reach()
    {
        _rig.Step(SwingScriptRig.Target, 3.9f);
        _rig.Ways.Enqueue(Way.ChargeCut);
        _rig.ChargeLeaves = 1.0f;
        Assert.True(Start());
        var report = UntilEnded(SwingEnd.OutOfReach, asks: 1, cancels: 0);
        Assert.Equal((1, 0x3Du), (report.ChargeCuts, report.Code));
    }

    [Fact]
    public void A_busy_server_is_asked_again_after_a_second()
    {
        _rig.Busy(2.5);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        var asked = new List<double>();
        Until(
            () =>
            {
                if (_rig.Asks > asked.Count)
                {
                    asked.Add(_rig.Now);
                }

                return _run.State == SwingState.Ended;
            },
            30);

        Assert.Equal(3, UntilEnded(SwingEnd.Killed, asks: 4, cancels: 0).BusyRetries);
        Assert.All(asked.Zip(asked.Skip(1)), t => Assert.InRange(t.Second - t.First, HuntScenario.AttackBusyRetrySeconds, HuntScenario.AttackBusyRetrySeconds + 0.2));
    }

    [Fact]
    public void A_server_that_stays_busy_refuses_the_run_after_four_retries()
    {
        _rig.Busy(60);
        Assert.True(Start());
        var report = UntilEnded(SwingEnd.Refused, asks: 1 + HuntScenario.MaxAttackBusyRetries, cancels: 0);
        Assert.Equal((HuntScenario.MaxAttackBusyRetries, 0x1Du), (report.BusyRetries, report.Code));
    }

    [Fact]
    public void A_target_the_server_will_not_swing_at_is_refused_after_two_asks()
    {
        _rig.Refusals = 2;
        Assert.True(Start());
        Assert.Equal(0, UntilEnded(SwingEnd.Refused, asks: 2, cancels: 0).Swings);
    }

    [Fact]
    public void Asks_without_a_swing_count_only_in_a_row()
    {
        _rig.Refusals = 1;
        Assert.True(Start());
        for (var swings = 1; swings <= 2; swings++)
        {
            Until(() => _run.Report.Swings == swings);
            (_rig.StepsOff, _rig.Refusals) = (true, 1);
        }

        _rig.Blows.Enqueue(Blow.Hit);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.Equal((6, 3), (UntilEnded(SwingEnd.Killed, asks: 6, cancels: 0).Sends, _run.Report.Swings));
    }

    [Fact]
    public void A_server_that_ended_with_the_target_alive_in_reach_is_asked_again_in_the_same_run()
    {
        Assert.True(Start());
        Until(() => _run.Report.Swings == 2);
        _rig.StepsOff = true;
        _rig.Blows.Enqueue(Blow.Hit);
        _rig.Blows.Enqueue(Blow.Kill);
        Until(() => _rig.Asks == 2, 30);
        var report = UntilEnded(SwingEnd.Killed, asks: 2, cancels: 0);
        Assert.Equal((2, 0), (report.Sends, report.BusyRetries));
    }

    [Theory]
    [InlineData(5.0f, true)]
    [InlineData(2.0f, false)]
    public void A_target_that_left_the_reach_or_the_line_is_the_callers_to_walk_to(float gap, bool clear)
    {
        Assert.True(Start());
        Until(() => _run.Report.Swings == 1);
        _rig.Step(SwingScriptRig.Target, clear ? gap : 5.0f);
        Until(() => _rig.Held == 0);
        if (!clear)
        {
            _rig.Step(SwingScriptRig.Target, gap);
            _rig.LineClear = false;
        }

        Assert.Equal(1, UntilEnded(SwingEnd.OutOfReach, asks: 1, cancels: 0).Swings);
    }

    [Fact]
    public void Stop_while_he_turns_ends_at_once_and_the_next_start_waits_for_the_second_end()
    {
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 2f);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        Until(() => _run.State == SwingState.Approaching);
        _run.Stop("another one is nearer", _rig.Now);
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 0.3);

        Assert.True(Start(SwingScriptRig.Other));
        UntilAskedAfterTheSecondEnd();
        Assert.Contains(_rig.Lines, l => l.Contains("a second time", StringComparison.Ordinal));
        Assert.Equal(1, UntilEnded(SwingEnd.Killed, asks: 2, cancels: 1).Sends);
    }

    [Fact]
    public void Stop_in_a_charge_also_stops_his_body()
    {
        _rig.Ways.Enqueue(Way.Charge);
        Assert.True(Start());
        Until(() => _rig.Me.Moving);
        Until(() => _run.State == SwingState.Approaching);
        _run.Stop("he flees", _rig.Now);
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 1);
        Assert.Equal((false, 1), (_rig.Me.Moving, _rig.Me.Taps));

        // A charge leaves nothing behind on the server: the next start goes out at once.
        Assert.True(Start());
        Until(() => _rig.Asks == 2, 0.2);
    }

    [Theory]
    [InlineData(true, 0.6)]
    [InlineData(false, SwingRun.StandSeconds)]
    public void A_run_is_over_when_his_body_stands_or_a_second_after_the_server_let_go(bool stands, double seconds)
    {
        _rig.Ways.Enqueue(Way.Charge);
        _rig.Me.RunsOn = true;
        Assert.True(Start());
        Until(() => _run.State == SwingState.Approaching && _rig.Me.Moving);
        _run.Stop("he flees", _rig.Now);
        Until(() => _rig.Me.Taps == 1, 1);
        var tapped = _rig.Now;
        _rig.Run(_run, 0.5);
        Assert.Equal((SwingState.Ending, false), (_run.State, _run.ServerHolds));

        _rig.Me.Moving = !stands;
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 1);
        Assert.InRange(_rig.Now - tapped, seconds - 0.15, seconds + 0.15);
        Assert.Equal(1, _rig.Me.Taps);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stop_in_a_swing_waits_for_the_swing_which_may_still_kill(bool kills)
    {
        _rig.Blows.Enqueue(kills ? Blow.Kill : Blow.Hit);
        Assert.True(Start());
        Until(() => _run.Report.Swings == 1);
        _run.Stop("he flees", _rig.Now);
        _run.Stop("he flees still", _rig.Now);
        Assert.Equal((SwingState.Ending, true), (_run.State, _run.ServerHolds));
        _rig.Run(_run, SwingScriptRig.SwingSeconds / 2);
        Assert.Equal((SwingState.Ending, true), (_run.State, _run.ServerHolds));
        Assert.Equal(1, UntilEnded(kills ? SwingEnd.Killed : SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 1).Swings);
        Assert.Equal(0, _rig.SecondEnds);
    }

    [Fact]
    public void Stop_in_the_refill_ends_at_once_and_the_next_start_waits_for_the_second_end()
    {
        Assert.True(Start());
        Until(() => _rig.Attack.State == AttackSequenceState.SwingOver);
        _run.Stop("he drinks", _rig.Now);
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 0.3);

        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        UntilAskedAfterTheSecondEnd();
        UntilEnded(SwingEnd.Killed, asks: 2, cancels: 1);
    }

    [Fact]
    public void A_second_end_that_crosses_the_next_attack_does_not_count_against_it()
    {
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 2f);
        Assert.True(Start());
        Until(() => _rig.Attack.State == AttackSequenceState.SwingOver);
        _run.Stop("another one is nearer", _rig.Now);
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 0.3);

        // The server sent it in time and the client gets it after the next attack went out, before any sign of that one.
        _rig.LateEndDelay = (Power * SwingHold.FullRefillSeconds) + SwingHold.LateSlackSeconds - 0.35;
        _rig.Silent = true;
        Assert.True(Start(SwingScriptRig.Other));
        Until(() => _rig.Asks == 2);
        Until(() => _rig.LateEndsRead == 1);
        Assert.Equal((SwingState.Asked, true, SwingScriptRig.Other), (_run.State, _run.ServerHolds, _run.Target));
        _rig.Silent = false;
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.Equal(1, UntilEnded(SwingEnd.Killed, asks: 2, cancels: 1).Sends);
    }

    [Fact]
    public void An_end_taken_for_one_that_never_comes_holds_him_no_longer_than_a_refill()
    {
        // The server ends the first attack by itself as the cancel goes out, so it sends no second end. It refuses the next attack with a bare end message, which looks like that second one.
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 2f);
        Assert.True(Start());
        Until(() => _rig.Attack.State == AttackSequenceState.SwingOver);
        _run.Stop("another one is nearer", _rig.Now);
        _rig.EndsAsTheClientSends();
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 0.3);

        _rig.Refusals = 1;
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start(SwingScriptRig.Other));
        Until(() => _rig.Asks == 2, 1);
        Until(() => _rig.Asks == 3, SwingHold.FullRefillSeconds + (2 * SwingHold.LateSlackSeconds) + 0.3);
        var report = UntilEnded(SwingEnd.Killed, asks: 3, cancels: 2);
        Assert.Equal((2, 1), (report.Sends, report.Swings));
        Assert.Equal(0, _rig.SecondEnds);
    }

    [Fact]
    public void A_server_that_took_the_attack_and_says_nothing_for_seconds_lets_go_before_the_next_ask()
    {
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 2f);
        Assert.True(Start());
        Until(() => _rig.Attack.State == AttackSequenceState.SwingOver);
        _run.Stop("another one is nearer", _rig.Now);
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 0.3);

        _rig.LateEndDelay = (Power * SwingHold.FullRefillSeconds) + SwingHold.LateSlackSeconds - 0.35;
        _rig.Silent = true;
        Assert.True(Start(SwingScriptRig.Other));
        Until(() => _rig.LateEndsRead == 1);
        Until(() => _rig.Asks == 3, 2);
        Assert.Equal((2, 0), (_rig.Cancels, _rig.Swallowed));
        _rig.Silent = false;
        _rig.Blows.Enqueue(Blow.Kill);
        UntilEnded(SwingEnd.Killed, asks: 3, cancels: 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_kit_and_a_drink_end_the_swings_without_a_cancel(bool kit)
    {
        Assert.True(Start());
        Until(() => _run.Report.Swings == 1);
        var used = kit ? _rig.UseKit(2.5) : _rig.Drink(2.5);
        Assert.Contains("busy", UntilEnded(SwingEnd.Interrupted, asks: 1, cancels: 0, seconds: 3).Why, StringComparison.Ordinal);
        Assert.False(used.IsCompleted);

        Assert.False(Start());
        Assert.Equal(SwingEnd.NotCarriedOut, _run.Report.End);
        Until(() => used.IsCompleted);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        UntilEnded(SwingEnd.Killed, asks: 2, cancels: 0);
    }

    [Fact]
    public void A_charge_his_body_gives_up_on_is_stopped_and_out_of_reach()
    {
        _rig.Ways.Enqueue(Way.ChargeBlocked);
        Assert.True(Start());
        Assert.Contains("blocked", UntilEnded(SwingEnd.OutOfReach, asks: 1, cancels: 1).Why, StringComparison.Ordinal);
    }

    [Fact]
    public void After_a_charge_that_got_stuck_he_swings_from_another_place_and_never_asks_from_the_same_one()
    {
        _rig.Ways.Enqueue(Way.ChargeBlocked);
        Assert.True(Start());
        UntilEnded(SwingEnd.OutOfReach, asks: 1, cancels: 1);
        for (var i = 0; i < 20; i++)
        {
            _rig.Run(_run, 1);
            Assert.False(Start());
        }

        Assert.Equal((SwingEnd.NotCarriedOut, 1), (_run.Report.End, _rig.Asks));
        var stand = SwingReach.StandFor(_rig, SwingScriptRig.Target)!.Value;
        Assert.NotEqual(_rig.Me.Position, stand);
        _rig.Me.At = stand;
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        UntilEnded(SwingEnd.Killed, asks: 2, cancels: 1);
    }

    [Fact]
    public void An_attack_the_server_swallowed_is_never_sent_again()
    {
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 2f);
        _rig.HoldsUnseen(SwingScriptRig.Other);
        Assert.True(Start());
        _rig.Run(_run, 60, () => _run.State == SwingState.Ended);
        Assert.Equal((SwingEnd.Stalled, 1, 1, 1), (_run.Report.End, _rig.Asks, _rig.Swallowed, _rig.Cancels));
        Assert.Equal((false, 0u), (_run.ServerHolds, _rig.Held));
        Assert.Contains(_rig.Log.Entries, e => e.Category == "swing" && e.Severity == LogSeverity.Warning && e.Message.Contains("no word from the server", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_target_that_dies_or_goes_before_the_first_swing_is_let_go(bool charges, bool vanishes)
    {
        _rig.Ways.Enqueue(charges ? Way.Charge : Way.Turn);
        Assert.True(Start());
        Until(() => _run.State == SwingState.Approaching);
        if (vanishes)
        {
            _rig.Vanishes(SwingScriptRig.Target);
        }
        else
        {
            _rig.Dies(SwingScriptRig.Target);
        }

        Assert.Equal((1, 0), (UntilEnded(SwingEnd.TargetGone, asks: 1, cancels: 1, seconds: 2).Sends, _run.Report.Swings));
    }

    [Fact]
    public void A_target_that_dies_by_something_else_between_two_swings_is_gone_and_no_kill()
    {
        Assert.True(Start());
        Until(() => _rig.Attack.State == AttackSequenceState.SwingOver);
        _rig.Dies(SwingScriptRig.Target);
        UntilEnded(SwingEnd.TargetGone, asks: 1, cancels: 0);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void When_he_dies_the_run_ends_and_asks_no_more(bool motion, bool swinging)
    {
        Assert.True(Start());
        Until(() => swinging ? _run.Report.Swings == 1 : _run.State == SwingState.Approaching);
        _rig.HeDies(motion);
        Assert.Equal((1, "he is dead"), (UntilEnded(SwingEnd.Interrupted, asks: 1, cancels: 1, seconds: 2).Sends, _run.Report.Why));

        Assert.False(Start());
        Assert.Equal((SwingEnd.NotCarriedOut, "he is dead"), (_run.Report.End, _run.Report.Why));
        Assert.DoesNotContain(_rig.Log.Entries, e => e.Category == "swing" && e.Severity == LogSeverity.Warning);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void When_he_leaves_the_world_the_server_holds_nothing_for_him(bool stopping)
    {
        Assert.True(Start());
        Until(() => _run.Report.Swings == 1);
        if (stopping)
        {
            _run.Stop("he flees", _rig.Now);
            _rig.A.Tick(); // the cancel is on its way
        }

        _rig.LeavesTheWorld();
        Assert.False(_run.ServerHolds);
        UntilEnded(stopping ? SwingEnd.Stopped : SwingEnd.Interrupted, asks: 1, cancels: stopping ? 1 : 0, seconds: 0.2);
        Assert.False(Start());
        Assert.Equal((SwingEnd.NotCarriedOut, "he is not in the world"), (_run.Report.End, _run.Report.Why));
        Assert.DoesNotContain(_rig.Log.Entries, e => e.Category == "swing" && e.Severity == LogSeverity.Warning);
    }

    [Theory]
    [InlineData("stepped")]
    [InlineData("dropped")]
    [InlineData("left")]
    public void A_run_nobody_stepped_to_its_end_leaves_the_next_runs_attack_alone(string then)
    {
        // Both creatures have one name, so only the attack tells whose blow it was.
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.TargetName, 2f);
        _rig.Blows.Enqueue(Blow.Hit);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        _rig.Run(null, 30, () => !_rig.Lives(SwingScriptRig.Target) && _rig.Held == 0);

        using var next = new SwingRun(_rig, _rig.Log);
        _rig.Ways.Enqueue(Way.Charge);
        _rig.Blows.Enqueue(Blow.Hit);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(next.Start(new SwingRequest(SwingScriptRig.Other, AttackHeight.Medium, Power), _rig.Now));
        _rig.Run(next, 10, () => _rig.Me.Moving);
        if (then == "stepped")
        {
            Assert.Equal(SwingState.Ended, _run.Step(_rig.Now));
        }
        else if (then == "dropped")
        {
            _run.Dispose();
        }

        Assert.Equal((true, true), (_rig.Me.Moving, next.ServerHolds));
        _rig.Run(next, 30, () => next.State == SwingState.Ended);
        Assert.Equal((SwingEnd.Killed, 1, 2, 1), (next.Report.End, next.Report.Sends, next.Report.Swings, next.Report.Hits));
        Assert.Equal(SwingState.Ended, _run.Step(_rig.Now));
        Assert.Equal((then == "dropped" ? SwingEnd.Stopped : SwingEnd.Killed, 1, 2, 1), (_run.Report.End, _run.Report.Sends, _run.Report.Swings, _run.Report.Hits));
        Assert.Equal((2, 0, 0), (_rig.Asks, _rig.Cancels, _rig.Me.Taps));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_run_dropped_in_the_middle_lets_go_with_one_cancel_and_the_next_waits_for_it(bool swinging)
    {
        Assert.True(Start());
        Until(() => swinging ? _run.Report.Swings == 1 : _run.State == SwingState.Approaching);
        _run.Dispose();
        _run.Dispose();
        using var next = new SwingRun(_rig, _rig.Log);
        Assert.Equal((true, SwingState.Idle), (next.ServerHolds, next.State));
        Assert.False(next.Start(new SwingRequest(SwingScriptRig.Target, AttackHeight.High, 1f), _rig.Now));
        Assert.Equal(SwingEnd.NotCarriedOut, next.Report.End);

        _rig.Run(next, 5, () => !next.ServerHolds);
        _rig.Blows.Clear();
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(next.Start(new SwingRequest(SwingScriptRig.Target, AttackHeight.High, 1f), _rig.Now));
        _rig.Run(next, 10, () => next.State == SwingState.Ended);
        Assert.Equal((SwingEnd.Killed, 2, 1, 0), (next.Report.End, _rig.Asks, _rig.Cancels, _rig.Swallowed));
    }

    [Fact]
    public void A_server_that_does_not_answer_the_stop_stalls_the_run_after_five_seconds()
    {
        Assert.True(Start());
        Until(() => _run.Report.Swings == 1);
        _rig.Deaf = true;
        var at = _rig.Now;
        _run.Stop("he flees", at);
        _rig.Run(_run, 10, () => _run.State == SwingState.Ended);
        Assert.Equal((SwingEnd.Stalled, false), (_run.Report.End, _run.ServerHolds));
        Assert.InRange(_rig.Now - at, ActionPolicy.CancelAttackSeconds, ActionPolicy.CancelAttackSeconds + 0.3);
        Assert.Contains(_rig.Log.Entries, e => e.Category == "swing" && e.Severity == LogSeverity.Warning && e.Message.Contains("did not answer the stop", StringComparison.Ordinal));
    }

    [Fact]
    public void A_kill_whose_end_message_never_comes_is_a_kill_after_one_cancel()
    {
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        Until(() => !_rig.Lives(SwingScriptRig.Target));
        _rig.Forgets();
        var at = _rig.Now;
        Until(() => _run.State == SwingState.Ended, 20);
        Assert.Equal((SwingEnd.Killed, 1, 1), (_run.Report.End, _rig.Asks, _rig.Cancels));
        Assert.Equal(HuntScenario.KillDoneSeconds + ActionPolicy.CancelAttackSeconds, _rig.Now - at, 0.3);
    }

    [Fact]
    public void Nothing_is_sent_from_where_the_server_would_not_swing()
    {
        (string Why, Action Set, Action Clear)[] cases =
        [
            ("melee stance", () => _rig.A.Mode(1), () => _rig.A.Mode(2)),
            ("in the air", () => _rig.Me.Airborne = true, () => _rig.Me.Airborne = false),
            ("a walk is under way", () => _rig.Me.Moving = true, () => _rig.Me.Moving = false),
            ("not this run's", () => _rig.A.OwnMotion(AttackRig.SlashMed), () => _rig.A.Done(AttackRig.Over)),
            ("a walk is under way", () => Press(MotionCommands.WalkForward, true), () => Press(MotionCommands.WalkForward, false)),
            ("the server swings from 4.0 m", () => _rig.Step(SwingScriptRig.Target, 4.1f), () => _rig.Step(SwingScriptRig.Target, 3f)),
            ("something stands between", () => _rig.LineClear = false, () => _rig.LineClear = true),
            ("TODO(swing-reach-unknown)", () => _rig.BodiesKnown = false, () => _rig.BodiesKnown = true),
            ($"'{SwingScriptRig.OtherName}' stands between", () => _rig.Stands(SwingScriptRig.Other, SwingScriptRig.OtherName, ReducerHarness.Position(0x860201AD, 10, 21.8f)), () => _rig.Vanishes(SwingScriptRig.Other)),
            ("dead or gone", () => _rig.Dies(SwingScriptRig.Target), () => { }),
        ];
        foreach (var (why, set, clear) in cases)
        {
            var before = _rig.Lines.Count();
            set();
            for (var i = 0; i < 3; i++)
            {
                Assert.False(Start());
                Assert.Equal((SwingEnd.NotCarriedOut, SwingState.Ended, 0), (_run.Report.End, _run.State, _run.Report.Sends));
                Assert.Contains(why, _run.Report.Why, StringComparison.Ordinal);
                _rig.Run(_run, 0.1);
            }

            Assert.Equal(before + 1, _rig.Lines.Count()); // the same reason is said once
            Assert.Equal(why.StartsWith("TODO(", StringComparison.Ordinal), _rig.Log.Entries[^1].Severity == LogSeverity.Warning);
            clear();
        }

        Assert.Equal((0, 0), (_rig.Asks, _rig.Cancels));
    }

    private void Press(uint key, bool down)
    {
        var press = _rig.A.Api.Move.Command(key, down, ActionSource.Automation);
        _rig.Run(_run, 1, () => press.IsCompleted);
    }

    [Fact]
    public void A_posture_and_the_stop_key_are_no_walk()
    {
        foreach (var key in new[] { CombatStances.NonCombat, VitalsKeeper.LieCommand, MotionCommands.Ready })
        {
            Press(key, true);
        }

        Assert.Equal(0, _rig.A.Api.Move.AutomationHeld);
        Assert.True(Start());
    }

    [Fact]
    public void Targets_asked_for_in_turn_are_each_said_once()
    {
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 5f);
        _rig.LineClear = false;
        for (var i = 0; i < 20; i++)
        {
            Assert.False(Start(i % 2 == 0 ? SwingScriptRig.Target : SwingScriptRig.Other));
            _rig.Run(_run, 0.1);
        }

        Assert.Equal(2, _rig.Lines.Count());
    }

    [Fact]
    public void An_end_after_a_wait_is_said_though_the_same_reason_was_said_before()
    {
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 5f);
        Assert.True(Start());
        Until(() => _run.State == SwingState.Approaching);
        _run.Stop("another one is nearer", _rig.Now);
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 0.3);

        Assert.False(Start(SwingScriptRig.Other));
        _rig.Step(SwingScriptRig.Other, 3f);
        Assert.True(Start(SwingScriptRig.Other));
        _rig.Step(SwingScriptRig.Other, 5f);
        var lines = _rig.Lines.Count();
        Assert.Equal(SwingState.Ended, _run.Step(_rig.Now));
        Assert.Equal((SwingEnd.NotCarriedOut, 1), (_run.Report.End, _rig.Asks));
        Assert.Equal(lines + 1, _rig.Lines.Count());
    }

    [Fact]
    public void An_attack_the_action_layer_refuses_was_never_sent()
    {
        _rig.A.Api.KillSwitch = true;
        _ = Start();
        _rig.Run(_run, 1, () => _run.State == SwingState.Ended);
        Assert.Equal((SwingEnd.NotCarriedOut, 0, false), (_run.Report.End, _run.Report.Sends, _run.ServerHolds));
        Assert.Equal((0, 0), (_rig.Asks, _rig.Cancels));
    }

    [Fact]
    public void A_stop_under_the_kill_switch_reaches_the_server()
    {
        Assert.True(Start());
        Until(() => _run.Report.Swings == 1);
        _rig.A.Api.KillSwitch = true;
        _run.Stop("the switch is on", _rig.Now);
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1);
    }

    [Fact]
    public void A_stop_the_kill_switch_threw_away_goes_out_as_the_hosts()
    {
        _rig.Silent = true;
        Assert.True(Start());
        _rig.Run(_run, 0.3);
        _run.Stop("he flees", _rig.Now); // waits behind the attack, which has no answer yet
        Assert.Equal((1, 0), (_rig.Asks, _rig.Cancels));
        _rig.A.Api.KillSwitch = true;
        _rig.Run(_run, 0.3);
        _rig.Silent = false;
        UntilEnded(SwingEnd.Stopped, asks: 1, cancels: 1, seconds: 2);
    }

    [Fact]
    public void A_run_dropped_after_its_stop_sends_no_second_cancel()
    {
        Assert.True(Start());
        Until(() => _run.Report.Swings == 1);
        _run.Stop("he flees", _rig.Now);
        _run.Dispose();
        _rig.Run(null, 3);
        Assert.Equal((1, 0u), (_rig.Cancels, _rig.Held));
    }

    [Fact]
    public void A_start_while_a_run_is_under_way_changes_nothing()
    {
        _rig.Place(SwingScriptRig.Other, SwingScriptRig.OtherName, 2f);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        Until(() => _run.State == SwingState.Approaching);
        var lines = _rig.Lines.Count();
        Assert.False(Start(SwingScriptRig.Other));
        Assert.False(Start(SwingScriptRig.Other));
        Assert.Equal(lines + 1, _rig.Lines.Count());
        Assert.Equal((SwingScriptRig.Target, SwingEnd.None, SwingState.Approaching), (_run.Target, _run.Report.End, _run.State));
        UntilEnded(SwingEnd.Killed, asks: 1, cancels: 0);
    }

    [Fact]
    public void A_stop_before_the_attack_went_out_sends_nothing()
    {
        _rig.Busy(10);
        Assert.True(Start());
        Until(() => _run.Report.BusyRetries == 1);
        _run.Stop("he flees", _rig.Now);
        Assert.Equal((SwingEnd.Stopped, SwingState.Ended, 1, 0), (_run.Report.End, _run.State, _rig.Asks, _rig.Cancels));
    }

    [Fact]
    public void Every_line_names_the_target_the_distance_and_the_sends()
    {
        _rig.Busy(0.5);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.True(Start());
        UntilEnded(SwingEnd.Killed, asks: 2, cancels: 0);
        Assert.All(_rig.Lines, l => Assert.Matches(@"^'Adult Reedshark' 0x80000419, \d+\.\d m away, \d send\(s\): ", l));
        Assert.Equal(4, _rig.Lines.Count()); // asked, busy and its wait, asked again, over
    }
}

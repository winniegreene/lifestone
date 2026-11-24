using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;
using static Lifestone.Client.Tests.Session.Autopilot.LeaseLadderTests;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The hunt order's take at the scenario's safe points (docs/instructions.md section 3, the hunt row; section 16, the hunt lease): at the known state it arms the lease and the same frame's cycle check moves her by a normal rung change;
/// in a lull on the lease's own ground the fight is not stopped and counts at once; an end already met ends <c>already</c> (the runner's <c>done:already</c>) and arms nothing; and every refusal is a fact, named by its token. Every ground, level and count is a test
/// argument over the scripted world.
/// </summary>
public sealed class OrderHuntArmTests(ITestOutputHelper output)
{
    [Fact]
    public void Taken_at_the_known_state_it_arms_the_lease_and_the_same_frames_check_moves_her_to_its_ground()
    {
        var c = Climb(output);
        c.Press();
        var order = Hunt("k1", Quarters, HuntUntilKind.Kills, 100);
        Assert.Null(c.Logic.Scenario!.AskOrder(order)); // asked before the run's first known state on its ground

        c.Run(x => x.FightsOn(Quarters), frames: 4000);
        c.Print();

        Assert.True(c.FightsOn(Quarters), "she fights on the hunt's ground");
        Assert.Equal((ScenarioOrderState.Done, "lease-armed:" + Quarters, "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.Equal([Abode, Quarters], c.Grounds);
        Assert.Empty(c.Stopped);
        Assert.Equal("k1", c.Options.Leases.Steering?.Id);

        // the take at the known state on her rung's ground, then the cycle's check in the same step (no state change between): the move is the order's, never a wrong ground, and no fight on the Abode came between
        var lines = c.Lines.ToList();
        var armed = lines.FindIndex(l => l.StartsWith("autopilot order: k1 hunt tusker-quarters: done: lease-armed:tusker-quarters: ", StringComparison.Ordinal));
        var check = lines.FindIndex(Math.Max(armed, 0), l => l.StartsWith("ladder: check before (cycle ", StringComparison.Ordinal));
        var moved = lines.FindIndex(l => l.StartsWith("autopilot stop=rung-moved:abode", StringComparison.Ordinal));
        Assert.True(armed >= 0 && armed < check && check < moved, "the take, the cycle's check, then the stop");
        Assert.DoesNotContain(lines[armed..moved], l => l.StartsWith("autopilot state ", StringComparison.Ordinal) || l.StartsWith("autopilot fight", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("rung-ground-mismatch", StringComparison.Ordinal));
        Assert.Single(lines, l => l.StartsWith("ladder: move-on: level 39: the ordered hunt k1's rung change to tusker-quarters: ", StringComparison.Ordinal));
    }

    [Fact]
    public void Taken_in_a_lull_on_its_own_ground_the_fight_is_not_stopped_and_its_kills_count_at_once()
    {
        var c = Climb(output);
        c.Press();
        c.Run(x => x.FightsOn(Abode));
        var fight = (IStoppableFight)c.Logic.Scenario!.CurrentRun!;
        var order = Hunt("l1", Abode, HuntUntilKind.Kills, 3);
        Assert.Null(c.Logic.Scenario!.AskOrder(order));

        c.Run(x => order.Ended, frames: 400);
        Assert.Equal((ScenarioOrderState.Done, "lease-armed:" + Abode, "lull"), (order.State, order.Outcome, order.TakenAt));
        Assert.Null(fight.StopReason); // she is on its ground: the fight goes on
        var lease = c.Options.Leases.Current!;

        c.Run(x => lease.Phase == LeasePhase.Ended, frames: 2000);
        c.Print();

        Assert.Equal(AutopilotScenario.LeaseOver, fight.StopReason); // the fight it was taken in counted it to its end
        Assert.Equal("done:hunt:" + Abode + ":kills", lease.Outcome);
        Assert.Equal([Abode], c.Grounds); // her own ground: no rung change, then or after
        c.Run(frames: 200);
        Assert.Equal([Abode], c.Grounds);
        Assert.Empty(c.Stopped);
    }

    [Fact]
    public void An_end_already_met_is_done_already_and_arms_nothing()
    {
        var c = Climb(output);
        c.Press();
        var order = Hunt("a1", Quarters, HuntUntilKind.Level, Level);
        Assert.Null(c.Logic.Scenario!.AskOrder(order));

        c.Run(x => order.Ended, frames: 4000);

        Assert.Equal((ScenarioOrderState.Done, Lifestone.Client.Session.Autopilot.Commands.CommandRunner.AlreadyName), (order.State, order.Outcome)); // the bare name: the runner ends its entry done:already
        Assert.Contains("level 39 of 39 (PropertyInt 25)", order.Detail, StringComparison.Ordinal);
        Assert.Null(c.Options.Leases.Current);
        c.Run(x => x.FightsOn(Abode), frames: 2000);
        Assert.Equal([Abode], c.Grounds);
    }

    [Theory]
    [InlineData("trial-steers", Quarters, true)]
    [InlineData("unknown", "no-such-ground", false)]
    [InlineData("portal", "tusker-holding", false)] // its entry admits from 60: a fact at level 39
    public void A_fact_refuses_the_take_by_its_token_and_arms_nothing(string token, string ground, bool trial)
    {
        var c = Climb(output, trial ? o => o with { Trial = new LadderTrial(Quarters, minutes: 30) } : null);
        c.Press();
        var order = Hunt("r1", ground, HuntUntilKind.Kills, 10);
        Assert.Null(c.Logic.Scenario!.AskOrder(order));

        c.Run(x => order.Ended, frames: 4000);
        c.Print();

        Assert.Equal((ScenarioOrderState.Failed, "refused:" + token), (order.State, order.Outcome));
        Assert.StartsWith(token + ": ", order.Detail, StringComparison.Ordinal);
        Assert.Null(c.Options.Leases.Current);
    }

    [Fact]
    public void Under_any_job_but_level_up_the_take_is_refused_not_level_up()
    {
        var w = new ApWorld(Den, output);
        var autopilot = w.Autopilot(new AutopilotOptions());
        var order = Hunt("j1", Den, HuntUntilKind.Kills, 10);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "refused:not-level-up", "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.Equal("not-level-up: the rung read runs only under --autopilot-job=level-up (the job is den)", order.Detail);
        Assert.Null(autopilot.StopName);
    }
}

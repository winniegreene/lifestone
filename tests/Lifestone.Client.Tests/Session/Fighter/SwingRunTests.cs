using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>One run of swings against ACE's melee loop (<see cref="SwingScriptRig"/>): every end it can have, and that nothing is ever sent while the server holds a target.</summary>
public sealed class SwingRunTests
{
    private const float Power = 0.5f;
    private readonly SwingScriptRig _rig = new();
    private readonly SwingRun _run;

    public SwingRunTests() => _run = new SwingRun(_rig, _rig.Log);

    private static SwingRequest At(uint target) => new(target, AttackHeight.Medium, Power);

    private bool Start(uint target = SwingScriptRig.Target) => _run.Start(At(target), _rig.Now);

    private void UntilEnded(double seconds = 30)
    {
        _rig.Run(_run, seconds, () => _run.State == SwingState.Ended);
        Assert.False(_run.ServerHolds);
        Assert.Equal(0, _rig.Swallowed);
        Assert.Equal(_run.Report.Sends, _rig.Asks);
    }

    private void Until(SwingState state) => _rig.Run(_run, 10, () => _run.State == state);

    [Fact]
    public void A_target_is_killed_by_a_blow_that_sends_no_hit_message()
    {
        _rig.Blows.Enqueue(Blow.Hit);
        _rig.Blows.Enqueue(Blow.Evaded);
        _rig.Blows.Enqueue(Blow.Kill);
        Assert.Equal(SwingState.Idle, _run.State);
        Assert.True(Start());
        var seen = new List<SwingState> { _run.State };
        _rig.Run(_run, 30, () =>
        {
            if (seen[^1] != _run.State)
            {
                seen.Add(_run.State);
            }

            Assert.Equal(_run.State != SwingState.Ended, _run.ServerHolds);
            return _run.State == SwingState.Ended;
        });

        Assert.Equal([SwingState.Asked, SwingState.Approaching, SwingState.Swinging, SwingState.Ended], seen);
        Assert.Equal(new SwingReport(SwingEnd.Killed, Sends: 1, Swings: 3, Hits: 1, Evades: 1, Damage: 12, ChargeCuts: 0, BusyRetries: 0, Code: 0, "killed"), _run.Report);
        Assert.Equal((1, 0, 0), (_rig.Asks, _rig.Cancels, _rig.Swallowed));
    }
}

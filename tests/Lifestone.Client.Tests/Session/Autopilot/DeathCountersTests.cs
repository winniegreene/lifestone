using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Every death counter reads one source. Live (the m6r7 log): the journey's life check read deaths=2 at 16:58:44 while the soak line read deaths=1 at 17:01:41, because the soak, steer and HUD tallies were the scenario's own
/// sums: they start again with each rung move's new scenario, and a death station cut and entered again counts its death a second time. Here a fresh scenario (tallies at 0, as after a rung move) sees a player whose
/// NumDeaths is 2; the scripted world draws no creature.
/// </summary>
public sealed class DeathCountersTests(ITestOutputHelper output)
{
    [Fact]
    public void After_two_deaths_the_soak_the_steer_tallies_and_the_scenario_all_read_two()
    {
        var w = new ApWorld("holtburg-outskirts", output, atHome: false);
        w.Level(40);
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Trip.Vendor.State.Self.Qualities.Ints[DeathTally.NumDeathsProperty] = 2;
        Assert.Equal(ScenarioStatus.Running, autopilot.Step(w.Trip.View, w.Now)); // binds the session, as the dial's first frame does
        autopilot.Totals.Deaths = 0;
        autopilot.CycleTally.Deaths = 0; // a rung move's new scenario starts its tallies at 0

        var snapshot = new SoakSnapshot();
        SoakTallies.Read(snapshot, autopilot);

        Assert.Equal(2, autopilot.DeathsNow);
        Assert.Equal(2, snapshot.Deaths);
        Assert.Equal(2, SteerRunCounts.Of(autopilot).Deaths);
    }

    [Fact]
    public void Without_a_server_count_the_tallies_sum_is_the_answer()
    {
        var w = new ApWorld("holtburg-outskirts", output, atHome: false);
        var autopilot = w.Autopilot(new AutopilotOptions());
        autopilot.Totals.Deaths = 1;
        autopilot.CycleTally.Deaths = 1;

        Assert.Equal(2, autopilot.DeathsNow);
    }
}

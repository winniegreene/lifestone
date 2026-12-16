using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The trip loop guard's hold is counted in the run's kills at every set and every read. A hold is set while the cycle's tally still holds the cycle's kills and is read after <c>EndCycle</c> has started the tally afresh, so the
/// tally alone made a hold <see cref="TripLoopGuard.HoldKills"/> plus the ended cycle's kills long, and a cycle that ended inside it counted from nothing again.
/// </summary>
public sealed class AutopilotTripLoopKillsTests(ITestOutputHelper output)
{
    private const double StintSeconds = 10; // five of the scripted fight's kills (one every AutopilotRig.KillSeconds) between two trips

    private static void Proven(JourneyContext c, string key)
    {
        c.Facts.LifestoneTied = true;
        c.Facts.SetPortalTie(key, PortalTie.Tied);
    }

    /// <summary>
    /// A stock line that stays under its trip line, so the counters call a trip after every stint, and trips that restock nothing (<paramref name="tripEnds"/> says, by the trip's number, whether each one ends well or fails): two
    /// that end well in a row sold and bought nothing, which is the loop.
    /// </summary>
    private ApWorld World(string key, Func<int, bool> tripEnds)
    {
        var ground = GroundCatalog.Get(key);
        var low = ground.Supplies.Stock.First(l => !ground.IsCarried(l.Wcid));
        var lowered = false;
        var w = new ApWorld(key, output, atHome: false, onKill: (world, _) =>
        {
            if (!lowered)
            {
                lowered = true;
                world.SetHeld(low.Wcid, Math.Max(low.StopUnder, low.TripUnder - 1)); // under its trip line, over its stop line
            }
        })
        { MinStintSeconds = StintSeconds, Prime = c => Proven(c, key) };
        var trips = 0;
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Logistics)
            {
                return null;
            }

            var ends = tripEnds(++trips);
            return new ScriptedRun(spec.Name, _ => ends ? ScenarioStatus.Succeeded : ScenarioStatus.Failed, () => "sold=0 bought=0") { Failure = ends ? null : "scripted: the vendor was not in reach" };
        };
        return w;
    }

    /// <summary>The run's kills as the guard is to count them: the cycles ended, the open cycle's and the running fight's.</summary>
    private static long RunKills(AutopilotScenario a) => a.Totals.Kills + a.CycleTally.Kills + (a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight fight ? fight.Kills : 0);

    [Theory]
    [InlineData(Den)]
    [InlineData(Temple)]
    public void A_hold_set_when_the_second_idle_trip_ends_lasts_the_stated_kills_of_the_run_not_those_kills_and_the_ended_cycles(string key)
    {
        var w = World(key, _ => true);
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, a => a.TripLoopKillsLeft is not null, 20000);

        Assert.Single(w.Lines, l => l.StartsWith("autopilot trip-loop: ", StringComparison.Ordinal));
        Assert.True(autopilot.Totals.Kills > 0 && autopilot.CycleTally.Kills == 0, $"the cycle the second trip ended had kills ({autopilot.Totals.Kills} in all), and the next has none yet");
        Assert.Equal(TripLoopGuard.HoldKills, autopilot.TripLoopKillsLeft); // the hold still has its whole stretch ahead
        var heldFrom = RunKills(autopilot);

        w.Run(autopilot, a => a.TripLoopKillsLeft is null, 20000);

        Assert.Equal(TripLoopGuard.HoldKills, RunKills(autopilot) - heldFrom); // the guard asks again after the stated kills of the run
        autopilot.RequestStop("test");
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
    }

    [Theory]
    [InlineData(Den)]
    [InlineData(Temple)]
    public void A_hold_set_when_a_trip_is_given_up_starts_from_the_runs_kills_so_far(string key)
    {
        var w = World(key, trip => trip == 1); // the first trip ends well (a cycle with kills ends), the next and its one retry fail: given up
        var autopilot = w.Autopilot(new AutopilotOptions());

        w.Run(autopilot, a => w.Lines.Any(l => l.StartsWith("autopilot trip: the trip is given up for this cycle", StringComparison.Ordinal)), 20000);

        Assert.True(autopilot.Totals.Kills > 0 && autopilot.CycleTally.Kills > 0, $"kills in the cycle that ended and in the one given up: {autopilot.Totals.Kills} and {autopilot.CycleTally.Kills}");
        Assert.Equal(TripLoopGuard.HoldKills, autopilot.TripLoopKillsLeft);
        Assert.Equal(RunKills(autopilot) + TripLoopGuard.HoldKills, autopilot.SeatCarry.TripLoop.HoldUntilKills);
        autopilot.RequestStop("test");
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
    }
}

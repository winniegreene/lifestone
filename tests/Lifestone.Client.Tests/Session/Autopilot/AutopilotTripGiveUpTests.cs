using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Session;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A trip that fails after its one retry never stops the run (docs/autopilot-rules.md, "A run never ends for doing badly"): the trip is given up for the cycle, the named gap is logged with the reason, the next trip is held back,
/// and the mage goes back to the fight. A stock under its stop line is named in the same warning as supply-short, with the story's sentence, and she fights with what she holds.
/// </summary>
public sealed class AutopilotTripGiveUpTests(ITestOutputHelper output)
{
    private const string GivenUp = "autopilot trip: the trip is given up for this cycle";

    private static void Proven(JourneyContext c, string key)
    {
        c.Facts.LifestoneTied = true;
        c.Facts.SetPortalTie(key, PortalTie.Tied);
    }

    [Theory]
    [InlineData(Den)]
    [InlineData(Temple)]
    public void A_trip_that_fails_twice_with_the_stock_over_its_stop_lines_is_given_up_and_the_run_goes_back_to_the_fight(string key)
    {
        var w = new ApWorld(key, output, atHome: false) { Prime = c => Proven(c, key) };
        var trips = 0;
        w.Factory.FailWith = spec => spec.Kind == StationKinds.Logistics && ++trips <= 2 ? "scripted: the vendor was not in reach" : null;
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 1 });
        var story = new List<string>();
        autopilot.Story.Changed += () => story.Add(autopilot.Story.Back(0).Text);

        var status = w.Run(autopilot, a => w.Lines.Any(l => l.StartsWith(GivenUp, StringComparison.Ordinal)) && a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 });

        Assert.Equal(ScenarioStatus.Running, status);
        Assert.Null(autopilot.StopName);
        Assert.Equal(2, trips); // the trip and its one retry
        Assert.Equal(1, w.Lines.Count(l => l.StartsWith("autopilot recovery after trip:", StringComparison.Ordinal)));
        var line = Assert.Single(w.Lines, l => l.StartsWith(GivenUp, StringComparison.Ordinal));
        Assert.Contains("the vendor was not in reach", line, StringComparison.Ordinal);
        Assert.Contains("every stock line is at or over its stop line: no stop", line, StringComparison.Ordinal);
        Assert.Contains("Could not finish the town trip: back to hunting with what she holds.", story);
        autopilot.RequestStop("test");
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
    }

    [Theory]
    [InlineData(Den)]
    [InlineData(Temple)]
    public void A_trip_that_fails_twice_with_a_line_under_its_stop_line_is_given_up_and_she_fights_with_what_she_holds(string key)
    {
        var w = new ApWorld(key, output, held: l => l.Name == "Prismatic Taper" ? l.StopUnder - 1 : l.Keep) { Prime = c => Proven(c, key) };
        w.Factory.FailWith = spec => spec.Kind == StationKinds.Logistics ? "scripted: the vendor was not in reach" : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        var story = new List<string>();
        autopilot.Story.Changed += () => story.Add(autopilot.Story.Back(0).Text);

        var status = w.Run(autopilot, a => w.Lines.Any(l => l.StartsWith(GivenUp, StringComparison.Ordinal)) && a.State == AutopilotState.Fight);

        Assert.Equal(ScenarioStatus.Running, status);
        Assert.Null(autopilot.StopName);
        var line = Assert.Single(w.Lines, l => l.StartsWith(GivenUp, StringComparison.Ordinal));
        Assert.Contains("supply-short: under their stop line: Prismatic Taper ", line, StringComparison.Ordinal);
        Assert.Contains(": no stop, the run goes back to the fight with what she holds; the next trip waits", line, StringComparison.Ordinal);
        Assert.Contains("Could not finish the town trip: back to hunting with what she holds, short of Prismatic Tapers.", story);
        Assert.Null(AutopilotPlain.Jargon(story.Last(s => s.StartsWith("Could not finish the town trip", StringComparison.Ordinal))));
        autopilot.RequestStop("test");
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
    }

    [Fact]
    public void A_trip_that_fails_on_a_logistics_stop_is_given_up_at_once_with_no_retry_and_no_recovery()
    {
        // The station's own stop (a carried line under its stop line) is one no retry changes: given up for the cycle at its first failure, never the run's stop.
        var w = new ApWorld(Den, output, atHome: false) { Prime = c => Proven(c, Den) };
        var trips = 0;
        w.Factory.FailWith = spec => spec.Kind == StationKinds.Logistics && ++trips == 1 ? "logistics: stop: scripted: a carried line under its stop line" : null;
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 1 });

        var status = w.Run(autopilot, a => w.Lines.Any(l => l.StartsWith(GivenUp, StringComparison.Ordinal)) && a.State == AutopilotState.Fight);

        Assert.Equal(ScenarioStatus.Running, status);
        Assert.Null(autopilot.StopName);
        Assert.Equal(1, trips); // no retry
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot recovery", StringComparison.Ordinal));
        Assert.Contains("logistics: stop: scripted: a carried line under its stop line", Assert.Single(w.Lines, l => l.StartsWith(GivenUp, StringComparison.Ordinal)), StringComparison.Ordinal);
        autopilot.RequestStop("test");
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
    }

    [Fact]
    public void A_trip_that_ends_in_a_shop_of_the_neighbouring_landblock_goes_on_to_the_ground_not_to_the_stop()
    {
        // M6 7 T (r1e-climb): a good trip left the mage in a Holtburg shop; the recall-home flag of the start's walk was still set, so the known state stopped "elsewhere" instead of taking the way home.
        var w = new ApWorld(Den, output, atHome: false) { Prime = c => Proven(c, Den) };
        AutopilotScenario? autopilot = null;
        w.Factory.Script = spec => spec.Kind == StationKinds.RungChange ? new ScriptedRun(spec.Name, _ =>
        {
            // M6 7 AV: from a Holtburg shop the way home is on foot now (the outskirts hold its landblock), the rung change's walk: it ends at the lifestone
            w.Trip.Vendor.StandAt(w.Ground.Home.LifestoneCell, w.Ground.Home.LifestonePoint);
            return ScenarioStatus.Succeeded;
        }, () => "ok=yes direction=home") : spec.Kind != StationKinds.Logistics ? null : new ScriptedRun(spec.Name, _ =>
        {
            w.Trip.Vendor.StandAt(0xA9B30107u, new System.Numerics.Vector3(10, 10, 0));
            typeof(AutopilotScenario).GetField("_recalledHome", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(autopilot, true); // the start's walk home ran
            return ScenarioStatus.Succeeded;
        }, () => "sold=0 bought=0");
        autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 1 });

        var status = w.Run(autopilot, a => w.Factory.Made.Any(s => s.Kind == StationKinds.Logistics) && w.Lines.Any(l => l.Contains("known-state place=elsewhere", StringComparison.Ordinal)) && a.State != AutopilotState.KnownState);

        Assert.Equal(ScenarioStatus.Running, status);
        Assert.Null(autopilot.StopName);
        autopilot.RequestStop("test");
        w.Run(autopilot);
    }
}

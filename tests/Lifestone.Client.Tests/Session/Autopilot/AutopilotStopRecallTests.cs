using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M5 7 F18 ("never log off on the hunting ground"): the autopilot casts the recall home and waits until home before it stops by a stop rule, a stop request or a failure that leaves the session usable; a stop at home recalls
/// nothing, the person's interrupt recalls nothing, and a failed recall is tried once more and then the stop goes on, named. Over the scripted ACE of <see cref="AutopilotTests"/>.
/// </summary>
public sealed class AutopilotStopRecallTests(ITestOutputHelper output)
{
    private static bool Home(ApWorld w) => AutopilotScenario.Classify(w.Trip.Vendor.H.State, w.Ground) == AutopilotPlace.Home;

    [Theory]
    [InlineData(Den, "level")]
    [InlineData(Den, "request")]
    [InlineData(Temple, "level")]
    [InlineData(Temple, "request")]
    public void A_stop_rule_or_request_on_the_ground_recalls_home_first_and_the_done_line_follows_the_recall(string key, string rule)
    {
        var w = new ApWorld(key, output, atHome: false);
        var arrows = new List<AutopilotTransition>();
        var autopilot = w.Autopilot(new AutopilotOptions { Level = rule == "level" ? 10 : 0 });
        autopilot.StateChanged = arrows.Add;
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 2 });
        Assert.False(Home(w));
        if (rule == "level")
        {
            w.Level(10);
        }
        else
        {
            autopilot.RequestStop("test");
        }

        var status = w.Run(autopilot);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.True(autopilot.Ok);
        Assert.Equal(rule == "level" ? "level" : "request:test", autopilot.StopName);
        Assert.True(Home(w), "the mage is home when the run stops");
        Assert.Equal(["buff", "den-fight", "recall-home"], Kinds(w));
        Assert.Equal(AutopilotState.Fight, arrows[^3].To);
        Assert.Equal([AutopilotState.Travel, AutopilotState.Stopped], arrows.TakeLast(2).Select(a => a.To)); // the fight, the recall home, the stop
        var lines = w.Lines.ToList();
        var recall = lines.FindIndex(l => l.Contains("autopilot: recalling home before the stop", StringComparison.Ordinal));
        var settled = lines.FindIndex(l => l.Contains("autopilot: the mage is home; the stop goes on", StringComparison.Ordinal));
        var stopped = lines.FindIndex(l => l.Contains($"autopilot stop={autopilot.StopName}", StringComparison.Ordinal));
        Assert.True(recall >= 0 && settled > recall && stopped > settled, $"recall={recall} settled={settled} stop={stopped}");
        Assert.StartsWith("autopilot done ok=yes ", autopilot.Lines[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void The_minutes_rule_on_the_ground_recalls_home_first_too()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var autopilot = w.Autopilot(new AutopilotOptions { Minutes = 0.5 });
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
        Assert.Equal("minutes", autopilot.StopName);
        Assert.True(Home(w));
        Assert.Equal("recall-home", Kinds(w)[^1]);
    }

    [Theory]
    [InlineData(Den)]
    [InlineData(Temple)]
    public void A_stop_at_home_does_not_recall(string key)
    {
        var w = new ApWorld(key, output);
        var autopilot = w.Autopilot(new AutopilotOptions());
        autopilot.RequestStop("test"); // due before the first station: the mage stands at the lifestone
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
        Assert.Equal("request:test", autopilot.StopName);
        Assert.Empty(Kinds(w));
        Assert.DoesNotContain(w.Lines, l => l.Contains("recalling home before the stop", StringComparison.Ordinal));
        Assert.True(Home(w));
    }

    [Fact]
    public void The_interrupt_does_not_recall_the_person_has_the_keys()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 });
        autopilot.Abandon("interrupt"); // what the dial does when a movement key is pressed
        for (var i = 0; i < 40; i++)
        {
            Assert.Equal(ScenarioStatus.Running, w.Run(autopilot, frames: 1));
        }

        Assert.DoesNotContain("recall-home", Kinds(w));
        Assert.DoesNotContain(w.Lines, l => l.Contains("recalling home before the stop", StringComparison.Ordinal));
        Assert.False(Home(w));
        Assert.Null(autopilot.StopName);
    }

    [Fact]
    public void A_failed_recall_is_tried_once_more_and_on_the_ground_every_30_s_for_5_minutes_before_the_stop_goes_on_named()
    {
        var w = new ApWorld(Den, output, atHome: false);
        w.Factory.FailWith = spec => spec.Kind == StationKinds.RecallHome ? "scripted: the cast fizzled" : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 });
        autopilot.RequestStop("test");

        var status = w.Run(autopilot);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal("request:test", autopilot.StopName); // the stop is the one asked for; the failed recall is named beside it
        Assert.True(autopilot.Ok);
        var recalls = Kinds(w).Count(k => k == "recall-home");
        Assert.InRange(recalls, 6, 12); // the first try, the one more, then a retry every 30 s while the 5 minutes last (M5 7 G2)
        Assert.Contains(w.Lines, l => l.Contains("the recall home before the stop failed", StringComparison.Ordinal) && l.Contains("it is tried once more", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("failed twice", StringComparison.Ordinal) && l.Contains("so it does not log off here: the recall is tried again in 30 s", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("the recall home before the stop failed twice", StringComparison.Ordinal) && l.Contains("the stop goes on with the mage away from home", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("the way home by portals was not open or failed, the mage is not home", StringComparison.Ordinal)); // named, loud (M6 6 ME: the TODO became a sentence)
        Assert.Contains(w.Lines, l => l.Contains("no way home by portals from", StringComparison.Ordinal) && l.Contains("either", StringComparison.Ordinal)); // the last try looked and found none
        Assert.False(Home(w));
        Assert.StartsWith("autopilot done ok=yes ", autopilot.Lines[^1], StringComparison.Ordinal);
    }

    /// <summary>M6 6 ME (<c>m5-autopilot-stop-recall</c>): when the two recalls and every retry failed and the travel file has a way home from where the mage stands, one last try runs the way home by portals, and the stop goes on from home.</summary>
    [Fact]
    public void After_the_recalls_and_the_retries_failed_one_last_try_goes_home_by_portals_when_a_way_exists()
    {
        var w = new ApWorld(Temple, output, atHome: false) { Prime = c => { c.Facts.LifestoneTied = true; c.Facts.SetPortalTie(Temple, PortalTie.Tied); } };
        w.OwnKit();
        w.Factory.FailWith = spec => spec.Kind == StationKinds.RecallHome ? "scripted: the cast fizzled" : null;
        w.Factory.Script = spec => spec.Kind == StationKinds.RungChange
            ? new ScriptedRun(spec.Name, _ => { w.Trip.Vendor.StandAt(w.Ground.Home.LifestoneCell, w.Ground.Home.LifestonePoint); return ScenarioStatus.Succeeded; }, () => $"ground={w.Ground.Key} ok=yes fail=none direction=home")
            : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 });
        w.Trip.Vendor.StandAt(0xF6820033, new System.Numerics.Vector3(150, 60, 20)); // the Refuge on the island: a routed place with a way home by portals
        autopilot.RequestStop("test");

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
        Assert.Equal("request:test", autopilot.StopName);
        Assert.Contains(w.Lines, l => l.Contains("one last try by the way home by portals", StringComparison.Ordinal));
        Assert.Equal("rung-change-home", Kinds(w)[^1]);
        Assert.True(Home(w));
        Assert.DoesNotContain(w.Lines, l => l.Contains("the mage is not home", StringComparison.Ordinal));
    }

    /// <summary>
    /// Try 5 (<c>cache/m6/sprint/run-fresh/one-window.log</c>, 2026-11-26 09:54:44 to 09:55:04 UTC): a person's @lifestone moved her home in the middle of the way home before the stop; the leg failed and the stop said she was not
    /// home while she stood in Holtburg. A failed attempt that leaves her at home ends the stop at home.
    /// </summary>
    [Fact]
    public void A_failed_attempt_that_leaves_her_at_home_stops_at_home_and_says_so()
    {
        var w = new ApWorld(Den, output, atHome: false);
        w.Factory.FailWith = spec =>
        {
            if (spec.Kind != StationKinds.RecallHome)
            {
                return null;
            }

            w.Trip.Vendor.StandAt(w.Ground.Home.LifestoneCell, w.Ground.Home.LifestonePoint); // moved home by the person, not by the station
            return "scripted: hop:exit:moved-elsewhere";
        };
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 });
        autopilot.RequestStop("test");

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
        Assert.Equal("request:test", autopilot.StopName);
        Assert.Equal(1, Kinds(w).Count(k => k == "recall-home")); // no second try: she is home
        Assert.True(Home(w));
        Assert.Contains(w.Lines, l => l.Contains("but she stands at home: the stop goes on from there", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("the mage is not home", StringComparison.Ordinal));
    }

    [Fact]
    public void M5_7_G2_a_retry_that_lands_after_the_two_tries_failed_stops_at_home_and_logs_nothing_off_in_the_ground()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var made = 0;
        w.Factory.FailWith = spec => spec.Kind == StationKinds.RecallHome && ++made <= 3 ? "scripted: the cast fizzled" : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 });
        autopilot.RequestStop("test");

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
        Assert.Equal(4, Kinds(w).Count(k => k == "recall-home"));
        Assert.True(Home(w));
        Assert.DoesNotContain(w.Lines, l => l.Contains("the mage is not home", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("the recall is tried again in 30 s", StringComparison.Ordinal));
    }

    [Fact]
    public void A_recall_that_fails_once_and_lands_the_second_time_stops_at_home()
    {
        var w = new ApWorld(Den, output, atHome: false);
        var made = 0;
        w.Factory.FailWith = spec => spec.Kind == StationKinds.RecallHome && ++made == 1 ? "scripted: the cast fizzled" : null;
        var autopilot = w.Autopilot(new AutopilotOptions());
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 });
        autopilot.RequestStop("test");

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot));
        Assert.Equal(2, Kinds(w).Count(k => k == "recall-home"));
        Assert.True(Home(w));
        Assert.DoesNotContain(w.Lines, l => l.Contains("failed twice", StringComparison.Ordinal));
    }

    [Fact]
    public void A_failure_that_leaves_the_session_usable_recalls_home_before_it_stops_and_a_dropped_session_does_not()
    {
        // a failure on the ground (the third death in a trip): the stop is the failure's, the recall comes first
        var w = new ApWorld(Den, output, atHome: false);
        w.Factory.FailWith = spec => spec.Kind == StationKinds.Logistics ? DeathHandler.ThirdDeathStop + ": scripted" : null;
        var autopilot = w.Autopilot(new AutopilotOptions { TripAfterKills = 1 });
        Assert.Equal(ScenarioStatus.Failed, w.Run(autopilot));
        Assert.StartsWith("failed:trip:" + DeathHandler.ThirdDeathStop, autopilot.StopName, StringComparison.Ordinal);
        Assert.False(autopilot.Ok);
        Assert.Equal("recall-home", Kinds(w)[^1]);
        Assert.True(Home(w));
        Assert.StartsWith("autopilot done ok=no ", autopilot.Lines[^1], StringComparison.Ordinal);

        // a session that is gone: nothing to cast with
        var d = new ApWorld(Den, output, atHome: false);
        var dropped = d.Autopilot(new AutopilotOptions());
        d.Run(dropped, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight { Kills: >= 1 });
        d.Drop();
        Assert.Equal(ScenarioStatus.Failed, d.Run(dropped));
        Assert.Equal(AutopilotScenario.NoReconnectStop, dropped.StopName);
        Assert.DoesNotContain("recall-home", Kinds(d));
    }
}

using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Sprint 15 (cache/m6/sprint/run15/step3-levelup.log, 06:52:00.742 to .751): the trip's end read the pass as owed at home ("8 line(s) to cast ... the pass runs here"), and the errand that waited for its trip started
/// from home with no cast; her banes lapsed before the next fight. With the pass owed and an errand waiting, the pass runs first and its end starts the errand.
/// </summary>
public sealed partial class LadderErrandTests
{
    [Fact]
    public void A_pass_the_trips_end_owes_at_home_runs_before_the_errand_that_waited_for_its_trip()
    {
        var quest = StockErrand(); // short of its hunt's stock at the fight's way home: that trip buys it first, and the errand waits for it
        QuestTimers? timers = null;
        JourneyContext? context = null;
        ApWorld? world = null;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => Completes(spec, quest, timers!), timers = new QuestTimers("Winnie"), prepare: p => p.Prime = c => context = c);
        world = w;

        // The trip as the real one ends at home (LogisticsStation, m6-audit-pass-at-home): home, then it asks the autopilot whether the pass is owed here; this climber's lines are all down, so it is.
        var armed = false;
        var scripted = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics
            ? new ScriptedRun(spec.Name, step =>
            {
                if (step == 0 && armed)
                {
                    world.Trip.Vendor.StandAt(world.Ground.Home.LifestoneCell, world.Ground.Home.LifestonePoint);
                    _ = context!.Facts.PassAtHomeDue?.Invoke(world.Trip.View);
                }

                return ScenarioStatus.Succeeded;
            }, () => "sold=0 bought=0")
            : scripted(spec);

        Measured(w, burned: 50);
        NoLearnTrip(w);
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000);
        Assert.Empty(Quests(w)); // nothing was due at the first check
        autopilot.TrophyQuests = [quest];
        armed = true;
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State == AutopilotState.KnownState, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Contains(w.Lines, l => l.StartsWith("ladder: pass: at the trip's end at home: ", StringComparison.Ordinal) && l.EndsWith(": the pass runs here", StringComparison.Ordinal));
        var kinds = Kinds(w);
        var errand = Array.IndexOf(kinds, "quest");
        Assert.Equal(["logistics", "buff", "quest"], kinds[(errand - 2)..(errand + 1)]); // the trip, her pass, then the errand
        var lines = w.Lines.ToList();
        var before = lines.FindIndex(l => l.StartsWith("ladder: pass: check before: the trip's end owes the pass at home and an errand that waited for its trip waits: the pass runs first, then what waits (m6-pass-before-errand)", StringComparison.Ordinal));
        var after = lines.FindIndex(l => l.StartsWith("ladder: pass: check after: the pass the trip's end owed ended: what waited for it starts now (m6-pass-before-errand)", StringComparison.Ordinal));
        var started = lines.FindIndex(l => l.Contains("after the trip it waited for", StringComparison.Ordinal) && l.Contains($"the ladder errand {Key} is due", StringComparison.Ordinal));
        Assert.True(before >= 0 && after > before && started > after, "check before, the pass, check after, then the errand");
        Assert.Equal(1, autopilot.LadderErrands);
    }
}

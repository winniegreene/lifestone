using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The ladder errand's questions, each answered in one place (docs/session.md section 195.1; the duplicate-decisions audit's rows QST-1 to QST-4, <c>cache/audit/duplicate-decisions-2026-12-08.md</c>), over the scripted climber:
/// <list type="bullet">
/// <item>the level-up ends the fight only when the cycle's check after it would start the errand; a refusal is logged and the fight goes on (QST-1);</item>
/// <item>an order's errand holds the way's one errand only while it runs (QST-2);</item>
/// <item>an errand whose walk failed is called again by the cycle's check right after the next trip, the promise its line quotes (QST-3);</item>
/// <item>a quest done before a later step failed counts as done and is never set aside (QST-4).</item>
/// </list>
/// Each fails on master b242bec17.
/// </summary>
public sealed partial class LadderErrandTests
{
    private const string OrderKey = "order-errand";

    private static string KeyOf(StationSpec spec) => spec.Arguments[JourneyPlans.QuestArgument];

    /// <summary>True when the last quest station was made after a logistics trip with no fight between: the cycle's check after the trip started it, not a later way home.</summary>
    private static bool LastQuestRightAfterATrip(ApWorld w)
    {
        var kinds = Kinds(w);
        var quest = Array.LastIndexOf(kinds, "quest");
        var trip = Array.LastIndexOf(kinds, "logistics", quest);
        return trip >= 0 && !kinds[trip..quest].Contains("den-fight");
    }

    [Fact]
    public void A_level_up_while_the_ways_one_errand_is_held_logs_the_refusal_and_the_fight_goes_on()
    {
        var a = Errand(key: KeyA);
        var b = Errand(from: 18, key: KeyB); // she is 17: out of b's band at the first check
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(b, (spec, _) => CompletesOwn(spec, timers!, a, b), tusk: false, a);
        timers = t;
        w.Run(autopilot, x => x.LadderErrands == 1 && x.State == AutopilotState.Fight && x.CurrentRun is IStoppableFight, 20000);
        Assert.Equal([KeyA], Quests(w).Select(KeyOf));

        w.Level(18); // the level-up in the fight, with a holding the way's one errand for this trip
        w.Run(autopilot, x => x.LadderErrands >= 2 && x.State != AutopilotState.Trip, 30000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot fight: stop asked (errand-due)", StringComparison.Ordinal)); // on master the fight stopped, and the cycle's check after it asked nothing
        Assert.Contains(w.Lines, l => l.StartsWith($"ladder: errand: check before: level 18 reached in the fight: the ladder errand {KeyB} is due (from 18 before 30 once), but the cycle's check would ask none now: the way's one errand is held this trip by the ladder errand {KeyA};", StringComparison.Ordinal) && l.EndsWith("the fight goes on (m6-errand-at-level)", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: a logistics trip ended: the way's one errand, held by the ladder errand {KeyA}, is free again (m6-errand-slot)", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains($"the cycle's check at level 18: the ladder errand {KeyB} is due", StringComparison.Ordinal));
        Assert.True(LastQuestRightAfterATrip(w), string.Join(",", Kinds(w)));
        Assert.Equal([KeyA, KeyB], Quests(w).Select(KeyOf));
    }

    [Fact]
    public void An_orders_errand_holds_the_ways_one_errand_only_while_it_runs()
    {
        var ladder = Errand(key: KeyA);
        var ordered = Errand(key: OrderKey) with { Ladder = null }; // the order's quest: no ladder band
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(ladder, (spec, _) => CompletesOwn(spec, timers!, ladder, ordered), tusk: false, ordered);
        timers = t;
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Quest, OrderKey);
        Assert.Null(autopilot.AskOrder(order)); // before the run's first step: its errand runs first, as the way out's start buy did live
        w.Run(autopilot, x => (x.LadderErrands > 0 && x.State == AutopilotState.Fight) || x.StopName is not null, 30000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Equal(ScenarioOrderState.Done, order.State);
        Assert.Equal([OrderKey, KeyA], Quests(w).Select(KeyOf));
        var kinds = Kinds(w);
        Assert.True(Array.LastIndexOf(kinds, "quest") < FirstFight(w), string.Join(",", kinds)); // on master the order's errand held the slot for the trip: the ladder errand waited for a logistics trip's end
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={OrderKey}: the order's errand {OrderKey} holds the way's one errand only while it runs: it is no way home's errand (m6-errand-slot)", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains($"the cycle's check at level 17: the ladder errand {KeyA} is due", StringComparison.Ordinal));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void An_errand_whose_walk_failed_is_called_again_by_the_cycles_check_right_after_the_next_trip()
    {
        var quest = Errand();
        QuestTimers? timers = null;
        var calls = 0;
        var (w, autopilot, t) = Climber(quest, (spec, _) => ++calls == 1
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => Fields(spec, done: false, "go:hop:retreat:hop:recall")) { Failure = "go:hop:retreat:hop:recall: the hop leg retreated" }
            : Completes(spec, quest, timers!));
        timers = t;
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State == AutopilotState.Fight, 30000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Equal(2, Quests(w).Length);
        Assert.True(LastQuestRightAfterATrip(w), string.Join(",", Kinds(w))); // on master the cycle's check skipped it for the run ("started this run already") and only a later way home called it
        Assert.Equal(2, w.Lines.Count(l => l.Contains("-> trip", StringComparison.Ordinal) && l.Contains($"the cycle's check at level 17: the ladder errand {Key} is due", StringComparison.Ordinal) && l.Contains("m6-errand-at-cycle", StringComparison.Ordinal))); // each start, after her visit at home
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: failed:quest:{Key}:go:hop:retreat:hop:recall: a walk step failed (1 of ", StringComparison.Ordinal) && l.Contains("the errand stays " + ErrandAgain.AfterWayEndText, StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: not called now: a walk step failed: {ErrandAgain.AfterWayEndText}: the cycle's check takes the next due errand", StringComparison.Ordinal)); // the chain's check right after it: the promise, quoted
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void A_quest_done_before_a_later_step_failed_counts_as_done_and_is_not_set_aside()
    {
        var quest = Errand();
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => new ScriptedRun(
            spec.Name,
            _ =>
            {
                timers!.Complete(quest, Now, QuestTimers.HowReply); // recorded and saved before the walk home failed, as QuestRun's done before the failure does
                return ScenarioStatus.Failed;
            },
            () => Fields(spec, done: true, "go:off-place").Replace("ok=yes", "ok=no", StringComparison.Ordinal)) { Failure = "go:off-place: the walk home failed at the portal" });
        timers = t;
        w.Run(autopilot, a => a.State == AutopilotState.Fight && Kinds(w).Count(k => k == "logistics") >= 2, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands); // on master 0: the done was read only with ok, so the completion went uncounted and the errand was set aside
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: ended key={Key} ok=no done=yes ", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: errand done, a later step failed: key={Key} stop=failed:quest:{Key}:go:off-place", StringComparison.Ordinal) && l.EndsWith("(m6-quest-done-before-fail)", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot quest: ladder errand failed:", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("why=set-aside", StringComparison.Ordinal));
        Assert.Contains(" errands=1 turn_ins=0 health=", LastLadder(autopilot), StringComparison.Ordinal);
    }

    /// <summary>The scenario's pick over its ladder inputs, called as a caller held it before the asks were one place: the errand's key.</summary>
    private static string? CalledAsBefore(AutopilotScenario autopilot, string asker, bool log, bool beforeOut, bool atTripEnd)
    {
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var input = typeof(AutopilotScenario).GetMethod("LadderInput", Private)!.Invoke(autopilot, null);
        var call = typeof(AutopilotScenario).GetMethod("LadderErrandCalled", Private)!.Invoke(autopilot, [input, asker, log, beforeOut, atTripEnd]);
        return call is null ? null : ((LadderErrandCall)call).Quest.Key;
    }

    /// <summary>
    /// Every asker takes its errand from <see cref="AutopilotScenario"/>'s one ask: the five askers, at home or on the ground, with the first errand waiting to be called again or not, with a second errand whose band opens at her
    /// next level or not, and with the way's one errand held or not. Each asker's errand, refusal and log lines equal those of the terms its caller held before (the way home's pick had no gate and no early errand; the check after the sale
    /// had no gate and counted that trip's end; the level-up's line names an errand behind a slot, start-quest or owed refusal).
    /// </summary>
    [Fact]
    public void Every_asker_takes_its_errand_from_LadderErrandNow()
    {
        (bool AtHome, bool Waiting, bool NextLevelBand, bool SlotHeld)[] rows =
        [
            (false, false, false, false), (true, false, false, false), (false, true, false, false), (true, true, false, false),
            (false, false, true, false), (true, false, true, false), (false, true, true, false), (true, true, true, false),
            (false, false, false, true), (true, false, true, true), (false, true, true, true), (true, true, false, true),
        ];
        var reached = new List<(string Asker, string? Call, string? Refusal, string? Waiting)>();
        foreach (var row in rows)
        {
            reached.AddRange(AskersOf(row.AtHome, row.Waiting, row.NextLevelBand, row.SlotHeld));
        }

        // every asker that can call does, in some row; the way home and the check after the trip have no gate, so no refusal
        foreach (var asker in new[] { "WayHome", "AfterTrip", "TripEnd", "LevelUp", "Cycle" })
        {
            Assert.Contains(reached, r => r.Asker == asker && r.Call is not null);
        }

        Assert.Contains(reached, r => r.Waiting is not null); // the level-up behind the held slot
        Assert.Contains(reached, r => r.Refusal is not null);
    }

    private List<(string Asker, string? Call, string? Refusal, string? Waiting)> AskersOf(bool atHome, bool waiting, bool nextLevelBand, bool slotHeld)
    {
        var a = Errand(key: KeyA);
        var b = Errand(from: 18, key: KeyB, range: new QuestLevel(1, 40)); // she is 17: its band opens at her next level
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(a, (spec, _) => CompletesOwn(spec, timers!, a, b), tusk: false);
        timers = t;
        autopilot.TrophyQuests = [];
        w.Run(autopilot, x => x.State == AutopilotState.Fight && x.CurrentRun is IStoppableFight, 20000);
        autopilot.TrophyQuests = nextLevelBand ? [a, b] : [a];
        if (atHome)
        {
            var home = w.Ground.Home;
            w.Trip.Vendor.StandAt(home.LifestoneCell, home.LifestonePoint);
        }

        if (waiting)
        {
            autopilot.ErrandWaitsForTest(KeyA);
        }

        if (slotHeld)
        {
            autopilot.ErrandSlotHeldForTest();
        }

        List<string> Since(int from, Action act)
        {
            act();
            return [.. w.Lines.Skip(from)];
        }

        var seen = new List<(string Asker, string? Call, string? Refusal, string? Waiting)>();
        foreach (var asker in new[] { "WayHome", "AfterTrip", "TripEnd", "LevelUp", "Cycle" })
        {
            if (asker == "Cycle")
            {
                autopilot.ErrandCycleFreshForTest(); // the fight's own cycle check has asked already; the Cycle asker is read as the next cycle's first
            }

            var words = asker switch { "WayHome" => "the way home", "LevelUp" => "the level-up's ask", "Cycle" => "the cycle's check", _ => "the check after the trip" };
            var log = asker is "WayHome" or "Cycle" or "LevelUp";
            (string? Call, string? Refusal, string? Waiting) now = default;
            var nowLines = Since(w.Lines.Count(), () => now = autopilot.LadderErrandNowForTest(asker, log));

            // the terms the asker held before: its gate's word is read from the answer, the pick is asked as its caller asked it
            var gated = asker is not ("WayHome" or "AfterTrip");
            string? expected = null;
            string? expectedWaiting = null;
            List<string> expectedLines;
            if (gated && now.Refusal is not null)
            {
                expected = null;
                expectedLines = [];
                if (asker == "LevelUp" && log && now.Refusal is "slot" or "start-quest" or "owed")
                {
                    expectedLines = Since(w.Lines.Count(), () => expectedWaiting = CalledAsBefore(autopilot, words, log: false, beforeOut: false, atTripEnd: false));
                }
            }
            else
            {
                var home = asker == "TripEnd" || (asker is "Cycle" or "LevelUp" && atHome);
                expectedLines = Since(w.Lines.Count(), () => expected = CalledAsBefore(autopilot, words, log, beforeOut: home, atTripEnd: asker is "TripEnd" or "AfterTrip"));
            }

            var label = $"{asker} atHome={atHome} waiting={waiting} band={nextLevelBand} slot={slotHeld}";
            Assert.True(now.Refusal is null || gated, label + ": only the gated askers refuse");
            Assert.Equal(expectedWaiting, now.Waiting);
            if (now.Refusal is null)
            {
                Assert.Equal(expected, now.Call);
            }
            else
            {
                Assert.Null(now.Call);
            }

            Assert.Equal(expectedLines, nowLines);
            seen.Add((asker, now.Call, now.Refusal, now.Waiting));
        }

        return seen;
    }
}

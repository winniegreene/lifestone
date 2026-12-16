using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 sprint, one ladder errand per cycle check (the fault review's section B; run 6, 2026-11-19 UTC, <c>cache/m6/sprint/run6/one-window.log</c>: Nen Ai's errand, from 11 before 18, was due beside Lubziklan's at the 22:51:12 check at
/// level 15 and never ran; runs 7, 8 and 10 only name the band as passed). Over the scripted ACE:
/// <list type="bullet">
/// <item>the run's first check asks the ladder errands (<c>m6-errand-first-check</c>; run 6's 23:14:11 first check asked nothing);</item>
/// <item>two errands due at one check run back to back in the same cycle (<c>m6-errand-chain</c>; run 6's 23:10:05 check after the first took the move-on instead);</item>
/// <item>an errand waiting to be called again does not hold back the next due one;</item>
/// <item>a level-up in the fight ends the fight in a lull for an errand due at the new level (<c>m6-errand-at-level</c>; run 6's 23:14 to 23:40 fight went from 15 to 17 unasked);</item>
/// <item>at a way home the band's last level runs the errand before the held trophy (<c>m6-errand-band-closing</c>; run 6's tusk turn-in at 23:33:54 took her from 17 to 18).</item>
/// </list>
/// Each fails on master 30af99a6.
/// </summary>
public sealed partial class LadderErrandTests
{
    private const string KeyA = "fetch-a";
    private const string KeyB = "fetch-b";

    /// <summary>A station that completes whichever of <paramref name="quests"/> its spec names.</summary>
    private static ScriptedRun CompletesOwn(StationSpec spec, QuestTimers timers, params Quest[] quests) =>
        Completes(spec, quests.Single(q => q.Key == spec.Arguments[JourneyPlans.QuestArgument]), timers);

    private static int FirstFight(ApWorld w) => Array.IndexOf(Kinds(w), "den-fight");

    [Fact]
    public void The_runs_first_check_asks_the_ladder_errands_and_a_due_one_runs_before_the_first_fight()
    {
        var quest = Errand();
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(quest, (spec, _) => Completes(spec, quest, timers!));
        timers = t;
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State == AutopilotState.Fight, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        // the HUD's story names the quest and why it ran (docs/session.md section 212)
        var told = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        var band = quest.Ladder!;
        Assert.Contains($"Quest: {AutopilotPlain.Place(quest.Name)}. A quest for levels {band.FromLevel} to {band.BeforeLevel - 1}, done once on the way up.", told);

        var kinds = Kinds(w);
        var at = Array.IndexOf(kinds, "quest");
        Assert.True(at >= 0 && at < FirstFight(w), string.Join(",", kinds)); // on master the first fight came first: the first check read no input
        Assert.Contains(w.Lines, l => l.Contains($"the cycle's check at level 17: the ladder errand {Key} is due", StringComparison.Ordinal) && l.Contains("m6-errand-at-cycle", StringComparison.Ordinal));
        Assert.Single(Quests(w));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void Two_errands_due_at_one_check_run_back_to_back_in_the_same_cycle()
    {
        var a = Errand(before: 18, key: KeyA);
        var b = Errand(before: 18, key: KeyB); // run 6: Lubziklan's and Nen Ai's bands both end before 18
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(b, (spec, _) => CompletesOwn(spec, timers!, a, b), tusk: false, a);
        timers = t;
        w.Run(autopilot, x => x.LadderErrands >= 2 && x.State == AutopilotState.Fight, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Equal([KeyA, KeyB], Quests(w).Select(s => s.Arguments[JourneyPlans.QuestArgument]));
        var kinds = Kinds(w);
        Assert.True(Array.LastIndexOf(kinds, "quest") < FirstFight(w), string.Join(",", kinds)); // both before the first fight: no hour's trip between them
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: check before: the ladder errand {KeyA} has ended: the next due errand is asked at once, in this cycle (m6-errand-chain)", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains($"after the errand {KeyA}: the ladder errand {KeyB} is due", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: check after: no other ladder errand is due at level 17 after {KeyB}", StringComparison.Ordinal));
        Assert.Equal(2, autopilot.LadderErrands);
    }

    [Fact]
    public void An_errand_started_this_run_already_does_not_hold_back_the_next_due_one()
    {
        var a = Errand(key: KeyA);
        var b = Errand(key: KeyB);
        QuestTimers? timers = null;
        var (w, autopilot, t) = Climber(
            b,
            (spec, _) => spec.Arguments[JourneyPlans.QuestArgument] == KeyA
                ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => Fields(spec, done: false, "go:hop:retreat:hop:recall")) { Failure = "go:hop:retreat:hop:recall: the hop leg retreated" } // a walk failure: callable again at a way home
                : Completes(spec, b, timers!),
            tusk: false,
            a);
        timers = t;
        w.Run(autopilot, x => x.LadderErrands > 0 && x.State == AutopilotState.Fight, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var keys = Quests(w).Select(s => s.Arguments[JourneyPlans.QuestArgument]).ToArray();
        Assert.Equal([KeyA, KeyB], keys.Take(2)); // on master: the first due, a, started already, held b back at every check
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={KeyA}: not called now: a walk step failed: {ErrandAgain.AfterWayEndText}: the cycle's check takes the next due errand (m6-errand-chain)", StringComparison.Ordinal));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    [Fact]
    public void A_level_up_in_the_fight_ends_the_fight_in_a_lull_for_an_errand_due_at_the_new_level()
    {
        var quest = Errand(from: 18); // she is 17: out of the band at the first check
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => Completes(spec, quest, timers), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp });
        autopilot.TrophyQuests = [quest];
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000);
        Assert.Empty(Quests(w));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key} due=yes errand=ladder from=none why=level-out-of-band: level 17 is out of the ladder band from 18 before 30", StringComparison.Ordinal));

        w.Level(18); // the level-up in the fight
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State == AutopilotState.KnownState, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var kinds = Kinds(w);
        var at = Array.IndexOf(kinds, "quest");
        Assert.True(at > FirstFight(w) && !kinds.Take(at).Skip(FirstFight(w)).Contains("logistics"), string.Join(",", kinds)); // the fight's own stop, no trip: on master no check asked until a trip
        Assert.Contains(w.Lines, l => l.StartsWith($"ladder: errand: check before: level 18 reached in the fight: the ladder errand {Key} is due (from 18 before 30 once) and callable now", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"ladder: errand: act: level 18, the lull came (no hit heard on her): the fight ends and the cycle's check takes the ladder errand {Key} (m6-errand-at-level)", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot fight: stop asked (errand-due)", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains($"the cycle's check at level 18: the ladder errand {Key} is due", StringComparison.Ordinal));
        Assert.Equal(1, autopilot.LadderErrands);
    }

    /// <summary>
    /// The errand is a departure: it leaves in a lull (docs/autopilot-rules.md, "A lull means no hits"), though a creature still stands near, and waits while its hits go on. Live 2026-12-13 11:18:58 to 11:25:39 UTC: the
    /// wand's errand waited 401 s for no creature within reach, 287 s of them past the first lull.
    /// </summary>
    [Fact]
    public void A_due_errand_leaves_in_the_lull_with_a_creature_still_near_and_waits_while_it_hits()
    {
        var quest = Errand(from: 18);
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => Completes(spec, quest, timers), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp });
        autopilot.TrophyQuests = [quest];
        w.Run(autopilot, a => a.State == AutopilotState.Fight && a.CurrentRun is IStoppableFight, 20000);
        CreatureStands(w, w.Ground);
        CreatureHits(w);
        w.Level(18);
        var (lastHit, until) = (w.Now, w.Now + 60);
        w.Run(autopilot, _ => w.Now >= until, 2000, _ =>
        {
            if (w.Now >= lastHit + 3)
            {
                lastHit = w.Now;
                CreatureHits(w);
            }
        });

        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Contains(w.Lines, l => l.StartsWith($"ladder: errand: level 18: {Key} waits for the next lull (Tusker Guard hit her ", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot fight: stop asked (errand-due)", StringComparison.Ordinal));

        w.Run(autopilot, _ => w.Lines.Any(l => l.StartsWith("autopilot fight: stop asked (errand-due)", StringComparison.Ordinal)), 2000);

        Assert.InRange(w.Now - lastHit, HostileWatch.AttackQuietSeconds, HostileWatch.AttackQuietSeconds + 2); // the lull, not the creature's leaving
        Assert.True(w.Trip.View.State.Objects.TryGet(StandingCreature, out _));
        Assert.Contains(w.Lines, l => l.StartsWith($"ladder: errand: act: level 18, the lull came (Tusker Guard hit her 10", StringComparison.Ordinal));
        w.Run(autopilot, a => a.LadderErrands > 0, 20000);
        Assert.Single(Quests(w));
    }

    [Fact]
    public void At_a_way_home_the_bands_last_level_runs_the_errand_before_the_held_trophy()
    {
        var quest = Errand(before: 18); // she is 17: the band's last level
        QuestTimers? timers = null;
        var (w, autopilot, t) = DueInTheFight(
            quest,
            (spec, world) => spec.Arguments[JourneyPlans.QuestArgument] == Key ? Completes(spec, quest, timers!) : TrophyQuestTests.TurnIn(spec, world),
            tusk: true,
            TrophyQuestTests.TuskFemale(ground: Lodge));
        timers = t;
        w.Run(autopilot, a => a.LadderErrands > 0 && a.State != AutopilotState.Trip, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        var keys = Quests(w).Select(s => s.Arguments[JourneyPlans.QuestArgument]).ToArray();
        Assert.Equal(Key, keys[0]); // on master the trophy went first (D58), and its reward could carry her past the band
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: key={Key}: check before: level 17 is the last of its ladder band (from 10 before 18 once), so the errand goes first; the trophy tusk-female waits (it stays held and due)", StringComparison.Ordinal) && l.EndsWith("(m6-errand-band-closing)", StringComparison.Ordinal));
        Assert.Equal(1, autopilot.LadderErrands);
    }
}

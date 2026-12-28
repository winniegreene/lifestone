using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The level stop's hold over the scripted ACE (<c>--autopilot-finish</c>, docs/session.md section 213): a climber already at her stop level, with the Atlan wand's errand due. Without the option the level stops the run as
/// before. With the wand named the hold stands until the wand is done: a failure sets the errand aside for one buff cycle and releases nothing, a step that can start ends the hunt at the next lull, and a stop request
/// stops the run at once with the goal undone.
/// </summary>
public sealed partial class LadderErrandTests
{
    /// <summary>The rig's climber is level 17 (<see cref="TrophyQuestTests.MakeClimber"/>), so the level rule is due from the run's first read; the wand's band holds her.</summary>
    private (ApWorld World, AutopilotScenario Autopilot) AtHerStopLevel(FinishGoals finish, Func<StationSpec, Quest, QuestTimers, IStationRun?> script)
    {
        var wand = Errand(from: 10, before: 30, key: FinishRule.WandKey);
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => script(spec, wand, timers), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = finish, Villa = false });
        autopilot.TrophyQuests = [wand];
        return (w, autopilot);
    }

    [Fact]
    public void Without_the_finish_option_the_level_stops_the_run_and_the_wand_is_not_started()
    {
        var (w, autopilot) = AtHerStopLevel(FinishGoals.None, (_, _, _) => throw new InvalidOperationException("the level stop must not start the errand"));

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 20000));

        Assert.Equal("level", autopilot.StopName);
        Assert.Empty(Quests(w));
        Assert.False(autopilot.FinishHolds);
        Assert.DoesNotContain(w.Lines, l => l.Contains(AutopilotScenario.FinishLinePrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void With_the_wand_named_the_level_stop_is_held_the_errand_runs_and_its_end_lets_the_stop_go()
    {
        var (w, autopilot) = AtHerStopLevel(FinishGoals.Wand, (spec, wand, timers) => Completes(spec, wand, timers));

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 40000));

        Assert.Equal("level", autopilot.StopName);
        var spec = Assert.Single(Quests(w));
        Assert.Equal(FinishRule.WandKey, spec.Arguments[JourneyPlans.QuestArgument]);
        Assert.Equal(1, autopilot.LadderErrands);
        var lines = w.Lines.ToList();
        var held = lines.FindIndex(l => l.StartsWith("autopilot finish: the level stop is held: level 17 has reached --autopilot-level=17, and --autopilot-finish=wand names goals still open: wand=open villa=not-asked turn-ins=not-asked: wand: open (due): ", StringComparison.Ordinal));
        var ended = lines.FindIndex(l => l.StartsWith($"autopilot quest: ended key={FinishRule.WandKey} ok=yes done=yes", StringComparison.Ordinal));
        var released = lines.FindIndex(l => l.StartsWith("autopilot finish: the hold is released at level 17 after ", StringComparison.Ordinal) && l.Contains(": wand=done villa=not-asked turn-ins=not-asked: wand: done (done-once): ", StringComparison.Ordinal) && l.EndsWith("; the level stop goes on", StringComparison.Ordinal));
        var stopped = lines.FindIndex(l => l.StartsWith("autopilot stop=level", StringComparison.Ordinal));
        Assert.True(held >= 0 && ended > held && released > ended && stopped > released, $"held={held} ended={ended} released={released} stopped={stopped}");
        Assert.Contains(autopilot.Lines, l => l.StartsWith("autopilot finish: stop=level asked=wand held=yes wand=done villa=not-asked turn-ins=not-asked: wand: done (done-once): ", StringComparison.Ordinal));
        Assert.Contains(autopilot.Lines, l => l.StartsWith("autopilot done ok=yes ", StringComparison.Ordinal) && l.Contains(" stop=level ", StringComparison.Ordinal));

        var story = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        Assert.Contains("Reached level 17. Staying out to finish: the Atlan wand.", story);
        Assert.Contains("Nothing left to stay out for: the Atlan wand is done.", story);
        Assert.Null(autopilot.FinishHoldPlain);
    }

    private static List<string> Story(AutopilotScenario autopilot) => [.. Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text)];

    private const string NoAnswer = "give:no-answer";

    /// <summary>A quest station that fails on its first call and completes on every later one; each call's session clock is recorded.</summary>
    private Func<StationSpec, Quest, QuestTimers, IStationRun?> FailsOnce(Func<ApWorld> world, List<double> calls, string fail = NoAnswer) => (spec, wand, timers) =>
    {
        calls.Add(world().Now);
        return calls.Count == 1
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => Fields(spec, done: false, fail)) { Failure = fail + ": the test's failure" }
            : Completes(spec, wand, timers);
    };

    [Fact]
    public void A_wand_that_fails_under_the_hold_keeps_the_stop_held_is_not_called_within_one_buff_cycle_and_is_called_again_after_it()
    {
        ApWorld? world = null;
        var calls = new List<double>();
        var (w, autopilot) = AtHerStopLevel(FinishGoals.Wand, FailsOnce(() => world!, calls));
        world = w;

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 80000));

        Assert.Equal("level", autopilot.StopName);
        Assert.Equal(2, calls.Count); // the failure, and one call once the buff cycle had passed: never a loop, never for ever
        Assert.True(calls[1] - calls[0] >= SetAsides.CycleSeconds, $"called again {calls[1] - calls[0]:0.0} s after the failure, inside the buff cycle of {SetAsides.CycleSeconds:0} s");
        Assert.Equal(1, autopilot.LadderErrands);
        var lines = w.Lines.ToList();
        var stop = $"failed:quest:{FinishRule.WandKey}:{NoAnswer}";
        var failed = lines.FindIndex(l => l.StartsWith($"autopilot quest: ladder errand failed: key={FinishRule.WandKey} stop={stop}", StringComparison.Ordinal) && l.Contains($": {stop}, failure 1 of this run; set aside for one buff cycle and weighed again in 45 min; the climb goes on", StringComparison.Ordinal));
        var waits = lines.FindIndex(l => l.StartsWith("autopilot finish: ", StringComparison.Ordinal) && l.Contains($"wand=open villa=not-asked turn-ins=not-asked: wand: open (set-aside): it failed ({stop}, failure 1 of this run; set aside for one buff cycle and weighed again in ", StringComparison.Ordinal));
        var back = lines.FindIndex(l => l == $"autopilot set-aside: key={FinishRule.WandKey}: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since {stop} (failure 1 of this run): it is weighed again by its own rules");
        var released = lines.FindIndex(l => l.StartsWith("autopilot finish: the hold is released at level 17 after ", StringComparison.Ordinal));
        Assert.True(failed >= 0 && waits > failed && back > waits && released > back, $"failed={failed} waits={waits} back={back} released={released}");
        Assert.Single(lines, l => l.StartsWith("autopilot finish: the hold is released", StringComparison.Ordinal)); // the failure released nothing
        Assert.Contains(lines, l => l.StartsWith("autopilot finish: work: act: the ladder errand " + FinishRule.WandKey, StringComparison.Ordinal)); // weighed again, it ended the hunt at a lull
        Assert.Contains(autopilot.Lines, l => l.StartsWith("autopilot finish: stop=level asked=wand held=yes wand=done villa=not-asked turn-ins=not-asked: wand: done (done-once): ", StringComparison.Ordinal));

        var story = Story(autopilot);
        Assert.Contains("Trying the Atlan wand again.", story);
        Assert.Contains("Heading home to work on the Atlan wand: it can go on now.", story);
        foreach (var text in story)
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }
    }

    [Fact]
    public void A_stop_request_stops_the_run_at_once_under_the_hold_and_the_wand_reads_undone()
    {
        ApWorld? world = null;
        var calls = new List<double>();
        var (w, autopilot) = AtHerStopLevel(FinishGoals.Wand, FailsOnce(() => world!, calls));
        world = w;
        w.Run(autopilot, a => calls.Count == 1 && a.State == AutopilotState.Fight, 40000);
        Assert.Null(autopilot.StopName);
        Assert.True(autopilot.FinishHolds); // the failure did not release the level stop
        Assert.Equal("Reached level 17. Staying out to finish: the Atlan wand.", autopilot.FinishHoldPlain);
        Assert.Contains("Could not finish the Atlan wand. Trying again in 45 minutes.", Story(autopilot));

        var asked = w.Now;
        autopilot.RequestStop("test");
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 20000));

        Assert.Equal("request:test", autopilot.StopName);
        Assert.Single(calls);
        Assert.True(w.Now - asked < SetAsides.CycleSeconds, "the request did not wait for the set-aside");
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot finish: the hold is released", StringComparison.Ordinal));
        Assert.Contains(autopilot.Lines, l => l.StartsWith($"autopilot finish: stop=request:test asked=wand held=yes wand=undone villa=not-asked turn-ins=not-asked: wand: undone: the run was stopped (request:test) with it at (set-aside): it failed (failed:quest:{FinishRule.WandKey}:{NoAnswer}, ", StringComparison.Ordinal));
    }

    /// <summary>
    /// No town trip is forced here. The wand's first call loses its roll, which sets nothing aside: under the hold the cycle's check starts it again at once, with no logistics trip between the two calls.
    /// </summary>
    [Fact]
    public void Under_the_hold_a_wand_whose_roll_was_lost_starts_again_at_the_cycles_check_without_waiting_for_a_town_trip()
    {
        ApWorld? world = null;
        var calls = new List<double>();
        var wand = Errand(from: 10, before: 30, key: FinishRule.WandKey);
        var timers = new QuestTimers("Winnie");
        var script = FailsOnce(() => world!, calls, "combine:" + RecipeOutcomes.FailedRoll);
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => script(spec, wand, timers), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, Level = 17, Finish = FinishGoals.Wand, Villa = false });
        autopilot.TrophyQuests = [wand];
        world = w;

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 40000));

        Assert.Equal("level", autopilot.StopName);
        Assert.Equal(2, calls.Count);
        Assert.True(calls[1] - calls[0] < SetAsides.CycleSeconds, "a lost roll sets nothing aside");
        var made = w.Factory.Made.Select(m => m.Kind).ToList();
        var first = made.IndexOf(StationKinds.Quest);
        var second = made.LastIndexOf(StationKinds.Quest);
        Assert.True(second > first && !made.Skip(first).Take(second - first).Contains(StationKinds.Logistics), string.Join(",", made)); // no town trip between the calls
        var lines = w.Lines.ToList();
        var lost = lines.FindIndex(l => l.Contains("the roll was lost", StringComparison.Ordinal));
        var again = lines.FindLastIndex(l => l.StartsWith("autopilot finish: work: the level stop's hold at level 17: the ladder errand " + FinishRule.WandKey, StringComparison.Ordinal) && l.EndsWith(": it starts at this check, not at the next town trip", StringComparison.Ordinal));
        Assert.True(lost >= 0 && again > lost, $"lost={lost} again={again}");
    }

    /// <summary>
    /// The wand's first call never ends, so the Trip state's watchdog cuts it. A cut sets nothing aside. Under the hold it is not started again in the same cycle: the next call comes after a town trip, and the
    /// run goes on to its level stop. Started again at once, the same stall would spend the cycle's recoveries and stop the run.
    /// </summary>
    [Fact]
    public void Under_the_hold_a_cut_wand_errand_is_not_started_again_before_a_town_trip_and_the_run_goes_on()
    {
        ApWorld? world = null;
        var calls = new List<double>();
        var wand = Errand(from: 10, before: 30, key: FinishRule.WandKey);
        var timers = new QuestTimers("Winnie");
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = FinishGoals.Wand, Villa = false };
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec =>
        {
            calls.Add(world!.Now);
            return calls.Count == 1 ? new ScriptedRun(spec.Name, _ => null, () => Fields(spec, done: false, "none")) : Completes(spec, wand, timers);
        }, timers, options: options);
        autopilot.TrophyQuests = [wand];
        world = w;

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 120000));

        Assert.Equal("level", autopilot.StopName);
        Assert.Equal(2, calls.Count); // the stalled call, and one more after a town trip: not one a cycle's check
        var lines = w.Lines.ToList();
        Assert.Single(lines, l => l.StartsWith($"autopilot quest: the errand {FinishRule.WandKey} was cut", StringComparison.Ordinal));
        var made = w.Factory.Made.Select(m => m.Kind).ToList();
        var first = made.IndexOf(StationKinds.Quest);
        var second = made.LastIndexOf(StationKinds.Quest);
        Assert.True(second > first && made.Skip(first).Take(second - first).Contains(StationKinds.Logistics), string.Join(",", made)); // a town trip between the calls
        Assert.Single(lines, l => l.StartsWith("autopilot finish: the hold is released", StringComparison.Ordinal)); // released by the wand's end alone
    }

    private static readonly EnchantmentDesc Vitae = new(666, 1, 666, 0, 666, 0, 1800.0, 0x50000001, 0f, 0f, 0.0, EnchantmentRules.Multiplicative, 0, 0.95f, 0, EnchantmentBucket.Vitae);

    /// <summary>
    /// She dies in the wand's errand, and vitae is on her when its buff cycle has passed. The errand is weighed again and waits: no call while the vitae stands, the wait named in the log, the rule's reason and
    /// the story. Once the vitae is gone the hold's work starts it, and the run ends at its level stop.
    /// </summary>
    [Fact]
    public void After_a_death_in_the_wand_errand_it_waits_while_vitae_is_on_her_and_starts_once_the_vitae_is_gone()
    {
        ApWorld? world = null;
        var calls = new List<double>();
        var wand = Errand(from: 10, before: 30, key: FinishRule.WandKey);
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec =>
        {
            calls.Add(world!.Now);
            return calls.Count == 1
                ? new ScriptedRun(spec.Name, step =>
                {
                    if (step == 0)
                    {
                        world.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain on the errand!", 0, DeathNoticeSource.VictimNotification));
                    }

                    return null;
                }, () => Fields(spec, done: false, "none"))
                : Completes(spec, wand, timers);
        }, timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, Level = 17, Finish = FinishGoals.Wand, Villa = false });
        autopilot.TrophyQuests = [wand];
        world = w;
        w.Run(autopilot, a => calls.Count == 1 && a.State == AutopilotState.Fight && Kinds(w).Contains("death"), 30000);
        Assert.Equal((1, AutopilotState.Fight), (calls.Count, autopilot.State));

        w.Trip.Vendor.State.Self.Qualities.Enchantments = [Vitae];
        var stop = $"failed:quest:{FinishRule.WandKey}:death";
        var back = $"autopilot set-aside: key={FinishRule.WandKey}: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since {stop} (failure 1 of this run): it is weighed again by its own rules";
        w.Run(autopilot, a => a.StopName is not null || calls.Count > 1 || (w.Lines.Contains(back) && w.Now - calls[0] > SetAsides.CycleSeconds + 600), 80000);

        Assert.Null(autopilot.StopName);
        Assert.True(autopilot.FinishHolds);
        Assert.Single(calls); // weighed again ten minutes ago, and not walked into with the vitae on her
        Assert.Contains(back, w.Lines);
        Assert.Single(w.Lines, l => l.StartsWith($"autopilot set-aside: key={FinishRule.WandKey}: check before: she died in it ({stop}, failure 1 of this run) and her vitae is 5%: it starts when the vitae is gone", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: ", StringComparison.Ordinal) && l.Contains("wand: open (waits-to-recover): due, and its start waits for her vitae: she died in it", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot finish: work: act: the ladder errand " + FinishRule.WandKey, StringComparison.Ordinal)); // no fight was ended for it
        var story = Story(autopilot);
        Assert.Contains("She died working on the Atlan wand and is still weakened: waiting to recover before trying it again.", story);
        Assert.DoesNotContain("Trying the Atlan wand again.", story);

        w.Trip.Vendor.State.Self.Qualities.Enchantments = [];
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 40000));

        Assert.Equal("level", autopilot.StopName);
        Assert.Equal(2, calls.Count);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: work: act: the ladder errand " + FinishRule.WandKey, StringComparison.Ordinal));
    }

    /// <summary>
    /// The wand has a roll step and the rig's climber has no Alchemy, so its start waits for its roll. Under the hold each cycle's check owes a spend, and the Mastery's TODO is said once. A wand that is out of
    /// reach owes none (<see cref="VillaClimbTests"/> proves that beside a villa's hold).
    /// </summary>
    [Fact]
    public void Under_the_hold_a_wand_that_waits_for_its_roll_owes_a_spend_to_each_cycles_check_and_names_the_mastery_todo_once()
    {
        var wand = WithRoll(Errand(from: 10, before: 30, key: FinishRule.WandKey));
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, _ => throw new InvalidOperationException("an errand that waits for its roll must not start"), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = FinishGoals.Wand, Villa = false });
        autopilot.TrophyQuests = [wand];
        const string Owed = "autopilot finish: the wand's start waits for its roll (";
        w.Run(autopilot, a => a.StopName is not null || w.Lines.Count(l => l.StartsWith(Owed, StringComparison.Ordinal)) >= 2, 40000);

        Assert.Null(autopilot.StopName);
        Assert.True(autopilot.FinishHolds);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: ", StringComparison.Ordinal) && l.Contains("wand: open (waits-for-roll): due, and its start waits for its roll: ", StringComparison.Ordinal));
        var owed = w.Lines.Where(l => l.StartsWith(Owed, StringComparison.Ordinal)).ToList();
        Assert.Equal(2, owed.Count);
        Assert.All(owed, l => Assert.EndsWith(": a spend is owed to this cycle's check at level 17, so the experience earned under the hold buys toward it", l, StringComparison.Ordinal));
        Assert.Empty(Quests(w));

        autopilot.RequestStop("test");
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 20000));
        Assert.Equal("request:test", autopilot.StopName);
        Assert.Contains(autopilot.Lines, l => l.StartsWith("autopilot finish: stop=request:test asked=wand held=yes wand=undone villa=not-asked turn-ins=not-asked: wand: undone: the run was stopped (request:test) with it at (waits-for-roll): ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The wand's file names the base skill the made wand asks to be wielded. While her base is under it the errand does not start, and under the hold each cycle's check owes a spend, as for the roll. With her base
    /// at the rule the errand starts.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_wand_whose_wield_rule_her_base_skill_is_under_waits_and_owes_a_spend_and_one_she_meets_starts(bool under)
    {
        // The rule's base: one no climber holds, or one every trained climber holds.
        var wand = WithWield(Errand(from: 10, before: 30, key: FinishRule.WandKey), under ? 10_000u : 1u);
        var timers = new QuestTimers("Winnie");
        var started = 0;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec =>
        {
            if (under)
            {
                throw new InvalidOperationException("an errand that waits for its wield rule must not start");
            }

            started++;
            return Completes(spec, wand, timers);
        }, timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = FinishGoals.Wand, Villa = false });
        autopilot.TrophyQuests = [wand];
        const string Owed = "autopilot finish: the wand's start waits for its wield rule (";
        const string Waits = "autopilot quest: key=" + FinishRule.WandKey + ": the errand waits for its wield rule (m6-wand-waits-wield): base War Magic ";
        w.Run(autopilot, a => a.StopName is not null || started > 0 || w.Lines.Count(l => l.StartsWith(Owed, StringComparison.Ordinal)) >= 2, 40000);

        if (!under)
        {
            Assert.True(started > 0, "the errand starts once her base skill meets the wield rule");
            Assert.DoesNotContain(w.Lines, l => l.StartsWith(Waits, StringComparison.Ordinal));
            return;
        }

        Assert.Null(autopilot.StopName);
        Assert.True(autopilot.FinishHolds);
        Assert.Contains(w.Lines, l => l.StartsWith(Waits, StringComparison.Ordinal) && l.Contains(" is under the 10000 the item it makes (46128) asks to be wielded; the level-up spend buys toward it", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: ", StringComparison.Ordinal) && l.Contains("wand: open (waits-for-wield): due, and its start waits for its wield rule: base War Magic ", StringComparison.Ordinal));
        Assert.Equal(2, w.Lines.Count(l => l.StartsWith(Owed, StringComparison.Ordinal)));
        Assert.Empty(Quests(w));
    }

    /// <summary>A wield rule can ask a level alone: the errand waits for it, and starts once she has it.</summary>
    [Theory]
    [InlineData(100, false)]
    [InlineData(1, true)]
    public void An_errand_whose_item_asks_a_level_waits_for_the_level(int asked, bool starts)
    {
        var quest = Errand(from: 10, before: 30, key: FinishRule.WandKey);
        quest = quest with { Ladder = quest.Ladder! with { Wield = new QuestWield(46128, 0, 0) { Level = asked } } };
        var timers = new QuestTimers("Winnie");
        var started = 0;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec =>
        {
            started++;
            return Completes(spec, quest, timers);
        }, timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = FinishGoals.Wand, Villa = false });
        autopilot.TrophyQuests = [quest];
        const string Waits = "autopilot quest: key=" + FinishRule.WandKey + ": the errand waits for its wield rule (m6-wand-waits-wield): level ";
        w.Run(autopilot, a => a.StopName is not null || started > 0 || w.Lines.Any(l => l.StartsWith(Waits, StringComparison.Ordinal)), 40000);

        Assert.Equal(starts, started > 0);
        Assert.Equal(!starts, w.Lines.Any(l => l.StartsWith(Waits, StringComparison.Ordinal) && l.Contains(" is under the 100 the item it makes (46128) asks to be wielded", StringComparison.Ordinal)));
    }

    /// <summary>The errand with a wield rule: the made wand 46128 asks base War Magic <paramref name="baseSkill"/> (the Atlan wand's file asks 290).</summary>
    internal static Quest WithWield(Quest quest, uint baseSkill) => quest with { Ladder = quest.Ladder! with { Wield = new QuestWield(46128, Lifestone.Client.Session.Mage.MageTemplate.WarMagic, baseSkill) } };

    /// <summary>The errand with a recipe step that rolls: Alchemy against 150, the Atlan wand's own roll (its file's recipe step).</summary>
    internal static Quest WithRoll(Quest quest) => quest with { Steps = [.. quest.Steps, TrophyQuestTests.Step(1, QuestStepKind.Go, "the roll's step") with { RecipeSkill = Lifestone.Client.Session.Mage.MageTemplate.Alchemy, RecipeDifficulty = 150 }] };

    [Fact]
    public void A_wand_whose_band_starts_over_the_stop_level_is_named_out_of_reach_at_the_runs_start_and_holds_nothing()
    {
        var wand = Errand(from: 30, before: 60, key: FinishRule.WandKey);
        var timers = new QuestTimers("Winnie");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, _ => throw new InvalidOperationException("an errand out of reach must not start"), timers, options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = FinishGoals.Wand, Villa = false });
        autopilot.TrophyQuests = [wand];

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 20000));

        Assert.Equal("level", autopilot.StopName);
        Assert.False(autopilot.FinishHolds);
        var lines = w.Lines.ToList();
        var start = lines.FindIndex(l => l.StartsWith("autopilot finish: start: level 17, --autopilot-level=17, --autopilot-finish=wand: this run cannot finish wand as it was launched, and its level stop will not wait for them: wand: out-of-reach (below-band): out of reach at this level: the run stops at level 17, under the errand's first level 30", StringComparison.Ordinal));
        var notHeld = lines.FindIndex(l => l.StartsWith("autopilot finish: the level stop is not held: level 17 ", StringComparison.Ordinal));
        Assert.True(start >= 0 && notHeld > start, $"start={start} notHeld={notHeld}"); // said at the start, before the stop's own read
        Assert.Contains("This run cannot finish everything it was asked to: the Atlan wand is out of reach at this level.", Story(autopilot));
        Assert.Contains(autopilot.Lines, l => l.StartsWith("autopilot finish: stop=level asked=wand held=no wand=out-of-reach ", StringComparison.Ordinal));
    }

    /// <summary>
    /// A settings file that runs the wand from a level above hers, inside the run: the start reads it open and waiting for that level, with no WARN, and the HUD names the level. Qwinnie's run read it off
    /// (one-window.log, 2026-12-07T22:43:08.724Z: level 51, <c>atlan-wand = 65</c>, stop 126, <c>wand: off (quests-off)</c>).
    /// </summary>
    [Fact]
    public void A_wand_the_settings_file_runs_from_a_later_level_waits_for_it_and_is_not_called_off_at_the_start()
    {
        const string File = "Autopilot-Test.ini";
        var wand = Errand(from: 10, before: 30, key: FinishRule.WandKey);
        var settings = AutopilotSettingsFile.Parse($"[Quests]\n{FinishRule.WandKey} = 20\n", null, AutopilotSettingsFile.QuestKeys()).Settings;
        var live = new AutopilotSettingsLive(File, () => null, _ => { }, new HashSet<string>(StringComparer.Ordinal), s => AutopilotGroundRules.Of(File, s), AutopilotGroundRules.Of(File, settings));
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 126, Finish = FinishGoals.Wand, Villa = false }.WithSettings(live);
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, _ => throw new InvalidOperationException("the wand waits for level 20"), new QuestTimers("Winnie"), options: options);
        autopilot.TrophyQuests = [wand];

        w.Run(autopilot, _ => w.Lines.Any(l => l.Contains("autopilot finish: start: ", StringComparison.Ordinal)), 4000); // the start line is logged, never one of the autopilot's own cycle lines

        var start = Assert.Single(w.Lines, l => l.Contains("autopilot finish: start: ", StringComparison.Ordinal));
        Assert.EndsWith("autopilot finish: start: level 17, --autopilot-level=126, --autopilot-finish=wand: every asked goal is in reach of this run: wand=open villa=not-asked turn-ins=not-asked: wand: open (waits-for-level): the settings file runs atlan-wand from level 20 and she is level 17: it waits for that level", start, StringComparison.Ordinal);
        Assert.Contains("Later in this climb: the Atlan wand waits for level 20.", Story(autopilot));
        Assert.DoesNotContain(Story(autopilot), s => s.StartsWith("This run cannot finish", StringComparison.Ordinal));
    }

    /// <summary>
    /// The rig's climber holds a Female Tusker Tusk that is due, and reaches her stop level in the fight. A held trophy alone holds nothing: the level stops the run, and the stop's own way home hands the tusk in.
    /// </summary>
    [Fact]
    public void With_the_turn_ins_named_a_held_due_trophy_alone_does_not_hold_the_stop_and_the_stops_way_home_hands_it_in()
    {
        ApWorld? world = null;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: true, spec => TrophyQuestTests.TurnIn(spec, world!), new QuestTimers("Winnie"), options: new AutopilotOptions { Job = AutopilotJob.LevelUp, Level = 18, Finish = FinishGoals.TurnIns, Villa = false });
        world = w;
        w.Run(autopilot, a => a.State == AutopilotState.Fight, 20000);
        Assert.Equal((AutopilotState.Fight, null), (autopilot.State, autopilot.StopName));
        Assert.Empty(Quests(w));
        w.Level(18);

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 40000));

        Assert.Equal("level", autopilot.StopName);
        Assert.Single(Quests(w)); // the stop's way home, not a hold
        Assert.False(autopilot.FinishHolds);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot finish: the level stop is held", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: the level stop is not held: level 18 ", StringComparison.Ordinal)
            && l.Contains(": wand=not-asked villa=not-asked turn-ins=done: turn-ins: done (trophies-at-the-stop): no kill task's kills are complete with its talk owed; held and due, handed in on the stop's own way home: tusk-female", StringComparison.Ordinal));
        Assert.Contains(autopilot.Lines, l => l.StartsWith("autopilot finish: stop=level asked=turn-ins held=no wand=not-asked villa=not-asked turn-ins=done: turn-ins: done (none-owed): ", StringComparison.Ordinal)); // the tusk was handed in on the way home
    }
}

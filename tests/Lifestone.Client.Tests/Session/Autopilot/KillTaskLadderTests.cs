using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 14 guard task, the scheduling over the scripted ACE and the dial (<see cref="AutopilotMoveOnLoopTests.Climb"/>, as the trial's tests): the climber at level 55 (M6 barracks and armory, the owner's decision of 2026-11-21: the Armory's band from 50; the Abode's 41 before) on the Armory's rung with
/// <c>--autopilot-ladder-quests=tusker-guard-kill-task</c>. Unread and due, the task's talk is made from home before she leaves (the quest station's steps 0-1), the giver's start arms the counter, and the next rung read moves her to the
/// Tusker Barracks by a normal rung change. Armed, the dial's start builds the run on the Barracks and she fights there with the ladder's own fight; the server's complete line ends the fight in a lull, the turn-in starts from there
/// (steps 3-4), and after it her rung's own ground, the Armory, by a normal rung change.
/// </summary>
public sealed class KillTaskLadderTests(ITestOutputHelper output)
{
    private const string Barracks = "tusker-barracks";
    private const string Armory = "tusker-armory"; // M6 barracks and armory: her rung's own ground at 55
    private const string Key = "tusker-guard-kill-task";
    private static readonly DateTimeOffset LongAgo = DateTimeOffset.UnixEpoch.AddYears(-50); // before the scripted clock, so a completion made then is long due again
    private const string Start = "If you wish to do the same you must first go out and experience combat with these creatures. Return to me after you have killed 500 Tusker Guards and I will reward you.";
    private const string TurnIn = "Excellent, now go contemplate what you have learned from fighting the Tusker Guards. You may be able to apply these pratices in various different types of combat with a great variety of creatures.";

    /// <summary>The climber at level 55 with the task selected (the quest selection names it alone unless <paramref name="selected"/> says more: no other errand), every gate line up and the bot's hour standing, the Armory's and the Barracks' stock in the pack.</summary>
    private (AutopilotMoveOnLoopTests.Climb Climb, List<StationSpec> Quests) Climb(LadderKillTask task, Func<StationSpec, int, AutopilotMoveOnLoopTests.Climb, ScenarioStatus?> talk, string selected = Key, IReadOnlyList<Quest>? trophies = null, Func<string, int>? active = null, Func<AutopilotOptions, AutopilotOptions>? more = null, int level = 55, Action<AutopilotScenario>? setUp = null)
    {
        var selection = LadderQuestSelection.Parse(selected, QuestCatalog.All, out _)!;
        var c = new AutopilotMoveOnLoopTests.Climb(output, tripFirst: false, level: level, active: active, withOptions: o => (more ?? (static x => x))(o with { LadderQuests = true, QuestSelection = selection, KillTasks = [task] }), trophyQuests: trophies, setUp: setUp);
        foreach (var key in new[] { Barracks, Armory, "tusker-abode", task.Ground }.Distinct())
        {
            foreach (var line in GroundCatalog.Get(key).Supplies.Stock)
            {
                c.World.Trip.Own(line.Name, line.Wcid, VendorRig.MiscType, 1, (ushort)line.Keep);
            }
        }

        var quests = new List<StationSpec>();
        var prior = c.World.Factory.Script;
        c.World.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Quest)
            {
                return prior?.Invoke(spec);
            }

            quests.Add(spec);
            return new ScriptedRun(spec.Name, step => talk(spec, step, c), () => spec.Arguments[JourneyPlans.StepsArgument] == task.TurnInSteps
                ? $"key={Key} from=home steps=2/5 done=yes xp=+20000000 reward_line=20000000 timer=saved ok=yes fail=none steps=3-4"
                : $"key={Key} from=home steps=2/5 done=partial xp=+0 reward_line=0 timer=none ok=yes fail=none steps=0-1");
        };
        return (c, quests);
    }

    /// <summary>The server says <paramref name="text"/> (a system line: the counter, the giver's lines as the client's chat holds them).</summary>
    private static void Say(AutopilotMoveOnLoopTests.Climb c, string text) => c.World.Trip.Vendor.R.Raw(AceWireWriters.ServerMessage(text, 0));

    /// <summary>The scripted talk: on its first step the giver's lines, then two steps for the client to read them, standing at home as the station's way home leaves her.</summary>
    private static ScenarioStatus? Talk(AutopilotMoveOnLoopTests.Climb c, int step, params string[] lines)
    {
        if (step == 0)
        {
            foreach (var line in lines)
            {
                Say(c, line);
            }

            var home = c.Ground.Home;
            c.World.Trip.Vendor.StandAt(home.LifestoneCell, home.LifestonePoint);
        }

        return step >= 3 ? ScenarioStatus.Succeeded : null;
    }

    private static IReadOnlyList<string> TaskLines(AutopilotMoveOnLoopTests.Climb c) => [.. c.Lines.Where(l => l.StartsWith(LadderKillTask.LinePrefix, StringComparison.Ordinal))];

    [Fact]
    public void Unread_and_due_the_talk_is_made_from_home_its_start_arms_the_counter_and_the_rung_change_takes_her_to_the_Barracks()
    {
        var task = new LadderKillTask(QuestCatalog.Get(Key));
        var (c, quests) = Climb(task, (_, step, x) => Talk(x, step, Start));

        c.Press();
        c.Run(x => x.FightsOn(Barracks), frames: 6000);
        c.Print();

        var arm = Assert.Single(quests);
        Assert.Equal((Key, JourneyPlans.FromHome, "0-1"), (arm.Arguments[JourneyPlans.QuestArgument], arm.Arguments[JourneyPlans.FromArgument], arm.Arguments[JourneyPlans.StepsArgument]));
        Assert.Equal((KillTaskPhase.Armed, 0), (task.Phase, task.Counter));
        Assert.True(c.FightsOn(Barracks), "she fights on the Barracks after the arm");
        Assert.Equal([Armory, Barracks], c.Grounds); // the dial's start on her rung's ground; the talk before she left home; the rung change to the task's ground
        Assert.Empty(c.Stopped);
        var lines = TaskLines(c);
        Assert.Contains(lines, l => l.Contains(": errand: the arm (his reply reads the counter", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("phase=armed counter=0/500 read=talk", StringComparison.Ordinal) && l.Contains("the server armed the counter at 0", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains(": armed: the next rung read takes tusker-barracks in place of her rung's ground", StringComparison.Ordinal));
        Assert.Contains(c.Lines, l => l.StartsWith("ladder: move-on: level 55: the kill task's rung change: ", StringComparison.Ordinal));
        Assert.DoesNotContain(c.Lines, l => l.Contains("errand=ladder from=home", StringComparison.Ordinal)); // the selection names the task alone: no ladder errand runs
    }

    /// <summary>With the settings file deciding (no quest selection given), the kill task's word decides the arm: <c>auto</c> arms it as a selection naming it does; <c>command</c> starts no round, by name, and she stays on her rung.</summary>
    [Theory]
    [InlineData("auto", true)]
    [InlineData("50-60", true)]
    [InlineData("command", false)]
    [InlineData("60", false)]
    public void With_the_settings_file_the_kill_tasks_word_decides_the_arm(string word, bool arms)
    {
        var task = new LadderKillTask(QuestCatalog.Get(Key));
        var rules = AutopilotGroundRules.Of("Autopilot-Test.ini", AutopilotSettingsFile.Parse($"[Quests]\n{Key} = {word}\n").Settings);
        var (c, quests) = Climb(task, (_, step, x) => Talk(x, step, Start), more: o => o with { QuestSelection = null, GroundRules = rules });

        c.Press();
        static bool NoArm(AutopilotMoveOnLoopTests.Climb x) => TaskLines(x).Any(l => l.Contains(": no arm: settings:command: tusker-guard-kill-task is ", StringComparison.Ordinal));
        c.Run(x => arms ? x.FightsOn(Barracks) : NoArm(x), frames: 6000);
        c.Print();

        Assert.Empty(c.Stopped);
        if (arms)
        {
            Assert.Equal("0-1", Assert.Single(quests).Arguments[JourneyPlans.StepsArgument]);
            Assert.Equal(KillTaskPhase.Armed, task.Phase);
            Assert.True(c.FightsOn(Barracks));
        }
        else
        {
            Assert.True(NoArm(c));
            Assert.Empty(quests); // no talk from home: the round is not started
            Assert.Equal(KillTaskPhase.Unread, task.Phase);
            Assert.DoesNotContain(Barracks, c.Grounds);
        }
    }

    /// <summary>The file's <c>once</c> word: she arms the kill task until it was completed once (her quest timers), and then starts no round by herself, by name.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void With_the_word_once_the_kill_task_starts_no_second_round(bool completed, bool arms)
    {
        var quest = QuestCatalog.Get(Key);
        var task = new LadderKillTask(quest);
        var rules = AutopilotGroundRules.Of("Autopilot-Test.ini", AutopilotSettingsFile.Parse($"[Quests]\n{Key} = once\n").Settings);
        var (c, quests) = Climb(task, (_, step, x) => Talk(x, step, Start), more: o => o with { QuestSelection = null, GroundRules = rules }, setUp: s =>
        {
            if (completed)
            {
                s.QuestTimersForTest.Complete(quest, LongAgo, QuestTimers.HowReply); // long due again: only her file's word keeps the round away
            }
        });

        c.Press();
        static bool NoArm(AutopilotMoveOnLoopTests.Climb x) => TaskLines(x).Any(l => l.Contains(": no arm: settings:once: tusker-guard-kill-task is once in ", StringComparison.Ordinal));
        c.Run(x => arms ? x.FightsOn(Barracks) : NoArm(x), frames: 6000);
        c.Print();

        Assert.Empty(c.Stopped);
        Assert.Equal(arms, c.FightsOn(Barracks));
        Assert.Equal(arms ? 1 : 0, quests.Count);
        Assert.Equal(!arms, NoArm(c));
    }

    [Theory]
    [InlineData("tusks,tusker-guard-kill-task", true)]
    [InlineData("tusker-guard-kill-task", false)]
    public void On_the_Barracks_the_fight_keeps_the_Guard_Tusk_only_when_the_tusks_are_selected(string selected, bool wanted)
    {
        var task = new LadderKillTask(QuestCatalog.Get(Key));
        task.Read(new Lifestone.Client.Session.Contracts.ChatLine(0, Lifestone.Client.Session.Contracts.ChatKind.System, 0, null, 0, "You've killed 10 out of 500 Tusker Guards."), Lifestone.Client.Diagnostics.NullLogSink.Instance);
        var (c, _) = Climb(task, (_, step, x) => Talk(x, step), selected, trophies: [QuestCatalog.Get("tusk-guard")]);

        c.Press();
        c.Run(x => x.FightsOn(Barracks), frames: 4000);

        Assert.True(c.FightsOn(Barracks));
        var fight = c.World.Factory.Made.Last(s => s.Kind == StationKinds.DenFight);
        Assert.Equal(wanted, fight.Arguments.TryGetValue(JourneyStations.WantArgument, out var want) && want == "22425"); // the Guard Tusk 22425, carried by the Tusker Guard 22593: kept aside for Brighteyes
        // M6 audit (the owner's decision of 2026-11-19: every tusk when it is due): the carrier goes with the want, so the tour goes to the five 22593 slots, not the 49 of 1629
        Assert.Equal(wanted ? "22593:22425:1:Tusker Guard Tusk" : null, fight.Arguments.GetValueOrDefault(JourneyStations.CarriersArgument));
        if (wanted)
        {
            Assert.Contains(c.Lines, l => l.StartsWith("ladder: the fight's want: 22425 (", StringComparison.Ordinal) && l.Contains("the due trophy quests of tusker-barracks", StringComparison.Ordinal));
        }
        else
        {
            Assert.Contains(c.Lines, l => l.StartsWith("autopilot quest: key=tusk-guard: skipped: --autopilot-ladder-quests=tusker-guard-kill-task does not name it", StringComparison.Ordinal));
        }

        // the turn-in, by the trophy rule: a Guard Tusk held on the Barracks at level 50 (Lifestone Recall in the book) is a trip of its own from home to Brighteyes, at the next way home
        var input = new TrophyQuestInput(Barracks, [QuestCatalog.Get("tusk-guard")], new QuestTimers("Qwinnie"), DateTimeOffset.UnixEpoch, w => w == 22425 ? 1 : 0, 50, true, GroundCatalog.Get(Barracks).Arrival.Cell, GroundCatalog.All, Lifestone.Client.Session.Travel.TravelRoutes.Default);
        var call = Assert.Single(AutopilotQuestRule.Calls(input));
        Assert.Equal(("tusk-guard", JourneyPlans.FromHome), (call.Quest.Key, call.From));
        Assert.Empty(AutopilotQuestRule.Want(input)); // held: no second one is wanted (the pickup's own 20 h gate)
    }

    [Theory]
    [InlineData(Key, "You've killed 10 out of 500 Tusker Guards.", Barracks, 55)]
    [InlineData("rothe-tumerok-kill-task", "You've killed 3 out of 25 Tumerok Gladiators.", "dryreach-tumerok-siege", 40)]
    public void A_kill_tasks_hunt_is_given_no_target_margin_from_the_rung_whichever_task_it_is(string key, string counter, string ground, int level)
    {
        // Rothe's Gladiators are level 80: the abode rung's margin 35 would skip them below level 45 (FightTargets.Band), and the quest names them
        var task = new LadderKillTask(QuestCatalog.Get(key)) { DailyOn = DailyQuests.Is(key) }; // the option builds a daily as the daily rule's
        task.Read(new Lifestone.Client.Session.Contracts.ChatLine(0, Lifestone.Client.Session.Contracts.ChatKind.System, 0, null, 0, counter), Lifestone.Client.Diagnostics.NullLogSink.Instance);
        var (c, _) = Climb(task, (_, step, x) => Talk(x, step), key, more: o => o with { DailyQuests = DailyQuestMode.On }, level: level); // a daily steers only while daily_quests is on
        JourneyFacts? facts = null;
        c.World.Prime += context => facts = context.Facts;

        c.Press();
        c.Run(x => x.FightsOn(ground), frames: 4000);

        Assert.True(c.FightsOn(ground), string.Join('\n', c.Lines.Where(l => l.StartsWith("ladder:", StringComparison.Ordinal) && !l.Contains("bolt", StringComparison.Ordinal)).Take(30)));
        var fight = c.World.Factory.Made.Last(s => s.Kind == StationKinds.DenFight);
        Assert.True(facts?.HuntPlan?.Invoke(ground).KillTask);
        Assert.False(facts?.HuntPlan?.Invoke(Armory).KillTask);
        Assert.False(fight.Arguments.ContainsKey(JourneyPlans.TargetMarginArgument));
        Assert.Contains(c.Lines, l => l.StartsWith("ladder: targets: the kill task's hunt on " + ground + " is not banded by the rung's target_margin", StringComparison.Ordinal));
    }

    [Fact]
    public void Armed_she_hunts_the_Barracks_until_the_complete_line_turns_it_in_from_there_and_takes_her_rungs_ground_again()
    {
        var task = new LadderKillTask(QuestCatalog.Get(Key));
        task.Read(new Lifestone.Client.Session.Contracts.ChatLine(0, Lifestone.Client.Session.Contracts.ChatKind.System, 0, null, 0, "You've killed 498 out of 500 Tusker Guards."), Lifestone.Client.Diagnostics.NullLogSink.Instance); // an earlier run's talk read it
        // M6 barracks and armory: the way back to her rung's ground is the Armory's, whose approach records its crossing; the scripted climber (52 health, no armour read) fails its approach check, which her live state passes
        // (ArmoryKitTests, level 62): the approach is not this test's question, so its holds are report-only here (the file's gates = ignore: read and logged, never a hold)
        var (c, quests) = Climb(task, (_, step, x) => Talk(x, step, TurnIn, "You've earned 20,000,000 experience."), more: static o => o with { RungHoldsReportOnly = true });

        c.Press();
        c.Run(x => x.FightsOn(Barracks), frames: 4000);
        Assert.True(c.FightsOn(Barracks), "the dial's start builds the first run on the Barracks");
        Assert.Equal([Barracks], c.Grounds);

        Say(c, "You have killed 499 Tusker Guards! You must kill 500 to complete your task.");
        Say(c, "You have killed 500 Tusker Guards! Your task is complete!");
        c.Run(x => x.FightsOn(Armory), frames: 6000);
        c.Print();

        var turnIn = Assert.Single(quests);
        Assert.Equal((Key, JourneyPlans.FromHome, "3-4"), (turnIn.Arguments[JourneyPlans.QuestArgument], turnIn.Arguments[JourneyPlans.FromArgument], turnIn.Arguments[JourneyPlans.StepsArgument]));
        Assert.Equal(KillTaskPhase.TurnedIn, task.Phase);
        Assert.True(c.FightsOn(Armory), "she fights on the Armory after the turn-in");
        Assert.Equal([Barracks, Armory], c.Grounds);
        Assert.Empty(c.Stopped);
        var lines = TaskLines(c);
        Assert.Contains(lines, l => l.Contains("phase=complete counter=500/500 read=kill-line", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("the counter reads complete and the lull came (no hit heard on her): the fight ends; the turn-in follows", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains(": errand: the turn-in (the counter reads complete)", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains(": turned in (the experience the station read: 20000000)", StringComparison.Ordinal));
        Assert.Contains(c.Lines, l => l.StartsWith("ladder: move-on: level 55: the kill task's hunt on tusker-barracks is over: back to her rung's own ground: ", StringComparison.Ordinal));
        Assert.Contains(c.Lines, l => l.StartsWith("autopilot cycle ", StringComparison.Ordinal) && l.Contains(" state=kill-task ", StringComparison.Ordinal)); // the Barracks' cycle closed by the task
    }

    /// <summary>
    /// The turn-in is a departure: it leaves in a lull (docs/autopilot-rules.md, "A lull means no hits"), though a guard still stands near, and waits while its hits go on. Live 2026-12-14 01:45:11 to 01:50:29 UTC: 317 s
    /// for a Tusker Guard 8.7 m away that had not hit her for 10 s.
    /// </summary>
    [Fact]
    public void A_complete_kill_task_leaves_in_the_lull_with_a_guard_still_near_and_waits_while_it_hits()
    {
        var task = new LadderKillTask(QuestCatalog.Get(Key));
        task.Read(new Lifestone.Client.Session.Contracts.ChatLine(0, Lifestone.Client.Session.Contracts.ChatKind.System, 0, null, 0, "You've killed 498 out of 500 Tusker Guards."), Lifestone.Client.Diagnostics.NullLogSink.Instance);
        var (c, quests) = Climb(task, (_, step, x) => Talk(x, step, TurnIn, "You've earned 20,000,000 experience."), more: static o => o with { RungHoldsReportOnly = true });

        c.Press();
        c.Run(x => x.FightsOn(Barracks), frames: 4000);
        Assert.True(c.FightsOn(Barracks), "the dial's start builds the first run on the Barracks");
        CreatureStands(c.World, c.Ground);
        CreatureHits(c.World);
        Say(c, "You have killed 500 Tusker Guards! Your task is complete!");
        var (lastHit, until) = (c.World.Now, c.World.Now + 60);
        c.Run(x => x.World.Now >= until, frames: 1000, each: x =>
        {
            if (x.World.Now >= lastHit + 3)
            {
                lastHit = x.World.Now;
                CreatureHits(x.World);
            }
        });

        Assert.True(c.FightsOn(Barracks), "its hits hold the fight");
        Assert.Contains(TaskLines(c), l => l.Contains(": the counter reads complete: the fight ends in the next lull (Tusker Guard hit her ", StringComparison.Ordinal));
        Assert.DoesNotContain(c.Lines, l => l.StartsWith("autopilot fight: stop asked (kill-task-done)", StringComparison.Ordinal));

        c.Run(x => x.Lines.Any(l => l.StartsWith("autopilot fight: stop asked (kill-task-done)", StringComparison.Ordinal)), frames: 1000);

        Assert.InRange(c.World.Now - lastHit, HostileWatch.AttackQuietSeconds, HostileWatch.AttackQuietSeconds + 2); // the lull, not the guard's leaving
        Assert.True(c.World.Trip.View.State.Objects.TryGet(StandingCreature, out _));
        Assert.Contains(TaskLines(c), l => l.Contains("the counter reads complete and the lull came (Tusker Guard hit her 10", StringComparison.Ordinal));
        c.Run(_ => quests.Count > 0, frames: 4000);
        Assert.Equal(task.TurnInSteps, Assert.Single(quests).Arguments[JourneyPlans.StepsArgument]);
    }

    /// <summary>A turn-in that keeps failing leaves the count complete, and the task is set aside after its tries. On a ground that is her rung's own she fights on: the fight does not end for a talk that cannot start.</summary>
    [Fact]
    public void A_failed_turn_in_does_not_end_her_fight_again()
    {
        var task = new LadderKillTask(QuestCatalog.Get(Key));
        task.Read(new Lifestone.Client.Session.Contracts.ChatLine(0, Lifestone.Client.Session.Contracts.ChatKind.System, 0, null, 0, "You've killed 498 out of 500 Tusker Guards."), Lifestone.Client.Diagnostics.NullLogSink.Instance);
        var (c, quests) = Climb(task, (_, step, x) => Talk(x, step) is null ? null : ScenarioStatus.Failed, level: 45, more: static o => o with { RungHoldsReportOnly = true }); // the Barracks' own band

        c.Press();
        c.Run(x => x.FightsOn(Barracks), frames: 4000);
        Say(c, "You have killed 500 Tusker Guards! Your task is complete!");
        c.Run(x => quests.Count > 0, frames: 4000);
        c.Run(x => x.FightsOn(Barracks), frames: 6000);
        var until = c.World.Now + 120;
        c.Run(x => x.World.Now >= until, frames: 1000);
        c.Print();

        Assert.True(c.FightsOn(Barracks), "she fights on the Barracks, her rung's own ground at 45");
        Assert.Equal(KillTaskPhase.Complete, task.Phase);
        Assert.Contains(TaskLines(c), l => l.Contains("its errand failed (failed:quest:tusker-guard-kill-task:kill-task-tries", StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l.StartsWith("autopilot fight: stop asked (kill-task-done)", StringComparison.Ordinal));
    }

    [Fact]
    public void M6_14_gate_lapse_on_the_Barracks_a_bane_that_lapsed_before_a_trip_moves_no_rung_at_the_cycles_check_after_it()
    {
        // the live shape of 2026-11-13 23:39:35 to 23:49:28 UTC: armed, she hunts the Barracks; Bludgeon Bane runs out on her armour; a logistics trip; the cycle's check after it
        var task = new LadderKillTask(QuestCatalog.Get(Key));
        task.Read(new Lifestone.Client.Session.Contracts.ChatLine(0, Lifestone.Client.Session.Contracts.ChatKind.System, 0, null, 0, "You've killed 391 out of 500 Tusker Guards."), Lifestone.Client.Diagnostics.NullLogSink.Instance);
        var bane = 8;
        var (c, _) = Climb(task, (_, step, x) => Talk(x, step), active: name => name == "Bludgeon Bane" ? bane : 8, more: o => o with { TripAfterKills = 2 });

        c.Press();
        c.Run(x => x.FightsOn(Barracks), frames: 4000);
        Assert.True(c.FightsOn(Barracks), "the dial's start builds the first run on the Barracks");
        bane = 0; // it ran out in the fight
        c.Run(x => x.Lines.Any(l => l.StartsWith("ladder: check after (cycle 2)", StringComparison.Ordinal)), frames: 4000);
        c.Run(x => x.FightsOn(Barracks), frames: 2000);
        c.Print();

        var after = Assert.Single(c.Lines, l => l.StartsWith("ladder: check after (cycle 2)", StringComparison.Ordinal));
        Assert.Contains("level=55 rung=barracks ", after, StringComparison.Ordinal); // M6 barracks and armory: the Armory's gate (her band's, above the run's guard) shut by the bane holds her on the Barracks, the ground she runs on, not the outskirts' six rungs down
        Assert.Contains(" ground=tusker-barracks ", after, StringComparison.Ordinal);
        Assert.Contains(c.Lines, l => l.StartsWith("ladder: gate armory: level 55: ", StringComparison.Ordinal) && l.Contains("Bludgeon Bane up: NOT MET (level 0 of 3)", StringComparison.Ordinal)); // the Barracks' own gate guards the run's ground and is not read
        Assert.DoesNotContain(c.Lines, l => l.Contains("rung=outskirts", StringComparison.Ordinal) || l.Contains("stop asked (move-on-reached)", StringComparison.Ordinal));
        Assert.True(c.FightsOn(Barracks), "she fights on the Barracks again after the trip");
        Assert.Equal([Barracks], c.Grounds); // no restart
        Assert.Empty(c.Stopped);
    }

    /// <summary>
    /// The level stop's hold for the turn-ins (<c>--autopilot-finish=turn-ins</c>, docs/session.md section 213): she reaches her stop level on the Barracks. With the kills complete the talk is owed, so the stop waits
    /// for the turn-in and goes after it; with the task only armed nothing is owed, and the level stops the run at once.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void At_her_stop_level_a_complete_kill_task_holds_the_stop_until_its_talk_and_an_armed_one_holds_nothing(bool complete)
    {
        var task = new LadderKillTask(QuestCatalog.Get(Key));
        task.Read(new Lifestone.Client.Session.Contracts.ChatLine(0, Lifestone.Client.Session.Contracts.ChatKind.System, 0, null, 0, "You've killed 498 out of 500 Tusker Guards."), Lifestone.Client.Diagnostics.NullLogSink.Instance);
        var (c, quests) = Climb(task, (_, step, x) => Talk(x, step, TurnIn, "You've earned 20,000,000 experience."), more: static o => o with { RungHoldsReportOnly = true, Level = 56, Finish = FinishGoals.TurnIns });

        c.Press();
        c.Run(x => x.FightsOn(Barracks), frames: 4000);
        Assert.True(c.FightsOn(Barracks), "the dial's start builds the first run on the Barracks");
        if (complete)
        {
            Say(c, "You have killed 500 Tusker Guards! Your task is complete!");
        }

        c.World.Level(56);
        c.Run(x => x.Stopped.Count > 0, frames: 8000);
        c.Print();

        Assert.Equal(["level"], c.Stopped);
        if (!complete)
        {
            Assert.Empty(quests);
            Assert.Equal(KillTaskPhase.Armed, task.Phase);
            Assert.DoesNotContain(c.Lines, l => l.StartsWith("autopilot finish: the level stop is held", StringComparison.Ordinal));
            Assert.Contains(c.Lines, l => l.StartsWith("autopilot finish: the level stop is not held: level 56 ", StringComparison.Ordinal) && l.Contains("turn-ins=done: turn-ins: done (none-owed): no kill task's kills are complete with its talk owed", StringComparison.Ordinal));
            return;
        }

        var turnIn = Assert.Single(quests);
        Assert.Equal(task.TurnInSteps, turnIn.Arguments[JourneyPlans.StepsArgument]);
        Assert.Equal(KillTaskPhase.TurnedIn, task.Phase);
        var lines = c.Lines.ToList();
        var held = lines.FindIndex(l => l.StartsWith("autopilot finish: the level stop is held: level 56 has reached --autopilot-level=56, and --autopilot-finish=turn-ins names goals still open: wand=not-asked villa=not-asked turn-ins=open: turn-ins: open (owed): kill tasks complete, their talk owed: " + Key, StringComparison.Ordinal));
        var talk = lines.FindIndex(l => l.StartsWith(LadderKillTask.LinePrefix, StringComparison.Ordinal) && l.Contains(": errand: the turn-in (the counter reads complete)", StringComparison.Ordinal));
        var released = lines.FindIndex(l => l.StartsWith("autopilot finish: the hold is released at level 56 after ", StringComparison.Ordinal) && l.Contains("turn-ins=done: turn-ins: done (none-owed): ", StringComparison.Ordinal));
        var stopped = lines.FindIndex(l => l.StartsWith("autopilot stop=level", StringComparison.Ordinal));
        Assert.True(held >= 0 && talk > held && released > talk && stopped > released, $"held={held} talk={talk} released={released} stopped={stopped}");
    }

    /// <summary>
    /// A talk that reads nothing of the counter is a failed errand: the task is set aside for one buff cycle, not for the run. The giver is not asked inside the cycle, and is asked again once it has passed.
    /// </summary>
    [Fact]
    public void A_talk_that_read_nothing_sets_the_task_aside_for_one_buff_cycle_and_is_made_again_after_it()
    {
        var task = new LadderKillTask(QuestCatalog.Get(Key));
        var at = new List<double>();
        var (c, quests) = Climb(task, (_, step, x) =>
        {
            if (step == 0)
            {
                at.Add(x.World.Now);
            }

            return at.Count == 1 ? Talk(x, step) : Talk(x, step, Start); // the first talk hears nothing; the next hears his start
        });

        c.Press();
        c.Run(x => at.Count >= 2 || x.Stopped.Count > 0, frames: 80000);
        c.Print();

        Assert.Empty(c.Stopped);
        Assert.Equal(2, at.Count);
        Assert.True(at[1] - at[0] >= SetAsides.CycleSeconds, $"asked again {at[1] - at[0]:0.0} s after the failure, inside the buff cycle of {SetAsides.CycleSeconds:0} s");
        var lines = c.Lines.ToList();
        var stop = $"failed:quest:{Key}:kill-task-unread";
        var failed = lines.FindIndex(l => l.StartsWith(LadderKillTask.LinePrefix, StringComparison.Ordinal) && l.Contains($"a failed errand by name ({stop}, failure 1 of this run; set aside for one buff cycle and weighed again in 45 min)", StringComparison.Ordinal));
        var refused = lines.FindIndex(l => l.StartsWith(LadderKillTask.LinePrefix, StringComparison.Ordinal) && l.Contains($": its errand failed ({stop}, failure 1 of this run; set aside for one buff cycle and weighed again in ", StringComparison.Ordinal));
        var back = lines.FindIndex(l => l == $"autopilot set-aside: key={Key}: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since {stop} (failure 1 of this run): it is weighed again by its own rules");
        Assert.True(failed >= 0 && refused > failed && back > refused, $"failed={failed} refused={refused} back={back}");
    }
}

using Lifestone.Client.RetailUi.LifestonePanels;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Session;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The level stop's hold for the villa over the scripted ACE (<c>--autopilot-finish=villa</c>, docs/session.md section 213): a climber at her stop level with no house. The villa stays open until the house is hers: a
/// failed step is set aside for one buff cycle and called again, an unanswered house status is asked again, a step that can start ends the hunt at the next lull, and only a stop request or the minutes rule stops the run.
/// </summary>
public sealed partial class VillaClimbTests
{
    [Theory]
    [InlineData("request")]
    [InlineData("minutes")]
    public void With_the_villa_named_the_town_trips_villa_step_runs_at_the_stop_level_and_a_request_or_the_minutes_still_stop_the_run(string rule)
    {
        // The rig's climber is level 17, so the level rule is due from the run's first read. Minutes: a tenth of a minute of the session's clock, under the first fight's length.
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = FinishGoals.Villa, Minutes = rule == "minutes" ? 0.1 : 0 };
        var (w, autopilot, steps) = Climber(houseKnown: true, options);
        if (rule == "request")
        {
            w.Run(autopilot, a => a.VillaSteps >= 1 && a.State == AutopilotState.Fight, 40000);
            Assert.Null(autopilot.StopName);
            Assert.True(autopilot.FinishHolds);
            Assert.Contains(LockpickBuyStation.StationName, steps); // without the hold the level stop refuses this step (VillaErrand: "a stop rule is due, so no villa step starts")
            Assert.Contains(w.Factory.Made, s => s.Kind == StationKinds.Villa);
            Assert.Equal($"Reached level 17. Staying out to finish: the villa (0 of {VillaFacts.PriceWrits} writs).", autopilot.FinishHoldPlain);
            Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: cycle n=", StringComparison.Ordinal) && l.Contains(" hold=yes level=17/17 wand=not-asked villa=open turn-ins=not-asked: villa: open (writs-short): ", StringComparison.Ordinal));
            autopilot.RequestStop("test");
        }

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 40000));

        var stop = rule == "request" ? "request:test" : "minutes";
        Assert.Equal(stop, autopilot.StopName);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: the level stop is held: level 17 has reached --autopilot-level=17, and --autopilot-finish=villa names goals still open: wand=not-asked villa=open turn-ins=not-asked: villa: open (", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot finish: the hold is released", StringComparison.Ordinal));
        Assert.Contains(autopilot.Lines, l => l.StartsWith($"autopilot finish: stop={stop} asked=villa held=yes wand=not-asked villa=undone turn-ins=not-asked: villa: undone: the run was stopped ({stop}) with it at (", StringComparison.Ordinal));
    }

    [Fact]
    public void A_villa_step_that_fails_under_the_hold_keeps_the_stop_held_is_not_called_within_one_buff_cycle_and_is_called_again_after_it()
    {
        var (w, autopilot, steps) = Climber(houseKnown: true, new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = FinishGoals.Villa });
        StonesHeld(w);
        var at = new List<double>();
        HandInFails(w, steps, at);

        w.Run(autopilot, a => at.Count >= 2 || a.StopName is not null, 80000);

        Assert.Null(autopilot.StopName); // the failure did not release the level stop, and neither did the wait
        Assert.True(autopilot.FinishHolds);
        Assert.Equal(2, at.Count);
        Assert.True(at[1] - at[0] >= SetAsides.CycleSeconds, $"called again {at[1] - at[0]:0.0} s after the failure, inside the buff cycle of {SetAsides.CycleSeconds:0} s");
        var lines = w.Lines.ToList();
        var failed = lines.FindIndex(l => l.StartsWith($"villa: step failed: {HandInStop}, failure 1 of this run; set aside for one buff cycle and weighed again in 45 min; the climb goes on", StringComparison.Ordinal));
        var waits = lines.FindIndex(l => l.StartsWith("autopilot finish: ", StringComparison.Ordinal) && l.Contains($"villa: open (writs-wait): ", StringComparison.Ordinal) && l.Contains($"the villa step writ-hand-in is set aside ({HandInStop}, failure 1 of this run; set aside for one buff cycle and weighed again in ", StringComparison.Ordinal));
        var weighed = lines.FindIndex(l => l.StartsWith("villa: weigh writ-hand-in: set-aside: it failed (" + HandInStop, StringComparison.Ordinal));
        var back = lines.FindIndex(l => l == $"autopilot set-aside: key=villa:writ-hand-in: one buff cycle ({SetAsides.CycleSeconds:0} s, BuffOptions.OneBuffCycleSeconds) has passed since {HandInStop} (failure 1 of this run): it is weighed again by its own rules");
        Assert.True(failed >= 0 && waits > failed && weighed > failed && back > weighed, $"failed={failed} waits={waits} weighed={weighed} back={back}");
        Assert.DoesNotContain(lines, l => l.StartsWith("autopilot finish: the hold is released", StringComparison.Ordinal));
        var story = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        Assert.Contains("Trying the hand-in for the villa's writs again.", story);
        foreach (var text in story)
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }

        autopilot.RequestStop("test");
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 20000));
        Assert.Equal("request:test", autopilot.StopName);
        Assert.Contains(autopilot.Lines, l => l.StartsWith("autopilot finish: stop=request:test asked=villa held=yes wand=not-asked villa=undone turn-ins=not-asked: villa: undone: the run was stopped (request:test) with it at (", StringComparison.Ordinal));
    }

    /// <summary>
    /// The house status falls back to unread under a standing hold, as leaving the world drops it (<c>GameStateReducer.DropHouseForLeave</c>). The villa stays open however long no answer comes, and the HouseQuery is sent
    /// again once the wait has run.
    /// </summary>
    [Fact]
    public void A_house_status_that_falls_unread_under_the_hold_never_closes_the_goal_and_is_asked_again()
    {
        const double Wait = AutopilotScenario.FinishReadWaitSeconds;
        const string Query = "villa: check before: the house status is unread: one HouseQuery";
        var (w, autopilot, _) = Climber(houseKnown: true, new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = FinishGoals.Villa });
        w.Run(autopilot, a => a.FinishHolds && a.State == AutopilotState.Fight, 40000);
        Assert.True(autopilot.FinishHolds);
        var asked = w.Lines.Count(l => l.StartsWith(Query, StringComparison.Ordinal));

        w.Trip.Vendor.State.HouseStatus = HouseOwnership.Unknown; // and never answered
        var dropped = w.Now;
        w.Run(autopilot, a => a.StopName is not null || w.Now - dropped > 3 * Wait, 40000);

        Assert.Null(autopilot.StopName);
        Assert.True(autopilot.FinishHolds);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot finish: the hold is released", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: ", StringComparison.Ordinal) && l.Contains("villa: open (status-unread): ", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot finish: the house status is unanswered after {Wait:0} s under the hold: the HouseQuery is sent again", StringComparison.Ordinal));
        Assert.True(w.Lines.Count(l => l.StartsWith(Query, StringComparison.Ordinal)) > asked, "the query was not sent again");

        NoHouse(w); // the answer
        w.Run(autopilot, a => a.StopName is not null || a.FinishHoldPlain?.Contains("writs", StringComparison.Ordinal) == true, 4000);
        Assert.Equal($"Reached level 17. Staying out to finish: the villa (0 of {VillaFacts.PriceWrits} writs).", autopilot.FinishHoldPlain);
    }

    /// <summary>
    /// No town trip is forced here. The house status is unread while she hunts, so no villa step weighs; once it is answered the lockpick's buy can start, and under the hold the fight ends at its next lull for it:
    /// the villa station is made with no logistics trip before it.
    /// </summary>
    [Fact]
    public void Under_the_hold_a_villa_step_that_can_start_ends_the_hunt_at_the_next_lull_without_waiting_for_a_town_trip()
    {
        var (w, autopilot, steps) = Climber(houseKnown: false, new AutopilotOptions { Job = AutopilotJob.LevelUp, Level = 17, Finish = FinishGoals.Villa });
        w.Run(autopilot, a => a.FinishHolds && a.State == AutopilotState.Fight, 40000);
        Assert.True(autopilot.FinishHolds && autopilot.State == AutopilotState.Fight);
        Assert.Empty(steps);
        var before = w.Factory.Made.Count;

        NoHouse(w);
        w.Run(autopilot, a => steps.Count >= 1 || a.StopName is not null, 40000);

        Assert.Null(autopilot.StopName);
        Assert.Equal(LockpickBuyStation.StationName, steps[0]);
        var made = w.Factory.Made.Skip(before).Select(m => m.Kind).ToList();
        Assert.DoesNotContain(StationKinds.Logistics, made.Take(made.IndexOf(StationKinds.Villa)));
        var lines = w.Lines.ToList();
        var act = lines.FindIndex(l => l.StartsWith("autopilot finish: work: act: the villa step lockpick-buy (", StringComparison.Ordinal) && l.EndsWith("and the lull came (no hit heard on her): the fight ends and the cycle's check starts it", StringComparison.Ordinal));
        var starts = lines.FindIndex(l => l.StartsWith("autopilot finish: work: the level stop's hold at level 17: the villa step lockpick-buy (", StringComparison.Ordinal) && l.EndsWith(": it starts at this check, not at the next town trip", StringComparison.Ordinal));
        Assert.True(act >= 0 && starts > act, $"act={act} starts={starts}");
        var story = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        Assert.Contains("Heading home to work on the villa: it can go on now.", story);
    }

    [Fact]
    public void A_stop_level_under_the_purchases_level_is_named_out_of_reach_at_the_runs_start_and_holds_nothing()
    {
        Assert.True(ClimberLevel < VillaFacts.Block1401.MinLevel); // the rig's climber, under the villa's own level
        var (w, autopilot, steps) = Climber(houseKnown: true, new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = ClimberLevel, Finish = FinishGoals.Villa });
        autopilot.VillaMinLevelForTest = null; // the villa's own level

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 20000));

        Assert.Equal("level", autopilot.StopName);
        Assert.False(autopilot.FinishHolds);
        Assert.Empty(steps);
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot finish: start: level 17, --autopilot-level=17, --autopilot-finish=villa: this run cannot finish villa as it was launched, and its level stop will not wait for them: villa: out-of-reach (below-purchase-level): out of reach at this level: the run stops at level 17, under the purchase's level {VillaFacts.Block1401.MinLevel}", StringComparison.Ordinal));
        Assert.Contains(autopilot.Lines, l => l.StartsWith("autopilot finish: stop=level asked=villa held=no wand=not-asked villa=out-of-reach ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The hold stands for the wand alone, which waits for its roll: the villa is asked too, and its purchase is out of reach at the stop level, as the start's WARN says. The lockpick's buy would run at a new
    /// boundary, and the hold ends no fight for it: a step of a goal that is not open waits for a town trip's own call, which runs it.
    /// </summary>
    [Fact]
    public void Under_a_hold_for_the_wand_a_step_of_a_villa_that_is_not_open_ends_no_fight()
    {
        var (w, autopilot, steps) = Climber(houseKnown: true, new AutopilotOptions { Job = AutopilotJob.LevelUp, Level = ClimberLevel, Finish = FinishGoals.Wand | FinishGoals.Villa });
        autopilot.VillaMinLevelForTest = null; // the villa's own level, over the stop level
        autopilot.VillaFromLevelForTest = 0; // the rig's level is under the villa's start
        autopilot.TrophyQuests = [LadderErrandTests.WithRoll(LadderErrandTests.Errand(from: 10, before: 30, key: FinishRule.WandKey))];
        w.Run(autopilot, a => a.FinishHolds && a.State == AutopilotState.Fight, 40000);
        Assert.True(autopilot.FinishHolds && autopilot.State == AutopilotState.Fight);

        var from = w.Now;
        w.Run(autopilot, a => a.StopName is not null || w.Now - from > 900, 40000);

        Assert.Null(autopilot.StopName);
        Assert.True(autopilot.FinishHolds);
        var made = w.Factory.Made.Select(m => m.Kind).ToList();
        for (var i = 0; i < made.Count; i++)
        {
            Assert.True(made[i] != StationKinds.Villa || made[i - 1] is StationKinds.Logistics or StationKinds.Villa, $"the villa step at {i} did not follow a town trip: {string.Join(",", made)}"); // a town trip's boundary called each villa step, never the hold
        }

        Assert.Contains(LockpickBuyStation.StationName, steps); // the step that could start all along: the town trip's own call ran it
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: start: ", StringComparison.Ordinal) && l.Contains("this run cannot finish villa as it was launched", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: the level stop is held: ", StringComparison.Ordinal) && l.Contains("wand=open villa=out-of-reach turn-ins=not-asked", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot finish: work: ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The hold stands for the villa alone: the wand is asked too, its band starts over the stop level, and its file has a roll her Alchemy does not meet. No spend is owed for that roll, and the Mastery's TODO
    /// is not said: only an open wand that waits for its roll owes one.
    /// </summary>
    [Fact]
    public void Under_a_hold_for_the_villa_a_wand_out_of_reach_owes_no_spend_for_its_roll()
    {
        var (w, autopilot, steps) = Climber(houseKnown: true, new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = ClimberLevel, Finish = FinishGoals.Wand | FinishGoals.Villa });
        autopilot.TrophyQuests = [LadderErrandTests.WithRoll(LadderErrandTests.Errand(from: 30, before: 60, key: FinishRule.WandKey))];
        const string Cycle = "autopilot finish: cycle n=";
        w.Run(autopilot, a => a.StopName is not null || (steps.Count >= 1 && w.Lines.Count(l => l.StartsWith(Cycle, StringComparison.Ordinal)) >= 3), 40000);

        Assert.Null(autopilot.StopName);
        Assert.True(autopilot.FinishHolds);
        Assert.Contains(w.Lines, l => l.StartsWith(Cycle, StringComparison.Ordinal) && l.Contains(" hold=yes level=17/17 wand=out-of-reach villa=open turn-ins=not-asked: ", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot finish: the wand's start waits for its roll", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("owed by the level stop's hold", StringComparison.Ordinal));
    }

    /// <summary>
    /// Loot is off and the money is short, so no sale can raise it. The pack and the house status are unread at the run's first read, so the start's line cannot say it; the WARN comes as soon as the villa is
    /// read, long before the level stop, and the stop is not held for it.
    /// </summary>
    [Fact]
    public void With_loot_off_and_the_money_short_the_villa_is_warned_as_soon_as_it_is_read_not_first_at_the_stop()
    {
        var (w, autopilot, steps) = Climber(houseKnown: false, new AutopilotOptions { Job = AutopilotJob.LevelUp, Level = ClimberLevel + 1, Finish = FinishGoals.Villa, LootOn = false });
        w.Run(autopilot, a => a.State == AutopilotState.Fight, 20000);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: start: level 17, --autopilot-level=18, --autopilot-finish=villa: no asked goal reads out of reach yet, and the villa is not read yet", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("this run cannot finish villa", StringComparison.Ordinal));

        NoHouse(w); // the status is answered: the villa is read
        w.Run(autopilot, a => a.StopName is not null || w.Lines.Any(l => l.Contains("this run cannot finish villa", StringComparison.Ordinal)), 4000);

        Assert.Null(autopilot.StopName); // under her stop level still
        var warned = Assert.Single(w.Lines, l => l.Contains("this run cannot finish villa", StringComparison.Ordinal));
        Assert.StartsWith("autopilot finish: level 17, --autopilot-level=18, --autopilot-finish=villa: this run cannot finish villa, read after its start, and its level stop will not wait for them: villa: off (loot-off): ", warned, StringComparison.Ordinal);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot finish: start: the villa is read now at level 17: wand=not-asked villa=off turn-ins=not-asked", StringComparison.Ordinal));
        var story = Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text).ToList();
        Assert.Contains("This run cannot finish everything it was asked to: the villa is switched off for this run.", story);

        w.Level(ClimberLevel + 1);
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(autopilot, null, 40000));
        Assert.Equal("level", autopilot.StopName);
        Assert.False(autopilot.FinishHolds);
        Assert.Single(w.Lines, l => l.Contains("this run cannot finish villa", StringComparison.Ordinal)); // once a run
        Assert.DoesNotContain(VillaPurchaseStation.StationName, steps);
    }

    /// <summary>The session's double for one re-login: the try leaves the world, and its fourth step is back in it with what a login delivers.</summary>
    internal sealed class Relogin(ApWorld w) : IAutopilotSession
    {
        private int _steps;

        public string? LoginFailure => null;

        public void Reconnect()
        {
            _steps = 0;
            w.LeaveWorld();
        }

        public ScenarioStatus StepLogin(double now)
        {
            if (++_steps < 4)
            {
                return ScenarioStatus.Running;
            }

            w.Trip.Vendor.H.Phase(SessionPhase.Idle, SessionPhase.InWorld);
            w.Relogin();
            return ScenarioStatus.Succeeded;
        }
    }

    [Fact]
    public void After_a_re_login_the_house_status_is_asked_again()
    {
        const string Query = "villa: check before: the house status is unread: one HouseQuery";
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1 };
        var (w, first, _) = Climber(houseKnown: false, options);
        var autopilot = w.Autopilot(options, host: new Relogin(w));
        autopilot.BuffsForTest = first.BuffsForTest;
        autopilot.TrophyQuests = [];
        autopilot.VillaNowForTest = Monday;
        w.Run(autopilot, a => a.State == AutopilotState.Fight, 20000);
        Assert.Single(w.Lines, l => l.StartsWith(Query, StringComparison.Ordinal));

        w.Drop();
        w.Run(autopilot, a => a.CycleTally.Reconnects >= 1 && w.Lines.Count(l => l.StartsWith(Query, StringComparison.Ordinal)) >= 2, 20000);

        Assert.Equal(2, w.Lines.Count(l => l.StartsWith(Query, StringComparison.Ordinal))); // the status the leave dropped is asked for again, once
    }

    /// <summary>docs/session.md section 212: the hold's sentence stands in "Up next" in place of the level's line while the hold stands, and goes when a stop is asked.</summary>
    [Fact]
    public void The_hud_shows_the_hold_in_place_of_the_levels_line_and_drops_it_once_a_stop_is_asked()
    {
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Level = 17, Finish = FinishGoals.Villa };
        var (w, first, _) = Climber(houseKnown: true, options);
        var host = new AutopilotHostLogic(
            carry =>
            {
                var scenario = new AutopilotScenario(carry.Remaining(options), w.Factory, w.Trip.Context(), null, null, carry.Seed) { BuffsForTest = first.BuffsForTest, TrophyQuests = [], VillaNowForTest = Monday, VillaMinLevelForTest = ClimberLevel };
                carry.Apply(scenario);
                return scenario;
            },
            w.Trip.Context().Log,
            options,
            w.Ground);
        host.Toggle(w.Trip.View);
        bool RunUntil(Func<bool> reached)
        {
            for (var i = 0; i < 40000 && !reached(); i++)
            {
                w.Trip.Vendor.R.Tick(0.25);
                w.Trip.Shops.Pump();
                w.Trip.Xp.Pump();
                w.Trip.Vendor.R.Tick();
                host.Tick(w.Trip.View, w.Now);
            }

            return reached();
        }

        Assert.True(RunUntil(() => host.Scenario is { FinishHolds: true, State: AutopilotState.Fight }));
        var held = AutopilotHudModel.Format(AutopilotHudFeed.Gather(host, w.Trip.View));
        Assert.Contains($"Reached level 17. Staying out to finish: the villa (0 of {VillaFacts.PriceWrits} writs).", held.Next, StringComparison.Ordinal);
        Assert.DoesNotContain("Stops at level", held.Next, StringComparison.Ordinal);
        Assert.Contains("Reached her goal: level 17.", held.Progress, StringComparison.Ordinal);
        foreach (var text in new[] { held.Next, held.Progress })
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }

        host.Stop("test");
        Assert.True(RunUntil(() => host.Scenario?.FinishHoldPlain is null));
        var asked = AutopilotHudModel.Format(AutopilotHudFeed.Gather(host, w.Trip.View));
        Assert.DoesNotContain("Staying out", asked.Next, StringComparison.Ordinal);
    }
}

using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S3, the scenario's order side (docs/instructions.md sections 3 and 8). Proved over the scripted ACE, the quest station scripted: an order of a kind no arm takes ends <c>failed:no-arm</c> at the safe point that meets
/// it (the known state's, or the lull's, where the fight is not asked to stop) and the next order is asked; a failed quest order with no ladder band takes the ladder errand's road (<c>LadderErrandFailed</c>, the way home), never
/// the station failure's, so the run goes on with no watchdog recovery spent, the order ends by name and the key is refused <c>set-aside</c>; a band quest's order fails by the ladder errand's road as before; a survival
/// leave and a death in the middle of an order's errand end the order by name, so no later order is refused <c>busy</c>. The review's scenario#1: an order's errand that fails before its station's end (its peace not shown) or
/// whose station stalls past the Trip state's watchdog takes the same road, by the stop's own name. The review's scenario#5: an order taken at a lull whose fight then fails or ends in a death ends
/// <c>failed:&lt;kind&gt;:fight-ended</c>, not left taken.
/// </summary>
public sealed class OrderArmTests(ITestOutputHelper output)
{
    private const string TuskKey = "tusk-female";
    private const string LeaveKey = "order-leave-test";
    private const uint HealthCurrent = 2;
    private const uint ManaCurrent = 6;
    private const string Attacker = "Tusker Guard";
    private const ScenarioOrderKind NoArm = (ScenarioOrderKind)99;

    /// <summary>
    /// The den world at home, the quest station scripted by <paramref name="quest"/> and the trophy the test's own copy of the tusk file (no ladder band unless <paramref name="band"/>). With <paramref name="questNeeds"/> the quest
    /// station needs those before its first step (the factory wrapped, <see cref="NeedsFactory"/>).
    /// </summary>
    private (ApWorld World, AutopilotScenario Autopilot) DenWorld(Func<StationSpec, ApWorld, IStationRun?>? quest = null, QuestLadder? band = null, AutopilotOptions? options = null, StationNeeds? questNeeds = null)
    {
        var w = new ApWorld(Den, output);
        w.Factory.Script = spec => spec.Kind == StationKinds.Quest ? quest?.Invoke(spec, w) : null;
        if (band is not null)
        {
            w.Level(15); // inside the band the test gives (10 to before 30)
        }

        var opts = options ?? new AutopilotOptions();
        var autopilot = questNeeds is null
            ? w.Autopilot(opts)
            : new AutopilotScenario(opts, new NeedsFactory(w.Factory, questNeeds), w.Context()) { MinStintSeconds = w.MinStintSeconds, MinSaleSeconds = w.MinSaleSeconds };
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale() with { Ladder = band }];
        return (w, autopilot);
    }

    /// <summary>The rig's factory, the quest station given needs of its own (the scripted station has none).</summary>
    private sealed class NeedsFactory(IStationFactory inner, StationNeeds questNeeds) : IStationFactory
    {
        public IStation Create(StationSpec spec)
        {
            var made = inner.Create(spec);
            return spec.Kind == StationKinds.Quest ? new Station(made.Name, questNeeds, made.Start) : made;
        }

        public double StationLimitSeconds(StationSpec spec) => inner.StationLimitSeconds(spec);
    }

    /// <summary>A quest station that fails at its first step with a give step's failure (a failure the ladder errand's road never keeps callable: no lost roll, no hunt that gained, no walk).</summary>
    private static ScriptedRun Fails(StationSpec spec) => new(spec.Name, _ => ScenarioStatus.Failed, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from={spec.Arguments[JourneyPlans.FromArgument]} steps=2/3 done=no xp=+0 reward_line=0 timer=none ok=no fail=give:no-answer") { Failure = "give:no-answer" };

    private static int Made(ApWorld w, string kind) => w.Factory.Made.Count(s => s.Kind == kind);

    // ------------------------------------------------------------------------------------------------ the loud default arm

    [Fact]
    public void An_order_of_a_kind_no_arm_takes_ends_failed_no_arm_at_the_known_state_and_the_next_order_is_asked()
    {
        var (w, autopilot) = DenWorld();
        var order = new ScenarioOrder("x", NoArm);
        Assert.Null(autopilot.AskOrder(order)); // asked before the run's first step: the known state at home is its first safe point
        Assert.Equal("busy", autopilot.AskOrder(new ScenarioOrder("y", ScenarioOrderKind.Rebuff))); // one at a time while it waits

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:no-arm", "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.Contains("kind 99", order.Detail, StringComparison.Ordinal);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot order: x kind 99: no-arm: no arm at the known-state takes the order kind 99", StringComparison.Ordinal));
        Assert.Null(autopilot.StopName);

        var next = new ScenarioOrder("z", ScenarioOrderKind.Rebuff);
        Assert.Null(autopilot.AskOrder(next)); // no longer busy: the failed order is ended
        w.Run(autopilot, a => next.Ended || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Done, "rebuff-done"), (next.State, next.Outcome));
    }

    [Fact]
    public void An_order_of_a_kind_no_arm_takes_ends_failed_no_arm_in_the_lull_and_the_fight_is_not_asked_to_stop()
    {
        var (w, autopilot) = DenWorld();
        w.Run(autopilot, a => a.State == AutopilotState.Fight && w.Factory.Fights.Count > 0, 20000);
        var fight = w.Factory.Fights[^1];
        var order = new ScenarioOrder("x", NoArm);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:no-arm", "lull", AutopilotState.Fight), (order.State, order.Outcome, order.TakenAt, order.TakenInState));
        Assert.Null(fight.StopReason); // nothing acts on it, so the fight goes on
        Assert.Same(fight, w.Factory.Fights[^1]);
        Assert.Equal(AutopilotState.Fight, autopilot.State);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot order: x kind 99: no-arm: no arm at the lull takes the order kind 99", StringComparison.Ordinal));
        Assert.Null(autopilot.AskOrder(new ScenarioOrder("z", ScenarioOrderKind.Trip)));
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 4000);
    }

    /// <summary>
    /// A creature stands near her. An order that takes her off the ground leaves in a lull, as her own departures do (docs/autopilot-rules.md, "A lull means no hits"), and waits while it hits; one that acts where she stands
    /// also waits for nothing in reach.
    /// </summary>
    [Theory]
    [InlineData(ScenarioOrderKind.Trip, true)]
    [InlineData(ScenarioOrderKind.Rebuff, false)]
    public void With_a_creature_near_an_order_that_leaves_is_taken_in_the_lull_and_one_that_stays_waits_for_it_to_go(ScenarioOrderKind kind, bool leaves)
    {
        var (w, autopilot) = DenWorld();
        w.Run(autopilot, a => a.State == AutopilotState.Fight && w.Factory.Fights.Count > 0, 20000);
        CreatureStands(w, w.Ground);
        CreatureHits(w);
        var order = new ScenarioOrder("x", kind);
        Assert.Null(autopilot.AskOrder(order));
        var (lastHit, until) = (w.Now, w.Now + 30);
        w.Run(autopilot, _ => w.Now >= until, 2000, _ =>
        {
            if (w.Now >= lastHit + 3)
            {
                lastHit = w.Now;
                CreatureHits(w);
            }
        });
        Assert.Equal(ScenarioOrderState.Waiting, order.State); // its hits hold both

        var quiet = lastHit + HostileWatch.AttackQuietSeconds + 5;
        w.Run(autopilot, _ => order.TakenAt is not null || w.Now >= quiet, 2000);
        Assert.Equal(leaves ? "lull" : null, order.TakenAt);

        if (!leaves)
        {
            CreatureGone(w);
            w.Run(autopilot, _ => order.TakenAt is not null, 2000);
            Assert.Equal("lull", order.TakenAt);
        }

        autopilot.RequestStop("test");
        w.Run(autopilot, null, 8000);
    }

    // ------------------------------------------------------------------------------------------------ M7 slice S4: the runner's one retry after a cut

    [Fact]
    public void A_death_mid_quest_order_takes_it_again_once_then_fails_cut_again()
    {
        var deaths = 0;
        var (w, autopilot) = DenWorld((spec, world) => new ScriptedRun(
            spec.Name,
            step =>
            {
                if (step == 0)
                {
                    deaths++;
                    world.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain on the errand!", 0, DeathNoticeSource.VictimNotification));
                }

                return null; // the death drops the station each time it runs
            },
            () => $"key={TuskKey} from=home steps=0/3 done=no ok=no fail=none"));
        var runner = new CommandRunner(CommandRegistry.Default, new ScenarioDial(w) { Scenario = autopilot }, w.Context().Log);
        var entry = runner.Submit("quest " + TuskKey, "desk", "q1", by: "director", kind: "quest");
        Assert.Equal((CommandEntryState.Waiting, 1), (entry.State, entry.Attempts));
        var again = false;

        w.Run(autopilot, a => entry.Final || a.StopName is not null, 40000, _ =>
        {
            runner.Tick();
            again |= entry is { Cuts: 1, Attempts: 2, Final: false };
        });

        Assert.True(again, "the order was not asked again after the first death");
        Assert.Equal((CommandEntryState.Failed, "quest:" + TuskKey + CommandRunner.CutAgainSuffix, 2, 2), (entry.State, entry.Name, entry.Cuts, entry.Attempts));
        Assert.Equal(2, deaths); // the errand ran once more after the first death, and no more after the second
        Assert.Contains(w.Lines, l => l.Contains("(q1): cut 1 (failed:quest:tusk-female:death): back at the head of the queue", StringComparison.Ordinal)); // the log names the id
        Assert.Contains(w.Lines, l => l.Contains("(q1): cut 2 (failed:quest:tusk-female:death): past its one retry", StringComparison.Ordinal));
    }

    [Fact]
    public void A_failed_quest_station_is_not_a_cut()
    {
        var (w, autopilot) = DenWorld((spec, _) => Fails(spec));
        var runner = new CommandRunner(CommandRegistry.Default, new ScenarioDial(w) { Scenario = autopilot }, w.Context().Log);
        var entry = runner.Submit("quest " + TuskKey, "desk", "q1", by: "director", kind: "quest");

        w.Run(autopilot, a => entry.Final || a.StopName is not null, 20000, _ => runner.Tick());

        Assert.Equal((CommandEntryState.Failed, "failed:quest:tusk-female:give:no-answer", 0, 1), (entry.State, entry.Name, entry.Cuts, entry.Attempts)); // final: the station's own failure is never taken again
        Assert.Equal(1, Made(w, StationKinds.Quest));
    }

    // ------------------------------------------------------------------------------------------------ the failed quest order's road

    [Fact]
    public void A_failed_quest_order_with_no_band_goes_home_by_the_ladder_errands_road_spends_no_recovery_and_its_key_is_set_aside()
    {
        var (w, autopilot) = DenWorld((spec, _) => Fails(spec));
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Quest, TuskKey);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:give:no-answer"), (order.State, order.Outcome));
        Assert.False(order.Cut); // M7 slice S4: the station's own failure is final, not a cut its owner takes again
        Assert.Equal(1, Made(w, StationKinds.Quest));
        w.Run(autopilot, a => a.State == AutopilotState.KnownState || a.StopName is not null, 4000);
        Assert.Null(autopilot.StopName); // the run goes on
        Assert.Equal(0, autopilot.SeatCarry.WatchdogRecoveries); // StationFailed's budget is not spent
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot recovery after quest:tusk-female", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: quest order failed: key=tusk-female stop=failed:quest:tusk-female:give:no-answer why=give:no-answer: failed:quest:tusk-female:give:no-answer, failure 1 of this run; set aside for one buff cycle and weighed again in 45 min; no station failure and no recovery is spent for it", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot recovery: at-home:", StringComparison.Ordinal) && l.EndsWith("(recovery after the quest order tusk-female)", StringComparison.Ordinal));

        Assert.Equal("set-aside", autopilot.AskOrder(new ScenarioOrder("o-2", ScenarioOrderKind.Quest, TuskKey))); // the start-quest path's own refusal: one failure a key a run
        var next = new ScenarioOrder("o-3", ScenarioOrderKind.Rebuff);
        Assert.Null(autopilot.AskOrder(next));
        w.Run(autopilot, a => (next.Ended && a.State == AutopilotState.Fight) || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Done, AutopilotState.Fight), (next.State, autopilot.State)); // the den job goes on to its fight
        Assert.Equal(1, Made(w, StationKinds.Quest)); // never called again
        Assert.Null(autopilot.StopName);
    }

    [Fact]
    public void A_failed_quest_order_with_a_band_fails_by_the_ladder_errands_road_as_before()
    {
        var (w, autopilot) = DenWorld((spec, _) => Fails(spec), new QuestLadder(10, 30, true));
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Quest, TuskKey);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:give:no-answer"), (order.State, order.Outcome));
        w.Run(autopilot, a => a.State == AutopilotState.KnownState || a.StopName is not null, 4000);
        Assert.Null(autopilot.StopName);
        Assert.Equal(0, autopilot.SeatCarry.WatchdogRecoveries);
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: ladder errand failed: key=tusk-female stop=failed:quest:tusk-female:give:no-answer", StringComparison.Ordinal) && l.EndsWith("the climb goes on by the recovery's way home", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot quest: quest order failed:", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot recovery: at-home:", StringComparison.Ordinal) && l.EndsWith("(recovery after the ladder errand tusk-female)", StringComparison.Ordinal));
        Assert.Equal("set-aside", autopilot.AskOrder(new ScenarioOrder("o-2", ScenarioOrderKind.Quest, TuskKey)));
    }

    // ------------------------------------------------------------------------------------------------ a failure before the station's end (the review's scenario#1)

    /// <summary>The order's road for a failure before the quest station ended: the order ends by <paramref name="outcome"/>, no recovery is spent, the key is set aside, and the run goes on to its fight.</summary>
    private static void TookTheOrdersRoad(ApWorld w, AutopilotScenario autopilot, ScenarioOrder order, string outcome)
    {
        Assert.Equal((ScenarioOrderState.Failed, outcome), (order.State, order.Outcome));
        Assert.Equal(0, autopilot.SeatCarry.WatchdogRecoveries); // neither the station failure's recovery nor the watchdog's is spent
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot recovery after trip:", StringComparison.Ordinal) || l.Contains("watchdog recovery after the trip state", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot quest: quest order failed: key=tusk-female stop={outcome}", StringComparison.Ordinal) && l.Contains("no station failure and no recovery is spent for it", StringComparison.Ordinal));
        Assert.Equal("set-aside", autopilot.AskOrder(new ScenarioOrder("o-2", ScenarioOrderKind.Quest, TuskKey))); // set aside: never repeated until the budget stops the run
        Assert.DoesNotContain(w.Lines, l => l.Contains("failed:quest:tusk-female:cut", StringComparison.Ordinal)); // ended where it failed, not later by the cut errand's name
        w.Run(autopilot, a => a.State == AutopilotState.Fight || a.StopName is not null, 20000);
        Assert.Equal((AutopilotState.Fight, null), (autopilot.State, autopilot.StopName)); // the den job goes on
        Assert.Equal(1, Made(w, StationKinds.Quest));
    }

    [Fact]
    public void A_quest_orders_station_that_stalls_past_the_trip_watchdog_ends_the_order_by_name_and_spends_no_recovery()
    {
        var (w, autopilot) = DenWorld((spec, _) => new ScriptedRun(spec.Name, _ => null, () => $"key={TuskKey} from=home steps=0/3 done=no ok=no fail=none"), options: new AutopilotOptions { WatchdogScale = 0.05 }); // the station never ends nor moves her: the Trip state's 45 s bound
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Quest, TuskKey);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Contains(w.Lines, l => l.StartsWith("watchdog: trip over ", StringComparison.Ordinal) && l.Contains("the quest station of a taken quest order stalled; no recovery is spent for it", StringComparison.Ordinal));
        TookTheOrdersRoad(w, autopilot, order, "failed:quest:tusk-female:watchdog:trip");
    }

    [Fact]
    public void A_quest_order_whose_peace_does_not_show_before_its_station_ends_the_order_by_name_and_spends_no_recovery()
    {
        var (w, autopilot) = DenWorld((spec, _) => Fails(spec), questNeeds: new StationNeeds(Peace: true));
        w.Trip.Vendor.R.CombatModeIs(CombatModes.Melee); // the scripted ACE never answers the peace request: the peace phase ends by its own bound, before the station's first step
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Quest, TuskKey);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.DoesNotContain(w.Lines, l => l.StartsWith("autopilot trip: station quest starts", StringComparison.Ordinal)); // it failed before its station's first step: the peace came first
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot order: o-1 quest tusk-female: failed: failed:quest:tusk-female:trip:peace:", StringComparison.Ordinal));
        TookTheOrdersRoad(w, autopilot, order, "failed:quest:tusk-female:trip:peace");
    }

    // ------------------------------------------------------------------------------------------------ an order taken at a lull whose fight then ends otherwise (the review's scenario#5)

    /// <summary>The scripted fight, which ends failed (or in a death) on its step after it was asked to stop for an order.</summary>
    private sealed class EndsOtherwise(ScriptedFight inner, ApWorld w, bool dies) : IStationRun, IStoppableFight
    {
        private bool _failed;

        public string Name => inner.Name;

        public string Stage => inner.Stage;

        public string? Failure => _failed ? "scripted: the fight failed as it stopped" : null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => !_failed && inner.Ok;

        public int Kills => inner.Kills;

        public FightStopReason? StopReason => inner.StopReason;

        public void RequestStop(FightStopReason reason) => inner.RequestStop(reason);

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            if (inner.StopReason != AutopilotScenario.OrderStop)
            {
                return inner.Step(session, now);
            }

            if (dies)
            {
                w.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain as the fight stopped!", 0, DeathNoticeSource.VictimNotification));
                return inner.Step(session, now); // it ends well, a death seen in its last step
            }

            _failed = true;
            return ScenarioStatus.Failed;
        }

        public string VerdictFields() => inner.VerdictFields();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_order_taken_at_a_lull_whose_fight_then_fails_or_ends_in_a_death_ends_by_name_and_the_next_order_is_asked(bool dies)
    {
        var (w, autopilot) = DenWorld();
        w.Factory.WrapFight = f => new EndsOtherwise(f, w, dies);
        w.Run(autopilot, a => a.State == AutopilotState.Fight && w.Factory.Fights.Count > 0, 20000);
        var order = new ScenarioOrder("o-1", dies ? ScenarioOrderKind.Rebuff : ScenarioOrderKind.Trip);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => a.State != AutopilotState.Fight || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, dies ? "failed:rebuff:fight-ended" : "failed:trip:fight-ended", "lull"), (order.State, order.Outcome, order.TakenAt));
        Assert.Equal(dies, order.Cut); // M7 slice S4: one name for both, but only the death is a cut its owner takes again (the order's KindToken names it)
        Assert.Equal(dies ? "rebuff" : "trip", order.KindToken);
        Assert.Contains(dies ? "ended in a death before the order's work began" : "failed (scripted: the fight failed as it stopped) before the order's work began", order.Detail, StringComparison.Ordinal);
        Assert.Equal(dies ? AutopilotState.Death : AutopilotState.Travel, autopilot.State); // the death station, or the fight failure's own recovery home: the run's road is unchanged
        Assert.Null(autopilot.AskOrder(new ScenarioOrder("o-2", ScenarioOrderKind.Rebuff))); // not busy: the order no longer stands taken with nothing running
        Assert.Null(autopilot.StopName);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 4000);
    }

    // ------------------------------------------------------------------------------------------------ the errand cut under a taken order

    [Fact]
    public void A_death_in_the_middle_of_a_quest_orders_errand_ends_the_order_by_name_and_the_next_order_is_asked()
    {
        var (w, autopilot) = DenWorld((spec, world) => new ScriptedRun(
            spec.Name,
            step =>
            {
                if (step == 0)
                {
                    world.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain on the errand!", 0, DeathNoticeSource.VictimNotification));
                }

                return null; // the station never ends by itself: the death drops it (the unscripted death's path)
            },
            () => $"key={TuskKey} from=home steps=0/3 done=no ok=no fail=none"));
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Quest, TuskKey);
        Assert.Null(autopilot.AskOrder(order));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:death"), (order.State, order.Outcome));
        Assert.True(order.Cut); // M7 slice S4: a death mid-errand is a cut: its owner takes the order again once
        Assert.Equal("quest:tusk-female", order.KindToken);
        Assert.Equal(AutopilotState.Death, autopilot.State); // the death station is the next thing she does
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot death: a death the autopilot did not script", StringComparison.Ordinal));
        Assert.Null(autopilot.AskOrder(new ScenarioOrder("o-2", ScenarioOrderKind.Rebuff))); // not busy
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 4000);
    }

    /// <summary>A quest station that works until it is cut (the survival layer's leave ends it).</summary>
    private sealed class Endless(string name) : IStationRun
    {
        public int Steps { get; private set; }

        public string Name => name;

        public string Stage => "endless";

        public string? Failure => null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => false;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            Steps++;
            return ScenarioStatus.Running;
        }

        public string VerdictFields() => $"key={LeaveKey} from=home steps=0/1 done=no ok=no fail=none";
    }

    [Fact]
    public void A_survival_leave_in_the_middle_of_a_quest_orders_errand_ends_the_order_by_the_leaves_name_and_the_next_order_is_asked()
    {
        var run = new Endless("quest");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, _ => run, prepare: ReadVitals);
        var place = new QuestPlace(GroundCatalog.Get("tusker-burrow").Home.LifestoneCell, Vector3.Zero, "the errand's start");
        autopilot.TrophyQuests =
        [
            new Quest
            {
                Key = LeaveKey,
                Name = "An ordered errand with no band",
                Giver = null,
                Start = place,
                Steps = [TrophyQuestTests.Step(0, QuestStepKind.Go, "go to the giver") with { Place = place }],
                Done = new QuestDone(null, "Thank you.", null),
                TimerSeconds = null,
                Sources = ["the test's own record"],
            },
        ];
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Quest, LeaveKey);
        Assert.Null(autopilot.AskOrder(order));
        w.Run(autopilot, a => (a.State == AutopilotState.Trip && run.Steps >= 2) || order.Ended || a.StopName is not null, 20000, _ => AnswerWieldsAndModes(w));
        Assert.Equal(ScenarioOrderState.Taken, order.State); // the order's errand runs
        var bars = new Bars(w);

        bars.Health(40);
        bars.Mana(5);
        bars.Hit();
        w.Run(autopilot, a => a.State != AutopilotState.Trip, 3000, _ =>
        {
            AnswerWieldsAndModes(w);
            bars.Hit();
        });

        Assert.Equal(1, autopilot.SurvivalLeaves);
        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:order-leave-test:retreat:no-mana"), (order.State, order.Outcome));
        Assert.True(order.Cut); // M7 slice S4: a survival leave is a cut: its owner takes the order again once
        Assert.Contains(w.Lines, l => l.StartsWith("survival: trip: leave: nomana: ", StringComparison.Ordinal) && l.Contains("ends by name failed:quest:order-leave-test:retreat:no-mana", StringComparison.Ordinal));
        Assert.Null(autopilot.AskOrder(new ScenarioOrder("o-2", ScenarioOrderKind.Rebuff))); // not busy: the order ended with its errand
        Assert.Null(autopilot.StopName);
    }

    private sealed class Bars(ApWorld w)
    {
        private byte _sequence;

        public void Mana(uint points) => w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++_sequence, ManaCurrent, points));

        public void Health(uint points) => w.Trip.Vendor.R.Raw(AceWireWriters.PrivateUpdateAttribute2ndLevel(++_sequence, HealthCurrent, points));

        public void Hit() => w.Trip.Vendor.R.Server((p, seq) => AceM3Writers.DefenderNotification(p, seq, Attacker, 4, 0.1, 1, 4, false, 0));
    }

    /// <summary>Her vitals read (each maximum 100), the book known, Life Magic and Item Enchantment read (as the survival layer's own tests set her).</summary>
    private static void ReadVitals(ApWorld w)
    {
        var r = w.Trip.Vendor.H.R;
        r.Reducer.OnPlayerDescription(
            r.Context,
            new GameEventHeader(WorldActionRig.Player, 90, GameEventTypes.PlayerDescription),
            new PlayerDescriptionMsg { Inventory = [.. w.Trip.View.State.Self.Inventory.Pack.Select(e => new ContentDesc(e.Guid, e.ContainerType))], Vitals = [new VitalDesc(1, 100, 0, 0, 100), new VitalDesc(3, 100, 0, 0, 100), new VitalDesc(5, 100, 0, 0, 100)] });
        w.Trip.Vendor.State.Self.Spellbook.IsKnown = true;
        var skills = w.Trip.Vendor.State.Self.Qualities.Skills;
        skills[MageTemplate.LifeMagic] = new SkillDesc(MageTemplate.LifeMagic, 21, 1, 2u, 0, 0u, 0, 0);
        skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
    }
}

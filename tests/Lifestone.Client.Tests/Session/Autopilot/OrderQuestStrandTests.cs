using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S3 wave 2, the quest order around the sale before its errand (<c>ErrandSellsFirst</c>, AutopilotScenario.ErrandRoom.cs), proved over the scripted ACE with the quest station and the logistics station scripted (the patterns of
/// <see cref="OrderArmTests"/> and <see cref="OrderErrandTripTests"/>). Each way the sale can drop the order's errand ends the taken order by name, <c>failed:quest:&lt;key&gt;:&lt;why&gt;</c>, where the errand is dropped, and the next order
/// is asked: the sale made no visit (<c>sale:no-visit</c>), it was given up after its retry (<c>sale:given-up</c>), it ended in a death (<c>sale:death</c>), it failed with the third death, the one fact a recall cannot change (<c>sale:failed</c>), and the errand's
/// own check held it after the sale (<c>held</c>). Each order still legitimately in flight keeps its order: taken at a lull and walking home, waiting for its own trip first (through that trip's no-visit), its sale trip running (its retry,
/// and the trip made again after a death). And (it predates M7) a death that drops a Job-task quest station leaves no stale quest flag: a logistics trip after it (the reconnect audit's supply trip) counts as a trip and is not read as the
/// quest's end.
/// </summary>
public sealed class OrderQuestStrandTests(ITestOutputHelper output)
{
    private const string TuskKey = "tusk-female";

    /// <summary>
    /// The den world at home, the quest station scripted by <paramref name="quest"/>, the logistics station by <paramref name="logistics"/> (a null answer: the real station), and the trophy the test's own copy of the tusk file (no
    /// ladder band). With <paramref name="roomFull"/> the errand's room check reads no free slot, so the sale goes first (<c>ErrandSellsFirst</c>); the live pack has room, so the order's own load check runs no trip first.
    /// </summary>
    private (ApWorld World, AutopilotScenario Autopilot) DenWorld(
        Func<StationSpec, ApWorld, IStationRun?>? quest,
        Func<StationSpec, ApWorld, IStationRun?>? logistics = null,
        AutopilotOptions? options = null,
        bool roomFull = true,
        Action<ApWorld>? prepare = null,
        Func<ApWorld, IAutopilotSession>? host = null)
    {
        var w = new ApWorld(Den, output);
        prepare?.Invoke(w);
        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Quest => quest?.Invoke(spec, w),
            StationKinds.Logistics => logistics?.Invoke(spec, w),
            _ => null,
        };
        var autopilot = w.Autopilot(options ?? new AutopilotOptions(), null, host?.Invoke(w));
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale()];
        if (roomFull)
        {
            autopilot.FreeSlotsForTest = 0;
        }

        return (w, autopilot);
    }

    /// <summary>A quest station that fails at its first step with a give step's failure (the errand's own outcome, which the order then reads).</summary>
    private static ScriptedRun Fails(StationSpec spec) => new(spec.Name, _ => ScenarioStatus.Failed, () => $"key={spec.Arguments[JourneyPlans.QuestArgument]} from={spec.Arguments[JourneyPlans.FromArgument]} steps=2/3 done=no xp=+0 reward_line=0 timer=none ok=no fail=give:no-answer") { Failure = "give:no-answer" };

    /// <summary>A logistics station that ends well at its first step, with what it sold.</summary>
    private static ScriptedRun Sells(StationSpec spec, int sold = 1) => new(spec.Name, _ => ScenarioStatus.Succeeded, () => $"sold={sold} bought=0");

    /// <summary>A logistics station that makes no visit (its counters found nothing due).</summary>
    private static ScriptedRun NoVisit(StationSpec spec) => new(spec.Name, _ => ScenarioStatus.Succeeded, () => "skipped=no-trip-due sold=0 bought=0");

    /// <summary>A logistics station that fails at its first step with <paramref name="failure"/>.</summary>
    private static ScriptedRun FailsTrip(StationSpec spec, string failure) => new(spec.Name, _ => ScenarioStatus.Failed, () => "sold=0 bought=0") { Failure = failure };

    private static bool IsRoom(StationSpec spec) => ReferenceEquals(spec, AutopilotScenario.ErrandRoomTripSpec);

    private static int Made(ApWorld w, string kind) => w.Factory.Made.Count(s => s.Kind == kind);

    private static int RoomTrips(ApWorld w) => w.Factory.Made.Count(IsRoom);

    private static void Died(ApWorld w, string text) => w.Trip.Vendor.H.R.Bus.Publish(new PlayerDied(text, 0, DeathNoticeSource.VictimNotification));

    /// <summary>A quest order for the tusk, asked before the run's first step: the known state at home is its first safe point.</summary>
    private static ScenarioOrder AskTusk(AutopilotScenario autopilot, string id = "o-1")
    {
        var order = new ScenarioOrder(id, ScenarioOrderKind.Quest, TuskKey);
        Assert.Null(autopilot.AskOrder(order));
        return order;
    }

    /// <summary>The next order is asked (not busy) and its rebuff ends well.</summary>
    private static void NextOrderIsAsked(ApWorld w, AutopilotScenario autopilot)
    {
        var next = new ScenarioOrder("o-next", ScenarioOrderKind.Rebuff);
        Assert.Null(autopilot.AskOrder(next));
        w.Run(autopilot, a => next.Ended || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Done, "rebuff-done"), (next.State, next.Outcome));
    }

    // ------------------------------------------------------------------------------------------------ the strand paths: each ends the order by name where the errand is dropped

    [Fact]
    public void A_sale_before_an_ordered_errand_that_makes_no_visit_ends_the_order_by_name_and_the_next_order_is_asked()
    {
        var (w, autopilot) = DenWorld((spec, _) => Fails(spec), (spec, _) => IsRoom(spec) ? NoVisit(spec) : null);
        var order = AskTusk(autopilot);

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:sale:no-visit", "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.Contains("the sale trip before the errand made no visit (skipped=no-trip-due)", order.Detail, StringComparison.Ordinal);
        Assert.Equal(1, RoomTrips(w)); // the sale before the errand was begun
        Assert.Equal(0, Made(w, StationKinds.Quest)); // and the errand never was
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: key=tusk-female: errand room: the sale trip made no visit (skipped=no-trip-due): the errand is not started by it", StringComparison.Ordinal));
        Assert.Null(autopilot.StopName);
        NextOrderIsAsked(w, autopilot);
    }

    [Fact]
    public void A_sale_before_an_ordered_errand_given_up_after_its_retry_ends_the_order_by_name_and_the_order_stays_taken_while_the_retry_runs()
    {
        var (w, autopilot) = DenWorld((spec, _) => Fails(spec), (spec, _) => FailsTrip(spec, "logistics: scripted: the vendor would not trade"));
        var order = AskTusk(autopilot);

        w.Run(autopilot, a => Made(w, StationKinds.Logistics) == 2 || order.Ended || a.StopName is not null, 20000);
        Assert.Equal(ScenarioOrderState.Taken, order.State); // in flight: the sale's one retry runs (the cut trip again, ResumeTrip), so the errand is still to come
        Assert.Equal(1, RoomTrips(w));

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:sale:given-up"), (order.State, order.Outcome));
        Assert.Equal(0, Made(w, StationKinds.Quest));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot trip: the trip is given up for this cycle after its retry failed", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: key=tusk-female: errand room: the sale trip was given up: the errand is not started by it", StringComparison.Ordinal));
        Assert.Null(autopilot.StopName);
        w.Factory.Script = spec => spec.Kind == StationKinds.Logistics ? Sells(spec) : null; // the vendors trade again: the run goes on
        NextOrderIsAsked(w, autopilot);
    }

    [Fact]
    public void A_sale_before_an_ordered_errand_that_ends_in_a_death_ends_the_order_by_name_and_the_next_order_is_asked()
    {
        var (w, autopilot) = DenWorld((spec, _) => Fails(spec), (spec, world) => IsRoom(spec)
            ? new ScriptedRun(spec.Name, _ =>
            {
                Died(world, "You have been slain at the vendor's door!"); // the same step the sale ends: the trip ends well and a death is seen
                return ScenarioStatus.Succeeded;
            }, () => "sold=3 bought=0")
            : null);
        var order = AskTusk(autopilot);

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:sale:death"), (order.State, order.Outcome));
        Assert.False(order.Cut); // M7 slice S4: a drop before the errand began is final (the errand was never taken), not a cut
        Assert.Equal(AutopilotState.Death, autopilot.State); // the death station is the next thing she does
        Assert.Equal(1, autopilot.TripsMade); // the sale itself was made and counted
        Assert.Equal(0, Made(w, StationKinds.Quest));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: key=tusk-female: errand room: the sale trip ended in a death: the errand is not started by it", StringComparison.Ordinal));
        NextOrderIsAsked(w, autopilot);
        Assert.Null(autopilot.StopName);
    }

    [Fact]
    public void A_sale_before_an_ordered_errand_that_fails_for_a_fact_a_recall_cannot_change_ends_the_order_by_its_name_before_the_run_ends()
    {
        var (w, autopilot) = DenWorld((spec, _) => Fails(spec), (spec, _) => IsRoom(spec) ? FailsTrip(spec, DeathHandler.ThirdDeathStop + ": scripted") : null);
        var order = AskTusk(autopilot);

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:sale:failed"), (order.State, order.Outcome)); // the drop's own name, not the run's end (failed:run-ended)
        Assert.Equal(0, Made(w, StationKinds.Quest));
        w.Run(autopilot, a => a.StopName is not null, 20000);
        Assert.StartsWith("failed:trip:", autopilot.StopName, StringComparison.Ordinal); // the run stops by the trip's own name
        Assert.Equal("failed:quest:tusk-female:sale:failed", order.Outcome);
    }

    [Fact]
    public void An_ordered_errand_its_own_check_holds_after_the_sale_ends_the_order_by_name_and_the_next_order_is_asked()
    {
        AutopilotScenario? running = null;
        var (w, autopilot) = DenWorld(
            (spec, _) => Fails(spec),
            (spec, _) => IsRoom(spec)
                ? new ScriptedRun(spec.Name, _ => running!.SecondsUsed >= 60 ? ScenarioStatus.Succeeded : null, () => "sold=2 bought=0") // the sale ends past the run's minute: the minutes stop is due, so the errand's own check (StartErrand) holds it for the stop's way home
                : null,
            new AutopilotOptions { Minutes = 1 });
        running = autopilot;
        var order = AskTusk(autopilot);

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:held"), (order.State, order.Outcome));
        Assert.Null(autopilot.StopName); // ended where the errand was dropped, before the run's own stop
        Assert.Equal(1, RoomTrips(w));
        Assert.Equal(0, Made(w, StationKinds.Quest));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: key=tusk-female: a stop rule is due, so the errand waits for the stop's own way home", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: key=tusk-female: errand room: after the sale trip the errand's own check holds it", StringComparison.Ordinal));

        var next = new ScenarioOrder("o-next", ScenarioOrderKind.Rebuff);
        Assert.Null(autopilot.AskOrder(next)); // not busy: the held order is ended
        w.Run(autopilot, a => a.StopName is not null, 20000);
        Assert.Equal("minutes", autopilot.StopName); // the run's own stop, the one the errand's check held it for
    }

    // ------------------------------------------------------------------------------------------------ in flight: each keeps its order

    [Fact]
    public void An_ordered_errand_whose_sale_trip_is_cut_by_a_death_keeps_its_order_and_runs_after_the_sale_is_made_again()
    {
        var roomSteps = 0;
        var (w, autopilot) = DenWorld((spec, _) => Fails(spec), (spec, world) => IsRoom(spec)
            ? new ScriptedRun(spec.Name, _ =>
            {
                if (roomSteps++ == 0)
                {
                    Died(world, "You have been slain on the way to the vendor!"); // mid-trip: the trip is cut (the death station first), never ended
                }

                return null;
            }, () => "sold=0 bought=0")
            : Sells(spec));
        var order = AskTusk(autopilot);

        w.Run(autopilot, a => Made(w, StationKinds.Death) > 0 || order.Ended || a.StopName is not null, 20000);
        Assert.Equal(ScenarioOrderState.Taken, order.State); // the death cut the sale trip, which is made again after it (_tripPending): the errand is still to come

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 30000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:give:no-answer"), (order.State, order.Outcome)); // the errand's own end, not a drop's
        var kinds = Kinds(w);
        var quest = Array.IndexOf(kinds, "quest");
        Assert.True(quest > 0, string.Join(",", kinds));
        Assert.Equal("logistics", kinds[quest - 1]); // the sale made again, then the errand
        Assert.Contains("death", kinds.Take(quest));
        Assert.Equal(1, Made(w, StationKinds.Quest));
        Assert.DoesNotContain(w.Lines, l => l.Contains("failed:quest:tusk-female:sale:", StringComparison.Ordinal) || l.Contains("failed:quest:tusk-female:held", StringComparison.Ordinal));
    }

    [Fact]
    public void An_order_taken_at_a_lull_walking_home_then_waiting_for_its_trip_first_then_its_sale_keeps_its_order_to_the_errands_own_end()
    {
        var filler = new List<uint>();
        var logistics = 0;
        var (w, autopilot) = DenWorld(
            (spec, _) => Fails(spec),
            (spec, world) => ++logistics == 1
                ? NoVisit(spec) // the order's own trip first makes no visit: the order still waits for it (TripFirst), and is taken at the next home known state
                : new ScriptedRun(spec.Name, _ =>
                {
                    foreach (var item in filler)
                    {
                        world.Trip.Vendor.Remove(item); // sold
                    }

                    filler.Clear();
                    return ScenarioStatus.Succeeded;
                }, () => "sold=1 bought=0"),
            roomFull: false); // the live pack decides both checks

        w.Run(autopilot, a => a.State == AutopilotState.Fight && w.Factory.Fights.Count > 0, 20000);
        var order = new ScenarioOrder("o-1", ScenarioOrderKind.Quest, TuskKey);
        Assert.Null(autopilot.AskOrder(order));
        Assert.Equal("busy", autopilot.AskOrder(new ScenarioOrder("o-2", ScenarioOrderKind.Rebuff)));

        w.Run(autopilot, a => order.WentHome || order.Ended || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Waiting, "lull", true), (order.State, order.TakenAt, order.WentHome)); // taken at the lull, then the way home: it waits again
        var state = w.Trip.Vendor.State;
        for (var i = 0; PackView.MainPackFree(state) > 0 && i < 200; i++)
        {
            filler.Add(w.Trip.Own("Loot " + i, 1, VendorRig.MiscType, 10)); // the pack fills on the way home: the order's own load check runs a trip first
        }

        Assert.Equal(0, PackView.MainPackFree(state));

        w.Run(autopilot, a => logistics == 1 || order.Ended || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Waiting, true), (order.State, order.TripFirst)); // waiting for its trip first
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot order: o-1 quest tusk-female: check before: burden ", StringComparison.Ordinal) && l.Contains("a trip first, then the errand", StringComparison.Ordinal));

        w.Run(autopilot, a => RoomTrips(w) == 1 || order.Ended || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Taken, "known-state"), (order.State, order.TakenAt)); // the no-visit kept it waiting; taken at home, its errand's sale runs (the pack still full)

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);

        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:give:no-answer"), (order.State, order.Outcome)); // the errand's own end
        Assert.Equal(1, Made(w, StationKinds.Quest));
        Assert.DoesNotContain(w.Lines, l => l.Contains("failed:quest:tusk-female:sale:", StringComparison.Ordinal) || l.Contains("failed:quest:tusk-female:held", StringComparison.Ordinal));
        Assert.Null(autopilot.StopName);
    }

    // ------------------------------------------------------------------------------------------------ the stale quest flag after a death (predates M7)

    /// <summary>The host's double (as <c>AutopilotResumeTests</c>' own): a reconnect leaves the world; the login walks back into it after a few steps.</summary>
    private sealed class Host(ApWorld w) : IAutopilotSession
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
    public void A_logistics_trip_after_a_death_that_dropped_a_quest_station_counts_as_a_trip_and_is_not_read_as_the_quests_end()
    {
        var ground = GroundCatalog.Get(Den);
        var (w, autopilot) = DenWorld(
            (spec, world) => new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    Died(world, "You have been slain on the errand!");
                }

                return null; // the station never ends by itself: the death drops it
            }, () => $"key={TuskKey} from=home steps=0/3 done=no ok=no fail=none"),
            roomFull: false,
            prepare: x => x.HeldAfterRelogin = l => ground.IsCarried(l.Wcid) ? l.Keep : Math.Max(l.StopUnder, l.TripUnder - 1), // the login after the drop delivers supply lines under their trip line: the reconnect audit makes a supply trip
            host: x => new Host(x));
        var order = AskTusk(autopilot);

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:death"), (order.State, order.Outcome));
        Assert.True(order.Cut); // M7 slice S4: the death that dropped the station is a cut: its owner takes the order again once
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: the errand tusk-female was cut: it is not run again this trip (a death dropped its station; no trip is owed for it", StringComparison.Ordinal));
        var trips = autopilot.TripsMade;
        var deathAt = w.Lines.Count();

        w.Run(autopilot, a => (a.State == AutopilotState.KnownState && Made(w, StationKinds.Death) > 0) || a.StopName is not null, 20000);
        Assert.Equal(AutopilotState.KnownState, autopilot.State); // the death is over; the known state has not decided yet
        w.Drop(); // the session drops before it does: the reconnect's audit decides first
        w.Run(autopilot, a => (a.State != AutopilotState.Trip && w.Lines.Skip(deathAt).Any(l => l.StartsWith("autopilot trip: station logistics ended", StringComparison.Ordinal))) || a.StopName is not null, 30000);

        var after = w.Lines.Skip(deathAt).ToList();
        Assert.Contains(after, l => l.StartsWith("reconnect: try 1 of", StringComparison.Ordinal) && l.Contains(" ok: back in the world", StringComparison.Ordinal));
        Assert.Contains(after, l => l.Contains("audit: supplies short", StringComparison.Ordinal)); // the trip begun before any known state's decision
        Assert.Equal(trips + 1, autopilot.TripsMade); // counted as the trip it is
        Assert.DoesNotContain(after, l => l.StartsWith("autopilot quest: ended key=tusk-female", StringComparison.Ordinal)); // never read as the errand's end
        Assert.Equal(1, Made(w, StationKinds.Quest));
        Assert.Null(autopilot.StopName);
    }
}

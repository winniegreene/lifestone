using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The villa order in the scenario (<c>AutopilotScenario.Villa.cs</c>, docs/instructions.md section 3, the villa row): its check when it is asked, its take at home, its one step with no chain after it, the end of a step of
/// <see cref="VillaUntil.Owned"/> asked again, a failed step and a death, and the purchase a model's order never runs. Over the climber's scripted world (<see cref="TrophyQuestTests.MakeClimber"/>) standing at home, with the villa
/// stations scripted (<see cref="VillaRig"/>); every price, count and level is <see cref="VillaFacts"/>'s.
/// </summary>
/// <remarks>
/// Her own schedule runs every due villa step at the end of the run's first trip (the start's supply trip). So the server's "no house" is given only once she stands in the known state after that trip, when the order is taken:
/// her own track read the house status unread and ran nothing, and the order's step is the schedule's first.
/// </remarks>
public sealed class VillaOrderTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset Monday = new(2026, 11, 16, 18, 0, 0, TimeSpan.Zero);

    /// <param name="end">How each villa station ends (null: well).</param>
    /// <param name="options">The run's options (null: the climber's).</param>
    /// <param name="fetched">Runs in the stone fetch's one frame with the world and the cave's quest key (what the fetch changes in the world besides its timer).</param>
    /// <param name="work">Runs at a villa station's first frame with the world and the step's name.</param>
    private (ApWorld World, AutopilotScenario Autopilot, List<string> Steps) Climber(Func<string, (ScenarioStatus? Status, string Line)>? end = null, AutopilotOptions? options = null, Action<ApWorld, string>? fetched = null, Action<ApWorld, string>? work = null)
    {
        var steps = new List<string>();
        var timers = new QuestTimers("villa-order");
        ApWorld? world = null;
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, spec => Fetch(spec, steps, timers, key => fetched?.Invoke(world!, key)), timers, x => x.Trip.Vendor.StandAt(x.Ground.Home.LifestoneCell, x.Ground.Home.LifestonePoint), options);
        world = w;
        autopilot.TrophyQuests = [];
        autopilot.VillaNowForTest = Monday;
        autopilot.VillaFromLevelForTest = 0; // the order rules on the rig's level, under the villa's start
        VillaRig.Stations(w, steps, end, work is null ? null : step => work(w, step));
        return (w, autopilot, steps);
    }

    /// <summary>Runs until <paramref name="until"/>, giving the server's "no house" at the first known state after the run's first trip (see the class).</summary>
    private static void Run(ApWorld w, AutopilotScenario autopilot, Func<AutopilotScenario, bool> until, Action<AutopilotScenario>? each = null)
    {
        var answered = false;
        w.Run(autopilot, until, 20000, a =>
        {
            if (!answered && a.TripsMade >= 1 && a.State == AutopilotState.KnownState)
            {
                answered = true;
                VillaRig.NoHouse(w);
            }

            each?.Invoke(a);
        });
    }

    /// <summary>The stone fetch: the quest station on the cave's file, ending with the stone's pick-up on the timers.</summary>
    private static ScriptedRun? Fetch(StationSpec spec, List<string> steps, QuestTimers timers, Action<string> fetched) =>
        spec.Arguments.TryGetValue(JourneyPlans.QuestArgument, out var key) && key.StartsWith("minor-", StringComparison.Ordinal)
            ? new ScriptedRun(
                spec.Name,
                _ =>
                {
                    steps.Add("fetch:" + key);
                    fetched(key);
                    timers.Complete(QuestCatalog.Get(key), Monday, QuestTimers.HowItem);
                    return ScenarioStatus.Succeeded;
                },
                () => $"key={key} from=home steps=2/2 done=yes xp=+0 reward_line=0 timer=saved ok=yes fail=none")
            : null;

    private static ScenarioOrder Order(string id, VillaUntil until, bool person = false) => new(id, ScenarioOrderKind.Villa) { Villa = new VillaAsk(until, person, null) };

    private static void Stop(ApWorld w, AutopilotScenario autopilot)
    {
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);
    }

    [Fact]
    public void One_ordered_step_runs_at_home_and_the_schedules_chain_does_not_follow_it()
    {
        var (w, autopilot, steps) = Climber();
        var order = Order("v1", VillaUntil.Step);
        Assert.Null(autopilot.AskOrder(order)); // asked before the run's first step
        Run(w, autopilot, a => order.Ended);
        var quests = w.Factory.Made.Count(s => s.Kind == StationKinds.Quest);
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Done, "villa:lockpick-buy", false), (order.State, order.Outcome, order.Again)); // no lockpick held: the schedule's first step
        Assert.Equal(("known-state", false), (order.TakenAt, order.WentHome)); // taken at home
        Assert.Equal(LockpickBuyStation.StationName, steps.First());
        Assert.Contains("villa: ended step=lockpick-buy ok=yes reason=bought", order.Detail, StringComparison.Ordinal);
        Assert.Equal(0, quests); // the order's step never chains: the stone fetch that follows it on her own track did not start
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("villa: after the villa step lockpick-buy: step", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("villa: order v1: step lockpick-buy (due): the lockpick-buy station", StringComparison.Ordinal));
        Assert.Single(w.Lines, l => l.StartsWith("villa: order v1: run lockpick-buy: ", StringComparison.Ordinal)); // logged once, at the change
        Assert.Equal(1, autopilot.VillaSteps);
    }

    [Fact]
    public void An_owned_order_ends_each_step_to_be_asked_again_and_never_chains()
    {
        var (w, autopilot, steps) = Climber();
        var order = Order("v2", VillaUntil.Owned);
        Assert.Null(autopilot.AskOrder(order));
        Run(w, autopilot, a => order.Ended);
        var made = steps.Count;
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Done, "villa:lockpick-buy", true, false), (order.State, order.Outcome, order.Again, order.Cut)); // its owner queues it again for the next step
        Assert.Equal(1, made);
    }

    [Fact]
    public void A_failed_step_ends_the_order_by_the_stations_reason_and_is_set_aside_for_one_buff_cycle()
    {
        var (w, autopilot, steps) = Climber(end: _ => (ScenarioStatus.Failed, "ok=no reason=merchant-unreached"));
        var order = Order("v3", VillaUntil.Owned);
        Assert.Null(autopilot.AskOrder(order));
        Run(w, autopilot, a => order.Ended);
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Failed, "failed:villa:lockpick-buy:merchant-unreached", false, false), (order.State, order.Outcome, order.Again, order.Cut));
        Assert.Contains(w.Lines, l => l.StartsWith("villa: step failed: failed:villa:lockpick-buy:merchant-unreached, failure 1 of this run; set aside for one buff cycle and weighed again in ", StringComparison.Ordinal));
        Assert.Single(steps, LockpickBuyStation.StationName);
    }

    [Fact]
    public void A_death_in_the_ordered_step_ends_it_by_name_as_a_cut()
    {
        var (w, autopilot, _) = Climber();
        var inner = w.Factory.Script;
        w.Factory.Script = spec => spec.Kind == StationKinds.Villa
            ? new ScriptedRun(spec.Name, _ =>
            {
                w.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain at the villa step!", 0, DeathNoticeSource.VictimNotification));
                return null; // the station never ends by itself: the death drops it
            }, () => string.Empty)
            : inner?.Invoke(spec);
        var order = Order("v4", VillaUntil.Step);
        Assert.Null(autopilot.AskOrder(order));
        Run(w, autopilot, a => order.Ended);
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Failed, "failed:villa:lockpick-buy:death", true, false), (order.State, order.Outcome, order.Cut, order.Again)); // a cut: its owner takes it again once
    }

    [Fact]
    public void The_switch_off_another_job_and_a_missing_ask_are_refused_when_asked()
    {
        var (_, off, _) = Climber(options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Villa = false });
        Assert.Equal("villa-off", off.AskOrder(Order("a", VillaUntil.Step)));
        Assert.Equal(("villa-off", "the villa schedule is off (--autopilot-villa=off)"), (off.VillaVerdict("a", new VillaAsk(VillaUntil.Step, false, null)).Token, off.VillaVerdict("a", new VillaAsk(VillaUntil.Step, false, null)).Detail));

        var (_, den, _) = Climber(options: new AutopilotOptions { Job = AutopilotJob.Den });
        Assert.Equal("not-level-up", den.AskOrder(Order("b", VillaUntil.Owned)));
        Assert.StartsWith("the villa schedule runs only under --autopilot-job=level-up (the job is den", den.VillaVerdict("b", new VillaAsk(VillaUntil.Owned, false, null)).Detail, StringComparison.Ordinal);

        var (w, on, _) = Climber();
        Assert.Equal("no-villa", on.AskOrder(new ScenarioOrder("c", ScenarioOrderKind.Villa)));
        Assert.Null(on.Order);
        Assert.Null(on.AskOrder(Order("d", VillaUntil.Step))); // no session read yet: it holds (status unread), never a refusal
        Assert.Contains(w.Lines, l => l == "villa: order d: hold status-unread: nothing is read yet: the run has no session");
    }

    [Fact]
    public void A_models_order_at_the_purchase_is_refused_at_its_take_by_name_with_its_todo()
    {
        var (w, autopilot, steps) = Climber();
        VillaRig.PriceHeld(w);
        var model = Order("m1", VillaUntil.Owned);
        Assert.Null(autopilot.AskOrder(model)); // nothing read yet: it waits
        Run(w, autopilot, a => model.Ended);
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Failed, "refused:not-built", false), (model.State, model.Outcome, model.Again)); // its take reads the purchase as the next step
        Assert.Equal("check before at home: " + VillaOrderRule.PurchaseDetail, model.Detail);
        Assert.Single(w.Lines, l => l.StartsWith("villa: order m1: TODO(m7-villa-purchase-decision): ", StringComparison.Ordinal)); // the loud stub's warning, once
        Assert.Empty(steps); // no villa station was made
    }

    [Fact]
    public void At_the_purchase_a_models_order_is_refused_when_asked_and_a_persons_runs_it()
    {
        var (w, autopilot, steps) = Climber();
        VillaRig.PriceHeld(w);
        var person = Order("p1", VillaUntil.Step, person: true);
        string? model = "unasked", personAsked = "unasked";
        Run(w, autopilot, a => person.Ended, a =>
        {
            if (model == "unasked" && a.TripsMade >= 1 && a.State == AutopilotState.KnownState)
            {
                model = a.AskOrder(Order("m2", VillaUntil.Step)); // the house status read now, the purchase next: refused at once
                personAsked = a.AskOrder(person); // taken at this known state, before its own rung read
            }
        });
        Stop(w, autopilot);

        Assert.Equal(("not-built", null), (model, personAsked));
        Assert.Single(w.Lines, l => l == "villa: order m2: refuse not-built: " + VillaOrderRule.PurchaseDetail);
        Assert.Single(w.Lines, l => l.StartsWith("villa: order m2: TODO(m7-villa-purchase-decision): ", StringComparison.Ordinal));
        Assert.Equal((ScenarioOrderState.Done, "villa:villa-purchase"), (person.State, person.Outcome)); // a person's line buys it
        Assert.Equal([VillaPurchaseStation.StationName], steps);
    }

    [Fact]
    public void A_scripted_trip_begun_at_home_reaches_the_villa_schedules_new_boundary_at_its_end()
    {
        // The start's supply trip begun at home, after the bind there, ends with her pass and then the villa schedule's read of a new boundary (VillaErrand, boundary: true).
        var (w, autopilot, steps) = Climber();
        VillaRig.NoHouse(w);
        w.Run(autopilot, a => steps.Count > 0, 20000);
        Stop(w, autopilot);

        Assert.Contains(w.Lines, l => l.StartsWith("autopilot state travel -> known-state (cycle 1): bound at the home lifestone", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot state known-state -> trip (cycle 1): audit: supplies short", StringComparison.Ordinal)); // the trip begins at home
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot state trip -> buff (cycle 2): the trip's end at home owes the pass", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("villa: after the trip's pass: step lockpick-buy (due): the lockpick-buy station", StringComparison.Ordinal));
        Assert.Equal(LockpickBuyStation.StationName, steps.First());
    }

    /// <summary>She stands at the stone of the cave <paramref name="key"/> names, as the fetch leaves her.</summary>
    private static void AtTheStone(ApWorld w, string key)
    {
        var cave = WritFacts.Caves.Single(c => c.QuestKey == key);
        w.Trip.Vendor.StandAt(cave.StoneCell, cave.StonePoint);
    }

    [Fact]
    public void An_ordered_fetch_taken_after_a_recovery_ends_done_and_she_goes_home_by_the_errands_way()
    {
        // The first order's lockpick buy fails at the Merchant's cottage, so the recovery recalls her home; the second order is taken at the home known state before that state's arrow runs, and its fetch ends at the cave.
        var (w, autopilot, steps) = Climber(
            end: step => step == VillaSchedule.Name(VillaStep.LockpickBuy) ? (ScenarioStatus.Failed, "ok=no reason=merchant-unreached") : (ScenarioStatus.Succeeded, "ok=yes reason=bought"),
            fetched: AtTheStone,
            work: (x, step) => x.Trip.Vendor.StandAt(LockpickFacts.Merchant.Cell, LockpickFacts.Merchant.Point));
        var first = Order("r1", VillaUntil.Step);
        var fetch = Order("r2", VillaUntil.Step);
        Assert.Null(autopilot.AskOrder(first));
        string? asked = "unasked";
        var answered = false;
        var status = w.Run(autopilot, a => fetch.Ended, 20000, a =>
        {
            if (!answered && a.TripsMade >= 1 && a.State == AutopilotState.KnownState)
            {
                answered = true;
                VillaRig.NoHouse(w);
            }

            if (asked == "unasked" && first.Ended)
            {
                asked = a.AskOrder(fetch);
            }
        });
        var after = w.Run(autopilot, a => a.State != AutopilotState.Trip && a.State != AutopilotState.KnownState, 20000);
        var state = autopilot.State;
        var lines = w.Lines.ToList();
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Failed, "failed:villa:lockpick-buy:merchant-unreached"), (first.State, first.Outcome));
        Assert.Null(asked);
        Assert.Contains(lines, l => l.StartsWith("autopilot state trip -> travel", StringComparison.Ordinal) && l.Contains("recovery after the villa step lockpick-buy", StringComparison.Ordinal)); // the recall home: the known state that follows would stop by name if it found her elsewhere
        Assert.Equal((ScenarioOrderState.Done, "villa:writ-fetch"), (fetch.State, fetch.Outcome));
        Assert.Equal(ScenarioStatus.Running, status);
        Assert.Equal((ScenarioStatus.Running, AutopilotState.Travel), (after, state)); // the errand's way home (QuestThenHome), not the known state's stop
        Assert.DoesNotContain(lines, l => l.Contains("failed:known-state:elsewhere", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains("after the turn-in of minor-", StringComparison.Ordinal) && l.Contains(": the way home", StringComparison.Ordinal));
        Assert.Contains(steps, s => s.StartsWith("fetch:", StringComparison.Ordinal));
    }

    [Fact]
    public void An_ordered_fetch_whose_station_ended_done_in_the_frame_of_a_death_ends_done_by_the_stations_result()
    {
        var (w, autopilot, _) = Climber(fetched: (x, _) => x.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain at the stone!", 0, DeathNoticeSource.VictimNotification)));
        VillaRig.Lockpick(w); // no lockpick to buy: the fetch is the schedule's first step
        var order = Order("d1", VillaUntil.Step);
        Assert.Null(autopilot.AskOrder(order));
        Run(w, autopilot, a => order.Ended);
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Done, "villa:writ-fetch", false), (order.State, order.Outcome, order.Cut)); // the station said done=yes: the stone and its timer were got before the death
        Assert.Contains("done=yes", order.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_retry_after_a_death_in_the_step_runs_the_schedules_next_step_while_the_dead_step_is_set_aside_for_one_buff_cycle()
    {
        // The order follows the schedule, which skips a step set aside: inside the buff cycle after the death the retry runs the next due step, and the dead step is weighed again only once the cycle has passed.
        var (w, autopilot, _) = Climber();
        var inner = w.Factory.Script;
        w.Factory.Script = spec => spec.Kind == StationKinds.Villa
            ? new ScriptedRun(spec.Name, _ =>
            {
                w.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain at the villa step!", 0, DeathNoticeSource.VictimNotification));
                return null;
            }, () => string.Empty)
            : inner?.Invoke(spec);
        var order = Order("c1", VillaUntil.Step);
        Assert.Null(autopilot.AskOrder(order));
        Run(w, autopilot, a => order.Ended);
        var retry = autopilot.VillaVerdict("c1", new VillaAsk(VillaUntil.Step, false, null));
        var aside = Assert.Single(autopilot.SeatCarry.SetAside!);
        Stop(w, autopilot);

        Assert.Equal(("failed:villa:lockpick-buy:death", true), (order.Outcome, order.Cut));
        Assert.Equal((VillaOrderAnswer.Run, VillaStep.WritFetch), (retry.Answer, retry.Step));
        Assert.Equal((SetAsides.VillaKey(LockpickBuyStation.StationName), "failed:villa:lockpick-buy:death", 1), (aside.Key, aside.Stop, aside.Failures)); // the death took the running station (VillaStepLeft): a death's stop, which the vitae wait reads
        Assert.InRange(aside.SecondsLeft, 1, SetAsides.CycleSeconds); // set aside for one buff cycle, not the run
    }

    private static readonly EnchantmentDesc Vitae = new(666, 1, 666, 0, 666, 0, 1800.0, 0x50000001, 0f, 0f, 0.0, EnchantmentRules.Multiplicative, 0, 0.95f, 0, EnchantmentBucket.Vitae);

    /// <summary>
    /// A death takes the running lockpick buy, and vitae is still on her when its buff cycle has passed: the step is weighed again and waits for the vitae (the set-aside's check before, as a quest's death does), so an
    /// order asked then holds and the step is not walked into weaker than she was.
    /// </summary>
    [Fact]
    public void A_step_a_death_took_waits_for_her_vitae_once_its_buff_cycle_has_passed()
    {
        var (w, autopilot, steps) = Climber();
        var inner = w.Factory.Script;
        var died = false;
        w.Factory.Script = spec => spec.Kind == StationKinds.Villa && !died
            ? new ScriptedRun(spec.Name, _ =>
            {
                died = true;
                w.Trip.Vendor.H.R.Bus.Publish(new PlayerDied("You have been slain at the villa step!", 0, DeathNoticeSource.VictimNotification));
                return null;
            }, () => string.Empty)
            : inner?.Invoke(spec);
        var first = Order("v1", VillaUntil.Step);
        Assert.Null(autopilot.AskOrder(first));
        Run(w, autopilot, a => first.Ended);
        Assert.Equal("failed:villa:lockpick-buy:death", first.Outcome);

        var key = SetAsides.VillaKey(LockpickBuyStation.StationName);
        var back = $"autopilot set-aside: key={key}: one buff cycle";
        w.Trip.Vendor.State.Self.Qualities.Enchantments = [Vitae];
        w.Run(autopilot, a => a.StopName is not null || w.Lines.Any(l => l.StartsWith(back, StringComparison.Ordinal)), 80000);
        Assert.Null(autopilot.StopName);
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot set-aside: key={key}: check before: she died in it (failed:villa:lockpick-buy:death, failure 1 of this run) and her vitae is 5%", StringComparison.Ordinal));

        var second = Order("v2", VillaUntil.Step);
        Assert.Null(autopilot.AskOrder(second));
        w.Run(autopilot, a => second.Ended, 20000);
        Stop(w, autopilot);

        Assert.DoesNotContain(LockpickBuyStation.StationName, steps); // the dead step never ran again: the only lockpick buy was the one the death took, which the scripted stations never saw
        Assert.NotEqual("villa:" + LockpickBuyStation.StationName, second.Outcome);
    }

    /// <summary>
    /// A retrieve at home (docs/session.md section 117, "Retrieve and discard"): taken at the known state, the storage trip runs with the order's pieces as its <c>take</c> and stores nothing, the HUD says why with the count, and
    /// the check after reads her packs: the piece the trip put there is held (<see cref="ScenarioOrder.Took"/>), and the one its line names missing ends the order <c>not-in-chest</c>. It is no step of her villa track.
    /// </summary>
    [Fact]
    public void A_retrieve_takes_its_pieces_on_a_storage_trip_and_its_check_after_reads_her_packs()
    {
        const uint ring = 0x80003001, sword = 0x80003002;
        PlainNow? during = null;
        AutopilotScenario? running = null;
        var (w, autopilot, steps) = Climber(
            end: _ => (ScenarioStatus.Succeeded, $"house=1423 asked=0 moved=0 refused=0 left=0 taken=1 take_refused=0 chests=2 ok=yes reason=fetched take=2 took=1 take_missing={sword:X8} take_no_room=- take_failed=-"),
            work: (x, _) =>
            {
                x.Trip.Vendor.Own(ring, "Ring", 0x08, 3300); // what the trip's take-back puts in her pack
                during = running!.Plain;
            });
        running = autopilot;
        VillaRig.OwnedNothingDue(w);
        VillaChestMemory.For(w.Trip.Vendor.State).Saw(VillaFacts.Block1401.Houses[0].Chests[0].Guid, [new ChestThing(ring, 3_000_000, "Ring", 1), new ChestThing(sword, 3_000_001, "Sword", 1)]);
        var order = new ScenarioOrder("r1", ScenarioOrderKind.Retrieve) { Storage = new StorageAsk([ring, sword], Discard: false) };
        Assert.Null(autopilot.AskOrder(order));
        w.Run(autopilot, a => order.Ended, 20000);
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Failed, "not-in-chest", "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.Equal("check after: 1 of 2 piece(s) in her packs ('Ring' 0x80003001); not taken: 0x80003002 not-in-chest", order.Detail);
        Assert.Equal([(ring, "Ring")], order.Took);
        var spec = w.Factory.Made.Single(s => s.Kind == StationKinds.Villa);
        Assert.Equal(("80003001,80003002", string.Empty), (spec.Arguments[VillaStations.TakeArgument], spec.Arguments[VillaStations.ItemsArgument])); // it takes, and stores nothing
        Assert.Equal([StorageTripStation.StationName], steps);
        Assert.Equal(0, autopilot.VillaSteps); // no step of her villa track
        Assert.Equal(new PlainNow("Taking pieces out of the villa's chests.", "You asked for 2 pieces back.", "Went to the villa: you asked for 2 pieces back."), during);
    }

    [Fact]
    public void A_discard_ends_held_to_discard_when_every_piece_is_in_her_packs_and_one_no_chest_lists_is_refused_at_its_ask()
    {
        const uint ring = 0x80003001;
        var (w, autopilot, steps) = Climber(
            end: _ => (ScenarioStatus.Succeeded, "ok=yes reason=fetched take=1 took=1 take_missing=- take_no_room=- take_failed=-"),
            work: (x, _) => x.Trip.Vendor.Own(ring, "Ring", 0x08, 3300));
        VillaRig.OwnedNothingDue(w);
        VillaChestMemory.For(w.Trip.Vendor.State).Saw(VillaFacts.Block1401.Houses[0].Chests[0].Guid, [new ChestThing(ring, 3_000_000, "Ring", 1)]);
        var order = new ScenarioOrder("d1", ScenarioOrderKind.Discard) { Storage = new StorageAsk([ring], Discard: true) };
        w.Run(autopilot, a => a.State == AutopilotState.KnownState && a.TripsMade >= 1, 20000);
        Assert.Equal("not-in-storage", autopilot.AskOrder(new ScenarioOrder("d2", ScenarioOrderKind.Discard) { Storage = new StorageAsk([0x80009999], Discard: true) })); // read now: refused at the ask
        Assert.Null(autopilot.AskOrder(order));
        w.Run(autopilot, a => order.Ended, 20000);
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Done, "held-to-discard"), (order.State, order.Outcome));
        Assert.Equal([(ring, "Ring")], order.Took);
        Assert.Equal([StorageTripStation.StationName], steps);
    }
    /// <summary>
    /// A discard of pieces she carries (docs/session.md section 117, "Retrieve and discard"): no villa is read; it is taken at the first known state where she stands, a worn ring comes off first, each piece is appraised
    /// (an attuned piece cannot be dropped), dropped, and read gone from her packs; the order ends <c>dropped</c>, and the story names the drop. No storage trip runs.
    /// </summary>
    [Fact]
    public void A_discard_of_pieces_she_carries_drops_each_where_she_stands_a_worn_one_taken_off_first()
    {
        const uint staff = 0x80003011, ring = 0x80003012;
        var (w, autopilot, steps) = Climber();
        w.Trip.Shops.AnswersIdentify = true;
        Run(w, autopilot, a => a.State == AutopilotState.KnownState && a.TripsMade >= 1);
        w.Trip.Vendor.Own(staff, "Gnarled Staff", 0x8000, 100);
        w.Trip.Vendor.Own(ring, "Iron Ring", 0x08, 300);
        w.Trip.Vendor.R.Server((p, q) => AceM3Writers.WieldObject(p, q, ring, (int)EquipMask.FingerWearLeft));
        w.Trip.Vendor.Tick();
        Assert.True(w.Trip.Vendor.State.Self.Inventory.TryGetEquipped(ring, out _));

        var order = new ScenarioOrder("c1", ScenarioOrderKind.Discard) { Storage = new StorageAsk([staff, ring], Discard: true) };
        Assert.Null(autopilot.AskOrder(order));
        var net = w.Trip.Vendor.H.Net;
        var offAnswered = false;
        w.Run(autopilot, a => order.Ended, 2000, _ =>
        {
            if (!offAnswered && net.Of(FakeSendKind.PutItemInContainer).Exists(s => s.Guid == ring))
            {
                offAnswered = true;
                w.Trip.Vendor.Put(ring); // ACE answers the unwield with the ring in her main pack
            }
        });
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Done, StorageOrderRule.Dropped, "known-state"), (order.State, order.Outcome, order.TakenAt));
        Assert.Equal("check after: 2 of 2 piece(s) she carried gone from her packs: 'Gnarled Staff' 0x80003011, 'Iron Ring' 0x80003012", order.Detail);
        Assert.Equal([(staff, "Gnarled Staff"), (ring, "Iron Ring")], order.Dropped);
        Assert.False(w.Trip.Vendor.State.Self.Inventory.Contains(staff) || w.Trip.Vendor.State.Self.Inventory.Contains(ring));
        Assert.True(offAnswered); // the worn ring came off before its drop
        Assert.Equal(2, net.Of(FakeSendKind.DropItem).Count(s => s.Guid is staff or ring));
        Assert.Contains(w.Lines, l => l.Contains("drop: 'Iron Ring' 0x80003012 is worn: it comes off first", StringComparison.Ordinal));
        Assert.Contains("Dropped 2 pieces: you asked her to discard them.", Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text));
        Assert.Empty(steps); // no villa station
    }

    /// <summary>
    /// A carried discard's refusals and failed end: a pinned piece is refused at its ask, naming the unpin; one she does not hold with no villa is <c>not-held</c>; and a piece whose appraisal never comes is not dropped
    /// (attunement is unread), so the order fails by that piece's token, the other piece still dropped.
    /// </summary>
    [Fact]
    public void A_carried_discard_refuses_a_pinned_piece_and_one_not_held_and_fails_by_name_when_a_piece_is_not_dropped()
    {
        const uint staff = 0x80003021, wand = 0x80003022, pinned = 0x80003023;
        var (w, autopilot, _) = Climber();
        Run(w, autopilot, a => a.State == AutopilotState.KnownState && a.TripsMade >= 1);
        w.Trip.Vendor.Own(staff, "Gnarled Staff", 0x8000, 100);
        w.Trip.Vendor.Own(wand, "Ivory Wand", 0x8000, 100);
        w.Trip.Vendor.Own(pinned, "Amuli Coat", 0x02, 500);
        Lifestone.Client.Session.Quartermaster.Wardrobe.For(w.Trip.Vendor.State).StatePins(new HashSet<uint> { pinned }, revision: 1);
        VillaRig.NoHouse(w);
        w.Trip.Vendor.Tick();

        Assert.Equal(StorageOrderRule.Pinned, autopilot.AskOrder(new ScenarioOrder("p1", ScenarioOrderKind.Discard) { Storage = new StorageAsk([staff, pinned], Discard: true) }));
        Assert.Equal(StorageOrderRule.NotHeld, autopilot.AskOrder(new ScenarioOrder("n1", ScenarioOrderKind.Discard) { Storage = new StorageAsk([staff, 0x80009999], Discard: true) }));

        // the staff's appraisal comes; the wand's never does
        var net = w.Trip.Vendor.H.Net;
        var appraised = false;
        var order = new ScenarioOrder("f1", ScenarioOrderKind.Discard) { Storage = new StorageAsk([wand, staff], Discard: true) };
        Assert.Null(autopilot.AskOrder(order));
        w.Run(autopilot, a => order.Ended, 2000, _ =>
        {
            if (!appraised && net.Of(FakeSendKind.Identify).Exists(s => s.Guid == staff))
            {
                appraised = true;
                w.Trip.Vendor.R.Server((p, q) => AceVendorWriters.IdentifyResponse(p, q, staff, new AceAppraisal { Success = true }));
            }
        });
        Stop(w, autopilot);

        Assert.Equal((ScenarioOrderState.Failed, StorageOrderRule.Unappraised), (order.State, order.Outcome));
        Assert.Equal("check after: 1 of 2 piece(s) she carried gone from her packs ('Gnarled Staff' 0x80003021); not dropped: 0x80003022 unappraised", order.Detail);
        Assert.Equal([(wand, "Ivory Wand")], order.Took); // still hers: the runner's end puts it on the discard list for the next town trip
        Assert.True(w.Trip.Vendor.State.Self.Inventory.Contains(wand));
        Assert.Contains("Dropped Gnarled Staff: you asked her to discard it.", Enumerable.Range(0, autopilot.Story.Count).Select(i => autopilot.Story.Back(i).Text));
    }
}

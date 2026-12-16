using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Housing;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The runner's side of a villa order (docs/instructions.md section 3, the villa row): the check before it reads the scenario's verdict every frame (a hold by name with the schedule's words, a refusal, a pass), the dedupe by its
/// end, the purchase refused for every model role and passed for a person, the order it asks, the put-back after a step of <c>owned</c> with no cut counted, and the re-ask of a replaced run with its ask. Over a scenario of the
/// climber's scripted world stepped to its first known state at home after the start's trip, under a dial the test sets (<see cref="LeaseDial"/>); the scenario's take is written on the order by hand, as the take writes it.
/// </summary>
public sealed partial class AutopilotHostTests
{
    /// <summary>The climber at home stepped to the known state after the run's first trip (her own villa track read nothing: the house status is unread), then <paramref name="world"/>'s own setting; the dial over it.</summary>
    private (ApWorld World, LeaseDial Dial) VillaDial(Action<ApWorld>? world = null, AutopilotOptions? options = null)
    {
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, prepare: x => x.Trip.Vendor.StandAt(x.Ground.Home.LifestoneCell, x.Ground.Home.LifestonePoint), options: options);
        autopilot.TrophyQuests = [];
        autopilot.VillaFromLevelForTest = 0; // the rig's level is under the villa's start
        w.Run(autopilot, a => a.TripsMade >= 1 && a.State == AutopilotState.KnownState, 20000);
        Assert.Equal((AutopilotState.KnownState, 1), (autopilot.State, autopilot.TripsMade));
        world?.Invoke(w);
        return (w, new LeaseDial(autopilot, (options ?? new AutopilotOptions()).Leases));
    }

    private static CommandEntry Villa(CommandRunner runner, string id, string line, string by = "director") => runner.Submit(line, "desk", id, by: by, kind: "villa");

    [Fact]
    public void A_villa_order_is_held_by_the_schedules_token_with_its_words_and_asked_once_the_schedule_names_a_step()
    {
        var (w, dial) = VillaDial();
        var runner = LeaseRunner(dial, w.Context().Log);
        var entry = Villa(runner, "v1", "villa step");
        Assert.Equal((CommandEntryState.Queued, "held:villa-pace:status-unread"), (entry.State, entry.Name)); // held, not refused: it waits for the server's answer
        Assert.Contains("the house status is unread", entry.Detail, StringComparison.Ordinal);
        Assert.Single(w.Lines, l => l.StartsWith("villa: order v1: hold status-unread: ", StringComparison.Ordinal));

        var version = entry.Version;
        runner.Tick();
        Assert.Equal(version, entry.Version); // read again each frame, written only on a change
        Assert.Single(w.Lines, l => l.StartsWith("villa: order v1: hold status-unread: ", StringComparison.Ordinal));

        VillaRig.NoHouse(w);
        runner.Tick();
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (entry.State, entry.Name)); // the schedule names its first step: asked of the run
        Assert.Equal(new VillaAsk(VillaUntil.Step, false, dial.Utc), entry.Order!.Villa); // a model's, since it was accepted
        Assert.Equal((ScenarioOrderKind.Villa, "villa"), (entry.Order.Kind, entry.Order.KindToken));
        Assert.Single(w.Lines, l => l.StartsWith("villa: order v1: run lockpick-buy: ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_villa_order_with_nothing_due_names_each_weighed_step_in_its_hold()
    {
        var (w, dial) = VillaDial(x =>
        {
            VillaRig.Writs(x, VillaFacts.RentWrits); // a period's writs held: no stone to fetch
            VillaRig.Owned(x, x.Trip.Vendor.H.R.Clock.Time.GetUtcNow());
        });
        var runner = LeaseRunner(dial, w.Context().Log);
        var step = Villa(runner, "v1", "villa");
        Assert.Equal((CommandEntryState.Queued, "held:villa-pace:nothing-due"), (step.State, step.Name)); // a house owned is no end of a step order: rent and storage are its steps when due
        Assert.StartsWith("no villa step is due now: the writ pace ", step.Detail, StringComparison.Ordinal);
        Assert.Contains("villa-rent: ", step.Detail, StringComparison.Ordinal);
        Assert.Contains("villa-purchase: owns-house (", step.Detail, StringComparison.Ordinal);

        var owned = Villa(runner, "v2", "villa owned");
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (owned.State, owned.Name)); // a done passes to the take, and the hold ahead of it does not block the queue
        Assert.Single(w.Lines, l => l == "villa: order v2: done already: the account owns a house");
        Assert.Equal((CommandEntryState.Queued, "held:villa-pace:nothing-due"), (step.State, step.Name));
    }

    [Fact]
    public void The_same_end_is_asked_once_and_the_two_ends_are_two_orders()
    {
        var (w, dial) = VillaDial();
        var runner = LeaseRunner(dial, w.Context().Log);
        var first = Villa(runner, "v1", "villa");
        Assert.Equal("villa|step", first.Intent);
        var again = Villa(runner, "v2", "villa step");
        Assert.Equal((CommandEntryState.Refused, "same-intent:v1"), (again.State, again.Name));
        var owned = Villa(runner, "v3", "villa owned");
        Assert.Equal(("villa|owned", false), (owned.Intent, owned.Final));
        Assert.Equal("same-intent:v3", Villa(runner, "v4", "villa OWNED").Name);
    }

    [Theory]
    [InlineData("director")]
    [InlineData("owner")]
    public void At_the_purchase_every_model_role_is_refused_by_name_and_a_persons_line_is_asked(string by)
    {
        var (w, dial) = VillaDial(x =>
        {
            VillaRig.PriceHeld(x);
            VillaRig.NoHouse(x);
        });
        var runner = LeaseRunner(dial, w.Context().Log);
        var model = Villa(runner, "m1", "villa step", by);
        Assert.Equal((CommandEntryState.Refused, "not-built"), (model.State, model.Name));
        Assert.Equal(VillaOrderRule.PurchaseDetail, model.Detail);
        Assert.Null(model.Order); // nothing was asked of the run
        Assert.Single(w.Lines, l => l.StartsWith("villa: order m1: TODO(m7-villa-purchase-decision): ", StringComparison.Ordinal));
        Assert.Equal((CommandEntryState.Refused, "not-built"), (Villa(runner, "m2", "villa owned", by).State, Villa(runner, "m3", "villa owned", by).Name));

        var person = runner.Submit("/villa", "chat", person: true);
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (person.State, person.Name)); // a person's line passes to the take, which runs the purchase
        Assert.Equal(new VillaAsk(VillaUntil.Step, true, dial.Utc), person.Order!.Villa);
    }

    [Fact]
    public void A_villa_walk_is_refused_by_default_and_with_the_test_option_is_asked_walk_only_whatever_the_villa_switch()
    {
        var (w, dial) = VillaDial(x => VillaRig.PriceHeld(x)); // the price held: the purchase's step is what a schedule read would name
        var off = Villa(LeaseRunner(dial, w.Context().Log), "w1", "villa walk");
        Assert.Equal((CommandEntryState.Refused, VillaOrderRule.WalkOnlyOff), (off.State, off.Name));
        Assert.Null(off.Order);

        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Villa = false, VillaWalkOnly = true }; // the villa track off, as on a test character's run
        var (w2, dial2) = VillaDial(options: options);
        var on = Villa(LeaseRunner(dial2, w2.Context().Log), "w2", "villa walk");
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (on.State, on.Name));
        Assert.Equal(new VillaAsk(VillaUntil.Walk, false, dial2.Utc), on.Order!.Villa);
        Assert.Single(w2.Lines, l => l.StartsWith("villa: order w2: run walk-only: ", StringComparison.Ordinal));
    }

    [Fact]
    public void The_switch_off_and_another_job_refuse_a_villa_order_by_name_before_it_is_asked()
    {
        var (w, dial) = VillaDial(options: new AutopilotOptions { Job = AutopilotJob.LevelUp, TripAfterKills = 1, Villa = false });
        var runner = LeaseRunner(dial, w.Context().Log);
        var off = Villa(runner, "v1", "villa");
        Assert.Equal((CommandEntryState.Refused, "villa-off", "the villa schedule is off (--autopilot-villa=off)"), (off.State, off.Name, off.Detail));

        var denDial = new LeaseDial(w.Autopilot(new AutopilotOptions { Job = AutopilotJob.Den }), new AutopilotOptions().Leases);
        var other = Villa(LeaseRunner(denDial, w.Context().Log), "v2", "villa owned");
        Assert.Equal((CommandEntryState.Refused, "not-level-up"), (other.State, other.Name));
        Assert.StartsWith("the villa schedule runs only under --autopilot-job=level-up (the job is den", other.Detail, StringComparison.Ordinal);

        dial.Scenario = null;
        var none = Villa(LeaseRunner(dial, w.Context().Log), "v3", "villa");
        Assert.Equal((CommandEntryState.Queued, "held:not-running"), (none.State, none.Name)); // no run in hand: it waits for one
    }

    [Fact]
    public void A_step_of_owned_goes_back_to_the_head_of_the_queue_with_no_cut_and_is_asked_again()
    {
        var (w, dial) = VillaDial(VillaRig.NoHouse);
        var runner = LeaseRunner(dial, w.Context().Log);
        var entry = Villa(runner, "v1", "villa owned");
        var behind = runner.Submit("trip", "desk", "t1", by: "director", kind: "trip");
        var first = entry.Order!;
        Assert.Equal((CommandEntryState.Waiting, 1), (entry.State, entry.Attempts));

        (first.State, first.Outcome, first.Detail, first.Again) = (ScenarioOrderState.Done, "villa:lockpick-buy", "check after: villa: ended step=lockpick-buy ok=yes reason=bought", true); // the take's end of one step
        runner.Tick();

        Assert.Equal(0, entry.Cuts); // a step of owned is no cut
        Assert.False(entry.Final);
        Assert.NotSame(first, entry.Order); // asked again: a new order for the next step
        Assert.Equal((CommandEntryState.Waiting, 2), (entry.State, entry.Attempts));
        Assert.Equal(new VillaAsk(VillaUntil.Owned, false, dial.Utc), entry.Order!.Villa);
        Assert.Equal(CommandEntryState.Queued, behind.State); // it went back to the head, ahead of the trip
        Assert.Contains(w.Lines, l => l.Contains($"order {entry.Label}: queued: villa:lockpick-buy: check after: villa: ended step=lockpick-buy ok=yes reason=bought: it goes back to the head of the queue and is read again", StringComparison.Ordinal));

        var second = entry.Order;
        (second.State, second.Outcome, second.Detail, second.Again) = (ScenarioOrderState.Done, "villa-pace:nothing-due", "check before at home: no villa step is due now", true); // the take held it
        runner.Tick();
        Assert.Equal(0, entry.Cuts);
        Assert.False(entry.Final);

        (entry.Order!.State, entry.Order.Outcome, entry.Order.Detail) = (ScenarioOrderState.Done, "already", "check before at home: the account owns a house"); // the take's done
        runner.Tick();
        Assert.Equal((CommandEntryState.Done, "already", 0), (entry.State, entry.Name, entry.Cuts));
    }

    [Fact]
    public void A_waiting_villa_order_is_asked_of_a_replaced_run_with_its_ask()
    {
        var (w, dial) = VillaDial(VillaRig.NoHouse);
        var runner = LeaseRunner(dial, w.Context().Log);
        var entry = Villa(runner, "v1", "villa owned");
        var asked = entry.Order!;
        Assert.Equal(ScenarioOrderState.Waiting, asked.State);

        var (_, fresh) = TrophyQuestTests.MakeClimber(output, tusk: false, prepare: x => x.Trip.Vendor.StandAt(x.Ground.Home.LifestoneCell, x.Ground.Home.LifestonePoint));
        dial.Scenario = fresh; // the run replaced, the order never taken
        runner.Tick();

        Assert.Equal((CommandEntryState.Waiting, 0), (entry.State, entry.Cuts));
        Assert.NotSame(asked, entry.Order);
        Assert.Same(asked.Villa, entry.Order!.Villa); // the ask goes with the order (else the fresh run refuses no-villa)
        Assert.Same(entry.Order, fresh.Order);
        Assert.Contains(w.Lines, l => l.Contains("(v1): the run was replaced", StringComparison.Ordinal));
    }

    [Fact]
    public void A_waiting_villa_order_the_replaced_runs_fresh_run_refuses_at_the_purchase_names_the_purchases_todo()
    {
        var (w, dial) = VillaDial(VillaRig.NoHouse);
        var runner = LeaseRunner(dial, w.Context().Log);
        var entry = Villa(runner, "v1", "villa owned");
        Assert.Equal(CommandEntryState.Waiting, entry.State); // the lockpick's buy is its next step

        var (_, fresh) = VillaDial(x =>
        {
            VillaRig.PriceHeld(x);
            VillaRig.NoHouse(x);
        });
        dial.Scenario = fresh.Scenario; // the run replaced before the take, and the price held under the fresh one: its next step is the purchase
        runner.Tick();

        Assert.Equal((CommandEntryState.Failed, "not-built"), (entry.State, entry.Name));
        Assert.Contains("the fresh run refused the order", entry.Detail, StringComparison.Ordinal);
        Assert.Contains(VillaOrderRule.PurchaseDetail, entry.Detail, StringComparison.Ordinal);
    }
}

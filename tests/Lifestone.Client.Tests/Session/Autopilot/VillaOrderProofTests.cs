using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.LeaseLadderTests;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The villa order end to end over the climb (docs/instructions.md section 3, the villa row): the real runner over the real dial (<see cref="LeaseOrderRig"/>), the scenario's take at home, its villa stations scripted
/// (<see cref="VillaRig"/>). A house owned is done at the take for <c>owned</c> and holds a <c>step</c> with nothing due; at the purchase a model's order is refused by name after the steps it ran and a person's line buys; a
/// restart over one order book brings a held item and a taken one back through the book; a person's stop and the kill switch end it. Every count, wcid and level is <see cref="VillaFacts"/>'s, <see cref="WritFacts"/>'s or the trade
/// notes'; every ground and level of the climb is a test argument over the scripted world.
/// </summary>
public sealed class VillaOrderProofTests(ITestOutputHelper output)
{
    private const long Boot = 1_764_000_000_000; // the book's boot stamp: a placeholder

    private static OrderBookBinding Book(AutopilotMoveOnLoopTests.Climb c, MemoryCheckpointStore store, long boot = Boot) => new(store, c.World.Trip.View.State.Self.Name!, boot);

    private static OrderBookData Stored(AutopilotMoveOnLoopTests.Climb c, MemoryCheckpointStore store) =>
        OrderBookData.Parse(store.Json ?? throw new InvalidOperationException("no book was written"), c.World.Trip.View.State.Self.Name!, out var why) ?? throw new InvalidOperationException("the stored book does not read: " + why);

    /// <summary>The stored book's one item, or null while none is written.</summary>
    private static OrderBookItem? StoredItem(AutopilotMoveOnLoopTests.Climb c, MemoryCheckpointStore store) => store.Json is null ? null : Stored(c, store).Items is [var one] ? one : null;

    /// <summary>A villa item as the desk submits a model's, by <paramref name="by"/>.</summary>
    private static CommandEntry Villa(CommandRunner runner, string id, string until, string by = "director") => runner.Submit("villa " + until, "desk", id, by: by, kind: "villa");

    /// <summary>
    /// The climb at her own rung (<see cref="LeaseLadderTests.Climb"/>), its villa stations scripted into <paramref name="steps"/> (each ends by <paramref name="end"/>, <paramref name="work"/> at its first frame), <paramref name="world"/>
    /// set before the press; pressed, and fighting on the Abode with the runner ticked each frame.
    /// </summary>
    private (AutopilotMoveOnLoopTests.Climb Climb, CommandRunner Runner) Climber(List<string> steps, Action<AutopilotRig.ApWorld>? world = null, MemoryCheckpointStore? store = null, long boot = Boot, Func<string, (ScenarioStatus? Status, string Line)>? end = null, Action<string>? work = null, bool press = true)
    {
        var c = Climb(output);
        VillaRig.Stations(c.World, steps, end, work);
        world?.Invoke(c.World);
        var runner = LeaseOrderRig.Orders(c, store is null ? null : Book(c, store, boot));
        if (press)
        {
            c.Press();
            c.Run(x => x.FightsOn(Abode), each: _ => runner.Tick());
            Assert.True(c.FightsOn(Abode), "she never fought on her own rung's ground");
        }

        return (c, runner);
    }

    /// <summary>A station that never ends by itself: it is in flight until a cut, a stop or a restart takes it.</summary>
    private static (ScenarioStatus? Status, string Line) InFlight(string step) => (null, "ok=no reason=in-flight");

    // ------------------------------------------------------------------------------------------------ (c) a house owned

    [Fact]
    public void With_a_house_owned_an_owned_order_ends_done_already_at_its_take_and_a_step_order_with_nothing_due_holds()
    {
        var steps = new List<string>();
        var (c, runner) = Climber(steps, VillaRig.OwnedNothingDue);
        var step = Villa(runner, "s1", "step");
        var owned = Villa(runner, "o1", "owned");
        c.Run(x => owned.Final, frames: 8000, each: _ => runner.Tick());
        c.Print();

        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName), (owned.State, owned.Name));
        Assert.Equal("check before at home: the account owns a house", owned.Detail);
        Assert.Equal(("known-state", true), (owned.Order!.TakenAt, owned.Order.WentHome)); // read again at its take, at home
        Assert.Equal((CommandEntryState.Queued, "held:" + VillaOrderRule.PacePrefix + VillaOrderRule.NothingDue), (step.State, step.Name)); // a house owned ends no step order: rent and storage are its steps when due
        Assert.StartsWith("no villa step is due now: ", step.Detail, StringComparison.Ordinal);
        Assert.Empty(steps); // no villa station was made
    }

    // ------------------------------------------------------------------------------------------------ (d) the purchase

    [Fact]
    public void An_owned_order_runs_the_steps_before_the_purchase_one_take_each_and_is_refused_not_built_at_the_purchase_and_a_persons_villa_buys()
    {
        var steps = new List<string>();
        AutopilotMoveOnLoopTests.Climb? climb = null;
        var (c, runner) = Climber(steps, work: step =>
        {
            if (step == LockpickBuyStation.StationName)
            {
                VillaRig.Lockpick(climb!.World); // the Merchant's counter: the lockpick in her pack
            }
        });
        climb = c;
        VillaRig.PriceHeld(c.World, lockpick: false); // the notes and the writs; no lockpick yet: its buy is the next step, the purchase the one after
        VillaRig.NoHouse(c.World);
        Assert.Equal(VillaSchedule.FromLevel, c.World.Trip.View.State.Self.Qualities.Level); // the level PriceHeld stands at

        var model = Villa(runner, "m1", "owned");
        c.Run(x => model.Final, frames: 8000, each: _ => runner.Tick());
        c.Print();

        Assert.Equal([LockpickBuyStation.StationName], steps); // one step under the order, and never the purchase
        Assert.Equal((CommandEntryState.Refused, VillaOrderRule.PurchaseToken, 0), (model.State, model.Name, model.Cuts)); // refused by name once the purchase is next
        Assert.StartsWith($"TODO({VillaOrderRule.PurchaseTodo}): ", model.Detail, StringComparison.Ordinal);
        Assert.EndsWith("; the order ran before it: " + LockpickBuyStation.StationName, model.Detail, StringComparison.Ordinal);
        Assert.Single(c.Lines, l => l.StartsWith($"villa: order m1: TODO({VillaOrderRule.PurchaseTodo}): ", StringComparison.Ordinal)); // the loud stub's warning
        Assert.Contains(c.Lines, l => l.Contains("villa:lockpick-buy: check after: villa: ended step=lockpick-buy ok=yes reason=bought: it goes back to the head of the queue and is read again", StringComparison.Ordinal)); // the step's end, then asked again
        Assert.Equal(0, c.World.Trip.Vendor.Sent(FakeSendKind.BuyHouse));

        // a person's /villa in the same world: the purchase is theirs to run, and the scripted purchase station is begun
        var person = runner.Submit("/villa", "chat", person: true);
        c.Run(x => person.Final, frames: 8000, each: _ => runner.Tick());
        c.Print();
        Assert.Equal((CommandEntryState.Done, VillaOrderRule.DonePrefix + VillaPurchaseStation.StationName), (person.State, person.Name));
        Assert.Equal([LockpickBuyStation.StationName, VillaPurchaseStation.StationName], steps);
    }

    // ------------------------------------------------------------------------------------------------ (e) a restart through the book

    [Fact]
    public void A_held_villa_item_comes_back_held_resume_with_no_cut_then_its_hold_by_name_after_her_start_checks()
    {
        var store = new MemoryCheckpointStore();
        var steps = new List<string>();
        var (first, runner) = Climber(steps, VillaRig.OwnedNothingDue, store);
        var entry = Villa(runner, "v1", "step");
        const string Held = "held:" + VillaOrderRule.PacePrefix + VillaOrderRule.NothingDue;
        first.Run(x => StoredItem(x, store) is { Name: Held }, frames: 400, each: _ => runner.Tick());
        Assert.Equal((CommandEntryState.Queued, Held), (StoredItem(first, store)!.State, StoredItem(first, store)!.Name));

        // the second process over the same book: the first is never stepped again
        var (second, again) = Climber(steps, VillaRig.OwnedNothingDue, store, Boot + 1, press: false);
        var back = Assert.Single(again.Queued);
        Assert.Equal(("v1", CommandEntryState.Queued, "held:resume", 0), (back.Id, back.State, back.Name, back.Cuts)); // a held item was never taken: no cut

        second.Press();
        var held = false;
        second.Run(x => x.FightsOn(Abode) && back.Name == Held, frames: 8000, each: x =>
        {
            again.Tick();
            held |= x.Logic.Scenario is { AuditDone: false } && back.Name == "held:resume";
        });
        second.Print();

        Assert.True(held, "the item was not held for her start checks");
        Assert.Equal((CommandEntryState.Queued, Held, 0), (back.State, back.Name, back.Cuts)); // read again from the world: its hold by name
        Assert.Empty(steps);
    }

    [Fact]
    public void A_taken_owned_order_comes_back_cut_once_and_reads_the_world_first_a_house_owned_by_then_ends_it_done_already()
    {
        var store = new MemoryCheckpointStore();
        var steps = new List<string>();
        var (first, runner) = Climber(steps, w => { VillaRig.StonesHeld(w); VillaRig.NoHouse(w); }, store, end: InFlight);
        var entry = Villa(runner, "v1", "owned");
        first.Run(x => steps.Count == 1 && StoredItem(x, store) is { State: CommandEntryState.Running }, frames: 8000, each: _ => runner.Tick());
        Assert.Equal([WritHandInStation.StationName], steps); // its step in flight when the process dies

        // the second process: the house became hers meanwhile (the server says so)
        var later = new List<string>();
        var (second, again) = Climber(later, w => VillaRig.Owned(w, w.Trip.Vendor.H.R.Clock.Time.GetUtcNow()), store, Boot + 1, press: false);
        var back = Assert.Single(again.Queued);
        Assert.Equal(("v1", "held:resume", 1), (back.Id, back.Name, back.Cuts)); // a restart while taken is one cut

        second.Press();
        second.Run(x => back.Final, frames: 8000, each: _ => again.Tick());
        second.Print();

        Assert.Equal((CommandEntryState.Done, CommandRunner.AlreadyName, 1), (back.State, back.Name, back.Cuts));
        Assert.Equal("read first: the account owns a house", back.Detail); // the world read first at its take, before any ask
        Assert.Empty(later); // no villa station in the second process
        Assert.Empty(Stored(second, store).Items);
    }

    [Fact]
    public void A_taken_step_order_is_asked_once_more_after_a_restart_and_a_second_restart_while_taken_fails_it_cut_again()
    {
        var store = new MemoryCheckpointStore();
        var steps = new List<string>();
        Action<AutopilotRig.ApWorld> world = w => { VillaRig.StonesHeld(w); VillaRig.NoHouse(w); };
        var (first, runner) = Climber(steps, world, store, end: InFlight);
        Villa(runner, "v1", "step");
        first.Run(x => steps.Count == 1 && StoredItem(x, store) is { State: CommandEntryState.Running }, frames: 8000, each: _ => runner.Tick());

        // the second process: not already true (no house, no step of hers since), so it is asked once more and its step runs again, still in flight
        var (second, again) = Climber(steps, world, store, Boot + 1, end: InFlight, press: false);
        var back = Assert.Single(again.Queued);
        Assert.Equal(("held:resume", 1), (back.Name, back.Cuts));
        second.Press();
        second.Run(x => steps.Count == 2 && StoredItem(x, store) is { State: CommandEntryState.Running }, frames: 8000, each: _ => again.Tick());
        Assert.Equal([WritHandInStation.StationName, WritHandInStation.StationName], steps);
        Assert.Contains(second.Lines, l => l.Contains("(v1): read first at its take: its goal is not already true (cuts 1, ", StringComparison.Ordinal));

        // the third process: a second cut while taken is past its one retry
        var (third, last) = Climber(steps, world, store, Boot + 2, end: InFlight, press: false);
        var end = Assert.Single(last.Queued);
        Assert.Equal(2, end.Cuts);
        third.Press();
        third.Run(x => end.Final, frames: 8000, each: _ => last.Tick());
        third.Print();

        Assert.Equal((CommandEntryState.Failed, "villa" + CommandRunner.CutAgainSuffix), (end.State, end.Name));
        Assert.Equal(2, steps.Count); // not taken a third time
        Assert.Empty(Stored(third, store).Items);
    }

    // ------------------------------------------------------------------------------------------------ (f) a person's stop and the kill switch

    [Theory]
    [InlineData(false, false, "person-stopped")]
    [InlineData(false, true, "kill-switch")]
    [InlineData(true, false, "person-stopped")]
    [InlineData(true, true, "kill-switch")]
    public void A_persons_stop_and_the_kill_switch_end_a_villa_item_held_or_taken_save_the_empty_book_at_once_and_begin_no_villa_station_after(bool taken, bool kill, string name)
    {
        var store = new MemoryCheckpointStore();
        var steps = new List<string>();
        Action<AutopilotRig.ApWorld> world = taken ? w => { VillaRig.StonesHeld(w); VillaRig.NoHouse(w); } : VillaRig.OwnedNothingDue;
        var (c, runner) = Climber(steps, world, store, end: InFlight);
        var entry = Villa(runner, "v1", "step");
        c.Run(x => taken ? steps.Count == 1 && StoredItem(x, store) is { State: CommandEntryState.Running } : StoredItem(x, store) is { State: CommandEntryState.Queued, Name: not "queued" }, frames: 8000, each: _ => runner.Tick());
        Assert.Equal(taken ? CommandEntryState.Running : CommandEntryState.Queued, entry.State);
        Assert.Equal(taken ? 1 : 0, steps.Count);

        var view = c.World.Trip.View;
        if (kill)
        {
            view.Actions.KillSwitch = true;
            runner.Tick();
        }
        else
        {
            runner.Submit("/stop", "chat", person: true);
        }

        // held: nothing began, so it is cancelled; taken: its station was in flight and what it did is not read back, so it ends failed by the stop's name (the runner's road for every taken station)
        Assert.Equal((taken ? CommandEntryState.Failed : CommandEntryState.Cancelled, name), (entry.State, entry.Name));
        Assert.Empty(Stored(c, store).Items); // saved at once: a crash after the stop never resumes it
        c.Run(frames: 400, each: _ => runner.Tick());
        c.Print();
        Assert.Equal(taken ? 1 : 0, steps.Count); // no villa station begun after; the one in flight was not run again
        Assert.NotEqual(AutopilotMode.Running, c.Logic.Mode);
        view.Actions.KillSwitch = false;
    }

    // ------------------------------------------------------------------------------------------------ the HUD over her own villa step

    [Fact]
    public void Her_own_villa_step_at_a_trips_end_is_named_on_the_hud_with_its_own_why()
    {
        var steps = new List<string>();
        PlainNow? during = null;
        var timers = new QuestTimers("villa-proof");
        var (w, autopilot) = TrophyQuestTests.MakeClimber(output, tusk: false, timers: timers, prepare: x => x.Trip.Vendor.StandAt(x.Ground.Home.LifestoneCell, x.Ground.Home.LifestonePoint));
        autopilot.TrophyQuests = [];
        autopilot.VillaFromLevelForTest = 0; // the rig's level is under the villa's start
        VillaRig.Stations(w, steps, work: _ => during = autopilot.Plain);
        VillaRig.NoHouse(w);
        w.Run(autopilot, a => steps.Count > 0, 20000);
        autopilot.RequestStop("test");
        w.Run(autopilot, null, 20000);

        Assert.Equal(LockpickBuyStation.StationName, steps[0]); // her own track's first step: no lockpick held
        var words = AutopilotPlain.VillaWords(VillaStep.LockpickBuy)!.Value;
        Assert.Equal((words.Doing, words.Why), (during?.Doing, during?.Why)); // her own why, not an order's
        Assert.NotEqual(AutopilotPlain.Ordered, during?.Why);
    }
}

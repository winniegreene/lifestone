using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Housing;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The runner's side of a retrieve and a discard (docs/instructions.md section 3, the retrieve and discard rows; section 4, "The discard list"): the owner role's alone for a model, a person's line always; the check before
/// reads the scenario's verdict (a hold while the house status is unread, a refusal by name); the order it asks; and at its end each piece she holds is pinned by the item (a retrieve) or put on the saved discard list (a
/// discard), the rest named; then the run's drop ends strike the list. Over the climber's scripted world at home (<see cref="VillaDial"/>), villa 1423 owned and its first chest seen holding the pieces; the take's end is written
/// on the order by hand, as the take writes it, and what she holds after it is the dial's.
/// </summary>
public sealed partial class AutopilotHostTests
{
    private const uint ChestRing = 0x80003001, ChestSword = 0x80003002;

    /// <summary>Villa 1423 owned, its first chest seen this session holding a ring and a sword; the dial with a policy; a runner over a book, bound.</summary>
    private (ApWorld World, LeaseDial Dial, CommandRunner Runner, MemoryCheckpointStore Store) StorageRig(bool owned = true)
    {
        var (w, dial) = VillaDial(x =>
        {
            if (owned)
            {
                VillaRig.OwnedNothingDue(x);
                var chest = VillaFacts.Block1401.Houses[0].Chests[0].Guid;
                VillaChestMemory.For(x.Trip.Vendor.State).Saw(chest, [new ChestThing(ChestRing, 3_000_000, "Ring", 1), new ChestThing(ChestSword, 3_000_001, "Sword", 1)]);
            }
        });
        dial.Policy = new OrderPolicy();
        var store = new MemoryCheckpointStore();
        var runner = LeaseRunner(dial, w.Context().Log, store);
        runner.Tick(); // her guid and name settle: the book binds, and the policy with it
        return (w, dial, runner, store);
    }

    [Theory]
    [InlineData("retrieve")]
    [InlineData("discard")]
    public void A_models_retrieve_or_discard_is_the_owner_roles_alone_and_a_persons_line_passes(string kind)
    {
        var (_, _, runner, _) = StorageRig();
        var line = kind + " 0x80003001,0x80003002";
        var director = runner.Submit(line, "desk", "d1", by: "director", kind: kind);
        Assert.Equal((CommandEntryState.Refused, "owner-only"), (director.State, director.Name));
        Assert.Equal($"{kind} is the owner role's alone, or a person's; director may not set it; nothing was stored", director.Detail);
        Assert.Null(director.Order); // nothing was asked of the run

        var group = runner.SubmitGroup([new CommandItem("trip", "d2.1", "trip"), new CommandItem(line, "d2.2", kind)], "d2", "director", "desk", dryRun: false, CommandRunner.OnFailStopGroup, front: false, lifeUtc: null);
        Assert.Equal(("owner-only", 2), (group.Refusal, group.FailedItem)); // an instruct group, whole or nothing: its second item (from 1)

        var owner = runner.Submit(line, "desk", "o1", by: CommandRunner.OwnerBy, kind: kind);
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (owner.State, owner.Name));
        Assert.Equal(new[] { ChestRing, ChestSword }, owner.Order!.Storage!.Guids);
        Assert.Equal((kind == "discard", kind), (owner.Order.Storage.Discard, owner.Order.KindToken));
        Assert.Equal($"{kind}|0x80003001,0x80003002", owner.Intent);

        runner.Cancel(owner, "the test");
        var person = runner.Submit("/" + kind + " 0x80003002,0x80003001", "chat", person: true);
        Assert.Equal(CommandEntryState.Waiting, person.State);
        Assert.Equal($"{kind}|0x80003001,0x80003002", person.Intent); // the same pieces in another order are the same intent
    }

    [Fact]
    public void The_check_before_holds_while_the_house_status_is_unread_and_refuses_no_villa_and_a_piece_no_chest_lists_by_name()
    {
        var (w, dial) = VillaDial();
        var runner = LeaseRunner(dial, w.Context().Log);
        var unread = runner.Submit("/retrieve 0x80003001", "chat", person: true);
        Assert.Equal((CommandEntryState.Queued, "held:villa-pace:status-unread"), (unread.State, unread.Name)); // held, not refused: the server's answer comes
        Assert.Contains("the house status is unread", unread.Detail, StringComparison.Ordinal);

        VillaRig.NoHouse(w);
        runner.Tick();
        Assert.Equal((CommandEntryState.Refused, "no-villa"), (unread.State, unread.Name));
        Assert.Equal("the account owns no villa: there are no chests to take from", unread.Detail);

        var (_, _, owned, _) = StorageRig();
        var unknown = owned.Submit("/discard 0x80003001,0x80009999", "chat", person: true);
        Assert.Equal((CommandEntryState.Refused, "not-in-storage"), (unknown.State, unknown.Name));
        Assert.StartsWith("0x80009999 is in no chest of house 1423", unknown.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_retrieve_ends_with_each_piece_she_holds_pinned_by_the_item_and_the_one_not_found_named()
    {
        var (_, dial, runner, store) = StorageRig();
        var entry = runner.Submit("retrieve 0x80003001,0x80003002", "desk", "o1", by: CommandRunner.OwnerBy, kind: "retrieve");
        var order = entry.Order!;
        dial.HeldItems[ChestRing] = ("Ring", false); // the take's check after: the ring is in her packs, the sword was not in the chest
        (order.TakenAt, order.State, order.Outcome, order.Detail) = ("known-state", ScenarioOrderState.Failed, "not-in-chest", "check after: 1 of 2 piece(s) in her packs ('Ring' 0x80003001); not taken: 0x80003002 not-in-chest");
        runner.Tick();

        Assert.Equal((CommandEntryState.Failed, "not-in-chest"), (entry.State, entry.Name));
        Assert.EndsWith("; pinned (until an unpin): 'Ring' 0x80003001", entry.Detail, StringComparison.Ordinal);
        var pin = Assert.Single(dial.Policy!.Pins);
        Assert.Equal((ChestRing, "o1"), (pin.Guid, pin.By.Single())); // the item is its claimant: /unpin or policy unpin ends it
        Assert.Single(Stored(store).Policy!.Pins); // saved at once

        var done = runner.Submit("retrieve 0x80003002", "desk", "o2", by: CommandRunner.OwnerBy, kind: "retrieve");
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (done.State, done.Name));
        dial.HeldItems[ChestSword] = ("Sword", false);
        (done.Order!.TakenAt, done.Order.State, done.Order.Outcome, done.Order.Detail) = ("known-state", ScenarioOrderState.Done, "retrieved:1", "check after: 1 of 1 piece(s) in her packs");
        runner.Tick();
        Assert.Equal((CommandEntryState.Done, "retrieved:1"), (done.State, done.Name));
        Assert.Equal([ChestRing, ChestSword], dial.Policy.Pins.Select(p => p.Guid));
    }

    [Fact]
    public void A_discard_puts_each_piece_she_holds_on_the_saved_list_and_the_runs_drop_ends_strike_it()
    {
        var (w, dial, runner, store) = StorageRig();
        var entry = runner.Submit("discard 0x80003001,0x80003002", "desk", "o1", by: CommandRunner.OwnerBy, kind: "discard");
        dial.HeldItems[ChestRing] = ("Ring", false);
        dial.HeldItems[ChestSword] = ("Sword", false);
        (entry.Order!.TakenAt, entry.Order.State, entry.Order.Outcome, entry.Order.Detail) = ("known-state", ScenarioOrderState.Done, "held-to-discard", "check after: 2 of 2 piece(s) in her packs");
        runner.Tick();

        Assert.Equal((CommandEntryState.Done, "held-to-discard"), (entry.State, entry.Name));
        Assert.Contains("on the discard list (dropped at home on her next town trip): 'Ring' 0x80003001, 'Sword' 0x80003002", entry.Detail, StringComparison.Ordinal);
        Assert.Empty(dial.Policy!.Pins); // a discard pins nothing
        Assert.Equal([(ChestRing, "Ring", "o1"), (ChestSword, "Sword", "o1")], dial.Policy.Discards.Select(d => (d.Guid, d.Name, d.By.Single())));
        Assert.Equal(2, Stored(store).Policy!.Discards.Count); // saved at once in the book

        // the run's discard drop, as the town trip's resupply ends each piece (ResupplyRun.DropDiscards): the run passes the ends on, and the runner strikes them
        var keeps = Lifestone.Client.Session.Quartermaster.OrderKeeps.For(w.Trip.Vendor.State);
        keeps.EndDiscard(ChestRing, Lifestone.Client.Session.Quartermaster.OrderKeeps.Dropped);
        keeps.EndDiscard(ChestSword, "attuned");
        w.Run(dial.Scenario!, frames: 1); // one frame of the run: its watch takes the ends
        runner.Tick();
        Assert.Empty(dial.Policy.Discards);
        Assert.Null(Stored(store).Policy); // nothing stands: the book writes no policy
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot policy: discard 0x80003001 ended dropped: struck from the discard list", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot policy: discard 0x80003002 ended attuned: struck from the discard list", StringComparison.Ordinal));
        Assert.Equal("Left 1 piece at home to decay: you marked them to throw away.", dial.Scenario!.Story.Back(0).Text); // the HUD's story: the count dropped, read from the drop's ends
    }
    /// <summary>
    /// A discard of pieces she carries asks no villa (none is owned here) and waits for its safe point; its end <c>dropped</c> puts nothing on the list, and a failed end puts the piece still held on it, for the next town trip.
    /// </summary>
    [Fact]
    public void A_carried_discard_needs_no_villa_and_its_failed_end_lists_the_piece_still_held()
    {
        const uint staff = 0x80003011, wand = 0x80003012;
        var (w, dial, runner, _) = StorageRig(owned: false);
        w.Trip.Vendor.Own(staff, "Gnarled Staff", 0x8000, 100);
        w.Trip.Vendor.Own(wand, "Ivory Wand", 0x8000, 100);
        var entry = runner.Submit("discard 0x80003011", "desk", "o1", by: CommandRunner.OwnerBy, kind: "discard");
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (entry.State, entry.Name));
        (entry.Order!.TakenAt, entry.Order.State, entry.Order.Outcome, entry.Order.Detail) = ("known-state", ScenarioOrderState.Done, StorageOrderRule.Dropped, "check after: 1 of 1 piece(s) she carried gone from her packs");
        runner.Tick();
        Assert.Equal((CommandEntryState.Done, "dropped"), (entry.State, entry.Name));
        Assert.Empty(dial.Policy!.Discards);

        var failed = runner.Submit("discard 0x80003012", "desk", "o2", by: CommandRunner.OwnerBy, kind: "discard");
        Assert.Equal(CommandEntryState.Waiting, failed.State);
        dial.HeldItems[wand] = ("Ivory Wand", false);
        (failed.Order!.TakenAt, failed.Order.State, failed.Order.Outcome, failed.Order.Detail) = ("known-state", ScenarioOrderState.Failed, StorageOrderRule.Unappraised, "check after: 0 of 1 piece(s) she carried gone from her packs (none); not dropped: 0x80003012 unappraised");
        runner.Tick();
        Assert.Equal((CommandEntryState.Failed, "unappraised"), (failed.State, failed.Name));
        Assert.Equal([(wand, "o2")], dial.Policy.Discards.Select(d => (d.Guid, d.By.Single()))); // the one recovery: her next town trip drops it at home
    }
}

using System.Text;
using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// ACE's contract events as ACE writes them (@95ef426d: <c>ContractTrackerExtensions.Write</c>, <c>ContractTracker.cs</c> 168-179; <c>ContractManagerExtensions.Write</c>,
/// <c>ContractManager.cs</c> 255-271, with 32 buckets; <c>GameEventSendClientContractTracker.cs</c> 13-15), for the client's tests (quest page e1).
/// </summary>
internal static class AceContractEvents
{
    public static byte[] Table(uint player, uint sequence, params (uint Id, uint Stage, double Done, double Repeats)[] trackers) =>
        Event(player, sequence, GameEventTypes.SendClientContractTrackerTable, w =>
        {
            w.Write((ushort)trackers.Length);
            w.Write((ushort)32);
            foreach (var t in trackers)
            {
                w.Write(t.Id);
                Tracker(w, t);
            }
        });

    public static byte[] One(uint player, uint sequence, (uint Id, uint Stage, double Done, double Repeats) tracker, bool delete = false, bool display = false) =>
        Event(player, sequence, GameEventTypes.SendClientContractTracker, w =>
        {
            Tracker(w, tracker);
            w.Write(Convert.ToUInt32(delete));
            w.Write(Convert.ToUInt32(display));
        });

    private static void Tracker(BinaryWriter w, (uint Id, uint Stage, double Done, double Repeats) t)
    {
        w.Write(0u); // the dat contract's version (every contract of the retail dat reads 0)
        w.Write(t.Id);
        w.Write(t.Stage);
        w.Write(t.Done);
        w.Write(t.Repeats);
    }

    private static byte[] Event(uint player, uint sequence, uint type, Action<BinaryWriter> payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            payload(writer);
        }

        return AceWireWriters.GameEvent(player, sequence, type, stream.ToArray());
    }
}

/// <summary>
/// Quest page e1, the read model: the player's contract table (<see cref="GameState.Contracts"/>) as retail's <c>CPlayerSystem</c> keeps it (<c>UpdateContractTrackerTable</c>, 11.6096
/// 0x0055FE30; <c>UpdateContractTracker</c>, 0x0055FF00), the arrival stamped on the session clock, the delete glitch fixed by default, and the abandon action's gate, send and answer.
/// </summary>
public sealed class ContractTests
{
    private const uint Player = WorldActionRig.Player;

    private static WorldActionRig InWorld()
    {
        var r = new WorldActionRig();
        r.H.R.ClearEvents();
        return r;
    }

    [Fact]
    public void The_table_replaces_the_contracts_and_stamps_each_with_its_arrival()
    {
        var r = InWorld();
        r.Raw(AceContractEvents.Table(Player, 1, (183, 2, 0, 0), (50, 3, 0, 3_600)));
        var first = r.H.R.Clock.Now;

        Assert.Equal([50u, 183u], r.H.R.State.Contracts.Keys.Order());
        Assert.Equal(new ContractTracker(0, 50, 3, 0, 3_600, first), r.H.R.State.Contracts[50]);
        Assert.Equal(new ContractsChanged(ContractChange.Table, 0), Assert.Single(r.H.R.Of<ContractsChanged>()));

        r.H.R.Time.Advance(TimeSpan.FromSeconds(10));
        r.Raw(AceContractEvents.Table(Player, 2, (297, 9, 0, 0)));
        var tracker = Assert.Single(r.H.R.State.Contracts.Values);
        Assert.Equal((297u, 9u), (tracker.ContractId, tracker.Stage));
        Assert.Equal(first + 10, tracker.ArrivedAt, 6);
        Assert.Equal(2, r.H.R.State.ContractsRevision);
    }

    [Fact]
    public void One_tracker_is_added_updated_in_place_and_removed_by_its_delete_word()
    {
        var r = InWorld();
        r.Raw(AceContractEvents.Table(Player, 1, (183, 1, 0, 0)));
        r.H.R.Time.Advance(TimeSpan.FromSeconds(5));

        r.Raw(AceContractEvents.One(Player, 2, (184, 2, 0, 0)));
        r.Raw(AceContractEvents.One(Player, 3, (183, 3, 0, 72_000)));
        var now = r.H.R.Clock.Now;
        Assert.Equal(new ContractTracker(0, 183, 3, 0, 72_000, now), r.H.R.State.Contracts[183]); // stage, times and arrival replaced (CPlayerSystem::UpdateContractTracker)
        Assert.Equal(2u, r.H.R.State.Contracts[184].Stage);

        r.Raw(AceContractEvents.One(Player, 4, (183, 3, 0, 72_000), delete: true));
        Assert.False(r.H.R.State.Contracts.ContainsKey(183));
        Assert.Equal(
            [new ContractsChanged(ContractChange.Table, 0), new ContractsChanged(ContractChange.Added, 184), new ContractsChanged(ContractChange.Updated, 183), new ContractsChanged(ContractChange.Removed, 183)],
            r.H.R.Of<ContractsChanged>());
    }

    [Fact]
    public void A_delete_for_a_contract_the_table_lacks_is_ignored_unless_retail_s_add_is_restored()
    {
        var r = InWorld();
        r.Raw(AceContractEvents.One(Player, 1, (51, 3, 0, 0), delete: true));
        Assert.Empty(r.H.R.State.Contracts);
        Assert.Empty(r.H.R.Of<ContractsChanged>());
        Assert.Contains(r.H.R.Log.Entries, e => e.Message.Contains("--retail-contract-delete-adds", StringComparison.Ordinal));

        r.H.R.Reducer.RetailContractDeleteAdds = true; // CPlayerSystem::UpdateContractTracker falls through to its add
        r.Raw(AceContractEvents.One(Player, 2, (51, 3, 0, 0), delete: true));
        Assert.Equal(3u, r.H.R.State.Contracts[51].Stage);
        Assert.Equal(new ContractsChanged(ContractChange.Added, 51), Assert.Single(r.H.R.Of<ContractsChanged>()));
    }

    [Fact]
    public void A_display_word_is_logged_once_as_a_named_todo_and_the_world_exit_empties_the_table()
    {
        var r = InWorld();
        r.Raw(AceContractEvents.One(Player, 1, (188, 2, 0, 0), display: true));
        r.Raw(AceContractEvents.One(Player, 2, (188, 2, 0, 0), display: true));
        Assert.Single(r.H.R.Log.Entries, e => e.Message.Contains("TODO(quest-display-contract)", StringComparison.Ordinal));

        r.H.R.Reducer.OnCharacterLogOff(r.H.R.Context);
        Assert.Empty(r.H.R.State.Contracts);
        Assert.Equal(new ContractsChanged(ContractChange.Cleared, 0), r.H.R.Of<ContractsChanged>()[^1]);
    }

    [Fact]
    public void Abandon_sends_0x0316_and_is_confirmed_when_the_delete_arrives()
    {
        var r = InWorld();
        r.Raw(AceContractEvents.Table(Player, 1, (183, 2, 0, 0), (184, 2, 0, 0)));

        var abandon = r.Api.AbandonContract(183, ActionSource.Ui);
        r.Tick();
        var sent = Assert.Single(r.H.Net.Of(FakeSendKind.AbandonContract));
        Assert.Equal(183u, sent.Guid);
        Assert.False(abandon.IsCompleted);

        r.Raw(AceContractEvents.One(Player, 2, (184, 3, 0, 0))); // another contract changing does not answer it
        r.Tick();
        Assert.False(abandon.IsCompleted);

        r.Raw(AceContractEvents.One(Player, 3, (183, 2, 0, 0), delete: true));
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, abandon.Outcome!.Value.Kind);
        Assert.Equal(ActionSource.Ui, abandon.Source);
    }

    [Fact]
    public void Abandon_is_refused_for_no_contract_a_contract_not_held_and_outside_the_world_and_times_out_unanswered()
    {
        var r = InWorld();
        r.Raw(AceContractEvents.Table(Player, 1, (183, 2, 0, 0)));

        var zero = r.Api.AbandonContract(0, ActionSource.Ui);
        var notHeld = r.Api.AbandonContract(296, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, zero.Outcome!.Value.Kind);
        Assert.Contains("contract 0", zero.Outcome.Value.Detail, StringComparison.Ordinal);
        Assert.Equal(ActionOutcomeKind.Refused, notHeld.Outcome!.Value.Kind);
        Assert.Contains("holds no contract 296", notHeld.Outcome.Value.Detail, StringComparison.Ordinal);
        Assert.Empty(r.H.Net.Of(FakeSendKind.AbandonContract));

        var silent = r.Api.AbandonContract(183, ActionSource.Ui);
        r.Tick();
        r.Tick(ActionPolicyContracts.AbandonSeconds + 1);
        Assert.Equal(ActionOutcomeKind.TimedOut, silent.Outcome!.Value.Kind);

        r.H.R.Reducer.OnCharacterLogOff(r.H.R.Context);
        var outside = r.Api.AbandonContract(183, ActionSource.Ui);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, outside.Outcome!.Value.Kind);
    }
}

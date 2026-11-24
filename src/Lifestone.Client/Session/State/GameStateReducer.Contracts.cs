using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The player's contract table (quest page e1, docs/retail-ui.md section 23.14.1): <see cref="GameState.Contracts"/> from GameEvent 0x0314 SendClientContractTrackerTable and GameEvent
/// 0x0315 SendClientContractTracker, kept as retail's player system keeps it.
/// </summary>
/// <remarks>
/// <para><b>The table</b> (<c>ClientUISystem::Handle_Social__SendClientContractTrackerTable</c>, 11.6096 0x00565030, calls <c>CPlayerSystem::UpdateContractTrackerTable</c>, 0x0055FE30):
/// the player's table is emptied, then every tracker of the message is added under its own contract id (not the key it came under), each stamped with the arrival time
/// (<c>_time_of_server_update = Timer::cur_time</c>); a second tracker of the same id is not added (the hash table's <c>add</c> refuses it), then the table notice goes out.</para>
/// <para><b>One tracker</b> (<c>..._SendClientContractTracker</c>, 0x005654F0, calls <c>CPlayerSystem::UpdateContractTracker</c>, 0x0055FF00): with the delete word, a held contract is
/// removed; without it, a held contract takes the message's stage and two times and a new arrival (its version stays), and one not held is added with its arrival. The
/// tracker notice follows. When the display word is set, retail also raises <c>CPlayerSystem::SetDisplayContractTracker</c> (0x0055EB30), whose listener is not read: logged as
/// <c>TODO(quest-display-contract)</c> (ACE never sets it).</para>
/// <para><b>A delete for a contract the table does not hold (a glitch fix, the default).</b> Retail's <c>UpdateContractTracker</c> jumps to its add when the delete finds nothing, so
/// the "deleted" contract appears in the list. Lifestone ignores it (logged); <see cref="RetailContractDeleteAdds"/> (<c>--retail-contract-delete-adds</c>) restores retail's add. ACE
/// sends a delete only for a contract it held and had sent (<c>ContractManager.Erase</c>, <c>WorldObjects/Managers/ContractManager.cs</c> 191-207, @95ef426d).</para>
/// <para><b>The world exit</b> empties the table (the next character's 0x0314 fills it; whether retail's player system empties it at a log off is not read).</para>
/// </remarks>
internal sealed partial class GameStateReducer
{
    /// <summary>True for <c>--retail-contract-delete-adds</c>: a delete for a contract the table does not hold adds it, as retail's <c>CPlayerSystem::UpdateContractTracker</c> does. Default false: ignored.</summary>
    internal bool RetailContractDeleteAdds { get; set; }

    private bool _displayContractLogged;

    /// <summary>GameEvent 0x0314: the table is replaced.</summary>
    public void OnContractTrackerTable(in InboundContext context, in GameEventHeader header, ContractTrackerTableMsg message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var table = _state.MutableContracts;
        table.Clear();
        var now = _clock.Now;
        foreach (var (key, tracker) in message.Entries)
        {
            if (!table.TryAdd(tracker.ContractId, Of(tracker, now)))
            {
                _log.Warn(SessionLog.Category, "a contract tracker table names one contract twice: the first is kept (retail's hash table refuses the second add)", new LogField("contract", tracker.ContractId), new LogField("key", key));
            }
            else if (key != tracker.ContractId)
            {
                _log.Info(SessionLog.Category, "a contract tracker came under a key that is not its contract id; it is kept under its id, as CPlayerSystem::UpdateContractTrackerTable keys it", new LogField("contract", tracker.ContractId), new LogField("key", key));
            }
        }

        _state.ContractsRevision++;
        Changed();
        _log.Info(SessionLog.Category, "the contract table arrived", new LogField("count", table.Count), new LogField("contracts", string.Join(",", table.Keys)));
        Publish(new ContractsChanged(ContractChange.Table, 0));
    }

    /// <summary>GameEvent 0x0315: one tracker added, changed or removed.</summary>
    public void OnContractTracker(in InboundContext context, in GameEventHeader header, in ContractTrackerEvent message)
    {
        var tracker = message.Tracker;
        var table = _state.MutableContracts;
        var now = _clock.Now;
        var held = table.TryGetValue(tracker.ContractId, out var existing);
        if (message.SetAsDisplay && !_displayContractLogged)
        {
            _displayContractLogged = true;
            _log.Warn(SessionLog.Category, "TODO(quest-display-contract): a contract tracker asks to be displayed (CPlayerSystem::SetDisplayContractTracker, 11.6096 0x0055EB30); what retail shows for it is not read, so nothing is", new LogField("contract", tracker.ContractId));
        }

        ContractChange change;
        if (message.Delete && held)
        {
            table.Remove(tracker.ContractId);
            change = ContractChange.Removed;
        }
        else if (message.Delete && !RetailContractDeleteAdds)
        {
            _log.Warn(SessionLog.Category, "a contract delete for a contract the table does not hold: ignored (retail's CPlayerSystem::UpdateContractTracker adds it; --retail-contract-delete-adds)", new LogField("contract", tracker.ContractId));
            return;
        }
        else if (held)
        {
            table[tracker.ContractId] = existing! with { Stage = tracker.Stage, TimeWhenDone = tracker.TimeWhenDone, TimeWhenRepeats = tracker.TimeWhenRepeats, ArrivedAt = now };
            change = ContractChange.Updated;
        }
        else
        {
            table[tracker.ContractId] = Of(tracker, now);
            change = ContractChange.Added;
        }

        _state.ContractsRevision++;
        Changed();
        _log.Info(
            SessionLog.Category,
            "a contract tracker " + change.ToString().ToLowerInvariant(),
            new LogField("contract", tracker.ContractId),
            new LogField("stage", tracker.Stage),
            new LogField("done_s", tracker.TimeWhenDone),
            new LogField("repeats_s", tracker.TimeWhenRepeats),
            new LogField("delete", message.DeleteContract));
        Publish(new ContractsChanged(change, tracker.ContractId));
    }

    /// <summary>The world exit empties the table (called from <c>LeaveWorld</c>).</summary>
    private void ClearContractsOnWorldExit()
    {
        var table = _state.MutableContracts;
        if (table.Count == 0)
        {
            return;
        }

        table.Clear();
        _state.ContractsRevision++;
        Changed();
        Publish(new ContractsChanged(ContractChange.Cleared, 0));
    }

    private static ContractTracker Of(in ContractTrackerDesc tracker, double now) =>
        new(tracker.Version, tracker.ContractId, tracker.Stage, tracker.TimeWhenDone, tracker.TimeWhenRepeats, now);
}

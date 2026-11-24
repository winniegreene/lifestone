// Re-expresses ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Managers/ContractManager.cs (Erase, the 0x0315 with the delete flag) and
// Player_Networking.cs (the 0x0314 at world entry) (AGPL-3.0) [with changes: the stand-in's contracts are a visit's placeholder trackers, not a character's registry].
using System.Collections.Immutable;
using Lifestone.Client.Session.State;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// One contract the stand-in's player holds at world entry (quest page e1; <see cref="StandInVisit.Contracts"/>): a placeholder tracker, so the offline shell's Contracts tab has rows.
/// </summary>
/// <param name="ContractId">The contract id (one of the ContractTable's).</param>
/// <param name="Stage">The stage (1 Available, 2 In Progress, 3 Done or pending repeat, 4 + n the counter).</param>
/// <param name="TimeWhenDone">Seconds until its timer runs out (0 for none).</param>
/// <param name="TimeWhenRepeats">Seconds until it repeats (0 for none).</param>
public readonly record struct StandInContract(uint ContractId, uint Stage, double TimeWhenDone = 0, double TimeWhenRepeats = 0)
{
    /// <summary>
    /// The offline shell's placeholder trackers (<c>TODO(quest-standin-contracts)</c>): four of the contracts the world database hands out (the AddContract emotes' contracts), one per stage
    /// the tab words differently. The stages and times are the stand-in's placeholders, not a character's: Find the Pathwarden (187) available, Find the Barkeeper (183) in progress,
    /// The Crystal Staff of the A'nekshay (50) done with 20 hours to repeat, Frozen Fortress Testing Grounds (297) at counter 7.
    /// </summary>
    public static ImmutableArray<StandInContract> Placeholders { get; } =
    [
        new(187, 1),
        new(183, 2),
        new(50, 3, TimeWhenRepeats: 72_000),
        new(297, 4 + 7),
    ];
}

// Quest page e1: the contract table at world entry and the abandon.
internal sealed partial class StandInWorld
{
    /// <summary>What the stand-in's player holds (contract id to its tracker), as ACE's registry would: filled at world entry, emptied by an abandon.</summary>
    private readonly Dictionary<uint, ContractTrackerDesc> _contracts = [];

    /// <summary>The abandons (0x0316) the stand-in took, in order (tests read it).</summary>
    internal List<uint> Abandons { get; } = [];

    /// <summary>The placeholder note of the visit's trackers.</summary>
    internal const string ContractsPlaceholder = "the stand-in's player holds the visit's placeholder contracts (StandInContract.Placeholders: real contract ids, the stages and times are the stand-in's own); ACE sends a character's registry";

    /// <summary>
    /// GameEvent 0x0314 at world entry (<c>Player_Networking.cs</c> 268 sends it in ACE's login burst): the visit's trackers under their ids with ACE's 32 buckets (<c>ContractManager.cs</c> 253).
    /// <see cref="StandInVisit"/>'s entry sends it for a visit with contracts; <see cref="HoldContracts"/> keeps them for the abandon.
    /// </summary>
    internal static ContractTrackerTableMsg ContractTable(ImmutableArray<StandInContract> contracts)
    {
        var entries = ImmutableArray.CreateBuilder<(uint Key, ContractTrackerDesc Tracker)>(contracts.Length);
        foreach (var c in contracts)
        {
            entries.Add((c.ContractId, Tracker(c)));
        }

        return new ContractTrackerTableMsg(32, entries.MoveToImmutable());
    }

    /// <summary>The stand-in's player holds <paramref name="contracts"/> (the world entry's table): kept for the abandon, the placeholder noted once.</summary>
    internal void HoldContracts(ImmutableArray<StandInContract> contracts)
    {
        NotePlaceholder("quest-standin-contracts", ContractsPlaceholder);
        _contracts.Clear();
        foreach (var c in contracts)
        {
            _contracts[c.ContractId] = Tracker(c);
        }

        AnswerLog.Add("0314");
    }

    private static ContractTrackerDesc Tracker(in StandInContract c) => new(0, c.ContractId, c.Stage, c.TimeWhenDone, c.TimeWhenRepeats);

    /// <summary>
    /// An AbandonContract (0x0316): ACE's <c>ContractManager.Erase</c> (191-207) removes a held contract and answers GameEvent 0x0315 with the delete word set; a contract it does not
    /// hold is not answered.
    /// </summary>
    internal OutboundTicket AbandonContract(uint contractId)
    {
        Abandons.Add(contractId);
        if (_contracts.Remove(contractId, out var tracker))
        {
            Later(sink =>
            {
                AnswerLog.Add("0315");
                sink.OnContractTracker(Context(sink), new GameEventHeader(_reducer.State.Self.Guid, 0, GameEventTypes.SendClientContractTracker), new ContractTrackerEvent(tracker, 1, 0));
            });
        }

        return Ticket();
    }
}

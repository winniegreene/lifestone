using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.AbandonContract"/> (quest page e1): GameAction 0x0316 AbandonContract {u32 contract id}, as retail's <c>CM_Social::Event_AbandonContract</c> (11.6096 0x006A6450) sends it from
/// the Contracts tab's Abandon button (<c>gmContractsUI::ListenToElementMessage</c>, 0x0049A690). ACE erases the contract and answers GameEvent 0x0315 with the delete word
/// (<c>Player_Contracts.HandleActionAbandonContract</c>, <c>ContractManager.Erase</c>, @95ef426d <c>WorldObjects/Managers/ContractManager.cs</c> 191-207), so the action is
/// <see cref="ActionOutcomeKind.Confirmed"/> when <see cref="GameState.Contracts"/> no longer holds the contract after the send; <see cref="ActionPolicyContracts.AbandonSeconds"/> s.
/// Refused at once outside the world, for contract 0 (retail's button sends nothing for it) and for a contract the table does not hold (ACE erases nothing and answers nothing). Lane Query.
/// </summary>
internal sealed class AbandonContractTracker(ActionHandle handle, uint contractId) : ActionTracker(handle, ActionLane.Query, ActionPolicyContracts.AbandonSeconds)
{
    private long _revisionAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x0316 AbandonContract contract=" + contractId;

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api)
    {
        if (WorldTrackers.NotInWorld(api) is { } notInWorld)
        {
            return notInWorld;
        }

        if (contractId == 0)
        {
            return "contract 0 is no contract (retail's Abandon sends nothing for it)";
        }

        return api.State.Contracts.ContainsKey(contractId) ? null : "the player holds no contract " + contractId;
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _revisionAtSend = api.State.ContractsRevision;
        session!.SendAbandonContract(contractId);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (_revisionAtSend >= 0 && Resolution is null && api.State.ContractsRevision > _revisionAtSend && !api.State.Contracts.ContainsKey(contractId))
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "contract " + contractId + " left the table"));
        }
    }
}

/// <summary>The contract action's timeout (a Lifestone choice under owner decision D49: retail has no equivalent).</summary>
internal static class ActionPolicyContracts
{
    /// <summary>An abandon: ACE answers inside the same action with one GameEvent 0x0315, so a short wait suffices (the house query's 5 s).</summary>
    internal const double AbandonSeconds = 5;
}

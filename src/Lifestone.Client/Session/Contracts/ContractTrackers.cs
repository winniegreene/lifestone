namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// One contract the player holds (<see cref="GameState.Contracts"/>; quest page e1, docs/retail-ui.md section 23.14.1): retail's <c>CContractTracker</c> as <c>CPlayerSystem</c> keeps it
/// (<c>CPlayerSystem::UpdateContractTrackerTable</c>, 11.6096 0x0055FE30, and <c>UpdateContractTracker</c>, 0x0055FF00), the server's fields and the moment it arrived
/// (<c>_time_of_server_update</c>, stamped with the client clock), which every countdown of the Contracts tab counts from. Plain values, so the retail UI reads them.
/// </summary>
/// <param name="Version">The version word as sent.</param>
/// <param name="ContractId">The contract id (the ContractTable's key: <c>Lifestone.Data.Quests.ContractTableData</c>).</param>
/// <param name="Stage">The stage: <see cref="StageAvailable"/>, <see cref="StageInProgress"/>, <see cref="StageDoneOrPendingRepeat"/>, or <see cref="StageProgressCounter"/> plus the counter.</param>
/// <param name="TimeWhenDone">Seconds, as of <paramref name="ArrivedAt"/>, until the contract's timer runs out.</param>
/// <param name="TimeWhenRepeats">Seconds, as of <paramref name="ArrivedAt"/>, until it may be done again.</param>
/// <param name="ArrivedAt">When the tracker (or its last update) arrived, in session-clock seconds (retail's <c>_time_of_server_update</c>, <c>Timer::cur_time</c>).</param>
public sealed record ContractTracker(uint Version, uint ContractId, uint Stage, double TimeWhenDone, double TimeWhenRepeats, double ArrivedAt)
{
    /// <summary>ACE's <c>ContractStage.Available</c> (<c>Network/Structure/ContractTracker.cs</c> 42, @95ef426d).</summary>
    public const uint StageAvailable = 1;

    /// <summary>ACE's <c>ContractStage.InProgress</c>.</summary>
    public const uint StageInProgress = 2;

    /// <summary>ACE's <c>ContractStage.DoneOrPendingRepeat</c>.</summary>
    public const uint StageDoneOrPendingRepeat = 3;

    /// <summary>ACE's <c>ContractStage.ProgressCounter</c>: a stage of this or more is the counter's value plus this.</summary>
    public const uint StageProgressCounter = 4;

    /// <summary>The seconds left on the contract's timer at session-clock time <paramref name="now"/>: <c>_time_when_done - (now - _time_of_server_update)</c> (<c>gmContractsUI::UpdateButtons</c>, 11.6096 0x004994E0).</summary>
    public double DoneLeft(double now) => TimeWhenDone - (now - ArrivedAt);

    /// <summary>The seconds left until it repeats at session-clock time <paramref name="now"/> (<c>gmContractsUI::FillProgressString</c>, 11.6096 0x004990C0).</summary>
    public double RepeatLeft(double now) => TimeWhenRepeats - (now - ArrivedAt);
}

/// <summary>What changed in the player's contract table (<see cref="ContractsChanged"/>).</summary>
public enum ContractChange
{
    /// <summary>GameEvent 0x0314 replaced the whole table (<c>CM_Social::SendNotice_UpdateContractTrackerTable</c>).</summary>
    Table,

    /// <summary>GameEvent 0x0315 added a contract the table did not hold.</summary>
    Added,

    /// <summary>GameEvent 0x0315 changed a contract the table holds (its stage, its times and its arrival).</summary>
    Updated,

    /// <summary>GameEvent 0x0315 with its delete word removed a contract.</summary>
    Removed,

    /// <summary>The world was left: the table emptied with it.</summary>
    Cleared,
}

/// <summary>
/// The player's contract table changed (quest page e1): retail's two notices, <c>SendNotice_UpdateContractTrackerTable</c> and <c>SendNotice_UpdateContractTracker</c>, which
/// <c>gmContractsUI::RecvNotice_UpdateContractTrackerTable</c> (11.6096 0x0049A650) and <c>RecvNotice_UpdateContractTracker</c> (0x0049A670) answer with a rebuild and a sort.
/// </summary>
/// <param name="Change">What changed.</param>
/// <param name="ContractId">The contract (0 for <see cref="ContractChange.Table"/> and <see cref="ContractChange.Cleared"/>).</param>
public readonly record struct ContractsChanged(ContractChange Change, uint ContractId) : IGameEvent;

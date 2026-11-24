using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The salvage window's result (docs/retail-ui.md section 23.20): GameEvent 0x02B4 SalvageOperationsResult becomes
/// <see cref="GameState.LastSalvage"/> and <see cref="SalvageResultsReceived"/>. Retail's handler (<c>CM_Inventory::DispatchUI_Recv_SalvageOperationsResultData</c>,
/// 11.6096 0x006AD580, then <c>ClientUISystem::Handle_Inventory__Recv_SalvageOperationsResultData</c> 0x005663C0) only writes chat lines; the
/// salvage window writes them from the event.
/// </summary>
internal sealed partial class GameStateReducer
{
    /// <summary>GameEvent 0x02B4: what a salvage obtained with one skill.</summary>
    public void OnSalvageResults(in InboundContext context, in GameEventHeader header, SalvageResultsMsg message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var lines = ImmutableArray.CreateBuilder<SalvageResultLine>(message.Results.Length);
        foreach (var r in message.Results)
        {
            lines.Add(new SalvageResultLine(r.Material, r.Workmanship, r.Units));
        }

        var results = new SalvageResults(message.Skill, message.NotSalvageable, lines.MoveToImmutable(), message.AugBonus, _clock.Now);
        _state.LastSalvage = results;
        _state.SalvageRevision++;
        Changed();
        _log.Info(
            SessionLog.Category,
            "salvage results arrived (GameEvent 0x02B4)",
            new LogField("skill", message.Skill),
            new LogField("results", string.Join(";", message.Results.Select(static r => r.Material.ToString(CultureInfo.InvariantCulture) + ":" + r.Units.ToString(CultureInfo.InvariantCulture) + "@" + r.Workmanship.ToString("R", CultureInfo.InvariantCulture)))),
            new LogField("notSalvageable", string.Join(",", message.NotSalvageable.Select(static g => "0x" + g.ToString("X8", CultureInfo.InvariantCulture)))),
            new LogField("augBonus", message.AugBonus));
        Publish(new SalvageResultsReceived(results));
    }
}

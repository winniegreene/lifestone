using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.RequestPing"/>: GameAction 0x01E9 PingRequest, as retail's <c>CM_Character::Event_RequestPing</c> sends it (11.6096 0x006A27C0). ACE answers GameEvent
/// 0x01EA at once (<c>GameActionPingRequest</c>); the link status page times that answer on its own clock (<see cref="PingReturned"/>), so the action completes as
/// <see cref="ActionOutcomeKind.Sent"/>. Lane Immediate.
/// </summary>
internal sealed class PingTracker(ActionHandle handle) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x01E9 PingRequest";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        session!.SendPingRequest();
        return new ActionOutcome(ActionOutcomeKind.Sent, 0, "GameEvent 0x01EA answers; the link page times it");
    }
}

/// <summary>
/// <see cref="IActionApi.ReportAbuse"/>: GameAction 0x0140 AbuseLogRequest {name, status 1, complaint}, as retail's <c>CM_Character::Event_AbuseLogRequest</c> sends it
/// (11.6096 0x006A3850) from the abuse page (<c>gmAbuseUI::ReportAbuse</c> 0x004BD010). ACE has no handler for it and answers nothing, so the action completes as
/// <see cref="ActionOutcomeKind.Sent"/>. Lane Immediate.
/// </summary>
/// <remarks>
/// Refused: outside the world; an empty name or complaint (retail's page refuses those before it sends); a name that is not ASCII (it is not the last field, and ACE
/// reads a client string by UTF-8 characters); a string longer than a String16L holds. The boxes' 32 and 255 character limits are the layout's, which the text boxes enforce.
/// </remarks>
internal sealed class AbuseReportTracker(ActionHandle handle, string name, string complaint) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <summary>Retail's status word: <c>gmAbuseUI::ReportAbuse</c> passes 1.</summary>
    internal const uint Status = 1;

    /// <summary>A String16L's length word: at most 65,535 CP1252 bytes, one a character.</summary>
    private const int MaxString16L = ushort.MaxValue;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x0140 AbuseLogRequest (" + ActionText.Count(name.Length) + " and " + ActionText.Count(complaint.Length) + " characters)";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api) ?? Check(name, complaint);

    /// <summary>Why the report cannot be sent as written, or null: the rules of the remarks, without the world.</summary>
    internal static string? Check(string name, string complaint)
    {
        if (name.Length == 0 || complaint.Length == 0)
        {
            return "an abuse report needs a character name and a complaint";
        }

        if (!System.Text.Ascii.IsValid(name))
        {
            return "the reported name is not plain ASCII: it is not the message's last field, and the server reads a client string by UTF-8 characters";
        }

        return name.Length > MaxString16L || complaint.Length > MaxString16L ? "the name or the complaint is longer than a message string holds" : null;
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        session!.SendAbuseLogRequest(name, Status, complaint);
        return new ActionOutcome(ActionOutcomeKind.Sent, 0, "ACE has no handler for GameAction 0x0140 (InboundMessageManager.HandleGameAction logs it unhandled): no answer comes");
    }
}

using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.State;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.CommandAction"/> (S05 chat-commands): one allow-listed chat command message (<see cref="CommandActions.Table"/>). ACE answers each with chat lines and events the chat shows
/// anyway (its F7E0 lines, WeenieErrors, a new SetSquelchDB), and nothing names the request, so the action completes as <see cref="ActionOutcomeKind.Sent"/> once it is sent. Lane Immediate.
/// </summary>
internal sealed class CommandActionTracker(ActionHandle handle, CommandAction action) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x" + action.Opcode.ToString("X4", CultureInfo.InvariantCulture) + " " + action.Name + " (" + action.Shape + ")";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        session!.SendCommandAction(action);
        return new ActionOutcome(ActionOutcomeKind.Sent, 0, action.Name + " sent");
    }
}

/// <summary>
/// <see cref="IActionApi.ChatChannel"/> (S05): GameAction 0x0147 {channel, text}, a group channel's line (<c>CM_Communication::Event_ChannelBroadcast</c>, 11.6096 0x006A4E50). ACE's
/// <c>GameActionChatChannel</c> echoes the line to the sender with an empty name (the allegiance broadcast with the sender's own name), or answers WeenieError 0x050F (no fellowship), 0x0414 (not in an
/// allegiance), 0x0423 (no such member, or a channel the player may not use) or 0x0535 (no authority). The first echo confirms it, an error is a <see cref="ActionOutcomeKind.ServerError"/>, and a
/// channel ACE answers nothing for completes as <see cref="ActionOutcomeKind.Sent"/> at <see cref="ActionPolicy.TalkSeconds"/>.
/// </summary>
internal sealed class ChatChannelTracker(ActionHandle handle, uint channel, string text) : ActionTracker(handle, ActionLane.Chat, double.PositiveInfinity)
{
    /// <summary>ACE's <c>Channel.AllegianceBroadcast</c>: its echo carries the sender's own name.</summary>
    internal const uint AllegianceBroadcast = 0x02000000;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x0147 ChatChannel channel=" + ActionText.Hex(channel) + " (" + ActionText.Count(text.Length) + " characters)";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        session!.SendCommandAction(CommandAction.Of(CommandActions.ChatChannel, CommandArg.U32(channel), CommandArg.Str(text)));
        return null;
    }

    /// <inheritdoc/>
    internal override bool OnChat(in ChatReceived e, ActionApi api)
    {
        var line = e.Line;
        if (line.Kind == ChatKind.ChannelBroadcast && line.ChatType == channel
            && (line.Sender is null || (channel == AllegianceBroadcast && line.Sender == api.State.Self.Name)))
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed));
            return true;
        }

        if (line.Kind == ChatKind.WeenieError && line.ChatType is 0x050F or 0x0414 or 0x0423 or 0x0535)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, line.ChatType, "WeenieError 0x" + line.ChatType.ToString("X4", CultureInfo.InvariantCulture)));
            return true;
        }

        return false;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (Handle.SentAt is { } sent && api.FrameTime - sent >= ActionPolicy.TalkSeconds)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Sent, 0, "no echo: the server answers nothing for this channel"));
        }
    }
}

/// <summary>
/// <see cref="IActionApi.TurbineChat"/> (S05): the TurbineChat request 0xF7DE to a room (<c>ClientCommunicationSystem::SendTurbineChat</c>, 11.6096 0x0057E820). ACE sends the line to every listener of
/// the room, the sender included when listening, and a RESPONSE blob with the request's context id; a rejection is an F7E0 line ("... is currently disabled", "You do not belong to a society.") or the
/// gag line. The player's own line in the room confirms it, a rejection is a <see cref="ActionOutcomeKind.ServerError"/>, and silence (the Olthoi room for a non-Olthoi, a room the player does not
/// hear) completes as <see cref="ActionOutcomeKind.Sent"/> at <see cref="ActionPolicy.TalkSeconds"/>.
/// </summary>
/// <remarks>The context id is a counter from 1 for the process (retail's is the chat DLL's: not read, <c>TODO(s05-turbine-blob-size)</c>); ACE echoes it back and checks nothing.</remarks>
internal sealed class TurbineChatTracker(ActionHandle handle, uint room, uint chatType, string text) : ActionTracker(handle, ActionLane.Chat, double.PositiveInfinity)
{
    private static int s_context;

    /// <inheritdoc/>
    internal override string WouldSend => "TurbineChat 0xF7DE room=" + room + " type=" + chatType + " (" + ActionText.Count(text.Length) + " characters)";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        var context = (uint)Interlocked.Increment(ref s_context);
        session!.SendTurbineChat(context, room, chatType, api.State.Self.Guid, text);
        return null;
    }

    /// <inheritdoc/>
    internal override bool OnChat(in ChatReceived e, ActionApi api)
    {
        var line = e.Line;
        if (line.Kind == ChatKind.TurbineChat && line.ChatType == room && line.SenderGuid == api.State.Self.Guid)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed));
            return true;
        }

        if ((line.Kind == ChatKind.System && (line.Text.Contains("is currently disabled", StringComparison.Ordinal) || line.Text.StartsWith("You do not belong to a society", StringComparison.Ordinal)))
            || ChatReplies.IsGagLine(in line))
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, 0, line.Text));
            return true;
        }

        return false;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (Handle.SentAt is { } sent && api.FrameTime - sent >= ActionPolicy.TalkSeconds)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Sent, 0, "no line came back: the room does not echo to this player"));
        }
    }
}

/// <summary>
/// <see cref="IActionApi.FriendsOld"/>: the old friends command 0xF7CD (<c>Proto_UI::SendFriendsCommand</c>, 11.6096 0x00547810, command 0 and an empty name, as <c>/friends old</c> sends it). ACE's
/// <c>FriendsOldHandler</c> answers one system line (F7E0, Broadcast), which the chat shows as it shows every server line; that line confirms it.
/// </summary>
internal sealed class FriendsOldTracker(ActionHandle handle) : ActionTracker(handle, ActionLane.Chat, double.PositiveInfinity)
{
    /// <summary>ACE's answer (<c>FriendsOldHandler.FriendsOld</c>).</summary>
    internal const string AceAnswer = "That command is not used in the emulator.";

    /// <inheritdoc/>
    internal override string WouldSend => "FriendsOld 0xF7CD command=0 player=\"\"";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => WorldTrackers.NotInWorld(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        session!.SendFriendsOld(0, string.Empty);
        return null;
    }

    /// <inheritdoc/>
    internal override bool OnChat(in ChatReceived e, ActionApi api)
    {
        if (e.Line.Kind == ChatKind.System && e.Line.Text == AceAnswer)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed));
            return true;
        }

        return false;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (Handle.SentAt is { } sent && api.FrameTime - sent >= ActionPolicy.TalkSeconds)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Sent, 0, "no answer came back"));
        }
    }
}

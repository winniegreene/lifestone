using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

// The stand-in's answers for the support pages (docs/retail-ui.md section 23.23): ACE's ping answer, its silence on an abuse report and its Help channel line.
internal sealed partial class StandInWorld
{
    /// <summary>ACE's line for a ChatChannel on the Help channel 0x400 (<c>GameActionChatChannel.Handle</c>, case <c>Channel.Help</c>), sent as chat type Broadcast.</summary>
    internal const string HelpChannelLine = "GameActionChatChannel TellHelp Needs work.";

    /// <summary>A PingRequest (0x01E9): ACE's <c>GameActionPingRequest</c> answers GameEvent 0x01EA PingResponse at once (no payload).</summary>
    internal OutboundTicket PingRequest()
    {
        Later(sink =>
        {
            AnswerLog.Add("01EA");
            sink.OnPingResponse(Context(sink), new GameEventHeader(_reducer.State.Self.Guid, 0, GameEventTypes.PingResponse));
        });
        return Ticket();
    }

    /// <summary>An AbuseLogRequest (0x0140): ACE has no handler (<c>InboundMessageManager.HandleGameAction</c> logs it unhandled), so nothing comes back.</summary>
    internal OutboundTicket AbuseLogRequest()
    {
        AnswerLog.Add("0140 unhandled");
        return Ticket();
    }

    /// <summary>
    /// ACE's answer to a ChatChannel on the Help channel (0x400): the server line <see cref="HelpChannelLine"/> as chat type Broadcast; the broadcast that follows reaches
    /// only a sender whose ChannelsActive holds Help (an Advocate), which the stand-in character is not. For the chat channel stand-in's row of channel 0x400.
    /// </summary>
    internal void HelpChannelAnswer(IAcSessionSink sink)
    {
        AnswerLog.Add("F7E0 help");
        sink.OnServerMessage(Context(sink), new ServerMessageMsg(HelpChannelLine, BroadcastChat));
    }
}

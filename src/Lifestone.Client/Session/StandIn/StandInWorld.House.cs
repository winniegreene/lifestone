using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

// The stand-in's house (docs/retail-ui.md section 23.15.1): the stand-in character owns no house, so a HouseQuery is answered as ACE answers it for one.
internal sealed partial class StandInWorld
{
    /// <summary>
    /// A HouseQuery (0x021E): ACE's <c>Player_House.HandleActionQueryHouse</c> (Player_House.cs 911-922) finds no house instance and sends HouseStatus 0x0226 (<c>GameEventHouseStatus</c>, its default notice
    /// WeenieError BadParam). The stand-in character owns none.
    /// </summary>
    internal OutboundTicket QueryHouse()
    {
        Later(AnswerHouseQuery);
        return Ticket();
    }

    private void AnswerHouseQuery(IAcSessionSink sink)
    {
        AnswerLog.Add("0226");
        sink.OnHouseStatus(Context(sink), new GameEventHeader(_reducer.State.Self.Guid, 0, 0x0226), new HouseStatusEvent(HouseStatusEvent.NoHouse));
    }
}

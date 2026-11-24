using Lifestone.Net.Messages;

namespace Lifestone.Net.Session;

// The barber window's one action (docs/retail-ui.md section 23.22).
internal sealed partial class SessionMachine
{
    public OutboundTicket SendFinishBarber(in BarberAppearance appearance)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendFinishBarber");
        var connection = _connection!;
        var writer = BeginMessage();
        BarberCodecs.WriteFinishBarber(writer, connection.NextActionSequence, appearance);
        return SendAction(connection, writer);
    }
}

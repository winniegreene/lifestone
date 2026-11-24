using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Recording;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

// The barber (docs/retail-ui.md section 23.22): the server's StartBarber is kept for the window, which opens on it.
internal sealed partial class GameStateReducer
{
    /// <summary>
    /// GE 0x0075 StartBarber: retail's <c>CM_Character::DispatchUI_StartBarber</c> (11.6096 0x006A2BF0) hands the sixteen words to the barber window's notice
    /// (<c>CM_Character::SendNotice_StartBarberNotice</c>, 0x006A3730). Kept in <see cref="GameState.BarberStart"/> and published as <see cref="BarberStarted"/>.
    /// </summary>
    public void OnStartBarber(in InboundContext context, in GameEventHeader header, in StartBarberEvent message)
    {
        var ids = BarberIds.FromWords(message.Appearance.ToWords());
        _state.BarberStart = new BarberStart(ids, (_state.BarberStart?.Revision ?? 0) + 1);
        Changed();
        _log.Info(SessionLog.Category, "start barber: the server seated the player at the barber", new LogField("words", ids.ToString()));
        Publish(new BarberStarted(ids));
    }

    /// <summary>A FinishBarber went out (<see cref="SessionNotices.BarberFinished"/>: value the start's revision): that start is finished; a stale revision changes nothing.</summary>
    private void ApplyBarberFinished(in RecordingNotice notice)
    {
        if (_state.BarberStart is { Finished: false } start && start.Revision == (int)notice.Value)
        {
            _state.BarberStart = start with { Finished = true };
            Changed();
        }
    }
}

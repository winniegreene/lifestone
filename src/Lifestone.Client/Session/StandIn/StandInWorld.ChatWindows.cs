using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

// The stand-in's chat for the chat windows' checks (docs/retail-ui.md section 21.2.1): a speaker in the player id range says a line or tells the player one, so the windows' tagged names, the
// reply target and the masks can be checked offline. PLACEHOLDER content: the speaker is no real player.
internal sealed partial class StandInWorld
{
    /// <summary>The placeholder speaker's id: in the player range (0x50000001 to 0x6FFFFFFF) and none of the stand-in characters' (<see cref="StandInSessions.FirstCharacterGuid"/> and the next few).</summary>
    internal const uint ChatSpeakerGuid = 0x50000F06;

    /// <summary>The placeholder speaker's name.</summary>
    internal const string ChatSpeakerName = "Stand-in Player Speaker";

    /// <summary>A HearSpeech (0x02BB) from <paramref name="speaker"/>, as ACE's <c>GameMessageHearSpeech</c> writes it (text, sender name, sender id, chat type 2 Speech).</summary>
    internal void SayNow(string speaker, uint guid, string text) =>
        Later(sink => sink.OnSpeech(Context(sink), new SpeechMsg(text, speaker, guid, 2, null)));

    /// <summary>A Tell (game event 0x02BD) from <paramref name="sender"/> to the player, as ACE's <c>GameEventTell</c> writes it (text, sender name, sender id, target id, chat type 3 Tell, 0).</summary>
    internal void TellNow(string sender, uint guid, string text) =>
        Later(sink =>
        {
            var self = _reducer.State.Self.Guid;
            sink.OnTell(Context(sink), new GameEventHeader(self, 0, 0x02BD), new TellEvent(text, sender, guid, self, 3, 0));
        });
}

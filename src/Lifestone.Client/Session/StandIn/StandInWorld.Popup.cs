using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.StandIn;

// The server's pop-up (GameEvent 0x0004, one String16L, as ACE's GameEventPopupString writes it; Lifestone's own sender, nothing ported): ACE sends one at a character's first login (WorldManager.cs 255-265) and from a quest's PopUp emote (EmoteManager.cs 1092-1096). The stand-in sends one
// only when a check asks (StandInServer.SendPopup), not at its world entry: a box over every offline review frame would change every other window's frames.
internal sealed partial class StandInWorld
{
    /// <summary>The stand-in's own pop-up text (a placeholder: ACE's come from the server's welcome text or a quest).</summary>
    internal const string StandInPopupText = "(stand-in pop-up) A message from the server, as ACE sends one at a first login or from a quest.";

    /// <summary>How many pop-ups the stand-in sent.</summary>
    internal int PopupsSent { get; private set; }

    /// <summary>GameEvent 0x0004 with <paramref name="text"/>, a stand-in delay from now.</summary>
    internal void SendPopup(string text) => Later(sink =>
    {
        AnswerLog.Add("0004");
        PopupsSent++;
        sink.OnPopup(Context(sink), Header(GameEventTypes.PopupString), new PopupEvent(text));
    });
}

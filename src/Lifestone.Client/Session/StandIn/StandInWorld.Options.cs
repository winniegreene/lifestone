// Re-expresses ACEmulator/ACE@95ef426d Source/ACE.Server/Network/GameAction/Actions/GameActionSetSingleCharacterOption.cs (Handle) and WorldObjects/Player_Character.cs (SetCharacterOption)
// (AGPL-3.0) [with changes: the stand-in has no other players, so the look ACE re-sends for ShowHelm and ShowCloak is not sent and appear offline hides the player from no one].
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.StandIn;

internal sealed partial class StandInWorld
{
    private bool _singleOptionLogged;

    /// <summary>The single options (GameAction 0x0005) the stand-in took, in order: retail's id and the value.</summary>
    internal List<(uint Option, bool Value)> SingleOptionSends { get; } = [];

    /// <summary>
    /// A SetSingleCharacterOption (0x0005), from <c>IAcSession.SendSetSingleCharacterOption</c> or the chat commands' allow-listed message: ACE stores the one bit (<c>Player.SetCharacterOption</c>)
    /// and answers nothing but a listen option's room line (<see cref="AnswerListenOption"/>); the stored words then ride the next description as a 0x01A1's do (<see cref="WithOptions"/>). The words
    /// start from those stored, or the character's server words when none were (session-local overrides never reach ACE). An id the option table does not know is recorded, changes nothing and
    /// logs <c>TODO(standin-single-option)</c> once.
    /// </summary>
    internal OutboundTicket SetSingleCharacterOption(uint option, bool value)
    {
        Note(GameActionTypes.SetSingleCharacterOption);
        SingleOptionSends.Add((option, value));
        if (PlayerOptionTable.ById(option) is not { } def)
        {
            if (!_singleOptionLogged)
            {
                _singleOptionLogged = true;
                _reducer.StandInLog.Warn(SessionLog.Category, $"TODO(standin-single-option): the stand-in maps no word bit for PlayerOption 0x{option:X2}; it is not stored");
            }

            return Ticket();
        }

        var q = _reducer.State.Self.Qualities;
        var words = StoredOptions ?? _reducer.LocalResponder?.StoredOptions ?? (q.ServerOptions1, q.ServerOptions2);
        if (def.Word == 1)
        {
            words.One = value ? words.One | def.Mask : words.One & ~def.Mask;
        }
        else
        {
            words.Two = value ? words.Two | def.Mask : words.Two & ~def.Mask;
        }

        StoredOptions = words;
        if (_reducer.LocalResponder is { } responder)
        {
            responder.StoredOptions = words;
        }

        AnswerListenOption(option, value);
        if (def == PlayerOptionTable.ShowHelm || def == PlayerOptionTable.ShowCloak)
        {
            Placeholder("s23-standin-helm-objdesc", "ACE re-sends the player's look (ObjDescEvent) for ShowHelm and ShowCloak; the stand-in stores the option and sends no look");
        }

        return Ticket();
    }
}

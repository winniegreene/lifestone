using System.Globalization;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.State;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// <see cref="IActionApi.SetCharacterOption"/>: GameAction 0x0005 {option, value}, as retail's <c>CM_Character::Event_PlayerOptionChangedEvent</c> (11.6096 0x006A2330) sends an auto-save
/// option, and ACE's <c>GameActionSetSingleCharacterOption</c> reads it (it answers nothing, and for the listen options joins or leaves the room with a 0x051B or 0x051C line). Once sent, the bit is
/// applied to the server's word alone (<see cref="SessionNotices.CharacterOptionSet"/>, as <c>CPlayerModule::OnChanged</c> 0x0059B8F0 changes the module before it sends); the session-local
/// overrides stay on top. Completes as <see cref="ActionOutcomeKind.Sent"/>. Lane Immediate.
/// </summary>
/// <remarks>
/// It goes before the player description too: the message carries the id and the value, not a word, and retail's player module sets and sends the option whenever it exists
/// (<c>gmRadarUI::ListenToElementMessage</c> 0x004D8210 toggles the lock then); ACE's <c>GameActionSetSingleCharacterOption</c> has no world guard. The description that follows replaces the words.
/// </remarks>
internal sealed class SetSingleOptionTracker(ActionHandle handle, uint option, bool value) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x0005 SetSingleCharacterOption option=" + ActionText.Hex(option) + " value=" + (value ? "1" : "0");

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) =>
        WorldTrackers.NotInWorld(api)
        ?? (PlayerOptionTable.ById(option) is null ? "unknown option id " + ActionText.Hex(option) : null);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        var def = PlayerOptionTable.ById(option)!;
        session!.SendSetSingleCharacterOption(option, value);
        api.ApplyLocal(SessionNotices.CharacterOptionSet, def.Mask, string.Create(CultureInfo.InvariantCulture, $"{def.Word}:{(value ? 1 : 0)}"));
        return new ActionOutcome(ActionOutcomeKind.Sent, 0, def.Name + "=" + (value ? "1" : "0"));
    }
}

using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// S05 chat-commands: which talk-focus rows of the main chat's menu are enabled (docs/retail-ui.md section 21.2), as <c>gmCCommunicationSystem::SetTalkFocusEnabled</c> (11.6096 0x00589EB0) is driven:
/// All always; Selected while there is a speakable target (<c>gmMainChatUI::SetSelected</c>, 0x004CE3A0); Fellows by the fellowship (S08 calls <see cref="SetEnabled"/>); Patron, Monarch and Vassals by
/// the allegiance tab (S07); Allegiance by the room tracker (a nonzero allegiance room, <c>Handle_Communication__Recv_ChatRoomTracker</c>, 0x0056F2A0); General to Society by
/// <c>EnableChatTalkFocuses</c> (0x0056F400: TurbineChat on and the room's listen option); Olthoi by <c>CPlayerSystem::IsOlthoi</c>. An Olthoi player has only All, Selected and Olthoi
/// (<c>gmMainChatUI::EnableSelection</c>, 0x004CED10). A disabled row is in state 0x0D, an enabled one in state 1; disabling the current focus falls back to All.
/// </summary>
public sealed class ChatTalkFocus
{
    /// <summary>The state of an enabled row.</summary>
    public const uint EnabledState = 1;

    /// <summary>The state of a disabled row (13).</summary>
    public const uint DisabledState = 0x0D;

    private readonly bool[] _group = new bool[14];

    /// <summary>True once the player chose the Allegiance focus (<c>SetWantsToBeInAllegChat</c>; never cleared by another choice, as retail).</summary>
    public bool WantsAllegianceChat { get; private set; }

    /// <summary>The fellowship and allegiance rows' enables, which other slices' windows drive: <see cref="TalkFocus.Fellows"/> (S08), <see cref="TalkFocus.Patron"/>, <see cref="TalkFocus.Monarch"/>, <see cref="TalkFocus.Vassals"/> (S07).</summary>
    public void SetEnabled(TalkFocus focus, bool enabled)
    {
        if (focus is TalkFocus.Fellows or TalkFocus.Patron or TalkFocus.Monarch or TalkFocus.Vassals)
        {
            _group[(int)focus] = enabled;
            GroupRowsDriven = true;
        }
    }

    /// <summary>True once a fellowship or allegiance window called <see cref="SetEnabled"/>; until then the four rows are disabled and the chat logs TODO(s05-focus-group-rows-s07-s08).</summary>
    public bool GroupRowsDriven { get; private set; }

    /// <summary>Notes a choice of the focus (the Allegiance row sets <see cref="WantsAllegianceChat"/>).</summary>
    public void Chose(TalkFocus focus)
    {
        if (focus == TalkFocus.Allegiance)
        {
            WantsAllegianceChat = true;
        }
    }

    /// <summary>True when the row of <paramref name="focus"/> may be chosen.</summary>
    /// <param name="focus">The row.</param>
    /// <param name="state">The session's state (the rooms, the options, the character list's TurbineChat flag).</param>
    /// <param name="hasTarget">True while there is a speakable target.</param>
    /// <param name="isOlthoi">True for an Olthoi player (<c>CPlayerSystem::IsOlthoi</c>, <see cref="ChatOlthoi.IsOlthoi"/>).</param>
    public bool IsEnabled(TalkFocus focus, GameState state, bool hasTarget, bool isOlthoi = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (isOlthoi && focus is not (TalkFocus.All or TalkFocus.Selected or TalkFocus.Olthoi))
        {
            return false;
        }

        var turbine = state.Characters.UseTurbineChat;
        var q = state.Self.Qualities;
        return focus switch
        {
            TalkFocus.All => true,
            TalkFocus.Selected => hasTarget,
            TalkFocus.Fellows or TalkFocus.Patron or TalkFocus.Monarch or TalkFocus.Vassals => _group[(int)focus],
            TalkFocus.Allegiance => state.ChatRooms.IsKnown && state.ChatRooms.AllegianceRoom != 0,
            TalkFocus.General => turbine && PlayerOptionTable.HearGeneralChat.IsOn(q),
            TalkFocus.Trade => turbine && PlayerOptionTable.HearTradeChat.IsOn(q),
            TalkFocus.Lfg => turbine && PlayerOptionTable.HearLFGChat.IsOn(q),
            TalkFocus.Roleplay => turbine && PlayerOptionTable.HearRoleplayChat.IsOn(q),
            TalkFocus.Society => turbine && PlayerOptionTable.HearSocietyChat.IsOn(q),
            TalkFocus.Olthoi => turbine && isOlthoi,
            _ => false,
        };
    }
}

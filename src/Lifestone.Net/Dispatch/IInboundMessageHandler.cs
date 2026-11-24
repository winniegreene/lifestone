using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Net.Dispatch;

/// <summary>
/// One callback per decoded server-to-client message; the single decode path that live play, replay and fixture tests
/// share (<see cref="InboundDispatcher"/>). Every member has a no-op default, so a handler implements only what it
/// needs.
/// </summary>
/// <remarks>
/// <para>Records own their data and may be kept. A <see cref="ReadOnlySpan{T}"/> argument is valid only during the
/// call. Small records come by <c>in</c>; records holding arrays or strings that a handler typically keeps come by
/// reference.</para>
/// <para>Called on the session's game thread, in delivery order (global by fragment sequence unless the session runs
/// with <see cref="Session.InboundOrder.Arrival"/>). Messages the dispatcher does not decode reach
/// <see cref="OnUnknown"/>, events it does not decode reach <see cref="OnGameEvent"/>, and bodies it cannot parse reach
/// <see cref="OnMalformed"/>: nothing is dropped silently.</para>
/// </remarks>
public interface IInboundMessageHandler
{
    // Login and character select.

    /// <summary>F658 CharacterList.</summary>
    void OnCharacterList(in InboundContext context, CharacterListMsg message)
    {
    }

    /// <summary>F7E1 ServerName.</summary>
    void OnServerName(in InboundContext context, in ServerNameMsg message)
    {
    }

    /// <summary>F7E5 DDD_Interrogation (the session answers it itself; handlers only observe).</summary>
    void OnDddInterrogation(in InboundContext context, DddInterrogationMsg message)
    {
    }

    /// <summary>F7E7 DDD_BeginDDD (a data mismatch).</summary>
    void OnDddBegin(in InboundContext context, in DddBeginMsg message)
    {
    }

    /// <summary>F7EA DDD_EndDDD (the data check is complete).</summary>
    void OnDddEnd(in InboundContext context)
    {
    }

    /// <summary>F643 CharacterCreateResponse (also the answer to CharacterRestore).</summary>
    void OnCharGenResponse(in InboundContext context, in CharGenResponseMsg message)
    {
    }

    /// <summary>F655 CharacterDelete acknowledgement (no payload).</summary>
    void OnCharacterDeleteAck(in InboundContext context)
    {
    }

    /// <summary>F659 CharacterError.</summary>
    void OnCharacterError(in InboundContext context, in CharacterErrorMsg message)
    {
    }

    /// <summary>F7DC AccountBoot.</summary>
    void OnAccountBoot(in InboundContext context, in AccountBootMsg message)
    {
    }

    /// <summary>F7C1 AccountBanned.</summary>
    void OnAccountBanned(in InboundContext context, in AccountBannedMsg message)
    {
    }

    /// <summary>F7DF CharacterEnterWorldServerReady (no payload).</summary>
    void OnEnterWorldServerReady(in InboundContext context)
    {
    }

    /// <summary>F746 PlayerCreate.</summary>
    void OnPlayerCreate(in InboundContext context, in PlayerCreateMsg message)
    {
    }

    /// <summary>F653 CharacterLogOff from the server (no payload).</summary>
    void OnCharacterLogOff(in InboundContext context)
    {
    }

    /// <summary>F7E0 ServerMessage (system chat; carries the server mod's <c>#lifestone/1</c> tool replies).</summary>
    void OnServerMessage(in InboundContext context, in ServerMessageMsg message)
    {
    }

    // World.

    /// <summary>F745 ObjectCreate (<paramref name="isUpdate"/> false) or F7DB UpdateObject (true, a forced re-create).</summary>
    void OnCreateObject(in InboundContext context, CreateObjectMsg message, bool isUpdate)
    {
    }

    /// <summary>F747 ObjectDelete.</summary>
    void OnDeleteObject(in InboundContext context, in DeleteObjectMsg message)
    {
    }

    /// <summary>F748 UpdatePosition.</summary>
    void OnUpdatePosition(in InboundContext context, in UpdatePositionMsg message)
    {
    }

    /// <summary>F74C UpdateMotion.</summary>
    void OnUpdateMotion(in InboundContext context, UpdateMotionMsg message)
    {
    }

    /// <summary>F74E VectorUpdate.</summary>
    void OnVectorUpdate(in InboundContext context, in VectorUpdateMsg message)
    {
    }

    /// <summary>F74B SetState.</summary>
    void OnSetState(in InboundContext context, in SetStateMsg message)
    {
    }

    /// <summary>F751 PlayerTeleport.</summary>
    void OnPlayerTeleport(in InboundContext context, in PlayerTeleportMsg message)
    {
    }

    /// <summary>F749 ParentEvent.</summary>
    void OnParentEvent(in InboundContext context, in ParentEventMsg message)
    {
    }

    /// <summary>F74A PickupEvent.</summary>
    void OnPickupEvent(in InboundContext context, in PickupEventMsg message)
    {
    }

    /// <summary>F625 ObjDescEvent.</summary>
    void OnObjDescEvent(in InboundContext context, ObjDescEventMsg message)
    {
    }

    /// <summary>F750 Sound.</summary>
    void OnSound(in InboundContext context, in SoundMsg message)
    {
    }

    /// <summary>F755 PlayEffect.</summary>
    void OnPlayEffect(in InboundContext context, in PlayEffectMsg message)
    {
    }

    // Chat.

    /// <summary>0x02BB HearSpeech and 0x02BC HearRangedSpeech.</summary>
    void OnSpeech(in InboundContext context, in SpeechMsg message)
    {
    }

    /// <summary>0x01E0 EmoteText and 0x01E2 SoulEmote.</summary>
    void OnEmote(in InboundContext context, in EmoteMsg message)
    {
    }

    // Game events (F7B0).

    /// <summary>GameEvent 0x02BD Tell.</summary>
    void OnTell(in InboundContext context, in GameEventHeader header, in TellEvent message)
    {
    }

    /// <summary>GameEvent 0x0004 PopupString.</summary>
    void OnPopup(in InboundContext context, in GameEventHeader header, in PopupEvent message)
    {
    }

    /// <summary>GameEvent 0x028A WeenieError and 0x028B WeenieErrorWithString.</summary>
    void OnWeenieError(in InboundContext context, in GameEventHeader header, in WeenieErrorEvent message)
    {
    }

    /// <summary>GameEvent 0x02EB CommunicationTransientString.</summary>
    void OnTransientString(in InboundContext context, in GameEventHeader header, in TransientStringEvent message)
    {
    }

    /// <summary>GameEvent 0x01C7 UseDone.</summary>
    void OnUseDone(in InboundContext context, in GameEventHeader header, in UseDoneEvent message)
    {
    }

    /// <summary>GameEvent 0x01C0 UpdateHealth.</summary>
    void OnUpdateHealth(in InboundContext context, in GameEventHeader header, in UpdateHealthEvent message)
    {
    }

    /// <summary>GameEvent 0x0013 PlayerDescription.</summary>
    void OnPlayerDescription(in InboundContext context, in GameEventHeader header, PlayerDescriptionMsg message)
    {
    }

    /// <summary>A game event the dispatcher does not decode; <paramref name="payload"/> follows the 12-byte header.</summary>
    void OnGameEvent(in InboundContext context, in GameEventHeader header, ReadOnlySpan<byte> payload)
    {
    }

    // The player's own updates.

    /// <summary>A PrivateUpdate message (property, attribute, vital or skill).</summary>
    void OnPrivateUpdate(in InboundContext context, in PrivateUpdateMsg message)
    {
    }

    // M3 1.2 s0: inventory, wield, combat notifications, magic and admin messages (append-only).

    /// <summary>GM 0x0024 InventoryRemoveObject.</summary>
    void OnInventoryRemoveObject(in InboundContext context, in InventoryRemoveObjectMsg message)
    {
    }

    /// <summary>GM 0x0197 SetStackSize.</summary>
    void OnSetStackSize(in InboundContext context, in SetStackSizeMsg message)
    {
    }

    /// <summary>GM 0x019E PlayerKilled.</summary>
    void OnPlayerKilled(in InboundContext context, in PlayerKilledMsg message)
    {
    }

    /// <summary>GM 0x02CE PublicUpdatePropertyInt.</summary>
    void OnPublicUpdatePropertyInt(in InboundContext context, in PublicUpdatePropertyIntMsg message)
    {
    }

    /// <summary>GM 0x02DA PublicUpdateInstanceId.</summary>
    void OnPublicUpdateInstanceId(in InboundContext context, in PublicUpdateInstanceIdMsg message)
    {
    }

    /// <summary>GM 0xEA60 AdminEnvirons.</summary>
    void OnAdminEnvirons(in InboundContext context, in AdminEnvironsMsg message)
    {
    }

    /// <summary>GameEvent 0x0022 InventoryPutObjInContainer.</summary>
    void OnInventoryPutObjInContainer(in InboundContext context, in GameEventHeader header, in InventoryPutObjInContainerEvent message)
    {
    }

    /// <summary>GameEvent 0x0023 WieldObject.</summary>
    void OnWieldObject(in InboundContext context, in GameEventHeader header, in WieldObjectEvent message)
    {
    }

    /// <summary>GameEvent 0x019A InventoryPutObjectIn3D.</summary>
    void OnInventoryPutObjectIn3D(in InboundContext context, in GameEventHeader header, in InventoryPutObjectIn3DEvent message)
    {
    }

    /// <summary>GameEvent 0x00A0 InventoryServerSaysFailed.</summary>
    void OnInventoryServerSaysFailed(in InboundContext context, in GameEventHeader header, in InventoryServerSaysFailedEvent message)
    {
    }

    /// <summary>GameEvent 0x01AC VictimNotification.</summary>
    void OnVictimNotification(in InboundContext context, in GameEventHeader header, in VictimNotificationEvent message)
    {
    }

    /// <summary>GameEvent 0x01AD KillerNotification.</summary>
    void OnKillerNotification(in InboundContext context, in GameEventHeader header, in KillerNotificationEvent message)
    {
    }

    /// <summary>GameEvent 0x01B1 AttackerNotification.</summary>
    void OnAttackerNotification(in InboundContext context, in GameEventHeader header, in AttackerNotificationEvent message)
    {
    }

    /// <summary>GameEvent 0x01B2 DefenderNotification.</summary>
    void OnDefenderNotification(in InboundContext context, in GameEventHeader header, in DefenderNotificationEvent message)
    {
    }

    /// <summary>GameEvent 0x01B3 EvasionAttackerNotification.</summary>
    void OnEvasionAttackerNotification(in InboundContext context, in GameEventHeader header, in EvasionAttackerNotificationEvent message)
    {
    }

    /// <summary>GameEvent 0x01B4 EvasionDefenderNotification.</summary>
    void OnEvasionDefenderNotification(in InboundContext context, in GameEventHeader header, in EvasionDefenderNotificationEvent message)
    {
    }

    /// <summary>GameEvent 0x02C1 MagicUpdateSpell.</summary>
    void OnMagicUpdateSpell(in InboundContext context, in GameEventHeader header, in MagicUpdateSpellEvent message)
    {
    }

    /// <summary>GameEvent 0x01A8 MagicRemoveSpell (retail gap S09).</summary>
    void OnMagicRemoveSpell(in InboundContext context, in GameEventHeader header, in MagicRemoveSpellEvent message)
    {
    }

    /// <summary>GameEvent 0x02C2 MagicUpdateEnchantment.</summary>
    void OnMagicUpdateEnchantment(in InboundContext context, in GameEventHeader header, in MagicUpdateEnchantmentEvent message)
    {
    }

    /// <summary>GameEvent 0x02C3 MagicRemoveEnchantment.</summary>
    void OnMagicRemoveEnchantment(in InboundContext context, in GameEventHeader header, in MagicRemoveEnchantmentEvent message)
    {
    }

    /// <summary>GameEvent 0x02C4 MagicUpdateMultipleEnchantments (ACE never sends it).</summary>
    void OnMagicUpdateMultipleEnchantments(in InboundContext context, in GameEventHeader header, in MagicUpdateMultipleEnchantmentsEvent message)
    {
    }

    /// <summary>GameEvent 0x02C5 MagicRemoveMultipleEnchantments (ACE never sends it).</summary>
    void OnMagicRemoveMultipleEnchantments(in InboundContext context, in GameEventHeader header, in MagicRemoveMultipleEnchantmentsEvent message)
    {
    }

    /// <summary>GameEvent 0x02C6 MagicPurgeEnchantments (no payload).</summary>
    void OnMagicPurgeEnchantments(in InboundContext context, in GameEventHeader header, in MagicPurgeEnchantmentsEvent message)
    {
    }

    /// <summary>GameEvent 0x02C7 MagicDispelEnchantment.</summary>
    void OnMagicDispelEnchantment(in InboundContext context, in GameEventHeader header, in MagicDispelEnchantmentEvent message)
    {
    }

    /// <summary>GameEvent 0x02C8 MagicDispelMultipleEnchantments.</summary>
    void OnMagicDispelMultipleEnchantments(in InboundContext context, in GameEventHeader header, in MagicDispelMultipleEnchantmentsEvent message)
    {
    }

    /// <summary>GameEvent 0x0312 MagicPurgeBadEnchantments (no payload).</summary>
    void OnMagicPurgeBadEnchantments(in InboundContext context, in GameEventHeader header, in MagicPurgeBadEnchantmentsEvent message)
    {
    }

    /// <summary>GameEvent 0x01A7 AttackDone {u32 WeenieError} (M4 1.2 s0).</summary>
    void OnAttackDone(in InboundContext context, in GameEventHeader header, in AttackDoneEvent message)
    {
    }

    /// <summary>GameEvent 0x01B8 CombatCommenceAttack (no payload; M4 1.2 s0).</summary>
    void OnCommenceAttack(in InboundContext context, in GameEventHeader header, in CommenceAttackEvent message)
    {
    }

    /// <summary>GameEvent 0x0196 ViewContents {u32 container, u32 count, count x {u32 item, u32 ContainerType}} (M4 2.1 s0).</summary>
    void OnViewContents(in InboundContext context, in GameEventHeader header, in ViewContentsEvent message)
    {
    }

    /// <summary>GameEvent 0x0052 CloseGroundContainer {u32 container} (M4 2.1 s0).</summary>
    void OnCloseGroundContainer(in InboundContext context, in GameEventHeader header, in CloseGroundContainerEvent message)
    {
    }

    /// <summary>
    /// GameEvent 0x0062 ApproachVendor (M4 3.2 s0): the vendor a Use opened, its trade rules and its whole stock; also sent again
    /// after each buy. A stack of <see cref="VendorEntry.Unlimited"/> (-1) is unlimited supply, never 0.
    /// </summary>
    void OnApproachVendor(in InboundContext context, in GameEventHeader header, VendorApproachMsg message)
    {
    }

    /// <summary>
    /// GameEvent 0x00C9 IdentifyObjectResponse (M4 3.2 s0): the answer to an Identify, with the sections its flags announce;
    /// <see cref="IdentifyResponseMsg.Success"/> false is a result, not an error (ACE still sends the tables).
    /// </summary>
    void OnIdentifyResponse(in InboundContext context, in GameEventHeader header, IdentifyResponseMsg message)
    {
    }

    // Retail-gap S07 (allegiance): the allegiance events.

    /// <summary>GameEvent 0x0020 AllegianceUpdate: the player's allegiance profile (retail-gap S07).</summary>
    void OnAllegianceUpdate(in InboundContext context, in GameEventHeader header, AllegianceUpdateMsg message)
    {
    }

    /// <summary>GameEvent 0x0003 AllegianceUpdateAborted {u32 error} (retail-gap S07; ACE never sends it).</summary>
    void OnAllegianceUpdateAborted(in InboundContext context, in GameEventHeader header, in AllegianceUpdateAbortedEvent message)
    {
    }

    /// <summary>GameEvent 0x01C8 AllegianceAllegianceUpdateDone {u32 error} (retail-gap S07).</summary>
    void OnAllegianceUpdateDone(in InboundContext context, in GameEventHeader header, in AllegianceUpdateDoneEvent message)
    {
    }

    /// <summary>GameEvent 0x027A AllegianceLoginNotificationEvent {u32 member, u32 logged in} (retail-gap S07).</summary>
    void OnAllegianceLoginNotification(in InboundContext context, in GameEventHeader header, in AllegianceLoginNotificationEvent message)
    {
    }

    /// <summary>GameEvent 0x027C AllegianceInfoResponse {u32 target, AllegianceProfile} (retail-gap S07).</summary>
    void OnAllegianceInfoResponse(in InboundContext context, in GameEventHeader header, AllegianceInfoResponseMsg message)
    {
    }

    /// <summary>GameEvent 0x01EA PingResponse, no payload: the answer to a PingRequest (the link status page times it).</summary>
    void OnPingResponse(in InboundContext context, in GameEventHeader header)
    {
    }

    /// <summary>GameEvent 0x02C9 to 0x02CC: a portal storm's stage (ACE sends them only from <c>/portalstorm</c>).</summary>
    void OnPortalStorm(in InboundContext context, in GameEventHeader header, in PortalStormEvent storm)
    {
    }

    // M6 villa: the housing events (decoded even where nothing acts on them yet).

    /// <summary>GameEvent 0x021D HouseProfile: the guardian a Use opened and the dwelling's terms (M6 villa).</summary>
    void OnHouseProfile(in InboundContext context, in GameEventHeader header, HouseProfileMsg message)
    {
    }

    /// <summary>GameEvent 0x0225 HouseData: the house the player or the account owns (M6 villa).</summary>
    void OnHouseData(in InboundContext context, in GameEventHeader header, HouseDataMsg message)
    {
    }

    /// <summary>GameEvent 0x0226 HouseStatus {u32 notice}: no house, or an eviction (M6 villa).</summary>
    void OnHouseStatus(in InboundContext context, in GameEventHeader header, in HouseStatusEvent message)
    {
    }

    /// <summary>GameEvent 0x0075 StartBarber {16 u32}: the server seats the player at the barber (ACE <c>Player.StartBarber</c>).</summary>
    void OnStartBarber(in InboundContext context, in GameEventHeader header, in StartBarberEvent message)
    {
    }

    /// <summary>GameEvent 0x0227 UpdateRentTime {u32 time} (M6 villa; ACE never sends it).</summary>
    void OnUpdateRentTime(in InboundContext context, in GameEventHeader header, in UpdateRentTimeEvent message)
    {
    }

    /// <summary>GameEvent 0x0228 UpdateRentPayment {rent list} (M6 villa; ACE never sends it).</summary>
    void OnUpdateRentPayment(in InboundContext context, in GameEventHeader header, UpdateRentPaymentMsg message)
    {
    }

    /// <summary>GameEvent 0x0248 HouseUpdateRestrictions: a house's access list (M6 villa).</summary>
    void OnHouseRestrictions(in InboundContext context, in GameEventHeader header, HouseRestrictionsMsg message)
    {
    }

    /// <summary>GameEvent 0x0259 HouseTransaction {u32 notice} (M6 villa; ACE never sends it).</summary>
    void OnHouseTransaction(in InboundContext context, in GameEventHeader header, in HouseTransactionEvent message)
    {
    }

    /// <summary>GameEvent 0x0271 AvailableHouses: the answer to <c>/house available</c> (M6 villa).</summary>
    void OnAvailableHouses(in InboundContext context, in GameEventHeader header, AvailableHousesMsg message)
    {
    }

    // Retail-gap S12: the books page's answers (docs/retail-ui.md section 23.19).

    /// <summary>GameEvent 0x00B4 BookDataResponse: a book opened by a Use, or sent again for a BookData (retail-gap S12).</summary>
    void OnBookData(in InboundContext context, in GameEventHeader header, BookDataMsg message)
    {
    }

    /// <summary>GameEvent 0x00B5 BookModifyPageResponse (ACE sends success true whatever happened; retail drops it; retail-gap S12).</summary>
    void OnBookModifyPageResponse(in InboundContext context, in GameEventHeader header, in BookPageAnswer message)
    {
    }

    /// <summary>GameEvent 0x00B6 BookAddPageResponse: the page a BookAddPage appended (retail-gap S12).</summary>
    void OnBookAddPageResponse(in InboundContext context, in GameEventHeader header, in BookPageAnswer message)
    {
    }

    /// <summary>GameEvent 0x00B7 BookDeletePageResponse (retail's window ignores it; retail-gap S12).</summary>
    void OnBookDeletePageResponse(in InboundContext context, in GameEventHeader header, in BookPageAnswer message)
    {
    }

    /// <summary>GameEvent 0x00B8 BookPageDataResponse: one page's text, the answer to a BookPageData (retail-gap S12).</summary>
    void OnBookPageData(in InboundContext context, in GameEventHeader header, BookPageDataMsg message)
    {
    }

    // Chess (the mini-game page, page 9): the six game events (docs/protocol.md section 5.9).

    /// <summary>GameEvent 0x0281 JoinGameResponse {u32 board, i32 team}: the team the player joined, -1 refused.</summary>
    void OnChessJoinResponse(in InboundContext context, in GameEventHeader header, in ChessJoinResponseEvent message)
    {
    }

    /// <summary>GameEvent 0x0282 StartGame {u32 board, i32 team}: the game began, and who moves first.</summary>
    void OnChessStartGame(in InboundContext context, in GameEventHeader header, in ChessStartGameEvent message)
    {
    }

    /// <summary>GameEvent 0x0283 MoveResponse {u32 board, i32 result}: the server's answer to the player's move.</summary>
    void OnChessMoveResponse(in InboundContext context, in GameEventHeader header, in ChessMoveResponseEvent message)
    {
    }

    /// <summary>GameEvent 0x0284 OpponentTurn {u32 board, i32 team, GameMoveData}: the opponent's move.</summary>
    void OnChessOpponentTurn(in InboundContext context, in GameEventHeader header, in ChessOpponentTurnEvent message)
    {
    }

    /// <summary>GameEvent 0x0285 OpponentStalemateState {u32 board, i32 team, i32 on}: the opponent offers or withdraws a stalemate.</summary>
    void OnChessOpponentStalemate(in InboundContext context, in GameEventHeader header, in ChessOpponentStalemateEvent message)
    {
    }

    /// <summary>GameEvent 0x028C GameOver {u32 board, i32 winner}: the game ended.</summary>
    void OnChessGameOver(in InboundContext context, in GameEventHeader header, in ChessGameOverEvent message)
    {
    }

    // Quest page e1: the contract trackers.

    // Retail-gap S08: the fellowship (docs/protocol.md section 5.8).

    /// <summary>GameEvent 0x02BE FellowshipFullUpdate: the whole fellowship (retail-gap S08).</summary>
    void OnFellowshipFullUpdate(in InboundContext context, in GameEventHeader header, FellowshipFullUpdateMsg message)
    {
    }

    /// <summary>GameEvent 0x02C0 FellowshipUpdateFellow {u32 guid, fellow, u32 update type}: one fellow added or changed (retail-gap S08).</summary>
    void OnFellowshipUpdateFellow(in InboundContext context, in GameEventHeader header, in FellowshipUpdateFellowEvent message)
    {
    }

    /// <summary>GameEvent 0x02BF FellowshipDisband (no payload; retail-gap S08).</summary>
    void OnFellowshipDisband(in InboundContext context, in GameEventHeader header)
    {
    }

    /// <summary>GameEvent 0x00A3 FellowshipQuit {u32 guid} (retail-gap S08).</summary>
    void OnFellowshipQuit(in InboundContext context, in GameEventHeader header, in FellowshipMemberEvent message)
    {
    }

    /// <summary>GameEvent 0x00A4 FellowshipDismiss {u32 guid} (retail-gap S08).</summary>
    void OnFellowshipDismiss(in InboundContext context, in GameEventHeader header, in FellowshipMemberEvent message)
    {
    }

    /// <summary>GameEvent 0x01C9 FellowUpdateDone or 0x01CA FellowStatsDone (<paramref name="eventType"/>; retail does nothing visible with them; retail-gap S08).</summary>
    void OnFellowshipUpdateDone(in InboundContext context, in GameEventHeader header, uint eventType)
    {
    }

    /// <summary>GameEvent 0x0314 SendClientContractTrackerTable: every contract the player holds (sent at world entry; quest page e1).</summary>
    void OnContractTrackerTable(in InboundContext context, in GameEventHeader header, ContractTrackerTableMsg message)
    {
    }

    /// <summary>GameEvent 0x0315 SendClientContractTracker {tracker, u32 delete, u32 set as display}: one contract added, changed or removed (quest page e1).</summary>
    void OnContractTracker(in InboundContext context, in GameEventHeader header, in ContractTrackerEvent message)
    {
    }

    /// <summary>GameEvent 0x02B4 SalvageOperationsResult: what a salvage (GameAction 0x027D) obtained, one event per skill.</summary>
    void OnSalvageResults(in InboundContext context, in GameEventHeader header, SalvageResultsMsg message)
    {
    }

    // Secure trade.

    /// <summary>GameEvent 0x01FD RegisterTrade {initiator, partner, stamp}: a trade opened (retail <c>ClientTradeSystem::Handle_Trade__Recv_RegisterTrade</c> 0x0056EE00).</summary>
    void OnRegisterTrade(in InboundContext context, in GameEventHeader header, in RegisterTradeEvent message)
    {
    }

    /// <summary>GameEvent 0x01FE OpenTrade {source} (ACE never sends it; retail's window has no handler).</summary>
    void OnOpenTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message)
    {
    }

    /// <summary>GameEvent 0x01FF CloseTrade {reason}: the trade ended (retail <c>Handle_Trade__Recv_CloseTrade</c> 0x0056EBE0).</summary>
    void OnCloseTrade(in InboundContext context, in GameEventHeader header, in CloseTradeEvent message)
    {
    }

    /// <summary>GameEvent 0x0200 AddToTrade {item, side, slot}: an item joined one side's list.</summary>
    void OnAddToTrade(in InboundContext context, in GameEventHeader header, in AddToTradeEvent message)
    {
    }

    /// <summary>GameEvent 0x0201 RemoveFromTrade {item, side} (ACE never sends it).</summary>
    void OnRemoveFromTrade(in InboundContext context, in GameEventHeader header, in RemoveFromTradeEvent message)
    {
    }

    /// <summary>GameEvent 0x0202 AcceptTrade {source}: a side accepted (source 0 clears the receiver's own acceptance).</summary>
    void OnAcceptTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message)
    {
    }

    /// <summary>GameEvent 0x0203 DeclineTrade {source}: a side withdrew its acceptance.</summary>
    void OnDeclineTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message)
    {
    }

    /// <summary>GameEvent 0x0205 ResetTrade {source}: both lists emptied.</summary>
    void OnResetTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message)
    {
    }

    /// <summary>GameEvent 0x0207 TradeFailure {item, WeenieError}: an add was refused.</summary>
    void OnTradeFailure(in InboundContext context, in GameEventHeader header, in TradeFailureEvent message)
    {
    }

    /// <summary>GameEvent 0x0208 ClearTradeAcceptance (no payload): both acceptances and the window's lists cleared.</summary>
    void OnClearTradeAcceptance(in InboundContext context, in GameEventHeader header)
    {
    }

    // M5 6 w1: the confirmation dialog, the login notices and the property updates.

    /// <summary>GameEvent 0x0274 CharacterConfirmationRequest {u32 type, u32 context, String16L text} (M5 6 w1).</summary>
    void OnConfirmationRequest(in InboundContext context, in GameEventHeader header, ConfirmationRequestEvent message)
    {
    }

    /// <summary>GameEvent 0x0276 CharacterConfirmationDone {u32 type, u32 context} (M5 6 w1).</summary>
    void OnConfirmationDone(in InboundContext context, in GameEventHeader header, in ConfirmationDoneEvent message)
    {
    }

    /// <summary>GameEvent 0x0295 SetTurbineChatChannels, ten u32 (M5 6 w1; the login notice the reducer logs and ignores).</summary>
    void OnTurbineChatChannels(in InboundContext context, in GameEventHeader header, TurbineChatChannelsEvent message)
    {
    }

    /// <summary>Message 0xF7DE TurbineChat, a room's line or the answer to the player's own (<see cref="TurbineChatCodec"/>).</summary>
    void OnTurbineChat(in InboundContext context, TurbineChatMsg message)
    {
    }

    /// <summary>GameEvent 0x0147 ChannelBroadcast {u32 channel, String16L sender, String16L text}.</summary>
    void OnChannelBroadcast(in InboundContext context, in GameEventHeader header, ChannelBroadcastEvent message)
    {
    }

    /// <summary>GameEvent 0x01C3 QueryAgeResponse {String16L target, String16L age}.</summary>
    void OnQueryAgeResponse(in InboundContext context, in GameEventHeader header, QueryAgeResponseEvent message)
    {
    }

    /// <summary>GameEvent 0x01F4 SetSquelchDB.</summary>
    void OnSetSquelchDb(in InboundContext context, in GameEventHeader header, SquelchDbEvent message)
    {
    }

    /// <summary>GameEvent 0x0029 CharacterTitle (M5 6 w1): the title table the reducer keeps (retail-gap S15, the character titles tab).</summary>
    void OnCharacterTitle(in InboundContext context, in GameEventHeader header, CharacterTitleEvent message)
    {
    }

    /// <summary>GameEvent 0x002B AddOrSetCharacterTitle {u32 title, u32 set as display}: a title gained, or the display title changed (retail-gap S15).</summary>
    void OnAddOrSetCharacterTitle(in InboundContext context, in GameEventHeader header, AddOrSetCharacterTitleEvent message)
    {
    }

    /// <summary>GameEvent 0x0021 FriendsListUpdate (M5 6 w1; the friends tab's list).</summary>
    void OnFriendsListUpdate(in InboundContext context, in GameEventHeader header, FriendsListUpdateEvent message)
    {
    }

    /// <summary>GM 0x02D2 PublicUpdatePropertyBool (M5 6 w1).</summary>
    void OnPublicPropertyBool(in InboundContext context, in PublicPropertyUpdate<bool> message)
    {
    }

    /// <summary>GM 0x02D0 PublicUpdatePropertyInt64 (M5 6 w1).</summary>
    void OnPublicPropertyInt64(in InboundContext context, in PublicPropertyUpdate<long> message)
    {
    }

    /// <summary>GM 0x02D4 PublicUpdatePropertyFloat (M5 6 w1).</summary>
    void OnPublicPropertyFloat(in InboundContext context, in PublicPropertyUpdate<double> message)
    {
    }

    /// <summary>GM 0x02D6 PublicUpdatePropertyString (M5 6 w1).</summary>
    void OnPublicPropertyString(in InboundContext context, in PublicPropertyUpdate<string> message)
    {
    }

    /// <summary>GM 0x02D8 PublicUpdatePropertyDataId (M5 6 w1; ACE sends it for tailoring and core plating).</summary>
    void OnPublicPropertyDataId(in InboundContext context, in PublicPropertyUpdate<uint> message)
    {
    }

    /// <summary>GM 0x02D1 PrivateUpdatePropertyBool (M5 6 w1; the player's own, e.g. Afk after <c>/afk</c>).</summary>
    void OnPrivatePropertyBool(in InboundContext context, in PrivatePropertyUpdate<bool> message)
    {
    }

    /// <summary>GM 0x02D9 PrivateUpdatePropertyInstanceId (M5 6 w1; CurrentAttacker in a fight).</summary>
    void OnPrivatePropertyInstanceId(in InboundContext context, in PrivatePropertyUpdate<uint> message)
    {
    }

    /// <summary>GM 0x02D7 PrivateUpdatePropertyDataId (M5 6 w1; ACE sends the player's MotionTable this way).</summary>
    void OnPrivatePropertyDataId(in InboundContext context, in PrivatePropertyUpdate<uint> message)
    {
    }

    /// <summary>GM 0x02DB PrivateUpdatePosition (M5 6 w1; one of the player's stored positions, e.g. LastOutsideDeath).</summary>
    void OnPrivatePosition(in InboundContext context, PrivatePositionUpdate message)
    {
    }

    // Everything else.

    /// <summary>A message the dispatcher does not decode; <paramref name="body"/> is the whole message, opcode included.</summary>
    void OnUnknown(in InboundContext context, uint opcode, ReadOnlySpan<byte> body)
    {
    }

    /// <summary>
    /// A message whose body could not be parsed (truncated, trailing bytes, an undocumented layout). Nothing was
    /// decoded from it. <paramref name="opcode"/> is 0 when the body is shorter than an opcode.
    /// </summary>
    void OnMalformed(in InboundContext context, uint opcode, int length, string reason)
    {
    }
}

namespace Lifestone.Net.Messages;

/// <summary>
/// The top-level message opcodes M2 speaks (docs/protocol.md §5.1, plus the chat, event and self opcodes m2-plan §1.6
/// item 24 adds). The first u32 of every reassembled message.
/// </summary>
public static class MessageOpcodes
{
    /// <summary>S→C EmoteText.</summary>
    public const uint EmoteText = 0x01E0;

    /// <summary>S→C SoulEmote.</summary>
    public const uint SoulEmote = 0x01E2;

    /// <summary>S→C HearSpeech.</summary>
    public const uint HearSpeech = 0x02BB;

    /// <summary>S→C HearRangedSpeech.</summary>
    public const uint HearRangedSpeech = 0x02BC;

    /// <summary>S→C PrivateUpdatePropertyInt.</summary>
    public const uint PrivateUpdatePropertyInt = 0x02CD;

    /// <summary>S→C PrivateUpdatePropertyInt64.</summary>
    public const uint PrivateUpdatePropertyInt64 = 0x02CF;

    /// <summary>S→C PrivateUpdateSkill.</summary>
    public const uint PrivateUpdateSkill = 0x02DD;

    /// <summary>S→C PrivateUpdateAttribute.</summary>
    public const uint PrivateUpdateAttribute = 0x02E3;

    /// <summary>S→C PrivateUpdateVital (ranks, start, experience and current value).</summary>
    public const uint PrivateUpdateVital = 0x02E7;

    /// <summary>S→C PrivateUpdateAttribute2ndLevel (a vital's current value only).</summary>
    public const uint PrivateUpdateAttribute2ndLevel = 0x02E9;

    /// <summary>S→C InventoryRemoveObject (ACE <c>GameMessageInventoryRemoveObject</c>; M3 1.2 s0).</summary>
    public const uint InventoryRemoveObject = 0x0024;

    /// <summary>S→C SetStackSize (ACE <c>GameMessageSetStackSize</c>; M3 1.2 s0).</summary>
    public const uint SetStackSize = 0x0197;

    /// <summary>S→C PlayerKilled (ACE <c>GameMessagePlayerKilled</c>; M3 1.2 s0).</summary>
    public const uint PlayerKilled = 0x019E;

    /// <summary>S→C PublicUpdatePropertyInt (ACE <c>GameMessagePublicUpdatePropertyInt</c>; M3 1.2 s0).</summary>
    public const uint PublicUpdatePropertyInt = 0x02CE;

    /// <summary>S→C PublicUpdateInstanceId (ACE <c>GameMessagePublicUpdateInstanceID</c>; M3 1.2 s0).</summary>
    public const uint PublicUpdateInstanceId = 0x02DA;

    /// <summary>S→C PublicUpdatePropertyInt64 {u8 sequence, u32 object, u32 key, i64 value} (ACE <c>GameMessagePublicUpdatePropertyInt64</c>; M5 6 w1).</summary>
    public const uint PublicUpdatePropertyInt64 = 0x02D0;

    /// <summary>S→C PrivateUpdatePropertyBool {u8 sequence, u32 key, u32 value} (ACE <c>GameMessagePrivateUpdatePropertyBool</c>; M5 6 w1).</summary>
    public const uint PrivateUpdatePropertyBool = 0x02D1;

    /// <summary>S→C PublicUpdatePropertyBool {u8 sequence, u32 object, u32 key, u32 value} (ACE <c>GameMessagePublicUpdatePropertyBool</c>; M5 6 w1).</summary>
    public const uint PublicUpdatePropertyBool = 0x02D2;

    /// <summary>S→C PrivateUpdatePropertyFloat. ACE never sends it (the class <c>GameMessagePrivateUpdatePropertyFloat</c> has no caller at 95ef426d), so there is no decoder: it reaches OnUnknown (M5 6 w1).</summary>
    public const uint PrivateUpdatePropertyFloat = 0x02D3;

    /// <summary>S→C PublicUpdatePropertyFloat {u8 sequence, u32 object, u32 key, f64 value} (ACE <c>GameMessagePublicUpdatePropertyFloat</c>; M5 6 w1).</summary>
    public const uint PublicUpdatePropertyFloat = 0x02D4;

    /// <summary>S→C PrivateUpdatePropertyString. ACE never sends it (the class <c>GameMessagePrivateUpdatePropertyString</c> has no caller at 95ef426d), so there is no decoder: it reaches OnUnknown (M5 6 w1).</summary>
    public const uint PrivateUpdatePropertyString = 0x02D5;

    /// <summary>S→C PublicUpdatePropertyString {u8 sequence, u32 key, u32 object, pad, String16L value}: the key comes BEFORE the object here, unlike the other public updates (ACE <c>GameMessagePublicUpdatePropertyString</c>; M5 6 w1).</summary>
    public const uint PublicUpdatePropertyString = 0x02D6;

    /// <summary>S→C PrivateUpdatePropertyDataId {u8 sequence, u32 key, u32 value} (ACE <c>GameMessagePrivateUpdateDataID</c>, sent for a player's MotionTable at <c>Player_Character.cs:556</c>; M5 6 w1).</summary>
    public const uint PrivateUpdatePropertyDataId = 0x02D7;

    /// <summary>S→C PublicUpdatePropertyDataId {u8 sequence, u32 object, u32 key, u32 value} (ACE <c>GameMessagePublicUpdatePropertyDataID</c>, sent by <c>Player.UpdateProperty(obj, PropertyDataId, ...)</c>, <c>Player_Properties.cs:1165</c>, for tailoring and core plating; the lead's capture note said ACE never sends it, but it does; M5 6 w1).</summary>
    public const uint PublicUpdatePropertyDataId = 0x02D8;

    /// <summary>S→C PrivateUpdatePosition {u8 sequence, u32 position type, 32-byte position} (ACE <c>GameMessagePrivateUpdatePosition</c>; seen in the recordings once, LastOutsideDeath; M5 6 w1).</summary>
    public const uint PrivateUpdatePosition = 0x02DB;

    /// <summary>S→C PrivateUpdatePropertyInstanceId {u8 sequence, u32 key, u32 value} (ACE <c>GameMessagePrivateUpdateInstanceID</c>; CurrentAttacker in a fight; M5 6 w1).</summary>
    public const uint PrivateUpdatePropertyInstanceId = 0x02D9;

    /// <summary>S→C AdminEnvirons (ACE <c>GameMessageAdminEnvirons</c>; M3 1.2 s0).</summary>
    public const uint AdminEnvirons = 0xEA60;

    /// <summary>C→S and S→C TurbineChat, the chat rooms' blob (ACE <c>TurbineChatHandler.TurbineChatReceived</c>, <c>GameMessageTurbineChat</c>; retail <c>CCommunicationSystem::CSendToTurbineRoomByID</c>, 11.6096 0x00556F00; S05 chat-commands).</summary>
    public const uint TurbineChat = 0xF7DE;

    /// <summary>C→S the old friends command (ACE <c>FriendsOldHandler</c>, which answers a system line; retail <c>Proto_UI::SendFriendsCommand</c>, 11.6096 0x00547810, sent by <c>/friends old</c>).</summary>
    public const uint FriendsOld = 0xF7CD;

    /// <summary>S→C ObjDescEvent.</summary>
    public const uint ObjDescEvent = 0xF625;

    /// <summary>S→C CharacterCreateResponse, also the answer to CharacterRestore.</summary>
    public const uint CharacterCreateResponse = 0xF643;

    /// <summary>C→S and S→C CharacterLogOff.</summary>
    public const uint CharacterLogOff = 0xF653;

    /// <summary>C→S CharacterDelete {account, list index}; S→C the same opcode, empty, as the acknowledgement.</summary>
    public const uint CharacterDelete = 0xF655;

    /// <summary>C→S CharacterCreate.</summary>
    public const uint CharacterCreate = 0xF656;

    /// <summary>C→S CharacterEnterWorld.</summary>
    public const uint CharacterEnterWorld = 0xF657;

    /// <summary>S→C CharacterList.</summary>
    public const uint CharacterList = 0xF658;

    /// <summary>S→C CharacterError.</summary>
    public const uint CharacterError = 0xF659;

    /// <summary>S→C ObjectCreate.</summary>
    public const uint ObjectCreate = 0xF745;

    /// <summary>S→C PlayerCreate.</summary>
    public const uint PlayerCreate = 0xF746;

    /// <summary>S→C ObjectDelete.</summary>
    public const uint ObjectDelete = 0xF747;

    /// <summary>S→C UpdatePosition.</summary>
    public const uint UpdatePosition = 0xF748;

    /// <summary>S→C ParentEvent.</summary>
    public const uint ParentEvent = 0xF749;

    /// <summary>S→C PickupEvent.</summary>
    public const uint PickupEvent = 0xF74A;

    /// <summary>S→C SetState.</summary>
    public const uint SetState = 0xF74B;

    /// <summary>S→C UpdateMotion (MovementEvent).</summary>
    public const uint UpdateMotion = 0xF74C;

    /// <summary>S→C VectorUpdate.</summary>
    public const uint VectorUpdate = 0xF74E;

    /// <summary>S→C Sound.</summary>
    public const uint Sound = 0xF750;

    /// <summary>S→C PlayerTeleport.</summary>
    public const uint PlayerTeleport = 0xF751;

    /// <summary>S→C PlayEffect (a physics script type and intensity on an object; retail's PlayScriptType).</summary>
    public const uint PlayEffect = 0xF755;

    /// <summary>S→C GameEvent envelope.</summary>
    public const uint GameEvent = 0xF7B0;

    /// <summary>C→S GameAction envelope.</summary>
    public const uint GameAction = 0xF7B1;

    /// <summary>S→C AccountBanned.</summary>
    public const uint AccountBanned = 0xF7C1;

    /// <summary>C→S CharacterEnterWorldRequest (opcode only).</summary>
    public const uint CharacterEnterWorldRequest = 0xF7C8;

    /// <summary>C→S CharacterRestore {GUID}; answered with <see cref="CharacterCreateResponse"/>.</summary>
    public const uint CharacterRestore = 0xF7D9;

    /// <summary>S→C UpdateObject (a forced re-create; the same body as <see cref="ObjectCreate"/>).</summary>
    public const uint UpdateObject = 0xF7DB;

    /// <summary>S→C AccountBoot.</summary>
    public const uint AccountBoot = 0xF7DC;

    /// <summary>S→C CharacterEnterWorldServerReady (opcode only).</summary>
    public const uint CharacterEnterWorldServerReady = 0xF7DF;

    /// <summary>S→C ServerMessage (system chat; carries the server mod's tool replies).</summary>
    public const uint ServerMessage = 0xF7E0;

    /// <summary>S→C ServerName.</summary>
    public const uint ServerName = 0xF7E1;

    /// <summary>S→C DDD_Interrogation.</summary>
    public const uint DddInterrogation = 0xF7E5;

    /// <summary>C→S DDD_InterrogationResponse.</summary>
    public const uint DddInterrogationResponse = 0xF7E6;

    /// <summary>S→C DDD_BeginDDD (a data mismatch: the session fails fast).</summary>
    public const uint DddBegin = 0xF7E7;

    /// <summary>S→C DDD_EndDDD (the data check is complete).</summary>
    public const uint DddEnd = 0xF7EA;
}

/// <summary>The GameEvent types (inside <see cref="MessageOpcodes.GameEvent"/>) M2 decodes.</summary>
public static class GameEventTypes
{
    /// <summary>PopupString.</summary>
    public const uint PopupString = 0x0004;

    /// <summary>PlayerDescription.</summary>
    public const uint PlayerDescription = 0x0013;

    /// <summary>UpdateHealth (the answer to QueryHealth).</summary>
    public const uint UpdateHealth = 0x01C0;

    /// <summary>UseDone.</summary>
    public const uint UseDone = 0x01C7;

    /// <summary>WeenieError.</summary>
    public const uint WeenieError = 0x028A;

    /// <summary>WeenieErrorWithString.</summary>
    public const uint WeenieErrorWithString = 0x028B;

    /// <summary>Tell.</summary>
    public const uint Tell = 0x02BD;

    /// <summary>CommunicationTransientString.</summary>
    public const uint TransientString = 0x02EB;

    /// <summary>FriendsListUpdate (ACE <c>GameEventFriendsListUpdate</c>; M5 6 w1).</summary>
    public const uint FriendsListUpdate = 0x0021;

    /// <summary>CharacterTitle (ACE <c>GameEventCharacterTitle</c>; M5 6 w1).</summary>
    public const uint CharacterTitle = 0x0029;

    /// <summary>AddOrSetCharacterTitle {u32 title, u32 set as display} (retail <c>CM_Social::DispatchUI_AddOrSetCharacterTitle</c>, 11.6096 0x006A6420; ACE <c>GameEventUpdateTitle</c>; retail-gap S15).</summary>
    public const uint AddOrSetCharacterTitle = 0x002B;

    /// <summary>CharacterConfirmationRequest {u32 ConfirmationType, u32 context, String16L text} (ACE <c>GameEventConfirmationRequest</c>; M5 6 w1).</summary>
    public const uint CharacterConfirmationRequest = 0x0274;

    /// <summary>CharacterConfirmationDone {u32 ConfirmationType, u32 context} (ACE <c>GameEventConfirmationDone</c>; M5 6 w1).</summary>
    public const uint CharacterConfirmationDone = 0x0276;

    /// <summary>SetTurbineChatChannels, ten u32 (ACE <c>GameEventSetTurbineChatChannels</c>; M5 6 w1).</summary>
    public const uint SetTurbineChatChannels = 0x0295;

    /// <summary>ChannelBroadcast {u32 channel, String16L sender, String16L text} (ACE <c>GameEventChannelBroadcast</c>; retail <c>ClientCommunicationSystem::Handle_Communication__ChannelBroadcast</c>, 11.6096 0x00571960; S05).</summary>
    public const uint ChannelBroadcast = 0x0147;

    /// <summary>QueryAgeResponse {String16L target, String16L age} (ACE <c>GameEventQueryAgeResponse</c>; retail <c>Handle_Character__QueryAgeResponse</c>, 11.6096 0x00571FA0; S05).</summary>
    public const uint QueryAgeResponse = 0x01C3;

    /// <summary>SetSquelchDB {accounts, characters, globals} (ACE <c>GameEventSetSquelchDB</c>, <c>SquelchDB.Write</c>; retail <c>Handle_Communication__SetSquelchDB</c>, 11.6096 0x0056F940; S05).</summary>
    public const uint SetSquelchDb = 0x01F4;

    /// <summary>InventoryPutObjInContainer (ACE <c>GameEventItemServerSaysContainId</c>; M3 1.2 s0).</summary>
    public const uint InventoryPutObjInContainer = 0x0022;

    /// <summary>WieldObject (ACE <c>GameEventWieldItem</c>; M3 1.2 s0).</summary>
    public const uint WieldObject = 0x0023;

    /// <summary>InventoryServerSaysFailed (ACE <c>GameEventType.InventoryServerSaveFailed</c>; M3 1.2 s0).</summary>
    public const uint InventoryServerSaysFailed = 0x00A0;

    /// <summary>InventoryPutObjectIn3D (ACE <c>GameEventItemServerSaysMoveItem</c>; M3 1.2 s0).</summary>
    public const uint InventoryPutObjectIn3D = 0x019A;

    /// <summary>VictimNotification (the player died; M3 1.2 s0).</summary>
    public const uint VictimNotification = 0x01AC;

    /// <summary>KillerNotification (the player killed something; M3 1.2 s0).</summary>
    public const uint KillerNotification = 0x01AD;

    /// <summary>AttackDone {u32 WeenieError} (ACE <c>GameEventAttackDone</c>; M4 1.2 s0).</summary>
    public const uint AttackDone = 0x01A7;

    /// <summary>CombatCommenceAttack (no payload; ACE <c>GameEventCombatCommenceAttack</c>; M4 1.2 s0).</summary>
    public const uint CombatCommenceAttack = 0x01B8;

    /// <summary>AttackerNotification (the player's own hit; M3 1.2 s0).</summary>
    public const uint AttackerNotification = 0x01B1;

    /// <summary>DefenderNotification (a hit on the player; M3 1.2 s0).</summary>
    public const uint DefenderNotification = 0x01B2;

    /// <summary>EvasionAttackerNotification (the player's attack was evaded; M3 1.2 s0).</summary>
    public const uint EvasionAttackerNotification = 0x01B3;

    /// <summary>EvasionDefenderNotification (the player evaded an attack; M3 1.2 s0).</summary>
    public const uint EvasionDefenderNotification = 0x01B4;

    /// <summary>MagicUpdateSpell (a spell added to the spellbook; M3 1.2 s0).</summary>
    public const uint MagicUpdateSpell = 0x02C1;

    /// <summary>MagicUpdateEnchantment (M3 1.2 s0).</summary>
    public const uint MagicUpdateEnchantment = 0x02C2;

    /// <summary>MagicRemoveSpell {u16 spell, u16 layer} (retail gap S09): a spell removed from the spellbook; ACE <c>GameEventMagicRemoveSpell</c> (UIQueue, the layer always 0); retail <c>CM_Magic::DispatchUI_RemoveSpell</c> (11.6096 0x006A3E00) reads one u32, the spell low and the layer high.</summary>
    public const uint MagicRemoveSpell = 0x01A8;

    /// <summary>MagicRemoveEnchantment (M3 1.2 s0).</summary>
    public const uint MagicRemoveEnchantment = 0x02C3;

    /// <summary>MagicUpdateMultipleEnchantments (ACE never sends it; M3 1.2 s0).</summary>
    public const uint MagicUpdateMultipleEnchantments = 0x02C4;

    /// <summary>MagicRemoveMultipleEnchantments (ACE never sends it; M3 1.2 s0).</summary>
    public const uint MagicRemoveMultipleEnchantments = 0x02C5;

    /// <summary>MagicPurgeEnchantments (M3 1.2 s0).</summary>
    public const uint MagicPurgeEnchantments = 0x02C6;

    /// <summary>MagicDispelEnchantment (M3 1.2 s0).</summary>
    public const uint MagicDispelEnchantment = 0x02C7;

    /// <summary>MagicDispelMultipleEnchantments (M3 1.2 s0).</summary>
    public const uint MagicDispelMultipleEnchantments = 0x02C8;

    /// <summary>MagicPurgeBadEnchantments (M3 1.2 s0).</summary>
    public const uint MagicPurgeBadEnchantments = 0x0312;

    /// <summary>CloseGroundContainer {u32 container} (ACE <c>GameEventCloseGroundContainer</c>; M4 2.1 s0).</summary>
    public const uint CloseGroundContainer = 0x0052;

    /// <summary>ViewContents {u32 container, u32 count, count x {u32 item, u32 ContainerType}} (ACE <c>GameEventViewContents</c>; M4 2.1 s0).</summary>
    public const uint ViewContents = 0x0196;

    /// <summary>ApproachVendor {vendor, type mask, value range, deals magic, rates, alternate currency, stock} (ACE <c>GameEventApproachVendor</c>; M4 3.2 s0).</summary>
    public const uint ApproachVendor = 0x0062;

    /// <summary>IdentifyObjectResponse {guid, flags, success, the flagged appraisal sections} (ACE <c>GameEventIdentifyObjectResponse</c>; M4 3.2 s0).</summary>
    public const uint IdentifyObjectResponse = 0x00C9;

    /// <summary>HouseProfile {guardian, the dwelling's terms, the buy and rent lists} (ACE <c>GameEventHouseProfile</c>; M6 villa).</summary>
    public const uint HouseProfile = 0x021D;

    /// <summary>HouseData {buy time, rent time, type, free, the buy and rent lists, the position} (ACE <c>GameEventHouseData</c>; M6 villa).</summary>
    public const uint HouseData = 0x0225;

    /// <summary>HouseStatus {u32 notice} (ACE <c>GameEventHouseStatus</c>; M6 villa).</summary>
    public const uint HouseStatus = 0x0226;

    /// <summary>UpdateRentTime {u32 rent time} (ACE <c>GameEventHouseUpdateRentTime</c>; M6 villa).</summary>
    public const uint UpdateRentTime = 0x0227;

    /// <summary>UpdateRentPayment {the rent list} (ACE <c>GameEventHouseUpdateRentPayment</c>; M6 villa).</summary>
    public const uint UpdateRentPayment = 0x0228;

    /// <summary>HouseUpdateRestrictions {u8 sequence, object, RestrictionDB} (ACE <c>GameEventHouseUpdateRestrictions</c>; M6 villa).</summary>
    public const uint HouseUpdateRestrictions = 0x0248;

    /// <summary>HouseTransaction {u32 notice} (ACE <c>GameEventHouseTransaction</c>; M6 villa).</summary>
    public const uint HouseTransaction = 0x0259;

    /// <summary>AvailableHouses {type, locations, total} (ACE <c>GameEventHouseAvailableHouses</c>; M6 villa).</summary>
    public const uint AvailableHouses = 0x0271;

    /// <summary>JoinGameResponse {u32 board, i32 team: -1 refused} (ACE <c>GameEventJoinGameResponse</c>; retail <c>CM_Game::DispatchUI_Recv_JoinGameResponse</c>, 11.6096 0x006A9880; chess S24).</summary>
    public const uint JoinGameResponse = 0x0281;

    /// <summary>StartGame {u32 board, i32 the team that moves first} (ACE <c>GameEventStartGame</c>; retail <c>CM_Game::DispatchUI_Recv_StartGame</c>, 0x006A9920; chess S24).</summary>
    public const uint StartGame = 0x0282;

    /// <summary>MoveResponse {u32 board, i32 result} (ACE <c>GameEventMoveResponse</c>; retail <c>CM_Game::DispatchUI_Recv_MoveResponse</c>, 0x006A98B0; chess S24).</summary>
    public const uint MoveResponse = 0x0283;

    /// <summary>OpponentTurn {u32 board, i32 team, GameMoveData} (ACE <c>GameEventOpponentTurn</c>; retail <c>CM_Game::DispatchUI_Recv_OpponentTurn</c>, 0x006A9DE0; chess S24).</summary>
    public const uint OpponentTurn = 0x0284;

    /// <summary>OpponentStalemateState {u32 board, i32 team, i32 on} (ACE <c>GameEventOpponentStalemate</c>; retail <c>CM_Game::DispatchUI_Recv_OppenentStalemateState</c>, 0x006A98E0; chess S24).</summary>
    public const uint OpponentStalemateState = 0x0285;

    /// <summary>GameOver {u32 board, i32 winner: -1 a draw, -2 no game} (ACE <c>GameEventGameOver</c>; retail <c>CM_Game::DispatchUI_Recv_GameOver</c>, 0x006A9850; chess S24).</summary>
    public const uint GameOver = 0x028C;

    /// <summary>SendClientContractTrackerTable {PackableHashTable of u32 key and a tracker} (ACE <c>GameEventSendClientContractTrackerTable</c>; retail <c>CM_Social::DispatchUI_SendClientContractTrackerTable</c>, 11.6096 0x006A6C30; quest page e1).</summary>
    public const uint SendClientContractTrackerTable = 0x0314;

    /// <summary>SendClientContractTracker {tracker, u32 delete, u32 set as display} (ACE <c>GameEventSendClientContractTracker</c>; retail <c>CM_Social::DispatchUI_SendClientContractTracker</c>, 11.6096 0x006A6750; quest page e1).</summary>
    public const uint SendClientContractTracker = 0x0315;

    // Retail-gap S07 (allegiance): the allegiance events (ACE GameEventType.cs).

    /// <summary>AllegianceUpdateAborted {u32 error} (ACE <c>GameEventType.AllegianceUpdateAborted</c>, defined and never sent; retail <c>CM_Allegiance::DispatchUI_AllegianceUpdateAborted</c>, 11.6096 0x006A78B0).</summary>
    public const uint AllegianceUpdateAborted = 0x0003;

    /// <summary>AllegianceUpdate {u32 rank, AllegianceProfile} (ACE <c>GameEventAllegianceUpdate</c>; retail <c>ClientAllegianceSystem::Handle_Allegiance__AllegianceUpdate</c>, 11.6096 0x0056AEC0).</summary>
    public const uint AllegianceUpdate = 0x0020;

    /// <summary>AllegianceAllegianceUpdateDone {u32 error} (ACE <c>GameEventAllegianceAllegianceUpdateDone</c>; retail's dispatcher has no case for it).</summary>
    public const uint AllegianceUpdateDone = 0x01C8;

    /// <summary>AllegianceLoginNotificationEvent {u32 member, u32 logged in} (ACE <c>GameEventAllegianceLoginNotification</c>; retail <c>ClientAllegianceSystem::Handle_Allegiance__AllegianceLoginNotificationEvent</c>, 11.6096 0x0056AD90).</summary>
    public const uint AllegianceLoginNotification = 0x027A;

    /// <summary>AllegianceInfoResponse {u32 target, AllegianceProfile} (ACE <c>GameEventAllegianceInfoResponse</c>; retail <c>ClientAllegianceSystem::Handle_Allegiance__AllegianceInfoResponseEvent</c>, 11.6096 0x0056AF70).</summary>
    public const uint AllegianceInfoResponse = 0x027C;

    // The social page's fellowship tab (docs/protocol.md section 5.8).

    /// <summary>FellowshipQuit {u32 guid} (ACE <c>GameEventFellowshipQuit</c>; retail <c>CM_Fellowship::DispatchUI_Quit</c>, 11.6096 0x006A6EA0).</summary>
    public const uint FellowshipQuit = 0x00A3;

    /// <summary>FellowshipDismiss {u32 guid} (ACE <c>GameEventFellowshipDismiss</c>; retail <c>CM_Fellowship::DispatchUI_Dismiss</c>, 11.6096 0x006A6E10).</summary>
    public const uint FellowshipDismiss = 0x00A4;

    /// <summary>FellowshipFellowUpdateDone (ACE <c>GameEventFellowshipFellowUpdateDone</c> writes nothing; retail <c>CM_Fellowship::DispatchUI_FellowUpdateDone</c>, 11.6096 0x006A6E70).</summary>
    public const uint FellowshipFellowUpdateDone = 0x01C9;

    /// <summary>FellowshipFellowStatsDone (retail <c>CM_Fellowship::DispatchUI_FellowStatsDone</c>, 11.6096 0x006A6E40).</summary>
    public const uint FellowshipFellowStatsDone = 0x01CA;

    /// <summary>FellowshipFullUpdate {fellows, name, leader, share XP, even split, open, locked, departed, locks} (ACE <c>GameEventFellowshipFullUpdate</c>; retail <c>CM_Fellowship::DispatchUI_FullUpdate</c>, 11.6096 0x006A7800).</summary>
    public const uint FellowshipFullUpdate = 0x02BE;

    /// <summary>FellowshipDisband (no payload; ACE <c>GameEventFellowshipDisband</c>; retail <c>CM_Fellowship::DispatchUI_Disband</c>, 11.6096 0x006A6DE0).</summary>
    public const uint FellowshipDisband = 0x02BF;

    /// <summary>FellowshipUpdateFellow {u32 guid, fellow, u32 update type} (ACE <c>GameEventFellowshipUpdateFellow</c>; retail <c>CM_Fellowship::DispatchUI_UpdateFellow</c>, 11.6096 0x006A7660).</summary>
    public const uint FellowshipUpdateFellow = 0x02C0;

    // The books page's answers (retail UIQueueManager::ProcessNetBlobData, 11.6096 0x0055BCD0, cases 0xB4-0xB8; docs/retail-ui.md section 23.19).

    /// <summary>BookDataResponse {u32 book, i32 maxNumPages, PageDataList, String16L inscription, u32 scribe, String16L scribe name} (ACE <c>GameEventBookDataResponse</c>; retail <c>CM_Writing::SendNotice_OpenBook</c>, 11.6096 0x006AA670).</summary>
    public const uint BookDataResponse = 0x00B4;

    /// <summary>BookModifyPageResponse {u32 book, i32 page, u32 success} (ACE <c>GameEventBookModifyPageResponse</c>; retail has no case for it and drops it).</summary>
    public const uint BookModifyPageResponse = 0x00B5;

    /// <summary>BookAddPageResponse {u32 book, i32 page, u32 success} (ACE <c>GameEventBookAddPageResponse</c>; retail <c>CM_Writing::SendNotice_BookAddPageResponse</c>, 11.6096 0x006AA550).</summary>
    public const uint BookAddPageResponse = 0x00B6;

    /// <summary>BookDeletePageResponse {u32 book, i32 page, u32 success} (ACE <c>GameEventBookDeletePageResponse</c>; retail <c>CM_Writing::SendNotice_BookDeletePageResponse</c>, 11.6096 0x006AA5B0).</summary>
    public const uint BookDeletePageResponse = 0x00B7;

    /// <summary>BookPageDataResponse {u32 book, i32 page, PageData} (ACE <c>GameEventBookPageDataResponse</c>; retail <c>CM_Writing::SendNotice_BookPageDataResponse</c>, 11.6096 0x006AA610).</summary>
    public const uint BookPageDataResponse = 0x00B8;

    // The salvage window's result.

    /// <summary>SalvageOperationsResult {u32 skill, PackableList&lt;u32&gt; not salvageable, PackableList of {u32 material, f64 workmanship, u32 units}, i32 aug bonus} (<c>CM_Inventory::DispatchUI_Recv_SalvageOperationsResultData</c>, 11.6096 0x006AD580; ACE <c>GameEventSalvageOperationsResult</c>).</summary>
    public const uint SalvageOperationsResult = 0x02B4;

    // Secure trade (retail CM_Trade::DispatchUI_Recv_*, ACE Network/GameEvent/Events/GameEvent*Trade*.cs).

    /// <summary>RegisterTrade {u32 initiator, u32 partner, f64 stamp} (ACE <c>GameEventRegisterTrade</c>, which writes an i64 zero for the stamp; retail <c>CM_Trade::DispatchUI_Recv_RegisterTrade</c>, 11.6096 0x006ADE80).</summary>
    public const uint RegisterTrade = 0x01FD;

    /// <summary>OpenTrade {u32 source} (ACE has the type and no writer: never sent; retail <c>CM_Trade::DispatchUI_Recv_OpenTrade</c>, 11.6096 0x006ADE50).</summary>
    public const uint OpenTrade = 0x01FE;

    /// <summary>CloseTrade {u32 EndTradeReason} (ACE <c>GameEventCloseTrade</c>; retail <c>CM_Trade::DispatchUI_Recv_CloseTrade</c>, 11.6096 0x006ADDF0).</summary>
    public const uint CloseTrade = 0x01FF;

    /// <summary>AddToTrade {u32 item, u32 TradeSide, u32 slot} (ACE <c>GameEventAddToTrade</c>, slot always 0; retail <c>CM_Trade::DispatchUI_Recv_AddToTrade</c>, 11.6096 0x006ADD80).</summary>
    public const uint AddToTrade = 0x0200;

    /// <summary>RemoveFromTrade {u32 item, u32 TradeSide} (ACE has the type and no writer: never sent; retail <c>CM_Trade::DispatchUI_Recv_RemoveFromTrade</c>, 11.6096 0x006ADEE0).</summary>
    public const uint RemoveFromTrade = 0x0201;

    /// <summary>AcceptTrade {u32 source} (ACE <c>GameEventAcceptTrade</c>; retail <c>CM_Trade::DispatchUI_Recv_AcceptTrade</c>, 11.6096 0x006ADD50).</summary>
    public const uint AcceptTrade = 0x0202;

    /// <summary>DeclineTrade {u32 source} (ACE <c>GameEventDeclineTrade</c>; retail <c>CM_Trade::DispatchUI_Recv_DeclineTrade</c>, 11.6096 0x006ADE20).</summary>
    public const uint DeclineTrade = 0x0203;

    /// <summary>ResetTrade {u32 source} (ACE <c>GameEventResetTrade</c>; retail <c>CM_Trade::DispatchUI_Recv_ResetTrade</c>, 11.6096 0x006ADF10).</summary>
    public const uint ResetTrade = 0x0205;

    /// <summary>TradeFailure {u32 item, u32 WeenieError} (ACE <c>GameEventTradeFailure</c>; retail <c>CM_Trade::DispatchUI_Recv_TradeFailure</c>, 11.6096 0x006ADF40).</summary>
    public const uint TradeFailure = 0x0207;

    /// <summary>ClearTradeAcceptance (no payload; ACE <c>GameEventClearTradeAcceptance</c>; retail <c>CM_Trade::DispatchUI_Recv_ClearTradeAcceptance</c>, 11.6096 0x006ADDC0).</summary>
    public const uint ClearTradeAcceptance = 0x0208;

    // The barber window.

    /// <summary>StartBarber {16 u32: the player's appearance ids, setup and two options} (ACE <c>GameEventStartBarber</c>; retail <c>CM_Character::DispatchUI_StartBarber</c>, 11.6096 0x006A2BF0).</summary>
    public const uint StartBarber = 0x0075;

    /// <summary>PingResponse, no payload (ACE <c>GameEventPingResponse</c>, the answer to a PingRequest; retail <c>CM_Character::DispatchUI_ReturnPing</c>, 11.6096 0x006A1CA0).</summary>
    public const uint PingResponse = 0x01EA;

    /// <summary>PortalStormBrewing {f32 extent} (ACE <c>GameEventPortalStormBrewing</c>, sent only by <c>/portalstorm</c>; retail <c>CM_Misc::DispatchUI_PortalStormBrewing</c>, 11.6096 0x006B03E0).</summary>
    public const uint PortalStormBrewing = 0x02C9;

    /// <summary>PortalStormImminent {f32 extent} (ACE <c>GameEventPortalStormImminent</c>; retail <c>CM_Misc::DispatchUI_PortalStormImminent</c>, 11.6096 0x006B0410).</summary>
    public const uint PortalStormImminent = 0x02CA;

    /// <summary>PortalStorm, no payload (ACE <c>GameEventPortalStorm</c>; retail <c>CM_Misc::DispatchUI_PortalStorm</c>, 11.6096 0x006B03B0).</summary>
    public const uint PortalStorm = 0x02CB;

    /// <summary>PortalStormSubsided, no payload (ACE <c>GameEventPortalStormSubsided</c>; retail <c>CM_Misc::DispatchUI_PortalStormSubsided</c>, 11.6096 0x006B0440).</summary>
    public const uint PortalStormSubsided = 0x02CC;
}

/// <summary>The GameAction types (inside <see cref="MessageOpcodes.GameAction"/>) M2 sends.</summary>
public static class GameActionTypes
{
    /// <summary>Talk {String16L text}.</summary>
    public const uint Talk = 0x0015;

    /// <summary>Use {u32 GUID}.</summary>
    public const uint Use = 0x0036;

    /// <summary>UseWithTarget {u32 item, u32 target}: the item first (<c>CM_Inventory::Event_UseWithTargetEvent</c>, 11.4186 0x006AC480, 11.6096
    /// 0x006AD3E0; ACE <c>GameActionUseWithTarget</c>; M4 3.1 s0).</summary>
    public const uint UseWithTarget = 0x0035;

    /// <summary>Tell {String16L text, String16L target name}: the message comes first (retail
    /// <c>CM_Communication::Event_TalkDirectByName</c>, 11.4186 0x006A4780, 11.6096 0x006A55A0; ACE
    /// <c>GameActionTell</c>).</summary>
    public const uint Tell = 0x005D;

    /// <summary>TalkDirect {String16L text, u32 target object id}: the message comes first (ACE <c>GameActionTalkDirect</c>,
    /// <c>GameActionTalkDirect.cs:18-19</c>, @95ef426d; M6 14). Retail's sender is the <c>Event_TalkDirect</c> docs/retail-ui.md names
    /// (the chat's Selected focus); its body and address were not read.</summary>
    public const uint TalkDirect = 0x0032;

    /// <summary>LoginComplete (no payload), sent when the client leaves portal space.</summary>
    public const uint LoginComplete = 0x00A1;

    /// <summary>QueryHealth {u32 GUID}.</summary>
    public const uint QueryHealth = 0x01BF;

    /// <summary>TargetedMeleeAttack {u32 target, u32 height, f32 power} (<c>CM_Combat::Event_TargetedMeleeAttack</c>, 11.4186
    /// 0x006A9C10, 11.6096 0x006AAB70; ACE <c>GameActionTargetedMeleeAttack</c>; M4 1.2 s0).</summary>
    public const uint TargetedMeleeAttack = 0x0008;

    /// <summary>TargetedMissileAttack {u32 target, u32 height, f32 accuracy} (<c>CM_Combat::Event_TargetedMissileAttack</c>, 11.4186
    /// 0x006A9D60, 11.6096 0x006AACC0; ACE <c>GameActionTargetedMissileAttack</c>; M4 1.2 s0).</summary>
    public const uint TargetedMissileAttack = 0x000A;

    /// <summary>CancelAttack (no payload; <c>CM_Combat::Event_CancelAttack</c>, 11.4186 0x006A99E0, 11.6096 0x006AA940; ACE
    /// <c>GameActionCancelAttack</c>; M4 1.2 s0).</summary>
    public const uint CancelAttack = 0x01B7;

    /// <summary>RaiseVital {u32 vital, u32 xp} (ACE <c>GameActionRaiseVital</c>).</summary>
    public const uint RaiseVital = 0x0044;

    /// <summary>RaiseAttribute {u32 attribute, u32 xp} (ACE <c>GameActionRaiseAttribute</c>).</summary>
    public const uint RaiseAttribute = 0x0045;

    /// <summary>RaiseSkill {u32 skill, u32 xp} (ACE <c>GameActionRaiseSkill</c>).</summary>
    public const uint RaiseSkill = 0x0046;

    /// <summary>TrainSkill {u32 skill, i32 credits} (ACE <c>GameActionTrainSkill</c>).</summary>
    public const uint TrainSkill = 0x0047;

    /// <summary>PutItemInContainer {u32 item, u32 container, u32 placement} (ACE <c>GameActionPutItemInContainer</c>).</summary>
    public const uint PutItemInContainer = 0x0019;

    /// <summary>GetAndWieldItem {u32 item, u32 equip mask} (ACE <c>GameActionGetAndWieldItem</c>).</summary>
    public const uint GetAndWieldItem = 0x001A;

    /// <summary>StackableMerge {u32 merge from, u32 merge to, i32 amount} (ACE <c>GameActionStackableMerge</c>).</summary>
    public const uint StackableMerge = 0x0054;

    /// <summary>DropItem {u32 item} (ACE <c>GameActionDropItem</c>; M4 2.1 s0).</summary>
    public const uint DropItem = 0x001B;

    /// <summary>StackableSplitToContainer {u32 stack, u32 container, i32 placement, i32 amount} (ACE <c>GameActionStackableSplitToContainer</c>; M4 2.1 s0).</summary>
    public const uint StackableSplitToContainer = 0x0055;

    /// <summary>StackableSplitTo3D {u32 stack, i32 amount} (ACE <c>GameActionStackableSplitTo3D</c>; M4 2.1 s0).</summary>
    public const uint StackableSplitTo3D = 0x0056;

    /// <summary>GiveObjectRequest {u32 target, u32 item, i32 amount} (ACE <c>GameActionGiveObjectRequest</c>; M4 2.1 s0).</summary>
    public const uint GiveObjectRequest = 0x00CD;

    /// <summary>NoLongerViewingContents {u32 container} (ACE <c>GameActionNoLongerViewingContents</c>; M4 2.1 s0).</summary>
    public const uint NoLongerViewingContents = 0x0195;

    /// <summary>StackableSplitToWield {u32 stack, u32 EquipMask, i32 amount} (ACE <c>GameActionStackableSplitToWield</c>; M4 2.1 s0).</summary>
    public const uint StackableSplitToWield = 0x019B;

    /// <summary>BuyItems {u32 vendor, u32 count, count x {i32 amount, u32 item}} (<c>CM_Vendor::Event_Buy</c>, 11.4186 0x006AA0F0, 11.6096
    /// 0x006AB050; ACE <c>GameActionBuyItems</c>; M4 3.2 s0).</summary>
    public const uint BuyItems = 0x005F;

    /// <summary>SellItems {u32 vendor, u32 count, count x {i32 amount, u32 item}} (<c>CM_Vendor::Event_Sell</c>, 11.4186 0x006AA000, 11.6096
    /// 0x006AAF60; ACE <c>GameActionSellItems</c>; M4 3.2 s0).</summary>
    public const uint SellItems = 0x0060;

    /// <summary>IdentifyObject {u32 guid} (<c>CM_Item::Event_Appraise</c>, 11.4186 0x006A8540, 11.6096 0x006A94A0; ACE
    /// <c>GameActionIdentifyObject</c>; M4 3.2 s0).</summary>
    public const uint IdentifyObject = 0x00C8;

    /// <summary>AddShortCut {u32 index, u32 object, u16 spell, u16 layer} (<c>CM_Character::Event_AddShortCut</c>, 11.4186 0x006A0EB0, 11.6096
    /// 0x006A1CD0; ACE <c>GameActionAddShortcut</c>; M4 3.2 s0).</summary>
    public const uint AddShortCut = 0x019C;

    /// <summary>RemoveShortCut {u32 index} (<c>CM_Character::Event_RemoveShortCut</c>, 11.4186 0x006A17C0, 11.6096 0x006A25E0; ACE
    /// <c>GameActionRemoveShortcut</c>; M4 3.2 s0).</summary>
    public const uint RemoveShortCut = 0x019D;

    /// <summary>CastUntargetedSpell {u32 spell id} (ACE <c>GameActionMagicCastUnTargetedSpell</c>).</summary>
    public const uint CastUntargetedSpell = 0x0048;

    /// <summary>CastTargetedSpell {u32 target, u32 spell id} (ACE <c>GameActionMagicCastTargetedSpell</c>).</summary>
    public const uint CastTargetedSpell = 0x004A;

    /// <summary>ChangeCombatMode {u32 mode} (ACE <c>GameActionChangeCombatMode</c>).</summary>
    public const uint ChangeCombatMode = 0x0053;

    /// <summary>Suicide (no payload; ACE <c>GameActionDie</c>, retail <c>CM_Character::Event_Suicide</c>, 11.6096 0x006A2920).</summary>
    public const uint Suicide = 0x0279;

    /// <summary>AddSpellFavorite {u32 spell, u32 index, u32 bar} (ACE <c>GameActionAddSpellFavorite</c>, retail <c>CM_Character::Event_AddSpellFavorite</c>, 11.6096 0x006A1D90).</summary>
    public const uint AddSpellFavorite = 0x01E3;

    /// <summary>RemoveSpellFavorite {u32 spell, u32 bar} (ACE <c>GameActionRemoveSpellFavorite</c>, retail <c>CM_Character::Event_RemoveSpellFavorite</c>, 11.4186 0x006A1890, 11.6096 0x006A26B0).</summary>
    public const uint RemoveSpellFavorite = 0x01E4;

    /// <summary>RemoveSpell {u32 spell} (retail gap S09): retail <c>CM_Magic::Event_RemoveSpell</c> (11.6096 0x006A4040), sent by the spellbook's delete question (<c>gmSpellbookUI::DeleteSpellDialogCallback</c> 0x0048BEF0); ACE <c>GameActionMagicRemoveSpellId</c> (<c>GameActionType.RemoveSpellC2S</c>) answers GameEvent 0x01A8 when the character knew the spell, nothing otherwise.</summary>
    public const uint RemoveSpell = 0x01A8;

    /// <summary>SpellbookFilter {u32 filters} (retail gap S09): retail <c>CM_Character::Event_SpellbookFilterEvent</c> (11.6096 0x006A2850), sent by <c>gmSpellbookUI::UpdateFilter</c> 0x0048B8C0; ACE <c>GameActionSpellbookFilter</c> stores the word and answers nothing.</summary>
    public const uint SpellbookFilter = 0x0286;

    /// <summary>SetDesiredComponentLevel {u32 wcid, i32 amount} (retail gap S09): retail <c>CM_Character::Event_SetDesiredComponentLevel</c> (11.6096 0x006A3170), sent by <c>gmSpellComponentUI::ListenToElementMessage</c> 0x0048A700; ACE <c>GameActionSetDesiredComponentLevel</c> (two u32s) adds, updates or (amount 0) removes the fill row and answers nothing.</summary>
    public const uint SetDesiredComponentLevel = 0x0224;

    /// <summary>SetSingleCharacterOption {u32 option, u32 value} (<c>CM_Character::Event_PlayerOptionChangedEvent</c>, 11.6096 0x006A2330; ACE <c>GameActionSetSingleCharacterOption</c>; M5 6 w1).</summary>
    public const uint SetSingleCharacterOption = 0x0005;

    /// <summary>ChatChannel {u32 channel, String16L text} (retail <c>CM_Communication::Event_ChannelBroadcast</c>, 11.6096 0x006A4E50; ACE <c>GameActionChatChannel</c>; S05).</summary>
    public const uint ChatChannel = 0x0147;

    /// <summary>SetAfkMode {u32 afk} (<c>CM_Communication::Event_SetAFKMode</c>, 11.6096 0x006A4D00; ACE <c>GameActionSetAFKMode</c>; M5 6 w1).</summary>
    public const uint SetAfkMode = 0x000F;

    /// <summary>SetAfkMessage {String16L message} (<c>CM_Communication::Event_SetAFKMessage</c>, 11.6096 0x006A5260; ACE <c>GameActionSetAFKMessage</c>; M5 6 w1).</summary>
    public const uint SetAfkMessage = 0x0010;

    /// <summary>TeleToLifestone (no payload; <c>CM_Character::Event_TeleToLifestone</c>, 11.6096 0x006A29B0; ACE <c>GameActionTeleToLifestone</c>; M5 6 w1).</summary>
    public const uint TeleToLifestone = 0x0063;

    /// <summary>SetCharacterOptions, the player module block (<c>CM_Character::Event_CharacterOptionsEvent</c>, 11.6096 0x006A1EE0; ACE <c>GameActionSetCharacterOptions</c>; M5 6 w1).</summary>
    public const uint SetCharacterOptions = 0x01A1;

    /// <summary>Emote {String16L text} (<c>CM_Communication::Event_Emote</c>, 11.6096 0x006A4F40; ACE <c>GameActionEmote</c>; M5 6 w1).</summary>
    public const uint Emote = 0x01DF;

    /// <summary>SetInscription {u32 item, String16L inscription} (M5 7 D137): retail <c>CM_Writing::Event_SetInscription</c> (11.6096 0x006AA810); ACE <c>GameActionSetInscription</c>.</summary>
    public const uint SetInscription = 0x00BF;

    /// <summary>ConfirmationResponse {u32 type, u32 context, u32 accepted} (<c>CM_Character::Event_ConfirmationResponse</c>, 11.6096 0x006A2030; ACE <c>GameActionConfirmationResponse</c>; M5 6 w1).</summary>
    public const uint ConfirmationResponse = 0x0275;

    /// <summary>TeleToMarketPlace (no payload; <c>CM_Character::Event_TeleToMarketplace</c>, 11.6096 0x006A2A40; ACE <c>GameActionTeleToMarketPlace</c>; M5 6 w1).</summary>
    public const uint TeleToMarketPlace = 0x028D;

    /// <summary>BuyHouse {u32 guardian, u32 count, count x u32 item} (ACE <c>GameActionHouseBuyHouse</c>; M6 villa).</summary>
    public const uint BuyHouse = 0x021C;

    /// <summary>HouseQuery (no payload; ACE <c>GameActionHouseQuery</c>; M6 villa).</summary>
    public const uint HouseQuery = 0x021E;

    /// <summary>AbandonHouse (no payload; ACE <c>GameActionHouseAbandon</c>; M6 villa).</summary>
    public const uint AbandonHouse = 0x021F;

    /// <summary>RentHouse {u32 guardian, u32 count, count x u32 item} (ACE <c>GameActionHouseRentHouse</c>; M6 villa).</summary>
    public const uint RentHouse = 0x0221;

    /// <summary>QueryLord {u32 guardian} (ACE <c>GameActionHouseQueryLord</c>, which reads it and does nothing; M6 villa).</summary>
    public const uint QueryLord = 0x0258;

    /// <summary>TeleToHouse (no payload; <c>/house recall</c>; ACE <c>GameActionTeleToHouse</c>; M6 villa).</summary>
    public const uint TeleToHouse = 0x0262;

    /// <summary>ChessJoin {u32 board, i32 team} (retail <c>CM_Game::Event_Join</c>, 11.6096 0x006A9950, sends team 0xFFFFFFFF; ACE <c>GameActionChessJoin</c>; chess S24).</summary>
    public const uint ChessJoin = 0x0269;

    /// <summary>ChessQuit (no payload; retail <c>CM_Game::Event_Quit</c>, 0x006A9C80; ACE <c>GameActionChessQuit</c>; chess S24).</summary>
    public const uint ChessQuit = 0x026A;

    /// <summary>ChessMove {i32 x from, y from, x to, y to} (retail <c>CM_Game::Event_Move</c>, 0x006A9A60; ACE <c>GameActionChessMove</c>; chess S24).</summary>
    public const uint ChessMove = 0x026B;

    /// <summary>ChessMovePass (no payload; retail <c>CM_Game::Event_MovePass</c>, 0x006A9BF0; ACE <c>GameActionChessMovePass</c>, which does nothing; chess S24).</summary>
    public const uint ChessMovePass = 0x026D;

    /// <summary>ChessStalemate {i32 on} (retail <c>CM_Game::Event_Stalemate</c>, 0x006A9D10; ACE <c>GameActionChessStalemate</c>; chess S24).</summary>
    public const uint ChessStalemate = 0x026E;

    /// <summary>AbandonContract {u32 contract id} (<c>CM_Social::Event_AbandonContract</c>, 11.6096 0x006A6450; ACE <c>GameActionAbandonContract</c>; quest page e1).</summary>
    public const uint AbandonContract = 0x0316;

    /// <summary>SetDisplayCharacterTitle {u32 title} (<c>CM_Social::Event_SetDisplayCharacterTitle</c>, 11.6096 0x006A6680; ACE <c>GameActionSetTitle</c>, TitleSet; retail-gap S15).</summary>
    public const uint SetDisplayCharacterTitle = 0x002C;

    // The social page's fellowship and friends tabs (docs/protocol.md section 5.8).

    /// <summary>RemoveFriend {u32 id} (<c>CM_Social::Event_RemoveFriend</c>, 11.6096 0x006A65B0; ACE <c>GameActionRemoveFriend</c>).</summary>
    public const uint RemoveFriend = 0x0017;

    /// <summary>AddFriend {String16L name} (<c>CM_Social::Event_AddFriend</c>, 11.6096 0x006A6B70; ACE <c>GameActionAddFriend</c>).</summary>
    public const uint AddFriend = 0x0018;

    /// <summary>RemoveAllFriends (no payload; <c>CM_Social::Event_ClearFriends</c>, 11.6096 0x006A6520; ACE <c>GameActionRemoveAllFriends</c>).</summary>
    public const uint RemoveAllFriends = 0x0025;

    /// <summary>FellowshipCreate {String16L name, u32 share XP} (<c>CM_Fellowship::Event_Create</c>, 11.6096 0x006A7700; ACE <c>GameActionFellowshipCreate</c>).</summary>
    public const uint FellowshipCreate = 0x00A2;

    /// <summary>FellowshipQuit {u32 disband} (<c>CM_Fellowship::Event_Quit</c>, 11.6096 0x006A7140; ACE <c>GameActionFellowshipQuit</c>).</summary>
    public const uint FellowshipQuit = 0x00A3;

    /// <summary>FellowshipDismiss {u32 guid} (<c>CM_Fellowship::Event_Dismiss</c>, 11.6096 0x006A7070; ACE <c>GameActionFellowshipDismiss</c>).</summary>
    public const uint FellowshipDismiss = 0x00A4;

    /// <summary>FellowshipRecruit {u32 guid} (<c>CM_Fellowship::Event_Recruit</c>, 11.6096 0x006A7210; ACE <c>GameActionFellowshipRecruit</c>).</summary>
    public const uint FellowshipRecruit = 0x00A5;

    /// <summary>FellowshipUpdateRequest {u32 panel open} (<c>CM_Fellowship::Event_UpdateRequest</c>, 11.6096 0x006A72E0; ACE <c>GameActionFellowshipUpdateRequest</c>).</summary>
    public const uint FellowshipUpdateRequest = 0x00A6;

    /// <summary>FellowshipAssignNewLeader {u32 guid} (<c>CM_Fellowship::Event_AssignNewLeader</c>, 11.6096 0x006A6ED0; ACE <c>GameActionFellowshipAssignNewLeader</c>).</summary>
    public const uint FellowshipAssignNewLeader = 0x0290;

    /// <summary>FellowshipChangeOpenness {u32 open} (<c>CM_Fellowship::Event_ChangeFellowOpeness</c>, 11.6096 0x006A6FA0; ACE <c>GameActionFellowshipChangeOpenness</c>).</summary>
    public const uint FellowshipChangeOpenness = 0x0291;

    // The books page's requests (retail CM_Writing; ACE Network/GameAction/Actions/GameActionBook*.cs; docs/retail-ui.md section 23.19).

    /// <summary>BookData {u32 book} (<c>CM_Writing::Event_BookData</c>, 11.6096 0x006AA260; ACE <c>GameActionBookData</c> &gt; <c>Player.ReadBook</c>).</summary>
    public const uint BookData = 0x00AA;

    /// <summary>BookModifyPage {u32 book, i32 page, String16L text} (<c>CM_Writing::Event_BookModifyPage</c>, 11.6096 0x006AA6E0; ACE <c>GameActionBookModifyPage</c>).</summary>
    public const uint BookModifyPage = 0x00AB;

    /// <summary>BookAddPage {u32 book} (<c>CM_Writing::Event_BookAddPage</c>, 11.6096 0x006AA190; ACE <c>GameActionBookAddPage</c>).</summary>
    public const uint BookAddPage = 0x00AC;

    /// <summary>BookDeletePage {u32 book, i32 page} (<c>CM_Writing::Event_BookDeletePage</c>, 11.6096 0x006AA330; ACE <c>GameActionBookDeletePage</c>).</summary>
    public const uint BookDeletePage = 0x00AD;

    /// <summary>BookPageData {u32 book, i32 page} (<c>CM_Writing::Event_BookPageData</c>, 11.6096 0x006AA440; ACE <c>GameActionBookPageData</c> &gt; <c>Player.ReadBookPage</c>).</summary>
    public const uint BookPageData = 0x00AE;

    // The salvage window's Salvage button.

    /// <summary>CreateTinkeringTool {u32 tool, u32 count, count x u32 item}: the salvage window's Salvage button (<c>CM_Inventory::Event_CreateTinkeringTool</c>, 11.6096 0x006AC790; ACE <c>GameActionCreateTinkeringTool</c>).</summary>
    public const uint CreateTinkeringTool = 0x027D;

    // Secure trade (retail CM_Trade::Event_*, ACE Network/GameAction/Actions/GameAction*Trade*.cs).

    /// <summary>OpenTradeNegotiations {u32 partner} (<c>CM_Trade::Event_OpenTradeNegotiations</c>, 11.6096 0x006AE260; ACE <c>GameActionOpenTradeNegotiations</c>).</summary>
    public const uint OpenTradeNegotiations = 0x01F6;

    /// <summary>CloseTradeNegotiations (no payload; <c>CM_Trade::Event_CloseTradeNegotiations</c>, 11.6096 0x006AE140; ACE <c>GameActionCloseTradeNegotiations</c>).</summary>
    public const uint CloseTradeNegotiations = 0x01F7;

    /// <summary>AddToTrade {u32 item, u32 slot} (<c>CM_Trade::Event_AddToTrade</c>, 11.6096 0x006AE030; ACE <c>GameActionAddToTrade</c>).</summary>
    public const uint AddToTrade = 0x01F8;

    /// <summary>AcceptTrade {the packed Trade: u32 partner, f64 stamp, u32 status, u32 initiator, u32 accepted, u32 partner accepted, the two lists} (<c>CM_Trade::Event_AcceptTrade</c>, 11.6096 0x006ADF70, <c>Trade::Pack</c> 0x005BB130; ACE <c>GameActionAcceptTrade</c> reads the first six fields).</summary>
    public const uint AcceptTrade = 0x01FA;

    /// <summary>DeclineTrade (no payload; <c>CM_Trade::Event_DeclineTrade</c>, 11.6096 0x006AE1D0; ACE <c>GameActionDeclineTrade</c>).</summary>
    public const uint DeclineTrade = 0x01FB;

    /// <summary>ResetTrade (no payload; <c>CM_Trade::Event_ResetTrade</c>, 11.6096 0x006AE330; ACE <c>GameActionResetTrade</c>).</summary>
    public const uint ResetTrade = 0x0204;

    // The barber window's Apply.

    /// <summary>FinishBarber {the same 16 u32 as StartBarber} (<c>CM_Character::Event_FinishBarber</c>, 11.6096 0x006A2CE0; ACE <c>GameActionFinishBarber</c>).</summary>
    public const uint FinishBarber = 0x0311;

    /// <summary>AbuseLogRequest {String16L name, u32 status, String16L complaint} (<c>CM_Character::Event_AbuseLogRequest</c>, 11.6096 0x006A3850; ACE has no handler and answers nothing).</summary>
    public const uint AbuseLogRequest = 0x0140;

    /// <summary>PingRequest, no payload (<c>CM_Character::Event_RequestPing</c>, 11.6096 0x006A27C0; ACE <c>GameActionPingRequest</c> answers PingResponse 0x01EA).</summary>
    public const uint PingRequest = 0x01E9;

    /// <summary>Jump (56 bytes, retail <c>JumpPack</c>).</summary>
    public const uint Jump = 0xF61B;

    /// <summary>MoveToState.</summary>
    public const uint MoveToState = 0xF61C;

    /// <summary>AutonomousPosition.</summary>
    public const uint AutonomousPosition = 0xF753;

    // Retail-gap S07 (allegiance): the allegiance tab's actions (ACE GameActionType.cs).

    /// <summary>SwearAllegiance {u32 target} (<c>CM_Allegiance::Event_SwearAllegiance</c>, 11.6096 0x006A80F0; ACE <c>GameActionSwearAllegiance</c>).</summary>
    public const uint SwearAllegiance = 0x001D;

    /// <summary>BreakAllegiance {u32 target} (<c>CM_Allegiance::Event_BreakAllegiance</c>, 11.6096 0x006A78E0; ACE <c>GameActionBreakAllegiance</c>).</summary>
    public const uint BreakAllegiance = 0x001E;

    /// <summary>AllegianceUpdateRequest {u32 on} (<c>CM_Allegiance::Event_UpdateRequest</c>, 11.6096 0x006A81C0; ACE <c>GameActionAllegianceUpdateRequest</c>, which ignores the word).</summary>
    public const uint AllegianceUpdateRequest = 0x001F;
}

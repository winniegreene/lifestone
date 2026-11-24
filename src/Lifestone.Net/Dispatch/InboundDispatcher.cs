using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Net.Dispatch;

/// <summary>
/// Decodes one reassembled server-to-client message and calls the matching <see cref="IInboundMessageHandler"/>
/// member. The one decode path for live play, replay and fixtures. It never throws on bad input: a body it cannot parse
/// goes to <see cref="IInboundMessageHandler.OnMalformed"/>. Exceptions thrown by the handler itself propagate.
/// </summary>
/// <remarks>
/// <para>N3 decodes the login and character-select messages (F658, F7E1, F7E5, F7E7, F7EA, F643, F655, F659, F7DC,
/// F7C1, F7DF, F746, F653, F7E0). N7 adds the world (F745 and F7DB, F747, F748, F74C, F74E, F74B, F751, F749, F74A,
/// F625, F750, F755), local chat (0x02BB, 0x02BC, 0x01E0, 0x01E2) and six game events inside F7B0 (0x02BD Tell, 0x0004
/// PopupString, 0x028A and 0x028B WeenieError, 0x02EB TransientString, 0x01C7 UseDone, 0x01C0 UpdateHealth). N10 adds
/// the player's own state: GameEvent 0x0013 PlayerDescription and the PrivateUpdate messages 0x02CD PropertyInt, 0x02CF
/// PropertyInt64, 0x02DD Skill, 0x02E3 Attribute, 0x02E7 Vital and 0x02E9 Attribute2ndLevel. Every other game event
/// reaches <see cref="IInboundMessageHandler.OnGameEvent"/> with its header and payload; every other opcode reaches
/// <see cref="IInboundMessageHandler.OnUnknown"/>.</para>
/// <para>M3 1.2 s0 adds the inventory, combat, magic and admin messages: GM 0x0024, 0x0197, 0x019E, 0x02CE, 0x02DA and 0xEA60, and
/// the game events 0x0022, 0x0023, 0x00A0, 0x019A, 0x01AC, 0x01AD, 0x01B1-0x01B4, 0x02C1-0x02C8 and 0x0312, each to its own
/// callback (<c>OnInventoryRemoveObject</c> ... <c>OnMagicPurgeBadEnchantments</c>).</para>
/// <para>M5 6 w1 adds the game events 0x0274 and 0x0276 (the confirmation dialog) and 0x0021, 0x0029 and 0x0295 (the login notices), and the
/// property updates GM 0x02D0, 0x02D1, 0x02D2, 0x02D4, 0x02D6, 0x02D7, 0x02D8, 0x02D9 and 0x02DB (<c>OnConfirmationRequest</c> ...
/// <c>OnPrivatePosition</c>). GM 0x02D3 and 0x02D5 are named in <see cref="MessageOpcodes"/> and still arrive unknown: ACE never sends them.</para>
/// <para>The quest page (slice e1) adds the game events 0x0314 SendClientContractTrackerTable and 0x0315 SendClientContractTracker (<c>OnContractTrackerTable</c>,
/// <c>OnContractTracker</c>).</para>
/// <para>The retail-gap slice S09 adds the game event 0x01A8 MagicRemoveSpell (<c>OnMagicRemoveSpell</c>).</para>
/// <para>A message is decoded only when its parser read every byte (<see cref="MessageCodec"/>): a truncated message,
/// one with trailing bytes, or an opcode-only signal that carries a body is malformed, with a reason naming the message
/// (for a game event, the envelope's opcode and the event type).</para>
/// <para>The small world messages (F747, F748, F74E, F74B, F751, F749, F74A, F750, F755) and the PrivateUpdate messages
/// decode into structs and are dispatched without allocating; F748 UpdatePosition is the hot path (m2-plan §3.3 N7,
/// AllocationTests).</para>
/// </remarks>
public static class InboundDispatcher
{
    /// <summary>Dispatches <paramref name="body"/> (the whole message, starting with its u32 opcode) to <paramref name="handler"/>.</summary>
    public static DispatchResult Dispatch(in InboundContext context, ReadOnlySpan<byte> body, IInboundMessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (!MessageCodec.TryReadOpcode(body, out var opcode))
        {
            handler.OnMalformed(context, 0, body.Length, "shorter than a message opcode");
            return new DispatchResult(DispatchOutcome.Malformed, 0);
        }

        switch (opcode)
        {
            case MessageOpcodes.CharacterList:
                if (CharacterListCodec.TryParse(body, out var characterList))
                {
                    handler.OnCharacterList(context, characterList);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F658 CharacterList: truncated, trailing bytes or a count larger than the message");

            case MessageOpcodes.ServerName:
                if (ServerNameCodec.TryParse(body, out var serverName))
                {
                    handler.OnServerName(context, serverName);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F7E1 ServerName: truncated or trailing bytes");

            case MessageOpcodes.DddInterrogation:
                if (DddCodec.TryParseInterrogation(body, out var interrogation))
                {
                    handler.OnDddInterrogation(context, interrogation);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F7E5 DDD_Interrogation: truncated, trailing bytes or a language count larger than the message");

            case MessageOpcodes.DddBegin:
                if (DddCodec.TryParseBegin(body, out var begin))
                {
                    handler.OnDddBegin(context, begin);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F7E7 DDD_BeginDDD: truncated, trailing bytes or a missing-iteration list that does not fit");

            case MessageOpcodes.DddEnd:
                if (DddCodec.IsEnd(body))
                {
                    handler.OnDddEnd(context);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F7EA DDD_EndDDD: carries a body (it is the opcode alone)");

            case MessageOpcodes.CharacterCreateResponse:
                if (CharGenResponseCodec.TryParse(body, out var charGen))
                {
                    handler.OnCharGenResponse(context, charGen);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F643 CharacterCreateResponse: truncated or trailing bytes");

            case MessageOpcodes.CharacterDelete:
                if (CharacterDeleteCodec.IsAcknowledgement(body))
                {
                    handler.OnCharacterDeleteAck(context);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F655 CharacterDelete acknowledgement: carries a body (it is the opcode alone)");

            case MessageOpcodes.CharacterError:
                if (CharacterErrorCodec.TryParse(body, out var characterError))
                {
                    handler.OnCharacterError(context, characterError);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F659 CharacterError: not exactly one u32 code");

            case MessageOpcodes.AccountBoot:
                if (AccountBootCodec.TryParse(body, out var boot))
                {
                    handler.OnAccountBoot(context, boot);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F7DC AccountBoot: neither empty nor one String16L reason");

            case MessageOpcodes.AccountBanned:
                if (AccountBannedCodec.TryParse(body, out var banned))
                {
                    handler.OnAccountBanned(context, banned);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F7C1 AccountBanned: not a u32 and an optional String16L reason");

            case MessageOpcodes.CharacterEnterWorldServerReady:
                if (CharacterEnterWorldCodec.IsServerReady(body))
                {
                    handler.OnEnterWorldServerReady(context);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F7DF CharacterEnterWorldServerReady: carries a body (it is the opcode alone)");

            case MessageOpcodes.PlayerCreate:
                if (PlayerCreateCodec.TryParse(body, out var playerCreate))
                {
                    handler.OnPlayerCreate(context, playerCreate);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F746 PlayerCreate: not exactly one u32 GUID");

            case MessageOpcodes.CharacterLogOff:
                if (CharacterLogOffCodec.IsServerLogOff(body))
                {
                    handler.OnCharacterLogOff(context);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F653 CharacterLogOff: carries a body (the server's is the opcode alone)");

            case MessageOpcodes.ServerMessage:
                if (ServerMessageCodec.TryParse(body, out var serverMessage))
                {
                    handler.OnServerMessage(context, serverMessage);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F7E0 ServerMessage: not a String16L and an i32 chat type");

            case MessageOpcodes.GameEvent:
                if (GameEventEnvelope.TryReadHeader(body, out var header))
                {
                    return DispatchGameEvent(context, body, header, handler);
                }

                return Malformed(context, opcode, body, handler, "F7B0 GameEvent: shorter than its 16-byte header");

            // World (N7).

            case MessageOpcodes.ObjectCreate or MessageOpcodes.UpdateObject:
                if (CreateObjectCodec.TryParse(body, opcode, out var create))
                {
                    handler.OnCreateObject(context, create, opcode == MessageOpcodes.UpdateObject);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, opcode == MessageOpcodes.UpdateObject
                    ? "F7DB UpdateObject: truncated, trailing bytes, a ModelData marker other than 0x11, an unknown movement type or a movement body that does not fill its length"
                    : "F745 ObjectCreate: truncated, trailing bytes, a ModelData marker other than 0x11, an unknown movement type or a movement body that does not fill its length");

            case MessageOpcodes.ObjectDelete:
                if (ObjectEventCodecs.TryParseDelete(body, out var delete))
                {
                    handler.OnDeleteObject(context, delete);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F747 ObjectDelete: not exactly a GUID, a u16 instance sequence and its pad");

            case MessageOpcodes.UpdatePosition:
                if (UpdatePositionCodec.TryParse(body, out var position))
                {
                    handler.OnUpdatePosition(context, position);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F748 UpdatePosition: truncated, or trailing bytes after the four sequences");

            case MessageOpcodes.UpdateMotion:
                if (UpdateMotionCodec.TryParse(body, out var motion))
                {
                    handler.OnUpdateMotion(context, motion);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F74C UpdateMotion: truncated, trailing bytes or an unknown movement type");

            case MessageOpcodes.VectorUpdate:
                if (ObjectEventCodecs.TryParseVector(body, out var vector))
                {
                    handler.OnVectorUpdate(context, vector);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F74E VectorUpdate: not exactly a GUID, two vectors and two sequences");

            case MessageOpcodes.SetState:
                if (ObjectEventCodecs.TryParseSetState(body, out var setState))
                {
                    handler.OnSetState(context, setState);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F74B SetState: not exactly a GUID, a state and two sequences");

            case MessageOpcodes.PlayerTeleport:
                if (ObjectEventCodecs.TryParseTeleport(body, out var teleport))
                {
                    handler.OnPlayerTeleport(context, teleport);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F751 PlayerTeleport: not exactly a u16 teleport sequence and its pad");

            case MessageOpcodes.ParentEvent:
                if (ObjectEventCodecs.TryParseParent(body, out var parent))
                {
                    handler.OnParentEvent(context, parent);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F749 ParentEvent: not exactly two GUIDs, a location, a placement and two sequences");

            case MessageOpcodes.PickupEvent:
                if (ObjectEventCodecs.TryParsePickup(body, out var pickup))
                {
                    handler.OnPickupEvent(context, pickup);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F74A PickupEvent: not exactly a GUID and two sequences");

            case MessageOpcodes.ObjDescEvent:
                if (ObjDescEventCodec.TryParse(body, out var objDesc))
                {
                    handler.OnObjDescEvent(context, objDesc);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F625 ObjDescEvent: truncated, trailing bytes or a ModelData marker other than 0x11");

            case MessageOpcodes.Sound:
                if (ObjectEventCodecs.TryParseSound(body, out var sound))
                {
                    handler.OnSound(context, sound);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F750 Sound: not exactly a GUID, a sound and a volume");

            case MessageOpcodes.PlayEffect:
                if (ObjectEventCodecs.TryParseEffect(body, out var effect))
                {
                    handler.OnPlayEffect(context, effect);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F755 PlayEffect: not exactly a GUID, a script and a speed");

            // Chat (N7).

            case MessageOpcodes.HearSpeech or MessageOpcodes.HearRangedSpeech:
                if (ChatCodecs.TryParseSpeech(body, out var speech))
                {
                    handler.OnSpeech(context, speech);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, opcode == MessageOpcodes.HearRangedSpeech
                    ? "02BC HearRangedSpeech: not two String16L, a GUID, a range and a chat type"
                    : "02BB HearSpeech: not two String16L, a GUID and a chat type");

            case MessageOpcodes.EmoteText or MessageOpcodes.SoulEmote:
                if (ChatCodecs.TryParseEmote(body, out var emote))
                {
                    handler.OnEmote(context, emote);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, opcode == MessageOpcodes.SoulEmote
                    ? "01E2 SoulEmote: not a GUID and two String16L"
                    : "01E0 EmoteText: not a GUID and two String16L");

            // The player's own updates (N10).

            case MessageOpcodes.PrivateUpdatePropertyInt or MessageOpcodes.PrivateUpdatePropertyInt64 or MessageOpcodes.PrivateUpdateSkill
                or MessageOpcodes.PrivateUpdateAttribute or MessageOpcodes.PrivateUpdateVital or MessageOpcodes.PrivateUpdateAttribute2ndLevel:
                if (PrivateUpdateCodec.TryParse(body, out var update))
                {
                    handler.OnPrivateUpdate(context, update);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PrivateUpdateCodec.MalformedReason(opcode));

            // M3 1.2 s0: inventory, combat, public updates and admin.

            case MessageOpcodes.InventoryRemoveObject:
                if (InventoryCodecs.TryParseRemoveObject(body, out var inventoryRemoveObject))
                {
                    handler.OnInventoryRemoveObject(context, inventoryRemoveObject);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "0024 InventoryRemoveObject: not exactly a u32 GUID");

            case MessageOpcodes.SetStackSize:
                if (InventoryCodecs.TryParseSetStackSize(body, out var setStackSize))
                {
                    handler.OnSetStackSize(context, setStackSize);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "0197 SetStackSize: not exactly a u8 sequence, a GUID, a stack size and a value");

            case MessageOpcodes.PlayerKilled:
                if (CombatCodecs.TryParsePlayerKilled(body, out var playerKilled))
                {
                    handler.OnPlayerKilled(context, playerKilled);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "019E PlayerKilled: not a String16L, a victim GUID and a killer GUID");

            case MessageOpcodes.PublicUpdatePropertyInt:
                if (InventoryCodecs.TryParsePublicUpdatePropertyInt(body, out var publicUpdatePropertyInt))
                {
                    handler.OnPublicUpdatePropertyInt(context, publicUpdatePropertyInt);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "02CE PublicUpdatePropertyInt: not exactly a u8 sequence, a GUID, a property and an i32 value");

            case MessageOpcodes.PublicUpdateInstanceId:
                if (InventoryCodecs.TryParsePublicUpdateInstanceId(body, out var publicUpdateInstanceId))
                {
                    handler.OnPublicUpdateInstanceId(context, publicUpdateInstanceId);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "02DA PublicUpdateInstanceId: not exactly a u8 sequence, a GUID, a property and a u32 value");

            // M5 6 w1: the property updates (D31).

            case MessageOpcodes.PublicUpdatePropertyInt64:
                if (PropertyUpdateCodecs.TryParsePublicInt64(body, out var publicInt64))
                {
                    handler.OnPublicPropertyInt64(context, publicInt64);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PropertyUpdateCodecs.MalformedReason(opcode));

            case MessageOpcodes.PublicUpdatePropertyBool:
                if (PropertyUpdateCodecs.TryParsePublicBool(body, out var publicBool))
                {
                    handler.OnPublicPropertyBool(context, publicBool);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PropertyUpdateCodecs.MalformedReason(opcode));

            case MessageOpcodes.PublicUpdatePropertyFloat:
                if (PropertyUpdateCodecs.TryParsePublicFloat(body, out var publicFloat))
                {
                    handler.OnPublicPropertyFloat(context, publicFloat);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PropertyUpdateCodecs.MalformedReason(opcode));

            case MessageOpcodes.PublicUpdatePropertyString:
                if (PropertyUpdateCodecs.TryParsePublicString(body, out var publicString))
                {
                    handler.OnPublicPropertyString(context, publicString);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PropertyUpdateCodecs.MalformedReason(opcode));

            case MessageOpcodes.PublicUpdatePropertyDataId:
                if (PropertyUpdateCodecs.TryParsePublicDataId(body, out var publicDataId))
                {
                    handler.OnPublicPropertyDataId(context, publicDataId);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PropertyUpdateCodecs.MalformedReason(opcode));

            case MessageOpcodes.PrivateUpdatePropertyBool:
                if (PropertyUpdateCodecs.TryParsePrivateBool(body, out var privateBool))
                {
                    handler.OnPrivatePropertyBool(context, privateBool);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PropertyUpdateCodecs.MalformedReason(opcode));

            case MessageOpcodes.PrivateUpdatePropertyInstanceId:
                if (PropertyUpdateCodecs.TryParsePrivateInstanceId(body, out var privateInstanceId))
                {
                    handler.OnPrivatePropertyInstanceId(context, privateInstanceId);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PropertyUpdateCodecs.MalformedReason(opcode));

            case MessageOpcodes.PrivateUpdatePropertyDataId:
                if (PropertyUpdateCodecs.TryParsePrivateDataId(body, out var privateDataId))
                {
                    handler.OnPrivatePropertyDataId(context, privateDataId);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PropertyUpdateCodecs.MalformedReason(opcode));

            case MessageOpcodes.PrivateUpdatePosition:
                if (PropertyUpdateCodecs.TryParsePrivatePosition(body, out var privatePosition))
                {
                    handler.OnPrivatePosition(context, privatePosition);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, PropertyUpdateCodecs.MalformedReason(opcode));

            case MessageOpcodes.AdminEnvirons:
                if (AdminEnvironsCodec.TryParse(body, out var adminEnvirons))
                {
                    handler.OnAdminEnvirons(context, adminEnvirons);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "EA60 AdminEnvirons: not exactly one u32 environ id");

            case MessageOpcodes.TurbineChat:
                if (TurbineChatCodec.TryParse(body, out var turbineChat))
                {
                    handler.OnTurbineChat(context, turbineChat!);
                    return Decoded(opcode);
                }

                return Malformed(context, opcode, body, handler, "F7DE TurbineChat: not an event or a response blob that fits the message");

            default:
                handler.OnUnknown(context, opcode, body);
                return new DispatchResult(DispatchOutcome.Unknown, opcode);
        }
    }

    /// <summary>The game events N7 and N10 decode reach their callbacks; every other one reaches OnGameEvent.</summary>
    private static DispatchResult DispatchGameEvent(in InboundContext context, ReadOnlySpan<byte> body, in GameEventHeader header, IInboundMessageHandler handler)
    {
        switch (header.EventType)
        {
            case GameEventTypes.Tell:
                if (GameEventCodecs.TryParseTell(body, out var tell))
                {
                    handler.OnTell(context, header, tell);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02BD Tell: not two String16L and four words");

            case GameEventTypes.PopupString:
                if (GameEventCodecs.TryParsePopup(body, out var popup))
                {
                    handler.OnPopup(context, header, popup);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0004 PopupString: not exactly one String16L");

            case GameEventTypes.WeenieError or GameEventTypes.WeenieErrorWithString:
                var withString = header.EventType == GameEventTypes.WeenieErrorWithString;
                if (GameEventCodecs.TryParseWeenieError(body, withString, out var error))
                {
                    handler.OnWeenieError(context, header, error);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, withString
                    ? "F7B0 GameEvent 0x028B WeenieErrorWithString: not a u32 code and one String16L"
                    : "F7B0 GameEvent 0x028A WeenieError: not exactly one u32 code");

            case GameEventTypes.TransientString:
                if (GameEventCodecs.TryParseTransientString(body, out var transient))
                {
                    handler.OnTransientString(context, header, transient);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02EB CommunicationTransientString: not exactly one String16L");

            case GameEventTypes.UseDone:
                if (GameEventCodecs.TryParseUseDone(body, out var useDone))
                {
                    handler.OnUseDone(context, header, useDone);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01C7 UseDone: not exactly one u32 code");

            case GameEventTypes.UpdateHealth:
                if (GameEventCodecs.TryParseUpdateHealth(body, out var health))
                {
                    handler.OnUpdateHealth(context, header, health);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01C0 UpdateHealth: not exactly a GUID and a health fraction");

            case GameEventTypes.AttackDone:
                if (AttackEventCodecs.TryParseAttackDone(body, out var attackDone))
                {
                    handler.OnAttackDone(context, header, attackDone);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01A7 AttackDone: not exactly one u32 WeenieError");

            case GameEventTypes.CombatCommenceAttack:
                if (AttackEventCodecs.TryParseCommenceAttack(body))
                {
                    handler.OnCommenceAttack(context, header, default);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01B8 CombatCommenceAttack: carries a payload (it is the envelope alone)");

            case GameEventTypes.PlayerDescription:
                if (PlayerDescriptionCodec.TryParse(body, out var description, out var reason))
                {
                    handler.OnPlayerDescription(context, header, description);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, reason);

            // M3 1.2 s0: inventory, combat and magic events.

            case GameEventTypes.InventoryPutObjInContainer:
                if (InventoryCodecs.TryParsePutObjInContainer(body, out var inventoryPutObjInContainer))
                {
                    handler.OnInventoryPutObjInContainer(context, header, inventoryPutObjInContainer);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0022 InventoryPutObjInContainer: not exactly an item, a container, a placement and a container type");

            case GameEventTypes.WieldObject:
                if (InventoryCodecs.TryParseWieldObject(body, out var wieldObject))
                {
                    handler.OnWieldObject(context, header, wieldObject);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0023 WieldObject: not exactly an item and an equip mask");

            case GameEventTypes.InventoryPutObjectIn3D:
                if (InventoryCodecs.TryParsePutObjectIn3D(body, out var inventoryPutObjectIn3D))
                {
                    handler.OnInventoryPutObjectIn3D(context, header, inventoryPutObjectIn3D);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x019A InventoryPutObjectIn3D: not exactly one u32 GUID");

            case GameEventTypes.InventoryServerSaysFailed:
                if (InventoryCodecs.TryParseServerSaysFailed(body, out var inventoryServerSaysFailed))
                {
                    handler.OnInventoryServerSaysFailed(context, header, inventoryServerSaysFailed);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x00A0 InventoryServerSaysFailed: not exactly an item GUID and a WeenieError");

            case GameEventTypes.ViewContents:
                if (ContainerCodecs.TryParseViewContents(body, out var viewContents))
                {
                    handler.OnViewContents(context, header, viewContents);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0196 ViewContents: not exactly a container, a count and that many item and container-type pairs");

            case GameEventTypes.CloseGroundContainer:
                if (ContainerCodecs.TryParseCloseGroundContainer(body, out var closeGroundContainer))
                {
                    handler.OnCloseGroundContainer(context, header, closeGroundContainer);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0052 CloseGroundContainer: not exactly one u32 GUID");

            case GameEventTypes.ApproachVendor:
                if (VendorCodecs.TryParseApproachVendor(body, out var approachVendor, out var approachVendorReason))
                {
                    handler.OnApproachVendor(context, header, approachVendor);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0062 ApproachVendor: " + approachVendorReason);

            case GameEventTypes.IdentifyObjectResponse:
                if (AppraiseCodecs.TryParseIdentifyResponse(body, out var identifyResponse, out var identifyResponseReason))
                {
                    handler.OnIdentifyResponse(context, header, identifyResponse);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x00C9 IdentifyObjectResponse: " + identifyResponseReason);

            case GameEventTypes.VictimNotification:
                if (CombatCodecs.TryParseVictim(body, out var victimNotification))
                {
                    handler.OnVictimNotification(context, header, victimNotification);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01AC VictimNotification: not exactly one String16L");

            case GameEventTypes.KillerNotification:
                if (CombatCodecs.TryParseKiller(body, out var killerNotification))
                {
                    handler.OnKillerNotification(context, header, killerNotification);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01AD KillerNotification: not exactly one String16L");

            case GameEventTypes.AttackerNotification:
                if (CombatCodecs.TryParseAttacker(body, out var attackerNotification))
                {
                    handler.OnAttackerNotification(context, header, attackerNotification);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01B1 AttackerNotification: not a String16L, a damage type, a double, a damage, a critical word and a u64");

            case GameEventTypes.DefenderNotification:
                if (CombatCodecs.TryParseDefender(body, out var defenderNotification))
                {
                    handler.OnDefenderNotification(context, header, defenderNotification);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01B2 DefenderNotification: not a String16L, a damage type, a double, a damage, a location, a critical word and a u64");

            case GameEventTypes.EvasionAttackerNotification:
                if (CombatCodecs.TryParseEvasionAttacker(body, out var evasionAttackerNotification))
                {
                    handler.OnEvasionAttackerNotification(context, header, evasionAttackerNotification);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01B3 EvasionAttackerNotification: not exactly one String16L");

            case GameEventTypes.EvasionDefenderNotification:
                if (CombatCodecs.TryParseEvasionDefender(body, out var evasionDefenderNotification))
                {
                    handler.OnEvasionDefenderNotification(context, header, evasionDefenderNotification);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01B4 EvasionDefenderNotification: not exactly one String16L");

            case GameEventTypes.MagicUpdateSpell:
                if (MagicCodecs.TryParseUpdateSpell(body, out var magicUpdateSpell))
                {
                    handler.OnMagicUpdateSpell(context, header, magicUpdateSpell);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02C1 MagicUpdateSpell: not exactly a u16 spell and a u16 layer");

            case GameEventTypes.MagicRemoveSpell: // retail gap S09
                if (MagicCodecs.TryParseRemoveSpell(body, out var magicRemoveSpell))
                {
                    handler.OnMagicRemoveSpell(context, header, magicRemoveSpell);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01A8 MagicRemoveSpell: not exactly a u16 spell and a u16 layer");

            case GameEventTypes.MagicUpdateEnchantment:
                if (MagicCodecs.TryParseUpdateEnchantment(body, out var magicUpdateEnchantment))
                {
                    handler.OnMagicUpdateEnchantment(context, header, magicUpdateEnchantment);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02C2 MagicUpdateEnchantment: not exactly one 60 or 64 byte enchantment");

            case GameEventTypes.MagicRemoveEnchantment:
                if (MagicCodecs.TryParseRemoveEnchantment(body, out var magicRemoveEnchantment))
                {
                    handler.OnMagicRemoveEnchantment(context, header, magicRemoveEnchantment);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02C3 MagicRemoveEnchantment: not exactly a u16 spell and a u16 layer");

            case GameEventTypes.MagicUpdateMultipleEnchantments:
                if (MagicCodecs.TryParseUpdateMultipleEnchantments(body, out var magicUpdateMultipleEnchantments))
                {
                    handler.OnMagicUpdateMultipleEnchantments(context, header, magicUpdateMultipleEnchantments);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02C4 MagicUpdateMultipleEnchantments: not a count and that many enchantments");

            case GameEventTypes.MagicRemoveMultipleEnchantments:
                if (MagicCodecs.TryParseRemoveMultipleEnchantments(body, out var magicRemoveMultipleEnchantments))
                {
                    handler.OnMagicRemoveMultipleEnchantments(context, header, magicRemoveMultipleEnchantments);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02C5 MagicRemoveMultipleEnchantments: not a count and that many spell and layer pairs");

            case GameEventTypes.MagicPurgeEnchantments:
                if (MagicCodecs.HasNoPayload(body))
                {
                    handler.OnMagicPurgeEnchantments(context, header, default);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02C6 MagicPurgeEnchantments: carries a payload (it is the envelope alone)");

            case GameEventTypes.MagicDispelEnchantment:
                if (MagicCodecs.TryParseDispelEnchantment(body, out var magicDispelEnchantment))
                {
                    handler.OnMagicDispelEnchantment(context, header, magicDispelEnchantment);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02C7 MagicDispelEnchantment: not exactly a u16 spell and a u16 layer");

            case GameEventTypes.MagicDispelMultipleEnchantments:
                if (MagicCodecs.TryParseDispelMultipleEnchantments(body, out var magicDispelMultipleEnchantments))
                {
                    handler.OnMagicDispelMultipleEnchantments(context, header, magicDispelMultipleEnchantments);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02C8 MagicDispelMultipleEnchantments: not a count and that many spell and layer pairs");

            case GameEventTypes.MagicPurgeBadEnchantments:
                if (MagicCodecs.HasNoPayload(body))
                {
                    handler.OnMagicPurgeBadEnchantments(context, header, default);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0312 MagicPurgeBadEnchantments: carries a payload (it is the envelope alone)");

            // M5 6 w1: the confirmation dialog and the login notices.

            case GameEventTypes.CharacterConfirmationRequest:
                if (GameEventCodecs.TryParseConfirmationRequest(body, out var confirmationRequest))
                {
                    handler.OnConfirmationRequest(context, header, confirmationRequest);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0274 CharacterConfirmationRequest: not exactly a u32 type, a u32 context and a String16L");

            case GameEventTypes.CharacterConfirmationDone:
                if (GameEventCodecs.TryParseConfirmationDone(body, out var confirmationDone))
                {
                    handler.OnConfirmationDone(context, header, confirmationDone);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0276 CharacterConfirmationDone: not exactly a u32 type and a u32 context");

            case GameEventTypes.SetTurbineChatChannels:
                if (GameEventCodecs.TryParseTurbineChatChannels(body, out var turbineChannels))
                {
                    handler.OnTurbineChatChannels(context, header, turbineChannels);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0295 SetTurbineChatChannels: not exactly ten u32");

            case GameEventTypes.ChannelBroadcast:
                if (ChatEventCodecs.TryParseChannelBroadcast(body, out var channelBroadcast))
                {
                    handler.OnChannelBroadcast(context, header, channelBroadcast!);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0147 ChannelBroadcast: not exactly a u32 and two String16L");

            case GameEventTypes.QueryAgeResponse:
                if (ChatEventCodecs.TryParseQueryAgeResponse(body, out var ageResponse))
                {
                    handler.OnQueryAgeResponse(context, header, ageResponse!);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01C3 QueryAgeResponse: not exactly two String16L");

            case GameEventTypes.SetSquelchDb:
                if (ChatEventCodecs.TryParseSquelchDb(body, out var squelchDb))
                {
                    handler.OnSetSquelchDb(context, header, squelchDb!);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01F4 SetSquelchDB: not two hash tables and a SquelchInfo within the bounds");

            case GameEventTypes.CharacterTitle:
                if (GameEventCodecs.TryParseCharacterTitle(body, out var characterTitle))
                {
                    handler.OnCharacterTitle(context, header, characterTitle);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0029 CharacterTitle: not exactly a u32 marker, a u32 title, a count and that many u32");

            case GameEventTypes.AddOrSetCharacterTitle: // retail-gap S15
                if (TitleCodecs.TryParseAddOrSetCharacterTitle(body, out var addOrSetTitle, out var addOrSetTitleReason))
                {
                    handler.OnAddOrSetCharacterTitle(context, header, addOrSetTitle);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x002B AddOrSetCharacterTitle: " + addOrSetTitleReason);

            case GameEventTypes.FriendsListUpdate:
                if (GameEventCodecs.TryParseFriendsListUpdate(body, out var friendsList))
                {
                    handler.OnFriendsListUpdate(context, header, friendsList);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0021 FriendsListUpdate: not a count of friends and an update type");

            // Retail-gap S07 (allegiance): the allegiance events.

            case GameEventTypes.AllegianceUpdate:
                if (AllegianceCodecs.TryParseAllegianceUpdate(body, out var allegianceUpdate, out var allegianceUpdateReason))
                {
                    handler.OnAllegianceUpdate(context, header, allegianceUpdate);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0020 AllegianceUpdate: " + allegianceUpdateReason);

            case GameEventTypes.AllegianceUpdateAborted:
                if (AllegianceCodecs.TryParseUpdateAborted(body, out var allegianceAborted))
                {
                    handler.OnAllegianceUpdateAborted(context, header, allegianceAborted);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0003 AllegianceUpdateAborted: not exactly one u32 error");

            case GameEventTypes.AllegianceUpdateDone:
                if (AllegianceCodecs.TryParseUpdateDone(body, out var allegianceDone))
                {
                    handler.OnAllegianceUpdateDone(context, header, allegianceDone);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01C8 AllegianceAllegianceUpdateDone: not exactly one u32 error");

            case GameEventTypes.AllegianceLoginNotification:
                if (AllegianceCodecs.TryParseLoginNotification(body, out var allegianceLogin))
                {
                    handler.OnAllegianceLoginNotification(context, header, allegianceLogin);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x027A AllegianceLoginNotificationEvent: not exactly two u32");

            case GameEventTypes.AllegianceInfoResponse:
                if (AllegianceCodecs.TryParseAllegianceInfoResponse(body, out var allegianceInfo, out var allegianceInfoReason))
                {
                    handler.OnAllegianceInfoResponse(context, header, allegianceInfo);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x027C AllegianceInfoResponse: " + allegianceInfoReason);

            // The support pages: the link page's ping answer and the portal storm (docs/retail-ui.md section 23.23).

            case GameEventTypes.PingResponse:
                if (SupportEventCodecs.TryParsePingResponse(body))
                {
                    handler.OnPingResponse(context, header);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01EA PingResponse: carries a payload");

            case GameEventTypes.PortalStormBrewing:
            case GameEventTypes.PortalStormImminent:
            case GameEventTypes.PortalStorm:
            case GameEventTypes.PortalStormSubsided:
                if (SupportEventCodecs.TryParsePortalStorm(header.EventType, body, out var portalStorm))
                {
                    handler.OnPortalStorm(context, header, portalStorm);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, $"F7B0 GameEvent 0x{header.EventType:X4} portal storm: not one f32 extent (0x02C9, 0x02CA) or not empty (0x02CB, 0x02CC)");

            // M6 villa: the housing events.

            case GameEventTypes.HouseProfile:
                if (HouseCodecs.TryParseHouseProfile(body, out var houseProfile, out var houseProfileReason))
                {
                    handler.OnHouseProfile(context, header, houseProfile);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x021D HouseProfile: " + houseProfileReason);

            case GameEventTypes.HouseData:
                if (HouseCodecs.TryParseHouseData(body, out var houseData, out var houseDataReason))
                {
                    handler.OnHouseData(context, header, houseData);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0225 HouseData: " + houseDataReason);

            case GameEventTypes.HouseStatus:
                if (HouseCodecs.TryParseHouseStatus(body, out var houseStatus))
                {
                    handler.OnHouseStatus(context, header, houseStatus);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0226 HouseStatus: not exactly one u32 notice");

            case GameEventTypes.StartBarber:
                if (BarberCodecs.TryParseStartBarber(body, out var startBarber, out var startBarberReason))
                {
                    handler.OnStartBarber(context, header, startBarber);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0075 StartBarber: " + startBarberReason);

            case GameEventTypes.UpdateRentTime:
                if (HouseCodecs.TryParseUpdateRentTime(body, out var rentTime))
                {
                    handler.OnUpdateRentTime(context, header, rentTime);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0227 UpdateRentTime: not exactly one u32 time");

            case GameEventTypes.UpdateRentPayment:
                if (HouseCodecs.TryParseUpdateRentPayment(body, out var rentPayment, out var rentPaymentReason))
                {
                    handler.OnUpdateRentPayment(context, header, rentPayment);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0228 UpdateRentPayment: " + rentPaymentReason);

            case GameEventTypes.HouseUpdateRestrictions:
                if (HouseCodecs.TryParseHouseRestrictions(body, out var restrictions, out var restrictionsReason))
                {
                    handler.OnHouseRestrictions(context, header, restrictions);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0248 HouseUpdateRestrictions: " + restrictionsReason);

            case GameEventTypes.HouseTransaction:
                if (HouseCodecs.TryParseHouseTransaction(body, out var transaction))
                {
                    handler.OnHouseTransaction(context, header, transaction);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0259 HouseTransaction: not exactly one u32 notice");

            case GameEventTypes.AvailableHouses:
                if (HouseCodecs.TryParseAvailableHouses(body, out var availableHouses, out var availableHousesReason))
                {
                    handler.OnAvailableHouses(context, header, availableHouses);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0271 AvailableHouses: " + availableHousesReason);

            // Retail-gap S12: the books page's answers (BookCodecs).

            case GameEventTypes.BookDataResponse:
                if (BookCodecs.TryParseBookData(body, out var bookData, out var bookDataReason))
                {
                    handler.OnBookData(context, header, bookData);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x00B4 BookDataResponse: " + bookDataReason);

            case GameEventTypes.BookModifyPageResponse:
                if (BookCodecs.TryParsePageAnswer(body, out var bookModify, out var bookModifyReason))
                {
                    handler.OnBookModifyPageResponse(context, header, bookModify);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x00B5 BookModifyPageResponse: " + bookModifyReason);

            case GameEventTypes.BookAddPageResponse:
                if (BookCodecs.TryParsePageAnswer(body, out var bookAdd, out var bookAddReason))
                {
                    handler.OnBookAddPageResponse(context, header, bookAdd);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x00B6 BookAddPageResponse: " + bookAddReason);

            case GameEventTypes.BookDeletePageResponse:
                if (BookCodecs.TryParsePageAnswer(body, out var bookDelete, out var bookDeleteReason))
                {
                    handler.OnBookDeletePageResponse(context, header, bookDelete);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x00B7 BookDeletePageResponse: " + bookDeleteReason);

            case GameEventTypes.BookPageDataResponse:
                if (BookCodecs.TryParseBookPageData(body, out var bookPage, out var bookPageReason))
                {
                    handler.OnBookPageData(context, header, bookPage);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x00B8 BookPageDataResponse: " + bookPageReason);

            // Chess (the mini-game page): the six game events (docs/protocol.md section 5.9).

            case GameEventTypes.JoinGameResponse:
                if (ChessCodecs.TryParseJoinGameResponse(body, out var chessJoin, out var chessJoinReason))
                {
                    handler.OnChessJoinResponse(context, header, chessJoin);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0281 JoinGameResponse: " + chessJoinReason);

            case GameEventTypes.StartGame:
                if (ChessCodecs.TryParseStartGame(body, out var chessStart, out var chessStartReason))
                {
                    handler.OnChessStartGame(context, header, chessStart);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0282 StartGame: " + chessStartReason);

            case GameEventTypes.MoveResponse:
                if (ChessCodecs.TryParseMoveResponse(body, out var chessMove, out var chessMoveReason))
                {
                    handler.OnChessMoveResponse(context, header, chessMove);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0283 MoveResponse: " + chessMoveReason);

            case GameEventTypes.OpponentTurn:
                if (ChessCodecs.TryParseOpponentTurn(body, out var chessTurn, out var chessTurnReason))
                {
                    handler.OnChessOpponentTurn(context, header, chessTurn);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0284 OpponentTurn: " + chessTurnReason);

            case GameEventTypes.OpponentStalemateState:
                if (ChessCodecs.TryParseOpponentStalemate(body, out var chessStalemate, out var chessStalemateReason))
                {
                    handler.OnChessOpponentStalemate(context, header, chessStalemate);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0285 OpponentStalemateState: " + chessStalemateReason);

            case GameEventTypes.GameOver:
                if (ChessCodecs.TryParseGameOver(body, out var chessOver, out var chessOverReason))
                {
                    handler.OnChessGameOver(context, header, chessOver);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x028C GameOver: " + chessOverReason);

            // Quest page e1: the contract trackers.

            case GameEventTypes.SendClientContractTrackerTable:
                if (ContractCodecs.TryParseTrackerTable(body, out var contractTable, out var contractTableReason))
                {
                    handler.OnContractTrackerTable(context, header, contractTable);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0314 SendClientContractTrackerTable: " + contractTableReason);

            case GameEventTypes.SendClientContractTracker:
                if (ContractCodecs.TryParseTracker(body, out var contractTracker, out var contractTrackerReason))
                {
                    handler.OnContractTracker(context, header, contractTracker);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0315 SendClientContractTracker: " + contractTrackerReason);

            // Retail-gap S08: the fellowship (docs/protocol.md section 5.8).

            case GameEventTypes.FellowshipFullUpdate:
                if (SocialCodecs.TryParseFullUpdate(body, out var fellowshipFull, out var fellowshipFullReason))
                {
                    handler.OnFellowshipFullUpdate(context, header, fellowshipFull);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02BE FellowshipFullUpdate: " + fellowshipFullReason);

            case GameEventTypes.FellowshipUpdateFellow:
                if (SocialCodecs.TryParseUpdateFellow(body, out var fellowUpdate, out var fellowUpdateReason))
                {
                    handler.OnFellowshipUpdateFellow(context, header, fellowUpdate);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02C0 FellowshipUpdateFellow: " + fellowUpdateReason);

            case GameEventTypes.FellowshipDisband:
                if (SocialCodecs.TryParseEmpty(body, out var disbandReason))
                {
                    handler.OnFellowshipDisband(context, header);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02BF FellowshipDisband: " + disbandReason);

            case GameEventTypes.FellowshipQuit:
                if (SocialCodecs.TryParseMember(body, out var fellowQuit, out var fellowQuitReason))
                {
                    handler.OnFellowshipQuit(context, header, fellowQuit);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x00A3 FellowshipQuit: " + fellowQuitReason);

            case GameEventTypes.FellowshipDismiss:
                if (SocialCodecs.TryParseMember(body, out var fellowDismiss, out var fellowDismissReason))
                {
                    handler.OnFellowshipDismiss(context, header, fellowDismiss);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x00A4 FellowshipDismiss: " + fellowDismissReason);

            case GameEventTypes.FellowshipFellowUpdateDone:
            case GameEventTypes.FellowshipFellowStatsDone:
                if (SocialCodecs.TryParseUpdateDone(body, out _, out var updateDoneReason))
                {
                    handler.OnFellowshipUpdateDone(context, header, header.EventType);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, (header.EventType == GameEventTypes.FellowshipFellowUpdateDone ? "F7B0 GameEvent 0x01C9 FellowUpdateDone: " : "F7B0 GameEvent 0x01CA FellowStatsDone: ") + updateDoneReason);

            // The salvage window's result.

            case GameEventTypes.SalvageOperationsResult:
                if (SalvageCodecs.TryParseSalvageResults(body, out var salvageResults, out var salvageReason))
                {
                    handler.OnSalvageResults(context, header, salvageResults);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x02B4 SalvageOperationsResult: " + salvageReason);

            // Secure trade.

            case GameEventTypes.RegisterTrade:
                if (TradeCodecs.TryParseRegisterTrade(body, out var registerTrade, out var registerTradeReason))
                {
                    handler.OnRegisterTrade(context, header, registerTrade);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01FD RegisterTrade: " + registerTradeReason);

            case GameEventTypes.OpenTrade:
                if (TradeCodecs.TryParseSource(body, out var tradeOpenTrade, out var tradeOpenTradeReason))
                {
                    handler.OnOpenTrade(context, header, tradeOpenTrade);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01FE OpenTrade: " + tradeOpenTradeReason);

            case GameEventTypes.CloseTrade:
                if (TradeCodecs.TryParseCloseTrade(body, out var closeTrade, out var closeTradeReason))
                {
                    handler.OnCloseTrade(context, header, closeTrade);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x01FF CloseTrade: " + closeTradeReason);

            case GameEventTypes.AddToTrade:
                if (TradeCodecs.TryParseAddToTrade(body, out var addToTrade, out var addToTradeReason))
                {
                    handler.OnAddToTrade(context, header, addToTrade);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0200 AddToTrade: " + addToTradeReason);

            case GameEventTypes.RemoveFromTrade:
                if (TradeCodecs.TryParseRemoveFromTrade(body, out var removeFromTrade, out var removeFromTradeReason))
                {
                    handler.OnRemoveFromTrade(context, header, removeFromTrade);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0201 RemoveFromTrade: " + removeFromTradeReason);

            case GameEventTypes.AcceptTrade:
                if (TradeCodecs.TryParseSource(body, out var tradeAcceptTrade, out var tradeAcceptTradeReason))
                {
                    handler.OnAcceptTrade(context, header, tradeAcceptTrade);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0202 AcceptTrade: " + tradeAcceptTradeReason);

            case GameEventTypes.DeclineTrade:
                if (TradeCodecs.TryParseSource(body, out var tradeDeclineTrade, out var tradeDeclineTradeReason))
                {
                    handler.OnDeclineTrade(context, header, tradeDeclineTrade);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0203 DeclineTrade: " + tradeDeclineTradeReason);

            case GameEventTypes.ResetTrade:
                if (TradeCodecs.TryParseSource(body, out var tradeResetTrade, out var tradeResetTradeReason))
                {
                    handler.OnResetTrade(context, header, tradeResetTrade);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0205 ResetTrade: " + tradeResetTradeReason);

            case GameEventTypes.TradeFailure:
                if (TradeCodecs.TryParseTradeFailure(body, out var tradeFailure, out var tradeFailureReason))
                {
                    handler.OnTradeFailure(context, header, tradeFailure);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0207 TradeFailure: " + tradeFailureReason);

            case GameEventTypes.ClearTradeAcceptance:
                if (TradeCodecs.TryParseEmpty(body, out var clearAcceptanceReason))
                {
                    handler.OnClearTradeAcceptance(context, header);
                    return DecodedEvent(header);
                }

                return MalformedEvent(context, body, header, handler, "F7B0 GameEvent 0x0208 ClearTradeAcceptance: " + clearAcceptanceReason);

            default:
                handler.OnGameEvent(context, header, body[GameEventEnvelope.HeaderSize..]);
                return new DispatchResult(DispatchOutcome.Unknown, MessageOpcodes.GameEvent, header.EventType);
        }
    }

    private static DispatchResult DecodedEvent(in GameEventHeader header) => new(DispatchOutcome.Decoded, MessageOpcodes.GameEvent, header.EventType);

    private static DispatchResult MalformedEvent(in InboundContext context, ReadOnlySpan<byte> body, in GameEventHeader header, IInboundMessageHandler handler, string reason)
    {
        handler.OnMalformed(context, MessageOpcodes.GameEvent, body.Length, reason);
        return new DispatchResult(DispatchOutcome.Malformed, MessageOpcodes.GameEvent, header.EventType);
    }

    private static DispatchResult Decoded(uint opcode) => new(DispatchOutcome.Decoded, opcode);

    private static DispatchResult Malformed(in InboundContext context, uint opcode, ReadOnlySpan<byte> body, IInboundMessageHandler handler, string reason)
    {
        handler.OnMalformed(context, opcode, body.Length, reason);
        return new DispatchResult(DispatchOutcome.Malformed, opcode);
    }
}

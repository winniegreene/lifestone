using System.Numerics;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;

namespace Lifestone.Net.Session;

/// <summary>
/// Entering the world and LoginComplete (m2-plan §3.3 N6; docs/protocol.md §4.3), and the world sends of N7.
/// </summary>
/// <remarks>
/// <para><b>EnterWorld</b> sends F7C8 (<c>Proto_UI::SendEnterWorldRequest</c>, 11.4186 0x00546A00, 11.6096 0x005475C0)
/// and moves to <see cref="SessionPhase.EnteringWorld"/>; the server's F7DF ServerReady
/// (<c>CM_Character::DispatchUI_EnterGame_ServerReady</c>, 11.4186 0x006A0E50, 11.6096 0x006A1C70) is answered with F657
/// {GUID, the F658 account string} (<c>Proto_UI::SendEnterWorld</c>, 11.4186 0x00546BC0, 11.6096 0x00547780); F746
/// PlayerCreate sets <see cref="PlayerGuid"/> and the phase becomes <see cref="SessionPhase.InWorld"/>. A CharacterError
/// 0x0D (a character still in the world after a crash) is retried by the policy: F7C8 again,
/// <see cref="LoginRetryPolicy.Delay"/> later. Any other code returns to character select with
/// <see cref="SessionEventKind.CharacterErrorReceived"/>.</para>
/// <para><b>LoginComplete</b> (GameAction 0x00A1, <c>CM_Character::Event_LoginCompleteNotification</c>, 11.4186
/// 0x006A1480, 11.6096 0x006A22A0) is never sent by the session itself: the portal-space machine decides when the
/// player leaves the tunnel (m2 §4.5). Sending it again with no PlayerCreate, self ObjectCreate or PlayerTeleport in
/// between still sends it, and logs a warning (<see cref="SessionWarning.LoginCompleteRepeated"/>).</para>
/// <para><b>The GameAction sequence</b> starts again from 1 at each world entry and after each logoff: retail's
/// <c>CPlayerSystem::LogOnCharacter</c> (11.4186 0x0055F890, 11.6096 0x00560600) and
/// <c>CPlayerSystem::ExecuteLogOff</c> (11.4186 0x0055D780, 11.6096 0x0055E4A0) call
/// <c>ClientNet::ExitWorldDisconnect</c> (11.4186 0x00541E00, 11.6096 0x005429E0), which resets the counter with
/// <c>Proto_UI::SetEventCounter(0)</c> (11.4186 0x00546800, 11.6096 0x005473C0). ACE does not check it.</para>
/// <para>Game actions go on the weenie queue (3), as retail's <c>Proto_UI::SendToWeenie</c> (11.4186 0x00546810,
/// 11.6096 0x005473D0) sends them; the login messages on the login queue (4, <c>Proto_UI::SendToLogon</c>, 11.4186
/// 0x005468F0, 11.6096 0x005474B0); F7D9 on the control queue (2, <c>Proto_UI::SendToControl</c>, 11.4186 0x00546880,
/// 11.6096 0x00547440); F7E6 on the database queue (5, <c>Proto_UI::SendToDatabase</c>, 11.4186 0x00546960, 11.6096
/// 0x00547520). ACE ignores the queue of client fragments.</para>
/// <para><b>The world sends</b> (N7) need <see cref="SessionPhase.InWorld"/>: MoveToState, AutonomousPosition and Jump
/// (<see cref="MovementActionCodecs"/>), Use and QueryHealth (<see cref="ObjectActionCodecs"/>), Talk, Tell and TalkDirect
/// (<see cref="ChatActionCodecs"/>); each codec cites the retail sender it follows. Each takes the next GameAction
/// sequence and goes on the weenie queue, as every one of those senders does (<c>Proto_UI::SendToWeenie</c>, above).
/// Input a codec refuses (a RawMotionState with more than 31 actions, a non-ASCII Tell, a string too long for its count)
/// throws <see cref="ArgumentException"/> before anything is sent and uses no sequence. The session never decides when
/// to send movement: the state track's movement channel does.</para>
/// </remarks>
internal sealed partial class SessionMachine
{
    private EnterWorldRequest? _enterWorld;
    private bool _loginCompleteArmed;

    public OutboundTicket EnterWorld(uint guid)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.CharacterSelect, "EnterWorld");
        if (IndexOf(CharacterList!, guid) < 0)
        {
            throw new ArgumentException($"character 0x{guid:X8} is not in the character list", nameof(guid));
        }

        RequireNoOperation("EnterWorld");
        _connection!.NextActionSequence = GameActionEnvelope.FirstSequence;
        var ticket = SendEnterWorldRequest();
        _enterWorld = new EnterWorldRequest(guid, ticket.Timestamp) { Attempt = 1 };
        SetPhase(SessionPhase.EnteringWorld);
        Log(NetLogLevel.Info, $"enter world: F7C8 sent for 0x{guid:X8}");
        return ticket;
    }

    public OutboundTicket SendLoginComplete()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendLoginComplete");
        if (!_loginCompleteArmed)
        {
            const string Text = "LoginComplete sent again with no PlayerCreate, self ObjectCreate or PlayerTeleport since the last one";
            Raise(SessionEvent.Warned(_time.GetTimestamp(), Phase, SessionWarning.LoginCompleteRepeated, Text));
            Log(NetLogLevel.Warning, "world: " + Text);
        }

        _loginCompleteArmed = false;
        var connection = _connection!;
        var writer = BeginMessage();
        LoginCompleteCodec.Write(writer, connection.NextActionSequence++);
        return SendMessage(writer, MessageQueue.Weenie);
    }

    public OutboundTicket SendMoveToState(in RawMotionStateWire state, in AcPosition position, in ObjSeqs sequences, bool contact, bool standingLongJump)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendMoveToState");
        var connection = _connection!;
        var writer = BeginMessage();
        MovementActionCodecs.WriteMoveToState(writer, connection.NextActionSequence, state, position, sequences, contact, standingLongJump);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendAutonomousPosition(in AcPosition position, in ObjSeqs sequences, bool contact)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendAutonomousPosition");
        var connection = _connection!;
        var writer = BeginMessage();
        MovementActionCodecs.WriteAutonomousPosition(writer, connection.NextActionSequence, position, sequences, contact);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendJump(float extent, Vector3 velocity, in AcPosition position, in ObjSeqs sequences)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendJump");
        var connection = _connection!;
        var writer = BeginMessage();
        MovementActionCodecs.WriteJump(writer, connection.NextActionSequence, extent, velocity, position, sequences);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendUse(uint guid)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendUse");
        var connection = _connection!;
        var writer = BeginMessage();
        ObjectActionCodecs.WriteUse(writer, connection.NextActionSequence, guid);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendUseWithTarget(uint item, uint target)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendUseWithTarget");
        var connection = _connection!;
        var writer = BeginMessage();
        ObjectActionCodecs.WriteUseWithTarget(writer, connection.NextActionSequence, item, target);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendQueryHealth(uint guid)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendQueryHealth");
        var connection = _connection!;
        var writer = BeginMessage();
        ObjectActionCodecs.WriteQueryHealth(writer, connection.NextActionSequence, guid);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendMeleeAttack(uint target, uint height, float power)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendMeleeAttack");
        var connection = _connection!;
        var writer = BeginMessage();
        CombatActionCodecs.WriteMeleeAttack(writer, connection.NextActionSequence, target, height, power);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendMissileAttack(uint target, uint height, float accuracy)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendMissileAttack");
        var connection = _connection!;
        var writer = BeginMessage();
        CombatActionCodecs.WriteMissileAttack(writer, connection.NextActionSequence, target, height, accuracy);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendCancelAttack()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendCancelAttack");
        var connection = _connection!;
        var writer = BeginMessage();
        CombatActionCodecs.WriteCancelAttack(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendRaiseAttribute(uint attribute, uint xp)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendRaiseAttribute");
        var connection = _connection!;
        var writer = BeginMessage();
        StatActionCodecs.WriteRaiseAttribute(writer, connection.NextActionSequence, attribute, xp);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendRaiseVital(uint vital, uint xp)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendRaiseVital");
        var connection = _connection!;
        var writer = BeginMessage();
        StatActionCodecs.WriteRaiseVital(writer, connection.NextActionSequence, vital, xp);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendRaiseSkill(uint skill, uint xp)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendRaiseSkill");
        var connection = _connection!;
        var writer = BeginMessage();
        StatActionCodecs.WriteRaiseSkill(writer, connection.NextActionSequence, skill, xp);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendTrainSkill(uint skill, int credits)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendTrainSkill");
        var connection = _connection!;
        var writer = BeginMessage();
        StatActionCodecs.WriteTrainSkill(writer, connection.NextActionSequence, skill, credits);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendCastUntargetedSpell(uint spellId)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendCastUntargetedSpell");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteCastUntargetedSpell(writer, connection.NextActionSequence, spellId);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendCastTargetedSpell(uint target, uint spellId)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendCastTargetedSpell");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteCastTargetedSpell(writer, connection.NextActionSequence, target, spellId);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendChangeCombatMode(uint mode)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendChangeCombatMode");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteChangeCombatMode(writer, connection.NextActionSequence, mode);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendGetAndWieldItem(uint item, uint equipMask)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendGetAndWieldItem");
        var connection = _connection!;
        var writer = BeginMessage();
        InventoryActionCodecs.WriteGetAndWieldItem(writer, connection.NextActionSequence, item, equipMask);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendPutItemInContainer(uint item, uint container, uint placement)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendPutItemInContainer");
        var connection = _connection!;
        var writer = BeginMessage();
        InventoryActionCodecs.WritePutItemInContainer(writer, connection.NextActionSequence, item, container, placement);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendStackableMerge(uint mergeFrom, uint mergeTo, int amount)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendStackableMerge");
        var connection = _connection!;
        var writer = BeginMessage();
        InventoryActionCodecs.WriteStackableMerge(writer, connection.NextActionSequence, mergeFrom, mergeTo, amount);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendNoLongerViewingContents(uint container)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendNoLongerViewingContents");
        var connection = _connection!;
        var writer = BeginMessage();
        ItemMoveActionCodecs.WriteNoLongerViewingContents(writer, connection.NextActionSequence, container);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendDropItem(uint item)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendDropItem");
        var connection = _connection!;
        var writer = BeginMessage();
        ItemMoveActionCodecs.WriteDropItem(writer, connection.NextActionSequence, item);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSplitToContainer(uint stack, uint container, int placement, int amount)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSplitToContainer");
        var connection = _connection!;
        var writer = BeginMessage();
        ItemMoveActionCodecs.WriteSplitToContainer(writer, connection.NextActionSequence, stack, container, placement, amount);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSplitTo3D(uint stack, int amount)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSplitTo3D");
        var connection = _connection!;
        var writer = BeginMessage();
        ItemMoveActionCodecs.WriteSplitTo3D(writer, connection.NextActionSequence, stack, amount);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSplitToWield(uint stack, uint equipMask, int amount)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSplitToWield");
        var connection = _connection!;
        var writer = BeginMessage();
        ItemMoveActionCodecs.WriteSplitToWield(writer, connection.NextActionSequence, stack, equipMask, amount);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendGiveObject(uint target, uint item, int amount)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendGiveObject");
        var connection = _connection!;
        var writer = BeginMessage();
        ItemMoveActionCodecs.WriteGiveObject(writer, connection.NextActionSequence, target, item, amount);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendBuy(uint vendor, IReadOnlyList<(uint item, uint amount)> items)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendBuy");
        VendorActionCodecs.ValidateTrade(items);
        var connection = _connection!;
        var writer = BeginMessage();
        VendorActionCodecs.WriteBuy(writer, connection.NextActionSequence, vendor, items);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSell(uint vendor, IReadOnlyList<(uint item, uint amount)> items)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSell");
        VendorActionCodecs.ValidateTrade(items);
        var connection = _connection!;
        var writer = BeginMessage();
        VendorActionCodecs.WriteSell(writer, connection.NextActionSequence, vendor, items);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendIdentify(uint guid)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendIdentify");
        var connection = _connection!;
        var writer = BeginMessage();
        VendorActionCodecs.WriteIdentify(writer, connection.NextActionSequence, guid);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendAddShortcut(uint index, uint objectId, uint spellId)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendAddShortcut");
        var connection = _connection!;
        var writer = BeginMessage();
        ShortcutActionCodecs.WriteAddShortcut(writer, connection.NextActionSequence, index, objectId, spellId);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendRemoveShortcut(uint index)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendRemoveShortcut");
        var connection = _connection!;
        var writer = BeginMessage();
        ShortcutActionCodecs.WriteRemoveShortcut(writer, connection.NextActionSequence, index);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSuicide()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSuicide");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteSuicide(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendAddSpellFavorite(uint spellId, uint index, uint bar)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendAddSpellFavorite");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteAddSpellFavorite(writer, connection.NextActionSequence, spellId, index, bar);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendRemoveSpellFavorite(uint spellId, uint bar)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendRemoveSpellFavorite");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteRemoveSpellFavorite(writer, connection.NextActionSequence, spellId, bar);
        return SendAction(connection, writer);
    }

    // Retail gap S09: the spellbook and component page's sends.

    public OutboundTicket SendRemoveSpell(uint spellId)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendRemoveSpell");
        var connection = _connection!;
        var writer = BeginMessage();
        SpellbookActionCodecs.WriteRemoveSpell(writer, connection.NextActionSequence, spellId);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSpellbookFilter(uint filters)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSpellbookFilter");
        var connection = _connection!;
        var writer = BeginMessage();
        SpellbookActionCodecs.WriteSpellbookFilter(writer, connection.NextActionSequence, filters);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSetDesiredComponentLevel(uint wcid, int amount)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSetDesiredComponentLevel");
        var connection = _connection!;
        var writer = BeginMessage();
        SpellbookActionCodecs.WriteSetDesiredComponentLevel(writer, connection.NextActionSequence, wcid, amount);
        return SendAction(connection, writer);
    }

    // M5 6 w2: the first retail tranche's sends, in the existing pattern (slice w1's writers).

    public OutboundTicket SendConfirmationResponse(uint type, uint context, bool accepted)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendConfirmationResponse");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteConfirmationResponse(writer, connection.NextActionSequence, type, context, accepted);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSetCharacterOptions(CharacterOptionsBlock block)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSetCharacterOptions");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteSetCharacterOptions(writer, connection.NextActionSequence, block);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSetSingleCharacterOption(uint option, bool value)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSetSingleCharacterOption");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteSetSingleCharacterOption(writer, connection.NextActionSequence, option, value);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendTeleToLifestone()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendTeleToLifestone");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteTeleToLifestone(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendBuyHouse(uint guardian, IReadOnlyList<uint> items)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendBuyHouse");
        HouseActionCodecs.ValidateItems(items);
        var connection = _connection!;
        var writer = BeginMessage();
        HouseActionCodecs.WriteBuyHouse(writer, connection.NextActionSequence, guardian, items);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendRentHouse(uint guardian, IReadOnlyList<uint> items)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendRentHouse");
        HouseActionCodecs.ValidateItems(items);
        var connection = _connection!;
        var writer = BeginMessage();
        HouseActionCodecs.WriteRentHouse(writer, connection.NextActionSequence, guardian, items);
        return SendAction(connection, writer);
    }

    // Retail-gap S07 (allegiance): the allegiance tab's sends.

    public OutboundTicket SendSwearAllegiance(uint target)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSwearAllegiance");
        var connection = _connection!;
        var writer = BeginMessage();
        AllegianceActionCodecs.WriteSwearAllegiance(writer, connection.NextActionSequence, target);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendBreakAllegiance(uint target)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendBreakAllegiance");
        var connection = _connection!;
        var writer = BeginMessage();
        AllegianceActionCodecs.WriteBreakAllegiance(writer, connection.NextActionSequence, target);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendAllegianceUpdateRequest(bool on)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendAllegianceUpdateRequest");
        var connection = _connection!;
        var writer = BeginMessage();
        AllegianceActionCodecs.WriteAllegianceUpdateRequest(writer, connection.NextActionSequence, on);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendCreateTinkeringTool(uint tool, IReadOnlyList<uint> items)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendCreateTinkeringTool");
        SalvageActionCodecs.ValidateItems(items);
        var connection = _connection!;
        var writer = BeginMessage();
        SalvageActionCodecs.WriteCreateTinkeringTool(writer, connection.NextActionSequence, tool, items);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendHouseQuery()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendHouseQuery");
        var connection = _connection!;
        var writer = BeginMessage();
        HouseActionCodecs.WriteHouseQuery(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendPingRequest()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendPingRequest");
        var connection = _connection!;
        var writer = BeginMessage();
        SupportActionCodecs.WritePingRequest(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendAbuseLogRequest(ReadOnlySpan<char> name, uint status, ReadOnlySpan<char> complaint)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendAbuseLogRequest");
        SupportActionCodecs.Validate(name, complaint);
        var connection = _connection!;
        var writer = BeginMessage();
        SupportActionCodecs.WriteAbuseLogRequest(writer, connection.NextActionSequence, name, status, complaint);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendAbandonContract(uint contractId)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendAbandonContract");
        var connection = _connection!;
        var writer = BeginMessage();
        ContractCodecs.WriteAbandonContract(writer, connection.NextActionSequence, contractId);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSetDisplayCharacterTitle(uint title)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSetDisplayCharacterTitle");
        var connection = _connection!;
        var writer = BeginMessage();
        TitleCodecs.WriteSetDisplayCharacterTitle(writer, connection.NextActionSequence, title);
        return SendAction(connection, writer);
    }

    // The social page's fellowship and friends tabs (docs/protocol.md section 5.8).

    public OutboundTicket SendFellowshipCreate(string name, bool shareXp)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendFellowshipCreate");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteCreate(writer, connection.NextActionSequence, name, shareXp);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendFellowshipQuit(bool disband)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendFellowshipQuit");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteQuit(writer, connection.NextActionSequence, disband);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendFellowshipDismiss(uint guid)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendFellowshipDismiss");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteDismiss(writer, connection.NextActionSequence, guid);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendFellowshipRecruit(uint guid)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendFellowshipRecruit");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteRecruit(writer, connection.NextActionSequence, guid);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendFellowshipUpdateRequest(bool panelOpen)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendFellowshipUpdateRequest");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteUpdateRequest(writer, connection.NextActionSequence, panelOpen);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendFellowshipAssignNewLeader(uint guid)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendFellowshipAssignNewLeader");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteAssignNewLeader(writer, connection.NextActionSequence, guid);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendFellowshipChangeOpenness(bool open)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendFellowshipChangeOpenness");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteChangeOpenness(writer, connection.NextActionSequence, open);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendAddFriend(string name)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendAddFriend");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteAddFriend(writer, connection.NextActionSequence, name);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendRemoveFriend(uint friendId)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendRemoveFriend");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteRemoveFriend(writer, connection.NextActionSequence, friendId);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendRemoveAllFriends()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendRemoveAllFriends");
        var connection = _connection!;
        var writer = BeginMessage();
        SocialCodecs.WriteRemoveAllFriends(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendTeleToHouse()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendTeleToHouse");
        var connection = _connection!;
        var writer = BeginMessage();
        HouseActionCodecs.WriteTeleToHouse(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    // Secure trade.

    public OutboundTicket SendOpenTradeNegotiations(uint partner)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendOpenTradeNegotiations");
        var connection = _connection!;
        var writer = BeginMessage();
        TradeActionCodecs.WriteOpenTradeNegotiations(writer, connection.NextActionSequence, partner);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendCloseTradeNegotiations()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendCloseTradeNegotiations");
        var connection = _connection!;
        var writer = BeginMessage();
        TradeActionCodecs.WriteCloseTradeNegotiations(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendAddToTrade(uint item, uint slot)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendAddToTrade");
        var connection = _connection!;
        var writer = BeginMessage();
        TradeActionCodecs.WriteAddToTrade(writer, connection.NextActionSequence, item, slot);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendAcceptTrade(TradeAcceptBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendAcceptTrade");
        var connection = _connection!;
        var writer = BeginMessage();
        TradeActionCodecs.WriteAcceptTrade(writer, connection.NextActionSequence, block);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendDeclineTrade()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendDeclineTrade");
        var connection = _connection!;
        var writer = BeginMessage();
        TradeActionCodecs.WriteDeclineTrade(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendResetTrade()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendResetTrade");
        var connection = _connection!;
        var writer = BeginMessage();
        TradeActionCodecs.WriteResetTrade(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendChessJoin(uint board)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendChessJoin");
        var connection = _connection!;
        var writer = BeginMessage();
        ChessCodecs.WriteJoin(writer, connection.NextActionSequence, board);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendChessQuit()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendChessQuit");
        var connection = _connection!;
        var writer = BeginMessage();
        ChessCodecs.WriteQuit(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendChessMove(int x0, int y0, int x1, int y1)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendChessMove");
        var connection = _connection!;
        var writer = BeginMessage();
        ChessCodecs.WriteMove(writer, connection.NextActionSequence, x0, y0, x1, y1);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendChessMovePass()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendChessMovePass");
        var connection = _connection!;
        var writer = BeginMessage();
        ChessCodecs.WriteMovePass(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendChessStalemate(bool on)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendChessStalemate");
        var connection = _connection!;
        var writer = BeginMessage();
        ChessCodecs.WriteStalemate(writer, connection.NextActionSequence, on);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendTeleToMarketPlace()
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendTeleToMarketPlace");
        var connection = _connection!;
        var writer = BeginMessage();
        MagicActionCodecs.WriteTeleToMarketPlace(writer, connection.NextActionSequence);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSetInscription(uint item, ReadOnlySpan<char> inscription)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSetInscription");
        var connection = _connection!;
        var writer = BeginMessage();
        ChatActionCodecs.WriteSetInscription(writer, connection.NextActionSequence, item, inscription);
        return SendAction(connection, writer);
    }

    // Retail-gap S12: the books page's requests.

    public OutboundTicket SendBookData(uint book)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendBookData");
        var connection = _connection!;
        var writer = BeginMessage();
        BookCodecs.WriteBookData(writer, connection.NextActionSequence, book);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendBookModifyPage(uint book, int page, ReadOnlySpan<char> text)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendBookModifyPage");
        var connection = _connection!;
        var writer = BeginMessage();
        BookCodecs.WriteBookModifyPage(writer, connection.NextActionSequence, book, page, text);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendBookAddPage(uint book)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendBookAddPage");
        var connection = _connection!;
        var writer = BeginMessage();
        BookCodecs.WriteBookAddPage(writer, connection.NextActionSequence, book);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendBookDeletePage(uint book, int page)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendBookDeletePage");
        var connection = _connection!;
        var writer = BeginMessage();
        BookCodecs.WriteBookDeletePage(writer, connection.NextActionSequence, book, page);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendBookPageData(uint book, int page)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendBookPageData");
        var connection = _connection!;
        var writer = BeginMessage();
        BookCodecs.WriteBookPageData(writer, connection.NextActionSequence, book, page);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendEmote(ReadOnlySpan<char> text)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendEmote");
        var connection = _connection!;
        var writer = BeginMessage();
        ChatActionCodecs.WriteEmote(writer, connection.NextActionSequence, text);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSetAfkMode(bool afk)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSetAfkMode");
        var connection = _connection!;
        var writer = BeginMessage();
        ChatActionCodecs.WriteSetAfkMode(writer, connection.NextActionSequence, afk);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendSetAfkMessage(ReadOnlySpan<char> message)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendSetAfkMessage");
        var connection = _connection!;
        var writer = BeginMessage();
        ChatActionCodecs.WriteSetAfkMessage(writer, connection.NextActionSequence, message);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendTalk(ReadOnlySpan<char> text)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendTalk");
        var connection = _connection!;
        var writer = BeginMessage();
        ChatActionCodecs.WriteTalk(writer, connection.NextActionSequence, text);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendTell(ReadOnlySpan<char> target, ReadOnlySpan<char> text)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendTell");
        var connection = _connection!;
        var writer = BeginMessage();
        ChatActionCodecs.WriteTell(writer, connection.NextActionSequence, target, text);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendTalkDirect(uint target, ReadOnlySpan<char> text)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendTalkDirect");
        var connection = _connection!;
        var writer = BeginMessage();
        ChatActionCodecs.WriteTalkDirect(writer, connection.NextActionSequence, target, text);
        return SendAction(connection, writer);
    }

    public OutboundTicket SendCommandAction(CommandAction action)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendCommandAction");
        var connection = _connection!;
        var writer = BeginMessage();
        CommandActions.Write(writer, connection.NextActionSequence, action);
        return SendAction(connection, writer);
    }

    // S05: TurbineChat is a top-level message, not a game action, so it takes no action sequence. Its queue is not read from retail (TODO(s05-turbine-queue)); ACE does not check it.
    public OutboundTicket SendTurbineChat(uint contextId, uint room, uint chatType, uint sender, ReadOnlySpan<char> text)
    {
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendTurbineChat");
        var writer = BeginMessage();
        TurbineChatCodec.WriteRequest(writer, contextId, room, chatType, sender, text);
        return SendMessage(writer, MessageQueue.Ui);
    }

    /// <inheritdoc/>
    public OutboundTicket SendFriendsOld(uint command, string player)
    {
        ArgumentNullException.ThrowIfNull(player);
        EnterGameThread(capture: false);
        RequirePhase(SessionPhase.InWorld, "SendFriendsOld");
        var writer = BeginMessage();
        SocialCodecs.WriteFriendsOld(writer, command, player);
        return SendMessage(writer, MessageQueue.Control); // Proto_UI::SendToControl: a NetBlob on queue 2
    }

    /// <summary>
    /// Sends a game action the codec has written with the connection's next action sequence, on the weenie queue, and
    /// only then takes the sequence: a codec that refused its input has written nothing that is sent and used no
    /// sequence, as retail hands a failed send's counter back (<c>Proto_UI::UICounterFailedSend</c>, 11.4186 0x005467F0,
    /// 11.6096 0x005473B0, a predicted row of the symbol table).
    /// </summary>
    private OutboundTicket SendAction(SessionConnection connection, PacketWriter writer)
    {
        var ticket = SendMessage(writer, MessageQueue.Weenie);
        connection.NextActionSequence++;
        return ticket;
    }

    private OutboundTicket SendEnterWorldRequest()
    {
        var writer = BeginMessage();
        CharacterEnterWorldCodec.WriteRequest(writer);
        return SendMessage(writer, MessageQueue.Login);
    }

    private void OnEnterWorldServerReadyMessage()
    {
        if (Phase != SessionPhase.EnteringWorld || _enterWorld is not { EnterWorldSent: false, RetryAt: null } request)
        {
            Raise(SessionEvent.Warned(_time.GetTimestamp(), Phase, SessionWarning.UnexpectedMessage, "F7DF ServerReady with no enter-world request waiting"));
            return;
        }

        var writer = BeginMessage();
        CharacterEnterWorldCodec.Write(writer, request.Guid, CharacterList!.Account);
        SendMessage(writer, MessageQueue.Login);
        _enterWorld = request with { EnterWorldSent = true };
        Log(NetLogLevel.Info, $"enter world: F657 sent for 0x{request.Guid:X8}");
    }

    private void OnPlayerCreateMessage(uint guid)
    {
        if (Phase != SessionPhase.EnteringWorld)
        {
            Raise(SessionEvent.Warned(_time.GetTimestamp(), Phase, SessionWarning.UnexpectedMessage, $"F746 PlayerCreate 0x{guid:X8} outside entering the world"));
            return;
        }

        if (_enterWorld is { } request && request.Guid != guid)
        {
            Log(NetLogLevel.Warning, $"enter world: asked for 0x{request.Guid:X8}, the server created 0x{guid:X8}");
        }

        _enterWorld = null;
        PlayerGuid = guid;
        _loginCompleteArmed = true;
        SetPhase(SessionPhase.InWorld);
        Log(NetLogLevel.Info, $"entered the world as 0x{guid:X8}");
    }

    private void OnEnterWorldError(uint code, string name)
    {
        if (IsSessionEnding(code))
        {
            Fail(SessionFailureKind.CharacterError, $"the server ended the session with CharacterError 0x{code:X2} ({name})", code);
            return;
        }

        if (_enterWorld is { } request && _options.Retry.DecideEnterWorldRetry(code, request.Attempt, request.WaitedInWorld) is { Retry: true } decision)
        {
            var delay = decision.Delay;
            var dueAt = _time.GetTimestamp() + Ticks(delay);
            var waited = decision.WaitsForServer ? request.WaitedInWorld + delay : request.WaitedInWorld;
            // A wait for the server to let go of the character restarts the request's own time cap at the resend, so the cap bounds each try and not the wait (the wait has its own cap in the policy).
            _enterWorld = request with { Attempt = request.Attempt + 1, EnterWorldSent = false, RetryAt = dueAt, WaitedInWorld = waited, StartedAt = decision.WaitsForServer ? dueAt : request.StartedAt };
            Raise(SessionEvent.RetryScheduled(_time.GetTimestamp(), Phase, request.Attempt + 1, delay, code, $"the server refused to enter the world with {name}"));
            var retryText = decision.WaitsForServer
                ? $"attempt {request.Attempt + 1} in {delay.TotalSeconds:0.#} s; ACE still holds the character online (a previous session that has not finished logging off), waited {waited.TotalSeconds:0.#} of at most {_options.Retry.CharacterInWorldWait.TotalSeconds:0.#} s"
                : $"attempt {request.Attempt + 1} of {_options.Retry.Attempts} in {delay.TotalSeconds:0.#} s";
            Log(NetLogLevel.Warning, $"enter world: CharacterError 0x{code:X2} ({name}); {retryText}");
            return;
        }

        var heldFor = _enterWorld?.WaitedInWorld ?? TimeSpan.Zero;
        _enterWorld = null;
        SetPhase(SessionPhase.CharacterSelect);
        Raise(SessionEvent.CharacterErrorReceived(_time.GetTimestamp(), Phase, code));
        Log(NetLogLevel.Warning, $"enter world: refused with CharacterError 0x{code:X2} ({name}){(heldFor > TimeSpan.Zero ? $" after waiting {heldFor.TotalSeconds:0.#} s for ACE to let go of the character" : string.Empty)}; back to character select");
    }

    /// <summary>A PlayerCreate, a self ObjectCreate or a PlayerTeleport: the next LoginComplete is expected.</summary>
    private void ArmLoginComplete() => _loginCompleteArmed = true;

    /// <summary>The enter-world retry and cap, the logoff cap and the character operation's wait.</summary>
    private void RunWorldTimers()
    {
        var now = _time.GetTimestamp();
        if (Phase == SessionPhase.EnteringWorld && _enterWorld is { } request)
        {
            if (_time.GetElapsedTime(request.StartedAt, now) >= _options.Timeouts.EnterWorld)
            {
                Fail(SessionFailureKind.EnterWorldTimeout,
                    $"no PlayerCreate within {_options.Timeouts.EnterWorld.TotalSeconds:0.#} s of entering the world (attempt {request.Attempt})");
                return;
            }

            if (request.RetryAt is { } due && now >= due && _connection?.Transport is not null)
            {
                _enterWorld = request with { RetryAt = null };
                SendEnterWorldRequest();
                Log(NetLogLevel.Info, $"enter world: F7C8 sent again for 0x{request.Guid:X8} (attempt {request.Attempt})");
            }
        }

        RunLogOffTimer(now);
        RunCharacterOperationTimer();
    }

    /// <summary>The enter-world request waiting for PlayerCreate.</summary>
    private sealed record EnterWorldRequest(uint Guid, long StartedAt)
    {
        /// <summary>Which try this is (1 for the first).</summary>
        public int Attempt { get; init; }

        /// <summary>True once F657 went out for this try.</summary>
        public bool EnterWorldSent { get; init; }

        /// <summary>When the next F7C8 is due after a retryable error; null otherwise.</summary>
        public long? RetryAt { get; init; }

        /// <summary>The delays already spent waiting for the server to let go of the character (0x0D refusals).</summary>
        public TimeSpan WaitedInWorld { get; init; }
    }
}

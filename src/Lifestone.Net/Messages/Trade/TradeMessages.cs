using System.Collections.Immutable;

namespace Lifestone.Net.Messages;

/// <summary>
/// The sides of a trade as the wire names them (ACE <c>ACE.Entity/Enum/TradeSide.cs</c>; retail
/// <c>ClientTradeSystem::Handle_Trade__Recv_AddToTrade</c>, 11.6096 0x0056EF90, reads 1 as the player's own list and 2 as the partner's).
/// </summary>
public static class TradeSides
{
    /// <summary>1: the receiver's own list.</summary>
    public const uint Self = 1;

    /// <summary>2: the partner's list.</summary>
    public const uint Partner = 2;
}

/// <summary>Why the server closed a trade (ACE <c>ACE.Entity/Enum/EndTradeReason.cs</c>; the wire carries a u32).</summary>
public static class EndTradeReasons
{
    /// <summary>1: a close from either side (ACE <c>HandleActionCloseTradeNegotiations</c>).</summary>
    public const uint Normal = 1;

    /// <summary>2: a side entered a combat mode (ACE <c>HandleActionTradeSwitchToCombatMode</c>).</summary>
    public const uint EnteredCombat = 2;

    /// <summary>0x51: cancelled (ACE's enum; no ACE writer sends it).</summary>
    public const uint Canceled = 0x51;
}

/// <summary>
/// GameEvent 0x01FD RegisterTrade {u32 initiator, u32 partner, f64 stamp} (ACE <c>GameEventRegisterTrade.cs</c> writes the two guids
/// then <c>Write(0L)</c>, an i64 zero whose bits are the f64 0.0 retail's <c>CM_Trade::DispatchUI_Recv_RegisterTrade</c>, 11.6096
/// 0x006ADE80, reads). ACE sends the initiator (self, partner) and the partner (initiator, initiator).
/// </summary>
/// <param name="Initiator">Who asked for the trade.</param>
/// <param name="Partner">The partner as the receiver should see it (ACE writes the initiator twice to the non-initiator).</param>
/// <param name="Stamp">The trade's stamp (ACE: always 0).</param>
public readonly record struct RegisterTradeEvent(uint Initiator, uint Partner, double Stamp);

/// <summary>
/// One of the four trade events that carry only a source guid: 0x01FE OpenTrade, 0x0202 AcceptTrade, 0x0203 DeclineTrade and 0x0205
/// ResetTrade (ACE <c>GameEventAcceptTrade.cs</c>, <c>GameEventDeclineTrade.cs</c>, <c>GameEventResetTrade.cs</c>; OpenTrade has no ACE
/// writer). Source 0 on an AcceptTrade clears the receiver's own acceptance (retail <c>Handle_Trade__Recv_AcceptTrade</c> 0x0056E9F0).
/// </summary>
/// <param name="Source">Who accepted, declined, reset or opened.</param>
public readonly record struct TradeSourceEvent(uint Source);

/// <summary>GameEvent 0x01FF CloseTrade {u32 EndTradeReason} (ACE <c>GameEventCloseTrade.cs</c>; reasons in <see cref="EndTradeReasons"/>).</summary>
/// <param name="Reason">The raw reason word.</param>
public readonly record struct CloseTradeEvent(uint Reason);

/// <summary>GameEvent 0x0200 AddToTrade {u32 item, u32 side, u32 slot} (ACE <c>GameEventAddToTrade.cs</c>, which writes slot 0).</summary>
/// <param name="Item">The item added.</param>
/// <param name="Side">Whose list (<see cref="TradeSides"/>).</param>
/// <param name="Slot">Where in the list (0: the head).</param>
public readonly record struct AddToTradeEvent(uint Item, uint Side, uint Slot);

/// <summary>GameEvent 0x0201 RemoveFromTrade {u32 item, u32 side} (ACE has no writer; retail <c>CM_Trade::DispatchUI_Recv_RemoveFromTrade</c> 0x006ADEE0).</summary>
/// <param name="Item">The item removed.</param>
/// <param name="Side">Whose list (<see cref="TradeSides"/>).</param>
public readonly record struct RemoveFromTradeEvent(uint Item, uint Side);

/// <summary>GameEvent 0x0207 TradeFailure {u32 item, u32 WeenieError} (ACE <c>GameEventTradeFailure.cs</c>): the server refused an add.</summary>
/// <param name="Item">The item refused.</param>
/// <param name="Reason">ACE's WeenieError (0x0426 for an attuned item or a summoning device, 0 for a unique the partner cannot carry).</param>
public readonly record struct TradeFailureEvent(uint Item, uint Reason);

/// <summary>
/// The trade an AcceptTrade carries: retail's <c>Trade::Pack</c> (11.6096 0x005BB130): u32 partner, f64 stamp, u32 status, u32 initiator
/// (a bool), u32 accepted, u32 partner accepted, then the self list and the partner list, each u32 count and count x {u32 iid, u32
/// containerProperties} (<c>PackableList&lt;ContentProfile&gt;::Pack</c>; the client's <c>ContentProfile(iid)</c> writes 0). ACE's
/// <c>GameActionAcceptTrade</c> reads the first six fields and ignores the lists.
/// </summary>
/// <param name="Partner">The trade partner.</param>
/// <param name="Stamp">The stamp RegisterTrade carried.</param>
/// <param name="Status">The trade's status (2 after a register: <c>Trade::Register</c> 0x005BB030).</param>
/// <param name="Initiator">True when the player asked for the trade.</param>
/// <param name="Accepted">The player's acceptance (true: <c>ClientTradeSystem::AcceptTrade</c> sets it before it packs).</param>
/// <param name="PartnerAccepted">The partner's acceptance.</param>
/// <param name="Self">The player's listed items.</param>
/// <param name="PartnerItems">The partner's listed items.</param>
public sealed record TradeAcceptBlock(uint Partner, double Stamp, uint Status, bool Initiator, bool Accepted, bool PartnerAccepted, ImmutableArray<uint> Self, ImmutableArray<uint> PartnerItems);

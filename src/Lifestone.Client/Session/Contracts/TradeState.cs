namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The secure trade the player is in (<see cref="GameState.Trade"/>): retail's <c>ClientTradeSystem</c> and its <c>Trade</c>
/// (<c>_partner</c>, <c>_stamp</c>, <c>_status</c>, <c>_initiator</c>, <c>_accepted</c>, <c>_p_accepted</c>, <c>_self_list</c>, <c>_partner_list</c>),
/// rebuilt on the trade game events 0x01FD to 0x0208. One model for the window and the session: retail's window keeps its own cells
/// and can disagree with its model after a ClearTradeAcceptance (design row G3); here the reducer flushes both lists there.
/// </summary>
/// <remarks>
/// <para><b>Lists.</b> Each list is in the server's order: an entry is inserted at the event's slot, clamped to the end, as
/// <c>PackableList&lt;ContentProfile&gt;::InsertPos</c> does (11.4186 0x005BA100). ACE sends slot 0 for every add, so the newest item is first.
/// <c>Trade::AddItem</c> (11.6096 0x005BB2F0) refuses 0, a duplicate and a list already holding <see cref="MaxEntries"/> entries; an item in the
/// other list is refused too (0x005BB450).</para>
/// <para><b>Counters.</b> Several trade events can land between two ticks (an AcceptTrade, then the finalize, then a ResetTrade), so a tracker
/// confirms on a counter that rose after its send, not on a flag a later event may already have cleared.</para>
/// <para>The reducer's own object: read-only to everyone else, game thread only.</para>
/// </remarks>
public sealed class TradeState
{
    /// <summary>The most entries a side's list holds (<c>Trade::AddItem</c>, 11.6096 0x005BB2F0: 0x1A0A).</summary>
    public const int MaxEntries = 0x1A0A;

    /// <summary>The line retail's trade system adds on a CloseTrade (<c>ClientTradeSystem::Handle_Trade__Recv_CloseTrade</c>, 11.6096 0x0056EBE0; a client literal, text type 0x1A).</summary>
    public const string CancelledLine = "The trade has been cancelled.";

    /// <summary>ACE's WeenieError TradeComplete (0x0529, <c>ACE.Entity/Enum/WeenieError.cs</c>), sent to both sides after a finalize; retail prints "Trade Complete!" (<see cref="WeenieErrorText"/>).</summary>
    public const uint TradeCompleteError = 0x0529;

    /// <summary>"You need to be in peace mode to trade." (<c>ClientTradeSystem::AttemptToOpenTradeNegotiations</c>, 11.6096 0x0056EC90; a client literal, text type 0x1A).</summary>
    public const string PeaceModeLine = "You need to be in peace mode to trade.";

    /// <summary>"You can only trade items you are carrying" (<c>gmSecureTradeUI::DragItemAcceptable</c>, 11.6096 0x004CB290; a client literal).</summary>
    public const string NotCarriedLine = "You can only trade items you are carrying";

    /// <summary>The IgnoreTradeRequests option: character option word 1 bit 0x20000 (<c>PlayerModule::IgnoreTradeRequests</c> 11.6096 0x005D3B80; ACE's <c>CharacterOption.IgnoreAllTradeRequests</c>, enforced by the server).</summary>
    public const uint IgnoreTradeRequestsOption = 0x20000;

    /// <summary>ACE's WeenieError TradeIgnoringRequests (<c>ACE.Entity/Enum/WeenieError.cs</c>), sent to the initiator when the partner ignores trade requests.</summary>
    public const uint TradeIgnoringRequestsError = 0x044C;

    /// <summary>ACE's WeenieError TradeSquelched.</summary>
    public const uint TradeSquelchedError = 0x044D;

    /// <summary>ACE's WeenieError TradeMaxDistanceExceeded.</summary>
    public const uint TradeMaxDistanceError = 0x044E;

    /// <summary>ACE's WeenieError TradeAlreadyTrading.</summary>
    public const uint TradeAlreadyTradingError = 0x044F;

    /// <summary>ACE's WeenieError TradeBusy.</summary>
    public const uint TradeBusyError = 0x0450;

    /// <summary>ACE's WeenieError TradeClosed, sent after every CloseTrade (<c>HandleActionCloseTradeNegotiations</c>).</summary>
    public const uint TradeClosedError = 0x0451;

    /// <summary>ACE's WeenieError TradeNonCombatMode.</summary>
    public const uint TradeNonCombatModeError = 0x0455;

    /// <summary>The status <c>Trade::Register</c> (11.6096 0x005BB030) sets.</summary>
    public const uint RegisteredStatus = 2;

    private readonly List<uint> _mine = [];
    private readonly List<uint> _theirs = [];

    /// <summary>True between a RegisterTrade and a CloseTrade (or the world's end).</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The trade partner (0 when closed).</summary>
    public uint Partner { get; private set; }

    /// <summary>The initiator as the server sent it (0 when closed).</summary>
    public uint Initiator { get; private set; }

    /// <summary>True when the player asked for the trade (<c>Trade::_initiator</c>: the initiator is the player).</summary>
    public bool IsInitiator { get; private set; }

    /// <summary>The trade's stamp (ACE: always 0).</summary>
    public double Stamp { get; private set; }

    /// <summary>The trade's status (<see cref="RegisteredStatus"/> after a register, 0 when closed).</summary>
    public uint Status { get; private set; }

    /// <summary>The player's listed items, the server's order (newest first under ACE).</summary>
    public IReadOnlyList<uint> Mine => _mine;

    /// <summary>The partner's listed items, the server's order.</summary>
    public IReadOnlyList<uint> Theirs => _theirs;

    /// <summary>The player has accepted the current offer.</summary>
    public bool IAccepted { get; private set; }

    /// <summary>The partner has accepted the current offer.</summary>
    public bool PartnerAccepted { get; private set; }

    /// <summary>Rises with every trade event applied.</summary>
    public long Revision { get; private set; }

    /// <summary>Rises with every RegisterTrade applied.</summary>
    public long Registers { get; private set; }

    /// <summary>Rises with every AcceptTrade from the player applied.</summary>
    public long SelfAccepts { get; private set; }

    /// <summary>Rises with every DeclineTrade from the player applied.</summary>
    public long SelfDeclines { get; private set; }

    /// <summary>Rises with every ResetTrade applied (either side).</summary>
    public long Resets { get; private set; }

    /// <summary>Rises with every close applied (a CloseTrade or the world's end).</summary>
    public long Closes { get; private set; }

    /// <summary>Who the last ResetTrade named.</summary>
    public uint LastResetSource { get; private set; }

    /// <summary>The last TradeFailure (item, WeenieError), or null.</summary>
    public (uint Item, uint Reason)? LastFailure { get; private set; }

    /// <summary>Rises with every TradeFailure applied (an add's tracker reads <see cref="LastFailure"/> only after a rise since its send).</summary>
    public long Failures { get; private set; }

    /// <summary>The last CloseTrade's reason (0 for a close by the world's end).</summary>
    public uint LastCloseReason { get; private set; }

    /// <summary>True when <paramref name="item"/> is in either list.</summary>
    public bool Holds(uint item) => _mine.Contains(item) || _theirs.Contains(item);

    /// <summary>True when <paramref name="item"/> is in the player's list.</summary>
    public bool IsMine(uint item) => _mine.Contains(item);

    /// <summary>True when <paramref name="item"/> is in the partner's list.</summary>
    public bool IsTheirs(uint item) => _theirs.Contains(item);

    internal void Register(uint initiator, uint partner, double stamp, uint self)
    {
        IsOpen = true;
        Initiator = initiator;
        Partner = partner;
        Stamp = stamp;
        Status = RegisteredStatus;
        IsInitiator = initiator == self && self != 0;
        Registers++;
    }

    /// <summary>Adds <paramref name="item"/> to one side at <paramref name="slot"/> (clamped); null when added, else why not.</summary>
    internal string? Add(uint item, bool mine, uint slot)
    {
        var list = mine ? _mine : _theirs;
        var other = mine ? _theirs : _mine;
        if (item == 0)
        {
            return "item 0";
        }

        if (other.Contains(item))
        {
            return "already in the other side's list";
        }

        if (list.Contains(item))
        {
            return "already listed";
        }

        if (list.Count >= MaxEntries)
        {
            return "the list holds " + MaxEntries + " entries";
        }

        list.Insert((int)Math.Min(slot, (uint)list.Count), item);
        return null;
    }

    internal bool Remove(uint item, bool mine) => (mine ? _mine : _theirs).Remove(item);

    internal void ClearAcceptance()
    {
        IAccepted = false;
        PartnerAccepted = false;
    }

    internal void SetAccepted(bool self, bool accepted)
    {
        if (self)
        {
            IAccepted = accepted;
        }
        else
        {
            PartnerAccepted = accepted;
        }
    }

    internal void CountSelfAccept() => SelfAccepts++;

    internal void CountSelfDecline() => SelfDeclines++;

    internal void CountReset(uint source)
    {
        Resets++;
        LastResetSource = source;
    }

    internal void Fail(uint item, uint reason)
    {
        LastFailure = (item, reason);
        Failures++;
    }

    /// <summary>Both lists flushed and both acceptances cleared (<c>Trade::Reset</c> 0x005BB570).</summary>
    internal void Flush()
    {
        _mine.Clear();
        _theirs.Clear();
        ClearAcceptance();
    }

    internal void Close(uint reason)
    {
        Flush();
        IsOpen = false;
        Partner = 0;
        Initiator = 0;
        IsInitiator = false;
        Stamp = 0;
        Status = 0;
        LastCloseReason = reason;
        Closes++;
    }

    internal void Bump() => Revision++;
}

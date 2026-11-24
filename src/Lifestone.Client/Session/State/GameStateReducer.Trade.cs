using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Recording;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The secure trade model: retail's <c>ClientTradeSystem::Handle_Trade__Recv_*</c> (11.6096 0x0056E6E0 to 0x0056EFF0) plus what
/// <c>gmSecureTradeUI</c> does to its lists (one model, so the window and the session cannot disagree; design rows G3 and G4). Every handler
/// applies, raises <see cref="TradeState.Revision"/>, logs one INFO line and publishes.
/// </summary>
/// <remarks>
/// <para><b>The partner's items.</b> ACE's <c>TrackObject</c> sends each offered item's CreateObject with the partner as its container, then the
/// AddToTrade (side 2): the add takes it and its contents off the destruction queue (retail <c>ClientTradeSystem::AddPartnerItem</c> 0x0056EEB0). A
/// flush (ResetTrade, ClearTradeAcceptance, CloseTrade) or a RemoveFromTrade queues each partner item the player does not hold and that is not
/// in a hand slot, with its contents (retail <c>gmSecureTradeUI::FlushTradeLists</c> 0x004CA6B0 and <c>RemoveItem</c> 0x004CA7D0). After a finalize ACE moves the received
/// items into the player's pack before its ResetTrade (Player_Trade.cs 257-279), so they are held then and not queued.</para>
/// <para><b>The client trade state.</b> <see cref="GameState.TradeStates"/> is written by the local notice <see cref="SessionNotices.TradeStateSet"/>
/// (the windows' <see cref="IActionApi.SetTradeState"/>), forgotten for a deleted object and cleared with the world.</para>
/// </remarks>
internal sealed partial class GameStateReducer
{
    /// <summary>Retail's spew-box text type, which <c>Handle_Trade__Recv_CloseTrade</c> (11.6096 0x0056EBE0) adds its line in (0x1A).</summary>
    internal const uint TradeSpewChatType = 0x1A;

    /// <summary>The line retail's trade system adds on a CloseTrade (<c>ClientTradeSystem::Handle_Trade__Recv_CloseTrade</c>, 11.6096 0x0056EBE0; a client literal).</summary>
    internal const string TradeCancelledLine = TradeState.CancelledLine;

    /// <summary>GE 0x01FD: a trade opened.</summary>
    public void OnRegisterTrade(in InboundContext context, in GameEventHeader header, in RegisterTradeEvent message)
    {
        if (message.Partner == 0)
        {
            // Trade::Register (0x005BB030) refuses a zero partner.
            _log.Warn(SessionLog.Category, "a RegisterTrade with partner 0: ignored, as retail's Trade::Register", new LogField("initiator", message.Initiator));
            return;
        }

        var trade = _state.Trade;
        trade.Register(message.Initiator, message.Partner, message.Stamp, _state.Self.Guid);
        TradeChanged("trade registered", new LogField("partner", message.Partner), new LogField("initiator", message.Initiator), new LogField("is_initiator", trade.IsInitiator));
        Publish(new TradeRegistered(message.Partner, message.Initiator));
    }

    /// <summary>GE 0x01FE: logged only (ACE never sends it; retail's window has no handler for it).</summary>
    public void OnOpenTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message)
    {
        _log.Info(SessionLog.Category, "trade OpenTrade (ACE never sends it; retail does nothing with it)", new LogField("source", message.Source));
        Publish(new TradeOpenRequested(message.Source));
    }

    /// <summary>GE 0x0200: an item joined one side's list.</summary>
    public void OnAddToTrade(in InboundContext context, in GameEventHeader header, in AddToTradeEvent message)
    {
        var trade = _state.Trade;
        bool mine;
        if (message.Side == TradeSides.Self)
        {
            mine = true;
        }
        else if (message.Side == TradeSides.Partner)
        {
            mine = false;
        }
        else
        {
            _log.Warn(SessionLog.Category, "TODO(trade-unknown-side): an AddToTrade for a side ACE does not name: ignored", new LogField("item", message.Item), new LogField("side", message.Side));
            return;
        }

        if (trade.Add(message.Item, mine, message.Slot) is { } refused)
        {
            _log.Info(SessionLog.Category, "trade AddToTrade refused by the model (Trade::AddItem): " + refused, new LogField("item", message.Item), new LogField("mine", mine));
            return;
        }

        if (!mine)
        {
            KeepTraded(message.Item);
        }

        // ACE clears both acceptances on an add (HandleActionAddToTrade); retail's window sets the button to Normal and the light to ghosted.
        trade.ClearAcceptance();
        TradeChanged("trade item added", new LogField("item", message.Item), new LogField("mine", mine), new LogField("slot", message.Slot), new LogField("mine_count", trade.Mine.Count), new LogField("theirs_count", trade.Theirs.Count));
        Publish(new TradeItemAdded(message.Item, mine, (int)Math.Min(message.Slot, int.MaxValue)));
    }

    /// <summary>GE 0x0201: an item left one side's list (ACE never sends it).</summary>
    public void OnRemoveFromTrade(in InboundContext context, in GameEventHeader header, in RemoveFromTradeEvent message)
    {
        var trade = _state.Trade;
        var mine = message.Side == TradeSides.Self;
        if (!trade.Remove(message.Item, mine))
        {
            _log.Info(SessionLog.Category, "trade RemoveFromTrade for an item not listed: ignored", new LogField("item", message.Item), new LogField("side", message.Side));
            return;
        }

        if (!mine)
        {
            DoomTradedPartnerItem(message.Item);
        }

        trade.ClearAcceptance();
        TradeChanged("trade item removed", new LogField("item", message.Item), new LogField("mine", mine));
        Publish(new TradeItemRemoved(message.Item, mine));
    }

    /// <summary>GE 0x0202: source 0 clears the player's own acceptance, the player sets it, anyone else the partner's (retail 0x0056E9F0).</summary>
    public void OnAcceptTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message)
    {
        var trade = _state.Trade;
        if (message.Source == 0)
        {
            trade.SetAccepted(self: true, accepted: false);
        }
        else if (message.Source == _state.Self.Guid)
        {
            trade.SetAccepted(self: true, accepted: true);
            trade.CountSelfAccept();
        }
        else
        {
            trade.SetAccepted(self: false, accepted: true);
        }

        TradeChanged("trade accepted", new LogField("source", message.Source), new LogField("i_accepted", trade.IAccepted), new LogField("partner_accepted", trade.PartnerAccepted));
        Publish(new TradeAccepted(message.Source));
    }

    /// <summary>GE 0x0203: the decliner's acceptance cleared (retail 0x0056EA90).</summary>
    public void OnDeclineTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message)
    {
        var trade = _state.Trade;
        var self = message.Source == _state.Self.Guid;
        trade.SetAccepted(self, accepted: false);
        if (self)
        {
            trade.CountSelfDecline();
        }

        TradeChanged("trade declined", new LogField("source", message.Source), new LogField("self", self));
        Publish(new TradeDeclined(message.Source));
    }

    /// <summary>GE 0x0205: both lists flushed, both flags cleared, the trade stays open (retail 0x0056E700, <c>Trade::Reset</c> 0x005BB570).</summary>
    public void OnResetTrade(in InboundContext context, in GameEventHeader header, in TradeSourceEvent message)
    {
        var trade = _state.Trade;
        var doomed = FlushTrade();
        trade.CountReset(message.Source);
        TradeChanged("trade reset", new LogField("source", message.Source), new LogField("partner_items_doomed", doomed));
        Publish(new TradeReset(message.Source));
    }

    /// <summary>GE 0x0208: as a reset, without a source (retail's window runs its <c>Reset</c>; the model here flushes too: one model, row G3).</summary>
    public void OnClearTradeAcceptance(in InboundContext context, in GameEventHeader header)
    {
        var doomed = FlushTrade();
        TradeChanged("trade acceptance cleared: both lists flushed", new LogField("partner_items_doomed", doomed));
        Publish(default(TradeAcceptanceCleared));
    }

    /// <summary>GE 0x0207: the item leaves the player's list (the window's <c>RemoveAddedItem</c> 0x004CABB0); ACE has cleared both acceptances.</summary>
    public void OnTradeFailure(in InboundContext context, in GameEventHeader header, in TradeFailureEvent message)
    {
        var trade = _state.Trade;
        trade.Remove(message.Item, mine: true);
        trade.Fail(message.Item, message.Reason);
        trade.ClearAcceptance();
        TradeChanged("trade add refused by the server", new LogField("item", message.Item), new LogField("reason", message.Reason.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)));
        Publish(new TradeFailed(message.Item, message.Reason));
    }

    /// <summary>GE 0x01FF: the line in the spew box's type, the lists flushed, the trade closed (retail 0x0056EBE0).</summary>
    public void OnCloseTrade(in InboundContext context, in GameEventHeader header, in CloseTradeEvent message)
    {
        var trade = _state.Trade;
        var partner = trade.Partner;
        AddChat(new ChatLine(_clock.Now, ChatKind.Notice, TradeSpewChatType, null, 0, TradeCancelledLine));
        var doomed = FlushTrade();
        trade.Close(message.Reason);
        TradeChanged("trade closed", new LogField("reason", message.Reason), new LogField("partner", partner), new LogField("partner_items_doomed", doomed));
        Publish(new TradeClosed(message.Reason, partner));
    }

    /// <summary>The world was left: the trade closes without a line (<c>ClientTradeSystem::OnEndCharacterSession</c> 0x0056E850); returns the former partner (0 when none) for the caller to publish; the trade states are cleared.</summary>
    private uint DropTradeForLeave()
    {
        _state.TradeStates.Clear();
        var trade = _state.Trade;
        if (!trade.IsOpen)
        {
            return 0;
        }

        var partner = trade.Partner;
        trade.Close(0);
        trade.Bump();
        _log.Info(SessionLog.Category, "the world was left: the trade closes", new LogField("partner", partner));
        return partner;
    }

    /// <summary>An F747 removed <paramref name="guid"/>: it loses its trade state.</summary>
    private void ForgetTradeState(uint guid) => _state.TradeStates.Set(guid, 0);

    /// <summary>True when an object moving into <paramref name="container"/> is the open trade partner's (retail's <c>RecvNotice_ServerSaysMoveItem</c> exemption).</summary>
    private bool IntoTradePartner(uint container) => container != 0 && _state.Trade.IsOpen && container == _state.Trade.Partner;

    /// <summary>The local notice <see cref="SessionNotices.TradeStateSet"/>: <c>Value</c> the object, <c>Text</c> the state in decimal.</summary>
    private void ApplyTradeState(in RecordingNotice notice)
    {
        if (!int.TryParse(notice.Text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var state))
        {
            throw new InvalidDataException("a trade-state notice without a decimal state: '" + notice.Text + "'");
        }

        if (!_state.TradeStates.Set(notice.Value, state))
        {
            return;
        }

        Changed();
        if (_log.IsEnabled(LogSeverity.Debug))
        {
            _log.Debug(SessionLog.Category, "trade state", new LogField("item", notice.Value), new LogField("state", state));
        }

        Publish(new TradeStateChanged(notice.Value, state));
    }

    private int FlushTrade()
    {
        var trade = _state.Trade;
        var doomed = 0;
        foreach (var item in trade.Theirs)
        {
            if (DoomTradedPartnerItem(item))
            {
                doomed++;
            }
        }

        trade.Flush();
        return doomed;
    }

    /// <summary>
    /// Queues a partner's listed item and its contents for the cull unless the player holds it or it sits in a hand slot (retail <c>gmSecureTradeUI::FlushTradeLists</c>, 11.6096 0x004CA6B0, and
    /// <c>RemoveItem</c> 0x004CA7D0: <c>ACCWeenieObject::AddContentsToDestructionQueue</c> 0x0058D7D0 unless the location has a bit of <see cref="TradeObjectFacts.HandSlots"/>); true when queued.
    /// </summary>
    private bool DoomTradedPartnerItem(uint item)
    {
        if (KeepsOrphans || _state.Self.Inventory.Contains(item) || !_state.Objects.TryGet(item, out var o) || o.InHandSlot())
        {
            return false;
        }

        Cull.Doom(item, _clock.Now);
        foreach (var inside in _state.Objects.All)
        {
            if (inside.ContainerId == item)
            {
                Cull.Doom(inside.Guid, _clock.Now);
            }
        }

        return true;
    }

    /// <summary>A partner's offered item and its contents come off the destruction queue (<c>RemoveContentsFromDestructionQueue</c> 0x0058D850).</summary>
    private void KeepTraded(uint item)
    {
        Cull.Restore(item);
        foreach (var o in _state.Objects.All)
        {
            if (o.ContainerId == item)
            {
                Cull.Restore(o.Guid);
            }
        }
    }

    private void TradeChanged(string what, params LogField[] fields)
    {
        _state.Trade.Bump();
        Changed();
        _log.Info(SessionLog.Category, what, fields);
    }
}

using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using static Lifestone.Client.Tests.Session.TradeStateTests;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The six trade actions (GameActions 0x01F6 to 0x0204): refusals before sending, the sends, and confirmation by the
/// <see cref="TradeState"/> counters that rose after the send, against ACE's answers (<c>Player_Trade.cs</c>).
/// </summary>
public sealed class TradeTrackerTests
{
    [Fact]
    public void Open_is_refused_out_of_peace_mode_with_retail_s_line_and_sends_otherwise()
    {
        var r = Holding();
        r.CombatModeIs(CombatModes.Melee);

        var refused = r.Api.OpenTrade(Partner);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, refused.Outcome!.Value.Kind);
        Assert.Equal(TradeState.PeaceModeLine, refused.Outcome.Value.Detail);

        r.CombatModeIs(CombatModes.NonCombat);
        var open = r.Api.OpenTrade(Partner);
        r.Tick();
        Assert.Equal(Partner, Assert.Single(r.H.Net.Of(FakeSendKind.OpenTradeNegotiations)).Guid);
        Assert.False(open.IsCompleted);

        Register(r);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, open.Outcome!.Value.Kind);
    }

    [Fact]
    public void Open_with_self_or_zero_is_refused()
    {
        var r = Holding();

        var self = r.Api.OpenTrade(Player);
        var zero = r.Api.OpenTrade(0);
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Refused, self.Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Refused, zero.Outcome!.Value.Kind);
        Assert.Empty(r.H.Net.Of(FakeSendKind.OpenTradeNegotiations));
    }

    [Fact]
    public void Open_while_a_trade_is_open_is_sent_as_retail_and_ACE_s_0x044F_is_a_server_error()
    {
        var r = Holding();
        Register(r);

        var open = r.Api.OpenTrade(Partner + 1);
        r.Tick();
        Assert.Single(r.H.Net.Of(FakeSendKind.OpenTradeNegotiations));
        r.WeenieError(0x044F);
        r.Tick();

        Assert.Equal(ActionOutcomeKind.ServerError, open.Outcome!.Value.Kind);
        Assert.Equal(0x044Fu, open.Outcome.Value.Code);
        Assert.Contains("TradeAlreadyTrading", open.Outcome.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Open_times_out_when_ACE_answers_nothing()
    {
        var r = Holding();
        var open = r.Api.OpenTrade(Partner);
        r.Tick();

        r.Tick(ActionPolicyTrade.OpenSeconds + 1);

        Assert.Equal(ActionOutcomeKind.TimedOut, open.Outcome!.Value.Kind);
    }

    [Fact]
    public void Add_is_refused_without_a_trade_for_an_item_not_carried_and_for_one_already_listed()
    {
        var r = Holding();
        var none = r.Api.AddToTrade(Wand);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, none.Outcome!.Value.Kind);

        Register(r);
        var notHeld = r.Api.AddToTrade(Kit);
        r.Tick();
        Assert.Equal(ActionReason.NotHeld, notHeld.Outcome!.Value.Reason);
        Assert.Equal(TradeState.NotCarriedLine, notHeld.Outcome.Value.Detail);

        Add(r, Wand, TradeSides.Self);
        var again = r.Api.AddToTrade(Wand);
        r.Tick();
        Assert.Equal(ActionReason.AlreadyDone, again.Outcome!.Value.Reason);
        Assert.Empty(r.H.Net.Of(FakeSendKind.AddToTrade));
    }

    [Fact]
    public void Add_sends_slot_zero_and_is_confirmed_by_the_echo_or_failed_by_a_TradeFailure()
    {
        var r = Holding();
        Register(r);

        var wand = r.Api.AddToTrade(Wand);
        var gem = r.Api.AddToTrade(Gem);
        r.Tick();
        Assert.Equal([(Wand, 0u), (Gem, 0u)], r.H.Net.Of(FakeSendKind.AddToTrade).Select(static s => (s.Guid, s.Amount)));

        Add(r, Wand, TradeSides.Self);
        Failure(r, Gem, 0x0426);
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Confirmed, wand.Outcome!.Value.Kind);
        Assert.Equal((ActionOutcomeKind.ServerError, 0x0426u), (gem.Outcome!.Value.Kind, gem.Outcome.Value.Code));
    }

    [Fact]
    public void A_failure_of_an_earlier_add_of_the_same_item_does_not_fail_its_new_add()
    {
        var r = Holding();
        Register(r);
        var first = r.Api.AddToTrade(Gem);
        r.Tick();
        Failure(r, Gem, 0);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.ServerError, first.Outcome!.Value.Kind);

        var again = r.Api.AddToTrade(Gem);
        r.Tick();
        r.Tick();
        Assert.False(again.IsCompleted); // the old TradeFailure is not this send's answer

        Add(r, Gem, TradeSides.Self);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, again.Outcome!.Value.Kind);
    }

    [Fact]
    public void Accept_packs_the_trade_from_the_state_and_is_confirmed_even_when_the_finalize_lands_in_the_same_tick()
    {
        var r = Holding();
        Register(r);
        r.Item(Kit, Partner);
        Add(r, Kit, TradeSides.Partner);
        Add(r, Wand, TradeSides.Self);
        Accept(r, Partner);

        var accept = r.Api.AcceptTrade();
        r.Tick();
        var block = r.H.Net.LastAcceptBlock!;
        Assert.Equal((Partner, TradeState.RegisteredStatus, true, true, true), (block.Partner, block.Status, block.Initiator, block.Accepted, block.PartnerAccepted));
        Assert.Equal(new[] { Wand }, block.Self.ToArray());
        Assert.Equal(new[] { Kit }, block.PartnerItems.ToArray());

        // All of ACE's answers before the next tick: AcceptTrade(self), the finalize, ResetTrade(self).
        Accept(r, Player);
        Reset(r, Player);
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Confirmed, accept.Outcome!.Value.Kind);
    }

    [Fact]
    public void Accept_is_refused_with_both_lists_empty()
    {
        var r = Holding();
        Register(r);

        var accept = r.Api.AcceptTrade();
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Refused, accept.Outcome!.Value.Kind);
        Assert.Empty(r.H.Net.Of(FakeSendKind.AcceptTrade));
    }

    [Fact]
    public void Decline_is_not_confirmed_by_a_partner_add_only_by_the_player_s_decline()
    {
        var r = Holding();
        Register(r);
        Add(r, Wand, TradeSides.Self);
        Accept(r, Player);

        var decline = r.Api.DeclineTrade();
        r.Tick();
        Assert.Single(r.H.Net.Of(FakeSendKind.DeclineTrade));
        r.Item(Kit, Partner);
        Add(r, Kit, TradeSides.Partner);
        r.Tick();
        Assert.False(decline.IsCompleted);

        Decline(r, Player);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, decline.Outcome!.Value.Kind);
    }

    [Fact]
    public void Reset_is_not_confirmed_by_an_unrelated_event_with_the_lists_empty_only_by_the_player_s_reset()
    {
        var r = Holding();
        Register(r);

        var reset = r.Api.ResetTrade();
        r.Tick();
        Accept(r, Partner);
        Reset(r, Partner);
        r.Tick();
        Assert.False(reset.IsCompleted);

        Reset(r, Player);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, reset.Outcome!.Value.Kind);
    }

    [Fact]
    public void Reset_and_close_time_out_when_the_partner_is_gone_and_ACE_answers_nothing()
    {
        var r = Holding();
        Register(r);

        var reset = r.Api.ResetTrade();
        var close = r.Api.CloseTrade();
        r.Tick();
        r.Tick(ActionPolicyTrade.TradeSeconds + 1);
        r.Tick(ActionPolicyTrade.TradeSeconds + 1);

        Assert.Equal(ActionOutcomeKind.TimedOut, reset.Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.TimedOut, close.Outcome!.Value.Kind);
    }

    [Fact]
    public void Close_is_confirmed_by_the_close_and_refused_with_no_trade()
    {
        var r = Holding();
        var refused = r.Api.CloseTrade();
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, refused.Outcome!.Value.Kind);

        Register(r);
        var close = r.Api.CloseTrade();
        r.Tick();
        Assert.Single(r.H.Net.Of(FakeSendKind.CloseTradeNegotiations));
        Close(r);
        r.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, close.Outcome!.Value.Kind);
    }
}

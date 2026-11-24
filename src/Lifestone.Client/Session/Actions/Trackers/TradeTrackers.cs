using System.Collections.Immutable;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;

namespace Lifestone.Client.Session.Actions.Trackers;

/// <summary>
/// The secure trade actions, each confirmed by a counter of <see cref="TradeState"/> that rose after its send: several
/// trade events can land inside one tick (an AcceptTrade, the finalize and its ResetTrade), so a flag read at the next poll may already
/// have been cleared by a later event. ACE's answers: <c>WorldObjects/Player_Trade.cs</c> (@95ef426d).
/// </summary>
internal static class TradeTrackerRules
{
    /// <summary>Why a trade action cannot go: not in the world, or no trade open.</summary>
    internal static string? NoTrade(ActionApi api) =>
        WorldTrackers.NotInWorld(api) ?? (api.State.Trade.IsOpen ? null : "no trade is open");

    /// <summary>ACE's name of a WeenieError that answers an OpenTradeNegotiations, or null (<c>ACE.Entity/Enum/WeenieError.cs</c>).</summary>
    internal static string? OpenRefusalName(uint code) => code switch
    {
        TradeState.TradeIgnoringRequestsError => "TradeIgnoringRequests",
        TradeState.TradeSquelchedError => "TradeSquelched",
        TradeState.TradeMaxDistanceError => "TradeMaxDistanceExceeded",
        TradeState.TradeAlreadyTradingError => "TradeAlreadyTrading",
        TradeState.TradeBusyError => "TradeBusy",
        TradeState.TradeNonCombatModeError => "TradeNonCombatMode",
        _ => null,
    };
}

/// <summary>
/// <see cref="IActionApi.OpenTrade"/>: GameAction 0x01F6 OpenTradeNegotiations (retail <c>ClientTradeSystem::AttemptToOpenTradeNegotiations</c>, 11.6096 0x0056EC90,
/// which tests only the peace mode and a zero partner: it sends while a trade is open, and ACE answers 0x044F). ACE (<c>HandleActionOpenTradeNegotiations</c>,
/// Player_Trade.cs:30) walks the initiator to the partner first, then sends RegisterTrade. Lane Use, <see cref="ActionPolicyTrade.OpenSeconds"/>.
/// </summary>
internal sealed class OpenTradeTracker(ActionHandle handle, uint partner) : ActionTracker(handle, ActionLane.Use, ActionPolicyTrade.OpenSeconds)
{
    private long _registersAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x01F6 OpenTradeNegotiations partner=" + ActionText.Hex(partner);

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api)
    {
        if (WorldTrackers.NotInWorld(api) is { } notInWorld)
        {
            return notInWorld;
        }

        if (partner == 0 || partner == api.State.Self.Guid)
        {
            return Refuse(ActionReason.TargetGone, partner == 0 ? "no partner named" : "the player cannot trade with itself");
        }

        var mode = api.State.Self.Qualities.CombatMode;
        return mode != 0 && mode != CombatModes.NonCombat ? TradeState.PeaceModeLine : null;
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _registersAtSend = api.State.Trade.Registers;
        session!.SendOpenTradeNegotiations(partner);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        var trade = api.State.Trade;
        if (_registersAtSend >= 0 && trade.Registers > _registersAtSend && trade.IsOpen && trade.Partner == partner)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "the trade with " + ActionText.Hex(partner) + " opened"));
        }
    }

    /// <inheritdoc/>
    internal override bool OnChat(in ChatReceived e, ActionApi api)
    {
        var line = e.Line;
        if (_registersAtSend < 0 || line.Kind != ChatKind.WeenieError || TradeTrackerRules.OpenRefusalName(line.ChatType) is not { } name)
        {
            return false;
        }

        Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, line.ChatType, "the server refused the trade: " + name + " (" + ActionText.Hex(line.ChatType) + ")"));
        return true;
    }

    /// <inheritdoc/>
    internal override void OnTimedOut(ActionApi api) =>
        api.Log.Warn(SessionLog.Category, "the trade request got no answer: ACE answers nothing when the partner is not an online player", new LogField("partner", partner));
}

/// <summary>
/// <see cref="IActionApi.AddToTrade"/>: GameAction 0x01F8 AddToTrade (retail <c>ClientTradeSystem::AddItemToSelfTradeList</c> 0x0056E780). ACE
/// (<c>HandleActionAddToTrade</c>, Player_Trade.cs:116) answers AddToTrade side 1 or TradeFailure; an item it cannot find gets nothing. Lane Query.
/// </summary>
internal sealed class AddToTradeTracker(ActionHandle handle, uint item, uint slot) : ActionTracker(handle, ActionLane.Query, ActionPolicyTrade.TradeSeconds)
{
    private long _failuresAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x01F8 AddToTrade item=" + ActionText.Hex(item) + " slot=" + slot;

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api)
    {
        if (TradeTrackerRules.NoTrade(api) is { } none)
        {
            return none;
        }

        var trade = api.State.Trade;
        if (trade.IsMine(item))
        {
            return Refuse(ActionReason.AlreadyDone, "item " + ActionText.Hex(item) + " is already offered");
        }

        if (trade.IsTheirs(item))
        {
            return "item " + ActionText.Hex(item) + " is in the partner's list";
        }

        return api.State.Self.Inventory.Contains(item) ? null : Refuse(ActionReason.NotHeld, TradeState.NotCarriedLine);
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        _failuresAtSend = api.State.Trade.Failures;
        session!.SendAddToTrade(item, slot);
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (_failuresAtSend < 0)
        {
            return;
        }

        var trade = api.State.Trade;
        if (trade.IsMine(item))
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "item " + ActionText.Hex(item) + " offered"));
        }
        else if (trade.Failures > _failuresAtSend && trade.LastFailure is { } failure && failure.Item == item)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, failure.Reason, "the server refused to trade item " + ActionText.Hex(item) + " (" + ActionText.Hex(failure.Reason) + ")"));
        }
        else if (!trade.IsOpen)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, 0, "the trade closed before item " + ActionText.Hex(item) + " was offered"));
        }
    }
}

/// <summary>
/// <see cref="IActionApi.AcceptTrade"/>: GameAction 0x01FA AcceptTrade, the trade packed from <see cref="GameState.Trade"/> with the player's acceptance set (as
/// <c>ClientTradeSystem::AcceptTrade</c> 0x0056E7A0 sets it before it packs). Confirmed on the player's AcceptTrade (<see cref="TradeState.SelfAccepts"/>). Lane Query.
/// </summary>
internal sealed class AcceptTradeTracker(ActionHandle handle) : ActionTracker(handle, ActionLane.Query, ActionPolicyTrade.TradeSeconds)
{
    private long _acceptsAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => "GameAction 0x01FA AcceptTrade";

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api)
    {
        if (TradeTrackerRules.NoTrade(api) is { } none)
        {
            return none;
        }

        var trade = api.State.Trade;
        return trade.Mine.Count == 0 && trade.Theirs.Count == 0 ? "both lists are empty: nothing to accept (retail's trade button is ghosted)" : null;
    }

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        var trade = api.State.Trade;
        _acceptsAtSend = trade.SelfAccepts;
        session!.SendAcceptTrade(Block(trade));
        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (_acceptsAtSend >= 0 && api.State.Trade.SelfAccepts > _acceptsAtSend)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "the server took the acceptance"));
        }
        else if (_acceptsAtSend >= 0 && !api.State.Trade.IsOpen)
        {
            Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, 0, "the trade closed before the acceptance was confirmed"));
        }
    }

    /// <summary>The block an accept sends for <paramref name="trade"/>.</summary>
    internal static TradeAcceptBlock Block(TradeState trade) =>
        new(trade.Partner, trade.Stamp, trade.Status, trade.IsInitiator, Accepted: true, trade.PartnerAccepted, [.. trade.Mine], [.. trade.Theirs]);
}

/// <summary>
/// <see cref="IActionApi.DeclineTrade"/>, <see cref="IActionApi.ResetTrade"/> and <see cref="IActionApi.CloseTrade"/>: GameAction 0x01FB DeclineTrade, 0x0204
/// ResetTrade and 0x01F7 CloseTradeNegotiations (no payload). ACE answers a decline always, a reset and a close only while the partner is online
/// (<c>GameActionResetTrade</c>, <c>GameActionCloseTradeNegotiations</c>). Confirmed by <see cref="TradeState.SelfDeclines"/>, a <see cref="TradeState.Resets"/>
/// rise naming the player, or a <see cref="TradeState.Closes"/> rise. Lane Query.
/// </summary>
internal sealed class TradeStepTracker(ActionHandle handle, ActionKind kind) : ActionTracker(handle, ActionLane.Query, ActionPolicyTrade.TradeSeconds)
{
    private long _countAtSend = -1;

    /// <inheritdoc/>
    internal override string WouldSend => kind switch
    {
        ActionKind.DeclineTrade => "GameAction 0x01FB DeclineTrade",
        ActionKind.ResetTrade => "GameAction 0x0204 ResetTrade",
        _ => "GameAction 0x01F7 CloseTradeNegotiations",
    };

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => TradeTrackerRules.NoTrade(api);

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        var trade = api.State.Trade;
        switch (kind)
        {
            case ActionKind.DeclineTrade:
                _countAtSend = trade.SelfDeclines;
                session!.SendDeclineTrade();
                break;
            case ActionKind.ResetTrade:
                _countAtSend = trade.Resets;
                session!.SendResetTrade();
                break;
            default:
                _countAtSend = trade.Closes;
                session!.SendCloseTradeNegotiations();
                break;
        }

        return null;
    }

    /// <inheritdoc/>
    internal override void Poll(ActionApi api)
    {
        if (_countAtSend < 0)
        {
            return;
        }

        var trade = api.State.Trade;
        switch (kind)
        {
            case ActionKind.DeclineTrade when trade.SelfDeclines > _countAtSend:
                Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "the acceptance was withdrawn"));
                break;
            case ActionKind.ResetTrade when trade.Resets > _countAtSend && trade.LastResetSource == api.State.Self.Guid:
                Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "both lists were emptied"));
                break;
            case ActionKind.CloseTrade when trade.Closes > _countAtSend || !trade.IsOpen:
                Resolve(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "the trade closed"));
                break;
            case ActionKind.DeclineTrade or ActionKind.ResetTrade when !trade.IsOpen:
                Resolve(new ActionOutcome(ActionOutcomeKind.ServerError, 0, "the trade closed first"));
                break;
        }
    }

    /// <inheritdoc/>
    internal override void OnTimedOut(ActionApi api)
    {
        if (kind != ActionKind.DeclineTrade)
        {
            api.Log.Warn(SessionLog.Category, "the trade " + (kind == ActionKind.ResetTrade ? "reset" : "close") + " got no answer: ACE answers nothing when the partner is not online");
        }
    }
}

/// <summary>
/// <see cref="IActionApi.SetTradeState"/>: retail's <c>ACCWeenieObject::SetTradeState</c> (11.6096 0x0058CF70), a local action that sends nothing: the reducer applies
/// <see cref="Lifestone.Client.Session.State.SessionNotices.TradeStateSet"/> and the trade mark of every cell of the object follows. The salvage window
/// (<see cref="ActionApi.SetTradeState"/> in ActionApi.Salvage.cs) and the trade window share it.
/// </summary>
internal sealed class TradeStateTracker(ActionHandle handle, uint item, int state) : ActionTracker(handle, ActionLane.Immediate, double.PositiveInfinity)
{
    /// <inheritdoc/>
    internal override bool NeedsSession => false;

    /// <inheritdoc/>
    internal override string WouldSend => "local: trade state " + state + " for " + ActionText.Hex(item);

    /// <inheritdoc/>
    internal override string? Refusal(ActionApi api) => item == 0 ? "no item named" : state < 0 ? "a trade state is 0 or more" : null;

    /// <inheritdoc/>
    internal override ActionOutcome? Send(IAcSession? session, ActionApi api)
    {
        api.ApplyLocal(Lifestone.Client.Session.State.SessionNotices.TradeStateSet, item, state.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return new ActionOutcome(ActionOutcomeKind.Local, 0, "trade state " + state);
    }
}

/// <summary>The trade actions' time limits (Lifestone's own, D49 style; not game numbers).</summary>
internal static class ActionPolicyTrade
{
    /// <summary>An open: ACE walks the initiator to the partner before it registers the trade (<c>CreateMoveToChain</c>).</summary>
    internal const double OpenSeconds = 30;

    /// <summary>Every other trade action: one event back.</summary>
    internal const double TradeSeconds = 5;
}

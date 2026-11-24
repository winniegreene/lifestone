// Re-expresses ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Player_Trade.cs (HandleActionOpenTradeNegotiations 30, HandleActionCloseTradeNegotiations 102,
// HandleActionAddToTrade 116, HandleActionResetTrade 177, HandleActionAcceptTrade 196, FinalizeTrade 218, HandleActionDeclineTrade 307,
// HandleActionTradeSwitchToCombatMode 325), Network/GameAction/Actions/GameAction*Trade*.cs and Network/GameEvent/Events/GameEvent*Trade*.cs (AGPL-3.0)
// [with changes: one scripted partner, the stand-in trader; no move-to chain, no busy, unique, attuned or pack checks; the partner's side is scripted by the checks].
using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.StandIn;

/// <summary>
/// The stand-in trader's weenie facts: a person as ACE sends a player, so retail's use rule (<c>ItemHolder::DetermineUseResult</c> 11.6096 0x00589290,
/// result 5) opens a trade on it. The values are the shard's characters' as a read-only SELECT of <c>ace_shard.biota_properties_int</c> for weenie type 10 gives
/// (PropertyInt 16 ItemUseable 1, 6 ItemsCapacity 102, 7 ContainersCapacity 7); ACE writes them in the weenie header (<c>WorldObject_Networking.cs</c> 103, 733).
/// </summary>
internal static class StandInTrader
{
    /// <summary>The trader's guid (the stand-in's own range).</summary>
    internal const uint Guid = 0x800E0000;

    /// <summary>The guid of the Handy Healing Kit the trader offers.</summary>
    internal const uint KitGuid = 0x800E0001;

    /// <summary>The trader's name: says on screen it is the stand-in's.</summary>
    internal const string Name = "Stand-in Trader (placeholder)";

    /// <summary>ItemUseable 1 (USEABLE_NO: bit 0 set), as ACE sends players.</summary>
    internal const uint Usable = 1;

    /// <summary>ItemsCapacity 102, as the shard's characters.</summary>
    internal const byte ItemsCapacity = 102;

    /// <summary>ContainersCapacity 7, as the shard's characters.</summary>
    internal const byte ContainersCapacity = 7;

    /// <summary>How far in front of the player the trader arrives (metres; a placeholder spot, inside retail's 5 m trade range).</summary>
    internal const float ArriveMetres = 2f;
}

// The secure trade the stand-in answers with its one scripted partner (docs/retail-ui.md section 23.21).
internal sealed partial class StandInWorld
{
    /// <summary>ACE's transient lines (Player_Trade.cs 202, 211, 236, 317).</summary>
    internal const string AcceptedLine = "You have accepted the offer", BeingTradedLine = "The items are being traded", DeclinedLine = "Trade confirmation failed...";

    /// <summary>ACE's finalize delay before the items arrive (<c>FinalizeTrade</c>'s action chain, 0.5 s).</summary>
    internal const double TradeFinalizeSeconds = 0.5;

    private readonly List<uint> _tradeMine = [];
    private readonly List<uint> _tradeTheirs = [];
    private bool _traderHere;
    private bool _tradeOpen;
    private bool _tradePlayerAccepted;
    private bool _traderAccepted;
    private bool _traderKitHeld;
    private bool _traderPlaceholderNoted;
    private bool _tradeTransfer; // ACE's TradeTransferInProgress: set by the finalize, cleared when the items arrive; the trade actions are ignored meanwhile

    /// <summary>True while the stand-in's trade with its trader is open (tests).</summary>
    internal bool TradeOpen => _tradeOpen;

    /// <summary>True between a finalize and the arrival of the items (ACE's <c>TradeTransferInProgress</c>, Player_Trade.cs 226 and 270): every trade action is ignored meanwhile.</summary>
    internal bool TradeTransferInProgress => _tradeTransfer;

    /// <summary>The trade's answers, in order (counters for logs only; the checks judge the session's state).</summary>
    internal int TradeAnswers { get; private set; }

    // --- the player's actions ---------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>OpenTradeNegotiations (0x01F6): ACE's tests in its order; RegisterTrade(player, trader) for the initiator. No walk (<c>TODO(trade-standin-moveto)</c>).</summary>
    internal OutboundTicket OpenTradeNegotiations(uint partner)
    {
        Later(sink =>
        {
            if (partner != StandInTrader.Guid || !_traderHere)
            {
                AnswerLog.Add("none");
                return; // ACE: no online player by that guid
            }

            if (_tradeOpen)
            {
                TradeError(sink, TradeState.TradeAlreadyTradingError);
                return;
            }

            if (_reducer.State.Self.Qualities.CombatMode is not (0 or CombatModes.NonCombat))
            {
                TradeError(sink, TradeState.TradeNonCombatModeError);
                return;
            }

            Placeholder("trade-standin-moveto", "ACE walks the initiator to the partner before the trade opens (CreateMoveToChain); the stand-in opens at once");
            OpenTrade(sink, _reducer.State.Self.Guid, StandInTrader.Guid);
        });
        return Ticket();
    }

    /// <summary>AddToTrade (0x01F8): an open trade and an item the player holds, else nothing; the echo with ACE's slot 0, the trader's acceptance cleared.</summary>
    internal OutboundTicket AddToTrade(uint item, uint slot)
    {
        Later(sink =>
        {
            if (_tradeTransfer || !_tradeOpen || item == 0 || !_reducer.State.Self.Inventory.Contains(item) || _tradeMine.Contains(item))
            {
                AnswerLog.Add("none");
                return;
            }

            _tradePlayerAccepted = false;
            _traderAccepted = false;
            _tradeMine.Insert(0, item);
            TradeEvent(sink, "0200");
            sink.OnAddToTrade(Context(sink), Header(GameEventTypes.AddToTrade), new AddToTradeEvent(item, TradeSides.Self, 0));
        });
        return Ticket();
    }

    /// <summary>AcceptTrade (0x01FA): AcceptTrade(player) and ACE's line; with the trader's acceptance, the finalize.</summary>
    internal OutboundTicket AcceptTrade()
    {
        Later(sink =>
        {
            if (_tradeTransfer || !_tradeOpen)
            {
                AnswerLog.Add("none");
                return;
            }

            _tradePlayerAccepted = true;
            TradeEvent(sink, "0202");
            sink.OnAcceptTrade(Context(sink), Header(GameEventTypes.AcceptTrade), new TradeSourceEvent(_reducer.State.Self.Guid));
            TransientLine(sink, AcceptedLine);
            if (_traderAccepted)
            {
                FinalizeTrade(sink);
            }
        });
        return Ticket();
    }

    /// <summary>DeclineTrade (0x01FB): DeclineTrade(player) and ACE's line.</summary>
    internal OutboundTicket DeclineTrade()
    {
        Later(sink =>
        {
            if (_tradeTransfer)
            {
                AnswerLog.Add("none");
                return;
            }

            _tradePlayerAccepted = false;
            TradeEvent(sink, "0203");
            sink.OnDeclineTrade(Context(sink), Header(GameEventTypes.DeclineTrade), new TradeSourceEvent(_reducer.State.Self.Guid));
            TransientLine(sink, DeclinedLine);
        });
        return Ticket();
    }

    /// <summary>ResetTrade (0x0204): with the partner online, both lists cleared and ResetTrade(player).</summary>
    internal OutboundTicket ResetTrade()
    {
        Later(sink =>
        {
            if (_tradeTransfer || !_tradeOpen || !_traderHere)
            {
                AnswerLog.Add("none");
                return;
            }

            ResetTradeNow(sink, _reducer.State.Self.Guid);
        });
        return Ticket();
    }

    /// <summary>CloseTradeNegotiations (0x01F7): with a trade open and the partner online, CloseTrade(Normal) and WeenieError 0x0451; else nothing.</summary>
    internal OutboundTicket CloseTradeNegotiations()
    {
        Later(sink =>
        {
            if (_tradeTransfer || !_tradeOpen || !_traderHere)
            {
                AnswerLog.Add("none");
                return;
            }

            CloseTradeNow(sink, EndTradeReasons.Normal);
        });
        return Ticket();
    }

    /// <summary>ACE's <c>HandleActionTradeSwitchToCombatMode</c>: a mode other than peace while trading closes the trade (0x0455, CloseTrade EnteredCombat).</summary>
    private void TradeOnCombatMode(uint mode)
    {
        if (mode == (uint)CombatMode.NonCombat)
        {
            return;
        }

        Later(sink =>
        {
            if (!_tradeOpen)
            {
                return;
            }

            TradeError(sink, TradeState.TradeNonCombatModeError);
            if (!_tradeTransfer)
            {
                CloseTradeNow(sink, EndTradeReasons.EnteredCombat); // HandleActionCloseTradeNegotiations returns while the transfer is in progress
            }
        });
    }

    // --- the trader's moves (the checks script them) ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>The trader arrives <see cref="StandInTrader.ArriveMetres"/> in front of the player (a CreateObject), with its kit (a CreateObject held by it). False when the player has no position.</summary>
    internal bool TraderArrives()
    {
        if (_reducer.State.Self.Position is not { } here)
        {
            return false;
        }

        if (!_traderPlaceholderNoted)
        {
            _traderPlaceholderNoted = true;
            Placeholder("trade-standin-trader", "the stand-in trader is a person the stand-in creates for the trade checks (the human placeholder look, a name that says placeholder) with one Handy Healing Kit to offer; no ACE player answers trade offline");
        }

        var forward = Vector3.Transform(new Vector3(0, StandInTrader.ArriveMetres, 0), here.Frame.Orientation);
        var at = new AcPosition(here.CellId, here.Frame.Origin + forward, here.Frame.Orientation);
        _traderHere = true;
        Later(sink =>
        {
            var kind = new StandInObject(StandInTrader.Guid, StandInTrader.Name, default, DescriptionFlags: StandInSessions.PlayerFlag);
            var created = StandInSessions.ObjectMessage(kind, at, _visit.LookFor(kind.Name));
            created = created with
            {
                Weenie = created.Weenie with
                {
                    Header = created.Weenie.Header | WeenieHeaderFlags.Usable | WeenieHeaderFlags.ItemsCapacity | WeenieHeaderFlags.ContainersCapacity,
                    Usable = StandInTrader.Usable,
                    ItemsCapacity = StandInTrader.ItemsCapacity,
                    ContainersCapacity = StandInTrader.ContainersCapacity,
                },
            };
            AnswerLog.Add("F745");
            sink.OnCreateObject(Context(sink), created, isUpdate: false);
            AnswerLog.Add("F745");
            sink.OnCreateObject(Context(sink), Announce(StandInTrader.KitGuid, VendorCatalog[HandyKitWcid], StandInTrader.Guid, 1), isUpdate: false);
            _traderKitHeld = true;
        });
        return true;
    }

    /// <summary>
    /// The trader asks the player for a trade (ACE's partner side of <c>HandleActionOpenTradeNegotiations</c>): when the player's option IgnoreTradeRequests (word 1 bit
    /// 0x20000) is set nothing reaches the player (ACE sends 0x044C to the initiator only); else RegisterTrade(trader, trader), ACE's non-initiator branch.
    /// </summary>
    internal void TraderRequestsTrade()
    {
        Later(sink =>
        {
            if (!_traderHere || _tradeOpen)
            {
                AnswerLog.Add("none");
                return;
            }

            if ((_reducer.State.Self.Qualities.CharacterOptions1 & TradeState.IgnoreTradeRequestsOption) != 0)
            {
                AnswerLog.Add("044C-to-trader");
                return;
            }

            OpenTrade(sink, StandInTrader.Guid, StandInTrader.Guid);
        });
    }

    /// <summary>The trader offers its kit: AddToTrade(kit, partner side, 0); the player's acceptance cleared.</summary>
    internal void TraderOffers()
    {
        Later(sink =>
        {
            if (_tradeTransfer || !_tradeOpen || !_traderKitHeld || _tradeTheirs.Contains(StandInTrader.KitGuid))
            {
                AnswerLog.Add("none");
                return;
            }

            _tradePlayerAccepted = false;
            _traderAccepted = false;
            _tradeTheirs.Insert(0, StandInTrader.KitGuid);
            TradeEvent(sink, "0200");
            sink.OnAddToTrade(Context(sink), Header(GameEventTypes.AddToTrade), new AddToTradeEvent(StandInTrader.KitGuid, TradeSides.Partner, 0));
        });
    }

    /// <summary>The trader accepts: AcceptTrade(trader) and ACE's "&lt;name&gt; has accepted the offer"; with the player's acceptance, the finalize.</summary>
    internal void TraderAccepts()
    {
        Later(sink =>
        {
            if (_tradeTransfer || !_tradeOpen)
            {
                AnswerLog.Add("none");
                return;
            }

            _traderAccepted = true;
            TradeEvent(sink, "0202");
            sink.OnAcceptTrade(Context(sink), Header(GameEventTypes.AcceptTrade), new TradeSourceEvent(StandInTrader.Guid));
            TransientLine(sink, StandInTrader.Name + " has accepted the offer");
            if (_tradePlayerAccepted)
            {
                FinalizeTrade(sink);
            }
        });
    }

    /// <summary>The trader declines: DeclineTrade(trader) and ACE's line.</summary>
    internal void TraderDeclines()
    {
        Later(sink =>
        {
            if (_tradeTransfer)
            {
                AnswerLog.Add("none");
                return;
            }

            _traderAccepted = false;
            TradeEvent(sink, "0203");
            sink.OnDeclineTrade(Context(sink), Header(GameEventTypes.DeclineTrade), new TradeSourceEvent(StandInTrader.Guid));
            TransientLine(sink, DeclinedLine);
        });
    }

    /// <summary>The trader presses Clear All: ResetTrade(trader).</summary>
    internal void TraderResets() => Later(sink =>
    {
        if (_tradeOpen && !_tradeTransfer)
        {
            ResetTradeNow(sink, StandInTrader.Guid);
        }
    });

    /// <summary>The trader closes the trade: CloseTrade(Normal) and 0x0451.</summary>
    internal void TraderCloses() => Later(sink =>
    {
        if (_tradeOpen && !_tradeTransfer)
        {
            CloseTradeNow(sink, EndTradeReasons.Normal);
        }
    });

    /// <summary>The trader walks <paramref name="metres"/> farther from the player (an F748 position update).</summary>
    internal void TraderWalksAway(float metres)
    {
        Later(sink =>
        {
            if (!_traderHere || !_reducer.State.Objects.TryGet(StandInTrader.Guid, out var trader) || trader.Position is not { } from || _reducer.State.Self.Position is not { } me)
            {
                AnswerLog.Add("none");
                return;
            }

            var away = from.Frame.Origin - me.Frame.Origin;
            away = away.LengthSquared() > 1e-6f ? Vector3.Normalize(away) : Vector3.UnitY;
            var place = new AcPosition(from.CellId, from.Frame.Origin + (away * metres), from.Frame.Orientation);
            var stamps = trader.Stamps;
            AnswerLog.Add("F748");
            sink.OnUpdatePosition(Context(sink), new UpdatePositionMsg(StandInTrader.Guid, PositionFlags.Grounded, place, null, null, stamps.Instance, unchecked((ushort)(stamps.Position + 1)), stamps.Teleport, stamps.ForcePosition));
        });
    }

    /// <summary>The trader leaves (F747 for it and its kit); an open trade closes first, as ACE's log-off does for the partner (<c>Player.cs</c> 534-540).</summary>
    internal void TraderLeaves()
    {
        Later(sink =>
        {
            if (!_traderHere)
            {
                return;
            }

            if (_tradeOpen)
            {
                CloseTradeNow(sink, EndTradeReasons.Normal);
            }

            _traderHere = false;
            if (_traderKitHeld)
            {
                _traderKitHeld = false;
                DeleteObject(sink, StandInTrader.KitGuid);
            }

            DeleteObject(sink, StandInTrader.Guid);
        });
    }

    // --- the steps ----------------------------------------------------------------------------------------------------------------------------------------------------------------

    private void OpenTrade(IAcSessionSink sink, uint initiator, uint partner)
    {
        _tradeOpen = true;
        _tradePlayerAccepted = false;
        _traderAccepted = false;
        _tradeMine.Clear();
        _tradeTheirs.Clear();
        TradeEvent(sink, "01FD");
        sink.OnRegisterTrade(Context(sink), Header(GameEventTypes.RegisterTrade), new RegisterTradeEvent(initiator, partner, 0));
    }

    private void ResetTradeNow(IAcSessionSink sink, uint who)
    {
        _tradeMine.Clear();
        _tradeTheirs.Clear();
        _tradePlayerAccepted = false;
        _traderAccepted = false;
        TradeEvent(sink, "0205");
        sink.OnResetTrade(Context(sink), Header(GameEventTypes.ResetTrade), new TradeSourceEvent(who));
    }

    private void CloseTradeNow(IAcSessionSink sink, uint reason)
    {
        _tradeOpen = false;
        _tradeMine.Clear();
        _tradeTheirs.Clear();
        _tradePlayerAccepted = false;
        _traderAccepted = false;
        TradeEvent(sink, "01FF");
        sink.OnCloseTrade(Context(sink), Header(GameEventTypes.CloseTrade), new CloseTradeEvent(reason));
        TradeError(sink, TradeState.TradeClosedError);
    }

    /// <summary>
    /// ACE's <c>FinalizeTrade</c>: the line, the player's offered items leave (02DA container 0, the burden 02CD, F747), and 0.5 s later the trader's arrive in the main pack (F745,
    /// 0022, the burden 02CD), WeenieError 0x0529 TradeComplete and ResetTrade(player).
    /// </summary>
    private void FinalizeTrade(IAcSessionSink sink)
    {
        _tradeTransfer = true;
        TransientLine(sink, BeingTradedLine);
        foreach (var item in _tradeMine)
        {
            Instance(sink, item, ContainerProperty, 0);
            RemoveEntry(item);
            BurdenNow(sink, 0);
            DeleteObject(sink, item);
        }

        var received = _tradeTheirs.ToArray();
        _tradeMine.Clear();
        _tradeTheirs.Clear();
        _reducer.StandIn!.At(_reducer.Clock.Now + TradeFinalizeSeconds, later =>
        {
            var owner = _reducer.State.Self.Guid;
            foreach (var item in received)
            {
                if (item != StandInTrader.KitGuid)
                {
                    continue;
                }

                _traderKitHeld = false;
                var kit = VendorCatalog[HandyKitWcid];
                AnswerLog.Add("F745");
                later.OnCreateObject(Context(later), Announce(item, kit, owner, 1), isUpdate: false);
                var placement = (uint)(_pack.Count + _stacks.Count);
                _pack.Add(new StandInPackEntry(item, kit.Wcid, kit.Name, 1));
                AnswerLog.Add("0022");
                later.OnInventoryPutObjInContainer(Context(later), Header(0x0022), new InventoryPutObjInContainerEvent(item, owner, placement, 0));
                BurdenNow(later, kit.Burden);
            }

            TradeError(later, TradeState.TradeCompleteError);
            _tradeTransfer = false;
            if (_tradeOpen)
            {
                ResetTradeNow(later, owner);
            }
        });
    }

    private void TradeError(IAcSessionSink sink, uint error)
    {
        TradeEvent(sink, "028A");
        sink.OnWeenieError(Context(sink), Header(0x028A), new WeenieErrorEvent(error, null));
    }

    private void TradeEvent(IAcSessionSink sink, string code)
    {
        _ = sink;
        TradeAnswers++;
        AnswerLog.Add(code);
    }
}

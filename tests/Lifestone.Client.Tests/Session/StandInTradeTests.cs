using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Tests.Shared;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The stand-in answers the six trade actions as ACE does (<c>Player_Trade.cs</c>) with its one scripted partner, so the trade window and its
/// actions work offline: the open, the add's echo, the accept and the trader's accept with the finalize (the kit arrives, the offered item goes, Trade Complete!),
/// the reset, the close, the combat-mode close and the IgnoreTradeRequests option.
/// </summary>
public sealed class StandInTradeTests
{
    /// <summary>The visit's one spawnable item (a fixture class id, as <c>StandInActionsTests</c>' sword).</summary>
    private const uint Sword = 100;

    private sealed class Rig : IDisposable
    {
        private readonly ManualTimeProvider _time = new();

        public Rig()
        {
            var visit = new StandInVisit { EnterAfter = 0.2, UnhideAfter = 1.0, Items = new Dictionary<uint, StandInItemKind> { [Sword] = new("Sword", null) } };
            Session = GameSession.Offline(
                h =>
                {
                    StandInSessions.CharacterSelect(h);
                    StandInSessions.PlayerVisits(h, visit);
                    StandInSessions.AnswerWorld(h, visit);
                    Server = StandInSessions.Server(h);
                },
                _time,
                new RecordingLogSink());
            Run(2.0);
        }

        public GameSession Session { get; }

        public StandInServer Server { get; private set; } = null!;

        public StandInWorld World => Session.Reducer.LocalResponder!.World!;

        public TradeState Trade => Session.State.Trade;

        public void Run(double seconds)
        {
            for (var t = 0.0; t < seconds; t += 0.1)
            {
                _time.Advance(TimeSpan.FromSeconds(0.1));
                Session.Tick(Session.Clock.Now);
            }
        }

        public ActionHandle Finish(ActionHandle handle, double seconds = 2.0)
        {
            Run(seconds);
            Assert.True(handle.IsCompleted, handle.Summary);
            return handle;
        }

        public uint Spawn(uint wcid)
        {
            var spawn = Session.Tools.SpawnItem(wcid, null, ActionSource.Host);
            Run(1.5);
            Assert.True(spawn.IsCompleted, spawn.Summary);
            return spawn.Result!.Guid;
        }

        public void Open()
        {
            Assert.True(Server.TraderArrives());
            Run(0.5);
            Assert.Equal(ActionOutcomeKind.Confirmed, Finish(Session.Actions.OpenTrade(StandInServer.TraderGuid, ActionSource.Host)).Outcome!.Value.Kind);
        }

        public void Dispose() => Session.Dispose();
    }

    [Fact]
    public void The_trader_arrives_as_ACE_sends_a_player_and_carries_its_kit()
    {
        using var rig = new Rig();

        Assert.True(rig.Server.TraderArrives());
        rig.Run(0.5);

        Assert.True(rig.Session.State.Objects.TryGet(StandInServer.TraderGuid, out var trader));
        Assert.Equal(StandInTrader.Usable, trader.Weenie.Usable);
        Assert.Equal(StandInTrader.ItemsCapacity, trader.Weenie.ItemsCapacity);
        Assert.Equal(StandInTrader.ContainersCapacity, trader.Weenie.ContainersCapacity);
        Assert.NotEqual(0u, trader.DescriptionFlags & WorldObjectTable.PlayerFlag);
        Assert.True(rig.Session.State.Objects.TryGet(StandInServer.TraderKitGuid, out var kit));
        Assert.Equal(StandInServer.TraderGuid, kit.ContainerId);
    }

    [Fact]
    public void Open_add_and_both_accepts_complete_the_trade_as_ACE_s_finalize()
    {
        using var rig = new Rig();
        var wand = rig.Spawn(Sword);
        rig.Open();
        Assert.True(rig.Trade.IsOpen);
        Assert.True(rig.Trade.IsInitiator);

        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Finish(rig.Session.Actions.AddToTrade(wand, 0, ActionSource.Host)).Outcome!.Value.Kind);
        rig.Server.TraderOffers();
        rig.Run(0.5);
        Assert.Equal([StandInServer.TraderKitGuid], rig.Trade.Theirs);

        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Finish(rig.Session.Actions.AcceptTrade(ActionSource.Host)).Outcome!.Value.Kind);
        rig.Server.TraderAccepts();
        rig.Run(1.5);

        Assert.True(rig.Session.State.Self.Inventory.Contains(StandInServer.TraderKitGuid));
        Assert.False(rig.Session.State.Objects.TryGet(wand, out _));
        Assert.Empty(rig.Trade.Mine);
        Assert.Empty(rig.Trade.Theirs);
        Assert.True(rig.Trade.IsOpen);
        var chat = Enumerable.Range(0, rig.Session.State.Chat.Count).Select(i => rig.Session.State.Chat[i]).ToList();
        Assert.Contains(chat, l => l.Kind == ChatKind.WeenieError && l.ChatType == TradeState.TradeCompleteError);
        Assert.Contains(chat, l => l.Text == StandInWorld.BeingTradedLine);
    }

    [Fact]
    public void A_close_during_the_finalize_is_ignored_as_ACE_ignores_it_and_the_trade_stays_open()
    {
        using var rig = new Rig();
        var wand = rig.Spawn(Sword);
        rig.Open();
        rig.Finish(rig.Session.Actions.AddToTrade(wand, 0, ActionSource.Host));
        rig.Server.TraderOffers();
        rig.Run(0.7);
        rig.Finish(rig.Session.Actions.AcceptTrade(ActionSource.Host));
        rig.Server.TraderAccepts();
        var close = rig.Session.Actions.CloseTrade(ActionSource.Host); // answered right after the trader's accept, inside the finalize's 0.5 s
        var transfer = false;
        for (var i = 0; i < 20 && !transfer; i++)
        {
            rig.Run(0.1);
            transfer = rig.World.TradeTransferInProgress; // HandleActionAcceptTrade's finalize (Player_Trade.cs 226)
        }

        Assert.True(transfer);
        rig.Run(1.5);

        Assert.False(rig.World.TradeTransferInProgress);
        Assert.True(rig.Trade.IsOpen); // HandleActionCloseTradeNegotiations returned (Player_Trade.cs 104)
        Assert.False(close.IsCompleted);
        Assert.True(rig.Session.State.Self.Inventory.Contains(StandInServer.TraderKitGuid));
    }

    [Fact]
    public void Reset_empties_both_lists_and_close_ends_the_trade_with_retail_s_line()
    {
        using var rig = new Rig();
        var item = rig.Spawn(Sword);
        rig.Open();
        rig.Finish(rig.Session.Actions.AddToTrade(item, 0, ActionSource.Host));

        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Finish(rig.Session.Actions.ResetTrade(ActionSource.Host)).Outcome!.Value.Kind);
        Assert.Empty(rig.Trade.Mine);

        Assert.Equal(ActionOutcomeKind.Confirmed, rig.Finish(rig.Session.Actions.CloseTrade(ActionSource.Host)).Outcome!.Value.Kind);
        Assert.False(rig.Trade.IsOpen);
        Assert.False(rig.World.TradeOpen);
    }

    [Fact]
    public void A_change_away_from_peace_closes_the_trade_as_ACE()
    {
        using var rig = new Rig();
        rig.Open();

        rig.Finish(rig.Session.Actions.SetCombatMode(CombatMode.Melee, ActionSource.Host));
        rig.Run(1.0);

        Assert.False(rig.Trade.IsOpen);
        Assert.Equal(Lifestone.Net.Messages.EndTradeReasons.EnteredCombat, rig.Trade.LastCloseReason);
    }

    [Fact]
    public void The_trader_s_request_opens_a_trade_unless_the_player_ignores_trade_requests()
    {
        using var rig = new Rig();
        Assert.True(rig.Server.TraderArrives());
        rig.Run(0.5);

        var words = rig.Session.State.Self.Qualities.CharacterOptions1;
        rig.Finish(rig.Session.Actions.SetCharacterOptions(words | TradeState.IgnoreTradeRequestsOption, rig.Session.State.Self.Qualities.CharacterOptions2, ActionSource.Host));
        rig.Server.TraderRequestsTrade();
        rig.Run(1.0);
        Assert.False(rig.Trade.IsOpen);

        rig.Finish(rig.Session.Actions.SetCharacterOptions(words & ~TradeState.IgnoreTradeRequestsOption, rig.Session.State.Self.Qualities.CharacterOptions2, ActionSource.Host));
        rig.Server.TraderRequestsTrade();
        rig.Run(1.0);
        Assert.True(rig.Trade.IsOpen);
        Assert.False(rig.Trade.IsInitiator);
        Assert.Equal(StandInServer.TraderGuid, rig.Trade.Partner);
    }

    [Fact]
    public void Open_for_anyone_but_the_trader_gets_no_answer()
    {
        using var rig = new Rig();
        Assert.True(rig.Server.TraderArrives());
        rig.Run(0.5);

        var open = rig.Session.Actions.OpenTrade(0x500000FF, ActionSource.Host);
        rig.Run(2.0);

        Assert.False(open.IsCompleted);
        Assert.False(rig.Trade.IsOpen);
    }
}

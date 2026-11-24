using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.State;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The trade model the reducer keeps (<see cref="TradeState"/>), event by event as ACE sends them (<c>Player_Trade.cs</c>) and as retail's
/// <c>ClientTradeSystem::Handle_Trade__Recv_*</c> and <c>gmSecureTradeUI</c> apply them.
/// </summary>
public sealed class TradeStateTests
{
    internal const uint Player = WorldActionRig.Player;
    internal const uint Partner = 0x50000077;
    internal const uint Wand = 0x80000301;
    internal const uint Gem = 0x80000302;
    internal const uint Kit = 0x80000401;
    internal const uint Ring = 0x80000402;

    internal static GameEventHeader Header(uint type) => new(Player, 9, type);

    /// <summary>A rig in the world holding <see cref="Wand"/> and <see cref="Gem"/> in the main pack.</summary>
    internal static WorldActionRig Holding()
    {
        var r = new WorldActionRig();
        r.Describe(pack: [new ContentDesc(Wand, 0), new ContentDesc(Gem, 0)]);
        r.Item(Wand, Player);
        r.Item(Gem, Player);
        return r;
    }

    internal static void Register(WorldActionRig r, uint initiator = Player, uint partner = Partner) =>
        r.H.R.Reducer.OnRegisterTrade(r.H.R.Context, Header(GameEventTypes.RegisterTrade), new RegisterTradeEvent(initiator, partner, 0));

    internal static void Add(WorldActionRig r, uint item, uint side, uint slot = 0) =>
        r.H.R.Reducer.OnAddToTrade(r.H.R.Context, Header(GameEventTypes.AddToTrade), new AddToTradeEvent(item, side, slot));

    internal static void Accept(WorldActionRig r, uint source) =>
        r.H.R.Reducer.OnAcceptTrade(r.H.R.Context, Header(GameEventTypes.AcceptTrade), new TradeSourceEvent(source));

    internal static void Decline(WorldActionRig r, uint source) =>
        r.H.R.Reducer.OnDeclineTrade(r.H.R.Context, Header(GameEventTypes.DeclineTrade), new TradeSourceEvent(source));

    internal static void Reset(WorldActionRig r, uint source) =>
        r.H.R.Reducer.OnResetTrade(r.H.R.Context, Header(GameEventTypes.ResetTrade), new TradeSourceEvent(source));

    internal static void Close(WorldActionRig r, uint reason = EndTradeReasons.Normal) =>
        r.H.R.Reducer.OnCloseTrade(r.H.R.Context, Header(GameEventTypes.CloseTrade), new CloseTradeEvent(reason));

    internal static void Failure(WorldActionRig r, uint item, uint reason) =>
        r.H.R.Reducer.OnTradeFailure(r.H.R.Context, Header(GameEventTypes.TradeFailure), new TradeFailureEvent(item, reason));

    [Fact]
    public void A_register_opens_the_trade_with_ACE_s_fields()
    {
        var r = Holding();

        Register(r);

        var trade = r.H.State.Trade;
        Assert.True(trade.IsOpen);
        Assert.Equal((Partner, Player, true, TradeState.RegisteredStatus), (trade.Partner, trade.Initiator, trade.IsInitiator, trade.Status));
        Assert.Single(r.H.R.Of<TradeRegistered>(), e => e.Partner == Partner);
    }

    [Fact]
    public void The_partner_s_register_names_the_initiator_twice_and_the_player_is_not_the_initiator()
    {
        var r = Holding();

        Register(r, Partner, Partner); // ACE's non-initiator branch: RegisterTrade(initiator, initiator)

        Assert.False(r.H.State.Trade.IsInitiator);
        Assert.Equal(Partner, r.H.State.Trade.Partner);
    }

    [Fact]
    public void A_register_with_partner_zero_is_ignored()
    {
        var r = Holding();

        Register(r, partner: 0);

        Assert.False(r.H.State.Trade.IsOpen);
    }

    [Fact]
    public void Adds_insert_at_the_slot_so_ACE_s_slot_zero_puts_the_newest_first()
    {
        var r = Holding();
        Register(r);

        Add(r, Wand, TradeSides.Self);
        Add(r, Gem, TradeSides.Self);
        Add(r, Kit, TradeSides.Partner, 9); // a slot past the end lands at the end

        Assert.Equal([Gem, Wand], r.H.State.Trade.Mine);
        Assert.Equal([Kit], r.H.State.Trade.Theirs);
    }

    [Fact]
    public void A_duplicate_or_an_item_of_the_other_list_is_refused()
    {
        var r = Holding();
        Register(r);
        Add(r, Wand, TradeSides.Self);

        Add(r, Wand, TradeSides.Self);
        Add(r, Wand, TradeSides.Partner);

        Assert.Equal([Wand], r.H.State.Trade.Mine);
        Assert.Empty(r.H.State.Trade.Theirs);
    }

    [Fact]
    public void Accept_and_decline_set_the_flags_by_source_and_an_add_clears_both()
    {
        var r = Holding();
        Register(r);
        Add(r, Wand, TradeSides.Self);
        var trade = r.H.State.Trade;

        Accept(r, Partner);
        Accept(r, Player);
        Assert.Equal((true, true, 1L), (trade.IAccepted, trade.PartnerAccepted, trade.SelfAccepts));

        Accept(r, 0);
        Assert.False(trade.IAccepted);
        Assert.True(trade.PartnerAccepted);

        Decline(r, Partner);
        Assert.False(trade.PartnerAccepted);
        Assert.Equal(0, trade.SelfDeclines);

        Accept(r, Player);
        Accept(r, Partner);
        Add(r, Gem, TradeSides.Self);
        Assert.False(trade.IAccepted);
        Assert.False(trade.PartnerAccepted);
    }

    [Fact]
    public void Reset_flushes_both_lists_and_dooms_the_partner_s_items_and_the_partner_add_restores()
    {
        var r = Holding();
        Register(r);
        r.Item(Kit, Partner);
        r.Item(Ring, Partner);
        Add(r, Kit, TradeSides.Partner);
        Add(r, Wand, TradeSides.Self);
        Assert.False(r.H.R.Reducer.Cull.IsDoomed(Kit));

        Reset(r, Player);

        var trade = r.H.State.Trade;
        Assert.True(trade.IsOpen);
        Assert.Empty(trade.Mine);
        Assert.Empty(trade.Theirs);
        Assert.Equal((1L, Player), (trade.Resets, trade.LastResetSource));
        Assert.True(r.H.R.Reducer.Cull.IsDoomed(Kit));
        Assert.False(r.H.R.Reducer.Cull.IsDoomed(Wand));

        Add(r, Kit, TradeSides.Partner);
        Assert.False(r.H.R.Reducer.Cull.IsDoomed(Kit));
    }

    [Fact]
    public void Clear_acceptance_flushes_the_lists_too_one_model()
    {
        var r = Holding();
        Register(r);
        Add(r, Wand, TradeSides.Self);
        Accept(r, Player);

        r.H.R.Reducer.OnClearTradeAcceptance(r.H.R.Context, Header(GameEventTypes.ClearTradeAcceptance));

        Assert.Empty(r.H.State.Trade.Mine);
        Assert.False(r.H.State.Trade.IAccepted);
        Assert.True(r.H.State.Trade.IsOpen);
        Assert.Single(r.H.R.Of<TradeAcceptanceCleared>());
    }

    [Fact]
    public void A_failure_drops_the_item_and_records_the_reason()
    {
        var r = Holding();
        Register(r);
        Add(r, Wand, TradeSides.Self);

        Failure(r, Wand, 0x0426);

        Assert.Empty(r.H.State.Trade.Mine);
        Assert.Equal((Wand, 0x0426u), r.H.State.Trade.LastFailure);
    }

    [Fact]
    public void A_close_adds_retail_s_line_in_the_spew_type_and_closes()
    {
        var r = Holding();
        Register(r);
        r.Item(Kit, Partner);
        Add(r, Kit, TradeSides.Partner);

        Close(r);

        var trade = r.H.State.Trade;
        Assert.False(trade.IsOpen);
        Assert.Equal((0u, EndTradeReasons.Normal, 1L), (trade.Partner, trade.LastCloseReason, trade.Closes));
        var line = r.H.State.Chat[r.H.State.Chat.Count - 1];
        Assert.Equal((ChatKind.Notice, GameStateReducer.TradeSpewChatType, GameStateReducer.TradeCancelledLine), (line.Kind, line.ChatType, line.Text));
        Assert.True(r.H.R.Reducer.Cull.IsDoomed(Kit));
        Assert.Single(r.H.R.Of<TradeClosed>(), e => e.Partner == Partner && e.Reason == EndTradeReasons.Normal);
    }

    [Fact]
    public void A_removed_partner_item_is_doomed()
    {
        var r = Holding();
        Register(r);
        r.Item(Kit, Partner);
        Add(r, Kit, TradeSides.Partner);

        r.H.R.Reducer.OnRemoveFromTrade(r.H.R.Context, Header(GameEventTypes.RemoveFromTrade), new RemoveFromTradeEvent(Kit, TradeSides.Partner));

        Assert.Empty(r.H.State.Trade.Theirs);
        Assert.True(r.H.R.Reducer.Cull.IsDoomed(Kit));
        Assert.Single(r.H.R.Of<TradeItemRemoved>());
    }

    [Fact]
    public void A_flush_dooms_a_partner_container_s_contents_and_keeps_only_items_in_a_hand_slot()
    {
        var r = Holding();
        Register(r);
        const uint Pack = 0x80000403, InPack = 0x80000404, Sword = 0x80000405, Armour = 0x80000406;
        r.Item(Pack, Partner);
        r.Item(InPack, Pack);
        Wielded(r, Sword, 0x00100000); // MeleeWeapon: a hand slot
        Wielded(r, Armour, 0x00000002); // ChestWear: not a hand slot
        Add(r, Pack, TradeSides.Partner);
        Add(r, Sword, TradeSides.Partner);
        Add(r, Armour, TradeSides.Partner);
        Assert.False(r.H.R.Reducer.Cull.IsDoomed(InPack));

        Reset(r, Partner);

        // gmSecureTradeUI::FlushTradeLists (11.6096 0x004CA6B0): AddContentsToDestructionQueue unless the location has a bit of 0x3F00000.
        Assert.True(r.H.R.Reducer.Cull.IsDoomed(Pack));
        Assert.True(r.H.R.Reducer.Cull.IsDoomed(InPack));
        Assert.False(r.H.R.Reducer.Cull.IsDoomed(Sword));
        Assert.True(r.H.R.Reducer.Cull.IsDoomed(Armour));
    }

    private static void Wielded(WorldActionRig r, uint guid, uint location)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "Worn");
        r.H.R.Reducer.OnCreateObject(
            r.H.R.Context,
            basis with { Weenie = basis.Weenie with { Header = WeenieHeaderFlags.Wielder | WeenieHeaderFlags.CurrentlyWieldedLocation, WielderId = Partner, CurrentlyWieldedLocation = location } },
            isUpdate: false);
    }

    [Fact]
    public void Items_received_in_a_finalize_are_held_before_the_reset_and_are_not_doomed()
    {
        var r = Holding();
        Register(r);
        r.Item(Kit, Partner);
        Add(r, Kit, TradeSides.Partner);
        Add(r, Wand, TradeSides.Self);
        Accept(r, Player);
        Accept(r, Partner);

        // ACE's finalize (Player_Trade.cs 257-279): the partner's item arrives in the player's pack (CreateObject, 0022), then ResetTrade.
        r.H.R.Reducer.OnInventoryPutObjInContainer(r.H.R.Context, Header(GameEventTypes.InventoryPutObjInContainer), new InventoryPutObjInContainerEvent(Kit, Player, 0, 0));
        Reset(r, Player);

        Assert.True(r.H.State.Self.Inventory.Contains(Kit));
        Assert.False(r.H.R.Reducer.Cull.IsDoomed(Kit));
    }

    [Fact]
    public void A_listed_partner_item_in_an_unknown_side_pack_is_kept()
    {
        var r = Holding();
        Register(r);
        const uint UnknownPack = 0x80000499;
        r.Item(Ring, UnknownPack);
        r.H.R.Reducer.Cull.Doom(Ring, r.H.R.Clock.Now);

        Add(r, Ring, TradeSides.Partner);

        Assert.False(r.H.R.Reducer.Cull.IsDoomed(Ring));
    }

    [Fact]
    public void A_move_into_the_trade_partner_s_container_is_not_doomed()
    {
        var r = Holding();
        Register(r);

        r.H.R.Reducer.OnInventoryPutObjInContainer(r.H.R.Context, Header(GameEventTypes.InventoryPutObjInContainer), new InventoryPutObjInContainerEvent(Gem, Partner, 0, 0));

        Assert.False(r.H.R.Reducer.Cull.IsDoomed(Gem));
    }

    [Fact]
    public void Leaving_the_world_closes_the_trade_and_clears_the_trade_states()
    {
        var r = Holding();
        Register(r);
        r.Api.SetTradeState(Wand, 1);
        r.Tick();
        Assert.True(r.H.State.TradeStates.IsTrading(Wand));

        r.H.R.Reducer.OnCharacterLogOff(r.H.R.Context);

        Assert.False(r.H.State.Trade.IsOpen);
        Assert.False(r.H.State.TradeStates.IsTrading(Wand));
        Assert.Single(r.H.R.Of<TradeClosed>(), e => e.Reason == 0 && e.Partner == Partner);
    }

    [Fact]
    public void The_trade_state_is_a_local_action_and_a_deleted_object_loses_it()
    {
        var r = Holding();

        var set = r.Api.SetTradeState(Gem, 1);
        r.Tick();

        Assert.Equal(ActionOutcomeKind.Local, set.Outcome!.Value.Kind);
        Assert.DoesNotContain(r.H.Net.Sends, s => s.Kind is FakeSendKind.AddToTrade);
        Assert.Equal(1, r.H.State.TradeStates.Get(Gem));
        Assert.Single(r.H.R.Of<TradeStateChanged>(), e => e.Item == Gem && e.State == 1);

        r.H.R.Reducer.OnDeleteObject(r.H.R.Context, new DeleteObjectMsg(Gem, 1));
        Assert.Equal(0, r.H.State.TradeStates.Get(Gem));
    }
}

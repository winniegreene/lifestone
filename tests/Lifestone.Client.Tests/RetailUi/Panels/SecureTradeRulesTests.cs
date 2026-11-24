using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The secure trade window's pure rules (<see cref="SecureTradeRules"/>): the trade button's state table (<c>UpdateTradeButtonState</c> 0x004CA2F0), the use rule that opens a trade
/// (<c>DetermineUseResult</c> 0x00589290, with ACE's player fields), what a drop may add (<c>DragItemAcceptable</c>, <c>AcceptDragObject</c>, <c>AddItem</c>'s contents rule) and the range verdict.
/// </summary>
public sealed class SecureTradeRulesTests
{
    private const uint Player = WorldActionRig.Player;
    private const uint Other = 0x50000077;
    private const uint Pack = 0x80000010;
    private const uint Gem = 0x80000301;
    private const uint Coin = 0x80000302;

    [Theory]
    [InlineData(UiStateIds.Normal, 0, UiStateIds.Ghosted)]
    [InlineData(UiStateIds.Highlight, 0, UiStateIds.Ghosted)]
    [InlineData(UiStateIds.Ghosted, 0, UiStateIds.Ghosted)]
    [InlineData(UiStateIds.Ghosted, 1, UiStateIds.Normal)]
    [InlineData(UiStateIds.Normal, 2, UiStateIds.Normal)]
    [InlineData(UiStateIds.Highlight, 1, UiStateIds.Highlight)]
    public void The_trade_button_follows_retail_s_state_table(uint now, int cells, uint next) =>
        Assert.Equal(next, SecureTradeRules.NextButtonState(now, cells));

    [Fact]
    public void The_button_and_the_light_read_the_acceptances()
    {
        Assert.Equal(UiStateIds.Highlight, SecureTradeRules.ButtonStateFor(accepted: true, cells: 1));
        Assert.Equal(UiStateIds.Normal, SecureTradeRules.ButtonStateFor(accepted: false, cells: 1));
        Assert.Equal(UiStateIds.Ghosted, SecureTradeRules.ButtonStateFor(accepted: true, cells: 0));
        Assert.Equal(UiStateIds.Highlight, SecureTradeRules.LightStateFor(true));
        Assert.Equal(UiStateIds.Ghosted, SecureTradeRules.LightStateFor(false));
    }

    private static void Person(WorldActionRig r, uint guid, uint? usable, byte? items = 102, byte? containers = 7, uint flags = WorldObjectTable.PlayerFlag, uint? container = null)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), container is null ? ReducerHarness.Position(0x860201AD, 12, 20) : null, name: "Someone");
        var header = WeenieHeaderFlags.None;
        header |= usable is null ? WeenieHeaderFlags.None : WeenieHeaderFlags.Usable;
        header |= items is null ? WeenieHeaderFlags.None : WeenieHeaderFlags.ItemsCapacity;
        header |= containers is null ? WeenieHeaderFlags.None : WeenieHeaderFlags.ContainersCapacity;
        header |= container is null ? WeenieHeaderFlags.None : WeenieHeaderFlags.Container;
        r.H.R.Reducer.OnCreateObject(
            r.H.R.Context,
            basis with { Weenie = basis.Weenie with { Header = header, Usable = usable, ItemsCapacity = items, ContainersCapacity = containers, ObjectDescriptionFlags = flags, ContainerId = container } },
            isUpdate: false);
    }

    [Fact]
    public void A_player_as_ACE_sends_one_opens_a_trade_and_the_rest_do_not()
    {
        var r = new WorldActionRig();
        Person(r, Other, usable: 1); // ACE's player: Usable 1 (bit 0 set), ItemsCapacity 102, ContainersCapacity 7, BF_PLAYER
        Person(r, Other + 1, usable: null); // no Usable: useable in retail, an ordinary Use
        Person(r, Other + 2, usable: 1, flags: 0); // not a player
        Person(r, Other + 3, usable: 1, items: null, containers: null); // no capacity
        Person(r, Other + 4, usable: 0x20); // bit 0 clear: useable

        var state = r.H.State;
        Assert.True(SecureTradeRules.OpensTrade(state, Other));
        Assert.False(SecureTradeRules.OpensTrade(state, Other + 1));
        Assert.False(SecureTradeRules.OpensTrade(state, Other + 2));
        Assert.False(SecureTradeRules.OpensTrade(state, Other + 3));
        Assert.False(SecureTradeRules.OpensTrade(state, Other + 4));
        Assert.False(SecureTradeRules.OpensTrade(state, Player));
        Assert.False(SecureTradeRules.OpensTrade(state, 0x5000FFFF));
    }

    [Fact]
    public void A_player_held_in_a_container_does_not_open_a_trade()
    {
        var r = new WorldActionRig();
        Person(r, Other, usable: 1, container: Pack);

        Assert.False(SecureTradeRules.OpensTrade(r.H.State, Other));
    }

    [Fact]
    public void Peace_is_combat_mode_one_and_an_unsent_mode_is_left_to_the_server()
    {
        var r = new WorldActionRig();
        Assert.True(SecureTradeRules.InPeace(r.H.State));
        r.CombatModeIs(CombatModes.Magic);
        Assert.False(SecureTradeRules.InPeace(r.H.State));
        r.CombatModeIs(CombatModes.NonCombat);
        Assert.True(SecureTradeRules.InPeace(r.H.State));
    }

    private static WorldActionRig Packed()
    {
        var r = new WorldActionRig();
        r.Describe(pack: [new ContentDesc(Gem, 0), new ContentDesc(Coin, 0), new ContentDesc(Pack, 1)]);
        r.Item(Gem, Player);
        var coin = ReducerHarness.Create(Coin, ReducerHarness.Stamps(), null, name: "Pyreal");
        r.H.R.Reducer.OnCreateObject(r.H.R.Context, coin with { Weenie = coin.Weenie with { Header = WeenieHeaderFlags.Container | WeenieHeaderFlags.StackSize, ContainerId = Player, StackSize = 50 } }, isUpdate: false);
        r.Item(Pack, Player);
        return r;
    }

    [Fact]
    public void Acceptable_wants_a_known_carried_item_not_listed()
    {
        var r = Packed();
        TradeStateTests.Register(r);
        var state = r.H.State;

        Assert.Equal(TradeDropVerdict.Ok, SecureTradeRules.Acceptable(state, Gem));
        Assert.Equal(TradeDropVerdict.Missing, SecureTradeRules.Acceptable(state, 0x80009999));
        r.Item(0x80000400, Other);
        Assert.Equal(TradeDropVerdict.NotCarried, SecureTradeRules.Acceptable(state, 0x80000400));
        TradeStateTests.Add(r, Gem, TradeSides.Self);
        Assert.Equal(TradeDropVerdict.AlreadyListed, SecureTradeRules.Acceptable(state, Gem));
    }

    [Fact]
    public void A_partial_split_amount_splits_first_and_a_whole_stack_or_none_adds_whole()
    {
        var r = Packed();
        TradeStateTests.Register(r);
        var state = r.H.State;

        Assert.Equal(TradeDropPlan.SplitFirst, SecureTradeRules.Plan(state, Coin, 10));
        Assert.Equal(TradeDropPlan.AddWhole, SecureTradeRules.Plan(state, Coin, 50));
        Assert.Equal(TradeDropPlan.AddWhole, SecureTradeRules.Plan(state, Coin, null));
        Assert.Equal(TradeDropPlan.Refuse, SecureTradeRules.Plan(state, 0x80009999, null));
    }

    [Fact]
    public void A_plain_item_adds_itself_a_pack_its_items_and_an_empty_pack_itself()
    {
        var r = Packed();
        TradeStateTests.Register(r);
        var state = r.H.State;
        Assert.Equal([Gem], SecureTradeRules.ItemsToAdd(state, Gem));
        Assert.Equal([Pack], SecureTradeRules.ItemsToAdd(state, Pack)); // an empty pack trades itself
        Assert.False(SecureTradeRules.HoldsItems(state, Pack));

        const uint Ring = 0x80000303, Amulet = 0x80000304;
        r.Item(Ring, Pack);
        r.Item(Amulet, Pack);
        r.H.R.Reducer.OnInventoryPutObjInContainer(r.H.R.Context, TradeStateTests.Header(GameEventTypes.InventoryPutObjInContainer), new InventoryPutObjInContainerEvent(Ring, Pack, 0, 0));
        r.H.R.Reducer.OnInventoryPutObjInContainer(r.H.R.Context, TradeStateTests.Header(GameEventTypes.InventoryPutObjInContainer), new InventoryPutObjInContainerEvent(Amulet, Pack, 1, 0));

        Assert.True(SecureTradeRules.HoldsItems(state, Pack));
        Assert.Equal([Ring, Amulet], SecureTradeRules.ItemsToAdd(state, Pack)); // "Trading contents of": the items, not the pack
        TradeStateTests.Add(r, Ring, TradeSides.Self);
        Assert.Equal([Amulet], SecureTradeRules.ItemsToAdd(state, Pack));
    }

    [Fact]
    public void A_drop_on_a_player_trades_only_with_the_drag_on_player_option_on()
    {
        var r = new WorldActionRig();
        r.Describe(); // the option words are built from the player description
        Person(r, Other, usable: 1);
        Person(r, Other + 2, usable: 1, flags: 0);
        Assert.False(SecureTradeRules.DropTrades(r.H.State, Other)); // the option is off by default

        r.Api.SetCharacterOptions(r.H.State.Self.Qualities.CharacterOptions1 | SecureTradeRules.DragOnPlayerTradesOption, r.H.State.Self.Qualities.CharacterOptions2);
        r.Tick();

        Assert.True(SecureTradeRules.DropTrades(r.H.State, Other));
        Assert.False(SecureTradeRules.DropTrades(r.H.State, Other + 2)); // not a player: retail's give branch (GamePlaceRules.WorldDrop's Give)
        Assert.False(SecureTradeRules.DropTrades(r.H.State, Player));
    }

    [Theory]
    [InlineData(4.9f, true, false)]
    [InlineData(5.0f, true, false)]
    [InlineData(5.1f, true, true)]
    [InlineData(null, true, false)]
    [InlineData(null, false, true)]
    public void The_range_closes_beyond_five_metres_or_for_a_partner_gone(float? distance, bool known, bool closes) =>
        Assert.Equal(closes, SecureTradeRules.ShouldClose(distance, known));
}

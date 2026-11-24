using System.Collections.Immutable;
using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The secure trade window (<c>gmSecureTradeUI</c> 0x10000012, window 0x1000005F in <c>gmFloatyEnvPanelUI</c>) over the real gameplay layout and the reducer: the trade events handed to the session's inbound handler open,
/// fill and close it; its parts are the layout's; a pack item dragged onto the player's list is offered at slot 0 with its trade state set; the trade button accepts and declines; Clear All resets; the close and the range watch
/// close the negotiations. The rig has no server, so every send is refused at once (the handles' kinds and sources are judged). With <c>LIFESTONE_UI_FRAMES</c> set, review frames are written (<see cref="UiReviewFrames"/>).
/// </summary>
public sealed class GameSecureTradePanelTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint Player = 0x50000001;
    private const uint Partner = 0x50000077;
    private const uint Cell = 0x860201AD;
    private const uint Gem = 0x80000301;
    private const uint Kit = 0x80000206;
    private const uint Offered = 0x80000401;
    private const uint InventoryButton = 0x100001B1;
    private const uint EnvPanelId = 0x100005FD;

    private sealed class Game(LoginRig rig, GamePlayScreen screen, IInboundMessageHandler handler) : IDisposable
    {
        private uint _event = 900;

        public LoginRig Rig => rig;

        public GamePlayScreen Screen => screen;

        public InboundContext Context => new(0, MessageQueue.SmartBox, 0);

        public IInboundMessageHandler Handler => handler;

        public GameSecureTradePanel Window => Assert.IsType<GameSecureTradePanel>(screen.Root!.GetChildRecursive(GameSecureTradePanel.WindowId));

        public UiElement Env => screen.Root!.GetChildRecursive(EnvPanelId)!;

        public GameInventoryPage Page => Assert.Single(screen.PanelControllers!.ControllersOf(7).OfType<GameInventoryPage>());

        public TradeState Trade => rig.Session.State.Trade;

        public GameEventHeader Header(uint type) => new(Player, ++_event, type);

        public void Register(uint initiator = Player) => handler.OnRegisterTrade(Context, Header(GameEventTypes.RegisterTrade), new RegisterTradeEvent(initiator, Partner, 0));

        public void Add(uint item, uint side) => handler.OnAddToTrade(Context, Header(GameEventTypes.AddToTrade), new AddToTradeEvent(item, side, 0));

        public void Accept(uint source) => handler.OnAcceptTrade(Context, Header(GameEventTypes.AcceptTrade), new TradeSourceEvent(source));

        public void Close() => handler.OnCloseTrade(Context, Header(GameEventTypes.CloseTrade), new CloseTradeEvent(EndTradeReasons.Normal));

        public void Frames(int n)
        {
            for (var i = 0; i < n; i++)
            {
                rig.Frame();
            }
        }

        public void OpenInventory()
        {
            Assert.True(rig.Click(Assert.IsAssignableFrom<UiButton>(screen.Root!.GetChildRecursive(InventoryButton))));
            Frames(14);
            Assert.Equal(7u, screen.PanelHost!.CurrentPanel);
        }

        public void DragTo(UiElement source, UiElement target)
        {
            var input = rig.Manager.Input;
            var from = Center(source);
            input.MouseMove(from.X, from.Y);
            input.MouseButton(UiMouseButton.Left, down: true);
            input.MouseMove(from.X + 3, from.Y);
            input.MouseMove(from.X + 10, from.Y + 2);
            var to = Center(target);
            input.MouseMove(to.X, to.Y);
            input.MouseButton(UiMouseButton.Left, down: false);
            Frames(1);
        }

        public UiButton Button(uint id) => Assert.IsAssignableFrom<UiButton>(Window.GetChildRecursive(id));

        public void Dispose() => rig.Dispose();

        private static (int X, int Y) Center(UiElement element)
        {
            var box = element.ScreenBox;
            return ((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        }
    }

    private static CreateObjectMsg Item(uint guid, uint container, string name, uint icon, uint wcid)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
        return basis with { Weenie = basis.Weenie with { Header = WeenieHeaderFlags.Container, WeenieClassId = wcid, IconId = icon, ItemType = 0x80, ContainerId = container } };
    }

    /// <summary>The player with a gem and a kit in the main pack, and a partner standing 1 m away as ACE sends a player (Usable 1, ItemsCapacity 102, ContainersCapacity 7, BF_PLAYER).</summary>
    private Game Enter(UiRetailGlitches glitches = UiRetailGlitches.None, uint options1 = 0)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        var g = new Game(rig, screen, handler!);
        handler!.OnPlayerCreate(g.Context, new PlayerCreateMsg(Player));
        handler.OnCreateObject(g.Context, ReducerHarness.WithPlayerCapacity(ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(Cell), state: PhysicsState.Hidden | PhysicsState.Gravity, name: "Tester")), isUpdate: false);
        CreateObjectMsg[] pack =
        [
            Item(Gem, Player, "Gem", 0x060011D0, 2413),
            Item(Kit, Player, "Handy Healing Kit", 0x060011D0, 628),
        ];
        foreach (var o in pack)
        {
            handler.OnCreateObject(g.Context, o, isUpdate: false);
        }

        handler.OnPlayerDescription(
            g.Context,
            new GameEventHeader(Player, 1, 0x0013),
            new PlayerDescriptionMsg
            {
                IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerInventory.EncumbranceProperty, 100),
                Attributes = [new AttributeDesc(1, 0, 100, 0)],
                Inventory = [.. pack.Select(static o => new ContentDesc(o.Guid, 0))],
                Options1 = options1,
            });
        var partner = ReducerHarness.Create(Partner, ReducerHarness.Stamps(), ReducerHarness.Position(Cell, 11, 20), name: "Trader");
        handler.OnCreateObject(
            g.Context,
            partner with
            {
                Weenie = partner.Weenie with
                {
                    Header = WeenieHeaderFlags.Usable | WeenieHeaderFlags.ItemsCapacity | WeenieHeaderFlags.ContainersCapacity,
                    Usable = StandInTrader.Usable,
                    ItemsCapacity = StandInTrader.ItemsCapacity,
                    ContainersCapacity = StandInTrader.ContainersCapacity,
                    ObjectDescriptionFlags = WorldObjectTable.PlayerFlag,
                    ItemType = 0x10,
                },
            },
            isUpdate: false);
        g.Frames(2);
        return g;
    }

    private static uint[] Shown(UiItemList list) => [.. Enumerable.Range(0, list.CellCount).Select(list.CellAt).Where(static c => c is { IsEmpty: false }).Select(static c => c!.ItemId)];

    private void SaveFrame(Game g, string name)
    {
        if (UiReviewFrames.Save(g.Rig, fixture, name) is { } frame)
        {
            output.WriteLine($"wrote {frame}");
        }
    }

    [RequiresLocalDatsFact]
    public void The_window_is_the_layout_s_hidden_until_a_trade_registers_and_then_shows_the_partner_with_the_button_and_light_ghosted()
    {
        using var g = Enter();
        var window = g.Window;
        Assert.False(window.Visible);
        Assert.False(g.Env.Visible);

        // The layout's parts (cache/m4/2-2/layout-envpanel.txt lines 103-130): the two lists, the toggle trade button, Clear All, the close, the light.
        Assert.IsAssignableFrom<UiItemList>(window.GetChildRecursive(GameSecureTradePanel.PartnerListId));
        Assert.IsAssignableFrom<UiItemList>(window.GetChildRecursive(GameSecureTradePanel.SelfListId));
        Assert.IsAssignableFrom<UiTextElement>(window.GetChildRecursive(GameSecureTradePanel.PartnerNameId));
        Assert.IsAssignableFrom<UiTextElement>(window.GetChildRecursive(GameSecureTradePanel.SelfTotalId));
        Assert.True(g.Button(GameSecureTradePanel.TradeButtonId).InqProperty(UiPropertyIds.ButtonBooleanButton, out _)); // a toggle (0x0B)
        Assert.NotEmpty(g.Button(GameSecureTradePanel.ClearAllId).Text); // the dat's "Clear All" (table 0x23000001 string 0x01BF42AE)
        Assert.IsAssignableFrom<UiButton>(window.GetChildRecursive(GameSecureTradePanel.CloseButtonId));
        Assert.NotNull(window.GetChildRecursive(GameSecureTradePanel.PartnerLightId));

        g.Register();
        g.Frames(2);
        Assert.True(window.Visible);
        Assert.True(g.Env.Visible);
        Assert.Equal(Partner, window.ShownPartner);
        Assert.Equal("Trader", window.PartnerNameText);
        Assert.Equal(UiStateIds.Ghosted, window.ButtonState);
        Assert.Equal(UiStateIds.Ghosted, window.LightState);
        Assert.DoesNotContain("placeholder", window.SelfTotalText, StringComparison.Ordinal); // ID_SecureTrade_TotalItemsLabel renders from the dats
        Assert.Contains("0", window.SelfTotalText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void The_partner_s_offer_draws_its_cell_and_total_and_the_partner_s_accept_lights_until_an_add_clears_it()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register(Partner);
        g.Handler.OnCreateObject(g.Context, Item(Offered, Partner, "Pyreal", 0x0600229F, 273), isUpdate: false);
        g.Add(Offered, TradeSides.Partner);
        g.Frames(2);

        Assert.Equal([Offered], Shown(window.OtherRow!));
        Assert.Contains("1", window.OtherTotalText, StringComparison.Ordinal);
        Assert.Equal(UiStateIds.Normal, window.ButtonState);

        g.Accept(Partner);
        g.Frames(1);
        Assert.Equal(UiStateIds.Highlight, window.LightState);

        g.Add(Gem, TradeSides.Self);
        g.Frames(1);
        Assert.Equal(UiStateIds.Ghosted, window.LightState);
        Assert.Equal([Gem], Shown(window.SelfRow!));
        Assert.True(g.Rig.Session.State.TradeStates.IsTrading(Gem)); // AddMyItem: an item not shown is listed with trade state 1
        SaveFrame(g, "trade-window-two-sides");
    }

    [RequiresLocalDatsFact]
    public void A_pack_item_dragged_onto_the_player_s_list_is_offered_at_slot_zero_with_its_mark_and_the_refusal_clears_it()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register();
        g.Frames(2);
        g.OpenInventory();
        g.Frames(4);
        window.Parent!.MoveTo(95, 20); // the environment floaty overlaps the inventory page's lower rows (docs/retail-ui.md 23.11): the test moves it up
        g.Frames(2);
        var pack = g.Page.PackList;
        var total = g.Rig.Session.ActionLog.Total;

        g.DragTo(pack.FindItem(Gem)!, window.SelfRow!);

        var add = Assert.IsAssignableFrom<ActionHandle>(window.LastAction);
        Assert.Equal((ActionKind.AddToTrade, ActionSource.Ui), (add.Kind, add.Source));
        Assert.Contains("slot=0", add.Summary, StringComparison.Ordinal);
        Assert.True(g.Rig.Session.ActionLog.Total >= total);

        // The rig has no server: the add is refused, the pending cell goes and the trade state is cleared (RemoveAddedItem).
        g.Frames(20);
        Assert.Equal(ActionOutcomeKind.Refused, add.Outcome?.Kind);
        Assert.Empty(window.PendingAdds);
        Assert.False(g.Rig.Session.State.TradeStates.IsTrading(Gem));
        Assert.False(pack.FindItem(Gem)!.TradeMarkShown);
    }

    [RequiresLocalDatsFact]
    public void A_stack_s_split_is_split_into_the_pack_before_its_offer_and_the_drop_on_the_partner_refuses_a_part_as_retail()
    {
        using var g = Enter();
        const uint Arrows = 0x80000302;
        var arrows = Item(Arrows, Player, "Arrow", 0x060011D0, 300);
        g.Handler.OnCreateObject(g.Context, arrows with { Weenie = arrows.Weenie with { ItemType = 0x100, StackSize = 10, MaxStackSize = 250 } }, isUpdate: false);
        g.Handler.OnInventoryPutObjInContainer(g.Context, g.Header(0x0022), new InventoryPutObjInContainerEvent(Arrows, Player, 0, 0));
        var selection = g.Screen.SelectionUi!;
        var selected = 0u;
        selection.SelectedProvider = () => selected;
        selection.SelectRequester = guid => selected = guid;
        var window = g.Window;
        g.Register();
        g.Frames(2);
        g.OpenInventory();
        g.Frames(4);
        window.Parent!.MoveTo(95, 20); // the environment floaty overlaps the inventory page's lower rows: the test moves it up
        selected = Arrows;
        g.Frames(2);
        Assert.True(selection.Split!.SetAmount(4));

        // gmSecureTradeUI::TradeAnItemForDummies (11.6096 0x004CB940), the world drop on the partner: the selected stack's split below its size is refused, nothing sent.
        var before = window.LastAction;
        Assert.True(window.TradeItemWith(Partner, Arrows));
        Assert.Same(before, window.LastAction);
        Assert.Empty(window.PendingAdds);

        // gmSecureTradeUI::AcceptDragObject (0x004CB630): the drag carries the split (UiDragPayload.Amount), so the stack is split into the pack first.
        g.DragTo(g.Page.PackList.FindItem(Arrows)!, window.SelfRow!);
        var split = Assert.IsAssignableFrom<ActionHandle>(window.LastAction);
        Assert.Equal((ActionKind.SplitToContainer, ActionSource.Ui), (split.Kind, split.Source));
        Assert.Contains("amount=4", split.Summary, StringComparison.Ordinal);
        Assert.Contains($"container=0x{Player:X8}", split.Summary, StringComparison.OrdinalIgnoreCase); // the stack's own container, the main pack (SecureTradeRules.SplitDestination)
    }

    [RequiresLocalDatsFact]
    public void A_drop_on_the_partner_of_a_stack_already_listed_does_nothing_before_the_split_test()
    {
        using var g = Enter();
        const uint Arrows = 0x80000302;
        var arrows = Item(Arrows, Player, "Arrow", 0x060011D0, 300);
        g.Handler.OnCreateObject(g.Context, arrows with { Weenie = arrows.Weenie with { ItemType = 0x100, StackSize = 10, MaxStackSize = 250 } }, isUpdate: false);
        g.Handler.OnInventoryPutObjInContainer(g.Context, g.Header(0x0022), new InventoryPutObjInContainerEvent(Arrows, Player, 0, 0));
        var selection = g.Screen.SelectionUi!;
        var selected = 0u;
        selection.SelectedProvider = () => selected;
        selection.SelectRequester = guid => selected = guid;
        var window = g.Window;
        var spew = g.Screen.Chat!.Spew!;
        g.Register();
        g.Add(Arrows, TradeSides.Self);
        g.Frames(2);
        selected = Arrows;
        g.Frames(2);
        Assert.True(selection.Split!.SetAmount(4));

        // gmSecureTradeUI::TradeAnItemForDummies (11.6096 0x004CB940): ItemList_IsInList(m_pSelfItemsList) returns first, so a listed stack with a split below its size prints nothing.
        var before = window.LastAction;
        Assert.True(window.TradeItemWith(Partner, Arrows));
        g.Frames(1);
        Assert.Same(before, window.LastAction);
        Assert.DoesNotContain(SecureTradeRules.MustSplitLine, spew.Lines);
    }

    [RequiresLocalDatsFact]
    public void A_pending_add_shows_at_the_head_at_once_and_the_inventory_cell_shows_the_trade_mark()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register();
        g.Frames(2);
        g.OpenInventory();
        g.Frames(4);
        g.Add(Kit, TradeSides.Self);
        g.Frames(1);

        Assert.True(window.OfferDrop(Gem));
        Assert.Equal([Gem], window.PendingAdds);
        Assert.Equal([Gem, Kit], Shown(window.SelfRow!)); // retail inserts the dropped cell at position 0
        g.Frames(1);
        var kitCell = g.Page.PackList.FindItem(Kit)!;
        Assert.True(kitCell.HasTradeMark); // the cell template holds 0x10000438
        Assert.True(kitCell.TradeMarkShown);
        Assert.True(window.SelfRow!.CellAt(0)!.TradeMarkShown);
    }

    [RequiresLocalDatsFact]
    public void The_trade_button_accepts_when_toggled_on_and_declines_when_toggled_off_and_follows_the_answers()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register();
        g.Add(Gem, TradeSides.Self);
        g.Frames(2);
        Assert.Equal(UiStateIds.Normal, window.ButtonState);

        Assert.True(g.Rig.Click(g.Button(GameSecureTradePanel.TradeButtonId)));
        g.Frames(1);
        var accept = Assert.IsAssignableFrom<ActionHandle>(window.LastAction);
        Assert.Equal((ActionKind.AcceptTrade, ActionSource.Ui), (accept.Kind, accept.Source));

        g.Accept(Player);
        g.Frames(2);
        Assert.Equal(UiStateIds.Highlight, window.ButtonState);
        SaveFrame(g, "trade-window-accepted");

        Assert.True(g.Rig.Click(g.Button(GameSecureTradePanel.TradeButtonId)));
        g.Frames(1);
        Assert.Equal((ActionKind.DeclineTrade, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source));

        g.Accept(0); // source 0 clears the player's acceptance
        g.Frames(3);
        Assert.Equal(UiStateIds.Normal, window.ButtonState);
    }

    [RequiresLocalDatsFact]
    public void Clear_all_sends_a_reset_and_the_close_button_ends_the_negotiations_and_hides()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register();
        g.Add(Gem, TradeSides.Self);
        g.Frames(2);

        Assert.True(g.Rig.Click(g.Button(GameSecureTradePanel.ClearAllId)));
        g.Frames(1);
        Assert.Equal((ActionKind.ResetTrade, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source));

        Assert.True(g.Rig.Click(g.Button(GameSecureTradePanel.CloseButtonId)));
        Assert.False(window.Visible);
        Assert.Equal((ActionKind.CloseTrade, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source));
        g.Close(); // ACE's answer (HandleActionCloseTradeNegotiations)
        g.Frames(2);
        Assert.False(window.Visible);
        Assert.False(g.Rig.Session.State.TradeStates.IsTrading(Gem)); // the hide's Reset clears the window's own items
    }

    [RequiresLocalDatsFact]
    public void A_hide_whose_close_goes_unanswered_shows_the_open_trade_again()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register();
        g.Frames(2);

        Assert.True(g.Rig.Click(g.Button(GameSecureTradePanel.CloseButtonId)));
        Assert.False(window.Visible);
        g.Frames(2); // the rig has no server: the close is refused at once, and the trade is still open

        Assert.True(g.Trade.IsOpen);
        Assert.True(window.Visible);
        Assert.Equal("Trader", window.PartnerNameText);
    }

    [RequiresLocalDatsFact]
    public void Under_the_retail_flag_a_hide_whose_close_goes_unanswered_stays_hidden_over_the_open_trade()
    {
        using var g = Enter(UiRetailGlitches.TradeHiddenWhileOpen);
        var window = g.Window;
        g.Register();
        g.Frames(2);

        Assert.True(g.Rig.Click(g.Button(GameSecureTradePanel.CloseButtonId)));
        g.Frames(2);
        g.Handler.OnResetTrade(g.Context, g.Header(GameEventTypes.ResetTrade), new TradeSourceEvent(Partner));
        g.Frames(2);

        Assert.True(g.Trade.IsOpen);
        Assert.False(window.Visible);
    }

    [RequiresLocalDatsFact]
    public void The_trade_lists_and_the_salvage_list_are_alias_lists_and_the_pack_is_not()
    {
        using var g = Enter();
        var window = g.Window;
        Assert.True(GameSecureTradePanel.IsAliasList(window.SelfRow)); // 0x10000013 true in the layout (cache/m4/2-2/layout-envpanel.txt line 121)
        Assert.True(GameSecureTradePanel.IsAliasList(window.OtherRow));
        Assert.True(GameSecureTradePanel.IsAliasList(Assert.IsAssignableFrom<UiItemList>(g.Env.GetChildRecursive(0x10000074)))); // the salvage list: 0x10000014 true (line 92)
        g.OpenInventory();
        Assert.False(GameSecureTradePanel.IsAliasList(g.Page.PackList));
    }

    [RequiresLocalDatsFact]
    public void An_item_dropped_twice_before_the_echo_is_offered_once()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register();
        g.Frames(2);

        Assert.True(window.OfferDrop(Gem));
        var first = window.LastAction;
        Assert.False(window.OfferDrop(Gem)); // DragItemAcceptable tests the list's own cells, the pending one included

        Assert.Same(first, window.LastAction);
        Assert.Equal([Gem], window.PendingAdds);
        Assert.Equal([Gem], Shown(window.SelfRow!));
    }

    [RequiresLocalDatsFact]
    public void A_reused_cell_takes_the_trade_mark_of_its_new_object()
    {
        using var g = Enter();
        g.Register();
        g.Add(Kit, TradeSides.Self);
        g.Frames(2);
        g.OpenInventory();
        var cell = g.Page.PackList.FindItem(Gem)!;
        Assert.False(cell.TradeMarkShown);
        Assert.True(g.Rig.Session.State.Objects.TryGet(Kit, out var kit));
        Assert.True(g.Rig.Session.State.Objects.TryGet(Gem, out var gem));

        cell.ShowItem(Kit, GameInventoryPage.IconOf(kit)); // UIItem_Update compares the cell's state with the object's
        Assert.True(cell.TradeMarkShown);
        cell.ShowItem(Gem, GameInventoryPage.IconOf(gem));
        Assert.False(cell.TradeMarkShown);
    }

    [RequiresLocalDatsFact]
    public void An_offered_item_is_not_dropped_in_the_world()
    {
        using var g = Enter();
        g.Register();
        g.Add(Gem, TradeSides.Self);
        g.Frames(2);
        g.OpenInventory();
        var world = g.Screen.PanelControllers!.WorldDrop!;
        var cell = g.Page.PackList.FindItem(Gem)!;

        world.Drop(new UiDragPayload(Gem, cell, g.Page.PackList, Stack: false), null); // ItemHolder::AttemptPlaceIn3D: "You are trading the Gem, it cannot be dropped"

        Assert.Equal(0, world.Drops);
        Assert.Null(world.LastAction);
    }

    [RequiresLocalDatsFact]
    public void A_server_close_hides_the_window_by_default()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register();
        g.Frames(2);
        var sent = window.LastAction;

        g.Close();
        g.Frames(2);

        Assert.False(window.Visible);
        Assert.False(g.Env.Visible);
        Assert.Same(sent, window.LastAction); // nothing sent: the trade is already closed
    }

    [RequiresLocalDatsFact]
    public void Under_the_retail_flag_a_server_close_leaves_the_emptied_nameless_window()
    {
        using var g = Enter(UiRetailGlitches.TradeCloseStaysOpen);
        var window = g.Window;
        g.Register();
        g.Frames(2);
        Assert.Equal("Trader", window.PartnerNameText);

        g.Close();
        g.Frames(2);

        Assert.True(window.Visible);
        Assert.Equal(string.Empty, window.PartnerNameText);
        Assert.Equal(UiStateIds.Ghosted, window.ButtonState);
    }

    [RequiresLocalDatsFact]
    public void The_range_watch_closes_the_trade_when_the_partner_is_gone_and_not_without_bodies()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register();
        g.Frames(90); // 1.5 s: the partner is known but the rig has no bodies, so the watch logs and does not close
        Assert.Equal(0, window.RangeCloses);

        g.Handler.OnDeleteObject(g.Context, new DeleteObjectMsg(Partner, 1));
        g.Frames(90);
        Assert.Equal(1, window.RangeCloses);
        Assert.Equal((ActionKind.CloseTrade, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source));

        g.Frames(180); // 3 s more with the partner still gone: OnObjectRangeExit runs once (CalculateObjectRangeChecks drops the handler)
        Assert.Equal(1, window.RangeCloses);
    }

    [RequiresLocalDatsFact]
    public void Using_a_player_asks_for_a_trade_in_peace_and_not_in_a_combat_mode()
    {
        using var g = Enter();
        var window = g.Window;
        Assert.False(window.UseOpensTrade(Gem)); // an item: an ordinary use

        Assert.True(window.UseOpensTrade(Partner));
        Assert.Equal((ActionKind.OpenTrade, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source));
        var asked = window.LastAction;

        g.Handler.OnPrivateUpdate(g.Context, new PrivateUpdateMsg(PrivateUpdateKind.PropertyInt, 2, CombatModes.Property, CombatModes.Melee, default, default, default));
        Assert.True(window.UseOpensTrade(Partner)); // handled: retail's peace line, nothing sent
        Assert.Same(asked, window.LastAction);
    }

    [RequiresLocalDatsFact]
    public void An_item_dropped_on_the_partner_is_offered_and_on_a_player_with_no_trade_asks_for_one_first()
    {
        using var g = Enter();
        var window = g.Window;
        Assert.True(window.TradeItemWith(Partner, Gem)); // not trading: the trade is asked for and the item remembered
        Assert.Equal((ActionKind.OpenTrade, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source));

        g.Register();
        Assert.Equal([Gem], window.PendingAdds); // the remembered item lands in the trade once it registers (Handle_Trade__Recv_RegisterTrade)

        Assert.True(window.TradeItemWith(Partner, Kit));
        Assert.Equal((ActionKind.AddToTrade, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source));
    }

    [RequiresLocalDatsFact]
    public void An_item_dropped_on_a_player_whose_use_opens_no_trade_is_used_and_never_reaches_the_ground()
    {
        using var g = Enter();
        var window = g.Window;
        const uint Other = 0x50000088;
        var other = ReducerHarness.Create(Other, ReducerHarness.Stamps(), ReducerHarness.Position(Cell, 12, 20), name: "Other");
        g.Handler.OnCreateObject(g.Context, other with { Weenie = other.Weenie with { ObjectDescriptionFlags = WorldObjectTable.PlayerFlag, ItemType = 0x10 } }, isUpdate: false); // no Usable: useable
        g.Frames(1);

        Assert.True(window.TradeItemWith(Other, Gem)); // AttemptPlaceIn3D returns after AttemptToTradeItem
        Assert.Equal((ActionKind.Use, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source));
        Assert.True(window.TradeItemWith(Partner, 0x80009999)); // an object the player does not own: nothing, still handled
    }

    [RequiresLocalDatsFact]
    public void The_shell_s_item_use_takes_the_window_s_trade_request_for_result_five_and_refuses_the_use_of_an_offered_item()
    {
        using var g = Enter();
        var window = g.Window;
        var use = Assert.IsType<GameItemUse>(g.Rig.Manager.ItemUse);

        Assert.True(use.OpenTrade!(Partner)); // CPlayerSystem::UsingItem's result 5, set by GamePanels.S14
        Assert.Equal((ActionKind.OpenTrade, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source));

        g.Register();
        g.Add(Gem, TradeSides.Self);
        g.Frames(20);
        var refused = use.UseObject(Gem); // GameItemUse.InTrade reads the trade's own list
        Assert.Equal((ItemUseVerdict.Refused, "You cannot use the Gem because you are trading it"), (refused.Verdict, refused.Message));
    }

    [RequiresLocalDatsFact]
    public void An_item_dropped_in_the_world_on_a_player_with_the_option_on_takes_the_world_drop_s_trade_branch()
    {
        using var g = Enter(options1: SecureTradeRules.DragOnPlayerTradesOption);
        var window = g.Window;
        g.OpenInventory();
        var world = g.Screen.PanelControllers!.WorldDrop!;
        world.ObjectAt = (_, _) => Partner;

        world.Drop(new UiDragPayload(Gem, g.Page.PackList.FindItem(Gem)!, g.Page.PackList, Stack: false), null); // GameWorldDrop.TradesWith and TradeWith, set by GamePanels.S14

        Assert.Equal(PlaceKind.Trade, world.LastVerdict!.Value.Kind);
        Assert.Equal((ActionKind.OpenTrade, ActionSource.Ui), (window.LastAction!.Kind, window.LastAction.Source)); // not trading: AttemptToTradeItem asks for a trade first
        Assert.Equal(0, world.Drops);
    }

    [RequiresLocalDatsFact]
    public void A_trade_failure_removes_the_item_and_its_mark()
    {
        using var g = Enter();
        var window = g.Window;
        g.Register();
        g.Add(Gem, TradeSides.Self);
        g.Frames(2);
        Assert.True(g.Rig.Session.State.TradeStates.IsTrading(Gem));

        g.Handler.OnTradeFailure(g.Context, g.Header(GameEventTypes.TradeFailure), new TradeFailureEvent(Gem, 0x0426));
        g.Frames(2);

        Assert.Empty(Shown(window.SelfRow!));
        Assert.False(g.Rig.Session.State.TradeStates.IsTrading(Gem));
    }
}

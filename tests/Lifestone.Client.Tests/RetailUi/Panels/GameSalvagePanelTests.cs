using System.Collections.Immutable;
using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Actions;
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

/// <summary>Drives the real gameplay layout with a player who holds a Ust, salvageable items and a side pack.</summary>
internal sealed class SalvageGame(LoginRig rig, GamePlayScreen screen, IInboundMessageHandler handler) : IDisposable
{
    public const uint Player = 0x50000001;
    public const uint Ust = 0x80000301;
    public const uint Axe = 0x80000302;
    public const uint Mace = 0x80000303;
    public const uint Leggings = 0x80000304;
    public const uint Pack = 0x80000305;
    public const uint Gem = 0x80000306;
    public const uint Stone = 0x80000307;
    public const uint EmptyPack = 0x80000308;
    public const uint Corpse = 0x80000401;
    public const uint Bowl = 0x80000402;
    public const uint InventoryButton = 0x100001B1;
    public const uint EnvPanelId = 0x100005FD;

    private uint _event = 900;

    public LoginRig Rig => rig;

    public GamePlayScreen Screen => screen;

    public InboundContext Context => new(0, MessageQueue.SmartBox, 0);

    public IInboundMessageHandler Handler => handler;

    public GameSalvagePanel Window => Assert.IsType<GameSalvagePanel>(screen.Root!.GetChildRecursive(GameSalvagePanel.WindowId));

    public UiElement Env => screen.Root!.GetChildRecursive(EnvPanelId)!;

    public UiDrag Drag => rig.Manager.Input.Drag;

    public GameInventoryPage Page => Assert.Single(screen.PanelControllers!.ControllersOf(7).OfType<GameInventoryPage>());

    public IGameSessionView Session => rig.Session;

    public static CreateObjectMsg Item(uint guid, string name, uint itemType, uint? material = null, uint? container = Player, uint flags = 0, ushort? structure = null)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
        var header = basis.Weenie.Header | WeenieHeaderFlags.Container | (material is null ? 0 : WeenieHeaderFlags.MaterialType) | (structure is null ? 0 : WeenieHeaderFlags.Structure);
        return basis with { Weenie = basis.Weenie with { Header = header, IconId = 0x060011D1, ItemType = itemType, ContainerId = container, MaterialType = material, ObjectDescriptionFlags = flags, Structure = structure } };
    }

    /// <summary>The player with the Ust, the Oak axe and mace (75), the Armoredillo Hide leggings (53), a side pack holding a gem of material 21 and a stone with no material, an empty side pack of material 75, and a bowl in a corpse the player has not opened (the external container window stays shut).</summary>
    public static SalvageGame Enter(DatSetFixture fixture, UiRetailGlitches glitches = UiRetailGlitches.None, uint options2 = 0x00948700)
    {
        IInboundMessageHandler? h0 = null;
        var rig = new LoginRig(fixture, h =>
        {
            h0 = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        var g = new SalvageGame(rig, screen, h0!);
        var handler = h0!;
        handler.OnPlayerCreate(g.Context, new PlayerCreateMsg(Player));
        handler.OnCreateObject(g.Context, ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), state: PhysicsState.Hidden | PhysicsState.Gravity, name: "Tester"), isUpdate: false);
        CreateObjectMsg[] pack =
        [
            Item(Ust, "Ust", SalvageRules.TinkeringToolType),
            Item(Axe, "Stormwood Axe", 1, 75),
            Item(Mace, "Stormwood Mace", 1, 75),
            Item(Leggings, "Jaleh's Leggings", 2, 53),
            Item(Pack, "Pack", 0x200),
            Item(EmptyPack, "Oak Pack", 0x200, 75),
        ];
        foreach (var o in pack)
        {
            handler.OnCreateObject(g.Context, o, isUpdate: false);
        }

        handler.OnCreateObject(g.Context, Item(Gem, "Gold Gem", 0x800, 21, container: Pack), isUpdate: false);
        handler.OnCreateObject(g.Context, Item(Stone, "Plain Stone", 0x800, null, container: Pack), isUpdate: false);
        handler.OnPlayerDescription(
            g.Context,
            new GameEventHeader(Player, 1, 0x0013),
            new PlayerDescriptionMsg
            {
                IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerInventory.EncumbranceProperty, 100),
                Attributes = [new AttributeDesc(1, 0, 100, 0)],
                Options2 = options2,
                Inventory = [new ContentDesc(Ust, 0), new ContentDesc(Axe, 0), new ContentDesc(Mace, 0), new ContentDesc(Leggings, 0), new ContentDesc(Pack, 1), new ContentDesc(EmptyPack, 1)],
            });
        g.Put(Gem, Pack, 0);
        g.Put(Stone, Pack, 1);
        handler.OnCreateObject(g.Context, Item(Corpse, "Corpse of Tusker", 0x200, container: null), isUpdate: false);
        handler.OnCreateObject(g.Context, Item(Bowl, "Bowl", 0x800, 75, container: Corpse), isUpdate: false);
        g.Frames(2);
        return g;
    }

    public void Put(uint item, uint container, uint placement) =>
        handler.OnInventoryPutObjInContainer(Context, new GameEventHeader(Player, ++_event, 0x0022), new InventoryPutObjInContainerEvent(item, container, placement, 0));

    public void View(uint container, params (uint Guid, uint Type)[] entries) =>
        handler.OnViewContents(Context, new GameEventHeader(Player, ++_event, 0x0196), new ViewContentsEvent(container, [.. entries.Select(static e => new ViewContentsEntry(e.Guid, e.Type))]));

    public void Wield(uint item, uint location) =>
        handler.OnWieldObject(Context, new GameEventHeader(Player, ++_event, 0x0023), new WieldObjectEvent(item, location));

    public void Results(uint skill, int aug, params (uint Material, double Workmanship, uint Units)[] results) =>
        handler.OnSalvageResults(Context, new GameEventHeader(Player, ++_event, GameEventTypes.SalvageOperationsResult), new SalvageResultsMsg(skill, [], [.. results.Select(static r => new SalvageResultEntry(r.Material, r.Workmanship, r.Units))], aug));

    /// <summary>The server's SetSquelchDB (GameEvent 0x01F4) with no character or account and the global squelch mask <paramref name="globalMasks"/> (four words of the 128 text-type bits).</summary>
    public void SquelchGlobals(params uint[] globalMasks) =>
        handler.OnSetSquelchDb(Context, new GameEventHeader(Player, ++_event, 0x01F4), new SquelchDbEvent([], [], new SquelchInfoWire([.. globalMasks], string.Empty, false)));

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
        Frames(4);
    }

    /// <summary>Opens the window as a player does: a use of the Ust (the Action API sends nothing and publishes the open).</summary>
    public void UseUst()
    {
        Session.Actions.Use(Ust, ActionSource.Ui);
        Frames(2);
    }

    /// <summary>A point of the screen where the hit test finds the world's viewport (the drop on the ground's target), searched on a grid.</summary>
    public (int X, int Y) WorldPoint()
    {
        for (var y = 30; y < 580; y += 10)
        {
            for (var x = 10; x < 790; x += 10)
            {
                if (ReferenceEquals(rig.Manager.HitTest(x, y), screen.SmartBoxViewport))
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("no point of the screen shows the world");
    }

    public static (int X, int Y) Center(UiElement element)
    {
        var box = element.ScreenBox;
        return ((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
    }

    public void DragTo(UiElement source, (int X, int Y) to, bool escape = false)
    {
        var input = rig.Manager.Input;
        var from = Center(source);
        input.MouseMove(from.X, from.Y);
        input.MouseButton(UiMouseButton.Left, down: true);
        input.MouseMove(from.X + 3, from.Y);
        input.MouseMove(from.X + 10, from.Y + 2);
        Frames(1); // the window sees the drag begin
        input.MouseMove(to.X, to.Y);
        if (escape)
        {
            Drag.Cancel("escape");
        }

        input.MouseButton(UiMouseButton.Left, down: false);
        Frames(1);
    }

    public void DragTo(UiElement source, UiElement target) => DragTo(source, Center(target));

    /// <summary>The completed actions of <paramref name="kind"/> that were not refused, from the action log.</summary>
    public int Sent(ActionKind kind)
    {
        var log = Session.ActionLog;
        var n = 0;
        for (var i = 0; i < log.Count; i++)
        {
            if (log[i].Kind == kind && log[i].Outcome.Kind != ActionOutcomeKind.Refused)
            {
                n++;
            }
        }

        return n;
    }

    public void Dispose() => rig.Dispose();
}

/// <summary>
/// The salvage window (<c>gmSalvageUI</c> 0x10000011, window 0x1000005E in <c>gmFloatyEnvPanelUI</c>) over the real gameplay layout, the reducer and the stand-in: a use of the Ust opens it, pack items dragged onto it
/// are listed with their trade marks, a double click or a drag out removes, the Salvage button sends 0x027D with the ids from the last to the first, the close button closes it, and a 0x02B4 writes retail's chat line. With
/// <c>LIFESTONE_UI_FRAMES</c> set, a review frame is written (<see cref="UiReviewFrames"/>).
/// </summary>
public sealed class GameSalvagePanelTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static uint[] Shown(UiItemList list) => [.. Enumerable.Range(0, list.CellCount).Select(list.CellAt).Where(static c => c is { IsEmpty: false }).Select(static c => c!.ItemId)];

    private static SalvageGame Opened(DatSetFixture fixture, UiRetailGlitches glitches = UiRetailGlitches.None, uint options2 = 0x00948700)
    {
        var g = SalvageGame.Enter(fixture, glitches, options2);
        g.OpenInventory();
        g.UseUst();
        g.Window.Parent!.MoveTo(95, 20); // the floaty (0,400) overlaps the inventory page's lower rows by design (docs/retail-ui.md 23.11); the test moves it up so the presses land
        g.Frames(2);
        return g;
    }

    [RequiresLocalDatsFact]
    public void The_window_is_hidden_until_a_use_of_the_Ust_opens_it_empty_with_the_button_ghosted_and_nothing_sent()
    {
        using var g = SalvageGame.Enter(fixture);
        Assert.False(g.Window.Visible);
        Assert.False(g.Env.Visible, "visible: " + string.Join(", ", g.Env.Children.Where(static c => c.Visible).Select(static c => $"0x{c.ElementId:X8}/0x{c.Desc.Type:X8}")));
        var uses = g.Sent(ActionKind.Use);

        g.UseUst();
        Assert.True(g.Window.Visible);
        Assert.True(g.Env.Visible);
        Assert.Equal(SalvageGame.Ust, g.Window.ShownTool);
        Assert.Empty(g.Window.Items);
        Assert.True(g.Window.ButtonGhosted);
        Assert.Equal(1, g.Window.Opens);
        Assert.Equal(ActionOutcomeKind.Local, g.Session.ActionLog[g.Session.ActionLog.Count - 1].Outcome.Kind); // the use completed locally: no 0x0036
        Assert.Equal(uses + 1, g.Sent(ActionKind.Use));
        Assert.False(g.Screen.Root!.GetChildRecursive(0x1000005F)!.Visible); // the secure trade window (a stand-in) stays hidden
    }

    [RequiresLocalDatsFact]
    public void A_use_of_the_Ust_through_the_item_use_opens_the_window_as_UsingItem_s_result_6_and_sends_nothing()
    {
        // CPlayerSystem::UsingItem's result 6: the item use's OpenSalvagePanel hook, set by the salvage window's seam, opens the window through the Action API.
        using var g = SalvageGame.Enter(fixture);
        var use = Assert.IsType<GameItemUse>(g.Rig.Manager.ItemUse);
        Assert.NotNull(use.OpenSalvagePanel);
        var uses = g.Sent(ActionKind.Use);

        var result = use.UseObject(SalvageGame.Ust);
        g.Frames(2);

        Assert.Equal(6, result.UseResult);
        Assert.True(g.Window.Visible);
        Assert.Equal(SalvageGame.Ust, g.Window.ShownTool);
        Assert.Equal(1, g.Window.Opens);
        Assert.Equal(uses + 1, g.Sent(ActionKind.Use));
        Assert.Equal(ActionOutcomeKind.Local, g.Session.ActionLog[g.Session.ActionLog.Count - 1].Outcome.Kind);
    }

    [RequiresLocalDatsFact]
    public void A_second_use_of_the_Ust_within_the_repeat_guard_is_ignored_by_the_one_guard_every_use_keeps()
    {
        // ItemHolder::UseObject (11.6096 0x005898B0) ignores a use within 0.2 s of the last (m_timeLastUsed), before UsingItem's result 6: the guard is the item use's, and the Ust's use keeps it.
        using var g = SalvageGame.Enter(fixture);
        var use = Assert.IsType<GameItemUse>(g.Rig.Manager.ItemUse);
        var uses = g.Sent(ActionKind.Use);

        Assert.Equal(6, use.UseObject(SalvageGame.Ust).UseResult);
        Assert.Equal(ItemUseVerdict.TooSoon, use.UseObject(SalvageGame.Ust).Verdict);
        g.Frames(2);
        Assert.Equal(1, g.Window.Opens);
        Assert.Equal(uses + 1, g.Sent(ActionKind.Use)); // one OpenSalvagePanel reached the Action API
        Assert.DoesNotContain(g.Rig.Log.Lines, static l => l.Contains("salvage-use-repeat-guard", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Pack_items_dragged_onto_the_list_are_listed_with_the_trade_mark_and_another_material_is_refused()
    {
        using var g = Opened(fixture);
        var window = g.Window;
        var pack = g.Page.PackList;

        g.DragTo(pack.FindItem(SalvageGame.Axe)!, window.List!);
        g.DragTo(pack.FindItem(SalvageGame.Mace)!, window.List!);
        Assert.Equal([SalvageGame.Axe, SalvageGame.Mace], window.Items);
        Assert.Equal([SalvageGame.Axe, SalvageGame.Mace], Shown(window.List!));
        Assert.Equal(75u, window.Material);
        Assert.False(window.ButtonGhosted);
        Assert.True(g.Session.State.TradeStates.IsTrading(SalvageGame.Axe));
        Assert.True(pack.FindItem(SalvageGame.Axe)!.TradeState);
        Assert.True(window.List!.FindItem(SalvageGame.Axe)!.TradeState);

        // SalvageMultiple is off in the default word: the leggings (53) are refused, silently.
        var refusals = window.Refusals;
        g.DragTo(pack.FindItem(SalvageGame.Leggings)!, window.List!);
        Assert.Equal([SalvageGame.Axe, SalvageGame.Mace], window.Items);
        Assert.Equal(refusals, window.Refusals); // the drop target refused it before Drop: nothing is said
        Assert.Equal(UiDragEnd.Refused, g.Drag.LastEnd);
        if (UiReviewFrames.Save(g.Rig, fixture, "salvage-window") is { } frame)
        {
            output.WriteLine($"wrote {frame}");
        }
    }

    [RequiresLocalDatsFact]
    public void With_SalvageMultiple_on_a_second_material_is_listed()
    {
        using var g = Opened(fixture, options2: 0x00948700 | SalvageRules.SalvageMultipleBit);
        Assert.Equal(SalvageAdd.Added, g.Window.TryAdd(SalvageGame.Axe));
        Assert.Equal(SalvageAdd.Added, g.Window.TryAdd(SalvageGame.Leggings));
        Assert.Equal([SalvageGame.Axe, SalvageGame.Leggings], g.Window.Items);
    }

    [RequiresLocalDatsFact]
    public void A_corpse_item_says_you_must_own_it_a_side_pack_adds_its_suitable_contents_and_an_empty_pack_is_listed_itself()
    {
        using var g = Opened(fixture, options2: 0x00948700 | SalvageRules.SalvageMultipleBit);
        var spew = g.Screen.Chat!.Spew!;

        Assert.Equal(SalvageAdd.NotOwned, g.Window.TryAdd(SalvageGame.Bowl));
        g.Frames(1);
        Assert.Contains(spew.Lines, static l => l.Contains(SalvageText.NotOwned, StringComparison.Ordinal));

        Assert.Equal(SalvageAdd.Contents, g.Window.TryAdd(SalvageGame.Pack));
        g.Frames(1);
        Assert.Contains(spew.Lines, static l => l.Contains("Adding contents of Pack", StringComparison.Ordinal));
        Assert.Equal([SalvageGame.Gem], g.Window.Items); // the stone has no material

        Assert.Equal(SalvageAdd.Added, g.Window.TryAdd(SalvageGame.EmptyPack));
        Assert.Equal([SalvageGame.Gem, SalvageGame.EmptyPack], g.Window.Items);
        Assert.Equal(SalvageAdd.AlreadyListed, g.Window.TryAdd(SalvageGame.Gem));
    }

    [RequiresLocalDatsFact]
    public void An_item_released_on_the_list_after_it_stopped_being_the_player_s_says_you_must_own_it()
    {
        // HandleDropRelease (0x004CC3C0) asks DragItemAcceptable aloud (AcceptDragObject 0x004CC380): a refused release still speaks for an item the player does not own.
        // The container window shares the floaty's place with this one, so the test makes a foreign item by moving the dragged axe into the corpse mid-drag.
        using var g = Opened(fixture);
        var spew = g.Screen.Chat!.Spew!;
        var input = g.Rig.Manager.Input;
        var from = SalvageGame.Center(g.Page.PackList.FindItem(SalvageGame.Axe)!);
        input.MouseMove(from.X, from.Y);
        input.MouseButton(UiMouseButton.Left, down: true);
        input.MouseMove(from.X + 3, from.Y);
        input.MouseMove(from.X + 10, from.Y + 2);
        g.Frames(1);
        Assert.Equal(UiDragPhase.Dragging, g.Drag.Phase);

        g.Put(SalvageGame.Axe, SalvageGame.Corpse, 0); // the server says the axe is in the corpse now
        var to = SalvageGame.Center(g.Window.List!);
        input.MouseMove(to.X, to.Y);
        input.MouseButton(UiMouseButton.Left, down: false);
        g.Frames(1);

        Assert.Equal(UiDragEnd.Refused, g.Drag.LastEnd);
        Assert.Empty(g.Window.Items);
        Assert.Contains(spew.Lines, static l => l.Contains(SalvageText.NotOwned, StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_lock_refusal_is_written_on_the_spew_box_whatever_path_asked()
    {
        using var g = Opened(fixture);
        g.Window.TryAdd(SalvageGame.Axe);
        var spew = g.Screen.Chat!.Spew!;

        g.Session.Actions.Drop(SalvageGame.Axe, ActionSource.Automation);
        g.Frames(1);
        Assert.Contains(spew.Lines, static l => l.Contains("You are trading the Stormwood Axe, it cannot be dropped", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Trade_marks_follow_the_store_while_the_window_is_hidden()
    {
        using var g = SalvageGame.Enter(fixture);
        g.OpenInventory();
        Assert.False(g.Window.Visible);

        g.Session.Actions.SetTradeState(SalvageGame.Mace, 1); // a secure trade sets states with the salvage window shut
        g.Frames(1);
        Assert.True(g.Page.PackList.FindItem(SalvageGame.Mace)!.TradeState);
        g.Session.Actions.SetTradeState(SalvageGame.Mace, 0);
        g.Frames(1);
        Assert.False(g.Page.PackList.FindItem(SalvageGame.Mace)!.TradeState);
    }

    [RequiresLocalDatsFact]
    public void A_worn_item_is_not_listed_and_one_wielded_later_leaves_the_list_and_SalvageList_keeps_retail_s()
    {
        foreach (var retail in new[] { false, true })
        {
            using var g = Opened(fixture, retail ? UiRetailGlitches.SalvageList : UiRetailGlitches.None);
            var window = g.Window;
            g.Wield(SalvageGame.Mace, 0x00100000); // MeleeWeapon
            g.Frames(1);
            Assert.Equal(retail ? SalvageAdd.Added : SalvageAdd.Worn, window.TryAdd(SalvageGame.Mace));

            Assert.Equal(SalvageAdd.Added, window.TryAdd(SalvageGame.Axe));
            g.Wield(SalvageGame.Axe, 0x00400000);
            g.Frames(GameSalvagePanel.RefreshFrames + 1);
            Assert.Equal(retail, window.Items.Contains(SalvageGame.Axe)); // ACE's GetInventoryItem searches only the packs: the fix stops listing what ACE skips
        }
    }

    [RequiresLocalDatsFact]
    public void Turning_SalvageMultiple_off_with_two_materials_listed_shows_retail_s_stale_material_only_with_SalvageList()
    {
        foreach (var retail in new[] { false, true })
        {
            using var g = Opened(fixture, retail ? UiRetailGlitches.SalvageList : UiRetailGlitches.None, options2: 0x00948700 | SalvageRules.SalvageMultipleBit);
            var window = g.Window;
            Assert.Equal(SalvageAdd.Added, window.TryAdd(SalvageGame.Leggings));
            Assert.Equal(SalvageAdd.Added, window.TryAdd(SalvageGame.Axe));
            g.Session.Actions.SetSessionOption(2, SalvageRules.SalvageMultipleBit, false);
            Assert.True(window.RemoveItem(SalvageGame.Leggings));

            // Retail keeps the leggings' 53, so the list refuses the Oak of the axe it still holds; the fix's material is the axe's 75.
            Assert.Equal(retail ? 53u : 75u, window.Material);
            Assert.Equal(retail ? SalvageAdd.NotSuitable : SalvageAdd.Added, window.TryAdd(SalvageGame.Mace));
        }
    }

    [RequiresLocalDatsFact]
    public void A_double_click_removes_and_sends_no_use()
    {
        using var g = Opened(fixture);
        g.Window.TryAdd(SalvageGame.Axe);
        var uses = g.Sent(ActionKind.Use);
        var cell = g.Window.List!.FindItem(SalvageGame.Axe)!;
        var (x, y) = SalvageGame.Center(cell);
        var input = g.Rig.Manager.Input;
        input.MouseMove(x, y);
        input.MouseButton(UiMouseButton.Left, down: true, doubleClick: true);
        input.MouseButton(UiMouseButton.Left, down: false);

        g.Frames(1);
        Assert.Empty(g.Window.Items);
        Assert.True(g.Window.ButtonGhosted);
        Assert.Equal(0u, g.Window.Material);
        Assert.False(g.Session.State.TradeStates.IsTrading(SalvageGame.Axe));
        Assert.Equal(uses, g.Sent(ActionKind.Use));
    }

    [RequiresLocalDatsFact]
    public void A_drag_out_of_the_list_removes_the_item_and_the_release_does_nothing_anywhere()
    {
        using var g = Opened(fixture);
        var window = g.Window;
        var pack = g.Page.PackList;
        window.TryAdd(SalvageGame.Axe);
        window.TryAdd(SalvageGame.Mace);
        var moves = g.Sent(ActionKind.MoveToPack) + g.Sent(ActionKind.Drop);

        g.DragTo(window.List!.FindItem(SalvageGame.Axe)!, window.List!); // back on the list: not re-added
        Assert.Equal([SalvageGame.Mace], window.Items);

        g.DragTo(window.List!.FindItem(SalvageGame.Mace)!, pack); // over the pack: no move
        Assert.Empty(window.Items);
        g.Frames(2);
        Assert.Equal(moves, g.Sent(ActionKind.MoveToPack) + g.Sent(ActionKind.Drop));

        window.TryAdd(SalvageGame.Axe);
        g.DragTo(window.List!.FindItem(SalvageGame.Axe)!, g.WorldPoint(), escape: true); // an Escape leaves it removed
        Assert.Empty(window.Items);
        Assert.Equal(moves, g.Sent(ActionKind.MoveToPack) + g.Sent(ActionKind.Drop));
    }

    [RequiresLocalDatsFact]
    public void A_listed_item_s_pack_cell_dragged_to_the_world_is_refused_by_the_lock_and_stays_listed()
    {
        using var g = Opened(fixture);
        g.Window.TryAdd(SalvageGame.Axe);
        var drops = g.Sent(ActionKind.Drop);

        g.DragTo(g.Page.PackList.FindItem(SalvageGame.Axe)!, g.WorldPoint());
        g.Frames(2);
        Assert.Equal(drops, g.Sent(ActionKind.Drop));
        Assert.Equal([SalvageGame.Axe], g.Window.Items);
        Assert.Contains(Enumerable.Range(0, g.Session.ActionLog.Count).Select(i => g.Session.ActionLog[i]), static e => e.Kind == ActionKind.Drop && e.Outcome.Detail == "You are trading the Stormwood Axe, it cannot be dropped");
    }

    [RequiresLocalDatsFact]
    public void A_hotbar_or_vendor_or_salvage_list_drag_is_refused_from_the_source_list_s_properties()
    {
        using var g = Opened(fixture);
        var window = g.Window;
        var drop = window.ListTarget!;
        var pack = g.Page.PackList;
        var axe = pack.FindItem(SalvageGame.Axe)!;
        Assert.True(drop.Accepts(new UiDragPayload(SalvageGame.Axe, axe, pack, false), null));

        var lists = new List<UiItemList>();
        Collect(g.Screen.Root!, lists);
        foreach (var property in new[] { GameSalvagePanel.ShortcutListProperty, GameSalvagePanel.VendorListProperty, GameSalvagePanel.SalvageListProperty })
        {
            var list = lists.First(l => l.TryGetBoolProperty(property, out var on) && on);
            Assert.False(drop.Accepts(new UiDragPayload(SalvageGame.Axe, axe, list, false), null), $"a drag from a list with 0x{property:X8} is refused");
        }

        Assert.True(window.List!.TryGetBoolProperty(GameSalvagePanel.SalvageListProperty, out var salvageList) && salvageList);
    }

    private static void Collect(UiElement element, List<UiItemList> lists)
    {
        if (element is UiItemList list)
        {
            lists.Add(list);
        }

        foreach (var child in element.Children)
        {
            Collect(child, lists);
        }
    }

    [RequiresLocalDatsFact]
    public void The_button_sends_the_ids_from_the_last_to_the_first_empties_the_list_and_keeps_the_window_open()
    {
        using var g = Opened(fixture);
        var window = g.Window;
        window.TryAdd(SalvageGame.Axe);
        window.TryAdd(SalvageGame.Mace);

        Assert.True(g.Rig.Click(Assert.IsAssignableFrom<UiButton>(window.GetChildRecursive(GameSalvagePanel.SalvageButtonId))));
        g.Frames(1);
        var handle = Assert.IsType<ActionHandle>(window.LastSalvage);
        Assert.Equal(ActionKind.Salvage, handle.Kind);
        Assert.Contains("items=2", handle.Summary, StringComparison.Ordinal);
        Assert.Empty(window.Items);
        Assert.True(window.ButtonGhosted);
        Assert.True(window.Visible);
        Assert.Equal(0, g.Session.State.TradeStates.Count);
        Assert.False(g.Page.PackList.FindItem(SalvageGame.Axe)?.TradeState ?? false);
    }

    [RequiresLocalDatsFact]
    public void The_close_button_hides_the_window_clears_the_list_and_the_combat_floaty_may_return()
    {
        using var g = Opened(fixture);
        g.Window.TryAdd(SalvageGame.Axe);

        Assert.True(g.Rig.Click(Assert.IsAssignableFrom<UiButton>(g.Window.GetChildRecursive(GameSalvagePanel.CloseButtonId))));
        g.Frames(1);
        Assert.False(g.Window.Visible);
        Assert.False(g.Env.Visible, "visible: " + string.Join(", ", g.Env.Children.Where(static c => c.Visible).Select(static c => $"0x{c.ElementId:X8}/0x{c.Desc.Type:X8}")));
        Assert.Equal(0u, g.Window.ShownTool);
        Assert.Empty(g.Window.Items);
        Assert.Equal(0, g.Session.State.TradeStates.Count);
    }

    [RequiresLocalDatsFact]
    public void A_result_event_writes_retail_s_line_in_the_chat_whether_the_window_shows_or_not()
    {
        using var g = SalvageGame.Enter(fixture);
        Assert.False(g.Window.Visible);

        g.Results(40, 0, (75, 8.0, 12));
        g.Frames(1);
        Assert.Equal(["You obtain 12 Oak (ws 8.00) using your knowledge of Salvaging."], g.Window.LastResultLines);
        var chat = g.Screen.Chat!;
        Assert.Contains("You obtain 12 Oak (ws 8.00) using your knowledge of Salvaging.", chat.Windows[0].LogText, StringComparison.Ordinal);
        Assert.DoesNotContain("\n\n", chat.Windows[0].LogText, StringComparison.Ordinal); // no blank line: the chat window breaks before each line itself
    }

    [RequiresLocalDatsFact]
    public void Result_lines_are_not_written_while_text_type_0x19_is_squelched_and_another_type_squelched_leaves_them()
    {
        // Handle_Inventory__Recv_SalvageOperationsResultData (11.6096 0x005663C0) asks IsSquelched(0, "", 0x19) before it writes a line: only the global mask can hold it.
        using var g = SalvageGame.Enter(fixture);
        g.SquelchGlobals(1u << 0x19, 0, 0, 0);
        g.Frames(1);
        Assert.True(g.Session.State.Squelches.IsSquelched(0, string.Empty, SalvageText.SalvagingTextType));
        g.Results(40, 0, (75, 8.0, 12));
        g.Frames(1);
        Assert.Empty(g.Window.LastResultLines);
        Assert.DoesNotContain("You obtain", g.Screen.Chat!.Windows[0].LogText, StringComparison.Ordinal);
        Assert.DoesNotContain(g.Rig.Log.Lines, static l => l.Contains("TODO(salvage-squelch)", StringComparison.Ordinal));

        g.SquelchGlobals(1u << 0x18, 0, 0, 0); // type 0x18 squelched, 0x19 not
        g.Frames(1);
        g.Results(40, 0, (75, 8.0, 12));
        g.Frames(1);
        Assert.Equal(["You obtain 12 Oak (ws 8.00) using your knowledge of Salvaging."], g.Window.LastResultLines);
        Assert.Contains("You obtain 12 Oak (ws 8.00) using your knowledge of Salvaging.", g.Screen.Chat!.Windows[0].LogText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void The_fixes_and_retail_s_list_with_SalvageList()
    {
        foreach (var retail in new[] { false, true })
        {
            using var g = Opened(fixture, retail ? UiRetailGlitches.SalvageList : UiRetailGlitches.None, options2: 0x00948700 | SalvageRules.SalvageMultipleBit);
            var window = g.Window;
            window.TryAdd(SalvageGame.Axe);
            window.TryAdd(SalvageGame.Leggings);
            Assert.True(window.RemoveItem(SalvageGame.Axe));
            Assert.Equal(retail ? 75u : 53u, window.Material); // retail keeps the first item's material

            g.Handler.OnInventoryRemoveObject(g.Context, new InventoryRemoveObjectMsg(SalvageGame.Leggings)); // the server takes the leggings
            g.Frames(GameSalvagePanel.RefreshFrames + 1);
            Assert.Equal(retail ? [SalvageGame.Leggings] : [], window.Items);
        }
    }
}

/// <summary>The salvage window's layout in the user's dats: the window, its parts and places, the list's salvage flag, the dat's strings, and the trade mark in the list's template.</summary>
public sealed class SalvageLayoutTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresLocalDatsFact]
    public void The_window_its_parts_and_the_list_s_flags_are_the_dat_s()
    {
        using var g = SalvageGame.Enter(fixture);
        var window = g.Window;
        Assert.Equal(GameSalvagePanel.RetailClassId, window.Desc.Type);
        Assert.Same(g.Env, window.Parent);
        Assert.True(window.TryGetEnumProperty(UiPropertyIds.ElementPanelId, out var panel));
        Assert.Equal(GameSalvagePanel.PanelId, panel);
        Assert.Equal((600, 110), (window.Box.Width, window.Box.Height));

        var list = window.List!;
        Assert.Equal((10, 40, 500, 32), (list.Box.X0, list.Box.Y0, list.Box.Width, list.Box.Height));
        Assert.True(list.TryGetBoolProperty(GameSalvagePanel.SalvageListProperty, out var salvage) && salvage);
        Assert.True(list.TryGetBoolProperty(0x10000016, out var drags) && drags);
        Assert.True(list.TryGetBoolProperty(UiItemList.NeedsEmptySlotProperty, out var empty) && empty);
        var button = Assert.IsAssignableFrom<UiButton>(window.GetChildRecursive(GameSalvagePanel.SalvageButtonId));
        Assert.Equal((532, 44, 64, 22), (button.Box.X0, button.Box.Y0, button.Box.Width, button.Box.Height));
        Assert.Equal("Salvage", button.Text); // string 0x0E7E5315 of table 0x23000001
        Assert.False(string.IsNullOrEmpty(Assert.IsAssignableFrom<UiTextElement>(window.GetChildRecursive(GameSalvagePanel.TitleTextId)).Text)); // string 0x0A96DC87
        Assert.IsAssignableFrom<UiButton>(window.GetChildRecursive(GameSalvagePanel.CloseButtonId));
    }

    [RequiresLocalDatsFact]
    public void The_list_s_cells_and_the_pack_s_cells_carry_the_trade_mark()
    {
        using var g = SalvageGame.Enter(fixture);
        g.OpenInventory();
        g.UseUst();
        Assert.Equal(SalvageAdd.Added, g.Window.TryAdd(SalvageGame.Axe));
        Assert.True(g.Window.List!.FindItem(SalvageGame.Axe)!.HasTradeMark, "TODO(salvage-trade-mark-missing): the salvage list's template has no 0x10000438");
        Assert.True(g.Window.List!.FindItem(SalvageGame.Axe)!.TradeMarkShown);
        Assert.True(g.Page.PackList.FindItem(SalvageGame.Axe)!.HasTradeMark, "TODO(salvage-trade-mark-missing): the pack's template has no 0x10000438");
        Assert.True(g.Page.PackList.FindItem(SalvageGame.Axe)!.TradeMarkShown);
    }
}

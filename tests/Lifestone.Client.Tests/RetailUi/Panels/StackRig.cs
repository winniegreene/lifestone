using System.Collections.Immutable;
using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The retail-gap S10 rig (stack splits, exact placement, wield from a container): the real gameplay layout over a locally answered session, the player holding a sword, a stack of 250 pyreals, a stack of 10 arrows, a second
/// stack of 5 arrows, a wand and a side pack with a gem; a corpse on the ground holding a bowl, a smock and a stack of 6 arrows; the inventory page open. The selection is a local field (the play mode's ObjectSelection's part).
/// </summary>
internal sealed class StackRig : IDisposable
{
    public const uint Player = 0x50000001;
    public const uint Sword = 0x80000101;
    public const uint Pyreal = 0x80000102;
    public const uint Wand = 0x80000103;
    public const uint Arrows = 0x80000104;
    public const uint Arrows2 = 0x80000105;
    public const uint Pack = 0x80000110;
    public const uint Gem = 0x80000111;
    public const uint Corpse = 0x80000201;
    public const uint Bowl = 0x80000301;
    public const uint Smock = 0x80000302;
    public const uint CorpseArrows = 0x80000303;
    public const uint ArrowClass = 300;
    public const uint MeleeWeapon = 0x00100000;
    public const uint MissileAmmo = 0x00800000;
    public const uint InventoryButton = 0x100001B1;

    private uint _event;

    private StackRig(LoginRig rig, GamePlayScreen screen, IInboundMessageHandler handler)
    {
        Rig = rig;
        Screen = screen;
        Handler = handler;
    }

    public LoginRig Rig { get; }

    public GamePlayScreen Screen { get; }

    public IInboundMessageHandler Handler { get; }

    public uint Selected { get; set; }

    public uint CoinClass { get; private set; }

    public InboundContext Context => new(0, MessageQueue.SmartBox, 0);

    public GameInventoryPage Page => Assert.Single(Screen.PanelControllers!.ControllersOf(7).OfType<GameInventoryPage>());

    public GameStackWiring Wiring => Assert.Single(Screen.PanelControllers!.ControllersOf(7).OfType<GameStackWiring>());

    public GameStackSplit Split => Wiring.Split;

    public GameSelection Selection => Screen.SelectionUi!;

    public GamePaperDoll Doll => Assert.Single(Screen.PanelControllers!.ControllersOf(7).OfType<GamePaperDoll>());

    public GameContainerPanel Window => Assert.IsType<GameContainerPanel>(Screen.Root!.GetChildRecursive(GameContainerPanel.WindowId));

    public UiInputRouter Input => Rig.Manager.Input;

    public UiDrag Drag => Rig.Manager.Input.Drag;

    public ActionApi Actions => Assert.IsType<ActionApi>(Rig.Session.Actions);

    public IGameSessionView Session => Rig.Session;

    public static CreateObjectMsg Item(uint guid, string name, uint icon, uint itemType, uint? container = Player, ushort? stack = null, uint? valid = null, ushort? maxStack = null, uint wcid = 0, string? plural = null, byte? items = null)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
        return basis with
        {
            Weenie = basis.Weenie with
            {
                IconId = icon,
                ItemType = itemType,
                ContainerId = container,
                StackSize = stack,
                MaxStackSize = maxStack,
                ValidLocations = valid,
                WeenieClassId = wcid != 0 ? wcid : basis.Weenie.WeenieClassId,
                PluralName = plural,
                ItemsCapacity = items,
            },
        };
    }

    public static StackRig Enter(DatSetFixture fixture, bool openPage = true, IReadOnlyList<ShortcutDesc>? shortcuts = null, bool retailDragGhost = false)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, retailDragGhost: retailDragGhost);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        var g = new StackRig(rig, screen, handler!);
        g.Selection.SelectedProvider = () => g.Selected;
        g.Selection.SelectRequester = guid => g.Selected = guid;
        g.CoinClass = fixture.Dats.EnumMaps.TryResolve(new EnumGroup(GameStackSplit.CoinEnumGroup), GameStackSplit.CoinEnumValue, out var coin) ? coin : 0;
        handler!.OnPlayerCreate(g.Context, new PlayerCreateMsg(Player));
        g.Create(ReducerHarness.WithPlayerCapacity(ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), state: PhysicsState.Hidden | PhysicsState.Gravity, name: "Tester")));
        g.Create(Item(Sword, "Sword", 0x060011D1, MeleeWeapon, valid: MeleeWeapon));
        g.Create(Item(Pyreal, "Pyreal", 0x060011D3, 0x40, stack: 250, maxStack: 25000, wcid: g.CoinClass));
        g.Create(Item(Arrows, "Arrow", 0x060011D0, 0x100, stack: 10, maxStack: 250, wcid: ArrowClass, valid: MissileAmmo));
        g.Create(Item(Arrows2, "Arrow", 0x060011D0, 0x100, stack: 5, maxStack: 250, wcid: ArrowClass, valid: MissileAmmo));
        g.Create(Item(Wand, "Wand", 0x060011CF, 0x01000000, valid: 0x01000000));
        g.Create(Item(Pack, "Pack", 0x060011D2, 0x200, items: 24)); // ACE sends every container's ItemsCapacity: a backpack's 24 (ace_world weenie 136, PropertyInt 6)
        g.Create(Item(Gem, "Gem", 0x060011D0, 0x8, container: Pack));
        g.Create(Item(Corpse, "Corpse of Tusker", 0x060011D2, 0x200, container: null, items: 120)); // ACE Corpse.cs sets ItemCapacity 120
        handler.OnPlayerDescription(
            g.Context,
            new GameEventHeader(Player, 1, 0x0013),
            new PlayerDescriptionMsg
            {
                IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerInventory.EncumbranceProperty, 720).Add(PlayerQualities.CoinValueProperty, 250),
                Attributes = [new AttributeDesc(1, 0, 100, 0)],
                Inventory = [new ContentDesc(Sword, 0), new ContentDesc(Pyreal, 0), new ContentDesc(Arrows, 0), new ContentDesc(Arrows2, 0), new ContentDesc(Pack, 1), new ContentDesc(Wand, 0)],
                Shortcuts = [.. shortcuts ?? []],
            });
        g.Put(Gem, Pack, 0);
        g.View(Corpse, (Bowl, 0), (Smock, 0), (CorpseArrows, 0));
        g.Create(Item(Bowl, "Bowl", 0x060011D0, 0, container: Corpse));
        g.Create(Item(Smock, "Smock", 0x060011D1, 0x2, container: Corpse, valid: 0x2));
        g.Create(Item(CorpseArrows, "Arrow", 0x060011D0, 0x100, container: Corpse, stack: 6, maxStack: 250, wcid: ArrowClass, valid: MissileAmmo));
        g.Frames(2);
        if (openPage)
        {
            g.Open();
            g.Frames(4);
        }

        return g;
    }

    public void Create(CreateObjectMsg message) => Handler.OnCreateObject(Context, message, isUpdate: false);

    public void Put(uint item, uint container, uint placement) =>
        Handler.OnInventoryPutObjInContainer(Context, new GameEventHeader(Player, ++_event, 0x0022), new InventoryPutObjInContainerEvent(item, container, placement, 0));

    public void View(uint container, params (uint Guid, uint Type)[] entries) =>
        Handler.OnViewContents(Context, new GameEventHeader(Player, ++_event, 0x0196), new ViewContentsEvent(container, [.. entries.Select(static e => new ViewContentsEntry(e.Guid, e.Type))]));

    public void Frames(int n)
    {
        for (var i = 0; i < n; i++)
        {
            Rig.Frame();
        }
    }

    public void Open()
    {
        Assert.True(Rig.Click(Assert.IsAssignableFrom<UiButton>(Screen.Root!.GetChildRecursive(InventoryButton))));
        Frames(14);
        Assert.Equal(7u, Screen.PanelHost!.CurrentPanel);
    }

    public long Mark() => Actions.NextId();

    public long SentSince(long mark) => Actions.NextId() - mark - 1;

    public static (int X, int Y) Center(UiElement element)
    {
        var box = element.ScreenBox;
        return ((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
    }

    public void MoveTo((int X, int Y) point) => Input.MouseMove(point.X, point.Y);

    public void MoveTo(UiElement element) => MoveTo(Center(element));

    public void Down() => Input.MouseButton(UiMouseButton.Left, down: true);

    public void Up() => Input.MouseButton(UiMouseButton.Left, down: false);

    public void Click(UiElement element)
    {
        MoveTo(element);
        Down();
        Up();
        Frames(1);
    }

    /// <summary>Presses on <paramref name="source"/>, walks the pointer to <paramref name="target"/> in steps and releases there.</summary>
    public void DragTo(UiElement source, (int X, int Y) target)
    {
        var from = Center(source);
        MoveTo(from);
        Down();
        MoveTo((from.X + 3, from.Y));
        MoveTo((from.X + 10, from.Y + 2));
        MoveTo(target);
        Up();
        Frames(1);
    }

    public void DragTo(UiElement source, UiElement target) => DragTo(source, Center(target));

    public static UiItem Cell(UiItemList list, uint item) => list.FindItem(item) ?? throw new InvalidOperationException($"no cell shows 0x{item:X8}");

    /// <summary>Selects <paramref name="guid"/> as the play mode would and lets the shell see it.</summary>
    public void Select(uint guid)
    {
        Selected = guid;
        Frames(1);
    }

    public void Dispose() => Rig.Dispose();
}

using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Tools;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The one placement owner over the session's real model (<see cref="GamePlaceRules"/>; docs/retail-ui.md section 23.10): <c>CPlayerSystem::PlaceInBackpack</c> (11.6096 0x0055E5E0) over
/// <c>ItemHolder::AttemptToPlaceInContainer</c> (0x00588F70), <c>AttemptAutoMerge</c> (0x00588A70) and <c>WillItemFitInContainer</c> (0x00588B90), which every way into the pack calls (the keys, the world drop on the player,
/// the toolbar's inventory button, the container window's double click); and <c>ItemHolder::AttemptPlaceIn3D</c> (0x00589430), which the world drop and the give and drop keys share. Made-up guids and capacities.
/// </summary>
public sealed class PlaceInBackpackRulesTests
{
    private const uint Player = WorldActionRig.Player;
    private const uint Pack1 = WorldActionRig.Pack1;
    private const uint Pack2 = 0x80000011;
    private const uint Loot = 0x80000201;
    private const uint LoosePack = 0x80000202;
    private const uint GroundArrows = 0x80000203;
    private const uint Arrows = 0x80000301;
    private const uint Sword = 0x80000302;
    private const uint InPack2 = 0x80000303;
    private const uint ArrowClass = 300;

    /// <summary>One placement case: the rig's shape, the call, and what retail decides.</summary>
    public sealed record PackCase(
        string Why,
        uint Item,
        uint OpenContainer = Pack1,
        bool MainPack = false,
        bool OptionWord = false,
        bool? OptionsModel = null,
        int MainCapacity = 102,
        int MainContainers = 7,
        byte Pack1Capacity = 24,
        int Pack1Items = 0,
        int MainItems = 0,
        int Pack2Items = 0,
        bool SidePackCapacities = true,
        bool PlayerQualities = true,
        int Split = 0,
        PlaceKind Kind = PlaceKind.Place,
        uint Target = 0,
        string? Line = null,
        uint ArrowsIn = Player,
        uint Listed = 0)
    {
        public override string ToString() => Why;
    }

    public static TheoryData<PackCase> PackCases => new()
    {
        new("the open side pack takes the item", Loot, Target: Pack1),
        new("MainPackPreferred in the option word: the main pack", Loot, OptionWord: true, Target: Player),
        new("MainPackPreferred as the options page holds it wins over the word", Loot, OptionWord: true, OptionsModel: false, Target: Pack1),
        new("the place-in-main-pack key", Loot, MainPack: true, Target: Player),
        new("no open side pack: the main pack", Loot, OpenContainer: 0, Target: Player),
        new("a full open pack falls back to the main pack", Loot, Pack1Capacity: 2, Pack1Items: 2, Target: Player),
        new("the main pack full too: the first side pack with room", Loot, Pack1Capacity: 2, Pack1Items: 2, MainCapacity: 3, MainItems: 3, Target: Pack2),
        new("every pack full: retail's line names the backpack", Loot, Pack1Capacity: 1, Pack1Items: 1, MainCapacity: 3, MainItems: 3, Pack2Items: 24, Kind: PlaceKind.Refuse, Line: "Backpack is completely full!"),
        new("a side pack that sent no capacity holds none", Loot, SidePackCapacities: false, Target: Player),
        new("the player's capacity nowhere in the model is retail's cleared field: the main pack holds none, the first side pack with room takes it", Loot, OpenContainer: 0, MainCapacity: 0, MainItems: 3, PlayerQualities: false, Target: Pack1),
        new("a pack goes by the container slots: a side pack holds no packs", LoosePack, Target: Player),
        new("a held item moves to the open pack", InPack2, Target: Pack1),
        new("a stack auto-merges into the first held stack of its kind", GroundArrows, Kind: PlaceKind.Merge, Target: Arrows),
        new("a part of a held stack is split into the open pack", Arrows, Split: 4, Kind: PlaceKind.Split, Target: Pack1),
    };

    [Theory]
    [MemberData(nameof(PackCases))]
    public void PlaceInBackpack_takes_retails_container_walk(PackCase c)
    {
        var r = PackRig(c);
        var verdict = GamePlaceRules.PlaceInBackpack(r.H.State, c.Item, c.OpenContainer, c.MainPack, c.Split, null, c.OptionsModel);
        Assert.True(verdict.Kind == c.Kind, $"{c.Why}: {verdict.Kind}");
        Assert.Equal(c.Line, verdict.Line);
        if (c.Kind != PlaceKind.Refuse)
        {
            Assert.Equal(c.Target, verdict.Target);
            Assert.True(verdict.Pending == (c.Item != LoosePack), c.Why); // ShowPendingInPlayer for an item, not a pack
        }
    }

    // gmSecureTradeUI::AcceptDragObject (11.6096 0x004CB630) splits through AttemptToPlaceInContainer(stack, player, the stack's own container, no auto-merge): the own pack first, then the main pack, then each side pack.
    public static TheoryData<PackCase> TradeSplitCases => new()
    {
        new("a main-pack stack splits into the main pack", Arrows, Split: 4, Kind: PlaceKind.Split, Target: Player),
        new("a side-pack stack splits into its own pack though the main pack has room", Arrows, ArrowsIn: Pack2, Split: 4, Kind: PlaceKind.Split, Target: Pack2),
        new("its own pack full: the main pack", Arrows, ArrowsIn: Pack2, Pack2Items: 22, Split: 4, Kind: PlaceKind.Split, Target: Player),
        new("its own pack and the main pack full: the first side pack with room", Arrows, ArrowsIn: Pack2, Pack2Items: 22, MainCapacity: 3, MainItems: 3, Split: 4, Kind: PlaceKind.Split, Target: Pack1),
        new("its own pack in the trade takes nothing: the main pack", Arrows, ArrowsIn: Pack2, Listed: Pack2, Split: 4, Kind: PlaceKind.Split, Target: Player),
        new("every pack full: the walk's line", Arrows, ArrowsIn: Pack2, Pack2Items: 22, MainCapacity: 3, MainItems: 3, Pack1Capacity: 1, Pack1Items: 1, Split: 4, Kind: PlaceKind.Refuse, Line: "Backpack is completely full!"),
    };

    [Theory]
    [MemberData(nameof(TradeSplitCases))]
    public void The_trade_windows_split_walks_from_the_stacks_own_container_and_names_the_stack_in_the_plural(PackCase c)
    {
        var r = PackRig(c);
        var verdict = SecureTradeRules.SplitDestination(r.H.State, c.Item, c.Split, c.Listed != 0 ? new HashSet<uint> { c.Listed } : null);
        Assert.True(verdict.Kind == c.Kind, $"{c.Why}: {verdict.Kind}");
        Assert.Equal(c.Line, verdict.Line);
        if (c.Kind == PlaceKind.Split)
        {
            Assert.Equal((c.Target, c.Split), (verdict.Target, verdict.Amount));
        }

        Assert.Equal("Splitting the Arrows before trading them", SecureTradeRules.SplittingLine(r.H.State, c.Item)); // GetObjectNameWide(NAME_APPROPRIATE): the stack of 10
    }

    [Fact]
    public void The_verdict_is_sent_as_retails_game_action_through_the_action_api()
    {
        var r = PackRig(new PackCase("send", Loot));
        var view = new SessionView(r.H);
        var pickUp = GameDrops.Send(view, Loot, GamePlaceRules.PlaceInBackpack(r.H.State, Loot, Pack1, false, 0));
        Assert.Equal((ActionKind.PickUp, ActionSource.Ui), (pickUp!.Kind, pickUp.Source)); // on the ground: the pick-up
        var move = GameDrops.Send(view, InPack2, GamePlaceRules.PlaceInBackpack(r.H.State, InPack2, Pack1, false, 0));
        Assert.Equal(ActionKind.MoveToPack, move!.Kind); // held: the move
        var merge = GameDrops.Send(view, GroundArrows, GamePlaceRules.PlaceInBackpack(r.H.State, GroundArrows, Pack1, false, 0));
        Assert.Equal(ActionKind.MergeStack, merge!.Kind);
        Assert.Contains("amount=6", merge.Summary, StringComparison.Ordinal); // the whole 6: the target's room is 240
    }

    [Fact]
    public void A_pack_with_no_room_for_containers_names_the_player_as_retail_does()
    {
        // AttemptToPlaceInContainer (11.6096 0x00588F70) prints "%s can carry no more containers!" over GetObjectNameWide(player, NAME_APPROPRIATE, 0) (0x0058F8E0): the player's name with its material, and a
        // HiddenAdmin (0x40) player's "+" dropped. The player's ContainersCapacity 2 holds its two side packs.
        var r = PackRig(new PackCase("containers full", LoosePack, MainContainers: 2));
        var self = ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), name: "+Tester");
        r.H.R.Reducer.OnCreateObject(r.H.R.Context, self with { Weenie = self.Weenie with { ObjectDescriptionFlags = Lifestone.Client.RetailUi.Core.RetailObjectName.HiddenAdminFlag } }, isUpdate: true);

        var verdict = GamePlaceRules.PlaceInBackpack(r.H.State, LoosePack, Pack1, mainPack: false, 0);
        Assert.Equal((PlaceKind.Refuse, "Tester can carry no more containers!"), (verdict.Kind, verdict.Line));
    }
    /// <summary>One <c>AttemptPlaceIn3D</c> case: the object under the pointer (or the give key's target), and what retail decides.</summary>
    public sealed record DropCase(
        string Why,
        uint Item,
        uint Under,
        PlaceKind Kind,
        string? Line = null,
        uint Target = 0,
        int Amount = 0,
        int Split = 0,
        bool DropIfGiveFails = true,
        bool OnGround = true,
        bool Traded = false,
        bool TradesWith = false)
    {
        public override string ToString() => Why;
    }

    private const uint Vendor = 0x80000401;
    private const uint Partner = 0x80000402;
    private const uint Guard = 0x80000403;
    private const uint Golem = 0x80000404;
    private const uint Locked = 0x80000405;
    private const uint Closed = 0x80000406;
    private const uint OpenChest = 0x80000407;
    private const uint ChestArrows = 0x80000408;
    private const uint GroundStack = 0x80000409;
    private const uint Unplaced = 0x8000040A;

    public static TheoryData<DropCase> DropCases => new()
    {
        new("on the player: into the pack", Loot, Player, PlaceKind.Backpack, Target: Player),
        new("not held", Loot, 0, PlaceKind.Refuse, "You must first pick up the Loot"),
        new("traded", Sword, 0, PlaceKind.Refuse, "You are trading the Sword, it cannot be dropped", Traded: true),
        new("a vendor takes the whole stack for sale", Arrows, Vendor, PlaceKind.Sell, Target: Vendor, Amount: 10),
        new("a vendor refuses a part", Arrows, Vendor, PlaceKind.Refuse, "You must split the stack before selling it.", Split: 4),
        new("a player with DragItemOnPlayerOpensSecureTrade: the trade", Sword, Partner, PlaceKind.Trade, Target: Partner, Amount: 1, TradesWith: true),
        new("a player without it is a creature: the give", Sword, Partner, PlaceKind.Give, Target: Partner, Amount: 1),
        new("a creature takes the split", Arrows, Guard, PlaceKind.Give, Target: Guard, Amount: 4, Split: 4, DropIfGiveFails: false),
        new("an object that is more than a creature, from the give key", Sword, Golem, PlaceKind.Refuse, "Cannot give Sword to Golem", DropIfGiveFails: false),
        new("a locked chest", Sword, Locked, PlaceKind.Refuse, "The Chest is locked"),
        new("a closed chest", Sword, Closed, PlaceKind.Refuse, "You must open the Chest first"),
        new("the open chest takes it", Sword, OpenChest, PlaceKind.Place, Target: OpenChest, Amount: 1),
        new("a stack into the open chest auto-merges into its stack of the kind (its entries' order)", Arrows, OpenChest, PlaceKind.Merge, Target: ChestArrows, Amount: 10),
        new("a stack on a ground stack of its kind merges onto it", Arrows, GroundStack, PlaceKind.Merge, Target: GroundStack, Amount: 10),
        new("a whole item she owns that is neither contained nor worn: Move cancelled", Unplaced, 0, PlaceKind.Refuse, "Move cancelled"),
        new("nothing under the pointer: the ground", Sword, 0, PlaceKind.Drop, Amount: 1),
        new("a part of a stack to the ground", Arrows, 0, PlaceKind.SplitTo3D, Amount: 4, Split: 4),
        new("in the air", Sword, 0, PlaceKind.Refuse, "You cannot do that in mid air", OnGround: false),
        new("the give key with nothing to give to does nothing", Sword, 0, PlaceKind.Refuse, DropIfGiveFails: false),
    };

    [Theory]
    [MemberData(nameof(DropCases))]
    public void WorldDrop_takes_AttemptPlaceIn3Ds_branches_in_retails_order(DropCase c)
    {
        var r = DropRig();
        var split = c.Split > 0 ? c.Split : GamePlaceRules.StackOf(r.H.State, c.Item).Stack;
        var verdict = GamePlaceRules.WorldDrop(r.H.State, c.Item, c.Under, c.OnGround, split, c.Traded ? _ => true : null, c.TradesWith ? _ => true : null, c.DropIfGiveFails);
        Assert.True(verdict.Kind == c.Kind, $"{c.Why}: {verdict.Kind}");
        Assert.Equal(c.Line, verdict.Line);
        if (c.Kind != PlaceKind.Refuse)
        {
            Assert.Equal(c.Target, verdict.Target);
        }

        if (c.Amount > 0)
        {
            Assert.Equal(c.Amount, verdict.Amount);
        }
    }

    private const uint Hook = 0x80000410;
    private const uint OwnerlessHook = 0x80000411;
    private const uint HookSword = 0x80000412;

    // ItemHolder::CheckHookStatus (11.6096 0x00587CC0) under _IsContainerLegal (0x005887E0) and WillItemFitInContainer (0x00588B90): a hook of hook type 1 that takes weapons (item type 1).
    public static TheoryData<string, uint, uint, string?, bool> HookCases => new()
    {
        { "a plain container is no hook: it takes anything", Sword, OpenChest, null, true },
        { "an item of the hook's hook type and item type goes on", HookSword, Hook, null, true },
        { "an item with no hook type does not", Sword, Hook, GamePlaceRules.HookRefusedText, false },
        { "an item of another item type does not", Arrows, Hook, GamePlaceRules.HookRefusedText, false },
        { "a hook whose house has no owner takes nothing", HookSword, OwnerlessHook, GamePlaceRules.HookRefusedText + GamePlaceRules.HookNotOwnerText, false },
    };

    [Theory]
    [MemberData(nameof(HookCases))]
    public void A_house_hook_takes_only_an_item_it_hooks_and_only_for_an_owned_house(string why, uint item, uint container, string? line, bool fits)
    {
        var r = DropRig();
        Object(r, Hook, "Wall Hook", 0x200, null, ground: true, items: 1, flags: GamePlaceRules.OpenableFlag, hookType: 1, hookItems: 0x1, houseOwner: 0x50000099);
        Object(r, OwnerlessHook, "Wall Hook", 0x200, null, ground: true, items: 1, flags: GamePlaceRules.OpenableFlag, hookType: 1, hookItems: 0x1);
        Object(r, HookSword, "Sword", 0x1, Player, hookType: 1);
        Assert.True(GamePlaceRules.ContainerLegalLine(r.H.State, item, container, null) == line, why);
        Assert.True(GamePlaceRules.Fits(r.H.State, item, container, splitting: false) == fits, why);
    }

    [Fact]
    public void A_hooks_house_owner_follows_ACEs_instance_id_update_so_a_house_bought_in_view_takes_items_and_one_abandoned_does_not()
    {
        // ACE's House.UpdateLinkProperties (House.cs 279-282) sends each linked hook PublicUpdateInstanceID(HouseOwner, 32); retail's ACCWeenieObject::OnStatUpdated (11.6096 0x0058F050) writes it.
        var r = DropRig();
        Object(r, OwnerlessHook, "Wall Hook", 0x200, null, ground: true, items: 1, flags: GamePlaceRules.OpenableFlag, hookType: 1, hookItems: 0x1);
        Object(r, HookSword, "Sword", 0x1, Player, hookType: 1);
        Assert.Equal(GamePlaceRules.HookRefusedText + GamePlaceRules.HookNotOwnerText, GamePlaceRules.ContainerLegalLine(r.H.State, HookSword, OwnerlessHook, null));

        r.H.R.Reducer.OnPublicUpdateInstanceId(r.H.R.Context, new PublicUpdateInstanceIdMsg(1, OwnerlessHook, 32, Player));
        Assert.Equal(Player, r.H.State.Objects.TryGet(OwnerlessHook, out var bought) ? bought.Weenie.HouseOwnerId : null);
        Assert.Null(GamePlaceRules.ContainerLegalLine(r.H.State, HookSword, OwnerlessHook, null));
        Assert.True(GamePlaceRules.Fits(r.H.State, HookSword, OwnerlessHook, splitting: false));

        r.H.R.Reducer.OnPublicUpdateInstanceId(r.H.R.Context, new PublicUpdateInstanceIdMsg(2, OwnerlessHook, 32, 0)); // abandoned: ACE sends owner 0
        Assert.Null(r.H.State.Objects.TryGet(OwnerlessHook, out var abandoned) ? abandoned.Weenie.HouseOwnerId : 0u);
        Assert.Equal(GamePlaceRules.HookRefusedText + GamePlaceRules.HookNotOwnerText, GamePlaceRules.ContainerLegalLine(r.H.State, HookSword, OwnerlessHook, null));
    }

    private sealed class SessionView(ActionHarness h) : IGameSessionView
    {
        public GameState State => h.State;

        public IEventBus Events => h.R.Bus;

        public IActionApi Actions => h.Api;

        public PlayerTools Tools => null!;

        public SessionClock Clock => h.R.Clock;

        public ActionLog ActionLog => h.ActionLog;

        public LinkStats Link => default;
    }

    private static WorldActionRig PackRig(PackCase c)
    {
        var r = new WorldActionRig();
        var pack = new List<ContentDesc> { new(Pack1, 1), new(Pack2, 1) };
        if (c.ArrowsIn == Player)
        {
            pack.Add(new ContentDesc(Arrows, 0));
        }

        for (var i = 0; i < c.MainItems; i++)
        {
            pack.Add(new ContentDesc(0x80000500u + (uint)i, 0));
        }

        var ints = c.PlayerQualities ? ImmutableDictionary<uint, int>.Empty.Add(6, c.MainCapacity).Add(7, c.MainContainers) : ImmutableDictionary<uint, int>.Empty;
        r.H.R.Reducer.OnPlayerDescription(r.H.R.Context, new GameEventHeader(Player, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg
        {
            Options1 = PlayerOptionTable.DefaultWord1,
            Options2 = c.OptionWord ? PlayerOptionTable.DefaultWord2 | PlayerOptionTable.MainPackPreferred.Mask : PlayerOptionTable.DefaultWord2 & ~PlayerOptionTable.MainPackPreferred.Mask,
            IntProperties = ints,
            Inventory = [.. pack],
        });
        Object(r, Pack1, "Pack", 0x200, Player, items: c.SidePackCapacities ? c.Pack1Capacity : null);
        Object(r, Pack2, "Pack", 0x200, Player, items: c.SidePackCapacities ? (byte)24 : null);
        Object(r, Arrows, "Arrow", 0x100, c.ArrowsIn, stack: 10, max: 250, wcid: ArrowClass);
        if (c.ArrowsIn != Player)
        {
            r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, Arrows, c.ArrowsIn, 0, 0));
        }

        for (var i = 0; i < c.MainItems; i++)
        {
            Object(r, 0x80000500u + (uint)i, "Filler", 0x80, Player);
        }

        for (var i = 0; i < c.Pack1Items; i++)
        {
            Put(r, 0x80000600u + (uint)i, Pack1);
        }

        for (var i = 0; i < c.Pack2Items; i++)
        {
            Put(r, 0x80000700u + (uint)i, Pack2);
        }

        Put(r, InPack2, Pack2);
        Object(r, Loot, "Loot", 0x80, null, ground: true);
        Object(r, LoosePack, "Pack", 0x200, null, ground: true, items: 24);
        Object(r, GroundArrows, "Arrow", 0x100, null, ground: true, stack: 6, max: 250, wcid: ArrowClass);
        return r;
    }

    private static WorldActionRig DropRig()
    {
        var r = new WorldActionRig();
        r.H.R.Reducer.OnPlayerDescription(r.H.R.Context, new GameEventHeader(Player, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg
        {
            Options1 = PlayerOptionTable.DefaultWord1,
            Options2 = PlayerOptionTable.DefaultWord2,
            Inventory = [new ContentDesc(Arrows, 0), new ContentDesc(Sword, 0)],
            Equipped = [new EquippedDesc(Unplaced, 0, 0)], // worn at no location: the position state is free (DeterminePositionState: no container, location 0)
        });
        Object(r, Arrows, "Arrow", 0x100, Player, stack: 10, max: 250, wcid: ArrowClass);
        Object(r, Sword, "Sword", 0x1, Player);
        Object(r, Loot, "Loot", 0x80, null, ground: true);
        Object(r, Vendor, "Shopkeeper", 0x10, null, ground: true, flags: GamePlaceRules.VendorFlag);
        Object(r, Partner, "Trader", 0x10, null, ground: true, flags: 0x8);
        Object(r, Guard, "Guard", 0x10, null, ground: true);
        Object(r, Golem, "Golem", 0x10 | 0x80, null, ground: true);
        Object(r, Locked, "Chest", 0x200, null, ground: true, items: 120);
        Object(r, Closed, "Chest", 0x200, null, ground: true, items: 120, flags: GamePlaceRules.OpenableFlag);
        Object(r, OpenChest, "Chest", 0x200, null, ground: true, items: 120, flags: GamePlaceRules.OpenableFlag);
        Object(r, ChestArrows, "Arrow", 0x100, OpenChest, stack: 3, max: 250, wcid: ArrowClass);
        Object(r, GroundStack, "Arrow", 0x100, null, ground: true, stack: 7, max: 250, wcid: ArrowClass);
        Object(r, Unplaced, "Ring", 0x8, null);
        r.H.R.Reducer.OnViewContents(r.H.R.Context, new GameEventHeader(Player, 2, 0x0196), new ViewContentsEvent(OpenChest, [new ViewContentsEntry(ChestArrows, 0)]));
        return r;
    }

    // The item's CreateObject, then ACE's 0x0022 putting it in the container.
    private static void Put(WorldActionRig r, uint guid, uint container)
    {
        Object(r, guid, "Item", 0x80, container);
        r.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, guid, container, 0, 0));
    }

    private static void Object(WorldActionRig r, uint guid, string name, uint itemType, uint? container, bool ground = false, byte? items = null, ushort? stack = null, ushort? max = null, uint wcid = 0, uint flags = 0, ushort? hookType = null, uint? hookItems = null, uint? houseOwner = null)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), ground ? ReducerHarness.Position(0x860201AD, 12, 12) : null, name: name);
        r.H.R.Reducer.OnCreateObject(
            r.H.R.Context,
            basis with
            {
                Weenie = basis.Weenie with
                {
                    ItemType = itemType,
                    ContainerId = container,
                    ItemsCapacity = items,
                    StackSize = stack,
                    MaxStackSize = max,
                    WeenieClassId = wcid != 0 ? wcid : basis.Weenie.WeenieClassId,
                    ObjectDescriptionFlags = flags,
                    HookType = hookType,
                    HookItemTypes = hookItems,
                    HouseOwnerId = houseOwner,
                },
            },
            isUpdate: false);
    }
}

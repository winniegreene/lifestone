using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// Retail-gap S10's drops over the real layout (docs/retail-ui.md section 23.10): the split amount carried by a drag (<c>ItemHolder::GetObjectSplitSize</c>, 11.6096 0x00587D30), the merge onto a stack of its kind
/// (<c>AttemptMerge</c> 0x00588720), exact placement (<c>UIElement_ItemList::AcceptDragObject</c> 0x004E4EE0), the split to the wield slot (<c>UIAttemptWield</c> 0x0058E3C0), the world drop onto objects
/// (<c>AttemptPlaceIn3D</c> 0x00589430), the toolbar's inventory button (<c>gmToolbarUI::HandleDropRelease</c> 0x004BF450 over <c>CPlayerSystem::PlaceInBackpack</c> 0x0055E5E0) and the ready check
/// (<c>IsPlayerReadyToMakeInventoryRequest</c> 0x0058DE80).
/// </summary>
public sealed class StackDropTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Guard = 0x80000401;
    private const uint Chest = 0x80000402;
    private const uint Vendor = 0x80000403;
    private static readonly (int X, int Y) World = (120, 120);

    private static UiItem EmptyCell(UiItemList list)
    {
        for (var i = 0; i < list.CellCount; i++)
        {
            if (list.CellAt(i) is { IsEmpty: true } cell && i >= list.OccupiedCount)
            {
                return cell;
            }
        }

        throw new InvalidOperationException("no empty cell");
    }

    private static string Summary(ActionHandle? handle) => Assert.IsType<ActionHandle>(handle).Summary;

    [RequiresLocalDatsFact]
    public void A_selected_stack_with_a_split_of_four_splits_four_to_an_empty_cell_a_side_pack_and_the_world()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Arrows);
        Assert.True(g.Split.SetAmount(4));
        var arrows = StackRig.Cell(g.Page.PackList, StackRig.Arrows);
        Assert.True(arrows.IsSelected);
        g.DragTo(arrows, EmptyCell(g.Page.PackList));
        Assert.Equal($"SplitToContainer stack=0x{StackRig.Arrows:X8} container=0x{StackRig.Player:X8} placement=5 amount=4", Summary(g.Page.PackDrop.LastAction), ignoreCase: true); // the end of the five items

        g.Frames(40); // the stand-in answers; the one-at-a-time request clears
        g.Select(StackRig.Arrows);
        g.Split.SetAmount(4);
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows), g.Page.SidePackList.FindItem(StackRig.Pack)!);
        Assert.Equal($"SplitToContainer stack=0x{StackRig.Arrows:X8} container=0x{StackRig.Pack:X8} placement=0 amount=4", Summary(g.Page.SidePackDrop.LastAction), ignoreCase: true);

        g.Frames(40);
        g.Select(StackRig.Arrows);
        g.Split.SetAmount(4);
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows), World);
        Assert.Equal($"SplitTo3D stack=0x{StackRig.Arrows:X8} amount=4", Summary(g.Screen.PanelControllers!.WorldDrop!.LastAction), ignoreCase: true);
    }

    [RequiresLocalDatsFact]
    public void An_unselected_stack_carries_whole_becomes_the_selection_and_merges_into_a_stack_of_its_kind()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Arrows);
        g.Split.SetAmount(4); // the split belongs to the selected stack only
        var arrows2 = StackRig.Cell(g.Page.PackList, StackRig.Arrows2);
        var from = StackRig.Center(arrows2);
        g.MoveTo(from);
        g.Down();
        g.MoveTo((from.X + 10, from.Y + 2));
        g.Frames(1);
        Assert.Equal(StackRig.Arrows2, g.Selected); // ItemList_BeginDrag: the dragged item became the selection
        g.MoveTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows));
        g.Up();
        g.Frames(2);
        Assert.Equal($"MergeStack from=0x{StackRig.Arrows2:X8} to=0x{StackRig.Arrows:X8} amount=5", Summary(g.Page.PackDrop.LastAction), ignoreCase: true); // the whole 5 (room 240)
        Assert.Equal(StackRig.Arrows, g.Selected); // AttemptMerge (0x00588720) ends with SetSelectedObject(mergeTo)
        Assert.Equal(StackRig.Arrows, g.Split.Item); // the toolbar shows the merged-into stack and its split
        Assert.Equal(10, g.Split.MaxSplitSize);
    }

    [RequiresLocalDatsFact]
    public void A_merge_moves_the_merged_stacks_shortcut_to_the_stack_it_merged_into()
    {
        using var g = StackRig.Enter(fixture, shortcuts: [new ShortcutDesc(2, StackRig.Arrows2, 0)]);
        var hotbar = Assert.IsType<Lifestone.Client.RetailUi.Toolbar.GameHotbar>(g.Screen.ToolbarUi!.Hotbar);
        Assert.True(g.Session.State.Self.Shortcuts[2].IsItem);
        var sends = hotbar.Sends;
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows2), StackRig.Cell(g.Page.PackList, StackRig.Arrows));
        Assert.Equal($"MergeStack from=0x{StackRig.Arrows2:X8} to=0x{StackRig.Arrows:X8} amount=5", Summary(g.Page.PackDrop.LastAction), ignoreCase: true);

        // ItemHolder::AttemptMerge's CM_UI::SendNotice_FullMergingItem, heard by gmToolbarUI::RecvNotice_FullMergingItem (11.6096 0x004BF640): RemoveShortcut, then CreateShortcutToItem at the freed slot.
        Assert.Equal(sends + 2, hotbar.Sends);
        Assert.Equal($"AddShortcut slot=2 item=0x{StackRig.Arrows:X8}", Summary(hotbar.LastAction), ignoreCase: true);

        sends = hotbar.Sends;
        hotbar.MoveMergedShortcut(StackRig.Sword, StackRig.Arrows); // no slot names the merged object: nothing
        Assert.Equal(sends, hotbar.Sends);
    }

    [RequiresLocalDatsFact]
    public void A_pack_move_lands_before_the_cell_dropped_on_and_its_own_and_the_next_cell_send_nothing()
    {
        using var g = StackRig.Enter(fixture);
        var list = g.Page.PackList;
        Assert.Equal([StackRig.Sword, StackRig.Pyreal, StackRig.Arrows, StackRig.Arrows2, StackRig.Wand], Enumerable.Range(0, list.OccupiedCount).Select(i => list.CellAt(i)!.ItemId).ToArray());

        var mark = g.Mark();
        g.DragTo(StackRig.Cell(list, StackRig.Sword), StackRig.Cell(list, StackRig.Pyreal)); // the slot just after its own: nothing moves
        Assert.Equal(0, g.SentSince(mark));

        g.DragTo(StackRig.Cell(list, StackRig.Sword), StackRig.Cell(list, StackRig.Arrows2)); // forward from 0 onto 3: before Arrows2, so 2 once the server takes it out
        Assert.Equal($"MoveToPack item=0x{StackRig.Sword:X8} container=0x{StackRig.Player:X8} placement=2", Summary(g.Page.PackDrop.LastAction), ignoreCase: true);

        g.Frames(40);
        g.Select(StackRig.Wand);
        var pyrealAt = GameDrops.ListPlacement(list, StackRig.Cell(list, StackRig.Pyreal));
        Assert.Equal(1, pyrealAt); // this rig's session is offline: the forward move above changed nothing
        g.DragTo(StackRig.Cell(list, StackRig.Wand), StackRig.Cell(list, StackRig.Pyreal)); // backward: at the index, no take-out-first decrement
        Assert.Equal($"MoveToPack item=0x{StackRig.Wand:X8} container=0x{StackRig.Player:X8} placement=1", Summary(g.Page.PackDrop.LastAction), ignoreCase: true);
    }

    [RequiresLocalDatsFact]
    public void The_cell_under_a_drag_takes_retails_drag_accept_state()
    {
        // UIElement_ItemList::ItemList_DragOver (0x004E4090) on the container lists, whose targets highlight their cells: an item over a pack's cell with a free slot takes 0x10000046, over the player's cell
        // the same; a container over the player's cell accepts (0x10000040).
        using var g = StackRig.Enter(fixture);
        var packCell = g.Page.SidePackList.FindItem(StackRig.Pack)!;
        var playerCell = g.Page.TopContainerList.CellAt(0)!;
        var from = StackRig.Center(StackRig.Cell(g.Page.PackList, StackRig.Sword));
        g.MoveTo(from);
        g.Down();
        g.MoveTo((from.X + 10, from.Y + 2));
        g.MoveTo(packCell);
        Assert.Equal(UiItem.DragIntoContainerState, packCell.DragAcceptStateShown); // ItemsCapacity 24 with the gem: free slots (GetNumEmptyItemSlots)
        Assert.Equal(UiItem.DragIntoContainerState, packCell.DragAcceptFrame!.State);
        Assert.True(packCell.DragAcceptFrame.Visible);
        g.MoveTo((120, 120));
        Assert.False(packCell.DragAcceptFrame.Visible);
        Assert.Equal(0u, packCell.DragAcceptStateShown);
        g.Input.KeyDown(Lifestone.Client.RetailUi.Input.DikScanCodes.Escape);
        g.Up();
        g.Frames(2);

        var pack = StackRig.Center(packCell);
        g.MoveTo(pack);
        g.Down();
        g.MoveTo((pack.X + 10, pack.Y + 2));
        g.MoveTo(playerCell);
        Assert.Equal(UiItem.DragAcceptState, playerCell.DragAcceptStateShown);
        g.Input.KeyDown(Lifestone.Client.RetailUi.Input.DikScanCodes.Escape);
        g.Up();
        g.Frames(2);

        // A pack whose description carries no ItemsCapacity has 0 empty slots (PublicWeenieDesc::Clear), so the hover rejects it, as the release's WillItemFitInContainer refuses it.
        g.Create(StackRig.Item(StackRig.Pack, "Pack", 0x060011D2, 0x200));
        g.Frames(2);
        var bare = g.Page.SidePackList.FindItem(StackRig.Pack)!;
        g.MoveTo(from);
        g.Down();
        g.MoveTo((from.X + 10, from.Y + 2));
        g.MoveTo(bare);
        Assert.Equal(UiItem.DragRejectState, bare.DragAcceptStateShown);
        g.Input.KeyDown(Lifestone.Client.RetailUi.Input.DikScanCodes.Escape);
        g.Up();
    }

    [RequiresLocalDatsFact]
    public void A_forward_move_shows_its_pending_cell_at_the_cell_dropped_on_and_keeps_the_source_cell()
    {
        using var g = StackRig.Enter(fixture);
        var state = g.Session.State;
        var verdict = GamePlaceRules.ListDrop(state, StackRig.Sword, StackRig.Arrows2, 3, StackRig.Player, containerList: false, 5, 1, 0);
        Assert.Equal((PlaceKind.Place, 2, true, 3), (verdict.Kind, verdict.Placement, verdict.Pending, verdict.PendingIndex)); // AcceptDragObject (0x004E4EE0): ItemList_InsertItem at the cell's index, then the decrement for the send
    }

    [RequiresLocalDatsFact]
    public void A_side_pack_moved_in_the_side_pack_column_keeps_retails_no_move_and_take_out_first_rules()
    {
        using var g = StackRig.Enter(fixture);
        const uint pack2 = 0x80000112;
        const uint pack3 = 0x80000113;
        g.Create(StackRig.Item(pack2, "Pouch", 0x060011D2, 0x200));
        g.Create(StackRig.Item(pack3, "Sack", 0x060011D2, 0x200));
        g.Handler.OnInventoryPutObjInContainer(g.Context, new GameEventHeader(StackRig.Player, 800, 0x0022), new InventoryPutObjInContainerEvent(pack2, StackRig.Player, 1, 1)); // container type 1: a side pack
        g.Handler.OnInventoryPutObjInContainer(g.Context, new GameEventHeader(StackRig.Player, 801, 0x0022), new InventoryPutObjInContainerEvent(pack3, StackRig.Player, 2, 1));
        g.Frames(2);
        var state = g.Session.State;
        Assert.Equal([StackRig.Pack, pack2, pack3], state.Self.Inventory.SidePacks.Select(static e => e.Guid).ToArray());
        Assert.Equal(0, GamePlaceRules.PlaceIn(state, StackRig.Player, StackRig.Pack)); // GetPlaceInContainersList (0x0058CEE0) for a container in the player
        Assert.Equal(PlaceKind.Refuse, GamePlaceRules.ListDrop(state, StackRig.Pack, pack2, 1, StackRig.Player, containerList: true, 3, 1, 0).Kind); // the slot just after its own: nothing moves
        var forward = GamePlaceRules.ListDrop(state, StackRig.Pack, pack3, 2, StackRig.Player, containerList: true, 3, 1, 0);
        Assert.Equal((PlaceKind.Place, StackRig.Player, 1), (forward.Kind, forward.Target, forward.Placement)); // before the Sack, once the server takes the Pack out
    }

    [RequiresLocalDatsFact]
    public void The_cross_list_no_move_glitch_compares_the_cell_index_with_the_place_in_the_cells_own_pack()
    {
        using var g = StackRig.Enter(fixture);
        var state = g.Session.State;
        // The gem sits at slot 0 of the side pack. Dropped on the pack's own cell (index 0 of the side-pack column), retail compares 0 with the gem's place in the pack (0) and sends nothing; Lifestone puts it in the pack.
        var fixedDrop = GamePlaceRules.ListDrop(state, StackRig.Gem, StackRig.Pack, 0, StackRig.Player, containerList: true, 1, 1, 0);
        Assert.Equal((PlaceKind.Place, StackRig.Pack), (fixedDrop.Kind, fixedDrop.Target));
        Assert.Equal(PlaceKind.Refuse, GamePlaceRules.ListDrop(state, StackRig.Gem, StackRig.Pack, 0, StackRig.Player, containerList: true, 1, 1, 0, retailCrossListNoMove: true).Kind);
    }

    [RequiresLocalDatsFact]
    public void A_list_drop_on_a_full_main_pack_falls_back_to_a_side_pack_at_the_drop_index()
    {
        using var g = StackRig.Enter(fixture);
        var self = ReducerHarness.Create(StackRig.Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), name: "Tester");
        g.Handler.OnCreateObject(g.Context, self with { Weenie = self.Weenie with { ItemsCapacity = 5, ContainersCapacity = 1 } }, isUpdate: true);
        var verdict = GamePlaceRules.ListDrop(g.Session.State, StackRig.Bowl, 0, 5, StackRig.Player, containerList: false, 5, 1, 0);
        Assert.Equal((PlaceKind.Place, StackRig.Pack, 5), (verdict.Kind, verdict.Target, verdict.Placement)); // AttemptToPlaceInContainer (0x00588F70) passes i_place to the side pack it chose
        Assert.False(verdict.Pending); // the main pack does not fit it: no pending cell in its list
    }

    [RequiresLocalDatsFact]
    public void A_merge_onto_a_stack_she_does_not_hold_but_sees_is_sent_as_retail_sends_it()
    {
        using var g = StackRig.Enter(fixture);
        var state = g.Session.State;
        const uint groundArrows = 0x80000404;
        var ground = StackRig.Item(groundArrows, "Arrow", 0x060011D0, 0x100, container: null, stack: 3, maxStack: 250, wcid: StackRig.ArrowClass, valid: StackRig.MissileAmmo);
        g.Create(ground with { Physics = ground.Physics with { Flags = ground.Physics.Flags | PhysicsDescFlags.Position, Position = ReducerHarness.Position(0x860201AD) } }); // on the ground beside her
        Assert.True(GamePlaceRules.MergeLegal(state, StackRig.Arrows, groundArrows, null, out _)); // retail's IsMergeAttemptLegal tests no ownership ...
        Assert.True(GamePlaceRules.MergeTargetReachable(state, groundArrows)); // ... and ACE merges onto a landblock stack (LocationsICanMove)
        var world = GamePlaceRules.WorldDrop(state, StackRig.Arrows, groundArrows, onGround: true, 10, null, null);
        Assert.Equal((PlaceKind.Merge, groundArrows, 10), (world.Kind, world.Target, world.Amount));

        // A held stack dropped on the corpse's arrows in the container window's row merges onto them (ACE answers a corpse's stack with its refusal, "You cannot put Arrow in that.").
        var row = GamePlaceRules.ListDrop(state, StackRig.Arrows, StackRig.CorpseArrows, 2, StackRig.Corpse, containerList: false, 3, 10, 0);
        Assert.Equal((PlaceKind.Merge, StackRig.CorpseArrows), (row.Kind, row.Target));

        // A stack she cannot see (not held, not listed, not placed in the world) is no merge target: the drop falls through.
        const uint unseen = 0x80000405;
        g.Create(StackRig.Item(unseen, "Arrow", 0x060011D0, 0x100, container: null, stack: 3, maxStack: 250, wcid: StackRig.ArrowClass, valid: StackRig.MissileAmmo));
        Assert.False(GamePlaceRules.MergeTargetReachable(state, unseen));
        Assert.Equal(PlaceKind.Drop, GamePlaceRules.WorldDrop(state, StackRig.Arrows, unseen, onGround: true, 10, null, null).Kind);

        // A chest stack dropped on a held stack still merges (the API takes a source in the open container).
        var back = GamePlaceRules.ListDrop(state, StackRig.CorpseArrows, StackRig.Arrows, 2, StackRig.Player, containerList: false, 5, 6, 0);
        Assert.Equal((PlaceKind.Merge, StackRig.Arrows, 6), (back.Kind, back.Target, back.Amount));
    }

    [RequiresLocalDatsFact]
    public void A_wield_from_the_paperdoll_is_refused_while_a_move_waits_and_a_whole_wield_is_the_outstanding_request()
    {
        using var g = StackRig.Enter(fixture);
        var drops = g.Wiring.Drops;
        var slotDrop = g.Doll.DropOf(0x100001E0)!;
        Assert.Same(drops, slotDrop.Shared);
        Assert.Same(drops, g.Doll.FigureDrop.Shared);
        g.Page.PackDrop.Shared = drops;
        var waiting = new ActionHandle(999_002, ActionKind.MoveToPack, ActionSource.Ui, "MoveToPack (a test's waiting move)", 0);
        drops.SentWield(waiting, splitting: false); // a whole wield is recorded as the outstanding request (UIAttemptWield: prevRequest 7)
        Assert.Same(waiting, drops.LastMove);
        g.Frames(30);
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows), g.Doll.SlotList(0x100001E0)!.CellAt(0)!);
        Assert.Null(slotDrop.LastAction); // IsPlayerReadyToMakeInventoryRequest (0x0058DE80): nothing is sent
        Assert.Contains("You can only move or use one item at a time", drops.Lines);

        var split = new ActionHandle(999_003, ActionKind.SplitToWield, ActionSource.Ui, "SplitToWield (a test's)", 0);
        var before = drops.LastMove;
        drops.SentWield(split, splitting: true); // a split to the wield slot is not recorded
        Assert.Same(before, drops.LastMove);
    }

    [RequiresLocalDatsFact]
    public void The_give_key_gives_the_split_to_a_creature_and_selects_it_and_refuses_anything_else()
    {
        using var g = StackRig.Enter(fixture);
        g.Create(StackRig.Item(Guard, "Guard", 0x060011D0, 0x10, container: null));
        g.Select(StackRig.Arrows);
        g.Split.SetAmount(3);
        var give = g.Wiring.GiveTo(StackRig.Arrows, Guard);
        Assert.Equal($"Give target=0x{Guard:X8} item=0x{StackRig.Arrows:X8} amount=3", Summary(give), ignoreCase: true); // CPlayerSystem::OnAction 0x10000040: AttemptPlaceIn3D(item, prev, 0)
        Assert.Equal(Guard, g.Selected); // then SetSelectedObject(prev)

        g.Frames(40);
        Assert.Null(g.Wiring.GiveTo(StackRig.Sword, StackRig.Corpse));
        Assert.Contains("You must select a creature or a character to give that to.", g.Wiring.Drops.Lines);
    }

    [RequiresLocalDatsFact]
    public void A_part_of_a_stack_dropped_on_the_ammunition_slot_is_split_to_the_wield_slot()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Arrows);
        g.Split.SetAmount(3);
        var slot = g.Doll.SlotList(0x100001E0)!.CellAt(0)!;
        g.Frames(30);
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows), slot);
        var handle = Assert.IsType<ActionHandle>(g.Doll.DropOf(0x100001E0)!.LastAction);
        Assert.Equal((ActionKind.SplitToWield, ActionSource.Ui), (handle.Kind, handle.Source));
        Assert.Contains("amount=3", handle.Summary, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void The_world_drop_gives_to_a_creature_refuses_a_closed_chest_and_a_part_sale_and_drops_after_a_refused_merge()
    {
        using var g = StackRig.Enter(fixture);
        var world = g.Screen.PanelControllers!.WorldDrop!;
        g.Create(StackRig.Item(Guard, "Guard", 0x060011D0, 0x10, container: null));
        var chest = StackRig.Item(Chest, "Chest", 0x060011D2, 0x200, container: null);
        g.Create(chest with { Weenie = chest.Weenie with { ObjectDescriptionFlags = GamePlaceRules.OpenableFlag } }); // openable, not open
        var vendor = StackRig.Item(Vendor, "Shopkeeper", 0x060011D0, 0x10, container: null);
        g.Create(vendor with { Weenie = vendor.Weenie with { ObjectDescriptionFlags = GamePlaceRules.VendorFlag } });
        var under = 0u;
        world.ObjectAt = (_, _) => under;

        under = Guard;
        g.Select(StackRig.Arrows);
        g.Split.SetAmount(2);
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows), World);
        Assert.Equal($"Give target=0x{Guard:X8} item=0x{StackRig.Arrows:X8} amount=2", Summary(world.LastAction), ignoreCase: true);

        g.Frames(40);
        under = Chest;
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Sword), World);
        Assert.Equal("You must open the Chest first", world.LastVerdict!.Value.Line);
        Assert.Equal(PlaceKind.Refuse, world.LastVerdict.Value.Kind);

        under = Vendor;
        g.Select(StackRig.Arrows);
        g.Split.SetAmount(2);
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows), World);
        Assert.Equal("You must split the stack before selling it.", world.LastVerdict!.Value.Line); // retail's line for a part stack
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Sword), World);
        Assert.Equal(PlaceKind.Sell, world.LastVerdict!.Value.Kind); // a whole item: the vendor window's sale (GameVendorPanel.SellFromWorld uses the vendor; no UI move is sent)

        under = StackRig.Pyreal; // a stack of another kind under the pointer: the merge's line, then the ground
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows2), World);
        Assert.Equal(PlaceKind.Drop, world.LastVerdict!.Value.Kind);
        Assert.Equal("You cannot merge different types of items.", world.LastVerdict.Value.Line);
        Assert.Contains("You cannot merge different types of items.", g.Wiring.Drops.Lines);

        g.Frames(40);
        under = 0;
        world.OnGround = () => false;
        g.DragTo(StackRig.Cell(g.Page.PackList, StackRig.Wand), World);
        Assert.Equal("You cannot do that in mid air", world.LastVerdict!.Value.Line);
    }

    [RequiresLocalDatsFact]
    public void A_corpse_item_dropped_on_the_player_or_the_inventory_button_goes_into_the_pack_and_a_held_one_merges_or_moves_with_a_pending_cell()
    {
        using var g = StackRig.Enter(fixture);
        var world = g.Screen.PanelControllers!.WorldDrop!;
        world.ObjectAt = (_, _) => StackRig.Player;
        g.DragTo(StackRig.Cell(g.Window.ItemRow!, StackRig.Bowl), World);
        Assert.Equal(PlaceKind.Backpack, world.LastVerdict!.Value.Kind); // not "You must first pick up": the player under the pointer is PlaceInBackpack
        Assert.Equal($"PickUp item=0x{StackRig.Bowl:X8} container=0x{StackRig.Player:X8} placement=0", Summary(world.LastAction), ignoreCase: true);

        g.Frames(40);
        var button = g.Screen.Toolbar!.GetChildRecursive(StackRig.InventoryButton)!;
        var packDrop = Assert.IsType<GameToolbarPackDrop>(g.Wiring.PackDrop);
        var corpseArrows = StackRig.Cell(g.Window.ItemRow!, StackRig.CorpseArrows);
        var from = StackRig.Center(corpseArrows);
        g.MoveTo(from);
        g.Down();
        g.MoveTo((from.X + 10, from.Y + 2));
        g.MoveTo(button);
        Assert.Equal(GameToolbarPackDrop.OverState, packDrop.OverlayState); // HandleInventoryButtonDragOver: the overlay shows the drag
        g.Up();
        g.Frames(1);
        Assert.Equal(GameToolbarPackDrop.RestState, packDrop.OverlayState);
        Assert.Equal($"MergeStack from=0x{StackRig.CorpseArrows:X8} to=0x{StackRig.Arrows:X8} amount=6", Summary(packDrop.LastAction), ignoreCase: true); // auto-merge: the first held stack of its kind with room

        g.Frames(40);
        g.Page.ShowContents(StackRig.Pack);
        g.Frames(2);
        g.DragTo(g.Page.PackList.FindItem(StackRig.Gem)!, button); // a held item: PlaceInBackpack, the open side pack preferred: it is there already, so it moves to its first slot
        Assert.Equal($"MoveToPack item=0x{StackRig.Gem:X8} container=0x{StackRig.Pack:X8} placement=0", Summary(packDrop.LastAction), ignoreCase: true);
    }

    [RequiresLocalDatsFact]
    public void A_move_still_waiting_refuses_the_next_with_retails_line_and_its_pending_cell_shows_ghosted_until_it_completes()
    {
        // This rig's session is offline (its handles complete at once), so the waiting move is a handle made here: IsPlayerReadyToMakeInventoryRequest (0x0058DE80) and SetAsPendingItem (0x004E3240) read only it.
        using var g = StackRig.Enter(fixture);
        var waiting = new ActionHandle(999_001, ActionKind.MoveToPack, ActionSource.Ui, "MoveToPack (a test's waiting move)", 0);
        Assert.False(GamePlaceRules.ReadyForUiMove(g.Session, waiting, out var line));
        Assert.Equal("You can only move or use one item at a time", line);
        Assert.True(GamePlaceRules.ReadyForUiMove(g.Session, null, out _));

        var drops = g.Wiring.Drops;
        drops.ShowPending(StackRig.Sword, StackRig.Player, 3, waiting, inPlayer: false);
        g.Frames(2);
        Assert.Equal(StackRig.Sword, g.Page.PendingShown);
        var list = g.Page.PackList;
        var pendingCell = list.CellAt(3)!;
        Assert.Equal(StackRig.Sword, pendingCell.ItemId); // the item at the place it was dropped, the later cells shifted
        Assert.Equal(3, g.Page.PendingIndexShown);
        Assert.True(Assert.IsAssignableFrom<UiElement>(pendingCell.GhostedFrame).Visible);
        Assert.Equal(StackRig.Sword, list.CellAt(0)!.ItemId); // AcceptDragObject leaves the source cell: the item shows twice until the server answers
        Assert.True(list.CellAt(0)!.GhostedFrame!.Visible);
        Assert.Equal([StackRig.Sword, StackRig.Pyreal, StackRig.Arrows, StackRig.Sword, StackRig.Arrows2, StackRig.Wand], Enumerable.Range(0, list.OccupiedCount).Select(i => list.CellAt(i)!.ItemId).ToArray());
        Assert.Equal(StackRig.Sword, drops.PendingIn(StackRig.Player));
        Assert.Equal("Already attempting to place Sword here", GamePlaceRules.ListDrop(g.Session.State, StackRig.Wand, 0, 5, StackRig.Player, false, 5, 1, drops.PendingIn(StackRig.Player)).Line);
    }

    [RequiresLocalDatsFact]
    public void The_placement_lines_name_an_object_with_the_dats_material_word()
    {
        // ACCWeenieObject::GetObjectName (11.6096 0x0058F510) puts the material's name (MaterialTypeToString 0x005CE450, the dats' "Gold" for ACE's MaterialType 0x3C) in front of the name the
        // AttemptPlaceIn3D lines print. The rules take the caller's lookup; the shell's drops pass the UI's (UiServices.MaterialName).
        using var g = StackRig.Enter(fixture);
        const uint Ring = 0x80000199;
        var ring = StackRig.Item(Ring, "Ring", 0x060011D0, 0x8);
        g.Create(ring with { Weenie = ring.Weenie with { MaterialType = 0x3C } });
        g.Put(Ring, StackRig.Player, 6);
        g.Frames(1);
        var materials = g.Rig.Manager.Services.MaterialName;

        Assert.Equal("Cannot give Gold Ring to Gem", GamePlaceRules.WorldDrop(g.Session.State, Ring, StackRig.Gem, true, 1, null, null, dropIfGiveFails: false, materials).Line);
        Assert.Equal("Gold Ring", GamePlaceRules.NameOf(g.Session.State, Ring, materials));
        Assert.Equal("Ring", GamePlaceRules.NameOf(g.Session.State, Ring, null)); // no lookup: no material

        // The shell's own path: the drop-the-selection key's AttemptPlaceIn3D refuses an item in the trade window, naming it with the shell's lookup.
        g.Wiring.Drops.Traded = guid => guid == Ring;
        Assert.Null(g.Wiring.PlaceIn3D(Ring));
        Assert.Contains("You are trading the Gold Ring, it cannot be dropped", g.Wiring.Drops.Lines);
    }

    [RequiresLocalDatsFact]
    public void The_placement_rules_refuse_a_container_in_an_item_list_and_name_a_full_backpack_as_retail()
    {
        using var g = StackRig.Enter(fixture);
        var state = g.Session.State;
        Assert.Equal("Cannot place container in item list", GamePlaceRules.ListDrop(state, StackRig.Pack, 0, 5, StackRig.Player, containerList: false, 5, 1, 0).Line);
        Assert.Equal("Cannot place item in container list", GamePlaceRules.ListDrop(state, StackRig.Sword, 0, 3, StackRig.Player, containerList: true, 1, 1, 0).Line);
        Assert.Equal(PlaceKind.Refuse, GamePlaceRules.ListDrop(state, StackRig.Sword, 0, -1, StackRig.Player, false, 5, 1, 0).Kind); // no cell: silent
        Assert.Null(GamePlaceRules.ListDrop(state, StackRig.Sword, 0, -1, StackRig.Player, false, 5, 1, 0).Line);
        Assert.Equal("Already attempting to place Wand here", GamePlaceRules.ListDrop(state, StackRig.Sword, 0, 5, StackRig.Player, false, 5, 1, StackRig.Wand).Line);
        Assert.Equal("You cannot place yourself in your inventory!", GamePlaceRules.ListDrop(state, StackRig.Player, 0, 0, StackRig.Player, true, 1, 1, 0).Line);
        Assert.False(GamePlaceRules.MergeLegal(state, StackRig.Arrows, StackRig.Pyreal, null, out var line));
        Assert.Equal("You cannot merge different types of items.", line);
        Assert.True(GamePlaceRules.MergeLegal(state, StackRig.Arrows2, StackRig.Arrows, null, out _));
        Assert.False(GamePlaceRules.MergeLegal(state, StackRig.Arrows2, StackRig.Arrows, static _ => true, out line));
        Assert.Equal("You cannot merge items while they are being traded.", line);
        Assert.Equal(3, GamePlaceRules.MergeAmount(state, 3, StackRig.Arrows));
        Assert.Equal("Cannot give Sword to Gem", GamePlaceRules.WorldDrop(state, StackRig.Sword, StackRig.Gem, true, 1, null, null, dropIfGiveFails: false).Line); // the give key's form (action 0x10000040): no ground drop

        // The player full: ItemsCapacity 5 with five items, the side pack's 1 with its gem: retail's "Backpack is completely full!" (GetObjectNameWide with playerIsBackpack), not the player's name.
        var self = ReducerHarness.Create(StackRig.Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), name: "Tester");
        g.Handler.OnCreateObject(g.Context, self with { Weenie = self.Weenie with { ItemsCapacity = 5, ContainersCapacity = 1 } }, isUpdate: true);
        var pack = StackRig.Item(StackRig.Pack, "Pack", 0x060011D2, 0x200);
        g.Handler.OnCreateObject(g.Context, pack with { Weenie = pack.Weenie with { ItemsCapacity = 1 } }, isUpdate: true);
        var full = GamePlaceRules.ChooseContainer(state, StackRig.Bowl, StackRig.Player, 0, autoMerge: true, 0, 1);
        Assert.Equal("Backpack is completely full!", full.Line);
        Assert.Equal("Tester can carry no more containers!", GamePlaceRules.ChooseContainer(state, StackRig.Corpse, StackRig.Player, 0, false, 0, 1).Line); // a container item: the player's own name
    }

    [RequiresLocalDatsFact]
    public void Wielding_a_corpse_item_is_confirmed_by_its_0023_and_leaves_the_container_view()
    {
        using var g = StackRig.Enter(fixture);
        var handle = g.Session.Actions.Wield(StackRig.Smock, EquipMask.ChestWear, ActionSource.Ui);
        Assert.Equal(ActionKind.Wield, handle.Kind); // this rig's session is offline (its actions are refused as such); the tracker's own tests are in ItemMoveTrackerTests
        Assert.DoesNotContain("not in the pack", handle.Outcome?.Detail ?? string.Empty, StringComparison.Ordinal);
        g.Handler.OnWieldObject(g.Context, new GameEventHeader(StackRig.Player, 900, 0x0023), new WieldObjectEvent(StackRig.Smock, 0x2));
        g.Frames(1);
        Assert.DoesNotContain(g.Session.State.Containers.Viewed!.Entries, e => e.Guid == StackRig.Smock); // the reducer takes it out of the corpse's view
        Assert.True(g.Session.State.Self.Inventory.TryGetEquipped(StackRig.Smock, out _));
    }

    [RequiresLocalDatsFact]
    public void A_split_dropped_on_the_first_empty_cell_scrolled_up_from_below_the_view_goes_to_that_cells_placement()
    {
        // Twenty more items at the front of the pack put its first empty cell below the list's three rows. The bottom scroll arrow brings it under the mouse (the play checks' split rows do the same), and the
        // drop there lands on the empty cell (GameDrops.LandsOn) and asks for a split to its placement.
        using var g = StackRig.Enter(fixture, openPage: false);
        for (var i = 0u; i < 20; i++)
        {
            g.Create(StackRig.Item(0x80000500 + i, "Apple", 0x06001049, 0x20));
            g.Put(0x80000500 + i, StackRig.Player, 0);
        }

        g.Open();
        g.Frames(14);
        var list = g.Page.PackList;
        var empty = EmptyCell(list);
        var index = Enumerable.Range(0, list.CellCount).First(i => ReferenceEquals(list.CellAt(i), empty));
        Assert.Equal(list.OccupiedCount, index);
        Assert.False(GameDrops.LandsOn(g.Rig.Manager, list, empty));
        var bar = Assert.IsType<UiScrollbar>(list.GetScrollbar(horizontal: false));
        var bottom = Assert.IsAssignableFrom<UiElement>(bar.GetChildRecursive(bar.DecrementButtonId));
        var clicks = 0;
        while (!GameDrops.LandsOn(g.Rig.Manager, list, empty) && clicks < list.Rows)
        {
            g.Click(bottom);
            g.Frames(2);
            clicks++;
        }

        Assert.True(GameDrops.LandsOn(g.Rig.Manager, list, empty));
        Assert.True(list.ScrollY > 0);
        var arrows = StackRig.Cell(list, StackRig.Arrows);
        Assert.True(GameDrops.LandsOn(g.Rig.Manager, list, arrows));

        g.Select(StackRig.Arrows);
        Assert.True(g.Split.SetAmount(4));
        g.DragTo(arrows, empty);
        Assert.Equal($"SplitToContainer stack=0x{StackRig.Arrows:X8} container=0x{StackRig.Player:X8} placement={index} amount=4", Summary(g.Page.PackDrop.LastAction), ignoreCase: true);
    }
}

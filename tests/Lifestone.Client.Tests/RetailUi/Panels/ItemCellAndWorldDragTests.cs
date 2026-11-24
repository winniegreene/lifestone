using System.Collections.Immutable;
using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The item cell's shortcut number and cooldown on every list (<c>UIElement_UIItem::UIItem_Update</c>, 11.6096 0x004E2E60; <c>UpdateCooldownDisplay</c> 0x004E2AB0), the drag that starts on a world object
/// (<c>RecvNotice_SmartBoxObjectFound</c> 0x004E6760, reason 6), the drag's selection (<c>ItemList_BeginDrag</c> 0x004E3F60), the ghost of a drag that sends nothing, a ground stack's merge and the drag scroll, over the real layout (docs/retail-ui.md section 23.10).
/// </summary>
public sealed class ItemCellAndWorldDragTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [Theory]
    [InlineData(null, 60.0, 0)] // not on cooldown
    [InlineData(30.0, 0.0, 0)] // no duration: retail's phase stays 0, which matches no image
    [InlineData(27.0, 60.0, 5)] // 27 / 60 * 10 + 1 = 5.5: the integer part
    [InlineData(5.9, 60.0, 1)]
    [InlineData(59.0, 60.0, 10)]
    [InlineData(60.0, 60.0, 0)] // the whole cooldown left is step 11, which matches no image
    public void The_cooldown_step_is_retails_tenth_of_the_time_left_plus_one(double? left, double duration, int step) =>
        Assert.Equal(step, UiItem.CooldownStep(left, duration));

    [RequiresLocalDatsFact]
    public void A_pack_cell_shows_the_number_of_the_hotbar_slot_its_object_is_on_and_loses_it_when_the_object_leaves_the_bar()
    {
        using var g = StackRig.Enter(fixture, shortcuts: [new ShortcutDesc(2, StackRig.Arrows2, 0), new ShortcutDesc(5, StackRig.Sword, 0)]);
        var sword = StackRig.Cell(g.Page.PackList, StackRig.Sword);
        Assert.NotNull(sword.ShortcutNumberElement); // the pack's cell template carries the number child 0x1000034A
        Assert.Equal(5, sword.ShortcutNumber);
        Assert.NotEqual(0u, sword.ShortcutNumberImage); // the slot's digit from the child's own array 0x10000042
        Assert.True(sword.ShortcutNumberElement!.Visible);
        Assert.Equal(2, StackRig.Cell(g.Page.PackList, StackRig.Arrows2).ShortcutNumber);
        Assert.Equal(-1, StackRig.Cell(g.Page.PackList, StackRig.Wand).ShortcutNumber);

        // The bar changes (UpdateFromPlayerDesc rebuilds it): every cell takes its object's number again (SetShortcutNum announces each change).
        g.Handler.OnPlayerDescription(
            g.Context,
            new GameEventHeader(StackRig.Player, 50, 0x0013),
            new PlayerDescriptionMsg { Shortcuts = [new ShortcutDesc(7, StackRig.Wand, 0)], Inventory = [new ContentDesc(StackRig.Sword, 0), new ContentDesc(StackRig.Pyreal, 0), new ContentDesc(StackRig.Arrows, 0), new ContentDesc(StackRig.Arrows2, 0), new ContentDesc(StackRig.Pack, 1), new ContentDesc(StackRig.Wand, 0)] });
        g.Frames(4);
        Assert.Equal(-1, StackRig.Cell(g.Page.PackList, StackRig.Sword).ShortcutNumber);
        Assert.False(StackRig.Cell(g.Page.PackList, StackRig.Sword).ShortcutNumberElement!.Visible);
        Assert.Equal(7, StackRig.Cell(g.Page.PackList, StackRig.Wand).ShortcutNumber);
    }

    [RequiresLocalDatsFact]
    public void A_pack_cell_shows_its_objects_shared_cooldown_step_when_the_list_draws_it()
    {
        using var g = StackRig.Enter(fixture);
        const uint Potion = 0x80000120;
        var potion = StackRig.Item(Potion, "Health Potion", 0x060011D0, 0x80);
        g.Create(potion with { Weenie = potion.Weenie with { Header = potion.Weenie.Header | WeenieHeaderFlags.Container, Header2 = WeenieHeaderFlags2.Cooldown | WeenieHeaderFlags2.CooldownDuration, CooldownId = 5, CooldownDuration = 60.0 } });
        // ACE's StartCooldown (EnchantmentManager.cs 284-300): spell 0x8000 plus the cooldown id, the cooldown type bit; 27 s of the potion's 60 left.
        g.Handler.OnMagicUpdateEnchantment(g.Context, new GameEventHeader(StackRig.Player, 60, 0x02C2), new MagicUpdateEnchantmentEvent(new EnchantmentDesc(0x8005, 1, 0x8000, 0, 0, 0.0, 27.0, StackRig.Player, 0f, 0f, 0.0, EnchantmentRules.CooldownKind, 0, 0f, 0, EnchantmentBucket.Cooldown)));
        g.Put(Potion, StackRig.Player, 6);
        g.Frames(4);

        var cell = StackRig.Cell(g.Page.PackList, Potion);
        Assert.Equal(5, g.Wiring.CooldownPhaseOf(Potion)); // 27 / 60 * 10 + 1 = 5.5
        Assert.Equal(5, cell.CooldownPhase);
        Assert.True(cell.CooldownElement(5)?.Visible ?? false);
        Assert.Equal(0, StackRig.Cell(g.Page.PackList, StackRig.Sword).CooldownPhase); // no shared cooldown
    }

    [RequiresLocalDatsFact]
    public void A_drag_that_starts_on_a_world_object_at_peace_carries_it_into_the_pack_as_a_pick_up()
    {
        using var g = StackRig.Enter(fixture);
        const uint Loot = 0x80000130;
        var loot = StackRig.Item(Loot, "Loot", 0x060011D0, 0x80, container: null);
        g.Create(loot with { Physics = loot.Physics with { Flags = loot.Physics.Flags | PhysicsDescFlags.Position, Position = ReducerHarness.Position(0x860201AD, 12, 12) } });
        var world = g.Wiring.WorldDragSource;
        Assert.Same(world, g.Drag.WorldPressSource);
        var empty = FreeWorldPoint(g);
        g.Drag.WorldPoint = (x, y) => (x, y) == empty || (x, y) == (empty.X + 3, empty.Y) || (x, y) == (empty.X + 10, empty.Y + 2);
        world.ObjectAt = (x, y) => (x, y) == empty ? Loot : 0;

        g.MoveTo(empty);
        g.Down();
        g.MoveTo((empty.X + 3, empty.Y));
        g.MoveTo((empty.X + 10, empty.Y + 2));
        Assert.Equal(UiDragPhase.Dragging, g.Drag.Phase);
        Assert.Equal(Loot, g.Drag.ItemId);
        Assert.Equal(Loot, g.Drag.IconItemId); // PrepareDragIcon: the object's drag graphic
        var mark = g.Mark();
        g.MoveTo(g.Page.PackList.CellAt(8)!);
        g.Up();
        g.Frames(1);
        Assert.Equal(1, g.SentSince(mark));
        Assert.Equal(ActionKind.PickUp, g.Page.PackDrop.LastAction!.Kind); // an item not held goes in as a pick-up (AttemptToPlaceInContainer)
    }

    [Theory]
    [InlineData("a loose item at peace", 0x80u, 0u, 0u, 1, true)]
    [InlineData("in a combat mode", 0x80u, 0u, 0u, 2, false)]
    [InlineData("a stuck object", 0x80u, GamePlaceRules.StuckFlag, 0u, 1, false)]
    [InlineData("a creature", GamePlaceRules.CreatureType, 0u, 0u, 1, false)]
    [InlineData("a piece of clothing with a coverage layer", 0x2u, 0u, 0x100u, 1, false)]
    [InlineData("a UiHidden object, which is no object at all", 0x80u, ItemUseRules.DescUiHidden, 0u, 1, false)]
    public void Reason_six_drags_only_a_movable_object_at_peace(string why, uint itemType, uint flags, uint priority, int mode, bool draggable)
    {
        var h = new ReducerHarness();
        h.EnterWorld();
        const uint Thing = 0x80000140;
        var basis = ReducerHarness.Create(Thing, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), name: "Thing", itemType: itemType);
        h.Reducer.OnCreateObject(h.Context, basis with { Weenie = basis.Weenie with { ObjectDescriptionFlags = flags, Priority = priority == 0 ? null : priority } }, isUpdate: false);
        h.Reducer.OnPlayerDescription(h.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, 0x0013), new PlayerDescriptionMsg { IntProperties = ImmutableDictionary<uint, int>.Empty.Add(CombatModes.Property, mode) });
        Assert.True(GameWorldDragSource.Draggable(h.State, Thing) == draggable, why);
    }

    [RequiresLocalDatsFact]
    public void A_ground_stack_dragged_onto_a_matching_pack_stack_merges_into_it()
    {
        // Retail's AcceptDragObject (11.6096 0x004E4EE0) over IsMergeAttemptLegal (0x00587D60), which tests no ownership, sends 0x0054; ACE takes a source on the landblock (LocationsICanMove).
        using var g = StackRig.Enter(fixture);
        const uint GroundArrows = 0x80000131;
        var loose = StackRig.Item(GroundArrows, "Arrow", 0x060011D0, 0x100, container: null, stack: 4, maxStack: 250, wcid: StackRig.ArrowClass);
        g.Create(loose with { Physics = loose.Physics with { Flags = loose.Physics.Flags | PhysicsDescFlags.Position, Position = ReducerHarness.Position(0x860201AD, 12, 12) } });
        var world = g.Wiring.WorldDragSource;
        var empty = FreeWorldPoint(g);
        g.Drag.WorldPoint = (x, y) => (x, y) == empty || (x, y) == (empty.X + 3, empty.Y) || (x, y) == (empty.X + 10, empty.Y + 2);
        world.ObjectAt = (x, y) => (x, y) == empty ? GroundArrows : 0;

        g.MoveTo(empty);
        g.Down();
        g.MoveTo((empty.X + 3, empty.Y));
        g.MoveTo((empty.X + 10, empty.Y + 2));
        Assert.Equal(GroundArrows, g.Drag.ItemId);
        var mark = g.Mark();
        g.MoveTo(StackRig.Cell(g.Page.PackList, StackRig.Arrows));
        g.Up();
        g.Frames(1);
        Assert.Equal(1, g.SentSince(mark));
        var merge = g.Page.PackDrop.LastAction!;
        Assert.Equal(ActionKind.MergeStack, merge.Kind);
        Assert.Equal($"MergeStack from={ActionText.Hex(GroundArrows)} to={ActionText.Hex(StackRig.Arrows)} amount=4", merge.Summary); // the offline rig sends nothing: MergeStackTrackerTests sends a ground source's 0x0054
    }

    [RequiresLocalDatsFact]
    public void A_dragged_items_selection_is_taken_at_the_drag_and_a_drag_that_sends_nothing_unghosts_at_once()
    {
        using var g = StackRig.Enter(fixture);
        g.Select(StackRig.Sword);
        var arrows = StackRig.Cell(g.Page.PackList, StackRig.Arrows);
        var from = StackRig.Center(arrows);
        g.MoveTo(from);
        g.Down();
        g.MoveTo((from.X + 3, from.Y));
        g.MoveTo((from.X + 10, from.Y + 2));
        Assert.Equal(StackRig.Arrows, g.Selected); // ItemList_BeginDrag: the unselected cell's object becomes the selection
        Assert.Same(arrows, g.Drag.Ghosted);
        g.Drag.Cancel("a test's Escape");
        Assert.Null(g.Drag.Ghosted); // the glitch fixed: retail's ClearDragandDrop leaves the waiting state, --retail-drag-ghost keeps it
        Assert.False(arrows.GhostedFrame?.Visible ?? false);
    }

    [RequiresLocalDatsFact]
    public void With_the_retail_drag_ghost_each_cell_a_drag_sent_nothing_for_stays_ghosted_until_the_server_answers_for_its_item()
    {
        using var g = StackRig.Enter(fixture, retailDragGhost: true);
        var arrows = StackRig.Cell(g.Page.PackList, StackRig.Arrows);
        var sword = StackRig.Cell(g.Page.PackList, StackRig.Sword);
        foreach (var cell in new[] { arrows, sword })
        {
            g.Rig.Run(1.0); // apart from the last gesture: no double click
            var from = StackRig.Center(cell);
            g.MoveTo(from);
            g.Down();
            g.MoveTo((from.X + 3, from.Y));
            g.MoveTo((from.X + 10, from.Y + 2));
            Assert.Same(cell, g.Drag.Ghosted);
            g.Drag.Cancel("a test's Escape"); // UIElementManager::ClearDragandDrop (11.6096 0x00459400) resets no waiting state
            g.Up();
        }

        Assert.Equal(2, g.Drag.GhostsWaitingForServer); // the second drag did not clear the first cell's ghost
        Assert.True(arrows.GhostedFrame?.Visible ?? false);
        Assert.True(sword.GhostedFrame?.Visible ?? false);

        g.Handler.OnSetStackSize(g.Context, new SetStackSizeMsg(1, StackRig.Arrows, 10, 0)); // the server answers for the arrows: an InventoryChanged for them
        g.Frames(1);
        Assert.False(arrows.GhostedFrame?.Visible ?? false);
        Assert.True(sword.GhostedFrame?.Visible ?? false);
        Assert.Equal(1, g.Drag.GhostsWaitingForServer);
    }

    [RequiresLocalDatsFact]
    public void An_item_drag_held_below_the_pack_list_scrolls_it_one_jump_after_the_delay()
    {
        using var g = StackRig.Enter(fixture);
        var list = g.Page.PackList;
        Assert.True(list.TryGetIntegerProperty(UiItemList.DragScrollJumpProperty, out var jump) && jump > 0);
        Assert.True(list.TryGetFloatProperty(UiItemList.DragScrollDelayProperty, out var delay) && delay > 0f);
        var box = list.ScreenBox;
        Assert.True(list.PaperHeight > box.Height, "the pack list's slots run past its box, so it can scroll");
        var before = list.ScrollY;

        var from = StackRig.Center(StackRig.Cell(list, StackRig.Sword));
        g.MoveTo(from);
        g.Down();
        g.MoveTo((from.X + 3, from.Y));
        g.MoveTo((from.X + 10, from.Y + 2));
        Assert.Equal(UiDragPhase.Dragging, g.Drag.Phase); // RecvNotice_BeginDrag: the list follows the drag each frame
        g.MoveTo(((box.X0 + box.X1) / 2, box.Y1 + 1)); // the band below the list
        g.Rig.Frame(); // entering the region arms the first step
        g.Rig.Frame(delay / 2);
        Assert.Equal(before, list.ScrollY);
        g.Rig.Frame(delay);
        Assert.Equal(Math.Min(before + jump, list.PaperHeight - box.Height), list.ScrollY);
        g.Drag.Cancel("a test's Escape");
        g.Up();
    }

    [RequiresLocalDatsFact]
    public void The_dats_item_lists_that_scroll_for_a_drag_scroll_one_jump_a_delay_at_their_edges()
    {
        using var g = StackRig.Enter(fixture);
        var lists = g.Rig.Manager.Elements.OfType<UiItemList>().Where(static l => l.TryGetBoolProperty(UiItemList.DragScrollItemsProperty, out var on) && on).ToList();
        Assert.NotEmpty(lists); // the layout's own flags (property 0x1000005C) name the lists that follow an item drag
        var list = g.Page.PackList;
        Assert.Contains(list, lists);
        Assert.True(list.TryGetIntegerProperty(UiItemList.DragScrollJumpProperty, out var jump) && jump > 0);
        Assert.True(list.TryGetFloatProperty(UiItemList.DragScrollDelayProperty, out var delay) && delay > 0f);
        Assert.True(list.TryGetIntegerProperty(UiItemList.DragScrollMarginHeightProperty, out var margin) && margin > 0);

        var box = list.ScreenBox;
        var below = ((box.X0 + box.X1) / 2, box.Y1 + 1);
        Assert.Equal(2, list.DragScrollRegion(below.Item1, below.Item2));
        Assert.Equal(0, list.DragScrollRegion(below.Item1, box.Y1 + margin + 1));
        var before = list.ScrollY;
        list.TrackDragScroll(below.Item1, below.Item2, 100.0); // entering the region arms the first step
        list.TrackDragScroll(below.Item1, below.Item2, 100.0 + delay - 0.001);
        Assert.Equal(before, list.ScrollY);
        list.TrackDragScroll(below.Item1, below.Item2, 100.0 + delay + 0.001);
        Assert.Equal(Math.Min(before + jump, Math.Max(0, list.PaperHeight - box.Height)), list.ScrollY); // one jump, kept on the paper
    }

    [RequiresLocalDatsFact]
    public void A_list_that_grows_keeps_its_own_empty_slots_when_it_is_filled_and_flushed()
    {
        using var g = StackRig.Enter(fixture);
        var row = g.Window.ItemRow!;
        Assert.Equal(-1, row.FixedSlots);
        row.FlushItems(); // ItemList_Flush runs UpdateEmptySlots: the row pads itself to its width
        var cellWidth = row.CellAt(0)!.Box.Width;
        Assert.Equal(row.Box.Width / cellWidth, row.CellCount);
        Assert.Equal(row.CellCount, row.EmptyCount);
    }

    // A point the hit test finds no item cell or list under (the 3D view behind the panels).
    private static (int X, int Y) FreeWorldPoint(StackRig g)
    {
        foreach (var point in new[] { (400, 300), (300, 250), (200, 200), (500, 150), (100, 320) })
        {
            var hit = g.Rig.Manager.HitTest(point.Item1, point.Item2);
            var free = true;
            for (var e = hit; e is not null && free; e = e.Parent)
            {
                free = e is not UiItem and not UiItemList;
            }

            if (free)
            {
                return point;
            }
        }

        throw new InvalidOperationException("no point of the screen is free of item lists");
    }
}

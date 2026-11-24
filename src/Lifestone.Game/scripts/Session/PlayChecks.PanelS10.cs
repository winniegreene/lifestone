using Lifestone.Game.Core;
using System.Globalization;
using System.Numerics;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S10 (inventory-stacks): Stack splitting, wield from a container, exact drop placement and the drag icon. This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by
// PlayChecks.Panels.cs after the built pages' checks. Every check drives the REAL input router (mouse and keys, as Godot's events do) and judges the session's state, never the stand-in's counters; each puts back what it moved.
public sealed partial class PlayChecks
{
    /// <summary>The stand-in chest the S10 checks open (its contents are placeholders: <c>TODO(m4-standin-chest)</c>).</summary>
    public const uint StackChestGuid = 0x80000B21;

    /// <summary>
    /// Retail-gap S10 (docs/retail-ui.md sections 21.7 and 23.10): a click on a carried stack selects it for the whole client and the toolbar shows its split (state 0x1000000C, the entry box and the slider); an amount typed into the box
    /// is carried by a drag to an empty pack cell (StackableSplitToContainer) and merged back (StackableMerge); a pack move lands exactly before the cell dropped on; and with a chest open a wearable is wielded straight from it, a part of
    /// its pyreal stack split to an empty pack cell and an item dropped on the toolbar's inventory button picked up. Frames: <see cref="PanelFramesPlan.SelectionStackFrame"/> and <see cref="PanelFramesPlan.DragSplitFrame"/>.
    /// </summary>
    private async Task PanelS10ChecksAsync(GamePlayScreen shell)
    {
        const string selectName = "s10-pack-click-selects-globally";
        const string sliderName = "s10-stack-slider-shows-for-a-stack";
        const string splitName = "s10-stack-split-to-pack-slot";
        const string mergeName = "s10-stack-merge-back";
        const string placeName = "s10-drop-placement-is-exact";
        const string wieldName = "s10-wield-straight-from-the-chest";
        const string chestSplitName = "s10-split-from-the-chest";
        const string buttonName = "s10-pack-button-takes-a-chest-item";
        string[] all = [selectName, sliderName, splitName, mergeName, placeName, wieldName, chestSplitName, buttonName];
        var page = shell.PanelControllers?.ControllersOf(GameInventoryPage.Panel).OfType<GameInventoryPage>().FirstOrDefault();
        var wiring = shell.PanelControllers?.ControllersOf(GameInventoryPage.Panel).OfType<GameStackWiring>().FirstOrDefault();
        var doll = shell.PanelControllers?.ControllersOf(GameInventoryPage.Panel).OfType<GamePaperDoll>().FirstOrDefault();
        if (_host.Session is not { } session || page is null || wiring is null || doll is null || shell.SelectionUi is not { } selection || _ui?.Manager is not { } manager)
        {
            foreach (var name in all)
            {
                Check(name, false, $"setup: session={_host.Session is not null} page={page is not null} wiring={wiring is not null} doll={doll is not null} selection={shell.SelectionUi is not null}");
            }

            return;
        }

        var input = manager.Input;
        var drag = input.Drag;
        var split = wiring.Split;
        var inventory = session.State.Self.Inventory;
        var player = inventory.Owner != 0 ? inventory.Owner : session.State.Self.Guid;
        var opened = await OpenPanelAsync(shell, GameInventoryPage.Panel, 14);
        page.ShowContents(player);
        await WaitFor(() => page.PackList.OccupiedCount > 2 && page.PackList.Items.OfType<UiItem>().All(static c => !c.IconPending), 10.0);

        // --- 1, 2: a click selects the stack globally and the toolbar shows its split ---
        // A stack the selection does not hold yet, so the click is what selects it. The hotbar's select rows leave a granted stack selected, and a grant lands at the front of the pack; the selection display runs
        // only on a change (GameSelection.Update), so a click on that stack would show whatever the earlier rows left in the split.
        var heldBefore = selection.Selected;
        var stackCell = VisibleCells(page.PackList).FirstOrDefault(c => c.Quantity > 1 && c.ItemId != heldBefore);
        var stack = stackCell?.ItemId ?? 0u;
        var size = stackCell?.Quantity ?? 0;
        if (stackCell is not null)
        {
            Click(input, stackCell);
        }

        var selected = stackCell is not null && await WaitFor(() => selection.Selected == stack, 5.0);
        Check(selectName, opened && selected && stackCell!.IsSelected, string.Create(CultureInfo.InvariantCulture, $"opened={opened} stack=0x{stack:X8} x{size} selected=0x{selection.Selected:X8} cell_selected={stackCell?.IsSelected}"));
        var shows = selected && split.Shown && selection.FieldState == GameStackSplit.StackStateId && split.EntryBox?.Text == size.ToString(CultureInfo.InvariantCulture) && split.Slider?.Position == 1f;
        var shownThen = string.Create(CultureInfo.InvariantCulture, $"held_before=0x{heldBefore:X8} for_the_stack: shown={split.Shown} state=0x{selection.FieldState:X8} box='{split.EntryBox?.Text}' slider={split.Slider?.Position}");
        if (shows && _framesDirectory is not null)
        {
            HideLightsHud(); // the developer HUD would cover the pack list; the shell's own windows stay
            await Frames(3);
            SaveExtraFrame(PanelFramesPlan.SelectionStackFrame);
            RestoreLightsHud();
        }

        var nonStack = VisibleCells(page.PackList).FirstOrDefault(static c => c.Quantity <= 1);
        if (nonStack is not null)
        {
            Click(input, nonStack);
            await WaitFor(() => selection.Selected == nonStack.ItemId, 5.0);
        }

        var hidesForNonStack = nonStack is null || !split.Shown;
        Check(sliderName, shows && hidesForNonStack, string.Create(CultureInfo.InvariantCulture, $"{shownThen}; for_the_non_stack: state=0x{selection.FieldState:X8} box='{split.EntryBox?.Text}' slider={split.Slider?.Position} name='{selection.NameText}' hidden_for_a_non_stack={hidesForNonStack}"));

        // --- 3: the first empty cell scrolled into view; type 2 into the box (focus, '2', Enter), drag a stack in view to it: a split of 2 ---
        // The environment floaty (0,400) lies over the pack list's lower rows (docs/retail-ui.md 23.11): it is moved up for the drags, put back after.
        var putFloatyBack = await LiftEnvFloatyAsync(shell);
        string? scrollBack;
        try
        {
            var (empty, emptyDetail) = await ScrollPackToAsync(manager, page.PackList, () => FirstEmptyCell(page.PackList));
            var splitCell = empty is null ? null : ReachableCells(manager, page.PackList).FirstOrDefault(static c => c.Quantity > 2);
            stack = splitCell?.ItemId ?? 0u;
            size = splitCell?.Quantity ?? 0;
            uint created = 0;
            if (splitCell is not null && empty is not null)
            {
                Click(input, splitCell);
                await WaitFor(() => selection.Selected == stack, 5.0);
                split.BeginTyping();
                input.Character('2');
                input.KeyDown(DikScanCodes.Return);
                split.EntryBox?.RelinquishFocus();
                var typed = split.SplitSize == 2;
                var before = page.PackDrop.LastAction;
                if (typed)
                {
                    var from = DragCenter(splitCell);
                    var to = DragCenter(empty);
                    input.MouseMove(from.X, from.Y);
                    input.MouseButton(UiMouseButton.Left, true);
                    input.MouseMove(from.X + 14, from.Y + 6);
                    input.MouseMove(to.X, to.Y);
                    await Frames(2);
                    if (_framesDirectory is not null)
                    {
                        await SaveDragSplitFrameAsync(input, drag, to);
                    }

                    input.MouseButton(UiMouseButton.Left, false);
                }

                var move = page.PackDrop.LastAction;
                var confirmed = move is not null && !ReferenceEquals(move, before) && await WaitFor(() => move.IsCompleted, 15.0) && move.Outcome?.Kind == ActionOutcomeKind.Confirmed;
                var smaller = await WaitFor(() => session.State.Objects.TryGet(stack, out var o) && o.StackFields().Stack == size - 2, 5.0);
                created = inventory.Pack.Select(static e => e.Guid).FirstOrDefault(g => g != stack && session.State.Objects.TryGet(g, out var o) && o.StackFields().Stack == 2 && session.State.Objects.TryGet(stack, out var s) && o.Weenie.WeenieClassId == s.Weenie.WeenieClassId);
                Check(splitName, typed && move is { Kind: ActionKind.SplitToContainer, Source: ActionSource.Ui } && confirmed && smaller && created != 0, $"{PackDetail(inventory, page.PackList, empty)} stack=0x{stack:X8} x{size} typed={typed} move={move?.Summary} outcome={move?.Outcome?.Kind} ({move?.Outcome?.Detail}) old_stack_smaller={smaller} new=0x{created:X8}");
            }
            else
            {
                Check(splitName, false, $"setup: {PackDetail(inventory, page.PackList, empty)} scroll: {emptyDetail}; stack under the mouse=0x{stack:X8} x{size} (wants a stack of three or more in view beside the empty cell)");
            }

            // --- 4: the new stack of 2 merged back onto the old one, both in view ---
            await WaitFor(() => drag.Ghosted is null, 5.0);
            var inView = created != 0 && await WaitFor(() => page.PackList.FindItem(created) is { } c && GameDrops.LandsOn(manager, page.PackList, c), 5.0); // wait: the pack list shows the new stack
            var newCell = inView ? page.PackList.FindItem(created) : null;
            var oldCell = page.PackList.FindItem(stack);
            var oldReachable = oldCell is not null && GameDrops.LandsOn(manager, page.PackList, oldCell);
            if (newCell is not null && oldCell is not null && oldReachable)
            {
                DragAlong(input, newCell, oldCell);
                var merge = page.PackDrop.LastAction;
                var merged = merge is { Kind: ActionKind.MergeStack } && await WaitFor(() => merge.IsCompleted, 15.0) && merge.Outcome?.Kind == ActionOutcomeKind.Confirmed;
                var whole = await WaitFor(() => session.State.Objects.TryGet(stack, out var o) && o.StackFields().Stack == size, 5.0);
                Check(mergeName, merged && whole, $"merge={merge?.Summary} outcome={merge?.Outcome?.Kind} ({merge?.Outcome?.Detail}) whole_again={whole}");
            }
            else
            {
                Check(mergeName, false, $"setup: the new stack 0x{created:X8} (under_the_mouse={newCell is not null}) or the old one 0x{stack:X8} (cell={oldCell is not null}, under_the_mouse={oldReachable}) is not in view; {PackDetail(inventory, page.PackList, null)}");
            }
        }
        finally
        {
            scrollBack = await RestorePackViewAsync(manager, page.PackList, putFloatyBack, "s10");
        }

        // --- 5: the first pack item onto the third item's cell lands at index 1 (before it, once it is taken out) ---
        await Frames(30);
        var first = page.PackList.CellAt(0);
        var third = page.PackList.CellAt(2);
        var notBack = scrollBack is null ? string.Empty : $" (the pack list did not scroll back to its first row: {scrollBack})";
        if (first is { IsEmpty: false } && third is { IsEmpty: false })
        {
            var item = first.ItemId;
            DragAlong(input, first, third);
            var move = page.PackDrop.LastAction;
            var confirmed = move is not null && await WaitFor(() => move.IsCompleted, 15.0) && move.Outcome?.Kind == ActionOutcomeKind.Confirmed;
            var at1 = await WaitFor(() => inventory.Pack.Count > 1 && inventory.Pack[1].Guid == item, 5.0);
            Check(placeName, confirmed && at1 && move!.Summary.Contains("placement=1", StringComparison.Ordinal), $"item=0x{item:X8} move={move?.Summary} outcome={move?.Outcome?.Kind} at_index_1={at1}{notBack}");
            var back = session.Actions.MoveToPack(item, player, 0, ActionSource.Host);
            await WaitFor(() => back.IsCompleted, 10.0);
        }
        else
        {
            Check(placeName, false, "setup: the pack list shows fewer than three items" + notBack);
        }

        // --- 6, 7, 8: a chest holding a smock, a pyreal stack and a bowl (placeholders) ---
        await ChestChecksAsync(shell, session, page, doll, split, selection, wieldName, chestSplitName, buttonName);
        await ClosePanelAsync(shell, GameInventoryPage.Panel);
    }

    private async Task ChestChecksAsync(GamePlayScreen shell, IGameSessionView session, GameInventoryPage page, GamePaperDoll doll, GameStackSplit split, GameSelection selection, string wieldName, string chestSplitName, string buttonName)
    {
        if (_host.StandIn is not { } server || _ui?.Manager is not { } manager || shell.Root?.GetChildRecursive(GameContainerPanel.WindowId) is not GameContainerPanel window)
        {
            foreach (var name in (ReadOnlySpan<string>)[wieldName, chestSplitName, buttonName])
            {
                Check(name, false, "setup: no stand-in server levers, UI manager or container window");
            }

            return;
        }

        var input = manager.Input;
        var inventory = session.State.Self.Inventory;
        var peace = session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Host); // ACE refuses a wield from the world outside peace
        await WaitFor(() => peace.IsCompleted, 10.0);
        var placed = server.PlaceChest(StackChestGuid, new Vector3(1.5f, 1.5f, 0f), ("Smock", StandInSmockWcid, 1), ("Pyreal", StandInItemKind.PyrealWcid, 5), ("Bowl", StandInBowlWcid, 1));
        var present = placed is not null && await WaitFor(() => session.State.Objects.Contains(StackChestGuid), 10.0);
        var open = present ? session.Actions.OpenContainer(StackChestGuid, ActionSource.Host) : null;
        var viewed = open is not null && await WaitFor(() => open.IsCompleted, 15.0) && await WaitFor(() => session.State.Containers.Viewed is { Guid: StackChestGuid, IsResolved: true } v && v.Entries.Count >= 3, 10.0);
        var drawn = viewed && await WaitFor(() => window.Visible && window.ItemRow!.OccupiedCount >= 3 && window.ItemRow.Items.OfType<UiItem>().All(static c => !c.IconPending), 10.0);
        uint Find(string name) => session.State.Containers.Viewed?.Entries.Select(static e => e.Guid).FirstOrDefault(g => session.State.Objects.TryGet(g, out var o) && o.Name == name) ?? 0;
        if (!drawn)
        {
            foreach (var name in (ReadOnlySpan<string>)[wieldName, chestSplitName, buttonName])
            {
                Check(name, false, $"setup: chest placed={present} viewed={viewed} drawn={drawn}");
            }

            return;
        }

        // --- 6: the smock onto the shirt slot: GetAndWieldItem; ACE walks, picks it up (the own F74C) and wields it ---
        var smock = Find("Smock");
        var shirt = doll.SlotList(0x100001E2)?.CellAt(0);
        var motionsBefore = 0;
        using (session.Events.Subscribe<ObjectMotionChanged>((in ObjectMotionChanged e) => motionsBefore += e.IsSelf ? 1 : 0))
        {
            if (window.ItemRow!.FindItem(smock) is { } smockCell && shirt is not null)
            {
                DragAlong(input, smockCell, shirt);
            }

            var wield = doll.DropOf(0x100001E2)?.LastAction;
            var confirmed = wield is { Kind: ActionKind.Wield, Source: ActionSource.Ui } && await WaitFor(() => wield.IsCompleted, 20.0) && wield.Outcome?.Kind == ActionOutcomeKind.Confirmed;
            var worn = inventory.TryGetEquipped(smock, out _);
            var gone = session.State.Containers.Viewed?.Entries.All(e => e.Guid != smock) == true;
            Check(wieldName, confirmed && worn && gone && motionsBefore > 0, $"smock=0x{smock:X8} wield={wield?.Summary} outcome={wield?.Outcome?.Kind} ({wield?.Outcome?.Detail}) worn={worn} gone_from_the_chest={gone} own_motions={motionsBefore}");
            if (worn)
            {
                var off = session.Actions.Unwield(smock, ActionSource.Host);
                await WaitFor(() => off.IsCompleted, 10.0);
            }
        }

        // --- 7: one of the chest's pyreals split onto an empty cell of the pack list (an item list: no auto-merge into the pack's own pyreals, so a split, not a merge) ---
        await Frames(30);
        var pyreals = Find("Pyreal");
        var chestCount = session.State.Objects.TryGet(pyreals, out var p) ? p.StackFields().Stack : 0;
        var putFloatyBack = await LiftEnvFloatyAsync(shell);
        string? scrollBack;
        UiItem? emptyCell;
        string emptyDetail;
        bool pyrealReachable;
        ActionHandle? splitMove;
        bool splitOk;
        bool chestSmaller;
        string detail;
        try
        {
            (emptyCell, emptyDetail) = await ScrollPackToAsync(manager, page.PackList, () => FirstEmptyCell(page.PackList));
            var beforeSplit = page.PackDrop.LastAction;
            var pyrealCell = window.ItemRow!.FindItem(pyreals);
            pyrealReachable = pyrealCell is not null && ReferenceEquals(manager.HitTest(DragCenter(pyrealCell).X, DragCenter(pyrealCell).Y), pyrealCell);
            if (pyrealCell is not null && pyrealReachable && emptyCell is not null)
            {
                Click(input, pyrealCell);
                await WaitFor(() => selection.Selected == pyreals, 5.0);
                split.SetAmount(1);
                DragAlong(input, pyrealCell, emptyCell);
            }

            var move = ReferenceEquals(page.PackDrop.LastAction, beforeSplit) ? null : page.PackDrop.LastAction;
            splitMove = move;
            splitOk = move is { Kind: ActionKind.SplitToContainer, Source: ActionSource.Ui } && await WaitFor(() => move.IsCompleted, 20.0) && move.Outcome?.Kind == ActionOutcomeKind.Confirmed;
            chestSmaller = await WaitFor(() => session.State.Objects.TryGet(pyreals, out var left) && left.StackFields().Stack == chestCount - 1, 5.0);
            detail = PackDetail(inventory, page.PackList, emptyCell);
        }
        finally
        {
            scrollBack = await RestorePackViewAsync(manager, page.PackList, putFloatyBack, "s10-chest");
        }

        var notBack = scrollBack is null ? string.Empty : $" (the pack list did not scroll back to its first row: {scrollBack})";
        Check(chestSplitName, splitOk && chestSmaller, $"pyreals=0x{pyreals:X8} x{chestCount} under_the_mouse={pyrealReachable} {detail} scroll: {emptyDetail} move={splitMove?.Summary} outcome={splitMove?.Outcome?.Kind} ({splitMove?.Outcome?.Detail}) chest_stack_one_smaller={chestSmaller}{notBack}");

        // --- 8: the bowl onto the toolbar's inventory button: a pick-up into the player ---
        await Frames(30);
        var bowl = Find("Bowl");
        var button = shell.Toolbar?.GetChildRecursive(GameToolbarPackDrop.InventoryButtonId);
        if (window.ItemRow!.FindItem(bowl) is { } bowlCell && button is not null)
        {
            DragAlong(input, bowlCell, button);
        }

        var wiring = shell.PanelControllers?.ControllersOf(GameInventoryPage.Panel).OfType<GameStackWiring>().FirstOrDefault();
        var pick = wiring?.PackDrop?.LastAction;
        var picked = pick is { Source: ActionSource.Ui } && await WaitFor(() => pick.IsCompleted, 20.0) && pick.Outcome?.Kind == ActionOutcomeKind.Confirmed;
        var inPack = inventory.Find(bowl).Held;
        Check(buttonName, picked && inPack && session.State.Containers.Viewed?.Entries.All(e => e.Guid != bowl) == true, $"bowl=0x{bowl:X8} move={pick?.Summary} outcome={pick?.Outcome?.Kind} ({pick?.Outcome?.Detail}) in_pack={inPack}");

        var close = session.Actions.CloseContainer(StackChestGuid, ActionSource.Host);
        await WaitFor(() => close.IsCompleted, 10.0);
    }

    private static IEnumerable<UiItem> VisibleCells(UiItemList list, bool includeEmpty = false)
    {
        var box = list.ScreenBox;
        foreach (var cell in list.Items.OfType<UiItem>())
        {
            var (x, y) = DragCenter(cell);
            if ((includeEmpty || !cell.IsEmpty) && cell.IsShown && box.X0 <= x && x < box.X1 && box.Y0 <= y && y < box.Y1)
            {
                yield return cell;
            }
        }
    }

    /// <summary>The filled cells of <paramref name="list"/> in its box that the mouse finds at their centres.</summary>
    private static IEnumerable<UiItem> ReachableCells(UiElementManager manager, UiItemList list) => VisibleCells(list).Where(c => GameDrops.LandsOn(manager, list, c));

    /// <summary>The list's first empty cell: it has one cell per slot of the open container (ItemList_UpdateContainerListSize 11.6096 0x004E4670), the filled ones first.</summary>
    private static UiItem? FirstEmptyCell(UiItemList list) => list.Items.OfType<UiItem>().FirstOrDefault(static c => c.IsEmpty);

    private static string PackDetail(PlayerInventory inventory, UiItemList list, UiItem? empty)
    {
        var first = FirstEmptyCell(list);
        var index = first is null ? -1 : IndexOf(list, first);
        return string.Create(CultureInfo.InvariantCulture, $"pack={inventory.Pack.Count} cells={list.CellCount} first_empty={index} empty_cell={empty is not null} scroll_y={list.ScrollY}");
    }

    private static int IndexOf(UiItemList list, UiElement cell)
    {
        for (var i = 0; i < list.Items.Count; i++)
        {
            if (ReferenceEquals(list.Items[i], cell))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Brings the cell <paramref name="pick"/> names into the pack list's view, where the mouse finds it, with the list's own scroll bar: a click a step on an arrow (<c>UIElement_Scrollbar::HandleMoveSteps</c>, 11.6096
    /// 0x004711F0, a row a step), the bottom one while the cell lies below the view and the top one while above, at most the list's row count of steps. Null with why when no cell is picked, an arrow is missing or covered, a click does not
    /// move the view, the steps run out, or something else lies over the cell.
    /// </summary>
    private async Task<(UiItem? Cell, string Detail)> ScrollPackToAsync(UiElementManager manager, UiItemList list, Func<UiItem?> pick)
    {
        var bar = list.GetScrollbar(horizontal: false);
        for (var step = 0; ; step++)
        {
            if (pick() is not { } cell)
            {
                return (null, $"no cell to show (steps={step})");
            }

            var (x, y) = DragCenter(cell);
            var box = list.ScreenBox;
            var index = IndexOf(list, cell);
            if (cell.IsShown && box.Y0 <= y && y < box.Y1)
            {
                var under = manager.HitTest(x, y);
                return GameDrops.LandsOn(manager, list, cell)
                    ? (cell, string.Create(CultureInfo.InvariantCulture, $"cell {index} in view after {step} steps"))
                    : (null, string.Create(CultureInfo.InvariantCulture, $"cell {index} at ({x},{y}) is under 0x{under?.ElementId ?? 0:X8} {under?.GetType().Name} (steps={step})"));
            }

            if (step >= list.Rows)
            {
                return (null, string.Create(CultureInfo.InvariantCulture, $"cell {index} not in view after {step} steps (rows={list.Rows} scroll_y={list.ScrollY})"));
            }

            // The scroll bar's increment button is its top arrow (a line toward the start), the decrement button its bottom one.
            var down = y >= box.Y1;
            var arrowId = bar is null ? 0u : down ? bar.DecrementButtonId : bar.IncrementButtonId;
            var arrow = arrowId == 0 ? null : bar!.GetChildRecursive(arrowId);
            var which = down ? "bottom" : "top";
            if (arrow is null)
            {
                return (null, string.Create(CultureInfo.InvariantCulture, $"the pack list has no {which} scroll arrow (bar={bar is not null} id=0x{arrowId:X8})"));
            }

            var (ax, ay) = DragCenter(arrow);
            if (!IsWithin(manager.HitTest(ax, ay), arrow))
            {
                return (null, string.Create(CultureInfo.InvariantCulture, $"the {which} scroll arrow at ({ax},{ay}) is covered"));
            }

            var before = list.ScrollY;
            Click(manager.Input, arrow);
            await Frames(2);
            if (list.ScrollY == before)
            {
                return (null, string.Create(CultureInfo.InvariantCulture, $"a click on the {which} scroll arrow left the view at {before} (step {step})"));
            }
        }
    }

    /// <summary>Scrolls the pack list back to its first row; null, or why it did not, logged as a warning under <paramref name="row"/>.</summary>
    private async Task<string?> ScrollPackBackAsync(UiElementManager manager, UiItemList list, string row)
    {
        var (top, detail) = await ScrollPackToAsync(manager, list, () => list.CellAt(0));
        if (top is not null)
        {
            return null;
        }

        Log.Warn(LogCategory, row + ": the pack list did not scroll back to its first row", ("scroll", detail));
        return detail;
    }

    /// <summary>Scrolls the pack list back to its first row and puts the environment floaty back, even when the scroll throws; null, or why the scroll did not.</summary>
    private async Task<string?> RestorePackViewAsync(UiElementManager manager, UiItemList list, Action putFloatyBack, string row)
    {
        string? notBack;
        try
        {
            notBack = await ScrollPackBackAsync(manager, list, row);
        }
        finally
        {
            putFloatyBack();
        }

        await Frames(2);
        return notBack;
    }

    private static bool IsWithin(UiElement? hit, UiElement element)
    {
        for (var e = hit; e is not null; e = e.Parent)
        {
            if (ReferenceEquals(e, element))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Moves the environment floaty up out of the pack list's way, as the trade rows do; the action returned puts it back.</summary>
    private async Task<Action> LiftEnvFloatyAsync(GamePlayScreen shell)
    {
        if (shell.Root?.GetChildRecursive(GameContainerPanel.WindowId)?.Parent is not { } floaty)
        {
            Log.Warn(LogCategory, "the environment floaty was not found, so it stays where it is over the pack list's lower rows", ("window", $"0x{GameContainerPanel.WindowId:X8}"));
            return static () => { };
        }

        var (x0, y0) = (floaty.Box.X0, floaty.Box.Y0);
        floaty.MoveTo(95, 20);
        await Frames(2);
        return () => floaty.MoveTo(x0, y0);
    }

    /// <summary>
    /// Saves <see cref="PanelFramesPlan.DragSplitFrame"/> while the split is carried over <paramref name="at"/>, with the developer HUD hidden. The drag composes an icon still decoding only on the next pointer move
    /// (<see cref="UiDrag.IconPending"/>), so once the decodes are done one move a pixel over, inside the same cell, composes it; then the UI paints the icon and the ghosted source cell before the save. The pointer
    /// is put back on <paramref name="at"/> before the release, so the release lands where it does without frames.
    /// </summary>
    private async Task SaveDragSplitFrameAsync(UiInputRouter input, UiDrag drag, (int X, int Y) at)
    {
        const double settleSeconds = 5.0;
        HideLightsHud(); // the developer HUD would cover the pack list; the shell's own windows stay
        try
        {
            var decoded = await WaitFor(() => _ui is { } ui && ui.Images.PendingCount == 0, settleSeconds);
            var nudged = drag.IconPending;
            if (nudged)
            {
                input.MouseMove(at.X + 1, at.Y);
            }

            var painted = await WaitFor(() => !drag.IconPending && _ui is { } ui && ui.Images.PendingCount == 0 && !ui.Compositor.HasPendingWork && !ui.Compositor.HasChangesToCopy, settleSeconds);
            if (!decoded || !painted)
            {
                Log.Warn(
                    LogCategory,
                    $"{PanelFramesPlan.DragSplitFrame}: the UI did not finish painting the carried split within {settleSeconds.ToString(CultureInfo.InvariantCulture)} s; the frame is saved as it is",
                    ("images_decoded", decoded),
                    ("icon_pending", drag.IconPending),
                    ("nudged", nudged),
                    ("images_pending", _ui?.Images.PendingCount),
                    ("paint_pending", _ui?.Compositor.HasPendingWork),
                    ("copy_pending", _ui?.Compositor.HasChangesToCopy));
            }

            await Frames(2); // the uploaded tiles and the hidden HUD reach the drawn picture
            SaveExtraFrame(PanelFramesPlan.DragSplitFrame);
            input.MouseMove(at.X, at.Y); // always: the OS cursor over the visible window can move the router's mouse during the waits
        }
        finally
        {
            RestoreLightsHud();
        }
    }

    private static void Click(UiInputRouter input, UiElement element)
    {
        var (x, y) = DragCenter(element);
        input.MouseMove(x, y);
        input.MouseButton(UiMouseButton.Left, true);
        input.MouseButton(UiMouseButton.Left, false);
    }

    private static void DragAlong(UiInputRouter input, UiElement source, UiElement target)
    {
        var from = DragCenter(source);
        var to = DragCenter(target);
        input.MouseMove(from.X, from.Y);
        input.MouseButton(UiMouseButton.Left, true);
        input.MouseMove(from.X + 14, from.Y + 6);
        input.MouseMove(to.X, to.Y);
        input.MouseButton(UiMouseButton.Left, false);
    }
}

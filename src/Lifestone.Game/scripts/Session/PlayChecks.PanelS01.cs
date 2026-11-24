using System.Globalization;
using Godot;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Data.Ui;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S01 (target-use): Use one item on another: target mode 3 (tool mode), the target-mode pointers, the busy pointer. This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
public sealed partial class PlayChecks
{
    private const uint S01ChestGuid = 0x80000E21;

    /// <summary>
    /// Using one item on another on the stand-in (docs/retail-ui.md, "Using one item on another"): a stand-in key double clicked in the pack asks for a target (the use-target mode, the spew box's line, the
    /// target pointer); the pointer reads the chest under it in the world and empty space beside it; a click on the chest uses the key on it (one UseOnTarget from the UI, the busy pointer until its UseDone, the
    /// chest unlocked); Escape ends the mode with nothing sent; and the key used on the player is refused by the client. The key and the chest are the stand-in's placeholders (<c>TODO(m5-6-standin-key)</c>).
    /// </summary>
    private async Task PanelS01ChecksAsync(GamePlayScreen shell)
    {
        const string askName = "a-tool-double-clicked-in-the-pack-asks-for-a-target";
        const string pointerName = "the-target-pointer-reads-what-is-under-it";
        const string clickName = "a-click-on-the-chest-uses-the-key-on-it";
        const string escapeName = "escape-ends-the-target-mode-and-sends-nothing";
        const string selfName = "the-tool-used-on-yourself-is-refused-by-the-client";
        string[] all = [askName, pointerName, clickName, escapeName, selfName];
        var use = shell.PanelControllers?.ControllersOf(GameInventoryPage.Panel).OfType<GameItemUse>().FirstOrDefault();
        var page = shell.PanelControllers?.ControllersOf(GameInventoryPage.Panel).OfType<GameInventoryPage>().FirstOrDefault();
        if (_host.StandIn is not { } server || _host.Session is not { } session || _ui?.Manager is not { } manager || use is null || page is null || _mode.Rig is not { } rig || _services.Dats is not { } dats)
        {
            foreach (var name in all)
            {
                Check(name, false, $"setup: stand_in={_host.StandIn is not null} session={_host.Session is not null} ui={_ui?.Manager is not null} item_use={use is not null} page={page is not null} rig={_mode.Rig is not null}");
            }

            return;
        }

        var cursors = new UiCursors(dats);
        uint Image(uint cursorEnum) => cursors.TryGet(cursorEnum, out var c) ? c.ImageId : 0;
        var target = manager.TargetMode;
        var state = manager.CursorState;

        // --- setup: a locked stand-in chest 3 m ahead and a stand-in key in the pack ---
        var placed = server.PlaceChest(S01ChestGuid, new System.Numerics.Vector3(0f, 3f, 0f));
        await WaitFor(() => session.State.Objects.Contains(S01ChestGuid), 10.0);
        server.LockChest(S01ChestGuid);
        var locked = await WaitFor(() => session.State.Objects.TryGet(S01ChestGuid, out var o) && o.Locked == true, 10.0);
        Visit.Items = StandInServer.WithKey(Visit.Items);
        var spawn = session.Tools.SpawnItem(StandInServer.KeyWcid, 1, ActionSource.Host);
        await WaitFor(() => spawn.IsCompleted, 10.0);
        var key = spawn.Result?.Guid ?? 0;
        await WaitFor(() => key != 0 && session.State.Objects.TryGet(key, out var k) && k.Weenie.Usable is not null, 10.0);
        var opened = await OpenPanelAsync(shell, GameInventoryPage.Panel, 8);
        page.ShowContents(session.State.Self.Guid);
        await Frames(4);
        var keyCell = key == 0 ? null : page.PackList.FindItem(key);
        if (placed is null || !locked || key == 0 || !opened || keyCell is null)
        {
            foreach (var name in all)
            {
                Check(name, false, $"setup: placed={placed is not null} locked={locked} key=0x{key:X8} spawn={spawn.Outcome?.Kind}:{spawn.Outcome?.Detail} page_opened={opened} key_cell={keyCell is not null}");
            }

            if (placed is not null)
            {
                server.Remove(S01ChestGuid);
            }

            await ClosePanelAsync(shell, GameInventoryPage.Panel);
            return;
        }

        // --- 1. the double click asks for a target; the pointer, moved off the key's cell to empty world space, is the use-target pointer ---
        // (over the key's own cell the pointer reads the key: UpdateCursorState 11.6096 0x005653D0 picks 40 or 41 there, never 39)
        var keyName = session.State.Objects.TryGet(key, out var keyObject) ? keyObject.Name : "?";
        var picking = _mode.Picking;
        await S01DoubleClickAsync(manager, keyCell);
        var askLine = "Choose a target for the " + keyName;
        var spewHas = shell.Chat?.Spew?.Lines.Contains(askLine) == true;
        var askEmpty = S01EmptyWorldSpot(manager, picking);
        await Frames(2);
        var askOk = target.Mode == UiTargetModeKind.UseTarget && use.TargetingObject == key && use.LastMessage == askLine && spewHas && askEmpty is not null
            && state.FoundObject == 0 && state.CursorEnum == ItemUseRules.CursorUseTarget
            && manager.Cursor.DefaultCursorDid == Image(ItemUseRules.CursorUseTarget) && Image(ItemUseRules.CursorUseTarget) != 0;
        Check(askName, askOk, string.Create(CultureInfo.InvariantCulture, $"mode={target.Mode} targeting=0x{use.TargetingObject:X8} line='{use.LastMessage}' spew={spewHas} empty_spot={askEmpty} client_active={manager.Input.ClientActive} found=0x{state.FoundObject:X8} cursor_enum={state.CursorEnum} default_did=0x{manager.Cursor.DefaultCursorDid:X8} want=0x{Image(ItemUseRules.CursorUseTarget):X8} os_cursor=0x{_ui.Cursor.Current?.Did ?? 0:X8}"));
        if (askOk && _framesDirectory is not null)
        {
            HideLightsHud();
            await Frames(3);
            SaveExtraFrame(PanelFramesPlan.TargetModeFrame);
            RestoreLightsHud();
        }

        // --- 2. the pointer over the chest and over empty space (the page is closed by its toggle: no press, so the mode stays) ---
        shell.PanelHost?.Toggle(GameInventoryPage.Panel);
        await Frames(2);
        var window = new Vector2(_ui.LogicalSize.X, _ui.LogicalSize.Y);
        var lookSteps = 0;
        // A spot over the world inside the chest's projected box where the pick names the chest, and names it 6 px away on every side too: the player's figure stands
        // between the camera and the chest and may cover part of it (retail picks her there too), so a spot on her outline could pick either. Scanned from the top,
        // the part of the chest farthest from her, on a 6 px grid.
        bool PicksChest(int x, int y) => x > 0 && x < window.X && y > 0 && y < window.Y && picking.TryPick(x, y, out var under) && under == S01ChestGuid;
        (int X, int Y)? SpotOnChest()
        {
            if (!picking.TryProject(S01ChestGuid, out var rect, out var inView) || !inView)
            {
                return null;
            }

            for (var y = (int)MathF.Ceiling(rect.Y) + 6; y < rect.Y + rect.Height - 6; y += 6)
            {
                for (var x = (int)MathF.Ceiling(rect.X) + 6; x < rect.X + rect.Width - 6; x += 6)
                {
                    if (!PicksChest(x, y) || !PicksChest(x - 6, y) || !PicksChest(x + 6, y) || !PicksChest(x, y - 6) || !PicksChest(x, y + 6))
                    {
                        continue;
                    }

                    manager.Input.MouseMove(x, y);
                    if (manager.Input.IsMouseOverWorld)
                    {
                        return (x, y);
                    }
                }
            }

            return null;
        }

        // The chase camera eases toward each look step over several frames (the retail mouse sensitivity of 0.25, CInputManager::CInputManager 11.6096 0x00432430, makes each step small),
        // so a spot is judged only once the chest's projection has stopped moving: less than 1 px between two frames, waited for at most 1.0 s ("camera-settled").
        Vector2? lastCentre = null;
        bool CameraSettled()
        {
            Vector2? centre = picking.TryProject(S01ChestGuid, out var rect, out _) ? new Vector2(rect.X + (rect.Width / 2f), rect.Y + (rect.Height / 2f)) : null;
            var still = centre is { } now && lastCentre is { } before && now.DistanceTo(before) < 1f;
            lastCentre = centre;
            return still;
        }

        (int X, int Y)? spot = null;
        var unsettled = 0;
        for (var steps = 0; steps < 60 && manager.Input.ClientActive; steps++)
        {
            lastCentre = null;
            var settled = await WaitFor(CameraSettled, 1.0);
            if (!settled)
            {
                unsettled++;
            }
            else if (SpotOnChest() is { } at)
            {
                spot = at;
                break;
            }

            rig.Controller.OnMouseLook(6f, 0f);
            lookSteps++;
        }

        await Frames(2);
        var overChest = state.FoundObject == S01ChestGuid && state.CursorEnum == ItemUseRules.CursorUseTargetCompatible && manager.Cursor.DefaultCursorDid == Image(ItemUseRules.CursorUseTargetCompatible);
        var chestDetail = string.Create(CultureInfo.InvariantCulture, $"client_active={manager.Input.ClientActive} spot={spot} found=0x{state.FoundObject:X8} enum={state.CursorEnum} look_steps={lookSteps} camera_unsettled={unsettled}");
        var empty = S01EmptyWorldSpot(manager, picking);
        await Frames(2);
        var overNothing = empty is not null && state.FoundObject == 0 && state.CursorEnum == ItemUseRules.CursorUseTarget;
        Check(pointerName, spot is not null && overChest && overNothing, chestDetail + string.Create(CultureInfo.InvariantCulture, $" empty_spot={empty} empty_found=0x{state.FoundObject:X8} empty_enum={state.CursorEnum}"));

        // --- 3. the click on the chest uses the key on it ---
        var sendsBefore = use.ToolSends;
        ActionHandle? sent = null;
        var busyDuring = false;
        var clickPick = "no spot";
        var clickAt = spot;
        if (clickAt is { } aim)
        {
            clickPick = picking.TryPick(aim.X, aim.Y, out var clickGuid) ? $"0x{clickGuid:X8}" : "nothing";
            if (clickGuid != S01ChestGuid)
            {
                clickAt = null; // the click goes only where its pick, read in the click's own frame, names the chest: the row fails by name with nothing sent
            }
        }

        if (clickAt is { } click)
        {
            // Through the router, as the Godot feed sends a click: its press marks the target mode to end after the click (ClientUISystem::OnAction). The world element takes the
            // mouse capture and hears the press, so a focus held before the click survives it: UIElementManager::MouseDownEvent (11.6096 0x0045DC40) gives the focus up only when
            // nothing captures or hears the press, and UIElement_SmartBoxWrapper::MouseDown (0x004E6390) and UIElement::MouseDown (0x00460FF0) leave the focus alone. Row 4 meets it.
            manager.Input.MouseMove(click.X, click.Y);
            manager.Input.MouseButton(UiMouseButton.Left, down: true);
            manager.Input.MouseButton(UiMouseButton.Left, down: false);
            sent = use.ToolSends == sendsBefore + 1 ? use.LastHandle : null;
            busyDuring = manager.Busy.IsBusy && state.CursorEnum is ItemUseRules.CursorBusy or ItemUseRules.CursorBusyOver;
        }

        var done = sent is not null && await WaitFor(() => sent.IsCompleted, 10.0);
        var unlocked = await WaitFor(() => session.State.Objects.TryGet(S01ChestGuid, out var o) && o.Locked == false, 5.0);
        await Frames(2);
        var unlockLine = ChatLines6(session).Any(static l => l.Text.EndsWith(" has been unlocked.\n", StringComparison.Ordinal));
        Check(
            clickName,
            sent is { Kind: ActionKind.UseOnTarget, Source: ActionSource.Ui } && busyDuring && done && unlocked && unlockLine && !manager.Busy.IsBusy && !target.Active,
            string.Create(CultureInfo.InvariantCulture, $"click_pick={clickPick} sent={sent?.Kind}:{sent?.Source} busy_during={busyDuring} outcome={sent?.Outcome?.Kind}:{sent?.Outcome?.Detail} unlocked={unlocked} line={unlockLine} busy_after={manager.Busy.Count} mode={target.Mode} enum={state.CursorEnum}"));

        // --- 4. Escape ends the mode, nothing sent; the mouse is still on the key's cell, so the pointer is the default one over an object ---
        // Escape gives up a held focus before it ends a target mode (ClientUISystem::OnAction, 11.6096 0x00565930). A button an earlier check clicked keeps the focus
        // (UIElement_Scrollable::MouseDown 0x004741C0 takes it in an activatable window), and the world click of row 3 leaves it held; so when an element holds the focus
        // here, the first Escape gives it up with the mode still on and nothing sent, and the second ends the mode.
        var keys = shell.PanelControllers?.WorldKeys;
        await OpenPanelAsync(shell, GameInventoryPage.Panel, 6);
        var ready4 = await WaitFor(() => manager.Now >= use.ReadyAt, 1.0); // the 0.2 s repeat guard (ItemHolder::m_timeLastUsed)
        keyCell = page.PackList.FindItem(key);
        var entered = false;
        if (keyCell is not null)
        {
            await S01DoubleClickAsync(manager, keyCell);
            entered = target.Mode == UiTargetModeKind.UseTarget;
        }

        var sendsAtEscape = use.ToolSends;
        var focusHeld = manager.FocusElement is { } holder ? $"0x{holder.ElementId:X8} {holder.GetType().Name}" : "none";
        var focusStep = "none held";
        var focusOk = true;
        if (manager.FocusElement is not null)
        {
            var takenFocus = manager.Input.KeyDown(DikScanCodes.Escape);
            manager.Input.KeyUp(DikScanCodes.Escape);
            await Frames(2);
            focusOk = takenFocus && keys?.LastEscapeStep == WorldEscapeStep.RelinquishFocus && manager.FocusElement is null && target.Mode == UiTargetModeKind.UseTarget && use.ToolSends == sendsAtEscape;
            focusStep = $"{keys?.LastEscapeStep}:taken={takenFocus}:focus_after={(manager.FocusElement is null ? "none" : "held")}:mode_after={target.Mode}:sends={use.ToolSends - sendsAtEscape}";
        }

        var taken = manager.Input.KeyDown(DikScanCodes.Escape);
        manager.Input.KeyUp(DikScanCodes.Escape);
        await Frames(2);
        var modeStep = keys?.LastEscapeStep;
        Check(
            escapeName,
            entered && focusOk && taken && modeStep == WorldEscapeStep.EndTargetMode && !target.Active && use.ToolSends == sendsAtEscape && state.FoundObject == key && state.CursorEnum == ItemUseRules.CursorDefaultOver,
            string.Create(CultureInfo.InvariantCulture, $"ready={ready4} entered={entered} focus_held={focusHeld} focus_step={focusStep} mode_step={modeStep} taken={taken} mode={target.Mode} sends={use.ToolSends - sendsAtEscape} found=0x{state.FoundObject:X8} enum={state.CursorEnum}"));

        // --- 5. the key on yourself (the path the paperdoll figure and the select-self key take) is refused ---
        var ready5 = await WaitFor(() => manager.Now >= use.ReadyAt, 1.0);
        keyCell = page.PackList.FindItem(key);
        var entered5 = false;
        if (keyCell is not null)
        {
            await S01DoubleClickAsync(manager, keyCell);
            entered5 = target.Mode == UiTargetModeKind.UseTarget;
        }

        var sendsAtSelf = use.ToolSends;
        target.SelectSelf(session.State.Self.Guid, static _ => { });
        await Frames(2);
        var selfLine = "Cannot use the " + keyName + " on yourself";
        Check(selfName, entered5 && use.LastMessage == selfLine && use.ToolSends == sendsAtSelf && !target.Active, $"ready={ready5} entered={entered5} line='{use.LastMessage}' want='{selfLine}' sends={use.ToolSends - sendsAtSelf} mode={target.Mode}");

        server.Remove(S01ChestGuid);
        await ClosePanelAsync(shell, GameInventoryPage.Panel);
    }

    /// <summary>
    /// Moves the mouse to the first point of a 20 px grid that is over the world (no window, the client active) where the click's pick finds nothing; null when there is none.
    /// </summary>
    private static (int X, int Y)? S01EmptyWorldSpot(UiElementManager manager, Lifestone.Game.Player.WorldPicking picking)
    {
        var (w, h) = manager.DisplaySize;
        for (var y = 20; y < h - 20; y += 20)
        {
            for (var x = 20; x < w - 20; x += 20)
            {
                manager.Input.MouseMove(x, y);
                if (manager.Input.IsMouseOverWorld && !picking.TryPick(x, y, out _))
                {
                    return (x, y);
                }
            }
        }

        return null;
    }

    /// <summary>A double click on an item cell through the router, as the Godot feed sends it.</summary>
    private async Task S01DoubleClickAsync(UiElementManager manager, UiElement cell)
    {
        var box = cell.ScreenBox;
        manager.Input.MouseMove((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        manager.Input.MouseButton(UiMouseButton.Left, down: true, doubleClick: true);
        manager.Input.MouseButton(UiMouseButton.Left, down: false);
        await Frames(2);
    }
}

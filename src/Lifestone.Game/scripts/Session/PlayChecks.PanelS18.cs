using System.Globalization;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S18 (radar-windows): the radar's blip tooltip, coordinates and lock, the window locks, the combat boxes' tooltips (docs/retail-ui.md section 21.4). This file is the slice's alone:
// its play checks on the stand-in, run by PlayChecks.Panels.cs after the built pages' checks. Every row restores what it changed (the mouse, the selection, the option words, the radar's place, the
// combat window's mode).
public sealed partial class PlayChecks
{
    private const string S18TooltipName = "the-radar-names-the-blip-under-the-mouse";
    private const string S18SelectName = "a-click-on-a-blip-selects-its-object";
    private const string S18LeaveName = "the-radar-tooltip-ends-when-the-mouse-leaves";
    private const string S18CoordsName = "the-radar-shows-the-players-coordinates";
    private const string S18CoordsOptionName = "the-coordinates-follow-their-option";
    private const string S18UnlockedName = "the-unlocked-radar-shows-its-lock-and-moves-by-its-handle";
    private const string S18LockName = "the-lock-button-locks-every-window-and-the-server-keeps-it";
    private const string S18LockedMoveName = "a-locked-window-does-not-move";
    private const string S18UnlockName = "the-lock-button-unlocks-again";
    private const string S18CombatName = "the-combat-boxes-show-their-help-tooltips";

    /// <summary>
    /// The radar and the UI lock on the stand-in: the portal's blip names the radar's tooltip and a click on it selects the portal; the strip shows the body's coordinates and follows its option;
    /// the unlocked radar shows its lock and its move handle; the lock button locks every framed window (the stand-in keeps the bit) and unlocks them again; the combat boxes' help tooltips.
    /// </summary>
    private async Task PanelS18ChecksAsync(GamePlayScreen shell)
    {
        string[] names = [S18TooltipName, S18SelectName, S18LeaveName, S18CoordsName, S18CoordsOptionName, S18UnlockedName, S18LockName, S18LockedMoveName, S18UnlockName, S18CombatName];
        var manager = _ui?.Manager;
        var session = _ui?.Session;
        var locks = shell.PanelControllers?.WindowLocks;
        if (manager is null || session is null || shell.RadarUi is not { Window: { } window } radar || locks is null || shell.Options is not { } options || _host.StandIn is not { } server)
        {
            foreach (var name in names)
            {
                Check(name, false, $"missing: manager={manager is not null} session={session is not null} radar={shell.RadarUi?.Window is not null} locks={locks is not null} options={shell.Options is not null} stand-in={_host.StandIn is not null}");
            }

            return;
        }

        var restingMouse = (X: 1, Y: 599);
        async Task MouseTo(int x, int y)
        {
            manager.Input.MouseMove(x, y);
            await Frames(2);
        }

        async Task ClickAt(int x, int y)
        {
            manager.Input.MouseMove(x, y);
            await Frames(2);
            manager.Input.MouseMove(x, y); // again in the press's frame (the OS cursor may have moved the router's mouse)
            manager.Input.MouseButton(UiMouseButton.Left, true);
            manager.Input.MouseButton(UiMouseButton.Left, false);
            await Frames(2);
        }

        async Task Press(UiElement element)
        {
            var box = element.ScreenBox;
            await ClickAt((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        }

        // 1-3: the blip under the mouse, the click, the mouse leaving.
        var portal = radar.Blips.FirstOrDefault(b => b.Guid == PortalGuid);
        session.State.Objects.TryGet(PortalGuid, out var portalObject);
        if (portal.Guid == PortalGuid && portalObject is not null)
        {
            var at = (X: window.ScreenBox.X0 + portal.X, Y: window.ScreenBox.Y0 + portal.Y);
            await MouseTo(at.X, at.Y);
            var named = false;
            for (var i = 0; i < 120 && !named; i++)
            {
                await Frames(1);
                named = radar.ObjectUnderMouse == PortalGuid && ReferenceEquals(manager.Input.TooltipOwner, window) && manager.Input.TooltipElement is not null;
            }

            var wantText = UiStringRef.FromPlainText(portalObject.Name);
            Check(S18TooltipName, named && window.TooltipText == wantText, $"under={radar.ObjectUnderMouse:X8} text='{window.TooltipText?.Literal}' want='{portalObject.Name}' owner={manager.Input.TooltipOwner?.ElementId:X8} open={manager.Input.TooltipElement is not null}");
            if (named && _framesDirectory is not null)
            {
                await SaveTooltipFrameAsync(PanelFramesPlan.RadarTooltipFrame, () => radar.ObjectUnderMouse == PortalGuid && ReferenceEquals(manager.Input.TooltipOwner, window) && manager.Input.TooltipElement is not null);
            }

            var selection = shell.SelectionUi;
            var before = selection?.Selected ?? 0;
            await ClickAt(at.X, at.Y);
            var selected = false;
            for (var i = 0; i < 10 && !selected; i++)
            {
                await Frames(1);
                selected = selection?.Selected == PortalGuid;
            }

            Check(S18SelectName, selected, $"selected={selection?.Selected:X8} want={PortalGuid:X8}");
            if (selection?.SelectRequester is { } requester && before != PortalGuid)
            {
                requester(before);
            }

            await MouseTo(restingMouse.X, restingMouse.Y);
            await Frames(4);
            var gone = radar.ObjectUnderMouse == 0 && !window.TooltipsOn && !(ReferenceEquals(manager.Input.TooltipOwner, window) && manager.Input.TooltipElement is not null);
            Check(S18LeaveName, gone, $"under={radar.ObjectUnderMouse:X8} tooltips_on={window.TooltipsOn} open={manager.Input.TooltipElement is not null}");
        }
        else
        {
            foreach (var name in (ReadOnlySpan<string>)[S18TooltipName, S18SelectName, S18LeaveName])
            {
                Check(name, false, $"the stand-in portal 0x{PortalGuid:X8} has no blip on the radar (blips={radar.Blips.Count})");
            }
        }

        // 4-5: the coordinates strip.
        string WantCoords() =>
            radar.PlayerProvider() is { } body && JournalRules.TryGetMapLocation(body.CellId, out var x, out var y) ? RadarRules.CoordinatesText(x, y) : string.Empty;

        var strip = radar.CoordinatesText;
        var want = WantCoords();
        Check(S18CoordsName, strip is not null && want.Length > 0 && strip.IsShown && strip.Text == want, $"text='{strip?.Text}' want='{want}' shown={strip?.IsShown}");
        var coordsOff = options.TrySet(PlayerOptionTable.CoordinatesOnRadar, false);
        options.SaveToServer(force: false); // CoordinatesOnRadar waits for the 0x01A1, which an Apply would send
        await Frames(10);
        var hidden = strip?.IsShown == false;
        await Frames(20); // the stand-in stores the words with the tick
        var storedOff = server.StoredOptions is { } off && (off.One & PlayerOptionTable.CoordinatesOnRadar.Mask) == 0;
        var coordsOn = options.TrySet(PlayerOptionTable.CoordinatesOnRadar, true);
        options.SaveToServer(force: false);
        await Frames(10);
        if (!coordsOn && !options.Get(PlayerOptionTable.CoordinatesOnRadar))
        {
            var restored = options.TrySet(PlayerOptionTable.CoordinatesOnRadar, true); // the option back on for later checks; this row still fails on the refused set
            Log.Warn(LogCategory, "the coordinates option was not set back on; one more set", ("restored", restored));
        }

        Check(S18CoordsOptionName, coordsOff && hidden && storedOff && coordsOn && strip?.IsShown == true && strip.Text == WantCoords(), $"off={coordsOff} hidden={hidden} stored_off={storedOff} on={coordsOn} shown={strip?.IsShown} text='{strip?.Text}'");

        // 6: unlocked: the lock button's unlocked state, the move handle, every window's bars; a drag of the handle moves the radar.
        bool LookIs(bool locked)
        {
            foreach (var (set, w) in locks.Found)
            {
                foreach (var id in set.Bars)
                {
                    if (w.GetChildRecursive(id)?.Visible != !locked)
                    {
                        return false;
                    }
                }

                foreach (var id in set.LockedFields)
                {
                    if (w.GetChildRecursive(id)?.Visible != locked)
                    {
                        return false;
                    }
                }
            }

            return locks.Locked == locked && radar.LockButton?.State == (locked ? GameRadar.LockedState : GameRadar.UnlockedState) && radar.DragButton?.Visible == !locked;
        }

        var unlockedLook = LookIs(false);
        var moved = false;
        var place = (window.Box.X0, window.Box.Y0);
        if (radar.DragButton is { } handle)
        {
            var hb = handle.ScreenBox;
            var (hx, hy) = ((hb.X0 + hb.X1) / 2, (hb.Y0 + hb.Y1) / 2);
            manager.Input.MouseMove(hx, hy);
            await Frames(2);
            manager.Input.MouseButton(UiMouseButton.Left, true);
            await Frames(1);
            manager.Input.MouseMove(hx - 10, hy);
            await Frames(1);
            manager.Input.MouseButton(UiMouseButton.Left, false);
            await Frames(2);
            moved = window.Box.X0 == place.X0 - 10 && window.Box.Y0 == place.Y0;
            window.MoveTo(place.X0, place.Y0);
            await MouseTo(restingMouse.X, restingMouse.Y);
        }

        Check(S18UnlockedName, unlockedLook && moved, $"look={unlockedLook} moved={moved} button_state={radar.LockButton?.State:X8} handle_shown={radar.DragButton?.Visible} windows={locks.Found.Count}");

        // 7-9: the lock button locks, a locked window stays put, the button unlocks.
        if (radar.LockButton is not { } lockButton)
        {
            foreach (var name in (ReadOnlySpan<string>)[S18LockName, S18LockedMoveName, S18UnlockName])
            {
                Check(name, false, "the radar has no lock button");
            }
        }
        else
        {
            await Press(lockButton);
            var lockedLook = LookIs(true);
            await Frames(20);
            var storedLock = server.StoredOptions is { } on && (on.Two & WindowLockRules.LockUiMask) != 0;
            Check(S18LockName, lockedLook && storedLock, $"look={lockedLook} stored={storedLock} toggles={locks.Toggles} windows={locks.Found.Count}");
            if (lockedLook && _framesDirectory is not null)
            {
                HideLightsHud(); // the developer HUD would cover the locked windows; the shell's own windows stay
                await Frames(3);
                SaveExtraFrame(PanelFramesPlan.WindowsLockedFrame);
                RestoreLightsHud();
            }

            // The vitals window shown (stacked or side by side): a press-drag-release on its top strip, which is a plain field while locked, so the press reaches what lies under it.
            // The same drag once unlocked is the control: it must move the window, so a drag that never moves anything cannot pass the locked row.
            var vitals = shell.Root?.GetChildRecursive(0x100005FA) is { IsShown: true } stacked ? stacked : shell.Root?.GetChildRecursive(0x100006D5);
            var stripId = vitals?.ElementId == 0x100005FA ? 0x1000063Cu : 0x100006DFu;
            var top = vitals?.GetChildRecursive(stripId);
            async Task<(bool Moved, string Detail)> DragVitals()
            {
                var selectionBefore = shell.SelectionUi?.Selected ?? 0;
                var tb = top!.ScreenBox;
                var (tx, ty) = ((tb.X0 + tb.X1) / 2, (tb.Y0 + tb.Y1) / 2);
                var under = manager.HitTest(tx, ty);
                var underText = under is null ? "none" : under.ElementId.ToString("X8", CultureInfo.InvariantCulture);
                Log.Info(LogCategory, "the vitals strip's press lands on", ("element", underText), ("locked", locks.Locked));
                var box = vitals!.Box;
                manager.Input.MouseMove(tx, ty);
                await Frames(2);
                manager.Input.MouseButton(UiMouseButton.Left, true);
                await Frames(1);
                manager.Input.MouseMove(tx + 30, ty + 20);
                await Frames(1);
                manager.Input.MouseButton(UiMouseButton.Left, false);
                await Frames(2);
                var after = vitals.Box;
                vitals.MoveTo(box.X0, box.Y0);
                if (shell.SelectionUi?.SelectRequester is { } restore && shell.SelectionUi.Selected != selectionBefore)
                {
                    restore(selectionBefore);
                }

                await MouseTo(restingMouse.X, restingMouse.Y);
                return (after != box, $"before={box} after={after} under={underText}");
            }

            var lockedDrag = top is not null ? await DragVitals() : (Moved: false, Detail: "no shown vitals window with its top strip");
            await Press(lockButton);
            var unlockedAgain = LookIs(false);
            await Frames(20);
            var storedClear = server.StoredOptions is { } clear && (clear.Two & WindowLockRules.LockUiMask) == 0;
            Check(S18UnlockName, unlockedAgain && storedClear, $"look={unlockedAgain} stored_clear={storedClear} toggles={locks.Toggles}");
            await MouseTo(restingMouse.X, restingMouse.Y);

            // The checks after this one need the UI unlocked: when the press missed or the stand-in kept the bit, one named toggle, then the look and the stored word are logged.
            if (locks.Locked || (server.StoredOptions is { } kept && (kept.Two & WindowLockRules.LockUiMask) != 0))
            {
                var toggled = locks.Locked && locks.ToggleLock();
                await Frames(20);
                var stillStored = server.StoredOptions is { } now && (now.Two & WindowLockRules.LockUiMask) != 0;
                Log.Warn(LogCategory, "the UI lock was still set after the unlock check; one toggle to restore it", ("toggled", toggled), ("locked", locks.Locked), ("stored", stillStored));
            }

            var unlockedDrag = !locks.Locked && top is not null ? await DragVitals() : (Moved: false, Detail: locks.Locked ? "still locked" : "no shown vitals window with its top strip");
            Check(S18LockedMoveName, top is not null && !lockedDrag.Moved && unlockedDrag.Moved, $"locked: moved={lockedDrag.Moved} {lockedDrag.Detail}; unlocked control: moved={unlockedDrag.Moved} {unlockedDrag.Detail}");
        }

        // 10: the combat boxes' help tooltips, the window in melee through the UI's own notice (as the c1-combat frame), never a session action.
        if (shell.Root?.GetChildRecursive(GameCombatPanel.WindowId) is GameCombatPanel combat && manager.Services.Strings is { } strings)
        {
            var restoreMode = combat.Mode;
            combat.SetCombatMode(CombatModes.Melee);
            await Frames(8);
            string[] help = ["ID_PlayerOption_AutoRepeatAttack_Help", "ID_PlayerOption_AutoTarget_Help", "ID_PlayerOption_ViewCombatTarget_Help"];
            var texts = combat.OptionCheckboxes.Count == help.Length;
            for (var i = 0; texts && i < help.Length; i++)
            {
                texts = strings.TryReference(GameCombatPanel.OptionTableEnum, help[i], out var tip) && combat.OptionCheckboxes[i].TooltipText == tip;
            }

            var opened = false;
            if (combat.OptionCheckboxes.Count > 0)
            {
                var first = combat.OptionCheckboxes[0];
                var fb = first.ScreenBox;
                await MouseTo((fb.X0 + fb.X1) / 2, (fb.Y0 + fb.Y1) / 2);
                for (var i = 0; i < 120 && !opened; i++)
                {
                    await Frames(1);
                    opened = ReferenceEquals(manager.Input.TooltipOwner, first) && manager.Input.TooltipElement is not null;
                }
            }

            Check(S18CombatName, texts && opened, $"texts={texts} opened={opened} boxes={combat.OptionCheckboxes.Count}");
            if (opened && _framesDirectory is not null)
            {
                var tipped = combat.OptionCheckboxes[0];
                await SaveTooltipFrameAsync(PanelFramesPlan.CombatBoxTooltipFrame, () => ReferenceEquals(manager.Input.TooltipOwner, tipped) && manager.Input.TooltipElement is not null);
            }

            await MouseTo(restingMouse.X, restingMouse.Y);
            combat.SetCombatMode(restoreMode);
            await Frames(2);
        }
        else
        {
            Check(S18CombatName, false, "the shell has no combat window or no strings");
        }
    }

    /// <summary>
    /// Saves a tooltip's review frame with the developer HUD hidden. The mouse does not move over the hide's frames, so the tooltip stays open; when <paramref name="open"/> says it closed all the same, a warning names
    /// the frame, which is saved as it is.
    /// </summary>
    private async Task SaveTooltipFrameAsync(string frame, Func<bool> open)
    {
        HideLightsHud(); // the developer HUD would cover the window; the shell's own windows stay
        await Frames(3);
        if (!open())
        {
            Log.Warn(LogCategory, $"{frame}: the tooltip closed while the developer HUD was hidden; the frame is saved as it is");
        }

        SaveExtraFrame(frame);
        RestoreLightsHud();
    }
}

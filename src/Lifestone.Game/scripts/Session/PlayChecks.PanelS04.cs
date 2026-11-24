using System.Globalization;
using Lifestone.Client.Movement;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Selection;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S04 (input-keys): the world keys (docs/retail-ui.md section 10.1). This file is the slice's alone. The checks place two empty stand-in chests (guids 0x80000E41 and 0x80000E42) beside the
// player: no creature (NoStandInCreatureInDrawnRunsTests), so the monster, player, fellow and last-attacker keys are judged by the unit tests and here only by leaving the selection alone.
public sealed partial class PlayChecks
{
    private const uint S04NearGuid = 0x80000E41;
    private const uint S04FarGuid = 0x80000E42;

    /// <summary>The world keys on the stand-in: the maps, keyboard selection, the previous selection, Escape's chain, the target mode by R, the autorun notice in the spew box, an emote key, and the screenshot key.</summary>
    private async Task PanelS04ChecksAsync(GamePlayScreen shell)
    {
        const string mapsName = "the-world-keys-register-their-maps-at-1000";
        const string closestName = "backspace-selects-the-closest-compass-item";
        const string walkName = "equals-and-minus-walk-the-compass-items";
        const string previousName = "p-selects-the-previous-selection";
        const string monsterName = "a-monster-key-with-no-monster-leaves-the-selection";
        const string escapeName = "escape-deselects-then-opens-and-closes-the-options-page-on-its-gameplay-tab";
        const string targetName = "r-with-nothing-selected-starts-the-use-mode-and-escape-ends-it";
        const string autorunName = "the-autorun-notice-is-a-spew-box-line";
        const string emoteName = "k-puts-the-player-in-point-state";
        const string shotName = "numpad-star-saves-a-screenshot";
        ReadOnlySpan<string> all = [mapsName, closestName, walkName, previousName, monsterName, escapeName, targetName, autorunName, emoteName, shotName];
        var keys = shell.PanelControllers?.WorldKeys;
        var server = _host.StandIn;
        if (keys is null || _ui?.Manager is not { } manager || shell.SelectionUi is not { } selectionUi || server is null || _host.Session is not { } session)
        {
            foreach (var name in all)
            {
                Check(name, false, $"keys={keys is not null} manager={_ui?.Manager is not null} selection={shell.SelectionUi is not null} stand-in={server is not null}");
            }

            return;
        }

        var registered = manager.Input.InputMaps.Where(m => ReferenceEquals(m.Callback, keys)).Select(m => (m.InputMapId, m.Priority)).ToHashSet();
        var emotesRegistered = manager.Input.InputMaps.Any(m => m.InputMapId == WorldKeyMaps.Emotes && m.Priority == WorldKeyMaps.Priority);
        Check(
            mapsName,
            registered.SetEquals([(WorldKeyMaps.PlayerSystem, 1000), (WorldKeyMaps.OptionToggles, 1000), (WorldKeyMaps.Gameplay, 1000)]) && emotesRegistered,
            $"maps={string.Join(",", registered.Select(r => string.Create(CultureInfo.InvariantCulture, $"0x{r.InputMapId:X8}@{r.Priority}")))} emotes={emotesRegistered}");

        // Two empty stand-in chests, 3 m and 6 m north: a check places nothing but chests (NoStandInCreatureInDrawnRunsTests), and a chest is on the radar, so the compass keys find it.
        server.PlaceChest(S04NearGuid, new System.Numerics.Vector3(0f, 3f, 0f));
        server.PlaceChest(S04FarGuid, new System.Numerics.Vector3(0f, 6f, 0f));
        var present = await WaitFor(() => session.State.Objects.Contains(S04NearGuid) && session.State.Objects.Contains(S04FarGuid), 10.0);
        _mode.Selection.Clear();
        await Frames(2);

        // The rules' own answer over the same objects names what Backspace must pick.
        var expected = ExpectedClosest(session, shell);
        TapKey(manager, DikScanCodes.Back);
        await Frames(2);
        var closest = _mode.Selection.Selected;
        Check(closestName, present && closest != 0 && closest == expected && selectionUi.NameText.Length > 0,
            string.Create(CultureInfo.InvariantCulture, $"present={present} expected=0x{expected:X8} selected=0x{closest:X8} name='{selectionUi.NameText}' last=0x{keys.LastSelected:X8}"));

        TapKey(manager, DikScanCodes.EqualsSign);
        await Frames(2);
        var next = _mode.Selection.Selected;
        TapKey(manager, DikScanCodes.Minus);
        await Frames(2);
        var back = _mode.Selection.Selected;
        Check(walkName, next != 0 && next != closest && back == closest, string.Create(CultureInfo.InvariantCulture, $"closest=0x{closest:X8} next=0x{next:X8} back=0x{back:X8}"));

        TapKey(manager, DikScanCodes.P);
        await Frames(2);
        Check(previousName, _mode.Selection.Selected == next, string.Create(CultureInfo.InvariantCulture, $"previous=0x{next:X8} selected=0x{_mode.Selection.Selected:X8}"));

        var before = _mode.Selection.Selected;
        TapKey(manager, DikScanCodes.Apostrophe);
        await Frames(2);
        Check(monsterName, _mode.Selection.Selected == before, string.Create(CultureInfo.InvariantCulture, $"before=0x{before:X8} after=0x{_mode.Selection.Selected:X8} (the stand-in holds no creature)"));

        // Escape standing still: the selection clears, then the Options page shows on its Gameplay tab, then the next Escape closes it (read from the host and the page, not the keys' own note).
        var host = shell.PanelHost;
        var gameplayTab = host?.ElementFor(Lifestone.Client.RetailUi.Options.GameOptionsPanel.PanelId)?.GetChildRecursive(WorldKeyMaps.GameplayOptionsTab);
        TapKey(manager, DikScanCodes.Escape);
        await Frames(2);
        var cleared = _mode.Selection.Selected == 0 && keys.LastEscapeStep == WorldEscapeStep.ClearSelection;
        TapKey(manager, DikScanCodes.Escape);
        await Frames(2);
        var opened = host is { IsOpen: true, CurrentPanel: Lifestone.Client.RetailUi.Options.GameOptionsPanel.PanelId } && gameplayTab is { Visible: true };
        TapKey(manager, DikScanCodes.Escape); // the page closes again, so it ends as it was
        await Frames(2);
        var closed = host is not null && !(host.IsOpen && host.CurrentPanel == Lifestone.Client.RetailUi.Options.GameOptionsPanel.PanelId);
        Check(escapeName, cleared && opened && closed, $"cleared={cleared} opened_on_gameplay={opened} closed={closed} last={keys.LastEscapeStep}");

        // The stand-in does not follow movement (StandInResponder refuses MoveToState and AutonomousPosition), so a key below that moves the body leaves it off this spot.
        var serverSpot = session.State.Self.Position;

        // R with a selection Uses it, and the body walks to it. The row needs nothing selected, so R is not pressed while something is.
        var selectedBeforeR = _mode.Selection.Selected;
        if (selectedBeforeR != 0)
        {
            Check(targetName, false, $"precondition failed: 0x{selectedBeforeR:X8} is selected, so R would use it; R was not pressed");
        }
        else
        {
            TapKey(manager, DikScanCodes.R);
            await Frames(1);
            var useMode = manager.TargetMode.Mode == UiTargetModeKind.Use;
            TapKey(manager, DikScanCodes.Escape);
            await Frames(1);
            Check(targetName, useMode && !manager.TargetMode.Active && _mode.Selection.Selected == 0, $"use_mode={useMode} after_escape={manager.TargetMode.Mode} selected=0x{_mode.Selection.Selected:X8}");
        }

        // Q twice: "AutoRun ON" then "AutoRun OFF" as type-26 lines in the spew box (CommandInterpreter::SetAutoRun).
        var spew = shell.Chat?.Spew;
        TapKey(manager, DikScanCodes.Q);
        await Frames(3);
        var on = spew?.Contains(MovementNoticeText.For(new MovementNotice(MovementNoticeKind.AutoRunOn, default, null))!) == true;
        TapKey(manager, DikScanCodes.Q);
        await Frames(3);
        var off = spew?.Contains(MovementNoticeText.For(new MovementNotice(MovementNoticeKind.AutoRunOff, default, null))!) == true;
        Check(autorunName, on && off, $"spew={spew is not null} on={on} off={off}");

        // K is Point State (action 0x100000BE; its motion is EmoteKeyTable's). The key the user's map binds to Stop Moving (map 4, no meta key) brings the player back to Ready.
        const uint pointStateAction = 0x100000BE;
        var controller = _mode.Rig?.Controller.Controller;
        var hasMotion = EmoteKeyTable.TryGet(pointStateAction, out var pointMotion);
        var stopBinding = manager.Input.Bindings?.Bindings.FirstOrDefault(b => b.InputMapId == 4 && b.ActionId == MovementBindings.StopMoving && b.MetaMode == 0
            && b.Control.DeviceIndex == RetailKeyBindings.KeyboardDevice && b.Control.SubControl == 0);
        TapKey(manager, DikScanCodes.K);
        var pointed = hasMotion && await WaitFor(() => controller?.Motion.Interpreted.ForwardCommand == pointMotion, 2.0);
        var released = false;
        if (stopBinding is { } stop)
        {
            TapKey(manager, stop.Control.Semantic);
            released = await WaitFor(() => controller?.Motion.Interpreted.ForwardCommand != pointMotion, 2.0);
        }

        Check(emoteName, pointed && released, string.Create(CultureInfo.InvariantCulture,
            $"rig={controller is not null} motion=0x{pointMotion:X8} stop_key={(stopBinding is { } b ? b.Control.ToString() : "none")} released={released} forward=0x{controller?.Motion.Interpreted.ForwardCommand ?? 0:X8}"));

        // Q, Q moves the body by the root motion of the Ready-to-run link and the run-to-Ready link: a substate change keeps the links already queued (CMotionTable::GetObjectSequence,
        // 11.6096 0x00523400, removes only the cyclic animations). The stand-in does not follow, so the body is put back once it rests.
        await PutTheBodyBackOnTheServersSpotAsync(session, serverSpot, "s04-world-keys");

        // Numpad *: a JPEG under the user data folder and the spew box's line (Device::SaveScreenshot).
        TapKey(manager, DikScanCodes.Multiply);
        await Frames(3);
        var saved = spew?.Lines.LastOrDefault(l => l.StartsWith("Screenshot saved to file '", StringComparison.Ordinal));
        Check(shotName, saved is not null, $"line='{saved ?? "none"}' screenshot_host={keys.Screenshot is not null}");
    }

    private static uint ExpectedClosest(Lifestone.Client.Session.Contracts.IGameSessionView session, GamePlayScreen shell)
    {
        if (shell.RadarUi?.PlayerProvider() is not { } player)
        {
            return 0;
        }

        var list = new List<SelectionCandidate>();
        foreach (var obj in session.State.Objects.All)
        {
            if (obj.IsSelf || obj.Parent is not null || (session.Live.At(obj) ?? obj.Position) is not { } at)
            {
                continue;
            }

            list.Add(new SelectionCandidate(obj.Guid, RadarRules.ToPlayerSpace(player, at), obj.DescriptionFlags, obj.ItemType, obj.WielderId ?? 0, obj.RadarBehavior ?? 0, (uint)obj.State, true,
                at.CellId != 0, false, false, false, false));
        }

        return KeyboardSelectionRules.SelectNext(list.ToArray(), 0, null, closer: true, extreme: true, UiSelectionType.CompassItem, false, session.State.Self.Guid, session.State.Self.Qualities.CombatMode,
            player.IsOutdoor);
    }
}

using Lifestone.Client.Play;
using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Game.RetailUi;

namespace Lifestone.Game.Sessions;

/// <summary>
/// Retail-gap slice S16 (the paperdoll; docs/retail-ui.md section 23.5): its play checks on the stand-in, run by PlayChecks.Panels.cs after the built pages' checks. Each drives the real mouse through the UI's input router at a pixel of the
/// figure's click map (<see cref="GamePaperDoll.TryGetPartScreenPoint"/>), so the click-map lookup the unit tests cannot reach is exercised. The kit's coat (GearKit.Armour[1], weenie 6600) covers chest, upper arm and lower arm armour
/// and no abdomen: its flash lights parts 9, 10, 13, 11 and 14 (mask 0x1A). The stand-in sends no clothing priority and no material (<c>TODO(paperdoll-standin-priority)</c>, report-only), so offline every wearable is legal; the
/// covered and already-worn lines are proven by the unit tests only. New judges, so the reports are the evidence; the verdicts read what they name on the model and on the Godot nodes.
/// </summary>
public sealed partial class PlayChecks
{
    private async Task PanelS16ChecksAsync(GamePlayScreen shell)
    {
        const string setupName = "the-paperdoll-s16-checks-have-the-kit-worn-and-the-page-open";
        var session = _host.Session;
        var doll = shell.PanelControllers?.ControllersOf(GamePaperDoll.Panel).OfType<GamePaperDoll>().FirstOrDefault();
        if (session is null || doll is null || _ui?.Manager is not { } manager)
        {
            Check(setupName, false, $"session={session is not null} paperdoll_controller={doll is not null} ui_manager={_ui?.Manager is not null}");
            return;
        }

        var kit = new[] { GearKit.Wand, GearKit.Armour[0], GearKit.Armour[1] };
        var spawns = kit.Select(w => session.Tools.SpawnItem(w.Wcid, null, ActionSource.Host)).ToArray();
        await WaitFor(() => spawns.All(static s => s.IsCompleted), 20.0);
        var guids = spawns.Select(static s => s.Result?.Guid ?? 0u).ToArray();
        var inventory = session.State.Self.Inventory;
        await WaitFor(() => guids.All(g => g != 0 && session.State.Objects.Contains(g)), 10.0);
        for (var i = 0; i < kit.Length; i++)
        {
            session.Actions.Wield(guids[i], kit[i].ValidLocations, ActionSource.Host);
        }

        var worn = await WaitFor(() => guids.All(g => inventory.TryGetEquipped(g, out _)), 20.0);
        var opened = await OpenPanelAsync(shell, GamePaperDoll.Panel, 8);
        doll.ShowSlotsView(false);
        var served = await WaitFor(() => doll.FigureServed && doll.Figure?.Preview is not null, 5.0);
        await Frames(4);

        // The click-map-ready wait (bounded, 5 s): the page asks for the map when it shows and the game decodes it on a worker.
        int cx = 0, cy = 0;
        var chest = await WaitFor(() => doll.TryGetPartScreenPoint(0x202, out cx, out cy), 5.0);
        var ready = worn && opened && served && chest;
        Check(setupName, ready, $"worn={worn} opened={opened} figure_served={served} click_map_ready={chest} chest_point=({cx}, {cy}) guids={string.Join(" ", guids.Select(static g => $"0x{g:X8}"))}");
        if (!ready)
        {
            await ClosePanelAsync(shell, GamePaperDoll.Panel);
            return;
        }

        var coat = guids[2];
        var binder = _ui.GetNodeOrNull<CharGenViewportBinder>($"CharGenViewport_0x{GamePaperDoll.ViewportId:X8}");
        // The developer HUD would cover the flash, drag and sigil frames. It is hidden once, before the press, because the flash frame is saved inside the flash's timed phase, where no frame can be spared.
        var hudHidden = _framesDirectory is not null;
        if (hudHidden)
        {
            HideLightsHud();
            await Frames(2);
        }

        try
        {
            await FlashCheckAsync(shell, doll, manager, binder, coat, cx, cy);
            await TargetModeCheckAsync(shell, doll, manager, cx, cy);
            LensCheck(doll, binder);
            await DragCheckAsync(shell, doll, manager, coat, guids[0], cx, cy);
            await SigilCheckAsync(shell, doll);
        }
        finally
        {
            if (hudHidden)
            {
                RestoreLightsHud();
            }
        }

        await ClosePanelAsync(shell, GamePaperDoll.Panel);
        foreach (var guid in guids.Where(static g => g != 0))
        {
            session.Actions.MoveToPack(guid, 0, 0, ActionSource.Host);
        }

        await WaitFor(() => guids.All(g => !inventory.TryGetEquipped(g, out _)), 20.0);
    }

    /// <summary>A real left press and release at (<paramref name="x"/>, <paramref name="y"/>) through the input router.</summary>
    private static void PressAt(UiElementManager manager, int x, int y)
    {
        manager.Input.MouseMove(x, y);
        manager.Input.MouseButton(UiMouseButton.Left, true);
        manager.Input.MouseButton(UiMouseButton.Left, false);
    }

    /// <summary>
    /// Check 1 (<c>BeginPartSelectionLighting</c> 0x004A4FC0, <c>UpdatePartSelectionLighting</c> 0x004A46D0): a real left press on the coat's chest selects it (the doll's own path, through the shell's selection), and the figure's
    /// coat parts flash bright (0.99, 1.0), then dark (0, 0.35), then their own, each phase 0.2 s; judged on the model (<see cref="PaperDollFigure.TryGetPartLighting"/>) and on part 9's Godot node (its instance parameters);
    /// part 0 (the abdomen, not the coat's) stays unlit. The picture's mean brightness per phase is reported only.
    /// </summary>
    private async Task FlashCheckAsync(GamePlayScreen shell, GamePaperDoll doll, UiElementManager manager, CharGenViewportBinder? binder, uint coat, int x, int y)
    {
        const string name = "the-paperdoll-flashes-the-selected-worn-items-body-parts-bright-then-dark-then-restores";
        shell.SelectionUi?.SelectRequester?.Invoke(0);
        await Frames(2);
        PressAt(manager, x, y);
        var figure = doll.Figure!;
        bool high = false, low = false, restored = false, nodeHigh = false, nodeLow = false, abdomenLit = false, framed = false;
        var brightness = new List<string>();
        // The flash ends two flips after the press; the wait is twice that in time, not in frames, which a fast renderer spends sooner.
        var flashDeadlineMs = Godot.Time.GetTicksMsec() + (ulong)(4 * PaperDollPartLighting.FlipSeconds * 1000.0);
        while (!restored && Godot.Time.GetTicksMsec() < flashDeadlineMs)
        {
            await Frames(1);
            if (figure.TryGetPartLighting(0, out _, out _))
            {
                abdomenLit = true;
            }

            if (figure.TryGetPartLighting(9, out var l, out var d))
            {
                var nodeLit = binder is not null && binder.TryGetNodeLighting(9, out var nl, out var nd) && Math.Abs(nl - l) < 1e-4f && Math.Abs(nd - d) < 1e-4f;
                // Each phase lasts 0.2 s (several frames): the node is judged on any frame of the phase, and the picture is taken on the first frame whose node shows it, so a binder posing a frame late does not fail the check.
                if (l > 0.9f)
                {
                    high = true;
                    if (nodeLit && !nodeHigh)
                    {
                        nodeHigh = true;
                        brightness.Add($"high={MeanBrightness(GamePaperDoll.ViewportId):0.000}");
                        if (_framesDirectory is not null && !framed)
                        {
                            framed = true;
                            SaveExtraFrame(PanelFramesPlan.DollSelectFlashFrame);
                        }
                    }
                }
                else if (l < 0.1f && high)
                {
                    low = true;
                    if (nodeLit && !nodeLow)
                    {
                        nodeLow = true;
                        brightness.Add($"low={MeanBrightness(GamePaperDoll.ViewportId):0.000}");
                    }
                }
            }
            else if (low)
            {
                restored = binder is null || !binder.TryGetNodeLighting(9, out _, out _);
                if (restored)
                {
                    brightness.Add($"own={MeanBrightness(GamePaperDoll.ViewportId):0.000}");
                }
            }
        }

        var selected = shell.SelectionUi?.Selected ?? 0;
        Check(
            name,
            selected == coat && high && low && restored && nodeHigh && nodeLow && !abdomenLit,
            $"selected=0x{selected:X8} coat=0x{coat:X8} high={high} low={low} restored={restored} node_high={nodeHigh} node_low={nodeLow} abdomen_lit={abdomenLit} binder={binder is not null} brightness=[{string.Join(" ", brightness)}] (report-only brightness; stand-in kit and icons)");
    }

    /// <summary>
    /// Check 2 (<c>ClientUISystem::ExecuteTargetModeForItem(GetPlayerID())</c> 0x005658D0): with the examine mode on, a real left press on the coat runs the mode on the player, not on the coat; the selection is unchanged and the mode
    /// ends within two frames (the press's own <c>UseTime</c>).
    /// </summary>
    private async Task TargetModeCheckAsync(GamePlayScreen shell, GamePaperDoll doll, UiElementManager manager, int x, int y)
    {
        const string name = "the-paperdoll-figure-runs-a-pending-target-mode-on-the-player";
        var mode = manager.TargetMode;
        var player = _host.Session!.State.Self.Guid;
        var selectedBefore = shell.SelectionUi?.Selected ?? 0;
        var before = mode.Executions;
        mode.Set(UiTargetModeKind.Examine);
        await Frames(1);
        PressAt(manager, x, y);
        var off = await WaitFor(() => !mode.Active, 0.2);
        var examined = GameExaminePanel.Of(shell.PanelControllers!.Context) is { } examine && examine.ShownGuid == player;
        var selectedAfter = shell.SelectionUi?.Selected ?? 0;
        Check(
            name,
            mode.Executions == before + 1 && mode.LastTarget == player && selectedAfter == selectedBefore && off,
            $"executions={before}->{mode.Executions} last_target=0x{mode.LastTarget:X8} player=0x{player:X8} selected=0x{selectedBefore:X8}->0x{selectedAfter:X8} mode_off={off} examine_shows_player={examined} (report-only examine)");
        GameExaminePanel.Of(shell.PanelControllers!.Context)?.Close();
        mode.Set(UiTargetModeKind.None);
        await Frames(2);
    }

    /// <summary>
    /// Check 4 (<c>CreatureMode::CreatureMode</c> 0x00454430, <c>CreatureMode::Render</c> 0x00452A10): the figure's lens is creature mode's own 45° vertical field of view and every drawn part's mip bias instance parameter is -1.4;
    /// the viewport's own <c>TextureMipmapBias</c> stays 0 (the surfaces pick their level with <c>textureLod</c>), reported.
    /// </summary>
    private void LensCheck(GamePaperDoll doll, CharGenViewportBinder? binder)
    {
        const string name = "the-paperdoll-figure-draws-sharp-at-creature-modes-own-field-of-view";
        if (binder is null)
        {
            Check(name, false, "no binder for the viewport 0x100001D5");
            return;
        }

        var fov = binder.View.Camera.Fov;
        var keepHeight = binder.View.Camera.KeepAspect == Godot.Camera3D.KeepAspectEnum.Height;
        var biases = Enumerable.Range(0, binder.Parts.Count).Where(i => binder.Parts[i].Visible).Select(binder.NodeMipBias).ToArray();
        var sharp = biases.Length > 0 && biases.All(static b => Math.Abs(b - CreatureModeRules.SharpMipBias) < 1e-4f);
        var chargen = _ui?.GetChildren().OfType<CharGenViewportBinder>().Where(b => !ReferenceEquals(b, binder)).Select(static b => $"{b.Name}:{b.LensDegrees:0.##}/{b.MipBias:0.##}").ToArray() ?? [];
        Check(
            name,
            Math.Abs(fov - CreatureModeRules.FieldOfViewDegrees) < 0.01f && keepHeight && sharp && doll.Figure is { SharpMode: true },
            $"camera_fov={fov:0.###} want={CreatureModeRules.FieldOfViewDegrees:0.###} keep_height={keepHeight} parts_drawn={biases.Length} mip_biases=[{string.Join(" ", biases.Distinct().Select(static b => b.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)))}] viewport_bias={binder.View.TextureMipmapBias:0.##} other_binders=[{string.Join(" ", chargen)}] (report-only other binders)");
    }

    /// <summary>
    /// Check 5 (message 33 and <c>HandlePaperDollDragOver</c> 0x004A3DE0): the worn coat dragged off the figure by a real press and move, and released over the pack list, is taken off (<c>MoveToPack</c>) and the overlay is back to
    /// normal. The overlay over the body while the worn coat is carried is reported only: a live server sends the coat's clothing priority, so it is blocked by itself and retail leaves the overlay alone, but the stand-in sends none
    /// (<c>TODO(paperdoll-standin-priority)</c>), so offline it shows accept. Then the coat, unworn, is carried from the pack over the body (legal in retail too): the overlay shows accept (the review frame), and released there the
    /// coat is worn again through the figure's drop (<c>AcceptPaperDollDragObject</c> 0x004A4DE0). The wand carried from its slot over the body shows refuse (not wearable) and Escape ends it.
    /// </summary>
    private async Task DragCheckAsync(GamePlayScreen shell, GamePaperDoll doll, UiElementManager manager, uint coat, uint wand, int x, int y)
    {
        const string name = "the-paperdoll-figure-drags-a-worn-item-to-the-pack-and-shows-the-overlay";
        var session = _host.Session!;
        var page = shell.PanelControllers?.ControllersOf(GameInventoryPage.Panel).OfType<GameInventoryPage>().FirstOrDefault();
        var input = manager.Input;
        var drag = input.Drag;
        var overlay = doll.FigureDrop.Overlay;
        input.MouseMove(x, y);
        input.MouseButton(UiMouseButton.Left, true);
        input.MouseMove(x + 6, y + 6);
        input.MouseMove(x + 7, y + 6);
        await Frames(2);
        var carried = drag.Phase == UiDragPhase.Dragging && drag.ItemId == coat && ReferenceEquals(drag.PressElement, doll.ClickMask);
        var wornOverlay = doll.FigureDrop.OverlayState;

        var to = page?.PackList.CellAt(0)?.ScreenBox; // a cell of the list: a release off its cells is refused (GamePlaceRules.ListDrop)
        if (to is { } box)
        {
            input.MouseMove((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        }

        input.MouseButton(UiMouseButton.Left, false);
        var off = await WaitFor(() => !session.State.Self.Inventory.TryGetEquipped(coat, out _), 10.0);
        var normal = doll.FigureDrop.OverlayState == GamePaperDollFigureDrop.OverlayNormal;
        var inPack = session.State.Self.Inventory.Find(coat).Kind == InventoryPlaceKind.MainPack;

        // The unworn coat from its pack cell over the body: the accept mark, then released there it is worn again.
        await Frames(2);
        UiItem? coatCell = null;
        for (var i = 0; page is not null && i < page.PackList.CellCount && coatCell is null; i++)
        {
            if (page.PackList.CellAt(i) is { IsEmpty: false } c && c.ItemId == coat)
            {
                coatCell = c;
            }
        }

        bool fromPack = false, accept = false, acceptShown = false, wornByDrop = false;
        if (coatCell is not null)
        {
            var b = coatCell.ScreenBox;
            input.MouseMove((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2);
            input.MouseButton(UiMouseButton.Left, true);
            input.MouseMove(((b.X0 + b.X1) / 2) + 8, (b.Y0 + b.Y1) / 2);
            input.MouseMove(x, y);
            await Frames(2);
            fromPack = drag.Phase == UiDragPhase.Dragging && drag.ItemId == coat;
            accept = doll.FigureDrop.OverlayState == GamePaperDollFigureDrop.OverlayAccept;
            acceptShown = overlay is { IsShown: true };
            if (_framesDirectory is not null)
            {
                SaveExtraFrame(PanelFramesPlan.DollDragAcceptFrame);
            }

            input.MouseButton(UiMouseButton.Left, false);
            wornByDrop = await WaitFor(() => session.State.Self.Inventory.TryGetEquipped(coat, out _), 10.0);
        }

        // The wand from its slot over the body: not wearable, the refuse mark.
        var refuse = false;
        if (doll.SlotList(0x100001DF)?.CellAt(0) is { IsEmpty: false } wandCell)
        {
            var b = wandCell.ScreenBox;
            input.MouseMove((b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2);
            input.MouseButton(UiMouseButton.Left, true);
            input.MouseMove(((b.X0 + b.X1) / 2) + 8, (b.Y0 + b.Y1) / 2);
            input.MouseMove(x, y);
            await Frames(1);
            refuse = drag.ItemId == wand && doll.FigureDrop.OverlayState == GamePaperDollFigureDrop.OverlayRefuse;
            drag.Cancel("the S16 check is done with the wand");
            input.MouseButton(UiMouseButton.Left, false);
        }

        await Frames(2);
        var back = wornByDrop;
        if (!wornByDrop)
        {
            // Named recovery, so the later checks have the kit worn: the host wields the coat.
            session.Actions.Wield(coat, GearKit.Armour[1].ValidLocations, ActionSource.Host);
            await WaitFor(() => session.State.Self.Inventory.TryGetEquipped(coat, out _), 10.0);
        }

        Check(
            name,
            carried && off && inPack && normal && fromPack && accept && back && refuse,
            $"carried={carried} taken_off={off} in_pack={inPack} overlay_normal_after={normal} from_pack={fromPack} overlay_accept={accept} overlay_shown={acceptShown} worn_by_figure_drop={back} wand_refuse={refuse} " +
            $"worn_overlay=0x{wornOverlay:X8} pack_list={page is not null} (report-only: overlay_shown, and worn_overlay, which is accept offline because the stand-in sends no clothing priority, TODO(paperdoll-standin-priority))");
    }

    /// <summary>
    /// Check 3 (<c>gmPaperDollUI::UpdateAetheria</c> 0x004A41C0): the stand-in unlocks the blue and red sigil slots (ACE's 0x02CD for int 322 with bits 1 | 4, a host call: <c>TODO(paperdoll-standin-aetheria)</c>); the slots view shows
    /// them with their empty tooltips and the yellow one hidden; the frame is the slots view. Then 0 hides them all.
    /// </summary>
    private async Task SigilCheckAsync(GamePlayScreen shell, GamePaperDoll doll)
    {
        const string name = "the-paperdoll-sigil-slots-show-as-the-server-unlocks-them";
        var session = _host.Session!;
        if (_host.StandIn is not { } server)
        {
            Check(name, false, "no stand-in server levers");
            return;
        }

        server.UnlockAetheria(1 | 4);
        var arrived = await WaitFor(() => session.State.Self.Qualities.TryGetInt(GamePaperDoll.AetheriaBitfieldProperty, out var bits) && bits == 5, 5.0);
        doll.ShowSlotsView(true);
        await Frames(4);
        UiItemList? Sigil(uint id) => doll.SlotList(id);
        var blue = Sigil(0x10000595) is { Visible: true } b && b.CellAt(0)?.TooltipText?.Literal == "Drag a Blue Aetheria sigil here to activate it";
        var yellowHidden = Sigil(0x10000596) is { Visible: false };
        var red = Sigil(0x10000597) is { Visible: true } r && r.CellAt(0)?.TooltipText?.Literal == "Drag a Red Aetheria sigil here to activate it";
        if (_framesDirectory is not null)
        {
            await Frames(2);
            SaveExtraFrame(PanelFramesPlan.DollSigilsFrame); // the slots view; the caller has hidden the developer HUD
        }

        server.UnlockAetheria(0);
        var locked = await WaitFor(() => session.State.Self.Qualities.TryGetInt(GamePaperDoll.AetheriaBitfieldProperty, out var bits) && bits == 0, 5.0);
        await Frames(2);
        var none = new uint[] { 0x10000595, 0x10000596, 0x10000597 }.All(id => Sigil(id) is { Visible: false });
        doll.ShowSlotsView(false);
        Check(name, arrived && blue && yellowHidden && red && locked && none, $"arrived={arrived} blue_shown_with_tip={blue} yellow_hidden={yellowHidden} red_shown_with_tip={red} locked_again={locked} all_hidden={none} (frame: the slots view; the unlock is a host call, a placeholder)");
    }

    /// <summary>The mean brightness (0 to 1) of the viewport's picture on a 16x16 grid, or -1 without one (report-only).</summary>
    private double MeanBrightness(uint viewportId)
    {
        if (_ui?.Viewports.PictureOf(viewportId)?.Texture is not { } texture)
        {
            return -1;
        }

        using var picture = texture.GetImage();
        double sum = 0;
        for (var gy = 0; gy < 16; gy++)
        {
            for (var gx = 0; gx < 16; gx++)
            {
                var c = picture.GetPixel((((gx * 2) + 1) * picture.GetWidth()) / 32, (((gy * 2) + 1) * picture.GetHeight()) / 32);
                sum += (c.R + c.G + c.B) / 3.0;
            }
        }

        return sum / 256.0;
    }
}

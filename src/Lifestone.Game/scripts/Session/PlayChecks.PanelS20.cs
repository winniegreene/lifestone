using System.Globalization;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.CharacterCreation;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Appearance;
using Lifestone.Game.Core;
using Lifestone.Game.Diagnostics;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S20 (barber): The barber window (gmBarberUI 0x1000004A). This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
// docs/retail-ui.md section 23.22. The stand-in's barber is the dats' (StandInDatBarber) and its dresser the stand-in's (DatDresser, PlayChecks.HumanLooks.cs).
public sealed partial class PlayChecks
{
    private const string BarberOpensName = "the-barber-opens-when-the-server-starts-it";
    private const string BarberCancelName = "the-barber-cancel-hides-it-and-sends-nothing";
    private const string BarberFinishName = "the-barber-hair-arrow-and-finish-send-0311-and-the-look-changes";
    private const string BarberRestoreName = "the-barber-restores-the-stand-in-look";

    /// <summary>
    /// The barber window on the stand-in: the stand-in's StartBarber (ACE's <c>Player.StartBarber</c>) opens it on the stand-in player's own face; Cancel hides it and sends nothing; a hair arrow
    /// ACE's rules accept and Apply send FinishBarber 0x0311, which the stand-in checks as ACE does and answers with F625; the opposite arrow and Apply put the look back.
    /// </summary>
    private async Task PanelS20ChecksAsync(GamePlayScreen shell)
    {
        var names = (ReadOnlySpan<string>)[BarberOpensName, BarberCancelName, BarberFinishName, BarberRestoreName];
        var window = shell.Root?.GetChildRecursive(GameBarberWindow.WindowId) as GameBarberWindow;
        var server = _host.StandIn;
        var session = _host.Session;
        if (window is null || server is null || session is null || _services.Dats is not { } dats)
        {
            foreach (var name in names)
            {
                Check(name, false, $"window={window is not null} server={server is not null} session={session is not null} dats={_services.Dats is not null}");
            }

            return;
        }

        StandInDatBarber barber;
        try
        {
            var data = Cg3DViewData.FromDats(dats, _services.Textures, _services.GfxObjMeshes);
            var look = OfflinePlayerLook.Create(data.Record, data.Dats);
            barber = new StandInDatBarber(data, CharGenCatalog.Load(dats), look, desc => new DatDresser(data.Dats, desc));
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentOutOfRangeException)
        {
            foreach (var name in names)
            {
                Check(name, false, "the stand-in's barber could not be made from the dats: " + ex.Message);
            }

            return;
        }

        Visit.Barber = barber;
        var original = barber.Look;
        var originalIds = barber.Current;

        // 1. The stand-in's StartBarber opens the window on the player's own face.
        var opened = server.StartBarber() && await WaitFor(() => window.Visible, 10.0);
        var state = window.Character;
        var faceOk = state is not null
            && (state.HairStyle, state.EyesStrip, state.NoseStrip, state.MouthStrip, state.HairColor, state.EyeColor) == (original.HairStyle, original.EyeStrip, original.NoseStrip, original.MouthStrip, original.HairColor, original.EyeColor);
        var skinGhosted = window.Arrow(CharGenAppearancePart.Skin, CharGenAppearancePage.LeftArrowId)?.Ghosted == true;
        var applyAt = window.ApplyButton is { } apply ? (apply.Box.X0, apply.Box.Y0) : (-1, -1);
        var viewOk = window.View?.Preview is not null; // the Godot host always has CharGen view data, so a missing head is a failure (TODO(barber-no-view) names the cause)
        Check(
            BarberOpensName,
            opened && faceOk && skinGhosted && !window.OptionShown && applyAt == BarberRules.ApplyPlace(false) && viewOk,
            string.Create(CultureInfo.InvariantCulture, $"opened={opened} face={faceOk} hair={state?.HairStyle}/{original.HairStyle} eyes={state?.EyesStrip}/{original.EyeStrip} skin_ghosted={skinGhosted} option={window.OptionShown} apply={applyAt} view={viewOk}"));
        if (opened && Frames6Folder() is { } folder)
        {
            HideLightsHud();
            // The window's 2D art is decoded and painted over the frames after it opens, the head view at once: an earlier frame shows the head alone (RetailUiOnlyCapture's idle test).
            // The window's art is decoded on workers over the frames after it opens; the colour spots and the shade disk are made from decoded images on the next Frame message, and a surface with an
            // image still decoding is not painted. So: no decode left, twice, two frames apart, then frames for the paint and the upload. The rest of the shell (the radar, the chat) may keep painting, so
            // the compositor's own idle state is logged, not waited on.
            bool Decoded() => _ui is { } ui && ui.Images.PendingCount == 0;
            var painted = await NamedWaitAsync("the-barber-windows-art-is-decoded", Decoded, 5.0);
            await Frames(2);
            painted = painted && await NamedWaitAsync("the-barber-windows-colour-spots-are-decoded", Decoded, 2.0);
            if (!painted)
            {
                FrameFailed($"{PanelFramesPlan.BarberFrame}: the window's art was still decoding (images_pending={_ui?.Images.PendingCount}); the frame is saved as the window stood");
            }

            await Frames(3);
            Log.Info(LogCategory, "barber frame: the UI at the save", ("images_pending", _ui?.Images.PendingCount), ("paint_pending", _ui?.Compositor.HasPendingWork), ("copy_pending", _ui?.Compositor.HasChangesToCopy));
            if (!SaveCheckedFrame($"{folder}/{PanelFramesPlan.BarberFrame}.png", PanelFramesPlan.BarberFrame, "the stand-in player's look and character creation's random outfit under the head"))
            {
                FrameFailed($"{PanelFramesPlan.BarberFrame}: the frame was not taken");
            }

            RestoreLightsHud();
        }

        // 2. Cancel hides the window and sends nothing; the server keeps the barber open.
        var finishes = server.BarberFinishes.Count;
        if (window.CancelButton is { } cancel)
        {
            await Retail6PressAsync(cancel);
        }

        await Frames(4);
        Check(BarberCancelName, !window.Visible && server.BarberFinishes.Count == finishes && server.BarberActive, $"visible={window.Visible} finishes={server.BarberFinishes.Count - finishes} active={server.BarberActive}");

        // 3. A hair arrow ACE's rules accept (its first-match hair rule may refuse a bald neighbour), then Apply.
        var styles = window.Choice(CharGenAppearancePart.Hair).NumChoices;
        int Wrap(int i) => styles == 0 ? 0 : ((i % styles) + styles) % styles;
        var up = barber.Refusal(barber.IdsOf(original with { HairStyle = Wrap(original.HairStyle + 1) }));
        var down = barber.Refusal(barber.IdsOf(original with { HairStyle = Wrap(original.HairStyle - 1) }));
        if (up is not null && down is not null)
        {
            Check(BarberFinishName, false, $"ACE's rules refuse both neighbours: +1 '{up.Value.Reason}', -1 '{down.Value.Reason}'");
            Check(BarberRestoreName, false, "no accepted neighbour to restore from");
            return;
        }

        var step = up is null ? 1 : -1;
        Log.Info(LogCategory, "barber: the hair arrow ACE's rules accept", ("step", step), ("refused_other", (step == 1 ? down : up)?.Reason ?? "none"));
        var stamp = session.State.Self.Stamps.ObjDesc;
        var applied = await BarberApplyAsync(window, server, step);
        var expected = barber.IdsOf(original with { HairStyle = Wrap(original.HairStyle + step) });
        var sent = server.BarberFinishes.Count > finishes ? server.BarberFinishes[^1] : (Lifestone.Client.Session.StandIn.StandInBarberFinish?)null;
        Check(
            BarberFinishName,
            applied && !window.Visible && server.BarberFinishes.Count == finishes + 1 && sent?.Refusal is null && sent?.Requested == expected
                && session.State.Self.Stamps.ObjDesc != stamp && window.LastFinishHandle?.Outcome?.Kind == ActionOutcomeKind.Confirmed,
            $"applied={applied} visible={window.Visible} finishes={server.BarberFinishes.Count - finishes} refusal='{sent?.Refusal?.Reason}' words_match={sent?.Requested == expected} stamp={stamp}->{session.State.Self.Stamps.ObjDesc} outcome={window.LastFinishHandle?.Outcome?.Kind}");

        // 4. The opposite arrow and Apply put the stand-in player's look back, so later checks and frames see the same face.
        var restored = await BarberApplyAsync(window, server, -step);
        var last = server.BarberFinishes[^1].Requested;
        Check(
            BarberRestoreName,
            restored && last == originalIds && barber.Current == originalIds && window.LastFinishHandle?.Outcome?.Kind == ActionOutcomeKind.Confirmed,
            $"restored={restored} words_back={last == originalIds} look_back={barber.Current == originalIds} outcome={window.LastFinishHandle?.Outcome?.Kind}");
        if (barber.Current != originalIds)
        {
            Log.Warn(LogCategory, "barber: the stand-in player's look was not put back; later frames show another face", ("now", barber.Current.ToString()), ("was", originalIds.ToString()));
        }
    }

    /// <summary>Reopens the barber through the stand-in, steps the hair by <paramref name="step"/> with its arrow, presses Apply and waits up to 6 s for the FinishBarber to end.</summary>
    private async Task<bool> BarberApplyAsync(GameBarberWindow window, Lifestone.Client.Session.StandIn.StandInServer server, int step)
    {
        if (!server.StartBarber() || !await WaitFor(() => window.Visible, 10.0))
        {
            return false;
        }

        if (window.Arrow(CharGenAppearancePart.Hair, step > 0 ? CharGenAppearancePage.RightArrowId : CharGenAppearancePage.LeftArrowId) is not { } arrow || window.ApplyButton is not { } apply)
        {
            return false;
        }

        await Retail6PressAsync(arrow);
        await Frames(2);
        var before = window.LastFinishHandle;
        await Retail6PressAsync(apply);
        return await WaitFor(() => window.LastFinishHandle is { IsCompleted: true } handle && !ReferenceEquals(handle, before), 6.0);
    }
}

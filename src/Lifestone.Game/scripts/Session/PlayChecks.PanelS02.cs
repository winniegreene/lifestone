using System.Globalization;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Game.Audio;
using Lifestone.Game.Core;
using Lifestone.Game.Player;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S02 (config-tab): The options page's Config tab (gmConfigUI 0x10000028): sound, graphics, camera and mouse settings, and its widgets. This file is the slice's alone: its play checks on the stand-in (OpenPanelAsync, Check, ClosePanelAsync), run by PlayChecks.Panels.cs after the built pages' checks.
public sealed partial class PlayChecks
{
    /// <summary>
    /// The Config tab on the stand-in (docs/retail-ui.md section 21.8.1; the store is memory there, so the file starts absent): it lists retail's rows; a volume slider applies at once and Reset restores it;
    /// Apply writes <c>UserPreferences.ini</c> and the camera follows; closing the page undoes a change not applied; the mouse turning message sets retail's values and commits; a new resolution asks on the
    /// second frame and No puts it back without touching the window. Every check puts back what it changed; none presses Defaults.
    /// </summary>
    private async Task PanelS02ChecksAsync(GamePlayScreen shell)
    {
        const string listName = "the-config-tab-lists-retail-s-27-options-under-6-headers";
        const string volumeName = "a-volume-slider-applies-at-once-and-reset-restores-it";
        const string applyName = "apply-keeps-a-change-and-writes-the-preferences-file";
        const string closeName = "closing-the-options-page-undoes-what-was-not-applied";
        const string turningName = "the-mouse-turning-defaults-set-retail-s-values-and-say-so";
        const string resolutionName = "a-new-resolution-asks-to-confirm-and-no-puts-it-back";
        const string graphicsName = "the-texture-filter-detail-draw-distance-and-degrade-rows-apply-at-once";
        var tab = shell.PanelControllers?.ControllersOf(GameOptionsPanel.PanelId).OfType<GameConfigTab>().FirstOrDefault();
        if (tab is null)
        {
            foreach (var name in (ReadOnlySpan<string>)[listName, volumeName, applyName, closeName, turningName, resolutionName, graphicsName])
            {
                Check(name, false, "the options page's Config tab has no controller (GameConfigTab)");
            }

            return;
        }

        var page = tab.Page;
        var prefs = tab.Preferences;
        var opened = await OpenPanelAsync(shell, GameOptionsPanel.PanelId, 4);
        var panel = shell.PanelHost?.ElementFor(GameOptionsPanel.PanelId) as UiPanel;
        var tabOpened = panel?.OpenTab(UiConfigPage.TabButtonId) == true;
        await Frames(2);
        Check(
            listName,
            opened && tabOpened && page.IsShown && tab.Rows.Count == ConfigPageRules.Rows.Count && page.Options.Count == ConfigPageRules.OptionCount && page.ApplyButton?.Ghosted == true && page.ResetButton?.Ghosted == true,
            $"opened={opened} tab={tabOpened} shown={page.IsShown} rows={tab.Rows.Count} options={page.Options.Count} apply_ghosted={page.ApplyButton?.Ghosted} reset_ghosted={page.ResetButton?.Ghosted}");

        // A volume slider through its own position message: the preference and the sound player follow at once; Reset puts both back.
        var volume = page.SliderOf("Sound.SoundVolume");
        var before = prefs.GetFloat("Sound.SoundVolume");
        volume?.SetScrollbarPosition(0.5f);
        await Frames(1);
        var applied = prefs.GetFloat("Sound.SoundVolume");
        var heard = AudioService.Current?.Sound.Levels.EffectVolume;
        var live = page.ResetButton?.Ghosted == false;
        page.RestoreSavedValues();
        await Frames(1);
        Check(
            volumeName,
            volume is not null && Math.Abs(applied - 0.5f) < 0.001f && (heard is null || Math.Abs(heard.Value - 0.5f) < 0.001f) && live && prefs.GetFloat("Sound.SoundVolume") == before,
            string.Create(CultureInfo.InvariantCulture, $"applied={applied} sound_player={(heard is null ? "none" : heard.Value.ToString(CultureInfo.InvariantCulture))} reset_live={live} after_reset={prefs.GetFloat("Sound.SoundVolume")} before={before}"));

        // Apply: the file holds the two-decimal value, the play camera's stiffness follows; then the old value goes back and is applied.
        var stiffness = page.SliderOf("Camera.Stiffness");
        var oldStiffness = prefs.GetFloat("Camera.Stiffness");
        stiffness?.SetScrollbarPosition(0.5f);
        page.SaveCurrentValues();
        await Frames(1);
        var text = prefs.Store?.Read(UserPreferences.FileName) ?? string.Empty;
        var want = "Stiffness=" + prefs.GetFloat("Camera.Stiffness").ToString("0.00", CultureInfo.InvariantCulture);
        var camera = PlayerController.Current?.CameraModel.CurrentStiffness;
        var cameraOk = camera is null || Math.Abs(camera.Value - prefs.GetFloat("Camera.Stiffness")) < 0.001f;
        Check(applyName, stiffness is not null && text.Contains("[Camera]", StringComparison.Ordinal) && text.Contains(want, StringComparison.Ordinal) && cameraOk && !page.Changed, $"file_has={want}:{text.Contains(want, StringComparison.Ordinal)} camera={camera?.ToString(CultureInfo.InvariantCulture) ?? "none"}");
        stiffness?.SetCurrentValue(oldStiffness);
        page.SaveCurrentValues();

        // Closing the page undoes what was not applied.
        var fov = page.SliderOf("Render.FieldOfView");
        var oldFov = prefs.GetFloat("Render.FieldOfView");
        fov?.SetScrollbarPosition(1f);
        var moved = prefs.GetFloat("Render.FieldOfView");
        await ClosePanelAsync(shell, GameOptionsPanel.PanelId);
        await Frames(1);
        Check(closeName, fov is not null && moved != oldFov && prefs.GetFloat("Render.FieldOfView") == oldFov, string.Create(CultureInfo.InvariantCulture, $"moved_to={moved} after_close={prefs.GetFloat("Render.FieldOfView")} was={oldFov}"));

        // The mouse turning defaults (the Gameplay tab's button broadcasts global message 12): retail's six values, the page committed; then the old values go back.
        var putBackTheMouseTurning = KeepTheMouseTurningPreferences(tab);
        var commits = page.Commits;
        var lines = page.MouseTurningLines;
        var toChange = ConfigPageRules.MouseTurning.Count(r => !prefs.Get(r.Preference).Equals(r.Value));
        page.Manager.BroadcastGlobalMessage(ConfigPageRules.MouseTurningMessage, 0);
        await Frames(1);
        var turned = ConfigPageRules.MouseTurning.All(r => prefs.Get(r.Preference).Equals(r.Value));
        Check(turningName, turned && page.Commits == commits + 1 && !page.Changed, $"values_set={turned} commits={page.Commits - commits} lines_written={page.MouseTurningLines - lines} of {toChange} changed (a line needs the user's acclient.exe)");
        putBackTheMouseTurning();

        await GraphicsRowsCheckAsync(prefs, graphicsName);

        // A new resolution: no question on the first frame, the question on the second; No puts it back; the window is never touched in an automated run.
        await OpenPanelAsync(shell, GameOptionsPanel.PanelId, 4);
        panel?.OpenTab(UiConfigPage.TabButtonId);
        await Frames(1);
        var menu = page.MenuOf("Display.Resolution");
        if (menu is null || menu.ItemCount < 2)
        {
            Log.Info("checks", $"{resolutionName}: skipped, the display list has {menu?.ItemCount ?? 0} row(s) (the adapter listed no mode, or only the window's size)");
            Check(resolutionName, false, $"skipped: rows={menu?.ItemCount ?? 0}, one size only (the adapter listed no mode, or only the window's size), so the confirmation was not tested");
        }
        else
        {
            var oldSize = prefs.GetChoice("Display.Resolution");
            var window = Godot.DisplayServer.WindowGetSize();
            var other = Enumerable.Range(0, menu.ItemCount).First(i => menu.Values[i] != oldSize);
            uint context = 0;
            void Opened(UiDialogOpened d) => context = d.Context;
            page.Manager.Dialogs.DialogOpened += Opened;
            menu.Choose(other);
            await Frames(1);
            var firstFrame = context;
            await Frames(2);
            var asked = context;
            page.Manager.Dialogs.DialogOpened -= Opened;
            if (asked != 0 && page.Manager.Dialogs.Find(asked) is { } dialog && dialog.GetChildRecursive(UiConfirmationDialog.NoButton) is { } no)
            {
                no.BroadcastElementMessage(Lifestone.Client.RetailUi.Core.UiMessageIds.ButtonClick);
            }

            await Frames(2);
            var after = Godot.DisplayServer.WindowGetSize();
            Check(
                resolutionName,
                firstFrame == 0 && asked != 0 && prefs.GetChoice("Display.Resolution") == oldSize && after == window,
                string.Create(CultureInfo.InvariantCulture, $"first_frame_dialog={firstFrame} asked={asked} back={prefs.GetChoice("Display.Resolution") == oldSize} window={window.X}x{window.Y}->{after.X}x{after.Y}"));
        }

        await ClosePanelAsync(shell, GameOptionsPanel.PanelId);
    }

    /// <summary>
    /// What <c>Render::UpdateFromPreferences</c> applies, read back from the state each sets (docs/retail-ui.md section 21.8.1): Anisotropic and VeryLow put the filter, its anisotropy and both halvings in the
    /// shader globals; detail textures off clears their switch; the degrade rows give the objects the player's bias and distance; a new draw distance reaches the streaming planner (or is reported
    /// pinned by <c>--load-radius</c>). Every value is put back, and the state read again.
    /// </summary>
    private async Task GraphicsRowsCheckAsync(UserPreferences prefs, string name)
    {
        string[] rows = ["Render.TextureFiltering", "Render.LandscapeTextureDetail", "Render.EnvironmentTextureDetail", "Render.BuildingDetailTextures", "Render.AutomaticDegrades", "Render.GraphicsPerformance",
            "Render.DegradeDistance", "Render.LandscapeDrawDistance"];
        var olds = rows.Select(r => prefs.Get(r)).ToArray();
        var radiusBefore = _main.GetNodeOrNull<Lifestone.Game.World.WorldRoot>("WorldRoot") is { IsInitialized: true } world ? world.Streamer.Planner.Settings.LoadRadius : -1;
        prefs.Set("Render.TextureFiltering", 3u, userRequested: false);
        prefs.Set("Render.LandscapeTextureDetail", 4u, userRequested: false);
        prefs.Set("Render.EnvironmentTextureDetail", 4u, userRequested: false);
        prefs.Set("Render.BuildingDetailTextures", false, userRequested: false);
        prefs.Set("Render.AutomaticDegrades", false, userRequested: false);
        prefs.Set("Render.GraphicsPerformance", -0.5f, userRequested: false);
        prefs.Set("Render.DegradeDistance", 20f, userRequested: false);
        var wantRadius = radiusBefore == 3 ? 5u : 3u;
        prefs.Set("Render.LandscapeDrawDistance", wantRadius, userRequested: false);
        await Frames(1);
        // The values RenderGlobals wrote to the shader globals, from its written copy: Godot reads no global back outside the editor (docs/session.md section 33, engine notes),
        // so this proves the option reached the writer, not what the shaders sample.
        var filter = Lifestone.Game.Render.RenderGlobals.Written.TextureFilter;
        var land = Lifestone.Game.Render.RenderGlobals.Written.LandMipFloor;
        var surface = Lifestone.Game.Render.RenderGlobals.Written.SurfaceMipFloor;
        var detail = Lifestone.Game.Render.RenderGlobals.Written.DetailOn;
        var aniso = GetViewport().AnisotropicFilteringLevel;
        var degrades = _services.Degrades;
        var radiusNow = _main.GetNodeOrNull<Lifestone.Game.World.WorldRoot>("WorldRoot") is { IsInitialized: true } w ? w.Streamer.Planner.Settings.LoadRadius : -1;
        var pinned = System.Environment.GetCommandLineArgs().Any(static a => a.StartsWith("--load-radius", StringComparison.Ordinal));
        var radiusOk = pinned ? radiusNow == radiusBefore : radiusNow == (int)wantRadius;
        var detailOk = !_services.Options.DetailTextures || !detail;
        for (var i = 0; i < rows.Length; i++)
        {
            prefs.Set(rows[i], olds[i], userRequested: false);
        }

        await Frames(1);
        var radiusBack = _main.GetNodeOrNull<Lifestone.Game.World.WorldRoot>("WorldRoot") is { IsInitialized: true } back ? back.Streamer.Planner.Settings.LoadRadius : -1;
        var restored = Lifestone.Game.Render.RenderGlobals.Written.TextureFilter == (int)RenderPreferenceRules.FilterOf(prefs.GetChoice("Render.TextureFiltering")).Choice
            && _services.Degrades.Bias == RenderPreferenceRules.DegradesOf(prefs.GetBool("Render.AutomaticDegrades"), prefs.GetFloat("Render.GraphicsPerformance"), prefs.GetFloat("Render.DegradeDistance")).Bias
            && radiusBack == radiusBefore;
        Check(
            name,
            filter == 3 && aniso == Godot.Viewport.AnisotropicFiltering.Anisotropy16X && land == 4f && surface == 3f && detailOk && degrades.Bias == -0.5f && degrades.DegradeDistance == 20f && radiusOk && restored,
            string.Create(CultureInfo.InvariantCulture, $"written_copy: filter={filter} land_halvings={land} surface_halvings={surface} detail_on={detail}; aniso={aniso} (loaded={_services.Options.DetailTextures}) bias={degrades.Bias} degrade_distance={degrades.DegradeDistance} radius={radiusBefore}->{radiusNow} want={wantRadius} pinned={pinned} back={radiusBack} restored={restored}"));
    }
}

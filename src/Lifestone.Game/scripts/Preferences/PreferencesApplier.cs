using Godot;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Game.Audio;
using Lifestone.Game.Core;
using Lifestone.Game.Player;
using Lifestone.Game.Render;

namespace Lifestone.Game.Preferences;

/// <summary>
/// Makes the client preferences act in the game (docs/retail-ui.md section 21.8.1, the effects table): at start and on every change, the sound levels (<see cref="AudioPreferences"/>), the play camera
/// (<see cref="CameraPreferences"/>, through <see cref="PlayerController.CameraModel"/>), the field of view (<see cref="Main.ApplyFieldOfView"/>), vsync, the window's size and mode, the brightness
/// (<see cref="BrightnessOverlay"/>), and what <c>Render::UpdateFromPreferences</c> (11.6096 0x0054E460) applies: the texture detail and filter (<see cref="RenderGlobals.ApplyTextures"/>), the landscape's
/// draw radius (<see cref="Main.ApplyDrawRadius"/>), the buildings' detail textures (<see cref="RenderGlobals.ApplyDetail"/>), the multi-pass alpha (<see cref="MaterialFactory.SetMultiPassAlpha"/>) and
/// the degrades (<see cref="GameServices.Degrades"/>). At exit the file is written when a value changed (retail's <c>Client::CleanupPreferences</c>, 11.6096 0x004115A0).
/// </summary>
/// <remarks>
/// <para><b>Pins</b>: an option the run was given wins for the run (logged once): <c>--fov</c> over <c>Render.FieldOfView</c>, <c>--vsync</c> over <c>Display.SyncToRefresh</c>, <c>--load-radius</c> over
/// <c>Render.LandscapeDrawDistance</c>, <c>--detail=off</c> (no detail textures loaded) over <c>Render.BuildingDetailTextures</c>, Godot's <c>--resolution</c>, <c>--fullscreen</c>/<c>-f</c>,
/// <c>--windowed</c> and <c>--maximized</c> over the window. <b>Automated runs</b> (frames, checks, captures) never change the window and keep play-only-when-active off, so a recording made with another
/// window active keeps its sound.</para>
/// <para><b>Full screen</b> fills the screen and draws the frame at the chosen resolution, scaled to the screen with its aspect kept (the root window's content scale), where retail switched the display's
/// mode (<c>Device::ChangePresentation</c>, 0x0043A510). Lifestone never changes a display setting.</para>
/// </remarks>
public sealed partial class PreferencesApplier : Node
{
    private static readonly string[] TexturePreferences = ["Render.LandscapeTextureDetail", "Render.EnvironmentTextureDetail", "Render.TextureFiltering"];
    private static readonly string[] DegradePreferences = ["Render.AutomaticDegrades", "Render.GraphicsPerformance", "Render.DegradeDistance"];

    private readonly UserPreferences _prefs;
    private readonly GameServices _services;
    private readonly Main _main;
    private readonly bool _automated;
    private readonly bool _retailInterfaceVolume;
    private readonly bool _retailAmbientVolume;
    private readonly bool _windowPinned;
    private readonly bool _radiusPinned;
    private bool _radiusPending;
    private bool _texturesAtStart;
    private readonly HashSet<string> _logged = new(StringComparer.Ordinal);
    private BrightnessOverlay? _overlay;
    private PlayerController? _player;
    private IDisposable? _cameraFollow;
    private AudioService? _audio;
    private bool _active = true;

    /// <summary>The applier of <paramref name="prefs"/> under <paramref name="main"/>.</summary>
    public PreferencesApplier(UserPreferences prefs, GameServices services, Main main, UiRetailGlitches glitches)
    {
        _prefs = prefs;
        _services = services;
        _main = main;
        _automated = services.Options.IsAutomated;
        _retailInterfaceVolume = (glitches & UiRetailGlitches.InterfaceVolume) != 0;
        _retailAmbientVolume = (glitches & UiRetailGlitches.AmbientVolume) != 0;
        var args = OS.GetCmdlineArgs();
        _windowPinned = args.Any(static a => a is "--fullscreen" or "-f" or "--windowed" or "-w" or "--maximized" or "-m" || a.StartsWith("--resolution", StringComparison.Ordinal));
        _radiusPinned = OS.GetCmdlineUserArgs().Concat(args).Any(static a => a.StartsWith("--load-radius", StringComparison.Ordinal));
        Name = "PreferencesApplier";
    }

    /// <inheritdoc/>
    public override void _Ready()
    {
        _overlay = new BrightnessOverlay();
        AddChild(_overlay);
        _prefs.Changed += OnChanged;
        foreach (var def in _prefs.Defs)
        {
            Apply(def.Name, initial: true);
        }
    }

    /// <inheritdoc/>
    /// <remarks>The audio service and the player controller can come after the preferences: each new one takes them once. Two reference compares a frame.</remarks>
    public override void _Process(double delta)
    {
        if (_radiusPending)
        {
            ApplyDrawRadius(initial: true);
        }

        if (!ReferenceEquals(AudioService.Current, _audio))
        {
            _audio = AudioService.Current;
            ApplyAudio();
        }

        if (!ReferenceEquals(PlayerController.Current, _player))
        {
            _cameraFollow?.Dispose();
            _cameraFollow = null;
            _player = PlayerController.Current;
            if (_player is not null)
            {
                CameraPreferences.Apply(_prefs, _player.CameraModel);
                _cameraFollow = CameraPreferences.Follow(_prefs, _player.CameraModel);
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>The window's focus is retail's active-application flag (<c>Device::Activate</c> 0x004392F0 and <c>Deactivate</c> 0x00439320), which gates every sound while
    /// <c>Sound.PlaySoundOnlyWhenActive</c> is on (<c>SoundManager::PlaySoundInternal</c> 0x00550AD0).</remarks>
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusIn || what == NotificationApplicationFocusOut)
        {
            _active = what == NotificationApplicationFocusIn;
            if (AudioService.Current is { } audio)
            {
                audio.Sound.ApplicationActive = _active;
            }
        }
    }

    /// <inheritdoc/>
    public override void _ExitTree()
    {
        _prefs.Changed -= OnChanged;
        _cameraFollow?.Dispose();
        _cameraFollow = null;
        if (_prefs.Dirty && _prefs.Save())
        {
            Log.Info("preferences", $"{UserPreferences.FileName} written at exit (Client::CleanupPreferences)");
        }
    }

    private void OnChanged(PreferenceChanged change) => Apply(change.Name, initial: false);

    private void Apply(string name, bool initial)
    {
        if (AudioPreferences.IsSound(name))
        {
            ApplyAudio();
            return;
        }

        switch (name)
        {
            case "Render.FieldOfView":
                if (_services.Options.Fov is not null)
                {
                    Once("pin:fov", "the field of view is pinned by --fov for this run; the Config tab's Render.FieldOfView is saved but not applied");
                }
                else if (!initial)
                {
                    _main.ApplyFieldOfView();
                }

                return;
            case "Render.ScreenBrightness":
                _overlay?.SetBrightness(_prefs.GetFloat(name));
                return;
            case "Display.SyncToRefresh":
                if (_services.Options.VSyncGiven)
                {
                    Once("pin:vsync", "vsync is pinned by --vsync for this run; the Config tab's Display.SyncToRefresh is saved but not applied");
                }
                else
                {
                    // Retail makes the device with the saved value (Device::InitializeDisplayPreferences, 11.6096 0x0043B2D0), so the file's value applies at start too; FramePacing keeps the cap
                    // rule (vsync off is capped at the refresh rate unless --max-fps says otherwise).
                    var vsync = _prefs.GetBool(name) ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled;
                    if (!initial || DisplayServer.WindowGetVsyncMode() != vsync)
                    {
                        FramePacing.Apply(vsync, _services.Options.MaxFps);
                        Log.Info("preferences", "vsync follows Display.SyncToRefresh", ("on", _prefs.GetBool(name)), ("at_start", initial));
                    }
                }

                return;
            case "Display.Resolution":
            case "Display.FullScreen":
                ApplyWindow(name, initial);
                return;
            case "Render.LandscapeTextureDetail":
            case "Render.EnvironmentTextureDetail":
            case "Render.TextureFiltering":
                ApplyTextures(initial);
                return;
            case "Render.LandscapeDrawDistance":
                ApplyDrawRadius(initial);
                return;
            case "Render.BuildingDetailTextures":
                ApplyDetail(initial);
                return;
            case "Render.MultiPassAlpha":
                ApplyMultiPassAlpha(initial);
                return;
            case "Render.AutomaticDegrades":
            case "Render.GraphicsPerformance":
            case "Render.DegradeDistance":
                ApplyDegrades(initial);
                return;
        }
    }

    /// <summary>
    /// <c>Render::UpdateFromPreferences</c>: the landscape's and the surfaces' texture halvings and the texture filter (<see cref="RenderPreferenceRules"/>). Retail reloads its textures at the new size
    /// (<c>Render::FlushGraphicsResources</c>, 0x0054E260); Lifestone keeps the full chain and starts sampling that many levels down, which is the same picture without the reload. The root viewport's
    /// anisotropy is the device's highest under Anisotropic and off otherwise.
    /// </summary>
    private void ApplyTextures(bool initial)
    {
        if (initial && _texturesAtStart)
        {
            return; // the three rows load together; once is enough at start
        }

        var land = RenderPreferenceRules.LandscapeTextureShift(_prefs.GetChoice(TexturePreferences[0]));
        var environment = _prefs.GetChoice(TexturePreferences[1]);
        var surface = RenderPreferenceRules.SurfaceTextureShift(environment);
        if (_services.Textures is { HighResInstalled: true } && !RenderPreferenceRules.RetailDrawsHighResLevel(environment))
        {
            // Lifestone always draws the high-resolution level (docs/textures.md section 4, a divergence left to the owner since the first milestone); the row changes only the halving.
            Once($"todo:texture-level:{environment}", $"TODO(texture-detail-level): Render.EnvironmentTextureDetail {environment} would draw the portal level of every two-level texture in retail " +
                "(Render::ShouldDropHighDetail); Lifestone keeps drawing the high-resolution level and applies only the halving");
        }

        var filter = RenderPreferenceRules.FilterOf(_prefs.GetChoice(TexturePreferences[2]));
        RenderGlobals.ApplyTextures(filter, land, surface);
        GetViewport().AnisotropicFilteringLevel = filter.Anisotropic ? Viewport.AnisotropicFiltering.Anisotropy16X : Viewport.AnisotropicFiltering.Disabled;
        _texturesAtStart = true;
        Log.Info("preferences", "textures follow the Config tab (Render::UpdateFromPreferences)", ("landscape_halvings", land), ("surface_halvings", surface), ("filter", filter.Choice), ("mip_bias", filter.MipBias),
            ("anisotropic", filter.Anisotropic), ("at_start", initial));
    }

    /// <summary><c>SmartBox::set_mid_radius</c> from <c>Render::UpdateFromPreferences</c>: the streamed world's load radius; pinned by <c>--load-radius</c>.</summary>
    private void ApplyDrawRadius(bool initial)
    {
        _radiusPending = false;
        if (_radiusPinned)
        {
            Once("pin:radius", "the landscape draw radius is pinned by --load-radius for this run; the Config tab's Render.LandscapeDrawDistance is saved but not applied");
            return;
        }

        var radius = RenderPreferenceRules.DrawRadius(_prefs.GetChoice("Render.LandscapeDrawDistance"));
        if (_main.ApplyDrawRadius(radius) is null)
        {
            _radiusPending = initial; // the streamed world is not up yet: try again each frame until it is
        }
    }

    /// <summary>
    /// <c>SmartBox::SetDetailTexturing</c> (0x00451E30): the buildings' and cells' detail pass, at once; <c>--detail=off</c> loads no detail textures, so it pins the switch off, and a cell's multi-pass alpha
    /// draws as retail's does with no detail surface (<see cref="Lifestone.Client.Rendering.SurfaceShaderVariant.MultiPassSkipsWithDetail"/>).
    /// </summary>
    private void ApplyDetail(bool initial)
    {
        var on = _prefs.GetBool("Render.BuildingDetailTextures");
        if (!_services.Options.DetailTextures)
        {
            RenderGlobals.ApplyDetail(false);
            Once("pin:detail", "--detail=off loaded no detail textures: the Config tab's Render.BuildingDetailTextures is saved but not applied");
            return;
        }

        RenderGlobals.ApplyDetail(on);
        Log.Info("preferences", "detail textures follow Render.BuildingDetailTextures (SmartBox::SetDetailTexturing)", ("on", on), ("at_start", initial));
    }

    /// <summary><c>D3DPolyRender::DrawMesh</c>'s second pass over alpha-tested surfaces (<see cref="MaterialFactory.MultiPassAlpha"/>), switched on every material at once.</summary>
    private void ApplyMultiPassAlpha(bool initial)
    {
        var on = _prefs.GetBool("Render.MultiPassAlpha");
        if (_services.Render.Materials.MultiPassAlpha == on)
        {
            return;
        }

        var changed = _services.Render.Materials.SetMultiPassAlpha(on);
        Log.Info("preferences", "multi-pass alpha follows Render.MultiPassAlpha (D3DPolyRender::DrawMesh)", ("on", on), ("materials", changed), ("at_start", initial));
    }

    /// <summary>The degrades (<see cref="RenderPreferenceRules.DegradesOf"/>): every object, avatar and particle takes them at its next frame.</summary>
    private void ApplyDegrades(bool initial)
    {
        var degrades = RenderPreferenceRules.DegradesOf(_prefs.GetBool(DegradePreferences[0]), _prefs.GetFloat(DegradePreferences[1]), _prefs.GetFloat(DegradePreferences[2]));
        if (degrades == _services.Degrades)
        {
            return;
        }

        _services.Degrades = degrades;
        Log.Info("preferences", "degrades follow the Config tab (GfxObjDegradeInfo::get_degrade)", ("bias", degrades.Bias), ("degrade_distance", degrades.DegradeDistance), ("object_bias", degrades.ObjectBias),
            ("at_start", initial));
    }

    private void ApplyAudio()
    {
        if (AudioService.Current is not { } audio)
        {
            return;
        }

        audio.Sound.ApplicationActive = _active;
        audio.Sound.Levels = AudioPreferences.LevelsOf(_prefs, _retailInterfaceVolume, _retailAmbientVolume, _automated ? false : null);
        if (_automated && _prefs.GetBool("Sound.PlaySoundOnlyWhenActive"))
        {
            Once("pin:active", "an automated run keeps Sound.PlaySoundOnlyWhenActive off (a recording made with another window active keeps its sound)");
        }
    }

    private void ApplyWindow(string name, bool initial)
    {
        if (_automated)
        {
            Once("window:automated", "an automated run never changes the window: the Config tab's Display.Resolution and Display.FullScreen are saved but not applied (tests and frames stay at their size, D57)");
            return;
        }

        if (_windowPinned)
        {
            Once("window:pinned", "the window is pinned by the command line (--resolution, --fullscreen, --windowed, --maximized) for this run; the Config tab's display preferences are saved but not applied");
            return;
        }

        var full = _prefs.GetBool("Display.FullScreen");
        var mode = DisplayServer.WindowGetMode();
        var isFull = mode is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        if (name == "Display.FullScreen" && full != isFull)
        {
            if (!full)
            {
                DrawAtScreenSize();
            }

            DisplayServer.WindowSetMode(full ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
            Log.Info("preferences", "the window follows Display.FullScreen", ("full_screen", full), ("at_start", initial));
            if (!full)
            {
                ApplyWindow("Display.Resolution", initial); // back in a window, at the chosen size
                return;
            }
        }

        if (full)
        {
            DrawAtResolution(initial);
            return;
        }

        if (name == "Display.Resolution")
        {
            var (w, h) = DisplayModes.Unpack(_prefs.GetChoice(name));
            var screen = DisplayServer.ScreenGetSize();
            var now = DisplayServer.WindowGetSize();
            if (w <= 0 || h <= 0 || w > screen.X || h > screen.Y || (now.X == w && now.Y == h))
            {
                return; // a size that no longer fits keeps the window as it is
            }

            DisplayServer.WindowSetSize(new Vector2I(w, h));
            var position = DisplayServer.WindowGetPosition();
            DisplayServer.WindowSetPosition(new Vector2I(Math.Clamp(position.X, 0, Math.Max(0, screen.X - w)), Math.Clamp(position.Y, 0, Math.Max(0, screen.Y - h))));
            Log.Info("preferences", "the window follows Display.Resolution", ("size", DisplayModes.Text((w, h))), ("at_start", initial));
        }
    }

    /// <summary>
    /// Full screen at <c>Display.Resolution</c>: the frame is drawn at that size and scaled to the screen with its aspect kept (the root window's content scale), as a display switched to that mode shows
    /// it; at the screen's own size, no scaling.
    /// </summary>
    private void DrawAtResolution(bool initial)
    {
        var (w, h) = DisplayModes.Unpack(_prefs.GetChoice("Display.Resolution"));
        var screen = DisplayServer.ScreenGetSize();
        if (w <= 0 || h <= 0 || (w == screen.X && h == screen.Y))
        {
            DrawAtScreenSize();
            return;
        }

        var root = GetTree().Root;
        if (root.ContentScaleMode == Window.ContentScaleModeEnum.Viewport && root.ContentScaleSize == new Vector2I(w, h))
        {
            return;
        }

        root.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
        root.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        root.ContentScaleSize = new Vector2I(w, h);
        Log.Info("preferences", "full screen draws at Display.Resolution, scaled to the screen", ("size", DisplayModes.Text((w, h))), ("screen", screen), ("at_start", initial));
    }

    /// <summary>The frame at the window's own size (windowed, or full screen at the screen's size).</summary>
    private void DrawAtScreenSize()
    {
        var root = GetTree().Root;
        if (root.ContentScaleMode != Window.ContentScaleModeEnum.Disabled)
        {
            root.ContentScaleMode = Window.ContentScaleModeEnum.Disabled;
            Log.Info("preferences", "the frame is drawn at the window's own size again");
        }
    }

    private void Once(string key, string message)
    {
        if (_logged.Add(key))
        {
            Log.Warn("preferences", message);
        }
    }
}

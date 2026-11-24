using Godot;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Game.Core;

namespace Lifestone.Game.Preferences;

/// <summary>
/// Loads the client preferences (<c>UserPreferences.ini</c>; docs/retail-ui.md section 21.8.1) with the retail UI, from the same store as the window layouts (<c>--layout-store</c>: memory for the checks and the
/// review frames, the Godot user data otherwise), as retail's <c>Client::InitPreferences</c> (11.6096 0x00412310) reads its file at start. The display preferences start as the live window (retail's
/// <c>GetValue</c> reads the live variable) before the file is read.
/// </summary>
public static class ClientPreferencesHost
{
    /// <summary>Makes, loads and installs the preferences; logs one INFO line with what the file gave.</summary>
    public static UserPreferences Load(GameServices services, IScreenLayoutStore store, bool memoryStore)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(store);
        var prefs = new UserPreferences(log: GodotLogSink.Instance) { Store = store };
        var size = DisplayServer.WindowGetSize();
        var screen = DisplayServer.ScreenGetSize();
        var mode = DisplayServer.WindowGetMode();
        prefs.Initialize("Display.Resolution", DisplayModes.Pack(size.X, size.Y));
        prefs.Initialize("Display.FullScreen", mode is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen);
        prefs.Initialize("Display.SyncToRefresh", services.Options.VSync != DisplayServer.VSyncMode.Disabled);
        var adapter = Win32DisplayModes.List((nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle), out var device);
        if (adapter.Count > 0)
        {
            prefs.DisplayModeChoices = DisplayModes.FromAdapter(adapter, (size.X, size.Y));
            Log.Info("preferences", "display modes listed (Device::InitializeDisplayPreferences)", ("adapter_modes", adapter.Count), ("menu_sizes", prefs.DisplayModeChoices.Count), ("screen", screen),
                ("display", device ?? "primary"));
        }
        else
        {
            Log.Warn("preferences", "the display adapter's modes could not be listed (EnumDisplaySettingsW gave none, or the host is not Windows); the resolution menu holds the current size alone", ("screen", screen));
        }
        string? text = null;
        try
        {
            text = store.Read(UserPreferences.FileName);
        }
        catch (IOException e)
        {
            Log.Warn("preferences", $"{UserPreferences.FileName} could not be read; the preferences keep their start values", ("problem", e.Message));
        }

        var load = prefs.Load(text);
        Log.Info(
            "preferences",
            text is null ? "preferences: no file yet, retail's start values" : "preferences loaded",
            ("file", UserPreferences.FileName),
            ("store", memoryStore ? "memory" : "user data"),
            ("applied", load.Applied),
            ("unknown", load.Unknown),
            ("bad", load.Bad));
        services.Preferences = prefs;
        return prefs;
    }
}

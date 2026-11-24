using Lifestone.Client.Diagnostics;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// The controller of the options page's Config tab (<see cref="UiConfigPage"/>; docs/retail-ui.md section 21.8.1), the house tab's pattern: built once in the shell's staged wiring over the client
/// preferences (<see cref="UiServices.Preferences"/>). It builds the rows, shows the live values (retail's login reload), writes <c>UserPreferences.ini</c> at each commit (a Lifestone addition: retail writes
/// it at exit, <c>Client::CleanupPreferences</c> 11.6096 0x004115A0, which the host also does), and keeps the rows following an outside change of a preference.
/// </summary>
public sealed class GameConfigTab : IGamePanel, IDisposable
{
    private readonly UserPreferences _prefs;
    private readonly ILogSink _log;
    private bool _disposed;

    private GameConfigTab(UiConfigPage page, UserPreferences prefs, ILogSink log, bool retailStaleRows)
    {
        Page = page;
        _prefs = prefs;
        _log = log;
        RetailStaleRows = retailStaleRows;
        page.Committed += OnCommitted;
        prefs.Changed += OnPreferenceChanged;
    }

    /// <summary>Retail's stale rows (<c>--retail-option-stale-rows</c>): an outside change is not followed.</summary>
    public bool RetailStaleRows { get; set; }

    /// <summary>The Config tab.</summary>
    public UiConfigPage Page { get; }

    /// <summary>The preferences.</summary>
    public UserPreferences Preferences => _prefs;

    /// <summary>The character's options, whose waiting change each Apply saves (the shell's <see cref="GameOptions"/>; null in a rig without them).</summary>
    public GameOptions? CharacterOptions { get; set; }

    /// <inheritdoc/>
    public uint PanelId => GameOptionsPanel.PanelId;

    /// <summary>The list's rows (headers, options and separators).</summary>
    public IReadOnlyList<UiElement> Rows => Page.List?.Items ?? [];

    /// <summary>
    /// Makes the controller over several steps (the staged wiring runs each in a unit of its own; <c>GamePanels.S02.cs</c> queues it): a header's rows a step, then the reload, then the controller. Ends without
    /// one, with the reason logged, when the page is missing.
    /// </summary>
    public static IEnumerable<GameConfigTab?> Build(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        return BuildSteps(panels);
    }

    private static IEnumerable<GameConfigTab?> BuildSteps(GamePanels panels)
    {
        var manager = panels.Context.Manager;
        var log = manager.Services.Log;
        if (panels.Host.ElementFor(GameOptionsPanel.PanelId)?.GetChildRecursive(UiConfigPage.PageId) is not UiConfigPage page)
        {
            log.Error(UiElementManager.Category, $"gmConfigUI: the options page's Config tab 0x{UiConfigPage.PageId:X8} is missing or not of class 0x{UiConfigPage.RetailClassId:X8}; it is not built (TODO(config-page-missing))");
            yield break;
        }

        if (manager.Services.Preferences is not { } prefs)
        {
            // A rig or host without a preferences file: the tab works on retail's start values and saves nothing.
            prefs = new UserPreferences(log: log);
            manager.Services.Preferences = prefs;
            log.Warn(UiElementManager.Category, "gmConfigUI: the host gave no client preferences (UiServices.Preferences); the Config tab shows retail's start values and writes no file");
        }

        var glitches = manager.Services.RetailGlitches;
        page.MouseTurningText = manager.Services.MouseTurningText;
        page.Chat = panels.Screen.Chat?.ChatSink;
        page.RetailMouseTurningText = (glitches & UiRetailGlitches.MouseTurningText) != 0;
        foreach (var _ in page.InitOptionSteps(prefs, prefs.DisplayModeChoices, (glitches & UiRetailGlitches.OptionSliderState) != 0))
        {
            yield return null;
        }

        page.ReloadOptions(); // CM_Character::SendNotice_ReloadOptions after the player description: the rows show the live values
        page.SaveCurrentValues(commit: false);
        log.Info(UiElementManager.Category, $"gmConfigUI: the Config tab lists {page.Options.Count} options in {page.List?.Items.Count ?? 0} rows");
        yield return new GameConfigTab(page, prefs, log, (glitches & UiRetailGlitches.OptionStaleRows) != 0) { CharacterOptions = panels.Screen.Options };
    }

    /// <inheritdoc/>
    /// <remarks>The options page showed with the Config tab open: the page's show rule (a reload of the saved values). Lifestone's element runtime tells only the element whose own flag changed, so the
    /// options page's show and hide reach the tab through its controller; the tab's own show and hide (a tab switch) reach it directly.</remarks>
    public void OnShown()
    {
        if (Page.IsShown)
        {
            Page.SaveCurrentValues(commit: false);
        }
    }

    /// <inheritdoc/>
    /// <remarks>The options page closed: the page's hide rule (<c>PlayerOptionPage::OnVisibilityChanged</c>, 11.6096 0x004F3340), every change not applied is undone.</remarks>
    public void OnHidden() => Page.RestoreSavedValues();

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Page.Committed -= OnCommitted;
        _prefs.Changed -= OnPreferenceChanged;
    }

    private void OnCommitted()
    {
        CharacterOptions?.SaveToServer(force: false); // PlayerOptionPage::SaveCurrentValues (0x004F3370) sends a waiting character option change first, from any of its pages
        if (_prefs.Store is null)
        {
            return;
        }

        if (_prefs.Save())
        {
            _log.Info("preferences", $"{UserPreferences.FileName} written (the Config tab's Apply)");
        }
    }

    // The glitch fix (--retail-option-stale-rows restores retail): an outside write (another window, a host pin, S05's @render) shows at once on a row the player is not editing. The page's own writes leave the option equal to the new value.
    private void OnPreferenceChanged(PreferenceChanged change)
    {
        if (Page.IsBuilt && !RetailStaleRows)
        {
            Page.Follow(change.Name);
        }
    }
}

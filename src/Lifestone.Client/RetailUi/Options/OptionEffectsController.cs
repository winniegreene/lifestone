using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// The shell side of the character options' effects (docs/retail-ui.md section 21.8): the toggle keys' resolver (<see cref="Toggles"/>), the world view's name tooltip
/// (<see cref="Tooltip"/>) and the chat's language filter (<see cref="FilterLine"/>). It serves the options page (10), so <see cref="GamePanels"/> disposes it, and it refreshes the Character tab's boxes
/// when the page shows with no unapplied edit (registering on the page replaces the host's own refresh). The play-mode effects (run, sky, auto-target, the camera) are in the game's <c>PlayMode.OptionEffects.cs</c>.
/// </summary>
public sealed class OptionEffectsController : IGamePanel, IDisposable
{
    private readonly GamePlayScreen _screen;
    private readonly GameOptions _options;
    private readonly ILogSink _log;
    private readonly ChatLanguageFilter _filter;
    private readonly WorldHoverTooltip? _tooltip;
    private readonly GameChat? _chat;
    private bool _hookTodoLogged;

    /// <summary>The effects over the shell's <paramref name="options"/>.</summary>
    public OptionEffectsController(UiLoginContext context, GamePlayScreen screen, GameOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        var manager = context.Manager;
        _log = manager.Services.Log;
        Toggles = new OptionToggleKeys(options, _log);
        var tables = manager.Services.TabooTable;
        _filter = new ChatLanguageFilter(() => tables?.Invoke(), manager.Services.RetailGlitches, todo => _log.Warn(UiElementManager.Category, todo));
        if (screen.SmartBoxViewport is { } viewport)
        {
            _tooltip = new WorldHoverTooltip(manager, viewport, options, context.Session)
            {
                FoundObject = () => manager.CursorState.FoundObject, // the pointer's hover search (UIElement_SmartBoxWrapper::FindObject 0x004E60C0)
            };
        }
        else
        {
            _log.Warn(UiElementManager.Category, "the gameplay layout has no world viewport (0x10000436); the ShowTooltips option shows no world name tooltip");
        }

        FilterLine = Filter;
        if (screen.Chat is { } chat)
        {
            chat.LanguageFilter = FilterLine; // AddTextToScroll filters every line first
            _chat = chat;
        }

        _options.Changed += OnOptionChanged;
        HookTodo(); // a character whose description has FilterLanguage on, who never opens the options page, is told too
    }

    /// <inheritdoc/>
    public uint PanelId => GameOptionsPanel.PanelId;

    /// <summary>The option toggle keys' resolver (input map 0x10000008) over the option table, which the world keys hand the map's actions to (docs/retail-ui.md section 21.8).</summary>
    public OptionToggleKeys Toggles { get; }

    /// <summary>The world view's name tooltip; null without a world viewport. Its <c>FoundObject</c> is the pointer's hover search (<see cref="UiCursorState.FoundObject"/>).</summary>
    internal WorldHoverTooltip? Tooltip => _tooltip;

    /// <summary>The object under the pointer for the world tooltip (<see cref="UiCursorState.FoundObject"/> unless a test or a play check sets another); null without a world viewport.</summary>
    public Func<uint>? FoundObject
    {
        get => _tooltip?.FoundObject;
        set
        {
            if (_tooltip is not null)
            {
                _tooltip.FoundObject = value;
            }
        }
    }

    /// <summary>The world tooltip's text now (null: none).</summary>
    public string? TooltipShown => _tooltip?.Shown;

    /// <summary>
    /// The language filter for each chat line (<c>ClientSystem::AddTextToScroll</c> 0x005649F0), set as the shell's <see cref="GameChat.LanguageFilter"/>: the line starred when FilterLanguage is on, else as it is.
    /// </summary>
    public Func<string, string> FilterLine { get; }

    /// <summary>How many lines went through <see cref="FilterLine"/>.</summary>
    public int Filtered { get; private set; }

    /// <inheritdoc/>
    public void OnShown()
    {
        if (_screen.OptionsPanel is { } panel && !panel.Boxes.Any(static b => b.Changed))
        {
            panel.Refresh(); // also when a page that overlaid this one closes: unapplied edits are kept
        }

        HookTodo();
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _options.Changed -= OnOptionChanged;
        if (_chat is not null && _chat.LanguageFilter == FilterLine)
        {
            _chat.LanguageFilter = null;
        }

        _tooltip?.Dispose();
    }

    private void OnOptionChanged(PlayerOptionDef option)
    {
        if (option == PlayerOptionTable.FilterLanguage)
        {
            HookTodo();
        }
    }

    // Retail filters in AddTextToScroll. A shell with no main chat has nothing to filter: an on option is named once.
    private void HookTodo()
    {
        if (!_hookTodoLogged && _chat is null && _options.Get(PlayerOptionTable.FilterLanguage))
        {
            _hookTodoLogged = true;
            _log.Warn(UiElementManager.Category, "TODO(s23-language-filter-hook): FilterLanguage is on, but the shell has no main chat (GameChat) to filter");
        }
    }

    private string Filter(string line)
    {
        if (!_options.Get(PlayerOptionTable.FilterLanguage))
        {
            return line;
        }

        Filtered++;
        return _filter.Filter(line);
    }
}

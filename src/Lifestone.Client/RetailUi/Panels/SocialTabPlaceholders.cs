using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// Says on screen when a tab of the social page (page 12) is a placeholder: a tab page whose class has no Lifestone runtime (the class registry stands a generic element in, retail art only) writes one
/// chat line each time it comes to show, and logs <c>TODO(social-tab-placeholder)</c> once. A tab whose class a slice registers is quiet (docs/retail-ui.md section 23.18).
/// </summary>
public sealed class SocialTabPlaceholders : IGamePanel, IUiElementListener, IDisposable
{
    private readonly UiLoginContext _context;
    private readonly UiElementManager _manager;
    private readonly UiPanel _page;
    private readonly List<UiElement> _placeholders = [];
    private readonly HashSet<uint> _shown = [];

    private SocialTabPlaceholders(GamePanels panels, UiPanel page)
    {
        _context = panels.Context;
        _manager = _context.Manager;
        _page = page;
        foreach (var child in page.Children)
        {
            if (page.TryGetTabOfPage(child.ElementId, out _) && !_manager.Registry.IsImplemented(child.ClassId))
            {
                _placeholders.Add(child);
            }
        }

        page.RegisterForElementMessages(this);
    }

    /// <summary>Makes the placeholder notice for the social page; null when the page is missing or every tab has a runtime.</summary>
    public static SocialTabPlaceholders? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        if (panels.Host.ElementFor(GameFellowshipTab.Page) is not UiPanel page)
        {
            return null;
        }

        var made = new SocialTabPlaceholders(panels, page);
        if (made._placeholders.Count == 0)
        {
            made.Dispose();
            return null;
        }

        return made;
    }

    /// <inheritdoc/>
    public uint PanelId => GameFellowshipTab.Page;

    /// <summary>The tab pages that are placeholders, by element id.</summary>
    public IReadOnlyList<uint> PlaceholderTabs => [.. _placeholders.Select(static p => p.ElementId)];

    /// <summary>The placeholder lines written, oldest first.</summary>
    public List<string> Lines { get; } = [];

    /// <inheritdoc/>
    public void OnShown() => Check();

    /// <inheritdoc/>
    public void OnHidden() => Check();

    /// <inheritdoc/>
    public void Step(double now)
    {
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.VisibilityChanged)
        {
            Check();
        }

        return UiListenResult.Default;
    }

    /// <inheritdoc/>
    public void Dispose() => _page.UnregisterForElementMessages(this);

    private void Check()
    {
        foreach (var tab in _placeholders)
        {
            if (!tab.IsShown)
            {
                _shown.Remove(tab.ElementId);
                continue;
            }

            if (!_shown.Add(tab.ElementId))
            {
                continue;
            }

            var name = UiClassRegistry.NameOf(tab.ClassId);
            _manager.LogOnce("social:placeholder:" + tab.ClassId, LogSeverity.Warning, $"TODO(social-tab-placeholder): the social page's {name} tab (0x{tab.ElementId:X8}) has no runtime here; it shows retail art only and says so in chat");
            var line = $"Placeholder: this tab ({name}) is not in Lifestone yet; it shows retail art only.";
            Lines.Add(line);
            if (_context.Notices is { } notices)
            {
                notices.DisplayStringInfo(0, UiStringRef.FromLiteral(line));
            }
        }
    }
}

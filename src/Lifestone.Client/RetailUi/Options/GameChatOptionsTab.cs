using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// The controller of the options page's Chat tab (<see cref="UiChatOptionsPage"/>; docs/retail-ui.md section 21.8), the Config tab's pattern (<see cref="GameConfigTab"/>): it builds the rows over the
/// chat windows when the tab first shows or is first used, not in the shell's staged build (each unit under 8 ms; GamePanels' contract), writes the chat settings and the layout's masks at each Apply
/// (<see cref="GameChat.CommitOptions"/>), and carries the options page's show and hide to the tab.
/// </summary>
public sealed class GameChatOptionsTab : IGamePanel, IUiElementListener, IDisposable
{
    private readonly UiElementManager _manager;
    private readonly GameChat _chat;
    private readonly GameOptionsPanel? _optionsPanel;
    private bool _disposed;

    private GameChatOptionsTab(UiElementManager manager, GameChat chat, GameOptionsPanel? optionsPanel, UiChatOptionsPage page)
    {
        _manager = manager;
        _chat = chat;
        _optionsPanel = optionsPanel;
        Page = page;
        page.Committed += OnCommitted;
        page.RegisterForElementMessages(this);
    }

    /// <summary>Makes the tab's controller (the factory <c>GamePanels.S06.cs</c> queues); null, with the reason logged, when the chat or the page is missing.</summary>
    public static GameChatOptionsTab? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Screen.Chat is not { } chat)
        {
            log.Error(UiElementManager.Category, "gmChatOptionsUI: the shell has no chat windows; the Chat tab is not built");
            return null;
        }

        if (panels.Host.ElementFor(GameOptionsPanel.PanelId)?.GetChildRecursive(UiChatOptionsPage.PageId) is not UiChatOptionsPage page)
        {
            log.Error(UiElementManager.Category, $"gmChatOptionsUI: the options page's Chat tab 0x{UiChatOptionsPage.PageId:X8} is missing or not of class 0x{UiChatOptionsPage.RetailClassId:X8}; it is not built (TODO(config-page-missing))");
            return null;
        }

        return new GameChatOptionsTab(panels.Context.Manager, chat, panels.Screen.OptionsPanel, page) { CharacterOptions = panels.Screen.Options };
    }

    /// <summary>The character's options, whose waiting change each Apply saves (the shell's <see cref="GameOptions"/>; null in a rig without them).</summary>
    public GameOptions? CharacterOptions { get; set; }

    /// <inheritdoc/>
    public uint PanelId => GameOptionsPanel.PanelId;

    /// <summary>The Chat tab.</summary>
    public UiChatOptionsPage Page { get; }

    /// <summary>True once the rows are built.</summary>
    public bool IsBuilt => Page.IsBuilt;

    /// <summary>The page, its rows built first if they are not.</summary>
    public UiChatOptionsPage Built()
    {
        if (!Page.IsBuilt)
        {
            Build();
        }

        return Page;
    }

    /// <inheritdoc/>
    /// <remarks>Registering on page 10 replaced the host's handler (<see cref="GameOptionsPanel.Open"/>, which refreshed the Character tab first): the Character tab is refreshed here so it keeps that.
    /// The options page showed with the Chat tab open: the page's show rule, a reload of the saved values (Lifestone's element runtime tells only the element whose own flag changed).</remarks>
    public void OnShown()
    {
        _optionsPanel?.Refresh();
        if (Page.IsShown)
        {
            if (Page.IsBuilt)
            {
                Page.SaveCurrentValues(commit: false);
            }
            else
            {
                Build();
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>The options page closed: <c>PlayerOptionPage::OnVisibilityChanged</c> (11.6096 0x004F3340), every change not applied is undone.</remarks>
    public void OnHidden()
    {
        if (Page.IsBuilt)
        {
            Page.RestoreSavedValues();
        }
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.VisibilityChanged && ReferenceEquals(message.Element, Page) && Page.Visible && !Page.IsBuilt)
        {
            Build(); // the tab shows for the first time (its header or UIElement_Panel::OpenTab)
        }

        return UiListenResult.Default;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Page.Committed -= OnCommitted;
        Page.UnregisterForElementMessages(this);
    }

    // gmChatOptionsUI::PostInit (11.6096 0x0049F380): the rows, then the reload, whose values the page keeps as saved.
    private void Build()
    {
        var count = Page.InitOptions(_chat);
        Page.ReloadOptions();
        Page.SaveCurrentValues(commit: false);
        _manager.Services.Log.Info(UiElementManager.Category, $"gmChatOptionsUI: the Chat tab lists {count} options in {Page.List?.Items.Count ?? 0} rows");
    }

    // The tab's Apply: PlayerOptionPage::SaveCurrentValues (11.6096 0x004F3370), the tab being a PlayerOptionPage, saves a waiting character option change (GameOptions.SaveToServer),
    // then OptionPage::SaveCurrentValues applies every option.
    private void OnCommitted()
    {
        CharacterOptions?.SaveToServer(force: false);
        _chat.CommitOptions(Page.Opacities?.ToKeep);
        var masks = string.Join(", ", Page.FilterWindows.Select((w, i) => string.Create(CultureInfo.InvariantCulture, $"{w}=0x{Page.Filters[i].Current:X}")));
        _manager.Services.Log.Info(
            UiElementManager.Category,
            string.Create(CultureInfo.InvariantCulture, $"gmChatOptionsUI: applied; masks [{masks}], opacities {Page.IdleSlider?.Current:0.###}/{Page.ActiveSlider?.Current:0.###}"));
    }
}

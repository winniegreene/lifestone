using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The urgent assistance page (panel 14; <c>gmUrgentAssistanceUI</c>, class 0x1000001F, 11.6096 0x004A7BC0 to 0x004A7CC0; docs/retail-ui.md section 23.23): three
/// states passed to the page's children. OK goes to page two; Continue sends the request on the Help chat channel (0x400, GameAction 0x0147) and shows page three; Cancel and Done
/// hide the page and start it over.
/// </summary>
/// <remarks>
/// The send is the chat channel API's, handed in by <c>GamePanels.S21.cs</c>, which always gives one. A page built without one (only tests build it so) stays on page two at Continue, logs why
/// once and puts a labelled line in the spew box: the page never shows "sent" for a request that was not sent. ACE answers a Help channel line with its own placeholder server line.
/// </remarks>
public sealed class GameUrgentAssistancePage : IGamePanel, IUiElementListener, IDisposable
{
    private readonly UiLoginContext _context;
    private readonly UiElementManager _manager;
    private readonly UiElement _page;
    private readonly UiTextElement? _entry;
    private readonly UiElement? _continue;
    private readonly Func<string, bool>? _sendHelp;
    private readonly Action<uint, bool> _setPanelVisibility;
    private bool _disposed;

    private GameUrgentAssistancePage(UiLoginContext context, UiElement page, Func<string, bool>? sendHelp, Action<uint, bool> setPanelVisibility)
    {
        _context = context;
        var manager = context.Manager;
        _manager = manager;
        _page = page;
        _sendHelp = sendHelp;
        _setPanelVisibility = setPanelVisibility;
        _entry = page.GetChildRecursive(SupportPageRules.AssistanceEntryBox) as UiTextElement;
        _continue = page.GetChildRecursive(SupportPageRules.AssistanceContinueButton);
        if (_entry is null || _continue is null)
        {
            manager.Services.Log.Error(UiElementManager.Category, "gmUrgentAssistanceUI: the page lacks its request box or Continue button; it shows its art only (TODO(s21-assistance-layout))");
        }

        // As the abuse page: the children start on page one, which the page names so PageState reads it.
        if (page.State == 0)
        {
            page.SetState(SupportPageRules.AssistancePageOne);
        }

        page.RegisterForElementMessages(this);
    }

    /// <summary>
    /// Makes the controller of page 14 (the factory <c>GamePanels.S21.cs</c> queues); null, with the reason logged, when the page is missing. <paramref name="sendHelp"/> sends the
    /// text on the Help channel and answers whether it was accepted; null until the chat channel API is wired.
    /// </summary>
    public static GameUrgentAssistancePage? Create(GamePanels panels, Func<string, bool>? sendHelp)
    {
        ArgumentNullException.ThrowIfNull(panels);
        if (panels.Host.ElementFor(SupportPageRules.AssistancePage) is not { } page)
        {
            panels.Context.Manager.Services.Log.Error(UiElementManager.Category, $"gmUrgentAssistanceUI: the urgent assistance page (panel {SupportPageRules.AssistancePage}) is missing from the layout; it is not built (TODO(g4-panel-page))");
            return null;
        }

        return new GameUrgentAssistancePage(panels.Context, page, sendHelp, panels.Host.SetPanelVisibility);
    }

    /// <inheritdoc/>
    public uint PanelId => SupportPageRules.AssistancePage;

    /// <summary>The page's state now.</summary>
    public uint PageState => _page.State;

    /// <summary>True when Continue is live.</summary>
    public bool ContinueEnabled => _continue is { } button && button.State != UiStateIds.Ghosted;

    /// <summary>The request box's text.</summary>
    public string Entry => _entry?.Text ?? string.Empty;

    /// <summary>True when a Help channel sender is wired (the shell's page has one).</summary>
    public bool HasSender => _sendHelp is not null;

    /// <summary>How many requests were handed to the sender and accepted.</summary>
    public int Sent { get; private set; }

    /// <inheritdoc/>
    public void OnShown()
    {
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
    }

    /// <inheritdoc/>
    /// <remarks><c>gmUrgentAssistanceUI::ListenToElementMessage</c> (11.6096 0x004A7CC0).</remarks>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        var id = message.ElementId;
        if (message.MessageId == UiMessageIds.ButtonClick)
        {
            switch (id)
            {
                case SupportPageRules.AssistanceCancelButton or SupportPageRules.AssistanceDoneButton:
                    Reset();
                    return UiListenResult.Default;
                case SupportPageRules.AssistanceOkButton:
                    _page.SetState(SupportPageRules.AssistancePageTwo);
                    return UiListenResult.Default;
                case SupportPageRules.AssistanceContinueButton:
                    Continue();
                    return UiListenResult.Default;
            }
        }

        if (message.MessageId is UiMessageIds.CharacterTyped or UiMessageIds.TextDeleted or UiMessageIds.ButtonClick && id == SupportPageRules.AssistanceEntryBox)
        {
            _continue?.SetState(SupportPageRules.ContinueEnabled(Entry) ? UiStateIds.Normal : UiStateIds.Ghosted);
        }

        return UiListenResult.Default;
    }

    /// <summary>Cancel or Done: the page hides, the request box empties, Continue ghosted, page one.</summary>
    public void Reset()
    {
        _setPanelVisibility(SupportPageRules.AssistancePage, false);
        _entry?.SetText(string.Empty);
        _continue?.SetState(UiStateIds.Ghosted);
        _page.SetState(SupportPageRules.AssistancePageOne);
    }

    /// <summary>Continue: a request with text goes to the Help channel and page three shows; nothing happens for an empty one (retail).</summary>
    public void Continue()
    {
        var entry = Entry;
        if (entry.Length == 0)
        {
            return;
        }

        if (_sendHelp is null)
        {
            _manager.LogOnce("s21:help-channel", LogSeverity.Info, "gmUrgentAssistanceUI: this page was built without a Help channel sender (GameAction 0x0147 on channel 0x400), so the request is not sent and the page stays on its form");
            Spew(SupportPageRules.AssistanceNotWiredLine);
            return;
        }

        if (!_sendHelp(entry))
        {
            _manager.Services.Log.Warn(UiElementManager.Category, "gmUrgentAssistanceUI: the Help channel send was refused; the page stays on its form");
            Spew(SupportPageRules.AssistanceRefusedLine);
            return;
        }

        Sent++;
        _page.SetState(SupportPageRules.AssistancePageThree);
    }

    private void Spew(string line)
    {
        if (_context.Notices is { } notices)
        {
            notices.DisplayStringInfo(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromLiteral(line));
            return;
        }

        _manager.LogOnce("s21:assistance-notices", LogSeverity.Warning, "gmUrgentAssistanceUI: the shell has no notice router, so the page's spew line is logged only: " + line);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _page.UnregisterForElementMessages(this);
    }
}

using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The abuse report page (panel 1; <c>gmAbuseUI</c>, class 0x10000018, 11.6096 0x004BCB40 to 0x004BD250; docs/retail-ui.md section 23.23): three states passed to the
/// page's children. Page one explains; Report Abuse goes to page two, with the selected player's name filled in; Continue sends GameAction 0x0140 and shows page three's wait text,
/// which an answer (WeenieError 0x04B8 to 0x04BA) replaces. Cancel and Done hide the page and start it over.
/// </summary>
/// <remarks>ACE has no handler for the report and answers nothing, so page three keeps its wait text until Done (ACE's limit; nothing to build client-side).</remarks>
public sealed class GameAbusePage : IGamePanel, IUiElementListener, IDisposable
{
    private readonly UiLoginContext _context;
    private readonly UiElement _page;
    private readonly UiTextElement? _name;
    private readonly UiTextElement? _complaint;
    private readonly UiTextElement? _result;
    private readonly UiElement? _continue;
    private readonly Func<uint> _selected;
    private readonly Action<uint, bool> _setPanelVisibility;
    private readonly IDisposable _subscription;
    private string _sentName = string.Empty;
    private bool _disposed;

    private GameAbusePage(UiLoginContext context, UiElement page, Func<uint> selected, Action<uint, bool> setPanelVisibility)
    {
        _context = context;
        _page = page;
        _selected = selected;
        _setPanelVisibility = setPanelVisibility;
        _name = page.GetChildRecursive(SupportPageRules.AbuseNameBox) as UiTextElement;
        _complaint = page.GetChildRecursive(SupportPageRules.AbuseComplaintBox) as UiTextElement;
        _result = page.GetChildRecursive(SupportPageRules.AbuseResultText) as UiTextElement;
        _continue = page.GetChildRecursive(SupportPageRules.AbuseContinueButton);
        if (_name is null || _complaint is null || _result is null || _continue is null)
        {
            context.Manager.Services.Log.Error(UiElementManager.Category, "gmAbuseUI: the page lacks its name box, complaint box, result text or Continue button; it shows its art only (TODO(s21-abuse-layout))");
        }

        // The page's own default state is 0 and its children's is page one, so the page shows page one; naming that state on the page changes nothing on screen
        // and lets PageState read it.
        if (page.State == 0)
        {
            page.SetState(SupportPageRules.AbusePageOne);
        }

        page.RegisterForElementMessages(this);
        _subscription = context.Session.Events.Subscribe<ChatReceived>(OnChat);
    }

    /// <summary>Makes the controller of page 1 (the factory <c>GamePanels.S21.cs</c> queues); null, with the reason logged, when the page is missing.</summary>
    public static GameAbusePage? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        if (panels.Host.ElementFor(SupportPageRules.AbusePage) is not { } page)
        {
            panels.Context.Manager.Services.Log.Error(UiElementManager.Category, $"gmAbuseUI: the abuse report page (panel {SupportPageRules.AbusePage}) is missing from the layout; it is not built (TODO(g4-panel-page))");
            return null;
        }

        var screen = panels.Screen;
        var host = panels.Host;
        return new GameAbusePage(panels.Context, page, () => screen.SelectionUi?.Selected ?? 0u, host.SetPanelVisibility);
    }

    /// <inheritdoc/>
    public uint PanelId => SupportPageRules.AbusePage;

    /// <summary>The page's state now (one of <see cref="SupportPageRules.AbusePageOne"/>, <see cref="SupportPageRules.AbusePageTwo"/>, <see cref="SupportPageRules.AbusePageThree"/>).</summary>
    public uint PageState => _page.State;

    /// <summary>True when Continue is live.</summary>
    public bool ContinueEnabled => _continue is { } button && button.State != UiStateIds.Ghosted;

    /// <summary>The name box's text.</summary>
    public string Name => _name?.Text ?? string.Empty;

    /// <summary>The complaint box's text.</summary>
    public string Complaint => _complaint?.Text ?? string.Empty;

    /// <summary>Page three's text.</summary>
    public string Result => _result?.Text ?? string.Empty;

    /// <summary>The last report sent, or null.</summary>
    public ActionHandle? LastReport { get; private set; }

    /// <inheritdoc/>
    public void OnShown()
    {
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
    }

    /// <inheritdoc/>
    /// <remarks><c>gmAbuseUI::ListenToElementMessage</c> (11.6096 0x004BD250).</remarks>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        var id = message.ElementId;
        if (message.MessageId == UiMessageIds.ButtonClick)
        {
            switch (id)
            {
                case SupportPageRules.AbuseCancelButton or SupportPageRules.AbuseDoneButton:
                    Reset();
                    return UiListenResult.Default;
                case SupportPageRules.AbuseReportButton:
                    _page.SetState(SupportPageRules.AbusePageTwo);
                    HandleSelection();
                    return UiListenResult.Default;
                case SupportPageRules.AbuseContinueButton:
                    ReportAbuse();
                    return UiListenResult.Default;
            }
        }

        if (message.MessageId is UiMessageIds.CharacterTyped or UiMessageIds.TextDeleted or UiMessageIds.ButtonClick && id is SupportPageRules.AbuseNameBox or SupportPageRules.AbuseComplaintBox)
        {
            HandleTextEntry();
        }

        return UiListenResult.Default;
    }

    /// <summary><c>gmAbuseUI::Reset</c> (11.6096 0x004BCE90): the page hides, both boxes empty, Continue ghosted, page one.</summary>
    public void Reset()
    {
        _setPanelVisibility(SupportPageRules.AbusePage, false);
        _name?.SetText(string.Empty);
        _complaint?.SetText(string.Empty);
        _continue?.SetState(UiStateIds.Ghosted);
        _page.SetState(SupportPageRules.AbusePageOne);
    }

    /// <summary><c>gmAbuseUI::HandleSelection</c> (11.6096 0x004BCF50): a selected player's name goes into the name box (Continue is not re-checked, as in retail).</summary>
    public void HandleSelection()
    {
        var selected = _selected();
        var state = _context.Session.State;
        state.Objects.TryGet(selected, out var target);
        if (SupportPageRules.ReportedName(selected, state.Self.Guid, target) is { } name)
        {
            _name?.SetText(name);
        }
    }

    /// <summary><c>gmAbuseUI::HandleTextEntry</c> (11.6096 0x004BCD00): Continue ghosted while a field is empty.</summary>
    public void HandleTextEntry() =>
        _continue?.SetState(SupportPageRules.ContinueEnabled(Name, Complaint) ? UiStateIds.Normal : UiStateIds.Ghosted);

    /// <summary>
    /// <c>gmAbuseUI::ReportAbuse</c> (11.6096 0x004BD010): with a field empty, retail's line in the spew box and nothing sent; else GameAction 0x0140 and page three's wait text.
    /// A report the Action API refuses (a name that is not ASCII, a Lifestone wire rule) puts a labelled Lifestone line in the spew box and goes back to page two.
    /// </summary>
    public void ReportAbuse()
    {
        if (!SupportPageRules.ContinueEnabled(Name, Complaint))
        {
            Spew(SupportPageRules.AbuseRefusalLine);
            return;
        }

        _sentName = Name;
        var report = _context.Session.Actions.ReportAbuse(_sentName, Complaint, ActionSource.Ui);
        LastReport = report;
        _page.SetState(SupportPageRules.AbusePageThree);
        SetPageThreeText(SupportPageRules.AbuseWaitToken);
        if (report.IsCompleted)
        {
            OnReportDone(report);
        }
        else
        {
            report.Completed += OnReportDone;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription.Dispose();
        _page.UnregisterForElementMessages(this);
        if (LastReport is { } report)
        {
            report.Completed -= OnReportDone;
        }
    }

    private void OnReportDone(ActionHandle report)
    {
        report.Completed -= OnReportDone;
        if (_disposed || report.Outcome is not { } outcome || outcome.Kind is not (ActionOutcomeKind.Refused or ActionOutcomeKind.NotImplemented or ActionOutcomeKind.Cancelled))
        {
            return;
        }

        _context.Manager.Services.Log.Warn(UiElementManager.Category, "gmAbuseUI: the abuse report was not sent: " + outcome.Kind + " " + outcome.Detail);
        Spew(SupportPageRules.AbuseNotSentLine(_sentName));
        if (_page.State == SupportPageRules.AbusePageThree)
        {
            _page.SetState(SupportPageRules.AbusePageTwo);
        }
    }

    // gmAbuseUI::SetPageThreeText (11.6096 0x004BCDC0).
    private void SetPageThreeText(string token)
    {
        if (_result is null)
        {
            return;
        }

        if (_context.Manager.Services.Strings is { } strings && strings.TryReference(UiStringTables.UiEnum, token, out var reference))
        {
            _result.SetStringInfo(reference);
            return;
        }

        _context.Manager.LogOnce("s21:abuse-strings:" + token, LogSeverity.Error, $"gmAbuseUI: the string {token} of table enum 0x10000001 cannot be found; page three stays as it was (TODO(s21-abuse-strings))");
    }

    private void Spew(string line)
    {
        if (_context.Notices is { } notices)
        {
            notices.DisplayStringInfo(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromLiteral(line));
            return;
        }

        _context.Manager.LogOnce("s21:abuse-notices", LogSeverity.Warning, "gmAbuseUI: the shell has no notice router, so the page's spew line is logged only: " + line);
    }

    // RecvNotice_AbuseReportResponse (11.6096 0x004BCE40): the answer replaces page three's text, whatever the page's state.
    private void OnChat(in ChatReceived e)
    {
        if (e.Line.Kind == ChatKind.WeenieError && SupportPageRules.AbuseAnswerToken(e.Line.ChatType) is { } token)
        {
            SetPageThreeText(token);
        }
    }
}

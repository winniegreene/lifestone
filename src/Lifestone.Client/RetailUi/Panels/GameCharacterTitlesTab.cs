using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The character titles tab of the skill page (page 11, tab button 0x10000538, page 0x10000539; <c>gmCharacterTitleUI</c>, class 0x10000046, 11.6096 0x0049A7E0 to 0x0049AFC0; docs/retail-ui.md section 23.2.1):
/// the display title, the titles the player holds in a sorted list, and the button that makes the selected title the display title.
/// </summary>
/// <remarks>
/// <para><b>Built</b> (<c>PostInit</c> 0x0049A8F0): the display-title text 0x1000052F, the button 0x10000535 and the list 0x10000532. A row is the list's first template; its text is 0x10000537
/// (<c>AddTitleToList</c> 0x0049AB20). The rows are kept beside their title ids (retail keeps the id on the row's enum attribute 0x1000008E).</para>
/// <para><b>Refresh</b> (<c>Refresh</c> 0x0049AE30): the display text is the display title's text (<see cref="CharacterTitleRules.TitleText"/>), or the client's literal "Unknown"; the list is flushed and its
/// selection cleared; each title of the table (in the table's order) is inserted where <c>FindSortedInsertPosition</c> (0x0049AA40) puts it, so the rows are in ordinal text order; title 0 and a title
/// with no text add no row; then <c>UpdateButtons</c>. Retail refreshes on the table and set-display notices; Lifestone marks the tab dirty and refreshes while it shows (the same screen, no work on idle
/// frames). An add (<c>RecvNotice_AddCharacterTitle</c> 0x0049AC00) adds its one row with no flush, the selection kept.</para>
/// <para><b>The button</b> (<c>ListenToElementMessage</c> 0x0049A9B0, <c>UpdateButtons</c> 0x0049A7E0): normal (state 1) when a row is selected and its title is not the display title, else ghosted (13);
/// a click sends <see cref="IActionApi.SetDisplayTitle"/> for the selected row's title (<see cref="ActionSource.Ui"/>). The answer (GameEvent 0x002B) refreshes the tab.</para>
/// <para>Before the first title table the tab keeps the layout's (empty) display text and an empty list, as retail's before its first notice. Nothing on the tab is a placeholder.</para>
/// </remarks>
public sealed class GameCharacterTitlesTab : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The display title's text.</summary>
    public const uint DisplayTextId = 0x1000052F;

    /// <summary>The titles list.</summary>
    public const uint ListId = 0x10000532;

    /// <summary>The "set as display title" button.</summary>
    public const uint ButtonId = 0x10000535;

    /// <summary>A row's text (the list's first template).</summary>
    public const uint RowTextId = 0x10000537;

    private readonly UiLoginContext _context;
    private readonly UiElement _page;
    private readonly UiTextElement? _display;
    private readonly UiListBox? _list;
    private readonly UiButton? _button;
    private readonly IDisposable _subscription;
    private readonly List<(UiElement Row, uint Title, string Text)> _rows = [];
    private bool _panelShown;
    private bool _dirty = true;
    private bool _disposed;

    private GameCharacterTitlesTab(UiLoginContext context, UiElement page)
    {
        _context = context;
        _page = page;
        _display = page.GetChildRecursive(DisplayTextId) as UiTextElement;
        _list = page.GetChildRecursive(ListId) as UiListBox;
        _button = page.GetChildRecursive(ButtonId) as UiButton;
        if (_display is null || _list is null || _button is null)
        {
            context.Manager.Services.Log.Error(
                UiElementManager.Category,
                $"gmCharacterTitleUI::PostInit: the titles tab lacks its text 0x{DisplayTextId:X8}, list 0x{ListId:X8} or button 0x{ButtonId:X8}; what is missing is not drawn (TODO(s15-titles-layout))");
        }

        // PostInit registers the three title notices; the session's CharacterTitlesChanged stands for them.
        _subscription = context.Session.Events.Subscribe<CharacterTitlesChanged>(OnTitlesChanged);
        page.RegisterForElementMessages(this);
    }

    /// <summary>Makes the controller for the skill page's titles tab (the factory <c>GamePanels.S15.cs</c> queues); null, with the reason logged, when the page or the tab is missing.</summary>
    public static GameCharacterTitlesTab? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(GameAttributesTab.SkillPagePanelId) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmCharacterTitleUI: the skill page (panel {GameAttributesTab.SkillPagePanelId}) is missing from the layout; the titles tab is not built (TODO(g4-panel-page))");
            return null;
        }

        if (root.GetChildRecursive(GameAttributesTab.TitlesPageId) is not { } page)
        {
            log.Error(UiElementManager.Category, $"gmCharacterTitleUI: the titles page 0x{GameAttributesTab.TitlesPageId:X8} is missing from the skill page; the tab is not built (TODO(s15-titles-layout))");
            return null;
        }

        return new GameCharacterTitlesTab(panels.Context, page);
    }

    /// <inheritdoc/>
    public uint PanelId => GameAttributesTab.SkillPagePanelId;

    /// <summary>True when the titles tab shows (the skill page is open on it).</summary>
    public bool IsTabShown => _panelShown && _page.Visible;

    /// <summary>The display title's text as shown.</summary>
    public string DisplayText => _display?.Text ?? string.Empty;

    /// <summary>The rows in list order: the title id and the text the row shows.</summary>
    public IEnumerable<(uint Title, string Text)> Rows
    {
        get
        {
            foreach (var row in _rows)
            {
                yield return (row.Title, row.Text);
            }
        }
    }

    /// <summary>The list box (null when the layout lacks it).</summary>
    public UiListBox? List => _list;

    /// <summary>The "set as display title" button (null when the layout lacks it).</summary>
    public UiButton? Button => _button;

    /// <summary>The selected row's title, or null.</summary>
    public uint? SelectedTitle
    {
        get
        {
            if (_list?.SelectedItem is not { } selected)
            {
                return null;
            }

            foreach (var row in _rows)
            {
                if (ReferenceEquals(row.Row, selected))
                {
                    return row.Title;
                }
            }

            return null;
        }
    }

    /// <summary>How many times <see cref="Refresh"/> drew the tab.</summary>
    public int Refreshes { get; private set; }

    /// <summary>The handle of the last set-display the button sent, or null.</summary>
    public ActionHandle? LastAction { get; private set; }

    /// <inheritdoc/>
    public void OnShown()
    {
        _panelShown = true;
        if (IsTabShown && _dirty)
        {
            Refresh();
        }
    }

    /// <inheritdoc/>
    public void OnHidden() => _panelShown = false;

    /// <inheritdoc/>
    public void Step(double now)
    {
        if (_dirty && IsTabShown)
        {
            Refresh(); // a tab click, or a notice heard while the tab was hidden
        }
    }

    /// <summary>
    /// <c>gmCharacterTitleUI::Refresh</c> (11.6096 0x0049AE30): the display text, the list rebuilt in sorted order with no selection, the button. Does nothing before the session knows the titles
    /// (the layout's text stays). Tests call it.
    /// </summary>
    public void Refresh()
    {
        var titles = _context.Session.State.Titles;
        if (!titles.IsKnown)
        {
            return;
        }

        _dirty = false;
        Refreshes++;
        var names = Names();
        _display?.SetText(CharacterTitleRules.TitleText(titles.DisplayTitle, names) ?? CharacterTitleRules.UnknownTitleText);
        _rows.Clear();
        if (_list is { } list)
        {
            list.Flush();
            list.SetSelectedItem(null, broadcast: true);
        }

        foreach (var title in titles.Titles)
        {
            AddTitleToList(title, names);
        }

        UpdateButtons();
    }

    /// <summary>Selects the row of <paramref name="title"/> as a click does (none when the list lacks it).</summary>
    public void Select(uint title)
    {
        foreach (var row in _rows)
        {
            if (row.Title == title)
            {
                _list?.SetSelectedItem(row.Row, broadcast: true);
                return;
            }
        }

        _list?.SetSelectedItem(null, broadcast: true);
    }

    /// <summary>The button's click (<c>ListenToElementMessage</c> 0x0049A9B0): the selected row's title is sent as the display title. Null when nothing is selected or the button is ghosted.</summary>
    public ActionHandle? SetDisplay()
    {
        if (SelectedTitle is not { } title || _button is { } button && button.State == UiStateIds.Ghosted)
        {
            return null;
        }

        LastAction = _context.Session.Actions.SetDisplayTitle(title, ActionSource.Ui);
        return LastAction;
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.ButtonClick && _button is not null && ReferenceEquals(message.Element, _button))
        {
            SetDisplay();
            return UiListenResult.Handled;
        }

        if (message.MessageId is UiMessageIds.ListBoxSelection or UiMessageIds.ListBoxReselect && _list is not null && ReferenceEquals(message.Element, _list))
        {
            UpdateButtons();
        }

        return UiListenResult.Default;
    }

    /// <summary>Stops listening to the session.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription.Dispose();
        _page.UnregisterForElementMessages(this);
    }

    private void OnTitlesChanged(in CharacterTitlesChanged change)
    {
        if (change.Change == CharacterTitleChange.Added && !_dirty)
        {
            AddTitleToList(change.Title, Names()); // RecvNotice_AddCharacterTitle: the one row, no flush
            return;
        }

        _dirty = true;
        if (change.Change == CharacterTitleChange.Cleared)
        {
            _rows.Clear();
            _list?.Flush();
            UpdateButtons();
        }
    }

    /// <summary><c>AddTitleToList</c> (0x0049AB20): no row for title 0 or a title with no text; otherwise a row of template 0 before the first row whose text sorts after it.</summary>
    private void AddTitleToList(uint title, IExamineNames? names)
    {
        if (title == 0 || CharacterTitleRules.TitleText(title, names) is not { } text)
        {
            if (title != 0 && names is null)
            {
                _context.Manager.LogOnce("titles:names", LogSeverity.Warning, "gmCharacterTitleUI: the enum maps or the string tables are not loaded, so no title has text and the list is empty (TODO(s15-header-name-tables))");
            }

            return;
        }

        if (_list is not { } list)
        {
            return;
        }

        var texts = new string[_rows.Count];
        for (var i = 0; i < texts.Length; i++)
        {
            texts[i] = _rows[i].Text;
        }

        var index = CharacterTitleRules.SortedInsertIndex(texts, text);
        var before = index < _rows.Count ? _rows[index].Row : null;
        if (list.AddItemFromTemplateList(0, before) is not { } row)
        {
            _context.Manager.LogOnce("titles:row", LogSeverity.Error, "gmCharacterTitleUI: the titles list has no row template; the titles are not listed (TODO(s15-titles-layout))");
            return;
        }

        (row.GetChildRecursive(RowTextId) as UiTextElement ?? row as UiTextElement)?.SetText(text);
        _rows.Insert(index, (row, title, text));
    }

    /// <summary><c>UpdateButtons</c> (0x0049A7E0).</summary>
    private void UpdateButtons() =>
        _button?.SetState(CharacterTitleRules.ButtonEnabled(SelectedTitle, _context.Session.State.Titles.DisplayTitle) ? UiStateIds.Normal : UiStateIds.Ghosted);

    private ExamineNameTables? Names()
    {
        var services = _context.Manager.Services;
        return services.EnumNames is { } maps ? new ExamineNameTables(maps, services.Strings) : null;
    }
}

using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The Page List tab of the quest page (panel 25; <c>gmPageListUI</c>, class 0x10000049, page 0x10000564; 11.6096 0x00493420 to 0x00494C60; docs/retail-ui.md section 23.14.2): the journal's pages as a list,
/// one row per page with its number, title, timer and label, sortable by each, with a search, Delete, and a double click that opens the page in the Journal tab.
/// </summary>
/// <remarks>
/// <para><b>The rows.</b> The list holds copies of the book's pages (<c>m_PageListPages</c>), every page or those the search finds (<c>RebuildPageList</c> 0x00494790, <see cref="JournalRules.Contains"/>), in
/// the chosen order (<c>SortPageList</c> 0x00494940, <see cref="JournalRules.Less"/>); each row is the template 0x10000589 with the number ("%d"), title, timer text and label (<c>AddPageToListbox</c>
/// 0x00493960). A rebuild selects nothing (<c>RebuildPageListbox</c> 0x00493DD0). When the tab shows (<c>OnVisibilityChanged</c> 0x00494C60) the list is rebuilt, searched when the search field holds
/// text, and sorted. While it shows, every 0.5 s the rows' timer texts are rewritten (<c>RefreshPageListbox</c> 0x004936F0), each only when it changes.</para>
/// <para><b>The buttons</b> (<c>ListenToElementMessage</c> 0x00494AA0). A header (# 0x1000057F, Title 0x10000580, Timer 0x10000581, Label 0x10000582) sorts by its column, the same header again reversing
/// the order. Search: (0x10000586) lists the pages that hold the field's text; Reset (0x10000588) empties the field and lists every page (retail's code then runs on into Delete's, which finds nothing
/// selected after the rebuild, so nothing is deleted). Delete (0x10000585) deletes the selected row's page through the Journal tab (<see cref="GameJournalTab.DeletePage"/>) and lists every page again (the
/// search field keeps its text, as retail's does). A double click on a row (<c>CheckForDoubleClick</c> 0x00493420 on the list's reselect message 0x43: the selected row clicked again within a second of
/// the last such click) shows its page in the Journal tab and opens that tab.</para>
/// <para><b>The double click (a fix).</b> A press on the list selects the row under the mouse twice: the list hears its own press message (<c>UIElement_ListBox::ListenToElementMessage</c>, 11.6096
/// 0x0046E710, for a left press) and then selects again in <c>UIElement_ListBox::MouseDown</c> (0x0046E760). On a row already selected each select is a reselect, so one press gives two 0x43 messages at the
/// same moment, and the second click on a selected row opens its page however long after the first it comes (the first message starts the double click, the second ends it). Lifestone counts one click per
/// press (the router's press count), so the page opens only when the second press comes within the second; it also forgets the last click when the list is rebuilt, so a click on the row that took its
/// place after a sort or search is not the second half of a double click. <c>--retail-journal-double-click</c> restores retail's.</para>
/// </remarks>
public sealed class GamePageListTab : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The class id of <c>gmPageListUI</c>.</summary>
    public const uint ClassId = 0x10000049;

    /// <summary>The tab's page element.</summary>
    public const uint PageId = 0x10000564;

    /// <summary>The Page List tab's header.</summary>
    public const uint TabId = 0x10000561;

    /// <summary>The "#" header (sort by page number).</summary>
    public const uint NumberHeaderId = 0x1000057F;

    /// <summary>The "Title" header.</summary>
    public const uint TitleHeaderId = 0x10000580;

    /// <summary>The "Timer" header.</summary>
    public const uint TimerHeaderId = 0x10000581;

    /// <summary>The "Label" header.</summary>
    public const uint LabelHeaderId = 0x10000582;

    /// <summary>The list box.</summary>
    public const uint ListId = 0x10000583;

    /// <summary>Delete.</summary>
    public const uint DeleteButtonId = 0x10000585;

    /// <summary>Search:.</summary>
    public const uint SearchButtonId = 0x10000586;

    /// <summary>The search field.</summary>
    public const uint SearchFieldId = 0x10000587;

    /// <summary>Reset.</summary>
    public const uint ResetButtonId = 0x10000588;

    /// <summary>The row template (in layout 0x21000067).</summary>
    public const uint RowTemplateId = 0x10000589;

    /// <summary>A row's page number text.</summary>
    public const uint RowNumberId = 0x1000058A;

    /// <summary>A row's title text.</summary>
    public const uint RowTitleId = 0x1000058B;

    /// <summary>A row's timer text.</summary>
    public const uint RowTimerId = 0x1000058C;

    /// <summary>A row's label text.</summary>
    public const uint RowLabelId = 0x1000058D;

    private const double UpdateSeconds = 0.5;
    private const double DoubleClickSeconds = 1.0;

    private readonly UiElementManager _manager;
    private readonly JournalBook _book;
    private readonly GameJournalTab? _journal;
    private readonly UiElement _page;
    private readonly UiListBox? _list;
    private readonly UiTextElement? _search;
    private readonly List<JournalPage> _rows = [];
    private readonly List<UiTextElement?> _rowTimers = [];
    private readonly List<long> _rowKeys = [];
    private double _nextUpdate;
    private double _lastClickTime;
    private int _lastClickIndex = -1;
    private long _lastPress = -1;
    private bool _shown;
    private bool _disposed;

    private GamePageListTab(UiElementManager manager, JournalBook book, GameJournalTab? journal, UiElement page)
    {
        _manager = manager;
        _book = book;
        _journal = journal;
        _page = page;

        // gmPageListUI::PostInit (11.6096 0x00493680): the list and the search field.
        _list = page.GetChildRecursive(ListId) as UiListBox;
        _search = page.GetChildRecursive(SearchFieldId) as UiTextElement;
        if (_list is null || _search is null)
        {
            manager.Services.Log.Error(UiElementManager.Category, $"gmPageListUI: the page list lacks its {(_list is null ? "list 0x10000583" : "search field 0x10000587")}; it does nothing there (TODO(quest-pagelist-layout))");
        }

        if (journal is null)
        {
            manager.Services.Log.Error(UiElementManager.Category, "gmPageListUI: there is no Journal tab (g_JournalPanel), so Delete and the double click do nothing (TODO(quest-journal-layout))");
        }

        _shown = page.IsShown;
        page.RegisterForElementMessages(this);
    }

    /// <inheritdoc/>
    public uint PanelId => GameJournalTab.QuestPanelId;

    /// <summary>The tab's page element.</summary>
    public UiElement Page => _page;

    /// <summary>The list box.</summary>
    public UiListBox? List => _list;

    /// <summary>The search field.</summary>
    public UiTextElement? SearchField => _search;

    /// <summary>The rows' pages in the list's order (copies of the book's).</summary>
    public IReadOnlyList<JournalPage> Rows => _rows;

    /// <summary>The order the list is in (<c>m_SortCriteria</c>).</summary>
    public JournalRules.SortBy SortCriteria { get; private set; } = JournalRules.SortBy.PageNumber;

    /// <summary>True when the order is reversed (<c>m_ReverseSort</c>).</summary>
    public bool ReverseSort { get; private set; }

    /// <summary>How many times a row's timer text was rewritten (a test reads it: an unchanged countdown is not).</summary>
    public int TimerRewrites { get; private set; }

    /// <summary>Makes the controller for the quest page's Page List tab over <paramref name="book"/>, deleting and opening pages through <paramref name="journal"/>; null, logged, when the page is missing.</summary>
    public static GamePageListTab? Create(GamePanels panels, JournalBook book, GameJournalTab? journal)
    {
        ArgumentNullException.ThrowIfNull(panels);
        ArgumentNullException.ThrowIfNull(book);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(GameJournalTab.QuestPanelId) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmPageListUI: the quest page (panel {GameJournalTab.QuestPanelId}) is missing from the layout; the page list is not built (TODO(g4-panel-page))");
            return null;
        }

        if (root.GetChildRecursive(PageId) is not { } page)
        {
            log.Error(UiElementManager.Category, $"gmPageListUI: the page list 0x{PageId:X8} is missing from the quest page; it is not built (TODO(quest-pagelist-layout))");
            return null;
        }

        return new GamePageListTab(panels.Context.Manager, book, journal, page);
    }

    /// <summary>The controller over <paramref name="page"/> (tests build it over the real layout).</summary>
    public static GamePageListTab Over(UiElementManager manager, JournalBook book, GameJournalTab? journal, UiElement page)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(page);
        return new GamePageListTab(manager, book, journal, page);
    }

    /// <summary>The text of row <paramref name="index"/>'s column <paramref name="columnId"/> (<see cref="RowNumberId"/> ... <see cref="RowLabelId"/>), or null.</summary>
    public string? RowText(int index, uint columnId) => (_list?.GetItem(index)?.GetChildRecursive(columnId) as UiTextElement)?.Text;

    /// <inheritdoc/>
    public void OnShown() => SyncVisibility();

    /// <inheritdoc/>
    public void OnHidden() => SyncVisibility();

    /// <inheritdoc/>
    public void Step(double now)
    {
        SyncVisibility();

        // ListenToGlobalMessage (0x00493D80), the frame message: while shown, at most every 0.5 s on the journal clock.
        var clock = _book.Now;
        if (_shown && clock >= _nextUpdate)
        {
            RefreshPageListbox();
            _nextUpdate = clock + UpdateSeconds;
        }
    }

    /// <summary>A header's click (<c>ListenToElementMessage</c>): its column becomes the order, or the order reverses when it is the order already; then the list is sorted again.</summary>
    public void SortBy(JournalRules.SortBy criteria)
    {
        if (SortCriteria == criteria)
        {
            ReverseSort = !ReverseSort;
        }
        else
        {
            SortCriteria = criteria;
            ReverseSort = false;
        }

        SortPageList();
    }

    /// <summary>Search: (<c>RebuildPageList(true)</c>, then <c>SortPageList</c>).</summary>
    public void Search()
    {
        RebuildPageList(search: true);
        SortPageList();
    }

    /// <summary>Reset: the search field empties and every page is listed (then retail's Delete code, which finds nothing selected).</summary>
    public void ResetSearch()
    {
        _search?.ClearAllText();
        RebuildPageList(search: false);
        SortPageList();
        DeleteSelected();
    }

    /// <summary>Delete: the selected row's page goes (<see cref="GameJournalTab.DeletePage"/>), and every page is listed again in the order. Nothing with no row selected.</summary>
    public void DeleteSelected()
    {
        var index = _list?.SelectedIndex ?? -1;
        if (index < 0 || index >= _rows.Count || _journal is null)
        {
            return;
        }

        _journal.DeletePage(_rows[index].PageNumber);
        RebuildPageList(search: false);
        SortPageList();
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        switch (message.MessageId)
        {
            case UiMessageIds.VisibilityChanged:
                if (ReferenceEquals(message.Element, _page))
                {
                    SyncVisibility();
                }

                return UiListenResult.Default;
            case UiMessageIds.ListBoxReselect when ReferenceEquals(message.Element, _list):
                ClickOnRow();
                return UiListenResult.Default;
            case UiMessageIds.ButtonClick:
                return Click(message.ElementId);
            default:
                return UiListenResult.Default;
        }
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _page.UnregisterForElementMessages(this);
    }

    // ---------------------------------------------------------------- retail's helpers

    private bool RetailDoubleClick => (_manager.Services.RetailGlitches & UiRetailGlitches.JournalDoubleClick) != 0;

    private UiListenResult Click(uint elementId)
    {
        switch (elementId)
        {
            case NumberHeaderId:
                SortBy(JournalRules.SortBy.PageNumber);
                return UiListenResult.Handled;
            case TitleHeaderId:
                SortBy(JournalRules.SortBy.Title);
                return UiListenResult.Handled;
            case TimerHeaderId:
                SortBy(JournalRules.SortBy.Timer);
                return UiListenResult.Handled;
            case LabelHeaderId:
                SortBy(JournalRules.SortBy.Label);
                return UiListenResult.Handled;
            case SearchButtonId:
                Search();
                return UiListenResult.Handled;
            case ResetButtonId:
                ResetSearch();
                return UiListenResult.Handled;
            case DeleteButtonId:
                DeleteSelected();
                return UiListenResult.Handled;
            default:
                return UiListenResult.Default;
        }
    }

    // ListenToElementMessage's message 67 (0x43): the selected row clicked again; CheckForDoubleClick decides whether it was a double click, which shows the row's page in the Journal tab and opens that tab.
    private void ClickOnRow()
    {
        var index = _list?.SelectedIndex ?? -1;
        if (index < 0 || index >= _rows.Count)
        {
            return;
        }

        if (!RetailDoubleClick)
        {
            // The fix (see the remarks): one press reselects twice; only its first reselect is a click.
            var press = _manager.Input.MousePresses;
            if (press == _lastPress)
            {
                return;
            }

            _lastPress = press;
        }

        if (!CheckForDoubleClick(index) || _journal is null)
        {
            return;
        }

        _journal.GotoPage(_rows[index].PageNumber);
        _journal.Page.SetVisible(true); // the quest page's panel opens the Journal tab for a page that shows itself (UIElement_Panel::ListenToElementMessage, 0x0046C370)
    }

    // CheckForDoubleClick (0x00493420): the same row within a second of the last click is a double click (and the next click starts over); else this click is remembered.
    private bool CheckForDoubleClick(int index)
    {
        var now = _book.Now;
        if (index == _lastClickIndex && now <= _lastClickTime + DoubleClickSeconds)
        {
            _lastClickTime = 0;
            _lastClickIndex = -1;
            return true;
        }

        _lastClickTime = now;
        _lastClickIndex = index;
        return false;
    }

    // OnVisibilityChanged (0x00494C60): a show lists the pages again (searched when the field holds text) in the order.
    private void SyncVisibility()
    {
        var shown = _page.IsShown;
        if (shown == _shown)
        {
            return;
        }

        _shown = shown;
        if (shown)
        {
            RebuildPageList(search: (_search?.Glyphs.Count ?? 0) != 0);
            SortPageList();
        }
    }

    // RebuildPageList (0x00494790): copies of the book's pages, those the search field's text is in when searching.
    private void RebuildPageList(bool search)
    {
        var text = search ? _search?.Text ?? string.Empty : string.Empty;
        _rows.Clear();
        foreach (var page in _book.Pages)
        {
            if (!search || JournalRules.Contains(page, text))
            {
                _rows.Add(page.Clone());
            }
        }
    }

    // SortPageList (0x00494940): the rows in the order, then the list box rebuilt.
    private void SortPageList()
    {
        JournalRules.Sort(_rows, SortCriteria, ReverseSort);
        RebuildPageListbox();
    }

    // RebuildPageListbox (0x00493DD0): the list emptied, nothing selected (broadcast), a row per page.
    private void RebuildPageListbox()
    {
        _rowTimers.Clear();
        _rowKeys.Clear();
        if (_list is null)
        {
            return;
        }

        _list.Flush();
        _list.SetSelectedItem(null, broadcast: true);
        if (!RetailDoubleClick)
        {
            _lastClickIndex = -1; // the fix: a click before the rebuild is not the first half of a double click on the new rows
        }

        var now = _book.Now;
        foreach (var page in _rows)
        {
            AddPageToListbox(page, now);
        }
    }

    // AddPageToListbox (0x00493960): a row from the template, the number ("%d"), the title, the timer text and the label.
    private void AddPageToListbox(JournalPage page, double now)
    {
        var row = _list!.AddItemFromTemplateListById(RowTemplateId);
        (row?.GetChildRecursive(RowNumberId) as UiTextElement)?.SetText(page.PageNumber.ToString(CultureInfo.InvariantCulture));
        (row?.GetChildRecursive(RowTitleId) as UiTextElement)?.SetText(page.Title);
        var timer = row?.GetChildRecursive(RowTimerId) as UiTextElement;
        var key = JournalRules.TimerKey(page.TimerRunning, page.TimerStamp, now);
        timer?.SetText(JournalRules.TextOfKey(key));
        (row?.GetChildRecursive(RowLabelId) as UiTextElement)?.SetText(page.Label);
        _rowTimers.Add(timer);
        _rowKeys.Add(key);
    }

    // RefreshPageListbox (0x004936F0): when the list has a row per page, each row's timer text again.
    private void RefreshPageListbox()
    {
        if (_list is null || _list.Items.Count != _rows.Count || _rowTimers.Count != _rows.Count)
        {
            return;
        }

        var now = _book.Now;
        for (var i = 0; i < _rows.Count; i++)
        {
            var page = _rows[i];
            var key = JournalRules.TimerKey(page.TimerRunning, page.TimerStamp, now);
            if (key == _rowKeys[i] || _rowTimers[i] is not { } timer)
            {
                continue;
            }

            _rowKeys[i] = key;
            TimerRewrites++;
            timer.SetText(JournalRules.TextOfKey(key));
        }
    }
}

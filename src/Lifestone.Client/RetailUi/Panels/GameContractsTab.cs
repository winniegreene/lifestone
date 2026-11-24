using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Quests;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The Contracts tab of the quest page (panel 25; <c>gmContractsUI</c>, class 0x1000004B, page 0x100005D4, the panel's default tab; 11.6096 0x00497CF0 to 0x0049A7B0; docs/retail-ui.md section
/// 23.14.1): the contracts the player holds (<see cref="GameState.Contracts"/>) in a list of name and status, sortable by either header, and the details of the selected one (status, contact, the
/// contact's and the quest's places, the notes, the timer) with an Abandon button. Names, notes, people and places come from the ContractTable (<see cref="IGameSessionView.ContractTable"/>).
/// </summary>
/// <remarks>
/// <para><b>When it builds.</b> Nothing while hidden (the page hidden or another tab open). <c>OnVisibilityChanged</c> (0x0049A7B0) rebuilds and sorts when the tab shows; a table or tracker change
/// (<c>RecvNotice_UpdateContractTrackerTable</c> 0x0049A650, <c>RecvNotice_UpdateContractTracker</c> 0x0049A670) does the same at once while it shows, and marks it for the next show while it
/// hides. While shown, <c>ListenToGlobalMessage</c> (0x0049A140) refreshes the rows and the details at most every 0.5 s (<c>RefreshContractListbox</c> 0x00499B10), which is how the countdowns tick; a
/// refresh writes a text only when what it shows changed, so an idle step allocates nothing.</para>
/// <para><b>The list.</b> <c>RebuildContractList</c> (0x0049A190) takes every tracker with its contract's name and status (<see cref="ContractLines.Status"/>); <c>SortContractList</c> (0x0049A540)
/// rebuilds the list box, sorts by the criteria (name, the default, or status; reversed or not) and rebuilds it again; <c>RebuildContractListbox</c> (0x00499F80) keeps the selected row's index across
/// the flush, adds each row from template 0x100005D7 (name 0x100005D1, status 0x100005D2: <c>AddContractToListbox</c> 0x004999D0) and selects that index again. A header click
/// (<c>ListenToElementMessage</c> 0x0049A690) sorts by it, reversing when it already sorts by it. The rows start in the order of retail's 32-bucket tracker table (the id modulo 32, then the id) and
/// the sort is stable, as STLport's <c>sort</c> is for up to 16 rows (an insertion sort; beyond 16 its introsort may order ties otherwise).</para>
/// <para><b>The details</b> (<c>UpdateButtons</c> 0x004994E0) of the selected row: notes 0x100005DE (the description), contact 0x100005E0 and its place 0x100005E1 (<see cref="ContractLines.Contact"/>), the
/// status 0x100005DF, the quest's place 0x100005E2 (<see cref="ContractLines.LocationText"/>) and the timer 0x100005E3 (<see cref="ContractLines.Timed"/>). <b>Abandon</b> (0x100005DC) sends
/// <see cref="IActionApi.AbandonContract"/> for the selected row's contract (<see cref="ActionSource.Ui"/>); the row leaves when the server's delete arrives.</para>
/// <para><b>Glitch fixes (the defaults).</b> (1) Retail's <c>UpdateButtons</c> returns without touching the details when no row is selected or the selected contract is not in the table, and leaves a
/// place's text as it was when the contract names cell 0, so the details go on showing an earlier contract (after the last contract is abandoned, a selection lost in a re-sort, a contract without a
/// giver's place). Lifestone clears those texts; <c>--retail-contracts-stale-details</c> (<see cref="UiRetailGlitches.ContractsStaleDetails"/>) restores retail's. (2) Retail keeps the selected row's
/// INDEX across a rebuild, so a header click or a tracker change that reorders the list moves the selection (and Abandon) onto another contract. Lifestone keeps the selected contract;
/// <c>--retail-contracts-row-selection</c> (<see cref="UiRetailGlitches.ContractsRowSelection"/>) restores retail's.</para>
/// <para><b>A contract the table lacks.</b> Retail's <c>RebuildContractList</c> reads the looked-up contract's name without checking the lookup (an id the table lacks would fault). Lifestone lists the row
/// with the placeholder name "Contract &lt;id&gt;" and no status (what <c>AddContractToListbox</c> does for a missing contract), shows no details for it, and logs <c>TODO(quest-contract-unknown)</c> once
/// per id (and <c>TODO(quest-contract-table)</c> once when the table is not loaded at all).</para>
/// </remarks>
public sealed class GameContractsTab : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The quest page's panel id.</summary>
    public const uint QuestPanelId = 25;

    /// <summary>The class id of <c>gmContractsUI</c>.</summary>
    public const uint ClassId = 0x1000004B;

    /// <summary>The tab's page element.</summary>
    public const uint PageId = 0x100005D4;

    /// <summary>The tab's header on the panel's tab bar ("Contracts").</summary>
    public const uint TabId = 0x100005D3;

    /// <summary>The contracts list.</summary>
    public const uint ListId = 0x100005CF;

    /// <summary>The "Contract" header (sort by name).</summary>
    public const uint NameHeaderId = 0x100005CE;

    /// <summary>The "Status" header (sort by status).</summary>
    public const uint StatusHeaderId = 0x100005D6;

    /// <summary>The Abandon button.</summary>
    public const uint AbandonId = 0x100005DC;

    /// <summary>The row template (layout 0x21000069) and its name and status texts.</summary>
    public const uint RowTemplateId = 0x100005D7, RowNameId = 0x100005D1, RowStatusId = 0x100005D2;

    /// <summary>The details: the status (progress), the contact, the contact's place, the quest's place, the notes and the timer.</summary>
    public const uint ProgressTextId = 0x100005DF, ContactTextId = 0x100005E0, ContactLocationTextId = 0x100005E1, QuestLocationTextId = 0x100005E2, NotesTextId = 0x100005DE, TimedTextId = 0x100005E3;

    /// <summary>How often the shown tab refreshes (<c>ListenToGlobalMessage</c>: <c>m_timeNextUpdate = now + 0.5</c>).</summary>
    public const double RefreshSeconds = 0.5;

    /// <summary>Retail's sort criteria (<c>ContractSortCriteria</c>: 0 name, 1 status).</summary>
    public enum SortCriteria
    {
        /// <summary>By the contract's name (the default).</summary>
        Name = 0,

        /// <summary>By the status text (a repeat's time left between two done rows).</summary>
        Status = 1,
    }

    private const long Unwritten = long.MaxValue;

    private readonly UiLoginContext _context;
    private readonly UiElement _page;
    private readonly UiListBox? _list;
    private readonly UiTextElement? _progress;
    private readonly UiTextElement? _contact;
    private readonly UiTextElement? _contactLocation;
    private readonly UiTextElement? _questLocation;
    private readonly UiTextElement? _notes;
    private readonly UiTextElement? _timed;
    private readonly List<Row> _rows = new(16);
    private readonly HashSet<uint> _unknownLogged = [];
    private readonly IDisposable _subscription;
    private bool _panelShown;
    private bool _tabWasShown;
    private bool _dirty = true;
    private bool _rebuilding;
    private bool _disposed;
    private double _nextRefresh;
    private uint _selectedContract;
    private Details _shown = Details.None;

    private GameContractsTab(UiLoginContext context, UiElement page)
    {
        _context = context;
        _page = page;
        // gmContractsUI::PostInit (0x00498120): the list, the six detail texts; the two notices and the per-frame message are registered here.
        _list = page.GetChildRecursive(ListId) as UiListBox;
        _progress = page.GetChildRecursive(ProgressTextId) as UiTextElement;
        _contact = page.GetChildRecursive(ContactTextId) as UiTextElement;
        _contactLocation = page.GetChildRecursive(ContactLocationTextId) as UiTextElement;
        _questLocation = page.GetChildRecursive(QuestLocationTextId) as UiTextElement;
        _notes = page.GetChildRecursive(NotesTextId) as UiTextElement;
        _timed = page.GetChildRecursive(TimedTextId) as UiTextElement;
        if (_list is null)
        {
            context.Manager.Services.Log.Error(UiElementManager.Category, "gmContractsUI::PostInit: the contracts list 0x100005CF is missing; the tab lists nothing (TODO(quest-contracts-layout))");
        }

        _subscription = context.Session.Events.Subscribe<ContractsChanged>(OnContractsChanged);
        page.RegisterForElementMessages(this);
    }

    /// <inheritdoc/>
    public uint PanelId => QuestPanelId;

    /// <summary>True when the Contracts tab shows (the quest page is open on it).</summary>
    public bool IsTabShown => _panelShown && _page.Visible;

    /// <summary>The criteria the list is sorted by.</summary>
    public SortCriteria Criteria { get; private set; } = SortCriteria.Name;

    /// <summary>True when the sort is reversed.</summary>
    public bool Reversed { get; private set; }

    /// <summary>The list box (null when the layout lacks it).</summary>
    public UiListBox? List => _list;

    /// <summary>How many times the list was rebuilt from the table (<c>RebuildContractList</c>).</summary>
    public int Rebuilds { get; private set; }

    /// <summary>How many 0.5 s refreshes ran (<c>RefreshContractListbox</c>).</summary>
    public int Refreshes { get; private set; }

    /// <summary>How many detail and row texts were written (a refresh that changes nothing writes none).</summary>
    public int TextWrites { get; private set; }

    /// <summary>The handle of the last Abandon sent, or null.</summary>
    public ActionHandle? LastAbandon { get; private set; }

    /// <summary>The rows in list order: contract id, the name and the status the row shows.</summary>
    public IEnumerable<(uint ContractId, string Name, string Status)> Rows
    {
        get
        {
            foreach (var row in _rows)
            {
                yield return (row.Tracker.ContractId, row.NameText?.Text ?? string.Empty, row.StatusText?.Text ?? string.Empty);
            }
        }
    }

    /// <summary>The selected row's contract id, or 0.</summary>
    public uint SelectedContract => SelectedRow() is { } row ? row.Tracker.ContractId : 0;

    /// <summary>The details as shown: status, contact, contact's place, quest's place, notes and timer.</summary>
    public (string Status, string Contact, string ContactLocation, string QuestLocation, string Notes, string Timed) DetailTexts =>
        (TextOf(_progress), TextOf(_contact), TextOf(_contactLocation), TextOf(_questLocation), TextOf(_notes), TextOf(_timed));

    /// <summary>Makes the controller for the quest page's Contracts tab (the factory <c>GamePanels.E1.cs</c> queues); null, with the reason logged, when the page is missing from the layout.</summary>
    public static GameContractsTab? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(QuestPanelId) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmContractsUI: the quest page (panel {QuestPanelId}) is missing from the layout; the Contracts tab is not built (TODO(quest-contracts-layout))");
            return null;
        }

        if (root.GetChildRecursive(PageId) is not { } page)
        {
            log.Error(UiElementManager.Category, $"gmContractsUI: the Contracts page 0x{PageId:X8} is missing from the quest page; the tab is not built (TODO(quest-contracts-layout))");
            return null;
        }

        return new GameContractsTab(panels.Context, page);
    }

    /// <inheritdoc/>
    public void OnShown()
    {
        _panelShown = true;
        _tabWasShown = IsTabShown;
        if (_tabWasShown)
        {
            Show(); // OnVisibilityChanged: the page shows on its open tab
        }
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
        _panelShown = false;
        _tabWasShown = false;
    }

    /// <inheritdoc/>
    public void Step(double now)
    {
        var shown = IsTabShown;
        if (shown && (!_tabWasShown || _dirty))
        {
            _tabWasShown = true;
            Show(); // OnVisibilityChanged (a tab click is not a page show), or a change heard while hidden
        }

        _tabWasShown = shown;
        if (shown && now >= _nextRefresh)
        {
            Refresh(); // ListenToGlobalMessage: message 3, at most every 0.5 s
            _nextRefresh = now + RefreshSeconds;
        }
    }

    /// <summary>Selects the row of <paramref name="contractId"/> as a click does (none when the list lacks it).</summary>
    public void Select(uint contractId)
    {
        for (var i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Tracker.ContractId == contractId)
            {
                _list?.SetSelectedIndex(i, broadcast: true);
                return;
            }
        }

        _list?.SetSelectedItem(null, broadcast: true);
    }

    /// <summary>
    /// A click on a header (<c>ListenToElementMessage</c>, 0x0049A690): sort by <paramref name="criteria"/>, reversing when the list is sorted by it already, else forward; then <c>SortContractList</c>.
    /// </summary>
    public void ClickHeader(SortCriteria criteria)
    {
        Reversed = Criteria == criteria && !Reversed;
        Criteria = criteria;
        if (IsTabShown)
        {
            SortContractList();
        }
    }

    /// <summary>
    /// The Abandon button (<c>ListenToElementMessage</c>, 0x0049A690): the selected row's contract, when there is one and its id is not 0, is abandoned (<see cref="IActionApi.AbandonContract"/>,
    /// <see cref="ActionSource.Ui"/>); then the details update. Returns the handle, or null when nothing was sent.
    /// </summary>
    public ActionHandle? Abandon()
    {
        var index = _list?.SelectedIndex ?? -1;
        ActionHandle? handle = null;
        if (index >= 0 && index < _rows.Count && _rows[index].Tracker.ContractId is var id and not 0)
        {
            handle = _context.Session.Actions.AbandonContract(id, ActionSource.Ui);
            LastAbandon = handle;
            if (handle.IsCompleted && handle.Outcome is { } outcome && outcome.Kind != ActionOutcomeKind.Confirmed)
            {
                _context.Manager.Services.Log.Info(UiElementManager.Category, $"gmContractsUI: Abandon of contract {id} was not sent: {outcome.Kind} {outcome.Detail}");
            }
        }

        UpdateButtons();
        return handle;
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.ButtonClick && message.Element is { } element)
        {
            switch (element.ElementId)
            {
                case NameHeaderId:
                    ClickHeader(SortCriteria.Name);
                    return UiListenResult.Handled;
                case StatusHeaderId:
                    ClickHeader(SortCriteria.Status);
                    return UiListenResult.Handled;
                case AbandonId:
                    Abandon();
                    return UiListenResult.Handled;
            }
        }

        if (message.MessageId is UiMessageIds.ListBoxSelection or UiMessageIds.ListBoxReselect && ReferenceEquals(message.Element, _list) && !_rebuilding)
        {
            UpdateButtons(); // message 4, and 67 after CheckForDoubleClick (whose answer retail does not use)
            return UiListenResult.Handled;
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
    }

    // ---------------------------------------------------------------- the notices

    private void OnContractsChanged(in ContractsChanged change)
    {
        // RecvNotice_UpdateContractTrackerTable / RecvNotice_UpdateContractTracker: rebuild and sort; while hidden, at the next show.
        _dirty = true;
        if (IsTabShown && _tabWasShown)
        {
            Show();
        }
    }

    // ---------------------------------------------------------------- the list

    /// <summary><c>OnVisibilityChanged</c> with the tab shown: <c>RebuildContractList</c> then <c>SortContractList</c>.</summary>
    private void Show()
    {
        RebuildContractList();
        SortContractList();
    }

    /// <summary><c>RebuildContractList</c> (0x0049A190): one row per tracker, in the table's bucket order, with its name and status.</summary>
    private void RebuildContractList()
    {
        _dirty = false;
        Rebuilds++;
        _rows.Clear();
        var table = _context.Session.ContractTable;
        if (table is null)
        {
            _context.Manager.LogOnce("contracts:table", LogSeverity.Warning, "gmContractsUI: the ContractTable is not loaded (GameSession.UseStatTablesFrom); every row is named by its id (TODO(quest-contract-table))");
        }

        var now = _context.Session.Clock.Now;
        foreach (var tracker in _context.Session.State.Contracts.Values)
        {
            var contract = table?.Find(tracker.ContractId);
            if (contract is null && table is not null && _unknownLogged.Add(tracker.ContractId))
            {
                _context.Manager.LogOnce(
                    "contracts:unknown:" + tracker.ContractId,
                    LogSeverity.Warning,
                    $"gmContractsUI: contract {tracker.ContractId} is not in the ContractTable; its row shows a placeholder name and no status (retail's RebuildContractList would fault; TODO(quest-contract-unknown))");
            }

            if (contract is { DescriptionProgress.Length: > 0 } && !ContractLines.IsPlainCounterFormat(contract.DescriptionProgress))
            {
                _context.Manager.LogOnce("contracts:format:" + contract.Id, LogSeverity.Warning, $"gmContractsUI: contract {contract.Id}'s progress text has a printf conversion other than a counter; it is shown as it stands (TODO(quest-progress-format))");
            }

            var name = contract?.Name ?? "Contract " + tracker.ContractId;
            _rows.Add(new Row(tracker, contract, name, ContractLines.Status(tracker, contract, now)));
        }

        // The player's table iterates its 32 buckets in order (CContractTrackerTable's table size; PackableHashTable<unsigned long,CContractTracker>::add hashes by the id modulo the size).
        StableSort(static (a, b, _, _) => a.Tracker.ContractId % 32 != b.Tracker.ContractId % 32 ? a.Tracker.ContractId % 32 < b.Tracker.ContractId % 32 : a.Tracker.ContractId < b.Tracker.ContractId, now, false);
    }

    /// <summary><c>SortContractList</c> (0x0049A540): the list box rebuilt, the rows sorted by the criteria, the list box rebuilt again.</summary>
    private void SortContractList()
    {
        RebuildContractListbox();
        var now = _context.Session.Clock.Now;
        if (Criteria == SortCriteria.Status)
        {
            StableSort(static (a, b, t, reverse) => ContractLines.StatusLess(a.Tracker, a.Status, a.Name, b.Tracker, b.Status, b.Name, t, reverse), now, Reversed);
        }
        else
        {
            StableSort(static (a, b, _, reverse) => ContractLines.NameLess(a.Name, b.Name, reverse), now, Reversed);
        }

        RebuildContractListbox();
    }

    /// <summary>
    /// <c>RebuildContractListbox</c> (0x00499F80): the selection kept (retail: its index; Lifestone: its contract), every row flushed and added again from the template, the selection restored, the details updated.
    /// </summary>
    private void RebuildContractListbox()
    {
        if (_list is null)
        {
            return;
        }

        var index = _list.SelectedIndex;
        var contract = _selectedContract; // the selection as UpdateButtons last saw it (the rows may be new since: RebuildContractList replaced them)
        _rebuilding = true;
        _list.Flush();
        _list.SetSelectedItem(null, broadcast: true);
        for (var i = 0; i < _rows.Count; i++)
        {
            _rows[i] = AddContractToListbox(_rows[i]);
        }

        if ((_context.Manager.Services.RetailGlitches & UiRetailGlitches.ContractsRowSelection) == 0)
        {
            index = -1; // Lifestone's fix (the default): the selection follows its contract, wherever the sort put it
            for (var i = 0; i < _rows.Count; i++)
            {
                if (contract != 0 && _rows[i].Tracker.ContractId == contract)
                {
                    index = i;
                    break;
                }
            }
        }

        _list.SetSelectedIndex(index, broadcast: true);
        _rebuilding = false;
        _shown = Details.None;
        UpdateButtons();
    }

    /// <summary><c>AddContractToListbox</c> (0x004999D0): a row from template 0x100005D7, the name always, the status only for a contract the table holds.</summary>
    private Row AddContractToListbox(Row row)
    {
        var item = _list!.AddItemFromTemplateListById(RowTemplateId);
        var name = item?.GetChildRecursive(RowNameId) as UiTextElement;
        var status = item?.GetChildRecursive(RowStatusId) as UiTextElement;
        if (item is null)
        {
            _context.Manager.LogOnce("contracts:template", LogSeverity.Error, "gmContractsUI::AddContractToListbox: the row template 0x100005D7 is missing from the list's templates; the list shows no rows (TODO(quest-contracts-layout))");
        }

        name?.SetText(row.Name);
        long key = Unwritten;
        if (row.Contract is not null && status is not null)
        {
            status.SetText(row.Status);
            key = ContractLines.StatusKey(row.Tracker, _context.Session.Clock.Now);
        }

        return row with { Item = item, NameText = name, StatusText = status, StatusKey = key };
    }

    /// <summary>
    /// <c>RefreshContractListbox</c> (0x00499B10), only when the list box holds a row per contract: each row's name and status rewritten (and the cached status the status sort reads), then the
    /// details. Lifestone writes a text only when it changed.
    /// </summary>
    private void Refresh()
    {
        if (_list is null || _list.Items.Count != _rows.Count)
        {
            return;
        }

        Refreshes++;
        var now = _context.Session.Clock.Now;
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.NameText is { } nameText && !nameText.TextEquals(row.Name))
            {
                nameText.SetText(row.Name);
                TextWrites++;
            }

            if (row.Contract is null || row.StatusText is null)
            {
                continue;
            }

            var key = ContractLines.StatusKey(row.Tracker, now);
            if (key == row.StatusKey)
            {
                continue;
            }

            var status = ContractLines.Status(row.Tracker, row.Contract, now);
            row.StatusText.SetText(status);
            TextWrites++;
            _rows[i] = row with { Status = status, StatusKey = key };
        }

        UpdateButtons();
    }

    // ---------------------------------------------------------------- the details

    /// <summary><c>UpdateButtons</c> (0x004994E0): the details of the selected row.</summary>
    private void UpdateButtons()
    {
        var staleDetails = (_context.Manager.Services.RetailGlitches & UiRetailGlitches.ContractsStaleDetails) != 0;
        var row = SelectedRow();
        _selectedContract = row?.Tracker.ContractId ?? 0;
        if (row is not { Contract: { } contract })
        {
            // Retail returns here and the texts keep what they showed; Lifestone's fix (the default) clears them.
            if (!staleDetails && !_shown.Cleared)
            {
                ClearDetails();
            }

            return;
        }

        var tracker = row.Tracker;
        var now = _context.Session.Clock.Now;
        if (_shown.Contract != tracker.ContractId || _shown.Tracker != tracker)
        {
            // What changes only with the selection or the tracker: the notes, the contact and the two places.
            Write(_notes, contract.Description);
            var (name, location) = ContractLines.Contact(contract, tracker.Stage);
            Write(_contact, name);
            WriteLocation(_contactLocation, location, staleDetails);
            WriteLocation(_questLocation, contract.LocationQuestArea, staleDetails);
            _shown = new Details(tracker.ContractId, tracker, Unwritten, Unwritten, Cleared: false);
        }

        var progressKey = ContractLines.StatusKey(tracker, now);
        if (progressKey != _shown.ProgressKey)
        {
            Write(_progress, ContractLines.Status(tracker, contract, now));
            _shown = _shown with { ProgressKey = progressKey };
        }

        var timedKey = ContractLines.TimedKey(tracker, contract, now);
        if (timedKey != _shown.TimedKey)
        {
            Write(_timed, ContractLines.Timed(tracker, contract, now));
            _shown = _shown with { TimedKey = timedKey };
        }
    }

    private void WriteLocation(UiTextElement? text, in ContractLocation location, bool staleDetails)
    {
        // A cell of 0 leaves retail's text as it was; Lifestone's fix (the default) clears it.
        if (ContractLines.LocationText(location) is { } place)
        {
            Write(text, place);
        }
        else if (!staleDetails)
        {
            Write(text, string.Empty);
        }
    }

    private void ClearDetails()
    {
        Write(_notes, string.Empty);
        Write(_contact, string.Empty);
        Write(_contactLocation, string.Empty);
        Write(_questLocation, string.Empty);
        Write(_progress, string.Empty);
        Write(_timed, string.Empty);
        _shown = Details.None with { Cleared = true };
    }

    private void Write(UiTextElement? text, string value)
    {
        if (text is null || text.TextEquals(value))
        {
            return;
        }

        text.SetText(value);
        TextWrites++;
    }

    private Row? SelectedRow()
    {
        var index = _list?.SelectedIndex ?? -1;
        return index >= 0 && index < _rows.Count ? _rows[index] : null;
    }

    /// <summary>STLport's insertion sort (<c>__insertion_sort</c>, <c>__unguarded_linear_insert</c>): stable for a strict "less".</summary>
    private void StableSort(Func<Row, Row, double, bool, bool> less, double now, bool reverse)
    {
        for (var i = 1; i < _rows.Count; i++)
        {
            var value = _rows[i];
            var j = i;
            while (j > 0 && less(value, _rows[j - 1], now, reverse))
            {
                _rows[j] = _rows[j - 1];
                j--;
            }

            _rows[j] = value;
        }
    }

    private static string TextOf(UiTextElement? text) => text?.Text ?? string.Empty;

    /// <summary>One row: retail's <c>ContractInfo</c> (the tracker, the name, the cached status) and the list item that shows it.</summary>
    private sealed record Row(ContractTracker Tracker, ContractData? Contract, string Name, string Status)
    {
        public UiElement? Item { get; init; }

        public UiTextElement? NameText { get; init; }

        public UiTextElement? StatusText { get; init; }

        public long StatusKey { get; init; } = Unwritten;
    }

    /// <summary>What the details show: the contract and tracker they were written for and the keys of the two counting texts (<see cref="Unwritten"/>: not yet written).</summary>
    private readonly record struct Details(uint Contract, ContractTracker? Tracker, long ProgressKey, long TimedKey, bool Cleared)
    {
        public static Details None => new(0, null, Unwritten, Unwritten, false);
    }
}

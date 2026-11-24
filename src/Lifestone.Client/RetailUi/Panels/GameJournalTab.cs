using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The Journal tab of the quest page (panel 25; <c>gmJournalUI</c>, class 0x10000048, page 0x10000563; 11.6096 0x00494CC0 to 0x00497BD0; docs/retail-ui.md section 23.14.2): the player's own note pages,
/// one shown at a time, kept in <see cref="JournalBook"/> with the Page List tab. Each page has a label, a title, notes, a recorded map location and a timer.
/// </summary>
/// <remarks>
/// <para><b>Load and save.</b> The pages are read once, at the end of the login (<c>ListenToGlobalMessage</c> 0x00497AC0 on global message 11, which <c>CPlayerSystem::SendLoginCompleteNotification</c>
/// 0x00563C30 broadcasts when it sends LoginComplete; here the session's <see cref="SelfTravel.Materialising"/>): the first page shows, or, with none, an empty page is made. Until then the tab ignores its
/// buttons. Each time the tab shows or hides (<c>OnVisibilityChanged</c> 0x00497BD0) the pages are put back in page-number order (on a show), the shown page's fields are kept (<c>SaveThisPage</c>
/// 0x00495640) and the file is written (<c>SavePages</c> 0x00497550). Lifestone also keeps and writes them when the shell ends with the tab open (whether retail's teardown runs the hide is not confirmed).</para>
/// <para><b>Pages.</b> The corner buttons turn back (0x10000565) and on (0x10000566), stopping at the first and last page; First (0x1000056F) and Last (0x10000571) jump; New (0x10000567) adds an empty page at
/// the end and shows it (<c>NewPage</c> 0x00496B60). Each first keeps the shown page's label, title, notes and timer fields. A page shows its texts, its timer (<c>GotoPage</c> 0x00496710) and "~ n ~"
/// (<c>UpdatePageNumber</c> 0x00495D50). <c>DeletePage</c> (0x004968B0, the Page List's Delete) removes a page and numbers the rest again from 1, then shows the first; the last page is emptied instead
/// (<c>ClearCurrentPage</c> 0x004965C0).</para>
/// <para><b>Record</b> (0x10000574, <c>ResetLocation</c> 0x00496540) asks where the player stands (<see cref="JournalRules.TryGetMapLocation"/>, from the radar's player position: the body the screen draws)
/// and writes it as "%.1f%s, %.1f%s" (<see cref="MapCoordinateText"/>; <c>UpdateLocation</c> 0x00495BD0), or "None" indoors or with no location.</para>
/// <para><b>The timer.</b> Start (0x1000057D) reads the days, hours and minutes typed (<c>ResetTimer</c> 0x00495430; <see cref="JournalRules.ReadTimerField"/>), sets the end on the journal clock and shows
/// the countdown in place of the fields, the button saying Reset (<c>ShowRunningTimer</c> 0x00496470); Reset stops it and shows the fields again, the button saying Start (<c>ShowEditableTimer</c>
/// 0x00495A50). While the tab shows, the countdown is rewritten every 0.5 s (<c>UpdateRunningTimer</c> 0x00495B70, <see cref="JournalRules.TimerText"/>), and only when its text changes.</para>
/// </remarks>
public sealed class GameJournalTab : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The quest page's panel id.</summary>
    public const uint QuestPanelId = 25;

    /// <summary>The class id of <c>gmJournalUI</c>.</summary>
    public const uint ClassId = 0x10000048;

    /// <summary>The tab's page element.</summary>
    public const uint PageId = 0x10000563;

    /// <summary>The Journal tab's header.</summary>
    public const uint TabId = 0x10000560;

    /// <summary>The corner button that turns back a page.</summary>
    public const uint PreviousButtonId = 0x10000565;

    /// <summary>The corner button that turns on a page.</summary>
    public const uint NextButtonId = 0x10000566;

    /// <summary>New.</summary>
    public const uint NewButtonId = 0x10000567;

    /// <summary>First.</summary>
    public const uint FirstButtonId = 0x1000056F;

    /// <summary>Last.</summary>
    public const uint LastButtonId = 0x10000571;

    /// <summary>Record.</summary>
    public const uint RecordButtonId = 0x10000574;

    /// <summary>Start (Reset while the timer runs).</summary>
    public const uint StartButtonId = 0x1000057D;

    /// <summary>The label field.</summary>
    public const uint LabelId = 0x10000569;

    /// <summary>The title field.</summary>
    public const uint TitleId = 0x1000056B;

    /// <summary>The notes field.</summary>
    public const uint NotesId = 0x1000056D;

    /// <summary>The days field.</summary>
    public const uint DaysId = 0x10000576;

    /// <summary>The hours field.</summary>
    public const uint HoursId = 0x10000578;

    /// <summary>The minutes field.</summary>
    public const uint MinutesId = 0x1000057A;

    /// <summary>The location text.</summary>
    public const uint LocationId = 0x10000573;

    /// <summary>The running timer's text (where the fields are while it does not run).</summary>
    public const uint TimerTextId = 0x1000057C;

    /// <summary>The "d" after the days field.</summary>
    public const uint DaysLabelId = 0x10000577;

    /// <summary>The "h" after the hours field.</summary>
    public const uint HoursLabelId = 0x10000579;

    /// <summary>The "m" after the minutes field.</summary>
    public const uint MinutesLabelId = 0x1000057B;

    /// <summary>The page number text ("~ 1 ~").</summary>
    public const uint PageNumberId = 0x10000570;

    private const double UpdateSeconds = 0.5;

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly JournalBook _book;
    private readonly UiElement _page;
    private readonly Func<CellFrame?> _player;
    private readonly UiButton? _start;
    private readonly UiTextElement? _label;
    private readonly UiTextElement? _title;
    private readonly UiTextElement? _notes;
    private readonly UiTextElement? _days;
    private readonly UiTextElement? _hours;
    private readonly UiTextElement? _minutes;
    private readonly UiTextElement? _location;
    private readonly UiTextElement? _timer;
    private readonly UiElement? _daysLabel;
    private readonly UiElement? _hoursLabel;
    private readonly UiElement? _minutesLabel;
    private readonly UiTextElement? _pageNumber;
    private readonly JournalPage _info = new();
    private readonly IDisposable _travel;
    private long _timerKey = JournalRules.NoKey;
    private double _nextUpdate;
    private bool _shown;
    private bool _disposed;

    private GameJournalTab(UiElementManager manager, IGameSessionView session, JournalBook book, UiElement page, Func<CellFrame?> player)
    {
        _manager = manager;
        _session = session;
        _book = book;
        _page = page;
        _player = player;

        // gmJournalUI::PostInit (11.6096 0x00496250): the fields and texts by id, then ShowEditableTimer.
        _start = page.GetChildRecursive(StartButtonId) as UiButton;
        _label = Text(LabelId);
        _title = Text(TitleId);
        _notes = Text(NotesId);
        _days = Text(DaysId);
        _hours = Text(HoursId);
        _minutes = Text(MinutesId);
        _location = Text(LocationId);
        _timer = Text(TimerTextId);
        _daysLabel = page.GetChildRecursive(DaysLabelId);
        _hoursLabel = page.GetChildRecursive(HoursLabelId);
        _minutesLabel = page.GetChildRecursive(MinutesLabelId);
        _pageNumber = Text(PageNumberId);
        var missing = new List<string>();
        foreach (var (id, element) in (ReadOnlySpan<(uint, UiElement?)>)[(StartButtonId, _start), (LabelId, _label), (TitleId, _title), (NotesId, _notes), (DaysId, _days), (HoursId, _hours),
                     (MinutesId, _minutes), (LocationId, _location), (TimerTextId, _timer), (DaysLabelId, _daysLabel), (HoursLabelId, _hoursLabel), (MinutesLabelId, _minutesLabel), (PageNumberId, _pageNumber)])
        {
            if (element is null)
            {
                missing.Add($"0x{id:X8}");
            }
        }

        if (missing.Count > 0)
        {
            manager.Services.Log.Error(UiElementManager.Category, $"gmJournalUI: the journal page lacks {string.Join(", ", missing)}; those parts do nothing (TODO(quest-journal-layout))");
        }

        ShowEditableTimer();
        _shown = page.IsShown;
        page.RegisterForElementMessages(this);
        _travel = session.Events.Subscribe<SelfTravelChanged>(OnTravelChanged);
        if (session.State.Self.Travel is SelfTravel.Materialising or SelfTravel.Present)
        {
            ReceiveLoginComplete(); // the panels are built after the login ended: the moment has passed
        }

        UiTextElement? Text(uint id) => page.GetChildRecursive(id) as UiTextElement;
    }

    /// <inheritdoc/>
    public uint PanelId => QuestPanelId;

    /// <summary>The tab's page element (the Page List's double click shows it).</summary>
    public UiElement Page => _page;

    /// <summary>The pages this tab shares with the Page List.</summary>
    public JournalBook Book => _book;

    /// <summary>True once the pages were read (<c>m_Loaded</c>): until then the buttons do nothing.</summary>
    public bool Loaded { get; private set; }

    /// <summary>The page shown, 1 for the first (<c>m_CurrentPage</c>; 0 before the load).</summary>
    public int CurrentPage { get; private set; }

    /// <summary>The shown page as the tab holds it (<c>m_Info</c>): the fields' texts reach it when the page is kept.</summary>
    public JournalPage Shown => _info;

    /// <summary><c>gmJournalUI::IsLastPage</c> (11.6096 0x004951B0): the shown page is the last.</summary>
    public bool IsLastPage => CurrentPage == _book.Pages.Count;

    /// <summary>How many times the countdown text was rewritten (a test reads it: an unchanged countdown is not).</summary>
    public int TimerRewrites { get; private set; }

    /// <summary>The page number text now.</summary>
    public string PageNumberText => _pageNumber?.Text ?? string.Empty;

    /// <summary>The location text now.</summary>
    public string LocationText => _location?.Text ?? string.Empty;

    /// <summary>The running timer's text now.</summary>
    public string TimerText => _timer?.Text ?? string.Empty;

    /// <summary>The Start button's text now (Start, or Reset while the timer runs).</summary>
    public string StartButtonText => _start?.Text ?? string.Empty;

    /// <summary>The label field.</summary>
    public UiTextElement? LabelField => _label;

    /// <summary>The title field.</summary>
    public UiTextElement? TitleField => _title;

    /// <summary>The notes field.</summary>
    public UiTextElement? NotesField => _notes;

    /// <summary>The days field.</summary>
    public UiTextElement? DaysField => _days;

    /// <summary>The hours field.</summary>
    public UiTextElement? HoursField => _hours;

    /// <summary>The minutes field.</summary>
    public UiTextElement? MinutesField => _minutes;

    /// <summary>The running timer's text element.</summary>
    public UiTextElement? TimerTextElement => _timer;

    /// <summary>Makes the controller for the quest page's Journal tab over <paramref name="book"/> (the factory <c>GamePanels.E2.cs</c> queues); null, with the reason logged, when the page is missing.</summary>
    public static GameJournalTab? Create(GamePanels panels, JournalBook book)
    {
        ArgumentNullException.ThrowIfNull(panels);
        ArgumentNullException.ThrowIfNull(book);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(QuestPanelId) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmJournalUI: the quest page (panel {QuestPanelId}) is missing from the layout; the journal is not built (TODO(g4-panel-page))");
            return null;
        }

        if (root.GetChildRecursive(PageId) is not { } page)
        {
            log.Error(UiElementManager.Category, $"gmJournalUI: the journal page 0x{PageId:X8} is missing from the quest page; the journal is not built (TODO(quest-journal-layout))");
            return null;
        }

        var session = panels.Context.Session;
        var screen = panels.Screen;
        return new GameJournalTab(panels.Context.Manager, session, book, page, () => screen.RadarUi is { } radar ? radar.PlayerProvider() : session.State.Self.Position);
    }

    /// <summary>The controller over <paramref name="page"/> (tests build it over the real layout); <paramref name="player"/> gives where the player stands.</summary>
    public static GameJournalTab Over(UiElementManager manager, IGameSessionView session, JournalBook book, UiElement page, Func<CellFrame?> player)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(player);
        return new GameJournalTab(manager, session, book, page, player);
    }

    /// <inheritdoc/>
    public void OnShown() => SyncVisibility();

    /// <inheritdoc/>
    public void OnHidden() => SyncVisibility();

    /// <inheritdoc/>
    public void Step(double now)
    {
        SyncVisibility();

        // ListenToGlobalMessage (0x00497AC0), the frame message: while shown, at most every 0.5 s on the journal clock.
        var clock = _book.Now;
        if (_shown && clock >= _nextUpdate)
        {
            UpdateRunningTimer();
            _nextUpdate = clock + UpdateSeconds;
        }
    }

    /// <summary>
    /// Global message 11 (<c>ListenToGlobalMessage</c>, 11.6096 0x00497AC0): the login ended. The first time only: the pages are read from <c>Journal-&lt;world&gt;-&lt;character&gt;.txt</c>, and the first
    /// shows; with none an empty page is made. The tab answers its buttons from now on.
    /// </summary>
    public void ReceiveLoginComplete()
    {
        if (Loaded)
        {
            return;
        }

        Loaded = true;
        var state = _session.State;
        var selected = state.Characters.Entries.FirstOrDefault(e => e.Guid == state.Characters.SelectedGuid).Name;
        if ((state.Self.Name ?? selected) is { Length: > 0 } character)
        {
            _book.Load(JournalFile.Name(state.WorldName ?? "world", character));
        }
        else
        {
            _manager.LogOnce("journal:name", LogSeverity.Warning, "TODO(quest-journal-name): the character's name is not known at the end of the login; the journal is not read and lasts for the session only");
        }

        if (_book.Pages.Count != 0)
        {
            _info.CopyFrom(_book.Pages[0]);
            GotoPage(1);
        }
        else
        {
            NewPage();
        }

        CurrentPage = 1;
    }

    /// <summary><c>gmJournalUI::NewPage</c> (11.6096 0x00496B60): an empty page numbered after the others, at the end. Nothing before the load.</summary>
    public void NewPage()
    {
        if (Loaded)
        {
            _book.Pages.Add(new JournalPage { PageNumber = _book.Pages.Count + 1 });
        }
    }

    /// <summary><c>gmJournalUI::GotoPage</c> (11.6096 0x00496710): shows the page <paramref name="pageNumber"/> (1 for the first), its texts, timer, location and number. Nothing for a page that is not there.</summary>
    public void GotoPage(int pageNumber)
    {
        if (!Loaded || pageNumber < 1 || pageNumber > _book.Pages.Count)
        {
            return;
        }

        _info.CopyFrom(_book.Pages[pageNumber - 1]);
        CurrentPage = pageNumber;
        ShowFields();
    }

    /// <summary><c>gmJournalUI::SaveThisPage</c> (11.6096 0x00495640): the fields' texts (the label, title and notes; the days, hours and minutes as numbers) and the page number go into the shown page and its place in the book.</summary>
    public void SaveThisPage()
    {
        var retail = RetailTimerFields;
        _info.Label = _label?.Text ?? string.Empty;
        _info.Title = _title?.Text ?? string.Empty;
        _info.Notes = _notes?.Text ?? string.Empty;
        _info.PageNumber = CurrentPage;
        _info.Days = JournalRules.ReadTimerField(_days?.Text ?? string.Empty, retail);
        _info.Hours = JournalRules.ReadTimerField(_hours?.Text ?? string.Empty, retail);
        _info.Minutes = JournalRules.ReadTimerField(_minutes?.Text ?? string.Empty, retail);
        if (CurrentPage >= 1 && CurrentPage <= _book.Pages.Count)
        {
            _book.Pages[CurrentPage - 1].CopyFrom(_info);
        }
    }

    /// <summary>
    /// <c>gmJournalUI::DeletePage</c> (11.6096 0x004968B0): with more than one page, the page <paramref name="pageNumber"/> goes, the rest are numbered again from 1 and the first shows; the only page is
    /// emptied instead (<c>ClearCurrentPage</c>). Nothing before the load or for a number past the last page (nor, with several pages, for 0).
    /// </summary>
    public void DeletePage(int pageNumber)
    {
        var count = _book.Pages.Count;
        if (!Loaded || pageNumber > count)
        {
            return;
        }

        if (count > 1)
        {
            if (pageNumber < 1)
            {
                return; // an emptied page is numbered 0 until the tab keeps it again; retail would erase the element before the first
            }

            _book.Pages.RemoveAt(pageNumber - 1);
            for (var i = 0; i < _book.Pages.Count; i++)
            {
                _book.Pages[i].PageNumber = i + 1;
            }

            GotoPage(1);
        }
        else
        {
            ClearCurrentPage();
        }
    }

    /// <summary><c>gmJournalUI::ClearCurrentPage</c> (11.6096 0x004965C0): the shown page is emptied, in the book and on the tab.</summary>
    public void ClearCurrentPage()
    {
        if (!Loaded)
        {
            return;
        }

        if (CurrentPage >= 1 && CurrentPage <= _book.Pages.Count)
        {
            _book.Pages[CurrentPage - 1].Clear();
        }

        _info.Clear();
        ShowFields();
    }

    /// <summary><c>gmJournalUI::ResetLocation</c> (11.6096 0x00496540), the Record button: the player's map location now, or none (indoors, or no position), then the text.</summary>
    public void RecordLocation()
    {
        var eastWest = 0.0;
        var northSouth = 0.0;
        _info.LocationSet = _player() is { } here && JournalRules.TryGetMapLocation(here.CellId, out eastWest, out northSouth);
        _info.EastWest = eastWest;
        _info.NorthSouth = northSouth;
        UpdateLocation();
    }

    /// <summary>The Start button (<c>ListenToElementMessage</c>'s 0x1000057D): a running timer stops (the fields show again); else the typed time starts it (<c>ResetTimer</c> 0x00495430, then <c>ShowRunningTimer</c>).</summary>
    public void StartOrResetTimer()
    {
        if (_info.TimerRunning)
        {
            _info.TimerStamp = 0;
            _info.TimerRunning = false;
            ShowEditableTimer();
            return;
        }

        // ResetTimer always answers 0, so retail's branch to ClearTimerText (0x00494DC0) after a failed reset never runs.
        var retail = RetailTimerFields;
        _info.Days = JournalRules.ReadTimerField(_days?.Text ?? string.Empty, retail);
        _info.Hours = JournalRules.ReadTimerField(_hours?.Text ?? string.Empty, retail);
        _info.Minutes = JournalRules.ReadTimerField(_minutes?.Text ?? string.Empty, retail);
        _info.TimerStamp = JournalRules.TimerEnd(_info.Days, _info.Hours, _info.Minutes, _book.Now, retail);
        _info.TimerRunning = true;
        ShowRunningTimer();
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.VisibilityChanged)
        {
            if (ReferenceEquals(message.Element, _page))
            {
                if (Loaded && message.Param1 != 0)
                {
                    Update(); // gmJournalUI::ListenToElementMessage (0x00496BB0): the page's own visibility message, shown, runs Update (0x00496870)
                }

                SyncVisibility();
            }

            return UiListenResult.Default;
        }

        if (!Loaded || message.MessageId != UiMessageIds.ButtonClick)
        {
            return UiListenResult.Default;
        }

        switch (message.ElementId)
        {
            case PreviousButtonId:
                SaveThisPage();
                if (CurrentPage != 1)
                {
                    GotoPage(CurrentPage - 1);
                }

                return UiListenResult.Handled;
            case NextButtonId:
                SaveThisPage();
                if (!IsLastPage)
                {
                    GotoPage(CurrentPage + 1);
                }

                return UiListenResult.Handled;
            case FirstButtonId:
                SaveThisPage();
                GotoPage(1);
                return UiListenResult.Handled;
            case LastButtonId:
                SaveThisPage();
                GotoPage(_book.Pages.Count);
                return UiListenResult.Handled;
            case NewButtonId:
                SaveThisPage();
                NewPage();
                GotoPage(_book.Pages.Count);
                return UiListenResult.Handled;
            case RecordButtonId:
                RecordLocation();
                return UiListenResult.Handled;
            case StartButtonId:
                StartOrResetTimer();
                return UiListenResult.Handled;
            default:
                return UiListenResult.Default;
        }
    }

    /// <summary>Stops listening; with the tab open, keeps the shown page and writes the file (Lifestone's: the shell's end is not a hide).</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _travel.Dispose();
        _page.UnregisterForElementMessages(this);
        if (Loaded && _shown)
        {
            SaveThisPage();
            _book.Save();
        }
    }

    // ---------------------------------------------------------------- retail's helpers

    private bool RetailTimerFields => (_manager.Services.RetailGlitches & UiRetailGlitches.JournalTimerFields) != 0;

    // gmJournalUI::OnVisibilityChanged (0x00497BD0): after the load, a show puts the pages in page-number order; a show or a hide keeps the shown page and writes the file.
    private void SyncVisibility()
    {
        var shown = _page.IsShown;
        if (shown == _shown)
        {
            return;
        }

        _shown = shown;
        if (!Loaded)
        {
            return;
        }

        if (shown)
        {
            JournalRules.Sort(_book.Pages, JournalRules.SortBy.PageNumber, reverse: false);
        }

        SaveThisPage();
        _book.Save();
    }

    // The tail GotoPage and ClearCurrentPage share: the page's texts, its timer fields as "%d", then Update's texts and timer mode.
    private void ShowFields()
    {
        _label?.SetText(_info.Label);
        _title?.SetText(_info.Title);
        _notes?.SetText(_info.Notes);
        _days?.SetText(Decimal(_info.Days));
        _hours?.SetText(Decimal(_info.Hours));
        _minutes?.SetText(Decimal(_info.Minutes));
        Update();
    }

    // gmJournalUI::Update (0x00496870): the countdown, the location, the page number and the timer's mode.
    private void Update()
    {
        UpdateRunningTimer();
        UpdateLocation();
        UpdatePageNumber();
        if (_info.TimerRunning)
        {
            ShowRunningTimer();
        }
        else
        {
            ShowEditableTimer();
        }
    }

    // ShowEditableTimer (0x00495A50): the fields and their letters show, the countdown hides and empties, the button says Start.
    private void ShowEditableTimer()
    {
        _info.TimerRunning = false;
        _days?.SetVisible(true);
        _daysLabel?.SetVisible(true);
        _hours?.SetVisible(true);
        _hoursLabel?.SetVisible(true);
        _minutes?.SetVisible(true);
        _minutesLabel?.SetVisible(true);
        _timer?.SetVisible(false);
        _timer?.SetText(string.Empty);
        _timerKey = JournalRules.NoKey;
        _start?.SetText("Start");
    }

    // ShowRunningTimer (0x00496470): the fields hide, the countdown shows, the button says Reset.
    private void ShowRunningTimer()
    {
        _info.TimerRunning = true;
        _days?.SetVisible(false);
        _daysLabel?.SetVisible(false);
        _hours?.SetVisible(false);
        _hoursLabel?.SetVisible(false);
        _minutes?.SetVisible(false);
        _minutesLabel?.SetVisible(false);
        _timer?.SetVisible(true);
        _start?.SetText("Reset");
        UpdateRunningTimer();
    }

    // UpdateRunningTimer (0x00495B70): the countdown's text, written only when it changes (so a frame allocates nothing).
    private void UpdateRunningTimer()
    {
        var key = JournalRules.TimerKey(_info.TimerRunning, _info.TimerStamp, _book.Now);
        if (key == _timerKey || _timer is null)
        {
            return;
        }

        _timerKey = key;
        TimerRewrites++;
        _timer.SetText(JournalRules.TextOfKey(key));
    }

    // UpdateLocation (0x00495BD0).
    private void UpdateLocation() =>
        _location?.SetText(_info.LocationSet ? MapCoordinateText.Format(_info.EastWest, _info.NorthSouth) : "None");

    // UpdatePageNumber (0x00495D50): "~ %d ~" of the page number, 1 for a page not numbered yet.
    private void UpdatePageNumber() =>
        _pageNumber?.SetText(string.Create(CultureInfo.InvariantCulture, $"~ {(_info.PageNumber > 0 ? _info.PageNumber : 1)} ~"));

    private void OnTravelChanged(in SelfTravelChanged change)
    {
        if (change.Travel is SelfTravel.Materialising or SelfTravel.Present)
        {
            ReceiveLoginComplete();
        }
    }

    private static string Decimal(uint value) => unchecked((int)value).ToString(CultureInfo.InvariantCulture); // "%d"
}

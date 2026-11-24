using System.Globalization;
using System.Numerics;
using System.Text;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Animation;
using Lifestone.Data.Checkout;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The quest page's Journal and Page List tabs over the real layout (slice e2, <see cref="GameJournalTab"/> and <see cref="GamePageListTab"/>; docs/retail-ui.md section 23.14.2): the load at the login's end,
/// new pages and page turning, edits kept across turns and hides, Record, the timer and its countdown on the journal clock, the page list's orders, search, Delete and double click, and the file written on
/// a hide and read at the next login, all through the shell the game builds (the seam <c>GamePanels.E2.cs</c>) and a memory store.
/// </summary>
public sealed class GameJournalTabsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const string World = "Testworld";
    private const string Character = "Journal Tester";

    private static readonly string FileName = JournalFile.Name(World, Character);

    private sealed class Quest(LoginRig rig, GamePlayScreen screen, MemoryScreenLayoutStore store) : IDisposable
    {
        public LoginRig Rig { get; } = rig;

        public GamePlayScreen Screen { get; } = screen;

        public MemoryScreenLayoutStore Store { get; } = store;

        public GameJournalTab Journal => Assert.Single(Screen.PanelControllers!.ControllersOf(GameJournalTab.QuestPanelId).OfType<GameJournalTab>());

        public GamePageListTab List => Assert.Single(Screen.PanelControllers!.ControllersOf(GameJournalTab.QuestPanelId).OfType<GamePageListTab>());

        public UiPanel Panel => Assert.IsType<UiPanel>(Screen.PanelHost!.ElementFor(GameJournalTab.QuestPanelId));

        public JournalBook Book => Journal.Book;

        public CellFrame? Player { get; set; }

        public void Dispose() => Rig.Dispose();

        public void LoginComplete()
        {
            Rig.Session.Bus.Publish(new SelfTravelChanged(SelfTravel.Arriving, SelfTravel.Materialising)); // LoginComplete sent: retail's global message 11
            Rig.Frame();
        }

        public void OpenJournal()
        {
            if (!Screen.PanelHost!.IsOpen)
            {
                Assert.True(Screen.PanelHost.Toggle(GameJournalTab.QuestPanelId));
                Rig.Frame();
            }

            Assert.True(Rig.Click(Panel.GetChildRecursive(GameJournalTab.TabId)!));
            Rig.Frame();
            Assert.True(Journal.Page.IsShown);
        }

        public void OpenPageList()
        {
            if (!Screen.PanelHost!.IsOpen)
            {
                Assert.True(Screen.PanelHost.Toggle(GameJournalTab.QuestPanelId));
                Rig.Frame();
            }

            Assert.True(Rig.Click(Panel.GetChildRecursive(GamePageListTab.TabId)!));
            Rig.Frame();
            Assert.True(List.Page.IsShown);
        }

        public void ClosePage()
        {
            Assert.True(Screen.PanelHost!.Toggle(GameJournalTab.QuestPanelId));
            Rig.Frame();
            Assert.False(Panel.IsShown);
        }

        public void Press(uint buttonId)
        {
            var button = Assert.IsAssignableFrom<UiButton>(Screen.Root!.GetChildRecursive(buttonId));
            Assert.True(button.IsShown, $"button 0x{buttonId:X8} is hidden");
            Assert.True(Rig.Click(button), $"the click on 0x{buttonId:X8} was not taken");
            Rig.Frame();
        }

        public string[] RowTitles() => [.. Enumerable.Range(0, List.Rows.Count).Select(i => List.RowText(i, GamePageListTab.RowTitleId) ?? "?")];

        public string[] RowColumn(uint column) => [.. Enumerable.Range(0, List.Rows.Count).Select(i => List.RowText(i, column) ?? "?")];
    }

    private Quest Enter(string? file = null, UiRetailGlitches glitches = UiRetailGlitches.None)
    {
        var rig = new LoginRig(fixture, liveGame: true, glitches: glitches);
        var store = new MemoryScreenLayoutStore();
        rig.Manager.Services.ScreenLayouts = store;
        if (file is not null)
        {
            store.Write(FileName, file);
        }

        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        Assert.True(rig.RunUntil(() => screen.PanelControllers?.ControllersOf(GameJournalTab.QuestPanelId).OfType<GamePageListTab>().Any() == true, 5), "the quest page's tabs were not built");
        rig.Session.State.WorldName = World;
        rig.Session.State.Self.Name = Character;
        var quest = new Quest(rig, screen, store);
        screen.RadarUi!.PlayerProvider = () => quest.Player; // the host's live body (PlayMode wires the radar's provider); Record reads it through the radar
        return quest;
    }

    private static void Type(UiTextElement field, string text)
    {
        field.ClearAllText();
        foreach (var c in text)
        {
            field.CharacterHandler(c);
        }
    }

    private static string Text(UiTextElement? field) => Assert.IsAssignableFrom<UiTextElement>(field).Text;

    // ------------------------------------------------------------------ the layout

    [RequiresLocalDatsFact]
    public void The_page_list_row_template_holds_the_four_columns()
    {
        var layouts = new UiLayouts(fixture.Dats);
        var template = layouts.AccessElementDesc(0x21000067, GamePageListTab.RowTemplateId) ?? throw new InvalidDataException("layout 0x21000067 has no row template 0x10000589");
        var text = new StringBuilder("# layout 0x21000067 element 0x10000589 (gmPageListUI's row template), resolved (derived from the dats; never committed)\n");
        Dump(layouts, template, 0, text);
        var root = CheckoutLocator.EnclosingCheckouts(AppContext.BaseDirectory).FirstOrDefault() ?? throw new InvalidOperationException("the test is not running inside a checkout");
        var folder = Path.Combine(root, "cache", "quest-e2");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "layout-pagelist-row.txt"), text.ToString());

        var full = layouts.RequireFullDesc(template);
        var children = full.Children.Values.Select(c => layouts.RequireFullDesc(c)).ToArray();
        Assert.Equal(
            [GamePageListTab.RowNumberId, GamePageListTab.RowTitleId, GamePageListTab.RowTimerId, GamePageListTab.RowLabelId],
            children.Select(static c => c.ElementId).Order().ToArray());
        Assert.All(children, static c => Assert.Equal(0x0Cu, c.Type)); // UIElement_Text each
    }

    private static void Dump(UiLayouts layouts, UiElementDesc local, int depth, StringBuilder into)
    {
        var d = layouts.RequireFullDesc(local);
        var b = d.BaseState;
        into.Append(' ', depth * 2).Append(CultureInfo.InvariantCulture, $"0x{d.ElementId:X8} | 0x{d.Type:X8} | {b.X},{b.Y} {b.Width}x{b.Height} | props [");
        into.Append(string.Join(", ", b.Properties.Values.Select(static p => p switch
        {
            UiBoolProperty v => $"0x{p.Id:X8}={v.Value}",
            UiIntegerProperty v => $"0x{p.Id:X8}={v.Value}",
            UiEnumProperty v => $"0x{p.Id:X8}=enum 0x{v.Value:X8}",
            UiStringInfoProperty v => $"0x{p.Id:X8}=string {(v.Value.IsLiteral ? "literal" : v.Value.ToString())}",
            _ => $"0x{p.Id:X8}={p.Type}",
        }))).Append("]\n");
        foreach (var child in d.Children.Values)
        {
            Dump(layouts, child, depth + 1, into);
        }
    }

    // ------------------------------------------------------------------ the load

    [RequiresLocalDatsFact]
    public void The_quest_page_has_both_tabs_and_the_journal_waits_for_the_end_of_the_login()
    {
        using var quest = Enter();
        Assert.Equal(PanelPageKind.Built, quest.Screen.PanelHost!.KindOf(GameJournalTab.QuestPanelId));
        Assert.False(quest.Journal.Loaded);
        quest.OpenJournal();
        quest.Press(GameJournalTab.NewButtonId); // gmJournalUI ignores its buttons until it is loaded
        Assert.Empty(quest.Book.Pages);
        Assert.Equal(0, quest.Book.Saves);
        quest.ClosePage();

        quest.LoginComplete();

        Assert.True(quest.Journal.Loaded);
        Assert.Equal(FileName, quest.Book.FileName);
        Assert.Contains(quest.Rig.Log.Lines, static l => l.Contains($"no journal {FileName}", StringComparison.Ordinal));
        var page = Assert.Single(quest.Book.Pages); // no file: an empty first page
        Assert.Equal(1, page.PageNumber);
        Assert.Equal(1, quest.Journal.CurrentPage);
        Assert.Null(quest.Store.Read(FileName)); // nothing is written before the tab shows or hides

        quest.LoginComplete(); // the message comes at every arrival; only the first loads
        Assert.Single(quest.Book.Pages);

        quest.OpenJournal();
        Assert.Equal("~ 1 ~", quest.Journal.PageNumberText);
        Assert.Equal("None", quest.Journal.LocationText); // Update on the show replaces the layout's "00.0S, 00.0W"
        Assert.Equal("Start", quest.Journal.StartButtonText);
        Assert.Equal(1, quest.Book.Saves); // the show writes the file (OnVisibilityChanged)
        Assert.Equal(JournalFile.Write(quest.Book.Pages), quest.Store.Read(FileName));
    }

    [RequiresLocalDatsFact]
    public void A_saved_journal_is_read_back_at_the_next_login()
    {
        var pages = new JournalPage[]
        {
            new() { PageNumber = 1, Title = "Hunt", Label = "daily", Notes = "north\nof town" },
            new() { PageNumber = 2, Title = "Errand", LocationSet = true, EastWest = 33.3, NorthSouth = 42.1 },
        };

        using var quest = Enter(JournalFile.Write(pages));
        quest.LoginComplete();

        Assert.Equal(2, quest.Book.Pages.Count);
        Assert.Contains(quest.Rig.Log.Lines, static l => l.Contains($"the journal {FileName} was read: 2 page(s)", StringComparison.Ordinal));
        quest.OpenJournal();
        Assert.Equal("Hunt", Text(quest.Journal.TitleField));
        Assert.Equal("daily", Text(quest.Journal.LabelField));
        Assert.Equal("north\nof town", Text(quest.Journal.NotesField));
        Assert.Equal("0", Text(quest.Journal.DaysField));
        quest.Press(GameJournalTab.NextButtonId);
        Assert.Equal("Errand", Text(quest.Journal.TitleField));
        Assert.Equal("42.1N, 33.3E", quest.Journal.LocationText);
        Assert.Equal("~ 2 ~", quest.Journal.PageNumberText);
    }

    [RequiresLocalDatsFact]
    public void A_journal_that_does_not_start_with_a_new_page_is_reported_and_starts_empty()
    {
        using var quest = Enter("<TITL> orphan\r\n<NEWP>\r\n<TITL> lost\r\n");
        quest.LoginComplete();

        Assert.Contains(quest.Rig.Log.Lines, static l => l.Contains("journal: " + JournalFile.NoNewPageMessage, StringComparison.Ordinal)); // ReportInScroll, also the spew box
        Assert.Contains(quest.Rig.Log.Lines, static l => l.Contains("does not start with a new page", StringComparison.Ordinal));
        var page = Assert.Single(quest.Book.Pages);
        Assert.Equal(string.Empty, page.Title);
    }

    [RequiresLocalDatsFact]
    public void Unreadable_lines_are_counted_and_the_readable_pages_kept()
    {
        using var quest = Enter("<NEWP>\n<TITL> kept\n<DAYS> many\n<WHAT> ever\n<NEWP>\n<TITL> also kept\n");
        quest.LoginComplete();

        Assert.Equal(["kept", "also kept"], quest.Book.Pages.Select(static p => p.Title).ToArray());
        Assert.Single(quest.Rig.Log.Lines, static l => l.Contains("has 2 unreadable line(s); its 2 page(s) were read", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ the pages

    [RequiresLocalDatsFact]
    public void New_pages_turn_with_the_corner_buttons_and_First_and_Last()
    {
        using var quest = Enter();
        quest.LoginComplete();
        quest.OpenJournal();
        var journal = quest.Journal;

        quest.Press(GameJournalTab.NewButtonId);
        quest.Press(GameJournalTab.NewButtonId);
        Assert.Equal(3, quest.Book.Pages.Count);
        Assert.Equal([1, 2, 3], quest.Book.Pages.Select(static p => p.PageNumber).ToArray());
        Assert.Equal(3, journal.CurrentPage);
        Assert.Equal("~ 3 ~", journal.PageNumberText);
        Assert.True(journal.IsLastPage);

        quest.Press(GameJournalTab.NextButtonId); // the last page: the corner does nothing
        Assert.Equal(3, journal.CurrentPage);
        quest.Press(GameJournalTab.PreviousButtonId);
        Assert.Equal("~ 2 ~", journal.PageNumberText);
        quest.Press(GameJournalTab.PreviousButtonId);
        quest.Press(GameJournalTab.PreviousButtonId); // the first page: the corner does nothing
        Assert.Equal(1, journal.CurrentPage);
        Assert.Equal("~ 1 ~", journal.PageNumberText);
        quest.Press(GameJournalTab.LastButtonId);
        Assert.Equal(3, journal.CurrentPage);
        quest.Press(GameJournalTab.FirstButtonId);
        Assert.Equal(1, journal.CurrentPage);
        quest.Press(GameJournalTab.NextButtonId);
        Assert.Equal("~ 2 ~", journal.PageNumberText);
    }

    [RequiresLocalDatsFact]
    public void Edits_are_kept_across_page_turns_and_hides_and_the_hide_writes_the_file()
    {
        using var quest = Enter();
        quest.LoginComplete();
        quest.OpenJournal();
        var journal = quest.Journal;

        Type(journal.TitleField!, "Tusker Guards");
        Type(journal.LabelField!, "a label longer than sixteen"); // the label field holds 16 characters (property 0x1E)
        Type(journal.NotesField!, "first\nsecond");
        Type(journal.MinutesField!, "305"); // two characters
        Assert.Equal("a label longer t", journal.LabelField!.Text);
        Assert.Equal("30", journal.MinutesField!.Text);

        quest.Press(GameJournalTab.NewButtonId);
        Assert.Equal(string.Empty, journal.TitleField!.Text);
        Assert.Equal("0", journal.MinutesField!.Text);
        Type(journal.TitleField!, "Second page");
        quest.Press(GameJournalTab.PreviousButtonId);
        Assert.Equal("Tusker Guards", journal.TitleField!.Text);
        Assert.Equal("a label longer t", journal.LabelField!.Text);
        Assert.Equal("first\nsecond", journal.NotesField!.Text);
        Assert.Equal("30", journal.MinutesField!.Text);
        Assert.Equal(30u, quest.Book.Pages[0].Minutes);

        Type(journal.TitleField!, "Tusker Guards, edited");
        var saves = quest.Book.Saves;
        quest.ClosePage(); // the hide keeps the page and writes the file
        Assert.Equal(saves + 1, quest.Book.Saves);
        var written = JournalFile.Parse(quest.Store.Read(FileName)!);
        Assert.Equal(["Tusker Guards, edited", "Second page"], written.Pages.Select(static p => p.Title).ToArray());
        Assert.Equal("first\nsecond", written.Pages[0].Notes);

        quest.OpenJournal();
        Assert.Equal("Tusker Guards, edited", journal.TitleField!.Text);
        quest.OpenPageList(); // a tab switch is a hide too
        Assert.Equal(["Tusker Guards, edited", "Second page"], quest.RowTitles());
    }

    [RequiresLocalDatsFact]
    public void Record_writes_where_the_player_stands_or_None_indoors()
    {
        using var quest = Enter();
        quest.LoginComplete();
        quest.OpenJournal();

        quest.Player = new CellFrame(0xA9B40001, new AcFrame(new Vector3(12, 12, 0), Quaternion.Identity));
        quest.Press(GameJournalTab.RecordButtonId);
        Assert.Equal("42.1N, 33.3E", quest.Journal.LocationText);
        Assert.True(quest.Journal.Shown.LocationSet);

        quest.Press(GameJournalTab.NewButtonId);
        Assert.Equal("None", quest.Journal.LocationText); // a new page has none
        quest.Press(GameJournalTab.PreviousButtonId);
        Assert.Equal("42.1N, 33.3E", quest.Journal.LocationText); // kept with its page

        quest.Player = new CellFrame(0xA9B40105, new AcFrame(Vector3.Zero, Quaternion.Identity)); // a building's cell
        quest.Press(GameJournalTab.RecordButtonId);
        Assert.Equal("None", quest.Journal.LocationText);
        Assert.False(quest.Journal.Shown.LocationSet);
        quest.Player = null;
        quest.Press(GameJournalTab.RecordButtonId);
        Assert.Equal("None", quest.Journal.LocationText);
    }

    // ------------------------------------------------------------------ the timer

    [RequiresLocalDatsFact]
    public void The_timer_counts_down_on_the_journal_clock_and_Reset_stops_it()
    {
        using var quest = Enter();
        quest.LoginComplete();
        quest.OpenJournal();
        var journal = quest.Journal;
        Type(journal.DaysField!, "0");
        Type(journal.HoursField!, "0");
        Type(journal.MinutesField!, "2");

        var start = quest.Book.Now;
        quest.Press(GameJournalTab.StartButtonId);
        Assert.Equal("Reset", journal.StartButtonText);
        Assert.False(journal.DaysField!.IsShown);
        Assert.False(journal.MinutesField!.IsShown);
        Assert.True(journal.TimerTextElement!.IsShown);
        Assert.Equal(start + 120, journal.Shown.TimerStamp, 1);

        // Frames of 0.6 s each pass the 0.5 s rate, so the text is the countdown at the frame's time: 120 s less the click's frame and the 0.6 s.
        quest.Rig.Frame(0.6);
        Assert.Equal("1m 59s", journal.TimerText);
        Assert.Equal(JournalRules.TimerText(true, journal.Shown.TimerStamp, quest.Book.Now), journal.TimerText);
        var rewrites = journal.TimerRewrites;
        quest.Rig.Frame(0.6);
        quest.Rig.Frame(0.6);
        quest.Rig.Frame(0.6);
        Assert.Equal("1m 57s", journal.TimerText);
        Assert.Equal(2, journal.TimerRewrites - rewrites); // 118, 118, 117: written when the whole second changes, not every update

        for (var i = 0; i < 200; i++)
        {
            quest.Rig.Frame(0.6);
        }

        Assert.Equal("Ready", journal.TimerText);

        quest.Press(GameJournalTab.StartButtonId); // Reset
        Assert.Equal("Start", journal.StartButtonText);
        Assert.True(journal.DaysField!.IsShown);
        Assert.False(journal.TimerTextElement!.IsShown);
        Assert.False(journal.Shown.TimerRunning);
        Assert.Equal(0, journal.Shown.TimerStamp);
        Assert.Equal("2", journal.MinutesField!.Text);
    }

    [RequiresLocalDatsFact]
    public void A_running_timer_is_kept_with_its_page_and_shown_in_the_page_list()
    {
        using var quest = Enter();
        quest.LoginComplete();
        quest.OpenJournal();
        var journal = quest.Journal;
        Type(journal.HoursField!, "1");
        quest.Press(GameJournalTab.StartButtonId);
        quest.Press(GameJournalTab.NewButtonId);
        Assert.Equal("Start", journal.StartButtonText);
        Assert.True(journal.HoursField!.IsShown);
        quest.Press(GameJournalTab.PreviousButtonId);
        Assert.Equal("Reset", journal.StartButtonText);
        Assert.StartsWith("59m ", journal.TimerText, StringComparison.Ordinal);

        quest.OpenPageList();
        Assert.StartsWith("59m ", quest.List.RowText(0, GamePageListTab.RowTimerId), StringComparison.Ordinal);
        Assert.Equal("None", quest.List.RowText(1, GamePageListTab.RowTimerId));
        var before = quest.List.RowText(0, GamePageListTab.RowTimerId);
        quest.Rig.Frame(1.0);
        quest.Rig.Frame(1.0);
        Assert.NotEqual(before, quest.List.RowText(0, GamePageListTab.RowTimerId)); // RefreshPageListbox, every 0.5 s while shown
    }

    [RequiresLocalDatsFact]
    public void The_timer_fields_read_08_as_8_and_retail_reads_it_as_0()
    {
        using (var quest = Enter())
        {
            quest.LoginComplete();
            quest.OpenJournal();
            Type(quest.Journal.MinutesField!, "08");
            quest.Press(GameJournalTab.StartButtonId);
            Assert.Equal(8u, quest.Journal.Shown.Minutes);
            quest.Rig.Frame(0.6);
            Assert.Equal("7m 59s", quest.Journal.TimerText);
        }

        using (var retail = Enter(glitches: UiRetailGlitches.JournalTimerFields))
        {
            retail.LoginComplete();
            retail.OpenJournal();
            Type(retail.Journal.MinutesField!, "08");
            retail.Press(GameJournalTab.StartButtonId);
            Assert.Equal(0u, retail.Journal.Shown.Minutes); // wcstoul base 0: "08" is octal and stops at the 8
            Assert.Equal("Ready", retail.Journal.TimerText);
        }
    }

    [RequiresLocalDatsFact]
    public void A_frame_that_changes_nothing_allocates_nothing()
    {
        using var quest = Enter();
        quest.LoginComplete();
        quest.OpenJournal();
        Type(quest.Journal.DaysField!, "2");
        quest.Press(GameJournalTab.StartButtonId);
        quest.Rig.Frame();
        var journal = quest.Journal;
        var list = quest.List;
        journal.Step(0);
        list.Step(0);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            journal.Step(0); // the same clock: no countdown change
            list.Step(0);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // ------------------------------------------------------------------ the page list

    private static void Write(Quest quest, string title, string label, string notes = "")
    {
        Type(quest.Journal.TitleField!, title);
        Type(quest.Journal.LabelField!, label);
        Type(quest.Journal.NotesField!, notes);
    }

    private static Quest ThreePages(Quest quest)
    {
        quest.LoginComplete();
        quest.OpenJournal();
        Write(quest, "banana", "Zeta", "the hunt");
        quest.Press(GameJournalTab.NewButtonId);
        Write(quest, "Apple", "alpha");
        Type(quest.Journal.MinutesField!, "9");
        quest.Press(GameJournalTab.StartButtonId);
        quest.Press(GameJournalTab.NewButtonId);
        Write(quest, "cherry", "Beta", "a HUNT for two");
        quest.OpenPageList();
        return quest;
    }

    [RequiresLocalDatsFact]
    public void Each_header_sorts_its_column_and_a_second_click_reverses_it()
    {
        using var quest = ThreePages(Enter());
        var list = quest.List;
        Assert.Equal(["banana", "Apple", "cherry"], quest.RowTitles()); // by page number
        Assert.Equal(["1", "2", "3"], quest.RowColumn(GamePageListTab.RowNumberId));
        Assert.Equal(["Zeta", "alpha", "Beta"], quest.RowColumn(GamePageListTab.RowLabelId));

        quest.Press(GamePageListTab.TitleHeaderId);
        Assert.Equal((JournalRules.SortBy.Title, false), (list.SortCriteria, list.ReverseSort));
        Assert.Equal(["Apple", "banana", "cherry"], quest.RowTitles());
        quest.Press(GamePageListTab.TitleHeaderId);
        Assert.Equal(["cherry", "banana", "Apple"], quest.RowTitles());

        quest.Press(GamePageListTab.LabelHeaderId);
        Assert.Equal(["Apple", "cherry", "banana"], quest.RowTitles()); // alpha, Beta, Zeta
        quest.Press(GamePageListTab.LabelHeaderId);
        Assert.Equal(["banana", "cherry", "Apple"], quest.RowTitles());

        quest.Press(GamePageListTab.TimerHeaderId);
        Assert.Equal(["Apple", "banana", "cherry"], quest.RowTitles()); // the running timer first, then by page number
        quest.Press(GamePageListTab.TimerHeaderId);
        Assert.Equal(["cherry", "banana", "Apple"], quest.RowTitles());

        quest.Press(GamePageListTab.NumberHeaderId);
        Assert.Equal(["banana", "Apple", "cherry"], quest.RowTitles());
        quest.Press(GamePageListTab.NumberHeaderId);
        Assert.Equal(["cherry", "Apple", "banana"], quest.RowTitles());
        Assert.Equal(3, quest.Book.Pages.Count); // the list sorts its copies; the book keeps its order
        Assert.Equal(["banana", "Apple", "cherry"], quest.Book.Pages.Select(static p => p.Title).ToArray());
    }

    [RequiresLocalDatsFact]
    public void Search_lists_the_pages_that_hold_the_text_and_Reset_lists_them_all()
    {
        using var quest = ThreePages(Enter());
        Type(quest.List.SearchField!, "hunt");
        quest.Press(GamePageListTab.SearchButtonId);
        Assert.Equal(["banana", "cherry"], quest.RowTitles()); // "the hunt" and "a HUNT for two" in the notes

        Type(quest.List.SearchField!, "ALPHA");
        quest.Press(GamePageListTab.SearchButtonId);
        Assert.Equal(["Apple"], quest.RowTitles()); // the label

        quest.OpenJournal();
        quest.OpenPageList(); // a show searches again while the field holds text
        Assert.Equal(["Apple"], quest.RowTitles());

        quest.Press(GamePageListTab.ResetButtonId);
        Assert.Equal(string.Empty, quest.List.SearchField!.Text);
        Assert.Equal(["banana", "Apple", "cherry"], quest.RowTitles());
        Assert.Equal(3, quest.Book.Pages.Count); // retail's Reset runs on into Delete, which finds nothing selected
        Assert.Equal(-1, quest.List.List!.SelectedIndex);
    }

    [RequiresLocalDatsFact]
    public void Delete_removes_the_selected_page_numbers_the_rest_again_and_empties_the_last()
    {
        using var quest = ThreePages(Enter());
        var list = quest.List;
        quest.Press(GamePageListTab.DeleteButtonId); // nothing selected
        Assert.Equal(3, quest.Book.Pages.Count);

        list.List!.SetSelectedIndex(1, broadcast: true);
        quest.Press(GamePageListTab.DeleteButtonId);
        Assert.Equal(["banana", "cherry"], quest.Book.Pages.Select(static p => p.Title).ToArray());
        Assert.Equal([1, 2], quest.Book.Pages.Select(static p => p.PageNumber).ToArray());
        Assert.Equal(["banana", "cherry"], quest.RowTitles());
        Assert.Equal(["1", "2"], quest.RowColumn(GamePageListTab.RowNumberId));
        Assert.Equal(1, quest.Journal.CurrentPage); // DeletePage shows the first page

        list.List!.SetSelectedIndex(0, broadcast: true);
        quest.Press(GamePageListTab.DeleteButtonId);
        list.List!.SetSelectedIndex(0, broadcast: true);
        quest.Press(GamePageListTab.DeleteButtonId); // the only page: emptied, not removed
        var last = Assert.Single(quest.Book.Pages);
        Assert.Equal(string.Empty, last.Title);
        Assert.Equal([string.Empty], quest.RowTitles());

        quest.OpenJournal();
        Assert.Equal(string.Empty, quest.Journal.TitleField!.Text);
        Assert.Equal("~ 1 ~", quest.Journal.PageNumberText);
    }

    private static void PressRow(Quest quest, UiElement row, bool doubleClick = false)
    {
        var box = row.ScreenBox;
        var input = quest.Rig.Manager.Input;
        input.MouseMove((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        Assert.Same(quest.List.List, input.ElementLastOver); // the rows take no mouse: the press is the list's own
        Assert.True(input.MouseButton(UiMouseButton.Left, down: true, doubleClick));
        input.MouseButton(UiMouseButton.Left, down: false);
    }

    [RequiresLocalDatsFact]
    public void A_double_click_on_a_row_opens_its_page_in_the_journal_tab()
    {
        using var quest = ThreePages(Enter());
        quest.Press(GamePageListTab.TitleHeaderId); // Apple, banana, cherry
        quest.Rig.Frame();
        var row = quest.List.List!.GetItem(2)!; // cherry, page 3

        PressRow(quest, row); // selects it (message 4), then the list's MouseDown selects it again (0x43): the first click
        Assert.Equal(2, quest.List.List!.SelectedIndex);
        Assert.True(quest.List.Page.IsShown);
        PressRow(quest, row, doubleClick: true); // the second press of a double click (mouse action 10): only MouseDown reselects
        quest.Rig.Frame();

        Assert.Equal(GameJournalTab.PageId, quest.Panel.OpenPageId);
        Assert.True(quest.Journal.Page.IsShown);
        Assert.False(quest.List.Page.IsShown);
        Assert.Equal(3, quest.Journal.CurrentPage);
        Assert.Equal("cherry", quest.Journal.TitleField!.Text);
        Assert.Equal(UiStateIds.Open, quest.Panel.GetChildRecursive(GameJournalTab.TabId)!.State);
    }

    [RequiresLocalDatsFact]
    public void Two_quick_single_clicks_on_a_row_open_its_page_too()
    {
        using var quest = ThreePages(Enter());
        quest.Rig.Frame();
        var row = quest.List.List!.GetItem(1)!; // Apple, page 2

        PressRow(quest, row);
        PressRow(quest, row); // a single press reselects twice; the first of them is the click
        quest.Rig.Frame();

        Assert.True(quest.Journal.Page.IsShown);
        Assert.Equal(2, quest.Journal.CurrentPage);
    }

    [RequiresLocalDatsFact]
    public void Two_clicks_more_than_a_second_apart_are_not_a_double_click()
    {
        using var quest = ThreePages(Enter());
        quest.Rig.Frame();
        var row = quest.List.List!.GetItem(1)!;

        PressRow(quest, row);
        quest.Rig.Frame(1.2);
        PressRow(quest, row);
        quest.Rig.Frame();

        Assert.True(quest.List.Page.IsShown);
        Assert.Equal(1, quest.List.List!.SelectedIndex);
        quest.Rig.Frame(0.3);
        PressRow(quest, row); // within a second of the second click: now a double click
        quest.Rig.Frame();
        Assert.True(quest.Journal.Page.IsShown);
    }

    [RequiresLocalDatsFact]
    public void Retail_opens_the_page_on_a_second_click_however_late()
    {
        using var quest = ThreePages(Enter(glitches: UiRetailGlitches.JournalDoubleClick));
        quest.Rig.Frame();
        var row = quest.List.List!.GetItem(0)!; // banana, page 1

        PressRow(quest, row);
        quest.Rig.Frame(5);
        Assert.True(quest.List.Page.IsShown);
        PressRow(quest, row); // two reselects at the same moment: the second ends the double click the first began
        quest.Rig.Frame();

        Assert.True(quest.Journal.Page.IsShown);
        Assert.Equal(1, quest.Journal.CurrentPage);
    }
}

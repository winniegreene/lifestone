using Lifestone.Client.RetailUi.Panels;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The journal's file and rules (quest page slice e2, docs/retail-ui.md section 23.14.2): the text <c>gmJournalUI::SavePages</c> (11.6096 0x00497550) writes and <c>LoadPages</c> (0x00496DA0) reads, the
/// countdown text (<c>GetTimerText</c> 0x00495980), the page list's orders and search, the timer fields' numbers and the map location of a cell.
/// </summary>
public sealed class JournalFileTests
{
    private static JournalPage Page(int number, string title = "", string label = "", string notes = "", bool running = false, double stamp = 0) =>
        new() { PageNumber = number, Title = title, Label = label, Notes = notes, TimerRunning = running, TimerStamp = stamp };

    // ------------------------------------------------------------------ the file

    [Fact]
    public void A_page_is_written_as_SavePages_writes_it()
    {
        var page = new JournalPage
        {
            PageNumber = 1, Label = "Quest", Title = "Shreth hides", Notes = "two lines\nhere", Days = 1, Hours = 2, Minutes = 30,
            LocationSet = true, EastWest = -33.6, NorthSouth = 42.1, TimerRunning = true, TimerStamp = 1234.5,
        };

        Assert.Equal(
            "<NEWP>\r\n<LABE> Quest\r\n<TITL> Shreth hides\r\n<NOTE> two lines\there\r\n<DAYS> 1\r\n<HOUR> 2\r\n<MINU> 30\r\n<LOC?> TRUE\r\n<LOCX> -33.600000\r\n<LOCY> 42.100000\r\n<TIM?> TRUE\r\n<TIME> 1234.500000\r\n\r\n",
            JournalFile.Write([page]));
        Assert.Equal(
            "<NEWP>\r\n<LABE> \r\n<TITL> \r\n<NOTE> \r\n<DAYS> 0\r\n<HOUR> 0\r\n<MINU> 0\r\n<LOC?> FALSE\r\n<LOCX> 0.000000\r\n<LOCY> 0.000000\r\n<TIM?> FALSE\r\n<TIME> 0.000000\r\n\r\n",
            JournalFile.Write([new JournalPage()]));
        Assert.Equal(string.Empty, JournalFile.Write([]));
    }

    [Fact]
    public void Pages_written_then_read_come_back_numbered_in_order()
    {
        JournalPage[] pages =
        [
            new() { PageNumber = 1, Label = "a", Title = "First page", Notes = "line one\nline two\n\nline four", Days = 3, Hours = 23, Minutes = 59, LocationSet = true, EastWest = 12.5, NorthSouth = -7.5, TimerRunning = true, TimerStamp = 987_654_321.25 },
            new() { PageNumber = 2 },
            new() { PageNumber = 3, Title = "  spaced  ", Label = "x y", Days = 4_294_967_295 },
        ];

        var read = JournalFile.Parse(JournalFile.Write(pages));

        Assert.False(read.NoNewPage);
        Assert.Equal(0, read.UnreadableLines);
        Assert.Equal(3, read.Pages.Count);
        for (var i = 0; i < pages.Length; i++)
        {
            var (a, b) = (pages[i], read.Pages[i]);
            Assert.Equal(i + 1, b.PageNumber);
            Assert.Equal(a.Label, b.Label);
            Assert.Equal(a.Title, b.Title);
            Assert.Equal(a.Notes, b.Notes);
            Assert.Equal(a.Days, b.Days); // 4,294,967,295 goes out as "%d" -1 and comes back
            Assert.Equal(a.Hours, b.Hours);
            Assert.Equal(a.Minutes, b.Minutes);
            Assert.Equal(a.LocationSet, b.LocationSet);
            Assert.Equal(a.EastWest, b.EastWest, 6);
            Assert.Equal(a.NorthSouth, b.NorthSouth, 6);
            Assert.Equal(a.TimerRunning, b.TimerRunning);
            Assert.Equal(a.TimerStamp, b.TimerStamp, 6);
        }
    }

    [Fact]
    public void A_hand_written_retail_shaped_file_loads()
    {
        // LF-only lines, a tab before a value, leading blanks, a <PNUM> line, a tag retail does not know, blank lines and a missing tail on the second page.
        const string text = "\n<NEWP>\n<PNUM> 7\n<LABE> Hunt\n<TITL>\tTusker Guards\n   <NOTE> go north\tthen east\n<DAYS> 2\n<HOUR> 5x\n<MINU> -1\n<LOC?> TRUE\n<LOCX> 40.5\n<LOCY> -12.25\n<TIM?> TRUE\n"
            + "<TIME> 5000.000000\n<ZZZZ> what\n\n<NEWP>\r\n<TITL> second\r\n<LOC?> yes\r\n";

        var read = JournalFile.Parse(text);

        Assert.False(read.NoNewPage);
        Assert.Equal(1, read.UnreadableLines); // <ZZZZ>
        Assert.Equal(2, read.Pages.Count);
        var first = read.Pages[0];
        Assert.Equal(1, first.PageNumber); // <PNUM> is read and dropped
        Assert.Equal("Hunt", first.Label);
        Assert.Equal("Tusker Guards", first.Title); // the one character after the tag is the separator, whichever it is
        Assert.Equal("go north\nthen east", first.Notes);
        Assert.Equal(2u, first.Days);
        Assert.Equal(5u, first.Hours); // sscanf("%d") reads the leading digits
        Assert.Equal(uint.MaxValue, first.Minutes); // -1 into the unsigned field
        Assert.True(first.LocationSet);
        Assert.Equal(40.5, first.EastWest);
        Assert.Equal(-12.25, first.NorthSouth);
        Assert.True(first.TimerRunning);
        Assert.Equal(5000.0, first.TimerStamp);
        var second = read.Pages[1];
        Assert.Equal(2, second.PageNumber);
        Assert.Equal("second", second.Title);
        Assert.False(second.LocationSet); // anything but TRUE is false
        Assert.Equal(string.Empty, second.Label);
    }

    [Fact]
    public void A_file_that_does_not_start_with_a_new_page_loads_no_page()
    {
        var read = JournalFile.Parse("<TITL> orphan\n<NEWP>\n<TITL> never read\n");

        Assert.True(read.NoNewPage);
        Assert.Empty(read.Pages);
        Assert.Equal("Problem loading journal: Your journal file does not create a new page!", JournalFile.NoNewPageMessage);
        Assert.Empty(JournalFile.Parse(string.Empty).Pages);
        Assert.False(JournalFile.Parse(string.Empty).NoNewPage);
    }

    [Fact]
    public void A_value_that_does_not_read_keeps_the_field_and_counts_the_line()
    {
        var read = JournalFile.Parse("<NEWP>\n<DAYS> 4\n<DAYS> many\n<DAYS>\n<LOCX> 1.5\n<LOCX> east\n<TIM?>\n<LABE>\n<TITL> \n<HOUR> 99999999999\n");

        var page = Assert.Single(read.Pages);
        Assert.Equal(4u, page.Days);
        Assert.Equal(1.5, page.EastWest);
        Assert.False(page.TimerRunning);
        Assert.Equal(string.Empty, page.Label); // a text tag with nothing after it is empty
        Assert.Equal(string.Empty, page.Title);
        Assert.Equal(0u, page.Hours);
        Assert.Equal(5, read.UnreadableLines); // "many", the bare <DAYS>, "east", the bare <TIM?>, the number past 32 bits
    }

    [Fact]
    public void The_file_is_named_by_world_and_character()
    {
        Assert.Equal("Journal-Testworld-Journal Tester.txt", JournalFile.Name("Testworld", "Journal Tester"));
        Assert.Equal("Journal-a_b-c_d.txt", JournalFile.Name("a/b", "c:d"));
        Assert.False(JournalFile.HasNonAscii([Page(1, "plain")]));
        Assert.True(JournalFile.HasNonAscii([Page(1, "café")]));
    }

    // ------------------------------------------------------------------ the timer text

    [Fact]
    public void The_timer_text_is_None_Ready_or_the_time_left()
    {
        Assert.Equal("None", JournalRules.TimerText(running: false, stamp: 100, now: 0));
        Assert.Equal("None", JournalRules.TimerText(running: true, stamp: 0, now: 0));
        Assert.Equal("None", JournalRules.TimerText(running: true, stamp: -5, now: -10));
        Assert.Equal("Ready", JournalRules.TimerText(running: true, stamp: 100, now: 100));
        Assert.Equal("Ready", JournalRules.TimerText(running: true, stamp: 100, now: 99.2)); // 0.8 s left truncates to 0
        Assert.Equal("Ready", JournalRules.TimerText(running: true, stamp: 100, now: 500));
        Assert.Equal("1s", JournalRules.TimerText(running: true, stamp: 100, now: 98.5));
        Assert.Equal("1d 1h 1m 1s", JournalRules.TimerText(running: true, stamp: 90_061, now: 0));
        Assert.Equal("1mo 0s", JournalRules.TimerText(running: true, stamp: 2_592_000, now: 0));
        Assert.Equal(59, JournalRules.TimerKey(running: true, stamp: 60, now: 0.5));
        Assert.Equal(-1, JournalRules.TimerKey(running: false, stamp: 60, now: 0));
        Assert.Equal(0, JournalRules.TimerKey(running: true, stamp: 60, now: 61));
    }

    // ------------------------------------------------------------------ the orders and the search

    [Fact]
    public void Each_order_and_its_reverse_sort_the_pages()
    {
        var pages = new List<JournalPage>
        {
            Page(1, "banana", "Zeta"), Page(2, "Apple", "alpha", running: true, stamp: 500), Page(3, "cherry", "Beta"), Page(4, "apple", "gamma", running: true, stamp: 200),
        };

        string Order(JournalRules.SortBy by, bool reverse)
        {
            var copy = new List<JournalPage>(pages);
            JournalRules.Sort(copy, by, reverse);
            return string.Join(",", copy.Select(static p => p.PageNumber));
        }

        Assert.Equal("1,2,3,4", Order(JournalRules.SortBy.PageNumber, false));
        Assert.Equal("4,3,2,1", Order(JournalRules.SortBy.PageNumber, true));
        Assert.Equal("2,4,1,3", Order(JournalRules.SortBy.Title, false)); // "Apple" and "apple" are equal lower-cased and keep their order
        Assert.Equal("3,1,2,4", Order(JournalRules.SortBy.Title, true));
        Assert.Equal("2,3,4,1", Order(JournalRules.SortBy.Label, false)); // alpha, Beta, gamma, Zeta: lower-cased
        Assert.Equal("1,4,3,2", Order(JournalRules.SortBy.Label, true));
        Assert.Equal("4,2,1,3", Order(JournalRules.SortBy.Timer, false)); // the running timers first, soonest first, then the rest by number
        Assert.Equal("3,1,2,4", Order(JournalRules.SortBy.Timer, true));
    }

    [Fact]
    public void The_search_finds_the_text_in_the_label_title_or_notes_in_any_case()
    {
        var page = Page(1, "Tusker Guards", "Hunt", "Bring a HEALTH kit");

        Assert.True(JournalRules.Contains(page, string.Empty));
        Assert.True(JournalRules.Contains(page, "hunt"));
        Assert.True(JournalRules.Contains(page, "GUARD"));
        Assert.True(JournalRules.Contains(page, "health"));
        Assert.False(JournalRules.Contains(page, "mana"));
    }

    // ------------------------------------------------------------------ the timer fields

    [Fact]
    public void The_timer_fields_read_decimal_by_default_and_as_wcstoul_base_0_for_retail()
    {
        Assert.Equal(8u, JournalRules.ReadTimerField("08", retail: false));
        Assert.Equal(0u, JournalRules.ReadTimerField("08", retail: true)); // a leading zero is octal, and 8 is no octal digit
        Assert.Equal(7u, JournalRules.ReadTimerField("07", retail: true));
        Assert.Equal(0u, JournalRules.ReadTimerField("-1", retail: false));
        Assert.Equal(4_294_967_295u, JournalRules.ReadTimerField("-1", retail: true));
        Assert.Equal(5u, JournalRules.ReadTimerField(" 5", retail: false));
        Assert.Equal(5u, JournalRules.ReadTimerField(" 5", retail: true));
        Assert.Equal(0u, JournalRules.ReadTimerField(string.Empty, retail: false));
        Assert.Equal(0u, JournalRules.ReadTimerField("0x", retail: true));
        Assert.Equal(0x1Fu, JournalRules.ReadTimerField("0x1F", retail: true));
        Assert.Equal(12u, JournalRules.ReadTimerField("12d", retail: false));
    }

    [Fact]
    public void The_timer_end_adds_the_typed_time_to_the_clock()
    {
        Assert.Equal(100.0 + 86_400 + 7_200 + 180, JournalRules.TimerEnd(1, 2, 3, 100, retail: false));
        Assert.Equal(100.0 + 86_400 + 7_200 + 180, JournalRules.TimerEnd(1, 2, 3, 100, retail: true));
        Assert.Equal(100.0 - 86_400, JournalRules.TimerEnd(uint.MaxValue, 0, 0, 100, retail: true)); // 86,400 times 4,294,967,295 wraps to -86,400
        Assert.Equal(100 + (86_400.0 * uint.MaxValue), JournalRules.TimerEnd(uint.MaxValue, 0, 0, 100, retail: false));
    }

    // ------------------------------------------------------------------ the map location

    [Fact]
    public void An_outdoor_cell_gives_its_map_location_and_an_indoor_one_none()
    {
        // Landblock 0xA9B4, cell 0x0001: lcoord x = 0xA9 * 8 = 1352 and y = 0xB4 * 8 = 1440, so (1352 - 1024) * 0.1 + 0.5 and (1440 - 1024) * 0.1 + 0.5.
        Assert.True(JournalRules.TryGetMapLocation(0xA9B40001, out var eastWest, out var northSouth));
        Assert.Equal(33.3, eastWest, 9);
        Assert.Equal(42.1, northSouth, 9);
        Assert.Equal("42.1N, 33.3E", Lifestone.Client.Session.Contracts.MapCoordinateText.Format(eastWest, northSouth));

        // Cell 0x0040 is the block's last: column 7, row 7.
        Assert.True(JournalRules.TryGetMapLocation(0x00000040, out eastWest, out northSouth));
        Assert.Equal(((7 - 1024) * 0.1) + 0.5, eastWest, 9);
        Assert.Equal(((7 - 1024) * 0.1) + 0.5, northSouth, 9);

        Assert.False(JournalRules.TryGetMapLocation(0xA9B40100, out eastWest, out northSouth)); // a dungeon or building cell
        Assert.Equal(0, eastWest);
        Assert.Equal(0, northSouth);
        Assert.False(JournalRules.TryGetMapLocation(0, out _, out _));
    }
}

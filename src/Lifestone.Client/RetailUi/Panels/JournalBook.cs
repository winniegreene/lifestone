using System.Globalization;
using System.Text;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Data.World;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// One page of the journal (retail's <c>PageInfo</c>, built by <c>PageInfo::PageInfo</c> 11.6096 0x00494E50 and emptied by <c>PageInfo::Clear</c> 0x00494F70): the label, the title and the notes, the page
/// number, the timer (running, the time it ends on the game clock, and the days, hours and minutes typed), and the recorded map location (set, east-west and north-south). A new page is empty, numbered 0,
/// with no timer and no location.
/// </summary>
public sealed class JournalPage
{
    /// <summary>The label (<c>m_Label</c>).</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>The title (<c>m_Title</c>).</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The notes (<c>m_Notes</c>; a newline per line).</summary>
    public string Notes { get; set; } = string.Empty;

    /// <summary>The page's number, 1 for the first (<c>m_PageNumber</c>; 0 for a page not placed yet).</summary>
    public int PageNumber { get; set; }

    /// <summary>True while the timer counts (<c>m_TimerRunning</c>).</summary>
    public bool TimerRunning { get; set; }

    /// <summary>When the timer ends, on the journal's clock in seconds (<c>m_TimerStamp</c>; retail's <c>Timer::cur_time</c>, the server's time).</summary>
    public double TimerStamp { get; set; }

    /// <summary>The days typed (<c>m_Days</c>).</summary>
    public uint Days { get; set; }

    /// <summary>The hours typed (<c>m_Hours</c>).</summary>
    public uint Hours { get; set; }

    /// <summary>The minutes typed (<c>m_Minutes</c>).</summary>
    public uint Minutes { get; set; }

    /// <summary>True once Record found a map location (<c>m_LocationSet</c>).</summary>
    public bool LocationSet { get; set; }

    /// <summary>The recorded east-west map value, positive east (<c>m_xCoord</c>).</summary>
    public double EastWest { get; set; }

    /// <summary>The recorded north-south map value, positive north (<c>m_yCoord</c>).</summary>
    public double NorthSouth { get; set; }

    /// <summary>A copy of this page (retail copies pages by value: <c>PageInfo::PageInfo(const PageInfo&amp;)</c> 0x004951D0).</summary>
    public JournalPage Clone()
    {
        var copy = new JournalPage();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Takes every field of <paramref name="other"/> (<c>PageInfo::operator=</c>, 11.6096 0x00495300).</summary>
    public void CopyFrom(JournalPage other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Label = other.Label;
        Title = other.Title;
        Notes = other.Notes;
        PageNumber = other.PageNumber;
        TimerRunning = other.TimerRunning;
        TimerStamp = other.TimerStamp;
        Days = other.Days;
        Hours = other.Hours;
        Minutes = other.Minutes;
        LocationSet = other.LocationSet;
        EastWest = other.EastWest;
        NorthSouth = other.NorthSouth;
    }

    /// <summary>Empties the page, its number included (<c>PageInfo::Clear</c>, 11.6096 0x00494F70).</summary>
    public void Clear() => CopyFrom(Empty);

    private static readonly JournalPage Empty = new();
}

/// <summary>What <see cref="JournalFile.Parse"/> read.</summary>
/// <param name="Pages">The pages, numbered 1 up in file order.</param>
/// <param name="UnreadableLines">Lines whose tag Lifestone does not know or whose value does not read (retail skips them silently, and keeps the field as it was).</param>
/// <param name="NoNewPage">True when the file's first tag is not <c>&lt;NEWP&gt;</c>: retail stops there, reports the problem and loads nothing.</param>
public sealed record JournalParse(IReadOnlyList<JournalPage> Pages, int UnreadableLines, bool NoNewPage);

/// <summary>
/// The journal's file, retail's <c>Journal-&lt;world&gt;-&lt;character&gt;.txt</c> (<c>gmJournalUI::CreateJournalPath</c>, 11.6096 0x00496940: the preferences directory, then
/// <c>"%s%s-%s-%s.txt"</c> of the name "Journal", the world and the character). Written by <c>gmJournalUI::SavePages</c> (0x00497550) and read by <c>LoadPages</c> (0x00496DA0); the format below is theirs.
/// </summary>
/// <remarks>
/// <para><b>The format</b> (<c>SavePages</c>). Per page, in the pages' order, twelve lines and a blank one: <c>&lt;NEWP&gt;</c>; <c>&lt;LABE&gt; </c>, <c>&lt;TITL&gt; </c> and <c>&lt;NOTE&gt; </c> each with its text (the
/// notes' newlines written as tabs); <c>&lt;DAYS&gt;</c>, <c>&lt;HOUR&gt;</c> and <c>&lt;MINU&gt;</c> with <c>%d</c>; <c>&lt;LOC?&gt;</c> with TRUE or FALSE; <c>&lt;LOCX&gt;</c> and <c>&lt;LOCY&gt;</c> with <c>%f</c>;
/// <c>&lt;TIM?&gt;</c> with TRUE or FALSE; <c>&lt;TIME&gt;</c> with <c>%f</c> and a blank line. Each tag and its value are separated by one space. The file is opened in text mode (<c>fopen(.., "w")</c>; the client
/// never sets <c>_fmode</c>), so each line ends in CR LF; Lifestone writes CR LF too. The page number is not written: the pages are numbered by their order when read.</para>
/// <para><b>The reader</b> (<c>LoadPages</c>). Each line's first token (split at space, tab, CR or LF) is its tag, matched whole. The first tag must be <c>&lt;NEWP&gt;</c>, else retail reports "Problem
/// loading journal: Your journal file does not create a new page!" in the spew box (text type 26) and stops with no pages. <c>&lt;NEWP&gt;</c> starts a page numbered after the pages read; the others fill
/// the last page: a text tag takes the rest of the line after the one character that ended the tag (empty when none; the notes' tabs become newlines), a number tag its next token by <c>sscanf</c>
/// (<c>%d</c>, <c>%lf</c>; a token that does not read leaves the field as it was), a flag tag TRUE exactly for true and anything else for false. <c>&lt;PNUM&gt;</c> is read and dropped; any other tag is skipped.</para>
/// <para><b>Lifestone's differences.</b> A tag Lifestone does not know, a number that does not read and a tag with no value are counted as unreadable lines (one warning with the count; retail is silent, and
/// crashes on a number or flag tag with no value, which Lifestone skips). A number past 32 bits is unreadable (MSVC's <c>sscanf</c> overflow is not confirmed). Retail reads lines through a 2,100-byte
/// <c>fgets</c> buffer; Lifestone reads each line whole (only a hand-edited file, or the UTF-8 note below, has a longer one: the notes field holds 2,048 characters). The text goes through the host's store
/// as text, UTF-8 on the Godot host; retail converts with the system code page (<c>PStringBase&lt;unsigned short&gt;::to_spstring</c> with code page 0, '?' for what it lacks), so a journal in plain
/// ASCII is byte-identical and one with other characters is not (<c>TODO(quest-journal-codepage)</c>, logged once when such a page is saved).</para>
/// </remarks>
public static class JournalFile
{
    /// <summary>The name <c>CreateJournalPath</c> is given ("Journal").</summary>
    public const string Kind = "Journal";

    /// <summary>Retail's message when the first tag is not <c>&lt;NEWP&gt;</c> (<c>LoadPages</c>, reported with <c>gmJournalUI::ReportInScroll</c> 0x00496AE0 as text type 26).</summary>
    public const string NoNewPageMessage = "Problem loading journal: Your journal file does not create a new page!";

    private const string NewPageTag = "<NEWP>";

    /// <summary>The file's name: <c>Journal-&lt;world&gt;-&lt;character&gt;.txt</c>, a character a file name cannot hold replaced as the window layout's file does.</summary>
    public static string Name(string world, string character) =>
        string.Create(CultureInfo.InvariantCulture, $"{Kind}-{ScreenLayoutFile.FileNamePart(world)}-{ScreenLayoutFile.FileNamePart(character)}.txt");

    /// <summary>The file's text for <paramref name="pages"/>, as <c>SavePages</c> writes it (CR LF line ends).</summary>
    public static string Write(IReadOnlyList<JournalPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        var text = new StringBuilder(pages.Count * 160);
        foreach (var page in pages)
        {
            Line(text, NewPageTag);
            Line(text, "<LABE> " + page.Label);
            Line(text, "<TITL> " + page.Title);
            Line(text, "<NOTE> " + page.Notes.Replace('\n', '\t'));
            Line(text, "<DAYS> " + Decimal(page.Days));
            Line(text, "<HOUR> " + Decimal(page.Hours));
            Line(text, "<MINU> " + Decimal(page.Minutes));
            Line(text, "<LOC?> " + Flag(page.LocationSet));
            Line(text, "<LOCX> " + Fixed(page.EastWest));
            Line(text, "<LOCY> " + Fixed(page.NorthSouth));
            Line(text, "<TIM?> " + Flag(page.TimerRunning));
            Line(text, "<TIME> " + Fixed(page.TimerStamp));
            Line(text, string.Empty);
        }

        return text.ToString();
    }

    /// <summary>True when <paramref name="pages"/> hold a character outside ASCII (written as UTF-8, not retail's code page: <c>TODO(quest-journal-codepage)</c>).</summary>
    public static bool HasNonAscii(IReadOnlyList<JournalPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        foreach (var page in pages)
        {
            if (!Ascii.IsValid(page.Label) || !Ascii.IsValid(page.Title) || !Ascii.IsValid(page.Notes))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the file's text as <c>LoadPages</c> does (see the remarks).</summary>
    public static JournalParse Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var pages = new List<JournalPage>();
        var unreadable = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.AsSpan();
            if (!NextToken(line, 0, out var tagStart, out var tagEnd))
            {
                continue; // a blank line
            }

            var tag = line[tagStart..tagEnd];
            if (pages.Count == 0 && !tag.SequenceEqual(NewPageTag))
            {
                return new JournalParse([], unreadable, NoNewPage: true);
            }

            if (tag.SequenceEqual(NewPageTag))
            {
                pages.Add(new JournalPage { PageNumber = pages.Count + 1 });
                continue;
            }

            var page = pages[^1];
            var rest = tagEnd; // strtok's next call starts after the one character that ended the tag
            if (rest < line.Length)
            {
                rest++;
            }

            if (!ReadTag(page, tag, line, rest))
            {
                unreadable++;
            }
        }

        return new JournalParse(pages, unreadable, NoNewPage: false);
    }

    // One tag of the page; false when Lifestone counts the line as unreadable (an unknown tag, a value that does not read, a value missing).
    private static bool ReadTag(JournalPage page, ReadOnlySpan<char> tag, ReadOnlySpan<char> line, int rest)
    {
        switch (tag)
        {
            case "<PNUM>":
                return NextToken(line, rest, out var s, out var e) && TryScanInt(line[s..e], out _); // read and dropped
            case "<LABE>":
                page.Label = RestOfLine(line, rest);
                return true;
            case "<TITL>":
                page.Title = RestOfLine(line, rest);
                return true;
            case "<NOTE>":
                page.Notes = RestOfLine(line, rest).Replace('\t', '\n');
                return true;
            case "<DAYS>":
                return ScanUnsigned(line, rest, v => page.Days = v);
            case "<HOUR>":
                return ScanUnsigned(line, rest, v => page.Hours = v);
            case "<MINU>":
                return ScanUnsigned(line, rest, v => page.Minutes = v);
            case "<LOC?>":
                return ScanFlag(line, rest, v => page.LocationSet = v);
            case "<TIM?>":
                return ScanFlag(line, rest, v => page.TimerRunning = v);
            case "<LOCX>":
                return ScanDouble(line, rest, v => page.EastWest = v);
            case "<LOCY>":
                return ScanDouble(line, rest, v => page.NorthSouth = v);
            case "<TIME>":
                return ScanDouble(line, rest, v => page.TimerStamp = v);
            default:
                return false; // retail skips it
        }
    }

    // strtok(.., " \t\n\r"): the next token from start, or false at the line's end.
    private static bool NextToken(ReadOnlySpan<char> line, int start, out int tokenStart, out int tokenEnd)
    {
        var i = start;
        while (i < line.Length && IsTokenDelimiter(line[i]))
        {
            i++;
        }

        tokenStart = i;
        while (i < line.Length && !IsTokenDelimiter(line[i]))
        {
            i++;
        }

        tokenEnd = i;
        return tokenEnd > tokenStart;
    }

    private static bool IsTokenDelimiter(char c) => c is ' ' or '\t' or '\n' or '\r';

    // strtok(NULL, "\n\r"): skips leading CR and LF, then the text up to the next CR or LF (empty when nothing is left: PStringBase<char>::set of a null string).
    private static string RestOfLine(ReadOnlySpan<char> line, int start)
    {
        var i = start;
        while (i < line.Length && line[i] is '\n' or '\r')
        {
            i++;
        }

        var end = i;
        while (end < line.Length && line[end] is not ('\n' or '\r'))
        {
            end++;
        }

        return line[i..end].ToString();
    }

    private static bool ScanUnsigned(ReadOnlySpan<char> line, int rest, Action<uint> set)
    {
        if (!NextToken(line, rest, out var s, out var e) || !TryScanInt(line[s..e], out var value))
        {
            return false;
        }

        set(unchecked((uint)value)); // sscanf("%d") into the unsigned field
        return true;
    }

    private static bool ScanFlag(ReadOnlySpan<char> line, int rest, Action<bool> set)
    {
        if (!NextToken(line, rest, out var s, out var e))
        {
            return false; // retail's memcmp of a null token crashes
        }

        set(line[s..e].SequenceEqual("TRUE"));
        return true;
    }

    private static bool ScanDouble(ReadOnlySpan<char> line, int rest, Action<double> set)
    {
        if (!NextToken(line, rest, out var s, out var e) || !TryScanDouble(line[s..e], out var value))
        {
            return false;
        }

        set(value);
        return true;
    }

    // sscanf("%d"): an optional sign and the leading digits; false when no digit leads or the number is past 32 bits.
    private static bool TryScanInt(ReadOnlySpan<char> token, out int value)
    {
        value = 0;
        var i = 0;
        var negative = false;
        if (i < token.Length && token[i] is '+' or '-')
        {
            negative = token[i] == '-';
            i++;
        }

        var start = i;
        long magnitude = 0;
        while (i < token.Length && char.IsAsciiDigit(token[i]))
        {
            magnitude = (magnitude * 10) + (token[i] - '0');
            if (magnitude > 2_147_483_648L)
            {
                return false;
            }

            i++;
        }

        if (i == start)
        {
            return false;
        }

        var signed = negative ? -magnitude : magnitude;
        if (signed > int.MaxValue)
        {
            return false;
        }

        value = (int)signed;
        return true;
    }

    // sscanf("%lf"): the longest leading [sign]digits[.digits][e[sign]digits]; false when no digit leads.
    private static bool TryScanDouble(ReadOnlySpan<char> token, out double value)
    {
        value = 0;
        var i = 0;
        if (i < token.Length && token[i] is '+' or '-')
        {
            i++;
        }

        var digits = 0;
        while (i < token.Length && char.IsAsciiDigit(token[i]))
        {
            i++;
            digits++;
        }

        if (i < token.Length && token[i] == '.')
        {
            i++;
            while (i < token.Length && char.IsAsciiDigit(token[i]))
            {
                i++;
                digits++;
            }
        }

        if (digits == 0)
        {
            return false;
        }

        var end = i;
        if (i < token.Length && token[i] is 'e' or 'E')
        {
            var j = i + 1;
            if (j < token.Length && token[j] is '+' or '-')
            {
                j++;
            }

            var exponentStart = j;
            while (j < token.Length && char.IsAsciiDigit(token[j]))
            {
                j++;
            }

            if (j > exponentStart)
            {
                end = j;
            }
        }

        return double.TryParse(token[..end], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    private static void Line(StringBuilder text, string line) => text.Append(line).Append("\r\n");

    private static string Decimal(uint value) => unchecked((int)value).ToString(CultureInfo.InvariantCulture); // "%d" of the unsigned field

    private static string Fixed(double value) => value.ToString("F6", CultureInfo.InvariantCulture); // "%f"

    private static string Flag(bool value) => value ? "TRUE" : "FALSE";
}

/// <summary>
/// The rules both journal tabs share: the timer's text (<c>GetTimerText</c>, 11.6096 0x00495980), the sort orders (<c>PageInfoSort*</c>), the search (<c>gmPageListUI::PageContainsString</c>
/// 0x00493E40), the timer fields' numbers and the player's map location (<c>CPlayerSystem::InqPlayerCoords</c> 0x00560E00).
/// </summary>
public static class JournalRules
{
    /// <summary>The page list's sort criteria (retail's <c>JournalSortCriteria</c>, <c>gmPageListUI::m_SortCriteria</c>).</summary>
    public enum SortBy
    {
        /// <summary>0: the page number (the "#" header; the default).</summary>
        PageNumber = 0,

        /// <summary>1: the title.</summary>
        Title = 1,

        /// <summary>2: the label.</summary>
        Label = 2,

        /// <summary>3: the timer.</summary>
        Timer = 3,
    }

    /// <summary>The change key of <see cref="TimerText"/> for an unset text (nothing shown yet).</summary>
    public const long NoKey = long.MinValue;

    /// <summary>
    /// <c>GetTimerText</c> (11.6096 0x00495980): "None" when the timer is not running or its stamp is not after 0; else the whole seconds left (the difference truncated toward zero, as retail's
    /// conversion through an unsigned 64-bit and a signed 32-bit integer does): "Ready" at 0 or less, else <c>ClientUISystem::DeltaTimeToString</c> (<see cref="ExamineCreatureLines.DeltaTimeText"/>).
    /// Seconds past 2^31 are capped (retail's 32-bit narrowing wraps them; only a hand-edited stamp reaches it).
    /// </summary>
    public static string TimerText(bool running, double stamp, double now) => TextOfKey(TimerKey(running, stamp, now));

    /// <summary>
    /// What <see cref="TimerText"/> would show, as a number (-1 "None", 0 "Ready", the seconds left): the tabs rebuild the text only when it changes, so a frame that checks the countdown allocates nothing.
    /// </summary>
    public static long TimerKey(bool running, double stamp, double now)
    {
        if (!running || !(stamp > 0.0))
        {
            return -1;
        }

        var left = Math.Truncate(stamp - now);
        return !(left > 0) ? 0 : left >= int.MaxValue ? int.MaxValue : (long)left;
    }

    /// <summary>The text of a <see cref="TimerKey"/>.</summary>
    public static string TextOfKey(long key) => key switch
    {
        < 0 => "None",
        0 => "Ready",
        _ => ExamineCreatureLines.DeltaTimeText((int)key),
    };

    /// <summary>
    /// The "less than" of the page list's order <paramref name="by"/> (<paramref name="reverse"/> for the second click on a header): <c>PageInfoSortPageNumber</c> (11.6096 0x00494CC0) and
    /// <c>PageInfoReverseSortPageNumber</c> (11.4186 0x00494A60; no 11.6096 entry in the symbol table), <c>PageInfoSortTitle</c> (0x00495DD0) and <c>PageInfoReverseSortTitle</c> (0x00496010),
    /// <c>PageInfoSortLabel</c> and <c>PageInfoReverseSortLabel</c> (folded in 11.6096 with the contracts' name sorts, 0x00495EF0 and 0x00496130), <c>PageInfoSortTimer</c> (0x00494CE0) and
    /// <c>PageInfoReverseSortTimer</c> (0x00494D60). A text compares lower-cased, code unit by code unit (<c>_wcslwr</c> under the English locale <c>gmClient::Init</c> sets, 0x004049A0, then <c>wcscmp</c>);
    /// the timer order puts the running timers first, soonest first, then the others by page number (reversed, the other way round).
    /// </summary>
    public static bool Less(SortBy by, bool reverse, JournalPage a, JournalPage b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        switch (by)
        {
            case SortBy.Title:
                return reverse ? CompareText(a.Title, b.Title) > 0 : CompareText(a.Title, b.Title) < 0;
            case SortBy.Label:
                return reverse ? CompareText(a.Label, b.Label) > 0 : CompareText(a.Label, b.Label) < 0;
            case SortBy.Timer:
                if (a.TimerRunning != b.TimerRunning)
                {
                    return reverse ? b.TimerRunning : a.TimerRunning;
                }

                return a.TimerRunning
                    ? reverse ? a.TimerStamp > b.TimerStamp : a.TimerStamp < b.TimerStamp
                    : reverse ? a.PageNumber > b.PageNumber : a.PageNumber < b.PageNumber;
            default:
                return reverse ? a.PageNumber > b.PageNumber : a.PageNumber < b.PageNumber;
        }
    }

    /// <summary>
    /// Sorts <paramref name="pages"/> by <see cref="Less"/>: an insertion sort, which is what retail's STLport <c>sort</c> does for 16 elements or fewer (<c>__final_insertion_sort</c>), so equal pages keep
    /// their order. Past 16, STLport's introsort may order equal pages differently; Lifestone keeps them in order.
    /// </summary>
    public static void Sort(List<JournalPage> pages, SortBy by, bool reverse)
    {
        ArgumentNullException.ThrowIfNull(pages);
        for (var i = 1; i < pages.Count; i++)
        {
            var page = pages[i];
            var j = i;
            while (j > 0 && Less(by, reverse, page, pages[j - 1]))
            {
                pages[j] = pages[j - 1];
                j--;
            }

            pages[j] = page;
        }
    }

    /// <summary><c>gmPageListUI::PageContainsString</c> (11.6096 0x00493E40): an empty search matches every page; else the lower-cased search is found in the label, the title or the notes.</summary>
    public static bool Contains(JournalPage page, string search)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(search);
        if (search.Length == 0)
        {
            return true;
        }

        var lower = search.ToLowerInvariant();
        return page.Label.ToLowerInvariant().Contains(lower, StringComparison.Ordinal)
            || page.Title.ToLowerInvariant().Contains(lower, StringComparison.Ordinal)
            || page.Notes.ToLowerInvariant().Contains(lower, StringComparison.Ordinal);
    }

    /// <summary>
    /// A timer field's number. Retail (<c>gmJournalUI::ResetTimer</c> 0x00495430 and <c>SaveThisPage</c> 0x00495640) reads it with <c>wcstoul(text, 0, 0)</c>, base 0: a leading 0 makes it octal, so "08"
    /// and "09" read as 0, and a minus sign negates it as unsigned, so "-1" reads as 4,294,967,295 (<paramref name="retail"/>, <c>--retail-journal-timer-fields</c>). Lifestone's default reads the leading
    /// decimal digits after any blanks, with no sign (none is 0; past 32 bits the most).
    /// </summary>
    public static uint ReadTimerField(string text, bool retail)
    {
        ArgumentNullException.ThrowIfNull(text);
        return retail ? WcsToULongBase0(text) : LeadingDecimal(text);
    }

    /// <summary>
    /// The timer's end: <c>ResetTimer</c> adds the seconds of the days, minutes and hours to the clock. Retail multiplies in 32-bit integers (<paramref name="retail"/>: a product past 2^31 wraps, so "-1" days
    /// ends the timer a day ago); Lifestone multiplies in doubles.
    /// </summary>
    public static double TimerEnd(uint days, uint hours, uint minutes, double now, bool retail) => retail
        ? unchecked((int)(86_400u * days)) + (double)unchecked((int)(60u * minutes)) + unchecked((int)(3_600u * hours)) + now
        : (86_400.0 * days) + (60.0 * minutes) + (3_600.0 * hours) + now;

    /// <summary>
    /// <c>CPlayerSystem::InqPlayerCoords</c> (11.6096 0x00560E00): the map location of the player's cell. Retail asks <c>CPhysicsObj::get_landscape_coord</c> (0x00511850), which is
    /// <c>LandDefs::gid_to_lcoord</c> (0x00497D70; <see cref="LandDefs.TryGetLandCoord"/>) of the body's cell: an outdoor cell gives its global cell column and row, and each is turned into
    /// <c>(lcoord - 1024) * 0.1 + 0.5</c> (east and north positive; the half is retail's). False, with both 0, indoors, in an invalid cell or with no player.
    /// </summary>
    public static bool TryGetMapLocation(uint cellId, out double eastWest, out double northSouth)
    {
        eastWest = 0;
        northSouth = 0;
        if (!LandDefs.TryGetLandCoord(cellId, out var x, out var y))
        {
            return false;
        }

        eastWest = ((x - 1024) * 0.1) + 0.5;
        northSouth = ((y - 1024) * 0.1) + 0.5;
        return true;
    }

    private static int CompareText(string a, string b) => string.CompareOrdinal(a.ToLowerInvariant(), b.ToLowerInvariant());

    private static uint LeadingDecimal(string text)
    {
        var i = 0;
        while (i < text.Length && IsBlank(text[i]))
        {
            i++;
        }

        ulong value = 0;
        for (; i < text.Length && char.IsAsciiDigit(text[i]); i++)
        {
            value = Math.Min((value * 10) + (ulong)(text[i] - '0'), uint.MaxValue);
        }

        return (uint)value;
    }

    // wcstoul(text, NULL, 0) of the MSVC runtime: blanks, a sign, then base 16 after 0x, base 8 after a 0, else base 10; the digits of that base; past 32 bits ULONG_MAX; a minus negates the result.
    private static uint WcsToULongBase0(string text)
    {
        var i = 0;
        while (i < text.Length && IsBlank(text[i]))
        {
            i++;
        }

        var negative = false;
        if (i < text.Length && text[i] is '+' or '-')
        {
            negative = text[i] == '-';
            i++;
        }

        var radix = 10;
        if (i < text.Length && text[i] == '0')
        {
            if (i + 1 < text.Length && text[i + 1] is 'x' or 'X')
            {
                radix = 16;
                i += 2;
            }
            else
            {
                radix = 8;
            }
        }

        ulong value = 0;
        var overflow = false;
        for (; i < text.Length; i++)
        {
            var digit = DigitOf(text[i]);
            if (digit < 0 || digit >= radix)
            {
                break;
            }

            value = (value * (ulong)radix) + (ulong)digit;
            if (value > uint.MaxValue)
            {
                overflow = true;
                value = uint.MaxValue;
            }
        }

        if (overflow)
        {
            return uint.MaxValue;
        }

        return negative ? unchecked((uint)(0 - (uint)value)) : (uint)value;
    }

    private static int DigitOf(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'z' => c - 'a' + 10,
        >= 'A' and <= 'Z' => c - 'A' + 10,
        _ => -1,
    };

    private static bool IsBlank(char c) => c is ' ' or '\t' or '\n' or '\r' or '\v' or '\f';
}

/// <summary>
/// The journal's pages, shared by the Journal and Page List tabs (retail's global vector <c>g_JournalPages</c>), and their file through the host's store (<see cref="UiServices.ScreenLayouts"/>, the store the
/// window layout uses, so a run with isolated user data keeps its own). A host with no store keeps the pages for the session only and says so once (<c>TODO(quest-journal-store)</c>).
/// </summary>
public sealed class JournalBook
{
    private readonly UiElementManager _manager;
    private readonly Func<double> _clock;

    /// <summary>The book of the shell <paramref name="manager"/> runs, its timers on <paramref name="clock"/> (retail's <c>Timer::cur_time</c>, in seconds).</summary>
    public JournalBook(UiElementManager manager, Func<double> clock)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(clock);
        _manager = manager;
        _clock = clock;
    }

    /// <summary>The pages in the journal's order (by page number once the Journal tab has shown).</summary>
    public List<JournalPage> Pages { get; } = [];

    /// <summary>The journal clock now (retail's <c>Timer::cur_time</c>).</summary>
    public double Now => _clock();

    /// <summary>The file the pages were read from and are written to, once known (<see cref="Load"/>).</summary>
    public string? FileName { get; private set; }

    /// <summary>How many times the pages were written to the store.</summary>
    public int Saves { get; private set; }

    /// <summary>What the last <see cref="Load"/> read, or null before any (or with no store, or a missing file).</summary>
    public JournalParse? LastLoad { get; private set; }

    /// <summary>Where retail's <c>ReportInScroll</c> lines go (the spew box, text type 26); null logs them only.</summary>
    public Action<string>? Report { get; set; }

    /// <summary>
    /// <c>gmJournalUI::LoadPages</c> (11.6096 0x00496DA0) of <paramref name="fileName"/>: a file that is there replaces the pages (none when its first tag is not a new page: the problem is reported); a
    /// missing file leaves them (an INFO line). Unreadable lines give one WARNING with their count, and the readable pages are kept.
    /// </summary>
    public void Load(string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        FileName = fileName;
        var log = _manager.Services.Log;
        var store = _manager.Services.ScreenLayouts;
        if (store is null)
        {
            _manager.LogOnce("journal:store", LogSeverity.Warning, "TODO(quest-journal-store): the host gave the shell no store; the journal's pages last for the session only");
            return;
        }

        string? text;
        try
        {
            text = store.Read(fileName);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) // the host's file I/O fails as a warning, never a crash of the shell
        {
            log.Warn(UiElementManager.Category, $"the journal {fileName} could not be read, so it starts empty: {ex.Message}");
            return;
        }

        if (text is null)
        {
            log.Info(UiElementManager.Category, $"no journal {fileName}: the journal starts empty");
            return;
        }

        var parsed = JournalFile.Parse(text);
        LastLoad = parsed;
        Pages.Clear();
        if (parsed.NoNewPage)
        {
            log.Warn(UiElementManager.Category, $"the journal {fileName} does not start with a new page, so no page was read (retail's LoadPages stops there)");
            ReportLine(JournalFile.NoNewPageMessage);
            return;
        }

        Pages.AddRange(parsed.Pages);
        if (parsed.UnreadableLines > 0)
        {
            log.Warn(UiElementManager.Category, $"the journal {fileName} has {parsed.UnreadableLines} unreadable line(s); its {Pages.Count} page(s) were read and those lines skipped");
        }
        else
        {
            log.Info(UiElementManager.Category, $"the journal {fileName} was read: {Pages.Count} page(s)");
        }
    }

    /// <summary><c>gmJournalUI::SavePages</c> (11.6096 0x00497550): writes the pages to the file <see cref="Load"/> named. False, with nothing written, before a load, with no store, or when the store failed (logged).</summary>
    public bool Save()
    {
        if (FileName is not { } fileName || _manager.Services.ScreenLayouts is not { } store)
        {
            return false;
        }

        if (JournalFile.HasNonAscii(Pages))
        {
            _manager.LogOnce("journal:codepage", LogSeverity.Warning, "TODO(quest-journal-codepage): a journal page holds characters outside ASCII; they are written as UTF-8, where retail writes the system code page");
        }

        try
        {
            store.Write(fileName, JournalFile.Write(Pages));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) // the host's file I/O fails as a warning, never a crash of the shell
        {
            _manager.Services.Log.Warn(UiElementManager.Category, $"the journal could not be saved to {fileName}: {ex.Message}");
            return false;
        }

        Saves++;
        _manager.Services.Log.Info(UiElementManager.Category, $"the journal was saved to {fileName}: {Pages.Count} page(s)");
        return true;
    }

    /// <summary><c>gmJournalUI::ReportInScroll</c> (11.6096 0x00496AE0): a line in the spew box (text type 26), logged too.</summary>
    public void ReportLine(string text)
    {
        _manager.Services.Log.Info(UiElementManager.Category, "journal: " + text);
        Report?.Invoke(text);
    }
}

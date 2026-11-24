using System.Globalization;
using System.Text;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Quests;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The texts and orders of the quest page's Contracts tab (<see cref="GameContractsTab"/>, <c>gmContractsUI</c>; docs/retail-ui.md section 23.14.1), each re-expressed from the retail function it names
/// (11.6096 addresses). The words are retail's literals (the client writes them, no string table); the times are <see cref="ExamineCreatureLines.DeltaTimeText"/>
/// (<c>ClientUISystem::DeltaTimeToString</c>, 0x00566BB0). The <c>now</c> arguments are session-clock seconds, the clock the trackers' arrivals are stamped with.
/// </summary>
public static class ContractLines
{
    /// <summary>The text a location the client cannot place on the map shows (<c>gmContractsUI::UpdateButtons</c>, 0x004994E0).</summary>
    public const string Indoors = "Indoors";

    /// <summary>The timed text of a contract with no timer quest flag.</summary>
    public const string NotTimed = "None";

    /// <summary>The timed text of a contract whose timer ran out.</summary>
    public const string TimerFinished = "Finished";

    /// <summary>
    /// <c>gmContractsUI::FillProgressString</c> (0x004990C0): stage 1 "Available"; 2 "In Progress"; 3 with no repeat time to come (the tracker's repeat time 0 or less) "Done" when the contract has no
    /// repeat quest flag, else "Available", and with one to come "Available" once it has run out, else "Done (" + the time left + " to Repeat)"; 4 and up "In Progress" when the contract has no progress
    /// text, else the progress text printed with the counter (the stage less 4, <see cref="FormatProgress"/>). Any other stage (0) writes nothing: the text is left empty. A contract the table lacks
    /// (null) reads as one with no repeat flag and no progress text (retail dereferences it; see <see cref="GameContractsTab"/>).
    /// </summary>
    public static string Status(ContractTracker tracker, ContractData? contract, double now)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        switch (tracker.Stage)
        {
            case ContractTracker.StageAvailable:
                return "Available";
            case ContractTracker.StageInProgress:
                return "In Progress";
            case ContractTracker.StageDoneOrPendingRepeat:
                if (tracker.TimeWhenRepeats <= 0.0)
                {
                    return string.IsNullOrEmpty(contract?.QuestflagRepeatTime) ? "Done" : "Available";
                }

                var left = tracker.RepeatLeft(now);
                return left <= 0.0 ? "Available" : "Done (" + ExamineCreatureLines.DeltaTimeText(WholeSeconds(left)) + " to Repeat)";
            case >= ContractTracker.StageProgressCounter:
                return string.IsNullOrEmpty(contract?.DescriptionProgress) ? "In Progress" : FormatProgress(contract.DescriptionProgress, unchecked((int)(tracker.Stage - ContractTracker.StageProgressCounter)));
            default:
                return string.Empty;
        }
    }

    /// <summary>
    /// What <see cref="Status"/> shows changes only when this key does (the whole seconds of a repeat counting down, else a constant), so a refresh writes a row's status only on a change and
    /// allocates nothing otherwise.
    /// </summary>
    public static long StatusKey(ContractTracker tracker, double now)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        if (tracker.Stage != ContractTracker.StageDoneOrPendingRepeat || tracker.TimeWhenRepeats <= 0.0)
        {
            return long.MinValue;
        }

        var left = tracker.RepeatLeft(now);
        return left <= 0.0 ? -1 : WholeSeconds(left);
    }

    /// <summary>
    /// The timed text (<c>UpdateButtons</c>): "None" when the contract has no timer quest flag; else the time left on the timer (<see cref="ContractTracker.DoneLeft"/>) while above 0, then "Finished".
    /// </summary>
    public static string Timed(ContractTracker tracker, ContractData contract, double now)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        ArgumentNullException.ThrowIfNull(contract);
        if (contract.QuestflagTimer.Length == 0)
        {
            return NotTimed;
        }

        var left = tracker.DoneLeft(now);
        return left > 0.0 ? ExamineCreatureLines.DeltaTimeText(WholeSeconds(left)) : TimerFinished;
    }

    /// <summary>What <see cref="Timed"/> shows changes only when this key does.</summary>
    public static long TimedKey(ContractTracker tracker, ContractData contract, double now)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        ArgumentNullException.ThrowIfNull(contract);
        if (contract.QuestflagTimer.Length == 0)
        {
            return long.MinValue;
        }

        var left = tracker.DoneLeft(now);
        return left > 0.0 ? WholeSeconds(left) : -1;
    }

    /// <summary>
    /// The contact <c>UpdateButtons</c> names: the giver (<c>_name_npc_start</c> and its place) when the contract names no hand-in, or when the stage is neither In Progress (2) nor a counter (4 and up)
    /// and the contract names a giver; else the hand-in (<c>_name_npc_end</c> and its place).
    /// </summary>
    public static (string Name, ContractLocation Location) Contact(ContractData contract, uint stage)
    {
        ArgumentNullException.ThrowIfNull(contract);
        var giver = contract.NameNpcEnd.Length == 0
            || (stage != ContractTracker.StageInProgress && stage < ContractTracker.StageProgressCounter && contract.NameNpcStart.Length != 0);
        return giver ? (contract.NameNpcStart, contract.LocationNpcStart) : (contract.NameNpcEnd, contract.LocationNpcEnd);
    }

    /// <summary>
    /// A location's text (<c>UpdateButtons</c>): null for cell 0 (retail leaves the text as it was); "Indoors" when <c>LandDefs::gid_to_lcoord</c> (11.6096 0x00497D70) cannot place the cell outdoors;
    /// else <see cref="MapCoordinateText"/> of the outdoor cell's map point, east-west <c>(x - 1024) * 0.1 + 0.5</c> and north-south <c>(y - 1024) * 0.1 + 0.5</c>, the cell's land coordinates
    /// (the frame inside the cell is not read).
    /// </summary>
    public static string? LocationText(in ContractLocation location)
    {
        if (location.ObjCellId == 0)
        {
            return null;
        }

        if (!TryLandCoordinates(location.ObjCellId, out var x, out var y))
        {
            return Indoors;
        }

        var eastWest = ((x - 1024) * 0.1) + 0.5;
        var northSouth = ((y - 1024) * 0.1) + 0.5;
        return MapCoordinateText.Format(eastWest, northSouth);
    }

    /// <summary>
    /// <c>LandDefs::gid_to_lcoord</c> (11.6096 0x00497D70) over <c>LandDefs::inbound_valid_cellid</c> (0x00497C80): an outdoor cell (low word 1 to 0x40) of a landblock inside the 255 by 255 grid gives
    /// its land cell coordinates, the landblock's times 8 plus the cell's column (x) and row (y), each below 2040; an indoor cell (0x100 and up), cell 0 or a cell outside the grid gives false.
    /// </summary>
    public static bool TryLandCoordinates(uint cellId, out int x, out int y)
    {
        x = 0;
        y = 0;
        var low = cellId & 0xFFFF;
        var valid = (low is >= 1 and <= 0x40 or >= 0x100 and <= 0xFFFD or 0xFFFF) && ((cellId >> 21) & 0x7F8) < 2040 && ((cellId >> 13) & 0x7F8) < 2040;
        if (!valid || low >= 0x100)
        {
            return false;
        }

        x = (int)((cellId >> 21) & 0x7F8) + (int)((low - 1) >> 3);
        y = (int)(8 * ((cellId >> 16) & 0xFF)) + (int)((low - 1) & 7);
        return x >= 0 && y >= 0 && x < 2040 && y < 2040;
    }

    /// <summary>
    /// <c>FillProgressString</c>'s printf of the progress text with the counter, re-expressed safely: <c>%d</c> and <c>%i</c> take the counter, <c>%u</c> the counter as unsigned, <c>%%</c> is a percent sign.
    /// Every progress text of the dat holds one <c>%d</c> and nothing else (<c>ContractTableTests</c>); another conversion is not guessed: it is written as it stands and logged by the caller
    /// (<see cref="IsPlainCounterFormat"/>, <c>TODO(quest-progress-format)</c>).
    /// </summary>
    public static string FormatProgress(string format, int counter)
    {
        ArgumentNullException.ThrowIfNull(format);
        var text = new StringBuilder(format.Length + 8);
        for (var i = 0; i < format.Length; i++)
        {
            var c = format[i];
            if (c != '%' || i + 1 >= format.Length)
            {
                text.Append(c);
                continue;
            }

            var next = format[i + 1];
            switch (next)
            {
                case 'd' or 'i':
                    text.Append(counter.ToString(CultureInfo.InvariantCulture));
                    i++;
                    break;
                case 'u':
                    text.Append(unchecked((uint)counter).ToString(CultureInfo.InvariantCulture));
                    i++;
                    break;
                case '%':
                    text.Append('%');
                    i++;
                    break;
                default:
                    text.Append(c);
                    break;
            }
        }

        return text.ToString();
    }

    /// <summary>True when <paramref name="format"/> uses no conversion but <c>%d</c>, <c>%i</c>, <c>%u</c> and <c>%%</c> (what <see cref="FormatProgress"/> prints exactly).</summary>
    public static bool IsPlainCounterFormat(string format)
    {
        ArgumentNullException.ThrowIfNull(format);
        for (var i = 0; i < format.Length; i++)
        {
            if (format[i] != '%')
            {
                continue;
            }

            if (i + 1 >= format.Length || format[i + 1] is not ('d' or 'i' or 'u' or '%'))
            {
                return false;
            }

            i++;
        }

        return true;
    }

    /// <summary>
    /// The lower-cased compare of the sorts (<c>ContractInfoSortName</c>, 11.6096 0x00495EF0, and the status sort): both strings lower-cased (<c>_wcslwr</c>, which in the C locale maps A to Z only),
    /// then compared code unit by code unit (<c>wcscmp</c>). Allocation-free.
    /// </summary>
    public static int CompareLowered(string a, string b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var n = Math.Min(a.Length, b.Length);
        for (var i = 0; i < n; i++)
        {
            var x = Lower(a[i]);
            var y = Lower(b[i]);
            if (x != y)
            {
                return x < y ? -1 : 1;
            }
        }

        return a.Length.CompareTo(b.Length);
    }

    /// <summary>
    /// <c>ContractInfoSortStatus</c> (11.6096 0x00498A80) and <c>ContractInfoReverseSortStatus</c>: two rows that are both "done" (stage 3) with an arrival stamped compare by the time left to repeat
    /// (less first; reversed: more first); otherwise by the lower-cased status (<see cref="CompareLowered"/>), equal statuses by the name sort of the same direction.
    /// </summary>
    public static bool StatusLess(ContractTracker a, string aStatus, string aName, ContractTracker b, string bStatus, string bName, double now, bool reverse)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (Done(a) && Done(b))
        {
            var left = a.RepeatLeft(now);
            var right = b.RepeatLeft(now);
            return reverse ? right < left : right > left;
        }

        var c = CompareLowered(aStatus, bStatus);
        return c == 0 ? NameLess(aName, bName, reverse) : reverse ? c > 0 : c < 0;
    }

    /// <summary><c>ContractInfoSortName</c> (11.6096 0x00495EF0) and <c>ContractInfoReverseSortName</c> (0x00496130): the lower-cased names, less first (reversed: more first).</summary>
    public static bool NameLess(string a, string b, bool reverse)
    {
        var c = CompareLowered(a, b);
        return reverse ? c > 0 : c < 0;
    }

    private static bool Done(ContractTracker t) => t.Stage == ContractTracker.StageDoneOrPendingRepeat && t.ArrivedAt > 0.0;

    private static char Lower(char c) => c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;

    /// <summary>Retail's <c>(int)(unsigned __int64)left</c> of a positive time: the whole seconds, truncated.</summary>
    private static int WholeSeconds(double left) => unchecked((int)(ulong)left);
}

using Lifestone.Client.Session.Autopilot.Commands;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>
/// What a new <see cref="OrderDesk"/> takes over (M7 slice S4, docs/instructions.md section 16): the orders it follows again, the ids it has answered and the sequences it goes on from. A fresh process's desk is handed the order
/// book's desk entries (<see cref="FromEntries"/>); a desk reopened after a fault is handed its closed predecessor's (<see cref="OrderDesk.Handover"/>), so <c>(boot, seq)</c> stays unique and no inbox file is judged twice.
/// Either way the new desk posts every handed-over order's current report once, on its first frame.
/// </summary>
/// <remarks>
/// The orders are the runner's live <see cref="CommandEntry"/> objects: a reopen is the same process, and the book's entries are the runner's own after its load, so nothing is rebuilt from text. Each lone entry and each group
/// is followed under a <see cref="SteerOrder"/>: the closed desk's own, or, from the book, a synthetic one (<see cref="ResumedWhy"/>) whose id, kind and writer are the entry's.
/// </remarks>
public sealed class DeskHandover
{
    /// <summary>The <c>why</c> of a synthetic order made from the book: the desk's report of it names the entry's own state, and the order itself is never judged.</summary>
    public const string ResumedWhy = "resumed";

    /// <summary>The source of the entries the desk submitted (<see cref="OrderDesk"/>: <c>command</c>, <c>trip</c>, <c>run_quest</c>, <c>queue_edit</c> and <c>instruct</c> submit as it); only those are its to follow.</summary>
    private const string DeskSource = "desk";

    private static readonly IReadOnlySet<string> NoIds = new HashSet<string>(StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, string> NoItems = new Dictionary<string, string>(StringComparer.Ordinal);

    private DeskHandover(
        string from,
        IReadOnlyList<(SteerOrder Order, CommandEntry Entry)> commands,
        IReadOnlyList<HandedGroup> groups,
        IReadOnlyList<SteerOrder> running,
        IReadOnlyList<SteerOrder> lost,
        IReadOnlySet<string> answered,
        IReadOnlyDictionary<string, string> itemIds,
        long eventsSeq,
        long pictureSeq,
        int bookNotesSeen,
        int linesSeen = 0,
        SteerSec? sec = null,
        IReadOnlySet<string>? standing = null,
        SteerRunTally? run = null,
        StatsRecord? stats = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(eventsSeq);
        ArgumentOutOfRangeException.ThrowIfNegative(pictureSeq);
        ArgumentOutOfRangeException.ThrowIfNegative(bookNotesSeen);
        ArgumentOutOfRangeException.ThrowIfNegative(linesSeen);
        (From, Commands, Groups, Running, Lost, Answered, ItemIds, EventsSeq, PictureSeq, BookNotesSeen) = (from, commands, groups, running, lost, answered, itemIds, eventsSeq, pictureSeq, bookNotesSeen);
        (LinesSeen, Sec, Standing, Run, Stats) = (linesSeen, sec, standing ?? NoIds, run, stats);
    }

    /// <summary>Nothing to take over: a desk with no book and no predecessor.</summary>
    public static DeskHandover Empty { get; } = new("nothing", [], [], [], [], NoIds, NoItems, 0, 0, 0);

    /// <summary>Ids already answered (the reopen spool's <c>seen</c>): from the book, its lone ids and its groups' (envelope) ids; from a closed desk, every id it answered.</summary>
    public IReadOnlySet<string> Answered { get; }

    /// <summary>The event stream's last <c>seq</c>: the next desk's events go on from it.</summary>
    public long EventsSeq { get; }

    /// <summary>The live picture's last <c>seq</c>: the next desk's pictures go on from it.</summary>
    public long PictureSeq { get; }

    /// <summary>The number of orders (lone, groups, running Control orders) the new desk takes over: what its first frame re-posts.</summary>
    public int Count => Commands.Count + Groups.Count + Running.Count + Lost.Count;

    /// <summary>Where it came from, for the log: <c>the order book</c>, <c>the closed desk</c> or <c>nothing</c>.</summary>
    internal string From { get; }

    /// <summary>The lone commands it follows (a command, trip or run_quest order, a queue edit's pause or resume), each with its order.</summary>
    internal IReadOnlyList<(SteerOrder Order, CommandEntry Entry)> Commands { get; }

    /// <summary>The instruction groups it follows: each envelope with its items' ids, kinds (<c>do</c>) and entries, in item order.</summary>
    internal IReadOnlyList<HandedGroup> Groups { get; }

    /// <summary>The Control orders (and an <c>exit</c>) that acted and had not ended when the desk closed: the new desk follows each to its end.</summary>
    internal IReadOnlyList<SteerOrder> Running { get; }

    /// <summary>Orders the closed desk could not hand over (a screenshot being saved): the new desk ends each by name, so no report stays running for ever.</summary>
    internal IReadOnlyList<SteerOrder> Lost { get; }

    /// <summary>Every instruction item id the desk wrote a report for, to its group's id (an order with one of these ids is refused <c>bad-id</c>).</summary>
    internal IReadOnlyDictionary<string, string> ItemIds { get; }

    /// <summary>The order book's notes the closed desk told (<see cref="CommandRunner.BookNotes"/>): the next desk tells only newer ones.</summary>
    internal int BookNotesSeen { get; }

    /// <summary>
    /// M7 slice S4 (the review, desk-spool#5): how many of the run's cycle and ladder lines (<see cref="AutopilotHostLogic.Lines"/>) the closed desk's event stream told: the next desk's stream tells only the lines added since.
    /// 0 for a fresh process's desk (a new boot tells the run's lines from its own start).
    /// </summary>
    internal int LinesSeen { get; }

    /// <summary>
    /// M7 slice S4 (the review, desk-spool#5): the closed desk's <c>sec</c> counters as it last counted them; the next desk's go on from them, one step above (what changed while no desk heard the bus was not counted). Null for
    /// a fresh process's desk: a new boot counts from 0.
    /// </summary>
    internal SteerSec? Sec { get; }

    /// <summary>
    /// M7 slice S4 (the review, desk-spool#6): the ids whose final report the closed desk left standing on the disk (a group's item that ended before the restart): the next desk posts nothing over them either. Empty from the book:
    /// the spool's start sweep finds them (<see cref="SteerSpool.Standing"/>).
    /// </summary>
    internal IReadOnlySet<string> Standing { get; }

    /// <summary>The closed desk's run tally (the live picture's <c>run_tally</c>), which the next desk goes on counting in; null for a fresh process's desk, which starts its own.</summary>
    internal SteerRunTally? Run { get; }

    /// <summary>The closed desk's stats record (one a process, as the run tally); null for a fresh process's desk and for a run with none.</summary>
    internal StatsRecord? Stats { get; }

    /// <summary>
    /// A fresh process's desk: the book's desk entries (<see cref="CommandRunner.BookDeskEntries"/>), followed again and each one's report posted at open. Each grouped entry joins its group's synthetic envelope (kind
    /// <c>instruct</c>; the rows in item order, each row's kind its entry's <see cref="CommandEntry.Kind"/>); each lone one gets a synthetic order of its own kind. Entries the desk did not submit (the chat's) are left out.
    /// </summary>
    /// <param name="entries">The book's desk entries, in the book's order.</param>
    public static DeskHandover FromEntries(IReadOnlyList<CommandEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var commands = new List<(SteerOrder, CommandEntry)>();
        var grouped = new Dictionary<string, List<CommandEntry>>(StringComparer.Ordinal);
        var groupOrder = new List<string>();
        var answered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry is null || !string.Equals(entry.Source, DeskSource, StringComparison.Ordinal))
            {
                continue;
            }

            if (entry.Group is { } group)
            {
                if (!grouped.TryGetValue(group, out var rows))
                {
                    grouped[group] = rows = [];
                    groupOrder.Add(group);
                }

                rows.Add(entry);
                continue;
            }

            commands.Add((Resumed(entry.Id, entry.Kind ?? SteerKinds.Command, entry), entry)); // a lone desk entry always carries its kind from slice S4 on; command is the desk's own line kind
            answered.Add(entry.Id);
        }

        var groups = new List<HandedGroup>(groupOrder.Count);
        var itemIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in groupOrder)
        {
            var entriesOfGroup = grouped[group];
            entriesOfGroup.Sort(static (a, b) => a.Item.CompareTo(b.Item));
            var rows = new HandedRow[entriesOfGroup.Count];
            for (var i = 0; i < rows.Length; i++)
            {
                var entry = entriesOfGroup[i];
                rows[i] = new HandedRow(entry.Id, entry.Kind ?? entry.Spec?.Name ?? SteerKinds.Command, entry);
                itemIds[entry.Id] = group;
            }

            groups.Add(new HandedGroup(Resumed(group, SteerKinds.Instruct, entriesOfGroup[0]), rows));
            answered.Add(group);
        }

        return new DeskHandover("the order book", commands, groups, [], [], answered, itemIds, 0, 0, 0);
    }

    /// <summary>A closed desk's handover (<see cref="OrderDesk.Handover"/>).</summary>
    internal static DeskHandover OfClosedDesk(
        IReadOnlyList<(SteerOrder Order, CommandEntry Entry)> commands,
        IReadOnlyList<HandedGroup> groups,
        IReadOnlyList<SteerOrder> running,
        IReadOnlyList<SteerOrder> lost,
        IReadOnlySet<string> answered,
        IReadOnlyDictionary<string, string> itemIds,
        long eventsSeq,
        long pictureSeq,
        int bookNotesSeen,
        int linesSeen,
        SteerSec sec,
        IReadOnlySet<string> standing,
        SteerRunTally? run,
        StatsRecord? stats) => new("the closed desk", commands, groups, running, lost, answered, itemIds, eventsSeq, pictureSeq, bookNotesSeen, linesSeen, sec, standing, run, stats);

    /// <summary>
    /// The synthetic order a book entry is followed under: its id and kind, the entry's writer, issued when the entry joined the queue and asking the longest life an order may (its own life is the entry's,
    /// <see cref="CommandEntry.LifeUtc"/>, which the runner ends by name), with no guard: it is never judged again.
    /// </summary>
    private static SteerOrder Resumed(string id, string kind, CommandEntry entry) =>
        new(id, kind, default, entry.By, ResumedWhy, entry.AcceptedUtc ?? DateTimeOffset.UnixEpoch, SteerOrder.MaxExpiresSeconds, new SteerGuard(null, null, null, null), DryRun: false);

    /// <summary>One instruction group handed over: its envelope and its items in order.</summary>
    /// <param name="Order">The envelope.</param>
    /// <param name="Rows">Its items.</param>
    internal sealed record HandedGroup(SteerOrder Order, IReadOnlyList<HandedRow> Rows);

    /// <summary>One item handed over.</summary>
    /// <param name="Id">Its id (<c>&lt;group&gt;.&lt;n&gt;</c>).</param>
    /// <param name="Kind">Its kind (the item's <c>do</c>).</param>
    /// <param name="Entry">Its entry.</param>
    internal sealed record HandedRow(string Id, string Kind, CommandEntry Entry);
}

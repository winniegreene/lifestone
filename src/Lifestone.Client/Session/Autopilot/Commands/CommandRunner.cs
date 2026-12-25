using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Autopilot.Commands;

/// <summary>Where a command stands.</summary>
public enum CommandEntryState
{
    /// <summary>In the queue behind another, or held there (its name is <c>held:&lt;why&gt;</c>).</summary>
    Queued,

    /// <summary>Asked of the dial; it waits for its safe point.</summary>
    Waiting,

    /// <summary>Taken; its work runs.</summary>
    Running,

    /// <summary>Its work ended well.</summary>
    Done,

    /// <summary>It acted and did not get what it asked for.</summary>
    Failed,

    /// <summary>It was never acted on; the name says why.</summary>
    Refused,

    /// <summary>Taken off before it acted.</summary>
    Cancelled,

    /// <summary>A command answered at once (help, status, queue, cancel, clear).</summary>
    Answered,

    /// <summary>A dry run: every check passed and nothing was done.</summary>
    Checked,
}

/// <summary>One command, from its line to its report.</summary>
public sealed class CommandEntry
{
    internal CommandEntry(int number, string id, string text, string source, bool person, string by)
    {
        (Number, Id, Text, Source, Person, By) = (number, id, text, source, person, by);
    }

    /// <summary>Its number in this session (the queue's <c>#n</c>).</summary>
    public int Number { get; }

    /// <summary>Its id: the desk order's (an instruction item's <c>&lt;id&gt;.&lt;n&gt;</c>), or <c>chat-&lt;n&gt;</c>.</summary>
    public string Id { get; }

    /// <summary>The line as given.</summary>
    public string Text { get; }

    /// <summary>Where it came from: <c>chat</c> or <c>desk</c>.</summary>
    public string Source { get; }

    /// <summary>True when a person typed it (the chat).</summary>
    public bool Person { get; }

    /// <summary>Who wrote it: <c>person</c> for a person's line, else the desk order's <c>by</c>, else the source (M7 slice S3: the queue's edits touch only their own writer's entries).</summary>
    public string By { get; internal set; }

    /// <summary>The instruction envelope's id when it is an item of a group, else null (a lone command).</summary>
    public string? Group { get; internal set; }

    /// <summary>Its place in its group, from 1; 0 for a lone command.</summary>
    public int Item { get; internal set; }

    /// <summary>
    /// The dedupe key (<c>trip</c>, <c>rebuff|self</c>, <c>rebuff|bot</c>, <c>quest|&lt;key&gt;</c>, <c>quest|&lt;key&gt;|&lt;n&gt;</c>, <c>home</c>, <c>ladder</c>, <c>den</c>), or null for a kind that has none.
    /// A model's entry whose key equals a non-final entry's is refused <c>same-intent:&lt;id&gt;</c>.
    /// </summary>
    public string? Intent { get; internal set; }

    /// <summary>What a failure does to the rest of its group: <see cref="CommandRunner.OnFailStopGroup"/> (the default) or <see cref="CommandRunner.OnFailNext"/>.</summary>
    public string OnFail { get; internal set; } = CommandRunner.OnFailStopGroup;

    /// <summary>
    /// When it ends <c>expired</c> if it is still queued or held (the session's UTC). M7 slice S4: every entry that joins the queue has one, its writer's or <see cref="InstructionLimits.DefaultItemLife"/> from its submission
    /// (the chat's and the old desk kinds' too; an envelope's take-by bounds only its time in the inbox). Null for a lone entry that never joined (a control, an answer, a pause, a dry run, a refusal); a group's items carry
    /// theirs from <see cref="CommandRunner.SubmitGroup"/>, refused or not.
    /// </summary>
    public DateTimeOffset? LifeUtc { get; internal set; }

    /// <summary>The parsed line, or null when it could not be read.</summary>
    public CommandRequest? Request { get; internal set; }

    /// <summary>The command, or null when none answers to the name.</summary>
    public CommandSpec? Spec { get; internal set; }

    /// <summary>Where it stands.</summary>
    public CommandEntryState State { get; internal set; } = CommandEntryState.Queued;

    /// <summary>The outcome's token (<c>queued</c>, <c>held:not-running</c>, <c>waiting</c>, <c>trip-done</c>, <c>not-running</c>, ...).</summary>
    public string Name { get; internal set; } = "queued";

    /// <summary>The outcome in words.</summary>
    public string Detail { get; internal set; } = string.Empty;

    /// <summary>The lines an answered command gives.</summary>
    public IReadOnlyList<string> Lines { get; internal set; } = [];

    /// <summary>Bumped at every change (the desk re-reports on it).</summary>
    public int Version { get; internal set; }

    /// <summary>True once it will not change again.</summary>
    public bool Final => State is not (CommandEntryState.Queued or CommandEntryState.Waiting or CommandEntryState.Running);

    /// <summary>True while it waits in the queue held (its state <see cref="CommandEntryState.Queued"/>, its name <c>held:&lt;why&gt;</c>).</summary>
    public bool IsHeld => State == CommandEntryState.Queued && Name.StartsWith(CommandRunner.HeldPrefix, StringComparison.Ordinal);

    /// <summary>The scenario order it asked, or null.</summary>
    public ScenarioOrder? Order { get; internal set; }

    /// <summary>The short label the lines use: <c>#n text</c>.</summary>
    public string Label => "#" + Number.ToString(CultureInfo.InvariantCulture) + " " + Text;

    internal AutopilotScenario? AskedOf { get; set; }

    internal double Since { get; set; }

    internal int SeatsAt { get; set; } = -1;

    internal bool TaskBegun { get; set; }

    /// <summary>True once it joined the queue (only then can its end stop the rest of its group).</summary>
    internal bool Joined { get; set; }

    /// <summary>True when it came as a dry run: it ends checked or refused and changes nothing, and it is never kept in <see cref="CommandRunner.History"/> (M7 slice S3, section 16 amendment 9).</summary>
    public bool DryRun { get; internal set; }

    /// <summary>
    /// The kind its desk report names (M7 slice S4): an instruct item's <c>do</c>, a lone desk order's envelope kind (<c>command</c>, <c>trip</c>, <c>run_quest</c>, <c>queue_edit</c>); null for the chat. The order book saves it, so a
    /// restarted desk names the same kind.
    /// </summary>
    public string? Kind { get; internal set; }

    /// <summary>The id it waits for (<c>after:&lt;id&gt;</c>: a lone order, an instruction or one of its items, until it ends done), or null.</summary>
    public string? After { get; internal set; }

    /// <summary>How many times it was asked of the dial.</summary>
    public int Attempts { get; internal set; }

    /// <summary>How many times it was cut while taken (a crash while taken counts one). A fused item counts a cut only when its lead's compiled quest had reached its steps.</summary>
    public int Cuts { get; internal set; }

    /// <summary>
    /// True when its work may have begun before a cut or a restart: it was cut while taken, or its lead's compiled quest had reached its first step. A give or a use so marked ends <c>resume-uncertain</c> at its take; one never
    /// begun is asked again.
    /// </summary>
    internal bool MayHaveBegun { get; set; }

    /// <summary>True once its order (or its lead's) was taken at a safe point, or its hunt's lease armed: its pins and keeps stay at any end (docs/instructions.md section 4, "Pins and keeps").</summary>
    internal bool Taken { get; set; }

    /// <summary>True for a hunt read back from the order book with saved progress: its lease armed in an earlier process, so its pins and keeps stay at any end, a refusal of its retake among them.</summary>
    internal bool TakenBefore { get; set; }

    /// <summary>True once its pins and keeps were claimed, at its first ask (a hunt's at its lease's first arm); the order book saves it, so a retake or a resume never claims again what a person ended.</summary>
    internal bool ClaimsMade { get; set; }

    /// <summary>The warnings its claims left (a keep not made while no book is bound to her): logged once at the ask, and named in its report from then on.</summary>
    internal IReadOnlyList<string> ClaimWarnings { get; set; } = [];

    /// <summary>When it joined the queue (the session's UTC), or null before it did.</summary>
    public DateTimeOffset? AcceptedUtc { get; internal set; }

    /// <summary>When it was last asked of the dial (the session's UTC), or null before it was.</summary>
    public DateTimeOffset? StartedUtc { get; internal set; }

    /// <summary>True when it reads the world first at its take: loaded from the order book, or put back after a cut. Held <c>held:resume</c> until the start audit.</summary>
    public bool Resumed { get; internal set; }

    /// <summary>The hold's reason (the name after <c>held:</c>), or null when it is not held.</summary>
    public string? HeldWhy => IsHeld ? Name[CommandRunner.HeldPrefix.Length..] : null;

    /// <summary>What a resumed entry waits for now (its <c>held:resume</c> detail is written again only when this changes).</summary>
    internal ResumeWait ResumeWait { get; set; }

    /// <summary>
    /// The errand item whose compiled quest this one is fused into (docs/instructions.md section 3, "Compiled errands"), or null: a member is never taken by itself; it ends from its lead's results.
    /// </summary>
    internal CommandEntry? FuseLead { get; set; }

    /// <summary>The errand items fused into this one's compiled quest, in item order (this one is their lead), or null.</summary>
    internal IReadOnlyList<CommandEntry>? FuseMembers { get; set; }

    /// <summary>The hunt lease its take armed (<see cref="OrderLeases.Current"/>), or null: the entry stays active until the lease ends.</summary>
    internal HuntLease? Lease { get; set; }

    /// <summary>A hunt's progress read back from the order book, or null: its take re-arms the lease from it.</summary>
    internal LeaseProgress? SavedLease { get; set; }

    /// <summary>The lease's <see cref="HuntLease.Revision"/> its name and detail were last written from.</summary>
    internal int LeaseRevision { get; set; }

    /// <summary>The warnings its last chat line named, joined; a new or changed one speaks again.</summary>
    internal string LeaseSaidWarnings { get; set; } = string.Empty;

    /// <summary>The steps of <see cref="InstructionLimits.LeaseProgressStep"/> of fight time its last chat line had seen.</summary>
    internal long LeaseSaidStep { get; set; }

    /// <summary>The failed tries its last chat line had seen (<see cref="HuntLease.FailedTries"/>).</summary>
    internal int LeaseSaidFailed { get; set; }

    /// <summary>The warnings its take ran past (said in its report once armed and again at its end; logged once).</summary>
    internal IReadOnlyList<string> TakeWarnings { get; set; } = [];
}

/// <summary>What a resumed entry's <c>held:resume</c> waits for (M7 slice S4: the release gate, docs/instructions.md section 5).</summary>
internal enum ResumeWait
{
    /// <summary>Nothing: it is released.</summary>
    None,

    /// <summary>Her guid: she is not in the world yet, or the order book's guid is not settled.</summary>
    Guid,

    /// <summary>The dial: it is not running.</summary>
    Mode,

    /// <summary>The task: the dial runs another than the job.</summary>
    Task,

    /// <summary>Her start (or reconnect) checks: the run's audit is not done.</summary>
    Audit,

    /// <summary>A trip the run owes: a trip-class entry waits for the run's own first.</summary>
    Trip,

    /// <summary>M7 slice S4 (the review): another character is in the world: the order book is not bound, and its orders wait for her.</summary>
    Character,

    /// <summary>M7 slice S4 (the review): a <c>home</c> while the host is about to start the run by itself (<see cref="CommandRunner.StartPending"/>): it waits for the run and its audit, then recalls.</summary>
    Start,
}

/// <summary>One item of an instruction group: its command line and its id (<c>&lt;id&gt;.&lt;n&gt;</c>).</summary>
/// <param name="Line">The command line (as the chat would type it, without the slash: <c>trip</c>, <c>quest-step tusk-female 2</c>, ...).</param>
/// <param name="Id">The item's id.</param>
/// <param name="Do">The item's kind (its <c>do</c>), which its entry carries as <see cref="CommandEntry.Kind"/>; null when none was named.</param>
public sealed record CommandItem(string Line, string Id, string? Do = null);

/// <summary>
/// The character's order book (M7 slice S4, docs/instructions.md section 5): the store the runner reads at construction and writes on change (the host's file), the character's name the book must carry, and this process's boot
/// (the client's start in epoch milliseconds).
/// </summary>
/// <param name="Store">The book's store.</param>
/// <param name="Character">The character's name, as the checkpoint's stem reads it: a book of another name is set aside.</param>
/// <param name="Boot">This process's boot id, which the book records.</param>
public sealed record OrderBookBinding(IAutopilotCheckpointStore Store, string Character, long Boot);

/// <summary>What <see cref="CommandRunner.SubmitGroup"/> answered: every item's entry, and the refusal when the group was refused (all or none).</summary>
/// <param name="Entries">Every item's entry, in order (each final when the group was refused or checked); empty when the group was refused before its items were read.</param>
/// <param name="Refusal">The refusal's token (the failing item's own name), or null when the group was queued or checked.</param>
/// <param name="Detail">The outcome in words.</param>
/// <param name="FailedItem">The failing item's place, from 1, or null (accepted, or refused as a whole).</param>
public sealed record GroupResult(IReadOnlyList<CommandEntry> Entries, string? Refusal, string Detail, int? FailedItem);

/// <summary>What <see cref="CommandRunner.StopAll"/> did.</summary>
/// <param name="Cancelled">The entries it took off (queued, held, paused and the active one).</param>
/// <param name="WasRunning">True when the run was asked to stop and recall home: the dial was running and no person's order was under way.</param>
/// <param name="Line">The outcome in words.</param>
/// <param name="PersonRuns">True when the dial was running and the active order is a person's: the run is not stopped while it runs (a model's stop never ends a person's work; a person stops it with /stop).</param>
public sealed record StopAllResult(int Cancelled, bool WasRunning, string Line, bool PersonRuns = false);

/// <summary>One ended entry, as the queue's history keeps it.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Kind">Its command's name (aliases resolved), or null when the line named none.</param>
/// <param name="Group">Its group, or null.</param>
/// <param name="By">Who wrote it.</param>
/// <param name="State">How it ended.</param>
/// <param name="Name">Its outcome's token.</param>
/// <param name="EndedUtc">When it ended (the session's UTC).</param>
public sealed record CommandHistoryEntry(string Id, string? Kind, string? Group, string By, CommandEntryState State, string Name, DateTimeOffset EndedUtc);

/// <summary>A policy order's answer (<see cref="CommandRunner.Policy"/>), final at once: a policy order is never a queue entry.</summary>
/// <param name="Stored">True when the policy changed.</param>
/// <param name="Name"><c>stored</c>, <c>already</c>, or the refusal's token.</param>
/// <param name="Detail">The answer in words.</param>
/// <param name="Revision">The policy's revision after it.</param>
public sealed record PolicyAnswer(bool Stored, string Name, string Detail, long Revision);

/// <summary>
/// The command runner: one parser and one queue for both ways in (the chat and the steer desk). A command is checked before (its preconditions, each refused by name), acted on by a call the dial already has, watched each frame after the
/// dial's own tick, and reported (the chat line, and the desk's outbox through <see cref="Changed"/>). Orders run one after another, each at its safe point; the controls jump the queue; a person's stop and the kill switch empty it.
/// Nothing here sends to the server: every act is the dial's, so every cast is from her spell bar and every move one a player could make.
/// </summary>
/// <remarks>
/// M7 slice S3 (docs/instructions.md section 4): an order that cannot run yet is held in the queue (<c>held:not-running</c>, <c>held:not-job</c>), not drained; the first entry whose checks pass is taken, so a queued <c>ladder</c>
/// starts the run past a held head. An instruction is a group, queued all or none, its items in order; a failure stops the rest of a <c>stop-group</c> group. A model's order that repeats a live one is refused
/// <c>same-intent</c>; the queue holds at most <see cref="InstructionLimits.QueueCap"/>; ended entries are kept in <see cref="History"/>.
/// M7 slice S4 (docs/instructions.md sections 4 and 5): with an <see cref="OrderBookBinding"/> the queue is saved per character and read back at construction (<c>CommandRunner.Book.cs</c>); a resumed entry is held <c>resume</c> until
/// her start checks, then reads the world first at its take (<c>done:already</c>); a goal item cut while taken is taken again once, then fails <c>&lt;token&gt;:cut-again</c>; <c>after:&lt;id&gt;</c> waits for another order to end
/// done; a desk item not yet started waits <c>held:desk-closed</c> while the desk cannot follow it.
/// </remarks>
public sealed partial class CommandRunner
{
    /// <summary>The log category.</summary>
    public const string LogCategory = "autopilot order";

    /// <summary>The longest an order waits for its safe point before it fails by name (<c>no-safe-point</c>), in seconds.</summary>
    public const double MaxWaitSeconds = 1800;

    /// <summary>The longest a start waits for the dial to run (the play host reads its parts on the first press), in seconds.</summary>
    public const double MaxStartSeconds = 120;

    /// <summary>The prefix of every chat line.</summary>
    public const string Prefix = "Lifestone: ";

    /// <summary><see cref="CommandEntry.OnFail"/>: an item that ends any way but done cancels the rest of its group (<c>group-failed:&lt;id&gt;</c>).</summary>
    public const string OnFailStopGroup = "stop-group";

    /// <summary><see cref="CommandEntry.OnFail"/>: the rest of the group goes on after a failure.</summary>
    public const string OnFailNext = "next";

    /// <summary>The name of a held entry starts with this; the reason follows.</summary>
    public const string HeldPrefix = "held:";

    /// <summary><see cref="CommandEntry.By"/> for a person's line.</summary>
    public const string PersonBy = "person";

    /// <summary>The owner role's <c>by</c> (the desk's own token): a model's <c>cancel</c> or <c>clear</c> line by it may touch any model's entry, never a person's.</summary>
    public const string OwnerBy = "owner";

    /// <summary><see cref="StopAll"/>'s name when a person's order runs, so nothing was stopped.</summary>
    public const string PersonOrderRuns = "person-order-runs";

    /// <summary>M7 slice S4: the hold of an entry loaded from the order book or put back after a cut (<c>held:resume</c>): it waits for her start checks, then reads the world first.</summary>
    public const string ResumeHold = "resume";

    /// <summary>M7 slice S4: the hold of a desk entry not yet started while the desk cannot follow it (<c>held:desk-closed</c>).</summary>
    public const string DeskClosedHold = "desk-closed";

    /// <summary>The answer to a cancel of a running hunt: its lease ends at the next lull (<see cref="HuntLease.AskEnd"/>).</summary>
    public const string AtLull = "at-lull";

    /// <summary>M7 slice S4: the hold of an entry that waits for another order to end done (<c>held:after:&lt;id&gt;</c>).</summary>
    public const string AfterPrefix = "after:";

    /// <summary>M7 slice S4: the refusal of an entry whose <c>after</c> order ended any way but done (<c>dependency-failed:&lt;id&gt;</c>).</summary>
    public const string DependencyFailedPrefix = "dependency-failed:";

    /// <summary>M7 slice S4: the refusal of a group whose <c>after</c> names no order the queue knows (<c>dependency-unknown:&lt;id&gt;</c>).</summary>
    public const string DependencyUnknownPrefix = "dependency-unknown:";

    /// <summary>The name of an order whose goal was already true (<c>done:already</c>): nothing to do.</summary>
    public const string AlreadyName = "already";

    /// <summary>M7 slice S4: the end of an item cut again after its one retry (<c>failed:&lt;token&gt;:cut-again</c>).</summary>
    public const string CutAgainSuffix = ":cut-again";

    /// <summary>M7 slice S4: the end of a resumed item of a kind whose effect cannot be read back from the world (<c>failed:resume-uncertain</c>).</summary>
    public const string ResumeUncertain = "resume-uncertain";

    private const string RequestStopPrefix = "request:";
    private const string AlreadyToken = AlreadyName;
    private const string KillSwitchToken = "kill-switch";
    private const string PersonStoppedToken = "person-stopped";
    private const string WrongModeToken = "wrong-mode";
    private const string NotRunningToken = "not-running";
    private const string NotJobToken = "not-job";
    private const string HeldNotRunning = HeldPrefix + NotRunningToken;
    private const string HeldNotJob = HeldPrefix + NotJobToken;
    private const string TooLate = "too-late";
    private const string UnknownOrder = "unknown-order";
    private const string NotYours = "not-yours";
    private const string HeldResume = HeldPrefix + ResumeHold;
    private const string AfterBucket = "after";
    private const string DoneOnceToken = "done-once";
    private const string DeskSource = "desk";
    private const string ChatIdPrefix = "chat-";
    private const string GoCommand = "go";
    private const string FusedPrefix = "fused:";
    private const string GroupFailedPrefix = "group-failed:";
    private const string ResultsUnread = "results-unread";
    private const string LeaseArmedPrefix = "lease-armed:";
    private const string CancelledPrefix = "cancelled:";
    private const string DonePrefix = "done:";
    private const string ExpiredName = "expired";

    private readonly CommandRegistry _registry;
    private readonly ICommandDial _dial;
    private readonly ILogSink _log;
    private readonly List<CommandEntry> _queue = [];
    private readonly List<CommandHistoryEntry> _history = [];
    private CommandEntry? _active;
    private CommandEntry? _pause;
    private int _number;
    private bool _ladderOwed;
    private bool _killSeen;
    private readonly OrderBookBinding? _book;

    /// <summary>A runner over <paramref name="dial"/>.</summary>
    /// <param name="registry">The commands.</param>
    /// <param name="dial">The dial.</param>
    /// <param name="log">The log.</param>
    /// <param name="book">
    /// M7 slice S4: the character's order book, or null (no book: the queue starts empty and nothing is saved). It is read here (its live items come back held <c>resume</c>; <c>CommandRunner.Book.cs</c>) and written on change,
    /// never before the dial reads her guid.
    /// </param>
    public CommandRunner(CommandRegistry registry, ICommandDial dial, ILogSink log, OrderBookBinding? book = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _dial = dial ?? throw new ArgumentNullException(nameof(dial));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _book = book;
        if (book is not null)
        {
            (BookDeskEntries, BookDeskIds) = RestoreBook(book);
            FuseBook();
        }
    }

    /// <summary>A line for her chat window (every change of every command, wherever it came from).</summary>
    public event Action<string>? Line;

    /// <summary>True while <see cref="Line"/> raises a line about an order the person typed in the chat: the chat shows it as an answer (<c>GameChat.Answer</c>), under <c>--clean-hud</c> too.</summary>
    public bool LineAnswersPerson { get; private set; }

    /// <summary>Raises <see cref="Line"/> with <paramref name="line"/>, marked as an answer to the person while <paramref name="entry"/> is their typed order.</summary>
    private void RaiseLine(string line, CommandEntry entry)
    {
        LineAnswersPerson = entry.Person;
        try
        {
            Line?.Invoke(line);
        }
        finally
        {
            LineAnswersPerson = false;
        }
    }

    /// <summary>A command changed (the desk writes its report).</summary>
    public event Action<CommandEntry>? Changed;

    /// <summary>The command whose work is under way, or null.</summary>
    public CommandEntry? Active
    {
        get => _active;
        private set
        {
            if (!ReferenceEquals(_active, value))
            {
                _active = value;
                MembershipVersion++;
            }
        }
    }

    /// <summary>The commands queued behind it, held ones included.</summary>
    public IReadOnlyList<CommandEntry> Queued => _queue;

    /// <summary>A <c>pause</c> waiting for its safe point (it skips the queue), or null.</summary>
    public CommandEntry? Paused => _pause;

    /// <summary>
    /// Rises at every change of the queue: an entry joining it, and every change of any entry's state (wherever <see cref="Changed"/> is raised). The desk compares it once a frame to
    /// know the queue moved (M7 slice S2, docs/instructions.md section 4); a command queued behind another raises no <see cref="Changed"/>, so the join bumps it too.
    /// </summary>
    public long QueueVersion { get; private set; }

    /// <summary>The process's hunt lease (<see cref="ICommandDial.Leases"/>), or null: armed, on, or ended and not yet read.</summary>
    public HuntLease? Lease => _dial.Leases?.Current;

    /// <summary>
    /// Rises only when an entry joins or leaves the queue, moves in it, or becomes or stops being the active entry (M7 slice S3: the value a queue edit's <c>expect_version</c> compares, so a state change of the active
    /// order, which raises <see cref="QueueVersion"/>, does not make an edit stale).
    /// </summary>
    public long MembershipVersion { get; private set; }

    /// <summary>The entries that ended, newest last, at most <see cref="InstructionLimits.HistoryCap"/> (answered commands and dry runs are not kept).</summary>
    public IReadOnlyList<CommandHistoryEntry> History => _history;

    /// <summary>
    /// M7 slice S4: every desk entry the order book loaded, in its order: the live ones (resumed) and the ended items of a group with a live member (the desk posts each one's report once at open; one refused at load, or
    /// another character's, is final by then). Fixed at construction; empty without a book.
    /// </summary>
    public IReadOnlyList<CommandEntry> BookDeskEntries { get; } = [];

    /// <summary>M7 slice S4: their ids and their groups' ids: the spool's keep list (decision E11: not the history's ids). Fixed at construction; empty without a book.</summary>
    public IReadOnlySet<string> BookDeskIds { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>M7 slice S4: the order book's newest note (read, set aside, another character's) for the chat and the desk, or null; <see cref="BookNotes"/> counts them.</summary>
    public string? BookNote { get; private set; }

    /// <summary>M7 slice S4: how many notes the order book has given (the chat and the desk each tell a new one once).</summary>
    public int BookNotes { get; private set; }

    /// <summary>
    /// M7 slice S4: why the desk cannot follow desk items now (a fault, closed for the process, no desk in this run); null while it is open or opening. Set by the host. While it is set, a desk entry not yet started waits
    /// <c>held:desk-closed</c> (decision E10); the active entry is never touched.
    /// </summary>
    public string? DeskClosed { get; set; }

    /// <summary>
    /// M7 slice S4 (the review): true while the host means to start the run by itself and has not yet (an unattended start whose press waits for the kit): a resumed <c>home</c> then waits <c>held:resume</c> for the run and its
    /// audit rather than reading "nothing runs to recall" as already true. Set by the host; false by default (a run a person starts).
    /// </summary>
    public bool StartPending { get; set; }

    /// <summary>
    /// M7 slice S4: writes the order book now (no coalesce) when one is bound and its guid is settled; nothing when the text is the last one written (a person's stop, their <c>/cancel</c> and <c>/clear</c> and the kill switch
    /// call it right after they take entries off; the host at its ways out). Nothing without a book, before her guid and name are read, while another character is in the world, or while a refused book's move aside is owed.
    /// </summary>
    public void SaveNow()
    {
        if (_book is null || !BookWritable() || _bookGuidPending)
        {
            return; // no book, her login not settled, or a move aside owed: nothing is written (a foreign file is never overwritten before it is set aside)
        }

        WriteBook(_dial.Now);
    }

    /// <summary>The registry.</summary>
    public CommandRegistry Registry => _registry;

    /// <summary>True when <paramref name="name"/> is a command of the registry.</summary>
    /// <param name="name">The name, without the slash.</param>
    public bool Knows(string name) => _registry.Find(name) is not null;

    /// <summary>Takes one command line.</summary>
    /// <param name="text">The line (a leading slash is dropped).</param>
    /// <param name="source"><c>chat</c> or <c>desk</c>.</param>
    /// <param name="id">The desk order's id; null makes one.</param>
    /// <param name="person">True when a person typed it.</param>
    /// <param name="dryRun">Every check, no act: the entry ends <see cref="CommandEntryState.Checked"/> (its detail <c>would be held: &lt;why&gt;</c> when it would wait held).</param>
    /// <param name="by">Who wrote it (the desk order's <c>by</c>); null: <c>person</c> for a person's line, else <paramref name="source"/>.</param>
    /// <param name="lifeUtc">M7 slice S4: when it ends <c>expired</c> if it is still queued or held; null: <see cref="InstructionLimits.DefaultItemLife"/> from now. Only an entry that joins the queue gets one.</param>
    /// <param name="kind">M7 slice S4: the kind its desk report names (<see cref="CommandEntry.Kind"/>: the envelope's kind); null for the chat.</param>
    /// <returns>The entry: final when refused, answered or checked; else queued (perhaps held), waiting or running.</returns>
    public CommandEntry Submit(string text, string source, string? id = null, bool person = false, bool dryRun = false, string? by = null, DateTimeOffset? lifeUtc = null, string? kind = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var entry = NewEntry(text, source, id, person, by);
        entry.DryRun = dryRun; // before any check: a dry run's end, refused or checked, is never kept in the history
        entry.Kind = kind;
        _log.Info(LogCategory, $"autopilot order: {entry.Label} from the {source} by {entry.By}{(dryRun ? " (dry run)" : string.Empty)}: received");
        if (Read(entry, text) is { } bad)
        {
            return Refuse(entry, bad.Name, bad.Detail);
        }

        var spec = entry.Spec!;
        if (spec.Action == CommandAction.Errand && spec.Name == GoCommand && Instructions.Kinds.Go.GroupRefusal([new InstructItem(1, GoCommand, entry.Text, default)]) is { } alone)
        {
            return Refuse(entry, alone.Refusal, alone.Detail); // a go alone has no named reason; it walks only for the act of its group that follows it
        }

        if (spec.Action == CommandAction.Policy)
        {
            return PolicyLine(entry, dryRun); // never an entry: stored at once, in force at her next safe point
        }

        if ((spec.Action is CommandAction.Cancel or CommandAction.Clear) && (!person || dryRun))
        {
            return person ? PersonEditDryRun(entry) : ModelEdit(entry, dryRun); // M7 slice S3: a model's cancel and clear keep its writer's ownership, and a dry run changes nothing
        }

        if (spec.Answered)
        {
            entry.Lines = Answer(spec, entry.Request!);
            End(entry, CommandEntryState.Answered, spec.Name, string.Join(" | ", entry.Lines), lines: entry.Lines);
            if (spec.Action is CommandAction.Cancel or CommandAction.Clear)
            {
                SaveNow(); // M7 slice S4 (the review): a person's take-off is saved at once, as their /stop is: a crash after it never resumes what they took off
            }

            return entry;
        }

        if (!spec.Control)
        {
            if (!person && SameIntent(entry.Intent, null, 0) is { } same)
            {
                return Refuse(entry, "same-intent:" + same.Id, SameIntentDetail(same));
            }

            if (_queue.Count + 1 > InstructionLimits.QueueCap)
            {
                return Refuse(entry, "queue-full", QueueFullDetail(1));
            }

            if (PinNotOwners(entry) is { } notOwners)
            {
                return Refuse(entry, notOwners.Name, notOwners.Detail);
            }

            if (PolicyFull([entry]) is { } full)
            {
                return Refuse(entry, PolicyFullToken, full.Detail);
            }
        }

        if (dryRun)
        {
            return DryRun(entry);
        }

        switch (spec.Action)
        {
            case CommandAction.Stop:
                return StopNow(entry);
            case CommandAction.Resume:
                return ResumeNow(entry);
            case CommandAction.Pause:
                return PauseAsk(entry);
        }

        entry.LifeUtc = lifeUtc ?? _dial.Utc + InstructionLimits.DefaultItemLife; // M7 slice S4, the life split: every entry that joins the queue has a life, the chat's and the old desk kinds' too
        Join(entry);
        QueueVersion++;
        if (Active is null)
        {
            StartNext();
        }

        if (entry.State == CommandEntryState.Queued && !entry.IsHeld)
        {
            Say(entry, Active is { } active ? $"queued behind {active.Label} ({_queue.Count} in the queue)" : $"queued ({_queue.Count} in the queue)"); // a held entry said so when it was held
        }

        return entry;
    }

    /// <summary>
    /// Takes an instruction's items as one group, all or none (M7 slice S3): every item is read, found, built, checked for its arguments and for a repeat (of a live entry, or of an earlier item) and the cap is checked before
    /// any is queued. One refusal refuses the group: the failing item ends with its own name, every other <c>group-refused:&lt;its id&gt;</c>, and nothing is queued. The items are a model's (not a person's).
    /// </summary>
    /// <param name="items">The items, in order.</param>
    /// <param name="group">The envelope's id (every item's <see cref="CommandEntry.Group"/>).</param>
    /// <param name="by">Who wrote it.</param>
    /// <param name="source">Where it came from (<c>desk</c>).</param>
    /// <param name="dryRun">Every check, no act: each entry ends <see cref="CommandEntryState.Checked"/> (<c>would be held: &lt;why&gt;</c> when it would wait held).</param>
    /// <param name="onFail"><see cref="OnFailStopGroup"/> or <see cref="OnFailNext"/>.</param>
    /// <param name="front">True: the group goes to the queue's head (the desk allows it to the owner only); the active entry stays.</param>
    /// <param name="lifeUtc">When each item still queued or held ends <c>expired</c>; null: <see cref="InstructionLimits.DefaultItemLife"/> from now (M7 slice S4).</param>
    /// <param name="after">
    /// M7 slice S4: the id the group waits for (an order, an instruction or one of its items, until it ends done), stored on every item as <see cref="CommandEntry.After"/>; null: none. Its own group's id is <c>bad-args</c>; an id
    /// neither live nor in the history refuses the group <c>dependency-unknown:&lt;id&gt;</c>, and one that ended any way but done <c>dependency-failed:&lt;id&gt;</c>, at once (decision E12). Each item then waits
    /// <c>held:after:&lt;id&gt;</c> while the id is live.
    /// </param>
    /// <returns>The entries and the refusal, if any.</returns>
    public GroupResult SubmitGroup(IReadOnlyList<CommandItem> items, string group, string by, string source, bool dryRun, string onFail, bool front, DateTimeOffset? lifeUtc, string? after = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentException.ThrowIfNullOrWhiteSpace(group);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(onFail);
        if (items.Count == 0)
        {
            return Whole(group, "bad-args", "an instruction group needs at least one item");
        }

        if (onFail is not (OnFailStopGroup or OnFailNext))
        {
            return Whole(group, "bad-args", $"on_fail '{onFail}' is neither {OnFailStopGroup} nor {OnFailNext}");
        }

        if (_queue.Exists(e => e.Group == group) || Active?.Group == group)
        {
            return Whole(group, "bad-id", $"the group {group} is in the queue already");
        }

        if (after is not null)
        {
            if (after == group)
            {
                return Whole(group, "bad-args", $"after names the group itself ({group}): a group cannot wait for its own end");
            }

            switch (AfterOf(after))
            {
                case AfterState.Unknown:
                    return Whole(group, DependencyUnknownPrefix + after, $"no order {after} is queued, under way or in the history: the group cannot wait for it; nothing was queued");
                case AfterState.Failed:
                    return Whole(group, DependencyFailedPrefix + after, DependencyDetail(after) + "; nothing was queued");
                case AfterState.Done:
                    _log.Info(LogCategory, $"autopilot order: the group {group}: after {after}: it ended done already, so its items are not held for it (the after is not kept: the history keeps only the last {InstructionLimits.HistoryCap} ends)");
                    after = null; // M7 slice S4 (the review): released at once
                    break;
            }
        }

        var life = lifeUtc ?? _dial.Utc + InstructionLimits.DefaultItemLife; // M7 slice S4, the life split: the same default as a lone entry's
        var entries = new List<CommandEntry>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i] ?? throw new ArgumentException("an item is null", nameof(items));
            ArgumentNullException.ThrowIfNull(item.Line, nameof(items));
            ArgumentException.ThrowIfNullOrWhiteSpace(item.Id, nameof(items));
            var entry = NewEntry(item.Line, source, item.Id, person: false, by);
            (entry.Group, entry.Item, entry.OnFail, entry.LifeUtc, entry.DryRun) = (group, i + 1, onFail, life, dryRun);
            (entry.Kind, entry.After) = (item.Do, after);
            entries.Add(entry);
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {entry.Label} ({entry.Id}) from the {source} by {by}, item {i + 1} of {items.Count} of the group {group}{(dryRun ? " (dry run)" : string.Empty)}: received"));
        }

        (int Index, string Name, string Detail)? failed = null;
        for (var i = 0; i < entries.Count && failed is null; i++)
        {
            var entry = entries[i];
            if (Read(entry, items[i].Line) is { } bad)
            {
                failed = (i, bad.Name, bad.Detail);
            }
            else if (entry.Spec!.Answered || entry.Spec.Control)
            {
                failed = (i, "not-an-item", $"/{entry.Spec.Name} is answered at once or jumps the queue; it cannot be an item of a group");
            }
            else if (SameIntent(entry.Intent, entries, i) is { } same)
            {
                failed = (i, "same-intent:" + same.Id, SameIntentDetail(same));
            }
            else if (PinNotOwners(entry) is { } notOwners)
            {
                failed = (i, notOwners.Name, notOwners.Detail);
            }
        }

        if (failed is null && _queue.Count + entries.Count > InstructionLimits.QueueCap)
        {
            failed = (Math.Max(0, InstructionLimits.QueueCap - _queue.Count), "queue-full", QueueFullDetail(entries.Count));
        }

        if (failed is null && PolicyFull(entries) is { } full)
        {
            failed = (full.Index, PolicyFullToken, full.Detail); // the group whole or nothing
        }

        if (failed is null && dryRun)
        {
            for (var i = 0; i < entries.Count; i++)
            {
                if (Before(entries[i]) is { Hold: false } refused)
                {
                    failed = (i, refused.Name, BeforeDetail(entries[i], refused.Name));
                    break;
                }
            }
        }

        if (failed is { } f)
        {
            var culprit = entries[f.Index];
            foreach (var entry in entries)
            {
                if (ReferenceEquals(entry, culprit))
                {
                    Refuse(entry, f.Name, f.Detail);
                }
                else
                {
                    Refuse(entry, "group-refused:" + culprit.Id, string.Create(CultureInfo.InvariantCulture, $"item {f.Index + 1} ({culprit.Id}) of the group {group} was refused ({f.Name}); no item was queued"));
                }
            }

            return new GroupResult(entries, f.Name, f.Detail, f.Index + 1);
        }

        if (dryRun)
        {
            foreach (var entry in entries)
            {
                End(entry, CommandEntryState.Checked, "dry-run", Before(entry) is { } hold ? "would be held: " + hold.Name : "every check passed; nothing was done");
            }

            return new GroupResult(entries, null, string.Create(CultureInfo.InvariantCulture, $"every check passed for {entries.Count} item(s); nothing was queued"), null);
        }

        if (front)
        {
            _queue.InsertRange(0, entries);
        }
        else
        {
            _queue.AddRange(entries);
        }

        var accepted = _dial.Utc;
        foreach (var entry in entries)
        {
            entry.Joined = true;
            entry.AcceptedUtc = accepted; // M7 slice S4: the stamp the book saves (a resumed quest reads its completion since)
        }

        NoteGroup(group, entries);
        Fuse(entries, onFail);
        MembershipVersion++;
        QueueVersion++;
        var queued = string.Create(CultureInfo.InvariantCulture, $"group {group} by {by}: {entries.Count} item(s) queued{(front ? " at the head" : string.Empty)} ({_queue.Count} in the queue{(onFail == OnFailNext ? "; a failure lets the rest go on" : "; a failure stops the rest")})");
        _log.Info(LogCategory, "autopilot order: " + queued);
        Line?.Invoke(Prefix + queued);
        if (Active is null)
        {
            StartNext();
        }
        else
        {
            foreach (var entry in entries)
            {
                MarkQueuedHold(entry); // M7 slice S4 (the review): behind the active order, an item after a live order says so at once
            }
        }

        return new GroupResult(entries, null, queued, null);
    }

    /// <summary>A person's /stop: the queue is emptied (every entry ends <c>person-stopped</c>), a waiting order is taken back, and the dial stops where she stands (their /stop).</summary>
    /// <param name="via">Who asked, for the log.</param>
    /// <returns>The dial's line.</returns>
    public string StopByPerson(string via)
    {
        DropAll(PersonStoppedToken, "a person stopped the autopilot (" + via + ")", sparePersons: false);
        SaveNow(); // M7 slice S4: the empty book at once, so a crash after a person's stop never resumes the stopped work
        _ladderOwed = false;
        return _dial.StopHere(via);
    }

    /// <summary>
    /// A model's stop (M7 slice S3: the desk's <c>command stop</c>, its queue edit's stop and its <c>stop_home</c>): every entry that is not a person's ends <c>stopped-by-&lt;by&gt;</c> (queued, held, paused and the active one,
    /// which fails when it was taken); a person's entries stay. Then, only when the dial was running, the run stops at its next safe point and recalls home, unless the active order is a person's: a model's stop never ends a
    /// person's work, so their order runs on and the answer says so (a person stops it with /stop).
    /// </summary>
    /// <param name="by">Who stopped it.</param>
    /// <param name="via">The stop's name for the dial (the run's stop is <c>request:&lt;via&gt;</c>).</param>
    /// <returns>What was taken off, and whether the run was asked to stop.</returns>
    public StopAllResult StopAll(string by, string via)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        ArgumentException.ThrowIfNullOrWhiteSpace(via);
        var mode = _dial.Mode;
        var running = mode == AutopilotMode.Running;
        var n = DropAll("stopped-by-" + by, by + " stopped the autopilot (" + via + ")", sparePersons: true);
        _ladderOwed = false;
        var person = running && Active is { Person: true } ? Active : null; // after the drop only a person's entry can be active
        var recalls = running && person is null;
        if (recalls)
        {
            _dial.StopHome(via);
        }

        var kept = _queue.Count + (Active is null ? 0 : 1) + (_pause is null ? 0 : 1);
        var what = recalls
            ? "the run stops at its next safe point and recalls home"
            : person is not null
                ? $"a person's order runs ({person.Label}): the run is not stopped while it runs; a person stops it with /stop"
                : $"the autopilot is {mode.ToString().ToLowerInvariant()}: nothing to stop";
        var line = string.Create(CultureInfo.InvariantCulture, $"{what}; {n} order(s) taken off{(kept > 0 ? $"; {kept} of a person's stay" : string.Empty)}");
        _log.Info(LogCategory, $"autopilot order: a stop by {by} ({via}): {line}");
        return new StopAllResult(n, recalls, line, person is not null);
    }

    /// <summary>
    /// A model's exit (M7 slice S3: the desk's <c>exit</c>, which leaves the game): every entry that is not a person's ends <c>exited-by-&lt;by&gt;</c> (queued, held, paused and the active one, which fails when it was taken), as
    /// <see cref="StopAll"/> ends its own; a person's entries stay as they are. Unlike <see cref="StopAll"/> it asks the dial for nothing: the desk's exit leaves by the dial's own way out next, which ends the run.
    /// </summary>
    /// <param name="by">Who asked.</param>
    /// <param name="via">The exit's name, for the log.</param>
    /// <returns>The entries it ended.</returns>
    public int ExitBy(string by, string via)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        ArgumentException.ThrowIfNullOrWhiteSpace(via);
        var n = DropAll("exited-by-" + by, by + " asked to leave the game (" + via + ")", sparePersons: true);
        _ladderOwed = false;
        var kept = _queue.Count + (Active is null ? 0 : 1) + (_pause is null ? 0 : 1);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: an exit by {by} ({via}): {n} order(s) ended exited-by-{by}; {kept} of a person's stay as they are"));
        return n;
    }

    /// <summary>Takes <paramref name="entry"/> off, when it is queued (or held) or still waiting for its safe point. A running hunt is not taken off: its lease is asked to end at the next lull.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="why">Why.</param>
    /// <returns>
    /// Null when taken off; <c>at-lull</c> (<see cref="AtLull"/>) when the cancel is taken for a running hunt, which ends <c>cancelled:at-lull</c> at the next lull: not a refusal; else the refusal's token, <c>too-late</c>.
    /// </returns>
    public string? Cancel(CommandEntry entry, string why)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Final || FusedAsked(entry))
        {
            return TooLate; // a fused item's work is its lead's once that is asked: it is never cut from the compiled quest
        }

        if (Leave(entry))
        {
            End(entry, CommandEntryState.Cancelled, "cancelled", why);
            return null;
        }

        if (ReferenceEquals(entry, _pause))
        {
            _pause = null;
            End(entry, CommandEntryState.Cancelled, "cancelled", why);
            return null;
        }

        if (ReferenceEquals(entry, Active) && entry.Lease is { Steers: true } lease)
        {
            lease.AskEnd(CancelledPrefix + AtLull, why); // a lease has no station in flight: it ends at the next lull, and its entry then (WatchLease)
            NoteLease(entry, lease);
            return AtLull;
        }

        if (!ReferenceEquals(entry, Active) || entry.State != CommandEntryState.Waiting)
        {
            return TooLate;
        }

        if (entry.Order is not null && entry.AskedOf?.CancelOrder(why) != true)
        {
            return TooLate;
        }

        if (entry.SeatsAt >= 0)
        {
            return TooLate; // a re-seat asked cannot be taken back
        }

        Active = null;
        End(entry, CommandEntryState.Cancelled, "cancelled", why);
        StartNext();
        return null;
    }

    /// <summary>
    /// A queue edit's cancel of one entry by its id (answered at once). A taken entry is never cut: it answers <c>too-late</c>, and the rest of its group still queued ends <c>group-cancelled:&lt;id&gt;</c>. A running hunt answers
    /// <c>at-lull</c>: the cancel is taken and the hunt ends at the next lull, and the rest of its group ends then by the group's rule.
    /// </summary>
    /// <param name="id">The entry's id.</param>
    /// <param name="by">Who asks.</param>
    /// <param name="owner">True for the owner's role, which may touch any model's entry.</param>
    /// <returns>
    /// Null when cancelled; <c>at-lull</c> when a running hunt's cancel is taken and ends at the next lull (not a refusal); else <c>unknown-order</c>, <c>not-yours</c> (another writer's entry, and always a person's) or
    /// <c>too-late</c> (taken, or already ended).
    /// </returns>
    public string? CancelItem(string id, string by, bool owner)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        return Live(id) is { } entry ? CancelOwned(entry, by, owner) : Ended(id) ? TooLate : UnknownOrder;
    }

    /// <summary>A model's cancel of one live entry, by its writer's ownership (the queue edit's and the desk's command line's one rule).</summary>
    private string? CancelOwned(CommandEntry entry, string by, bool owner)
    {
        if (Ownership(entry, by, owner) is { } refused)
        {
            return refused;
        }

        if (FusedAsked(entry))
        {
            return TooLate; // its lead's compiled quest carries it: nothing of its group is taken off for it
        }

        if (Cancel(entry, "cancelled by " + by) is not { } refusal)
        {
            return null;
        }

        if (refusal == AtLull)
        {
            return AtLull; // its end at the lull is a cancel: the rest of its group ends then, by the group's rule
        }

        var why = $"{entry.Label} ({entry.Id}) was taken and runs on; {by} cancelled it, so the rest of its group is taken off";
        if (entry.FuseMembers is { Count: > 0 } members && entry.Group is { } group)
        {
            var last = members[^1].Item; // its fused items run in its compiled quest: only the items after them are taken off
            foreach (var later in TakeOff(e => e.Group == group && e.Item > last))
            {
                End(later, CommandEntryState.Cancelled, "group-cancelled:" + entry.Id, why);
            }

            return refusal;
        }

        EndGroupRest(entry, "group-cancelled:", why);
        return refusal;
    }

    /// <summary>A queue edit's clear (M7 slice S3): takes off every queued and held entry that is not a person's; for the owner all of them, else only <paramref name="by"/>'s own. The active entry and a pause stay.</summary>
    /// <param name="by">Who asks.</param>
    /// <param name="owner">True for the owner's role.</param>
    /// <returns>The entries taken off.</returns>
    public int ClearBy(string by, bool owner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        var gone = TakeOff(e => Clears(e, by, owner));
        foreach (var entry in gone)
        {
            End(entry, CommandEntryState.Cancelled, "cancelled", "cleared by " + by);
        }

        return gone.Count;
    }

    /// <summary>
    /// A queue edit's move (M7 slice S3): puts a queued (or held) entry at place <paramref name="to"/> of the queue (0 is the head), clamped to the queue, and never before an earlier item of its own group nor after a later one.
    /// Decision 1 keeps the queue FIFO across a person's and a model's entries: a writer reorders only among its own entries (the place is clamped so the entry never passes a person's entry or another writer's), and the
    /// owner may move a model's entry anywhere except ahead of a person's entry (the head of the queue is the owner's only by <c>position:front</c>).
    /// </summary>
    /// <param name="id">The entry's id.</param>
    /// <param name="to">The place it goes to, from 0.</param>
    /// <param name="by">Who asks.</param>
    /// <param name="owner">True for the owner's role.</param>
    /// <returns>Null when moved (or already there, or clamped back to where it was); else <c>unknown-order</c>, <c>not-yours</c> or <c>too-late</c> (active, waiting for a safe point, or ended).</returns>
    public string? Move(string id, int to, string by, bool owner)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        var index = _queue.FindIndex(e => e.Id == id);
        if (index < 0)
        {
            return Live(id) is not null || Ended(id) ? TooLate : UnknownOrder;
        }

        var entry = _queue[index];
        if (Ownership(entry, by, owner) is { } refused)
        {
            return refused;
        }

        if (FusedAsked(entry))
        {
            return TooLate;
        }

        _queue.RemoveAt(index);
        var (low, high) = (0, _queue.Count);
        for (var j = index - 1; j >= 0; j--)
        {
            if (Fences(_queue[j], by, owner))
            {
                low = j + 1; // never ahead of the nearest entry before it that it may not pass
                break;
            }
        }

        if (!owner)
        {
            for (var j = index; j < _queue.Count; j++)
            {
                if (Fences(_queue[j], by, owner))
                {
                    high = j; // nor behind the nearest one after it
                    break;
                }
            }
        }

        if (entry.Group is { } group)
        {
            for (var j = 0; j < _queue.Count; j++)
            {
                var other = _queue[j];
                if (other.Group != group)
                {
                    continue;
                }

                if (other.Item < entry.Item)
                {
                    low = Math.Max(low, j + 1);
                }
                else if (other.Item > entry.Item)
                {
                    high = Math.Min(high, j);
                }
            }
        }

        var at = Math.Clamp(to, low, Math.Max(low, high));
        _queue.Insert(at, entry);
        if (at == index)
        {
            return null;
        }

        MembershipVersion++;
        QueueVersion++;
        Say(entry, string.Create(CultureInfo.InvariantCulture, $"moved by {by} to place {at + 1} of {_queue.Count} in the queue"));
        return null;
    }

    /// <summary>Counts the held entries by their reason (the text after <c>held:</c>).</summary>
    /// <param name="into">Cleared, then filled.</param>
    public void CountHeld(IDictionary<string, int> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        foreach (var entry in _queue)
        {
            if (!entry.IsHeld)
            {
                continue;
            }

            var why = entry.Name switch
            {
                HeldNotRunning => NotRunningToken,
                HeldNotJob => NotJobToken,
                HeldResume => ResumeHold,
                _ when entry.Name.AsSpan(HeldPrefix.Length).StartsWith(AfterPrefix, StringComparison.Ordinal) => AfterBucket, // M7 slice S4: every after:<id> counts as after
                _ => entry.Name[HeldPrefix.Length..],
            };
            into[why] = into.TryGetValue(why, out var n) ? n + 1 : 1;
        }
    }

    /// <summary>
    /// The dial's <see cref="AutopilotHostLogic.AfterRun"/>: the end of a task run an order started (the den run) is the order's: claimed, so the game does not quit and the keys stay; the order is reported, and the ladder starts again
    /// unless it said <c>then idle</c>, or the run ended on a stop someone asked (<c>request:&lt;via&gt;</c>): a stop starts nothing new, so that end owes the ladder nothing. Every other end is not claimed.
    /// </summary>
    /// <param name="scenario">The run that ended.</param>
    public bool ClaimEnd(AutopilotScenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        if (Active is not { Spec.Action: CommandAction.DenRun, TaskBegun: true } entry)
        {
            return false;
        }

        var stop = scenario.StopName ?? "none";
        var asked = stop.StartsWith(RequestStopPrefix, StringComparison.Ordinal);
        var then = entry.Request!.Then == CommandThen.Idle
            ? "; then idle: she holds where it ended"
            : asked ? $"; it ended on a stop that was asked ({stop}), so the ladder does not start again (/auto or /ladder to go on)" : "; the ladder starts again";
        Active = null;
        End(entry, scenario.Ok ? CommandEntryState.Done : CommandEntryState.Failed, scenario.Ok ? stop : "failed:" + stop, $"check after: the den run's task ended (stop={stop})" + then);
        _ladderOwed = entry.Request.Then == CommandThen.Resume && !asked; // only the den run's own end owes the ladder
        return true;
    }

    /// <summary>
    /// One frame, after the dial's: the order book's guid (M7 slice S4), the kill switch, the pause, the items' lives, the active command's watch, the next in the queue (or the held entries' holds, while one is active), and the
    /// book's coalesced write.
    /// </summary>
    public void Tick()
    {
        SettleBookGuid();
        TickKillSwitch();
        TickPause();
        if (_ladderOwed && _dial.Mode is AutopilotMode.Done)
        {
            _ladderOwed = false;
            var refusal = _dial.UseTask(AutopilotTask.Job);
            var line = refusal is null ? _dial.Start(person: false) : refusal;
            _log.Info(LogCategory, $"autopilot order: after the den run: the ladder starts again: {line}");
            Line?.Invoke(Prefix + "after the den run, the ladder starts again: " + line);
        }

        TickLife();
        if (Active is { } active)
        {
            Watch(active);
        }

        if (Active is null)
        {
            StartNext();
        }
        else
        {
            RefreshHolds();
        }

        StrikeDiscards();
        SaveExpiredPins();
        TickBook();
    }

    // ---------------------------------------------------------------------------------------------- checks

    private CommandEntry NewEntry(string text, string source, string? id, bool person, string? by)
    {
        var number = ++_number;
        return new CommandEntry(number, id ?? ChatIdPrefix + number.ToString(CultureInfo.InvariantCulture), text.Trim().TrimStart('/'), source, person, person ? PersonBy : by ?? source) { Since = _dial.Now };
    }

    /// <summary>The checks that read no state: the line, the command, its arguments, built. Sets the request, the spec and the intent.</summary>
    private (string Name, string Detail)? Read(CommandEntry entry, string text)
    {
        if (!CommandLine.TryParse(text, out var request, out var error))
        {
            return ("bad-line", $"the line could not be read ({error})");
        }

        entry.Request = request;
        if (_registry.Find(request!.Name) is not { } spec)
        {
            return ("unknown-command", $"'{request.Name}' is no command; /help lists them");
        }

        entry.Spec = spec;
        if (request.Args.Count < spec.MinArgs || request.Args.Count > spec.MaxArgs)
        {
            return ("bad-args", "usage: " + spec.Usage);
        }

        if (!spec.Built)
        {
            return ("not-built", $"TODO({spec.Todo}): {spec.Help} This command is listed and not built yet; nothing was done");
        }

        if (ArgRefusal(spec, request) is { } bad)
        {
            return bad;
        }

        if (spec.Action == CommandAction.Quest && _dial.Scenario?.QuestNotOffered(request.Args[0]) is { } notHers)
        {
            return (QuestCatalog.NotOfferedToken, notHers); // with no run to ask, the order's take refuses it by the same name
        }

        entry.Intent = IntentOf(spec, request);
        return null;
    }

    private static (string Name, string Detail)? ArgRefusal(CommandSpec spec, CommandRequest request)
    {
        var args = request.Args;
        switch (spec.Name)
        {
            case "rebuff" when args.Count == 1 && args[0].ToLowerInvariant() is not ("self" or "bot"):
                return ("bad-args", "usage: " + spec.Usage);
            case "learn" when args.Count >= 1 && args[0].Equals("school", StringComparison.OrdinalIgnoreCase):
                if (args.Count != 2)
                {
                    return ("bad-args", "usage: " + spec.Usage);
                }

                return SchoolLearnPlan.TryParse(args[1], out _)
                    ? null
                    : ("unknown-school", $"'{args[1]}' is no school she can learn spells of; the schools are {string.Join(", ", SchoolLearnPlan.Words)}");
            case "learn" when args.Count == 2:
                return ("bad-args", "usage: " + spec.Usage);
            case "learn" when args.Count == 1 && !args[0].Equals("plan", StringComparison.OrdinalIgnoreCase):
                return ("not-built", $"TODO(m6-cmd-learn-spell): one spell's scroll by name is not built; /learn (or /learn plan) runs a trip whose buys follow the scroll plan, /learn school <school> buys every unknown spell of a school");
            case "quest" or "quest-step":
                if (QuestCatalog.All.FirstOrDefault(q => q.Key == args[0]) is not { } quest)
                {
                    return ("unknown-quest", $"'{args[0]}' is no quest of the catalog");
                }

                if (spec.Name == "quest-step" && (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var step) || step < 1 || step > quest.Steps.Count))
                {
                    return ("bad-args", string.Create(CultureInfo.InvariantCulture, $"the step must be 1 to {quest.Steps.Count} for {quest.Key}"));
                }

                return null;
            default:
                // the row's catalog check over the line's arguments (the town errand rows: an unknown place, a ware no vendor sells, a target with no stand)
                return InstructionKinds.ForCommand(spec.Name)?.LineRefusal?.Invoke(args) is { Refusal: { } refusal } bind ? (refusal, bind.Detail) : null;
        }
    }

    /// <summary>The dedupe key (M7 slice S3): one per act, so the trip's four names share one; null for a kind with none.</summary>
    private static string? IntentOf(CommandSpec spec, CommandRequest request)
    {
        var args = request.Args;
        return spec.Action switch
        {
            CommandAction.Trip => SchoolAskOf(args) is { } school ? "learn-school|" + school.Word : "trip", // a school order is its own act: a queued /trip does not stand for it
            CommandAction.Rebuff => args.Count == 1 && args[0].Equals("bot", StringComparison.OrdinalIgnoreCase) ? "rebuff|bot" : "rebuff|self",
            CommandAction.Quest when spec.Name == "quest-step" => "quest|" + args[0] + "|" + int.Parse(args[1], NumberStyles.None, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
            CommandAction.Quest => "quest|" + args[0],
            CommandAction.Home => "home",
            CommandAction.Ladder => "ladder",
            CommandAction.DenRun => "den",
            CommandAction.Errand => ErrandIntent(spec.Name, args),
            CommandAction.Hunt => HuntLineOf(args) is { } hunt ? "hunt|" + args[0] + "|" + hunt.Key : null,
            CommandAction.Villa => VillaOrderRule.UntilOf(args) switch { VillaUntil.Step => "villa|step", VillaUntil.Owned => "villa|owned", VillaUntil.Walk => "villa|walk", _ => null },
            CommandAction.Retrieve or CommandAction.Discard => StorageAskOf(spec.Action, args) is { } ask ? spec.Name + "|" + StorageOrderRule.ItemsText(ask.Guids.Order()) : null,
            _ => null,
        };
    }

    /// <summary>The school a <c>/learn school &lt;school&gt;</c> line names, or null for any other line (<see cref="SchoolLearnPlan.TryParse"/>).</summary>
    private static SchoolAsk? SchoolAskOf(IReadOnlyList<string> args) =>
        args is [var first, var word] && first.Equals("school", StringComparison.OrdinalIgnoreCase) && SchoolLearnPlan.TryParse(word, out var school) ? new SchoolAsk(school, SchoolLearnPlan.WordOf(school)) : null;

    /// <summary>A hunt line's end and tries (the words after its ground), or null when they do not read.</summary>
    private static HuntLine? HuntLineOf(IReadOnlyList<string> args) => args.Count < 2 ? null : HuntLine.Parse([.. args.Skip(1)], out _);

    /// <summary>
    /// A town errand's dedupe key: <c>get|&lt;wcid&gt;|&lt;have&gt;|&lt;source&gt;</c> and <c>buy|&lt;wcid&gt;|&lt;have&gt;|&lt;vendor&gt;</c> (every argument, so another count or vendor is another order),
    /// <c>equip|&lt;guid or wcid&gt;</c>, <c>use|&lt;target&gt;|&lt;wcid&gt;</c> and <c>give|&lt;target&gt;|&lt;wcid&gt;</c>; null for a go, which has no goal of its own (the act it serves carries the key), and for a command with
    /// no such key.
    /// </summary>
    private static string? ErrandIntent(string name, IReadOnlyList<string> args)
    {
        if (args.Count == 0)
        {
            return null;
        }

        return name switch
        {
            "get" or "buy" => name + "|" + args[0] + "|" + args[1] + "|" + (args.Count > 2 ? args[2] : string.Empty),
            "equip" => "equip|" + args[0].ToLowerInvariant(),
            "use" or "give" => name + "|" + args[0] + "|" + (args.Count > 1 ? args[1] : string.Empty),
            _ => null,
        };
    }

    /// <summary>A live entry (active, queued, held or paused; a person's or not) whose intent is <paramref name="intent"/>, else one of <paramref name="earlier"/>'s first <paramref name="count"/>, else null.</summary>
    private CommandEntry? SameIntent(string? intent, List<CommandEntry>? earlier, int count)
    {
        if (intent is null)
        {
            return null;
        }

        if (Active is { } active && active.Intent == intent)
        {
            return active;
        }

        foreach (var entry in _queue)
        {
            if (entry.Intent == intent)
            {
                return entry;
            }
        }

        if (_pause is { } pause && pause.Intent == intent)
        {
            return pause;
        }

        for (var i = 0; i < count; i++)
        {
            if (earlier![i].Intent == intent)
            {
                return earlier[i];
            }
        }

        return null;
    }

    private static string SameIntentDetail(CommandEntry same) => $"{same.Label} ({same.Id}, by {same.By}) asks the same ({same.Intent}) and is not final; it is not asked twice";

    /// <summary>A group refused before its items were read (no entry is made).</summary>
    private GroupResult Whole(string group, string name, string detail)
    {
        _log.Warn(LogCategory, $"autopilot order: the group {group} was refused as a whole: {name}: {detail}");
        Line?.Invoke(Prefix + $"group {group}: refused: {name}: {detail}");
        return new GroupResult([], name, detail, null);
    }

    private string QueueFullDetail(int more) => string.Create(CultureInfo.InvariantCulture, $"the queue holds {_queue.Count} of its {InstructionLimits.QueueCap} (TODO(m7-queue-cap)); {more} more would pass it");

    /// <summary>
    /// The checks before an act, read when the command's turn comes (the state moves while it waits). A hold (<c>not-job</c>, <c>not-running</c>) keeps the entry queued; every other answer is a refusal. The names are constants:
    /// this runs for every queued entry each frame while nothing is active, so the words are built only when a hold or a refusal is written (<see cref="BeforeDetail"/>).
    /// </summary>
    private (string Name, bool Hold)? Before(CommandEntry entry)
    {
        var spec = entry.Spec!;
        if (spec.Action == CommandAction.Stop)
        {
            return null; // a stop is never refused by a check: StopNow reads none (a dry run of it passes)
        }

        if (_dial.KillSwitch)
        {
            return (KillSwitchToken, false);
        }

        var mode = _dial.Mode;
        if (!spec.Control && (entry.Resumed || (entry.Source == DeskSource && DeskClosed is not null) || entry.After is not null))
        {
            // M7 slice S4: the three new arms, before the ladder's and the den's (a resumed ladder or den never starts the dial); a person at the controls refuses a model's entry in each, as the default arm does
            if (PersonHasControls(mode) && !entry.Person)
            {
                return (PersonStoppedToken, false);
            }

            if (entry.Resumed && ResumeWaitOf(entry, mode) != ResumeWait.None)
            {
                return (ResumeHold, true); // saved before a restart, or cut once: it waits for her start checks
            }

            if (entry.Source == DeskSource && DeskClosed is not null)
            {
                return (DeskClosedHold, true); // nobody can follow or cancel it: it waits for the desk, or for its life
            }

            if (entry.After is { } after)
            {
                switch (AfterOf(after))
                {
                    case AfterState.Live:
                        return (AfterPrefix + after, true);
                    case AfterState.Failed or AfterState.Unknown:
                        return (DependencyFailedPrefix + after, false);
                    case AfterState.Done when entry.Joined:
                        Release(entry, after); // M7 slice S4 (the review): read done once (a book saved before its end was), never judged again from the history, which keeps only the last ends
                        break;
                }
            }
        }

        switch (spec.Action)
        {
            case CommandAction.Ladder or CommandAction.DenRun:
                if (_dial.PersonHold && !entry.Person)
                {
                    return (PersonStoppedToken, false);
                }

                if (mode is AutopilotMode.Stopping or AutopilotMode.Halted || (mode == AutopilotMode.Interrupted && !_dial.InterruptedByOrder && !entry.Person))
                {
                    return (WrongModeToken, false);
                }

                return null;
            case CommandAction.Resume:
                if (mode is not (AutopilotMode.Interrupted or AutopilotMode.Halted))
                {
                    return (WrongModeToken, false);
                }

                return !entry.Person && (_dial.PersonHold || !_dial.InterruptedByOrder) ? (PersonStoppedToken, false) : null;
            case CommandAction.Pause:
                if (PersonHasControls(mode) && !entry.Person)
                {
                    return (PersonStoppedToken, false);
                }

                return mode != AutopilotMode.Running ? (NotRunningToken, false) : null; // a pause never queues: it is refused, never held
            default:
                if (PersonHasControls(mode) && !entry.Person)
                {
                    return (PersonStoppedToken, false); // a person wins: only their own press gives a model's order back
                }

                // Home is the dial's own stop and recall, which needs no safe point: it is held neither for the task (a person's /home recalls her under any task, as before S3) nor for
                // the mode (while she is not running it is done at once, already: nothing runs to recall; see Act). The orders a safe point takes (trip, rebuff, quest) wait for the
                // Job, where survival and the villa are on, and for the run.
                if (spec.Action == CommandAction.Home)
                {
                    return null;
                }

                if (_dial.Task.Kind != AutopilotTaskKind.Job)
                {
                    return (NotJobToken, true);
                }

                if (mode != AutopilotMode.Running)
                {
                    return (NotRunningToken, true);
                }

                return spec.Action switch
                {
                    CommandAction.Villa => VillaBefore(entry),
                    CommandAction.Retrieve or CommandAction.Discard => StorageBefore(entry),
                    _ => null,
                };
        }
    }

    /// <summary>A retrieve's or discard's check, the scenario's (<see cref="AutopilotScenario.StorageVerdict"/>): a hold keeps it queued by name, a refusal ends it, a run goes to the take.</summary>
    private (string Name, bool Hold)? StorageBefore(CommandEntry entry)
    {
        if (_dial.Scenario is not { } scenario)
        {
            return (NotRunningToken, true);
        }

        return StorageAskOf(entry.Spec!.Action, entry.Request!.Args) is { } ask && scenario.StorageVerdict(ask) is var verdict
            ? verdict.Answer switch
            {
                StorageOrderAnswer.Hold => (VillaOrderRule.HoldName(verdict.Token), true),
                StorageOrderAnswer.Refuse => (verdict.Token, false),
                _ => null,
            }
            : null;
    }

    /// <summary>A retrieve's or discard's ask from its line's one word, or null for another command or a word that does not read (its row's check refused it first).</summary>
    private static StorageAsk? StorageAskOf(CommandAction action, IReadOnlyList<string> args) =>
        action is CommandAction.Retrieve or CommandAction.Discard && args.Count == 1 && StorageOrderRule.ParseItems(args[0], out _) is { } guids ? new StorageAsk(guids, action == CommandAction.Discard) : null;

    /// <summary>A school order's refusal in words (the scenario's, with the purse and the price), when it is <paramref name="refusal"/>, or null for any other entry.</summary>
    private string? SchoolDetail(CommandEntry entry, string refusal) =>
        entry.Spec!.Action == CommandAction.Trip && _dial.Scenario is { } scenario && SchoolAskOf(entry.Request!.Args) is { } ask && scenario.SchoolRefusal(ask) is { } refused && refused.Token == refusal ? refused.Detail : null;

    /// <summary>A retrieve's or discard's check in words, or null when it is neither or no run is in hand.</summary>
    private string? StorageDetail(CommandEntry entry) =>
        _dial.Scenario is { } scenario && entry.Spec is { } spec && StorageAskOf(spec.Action, entry.Request!.Args) is { } ask ? scenario.StorageVerdict(ask).Detail : null;

    /// <summary>A villa entry's check, the scenario's (<see cref="AutopilotScenario.VillaVerdict"/>): a hold keeps it queued by name, a refusal ends it, a run or a done goes to the take.</summary>
    private (string Name, bool Hold)? VillaBefore(CommandEntry entry)
    {
        if (_dial.Scenario is not { } scenario)
        {
            return (NotRunningToken, true);
        }

        return VillaAskOf(entry) is { } ask && scenario.VillaVerdict(entry.Id, ask) is var verdict
            ? verdict.Answer switch
            {
                VillaOrderAnswer.Hold => (VillaOrderRule.HoldName(verdict.Token), true),
                VillaOrderAnswer.Refuse => (verdict.Token, false),
                _ => null,
            }
            : null;
    }

    /// <summary>A villa entry's ask: its end from the line, who asked, and when it was accepted; null for a line whose end does not read (its row's check refused it first).</summary>
    private static VillaAsk? VillaAskOf(CommandEntry entry) => VillaOrderRule.UntilOf(entry.Request!.Args) is { } until ? new VillaAsk(until, entry.Person, entry.AcceptedUtc) : null;

    /// <summary>A villa entry's check in words (the scenario's cached verdict), or null when it is no villa entry or no run is in hand.</summary>
    private string? VillaDetail(CommandEntry entry) =>
        entry.Spec!.Action == CommandAction.Villa && _dial.Scenario is { } scenario && VillaAskOf(entry) is { } ask ? scenario.VillaVerdict(entry.Id, ask).Detail : null;

    /// <summary>
    /// True while a person holds the controls: their stop's hold, or the dial interrupted by something that is not an order (their own reconnect press and the like). A model's order is refused then, never held to wait it out;
    /// the ladder's arm (<c>wrong-mode</c>), the resume's and the desk's control refusal read the same.
    /// </summary>
    private bool PersonHasControls(AutopilotMode mode) => _dial.PersonHold || (mode == AutopilotMode.Interrupted && !_dial.InterruptedByOrder);

    private string BeforeDetail(CommandEntry entry, string name)
    {
        var action = entry.Spec!.Action;
        var mode = _dial.Mode.ToString().ToLowerInvariant();
        return name switch
        {
            KillSwitchToken => "the kill switch is on",
            PersonStoppedToken when action == CommandAction.Resume => "a person stopped the autopilot; only their own /auto gives it back",
            PersonStoppedToken when !_dial.PersonHold => "a person has the controls (the autopilot was interrupted by them, not by an order, as by their own reconnect); only their own /auto (or their own order) gives it back",
            PersonStoppedToken => "a person stopped the autopilot; only their own /auto (or their own order) gives it back",
            WrongModeToken when action == CommandAction.Resume => $"the autopilot is {mode}: nothing to resume",
            WrongModeToken => $"the autopilot is {mode}",
            NotJobToken => $"the dial runs {_dial.Task.Name}, not the ladder's job: it waits in the queue until the job runs (/ladder); /cancel takes it off",
            NotRunningToken when action == CommandAction.Pause => $"the autopilot is {mode}{(_dial.PersonHold ? " (a person stopped it)" : string.Empty)}: /auto or /ladder first",
            NotRunningToken => $"the autopilot is {mode}{(_dial.PersonHold ? " (a person stopped it)" : string.Empty)}: it waits in the queue until she runs again (/auto or /ladder); /cancel takes it off",
            ResumeHold => ResumeDetail(entry),
            DeskClosedHold => $"the desk cannot follow it ({DeskClosed ?? "it is open again"}): it waits until the desk opens again, or until its life ends",
            _ when name.StartsWith(AfterPrefix, StringComparison.Ordinal) => $"it waits for {name[AfterPrefix.Length..]} to end done",
            _ when name.StartsWith(DependencyFailedPrefix, StringComparison.Ordinal) => DependencyDetail(name[DependencyFailedPrefix.Length..]),
            _ when VillaDetail(entry) is { } villa => villa,
            _ when StorageDetail(entry) is { } storage => storage,
            _ => name,
        };
    }

    /// <summary>
    /// What a resumed entry waits for (M7 slice S4, the release gate, docs/instructions.md section 5 and decision E9): her guid read and the book bound; the dial running the job; the run's start (or reconnect) audit done; and,
    /// for a trip-class entry, no trip the run owes (the run makes its own first, and the entry then reads whether it is made). A <c>home</c> is never held for the mode (S3 amendment 14): while she is not running it is already
    /// true at its take, so it waits only for her guid, and for the audit of a run that runs. M7 slice S4 (the review): while another character is in the world the book is unbound and the entry waits for her; and while
    /// <see cref="StartPending"/> a <c>home</c> that is not running waits for the run and its audit (then recalls), never reading "nothing runs to recall" in the frames before an unattended start.
    /// </summary>
    private ResumeWait ResumeWaitOf(CommandEntry entry, AutopilotMode mode)
    {
        if (_bookGuidPending || _dial.CharacterGuid == 0)
        {
            return _bookGuidPending && _bookOther is not null ? ResumeWait.Character : ResumeWait.Guid;
        }

        var action = entry.Spec!.Action;
        if (action == CommandAction.Home)
        {
            if (mode == AutopilotMode.Running)
            {
                return _dial.AuditDone ? ResumeWait.None : ResumeWait.Audit;
            }

            return StartPending ? ResumeWait.Start : ResumeWait.None;
        }

        if (mode != AutopilotMode.Running)
        {
            return ResumeWait.Mode;
        }

        if (_dial.Task.Kind != AutopilotTaskKind.Job)
        {
            return ResumeWait.Task;
        }

        if (!_dial.AuditDone)
        {
            return ResumeWait.Audit;
        }

        return action == CommandAction.Trip && _dial.Scenario?.TripPending == true ? ResumeWait.Trip : ResumeWait.None;
    }

    private string ResumeDetail(CommandEntry entry)
    {
        var why = entry.ResumeWait switch
        {
            ResumeWait.Guid => "she is not in the world yet: her guid is not read",
            ResumeWait.Mode => $"the autopilot is {_dial.Mode.ToString().ToLowerInvariant()}: /auto or /ladder runs her",
            ResumeWait.Task => $"the dial runs {_dial.Task.Name}, not the ladder's job",
            ResumeWait.Audit => "her start checks run",
            ResumeWait.Trip => "the run owes a trip: it makes its own first",
            ResumeWait.Character => $"another character is in the world ({_bookOther}): the order book waits for {_book?.Character}",
            ResumeWait.Start => "the run starts by itself: it waits for the run and its start checks, then recalls her",
            _ => "released",
        };
        return $"saved before a restart (or cut once): it waits for her start checks, then reads the world first ({why})";
    }

    /// <summary>Where the order <paramref name="id"/> an entry comes after stands (M7 slice S4): live (an entry, or a group with a live item), ended done, ended any other way, or unknown (neither live nor in the history).</summary>
    private AfterState AfterOf(string id)
    {
        if (Live(id) is not null || _queue.Exists(e => e.Group == id) || Active?.Group == id || _bookRefused.Exists(r => r.Entry.Id == id || r.Entry.Group == id))
        {
            return AfterState.Live;
        }

        if (_history.FindLast(h => h.Id == id) is { } exact)
        {
            return exact.State == CommandEntryState.Done ? AfterState.Done : AfterState.Failed;
        }

        var any = false;
        foreach (var row in _history)
        {
            if (row.Group != id)
            {
                continue;
            }

            if (row.State != CommandEntryState.Done)
            {
                return AfterState.Failed;
            }

            any = true;
        }

        return any ? AfterState.Done : AfterState.Unknown;
    }

    /// <summary>
    /// M7 slice S4 (the review): an ended entry releases the orders that come <c>after</c> it, at its end rather than from the history (which keeps only the last <see cref="InstructionLimits.HistoryCap"/> ends): each live entry whose
    /// <c>after</c> is its id, and, when it was the last live item of its group, each one whose <c>after</c> is the group's, is released (its <c>after</c> cleared, saved) when it ended done, else refused
    /// <c>dependency-failed:&lt;id&gt;</c> (one at a time, so a refused item's own group rule ends the rest of its group as before).
    /// </summary>
    private void ReleaseAfter(CommandEntry ended)
    {
        Resolve(ended.Id, ended.State == CommandEntryState.Done, string.Create(CultureInfo.InvariantCulture, $"{ended.Id} ended {StateWord(ended.State)}:{ended.Name}, not done"));
        if (ended.Group is not { } group || !_groups.TryGetValue(group, out var members) || members.Exists(m => !m.Final))
        {
            return;
        }

        _groups.Remove(group); // the group ended: forgotten (the book keeps only a live group's ended items)
        var failed = members.Find(m => m.State != CommandEntryState.Done);
        Resolve(group, failed is null, failed is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{group}'s item {failed.Id} ended {StateWord(failed.State)}:{failed.Name}, not done"));
    }

    /// <summary>Releases (done) or refuses (any other end) every queued entry whose <c>after</c> is <paramref name="id"/>.</summary>
    private void Resolve(string id, bool done, string why)
    {
        if (done)
        {
            foreach (var entry in _queue)
            {
                if (entry.After == id)
                {
                    Release(entry, id);
                }
            }

            return;
        }

        while (_queue.Find(e => e.After == id) is { } dependent)
        {
            Leave(dependent);
            Refuse(dependent, DependencyFailedPrefix + id, why);
        }
    }

    /// <summary>The order <paramref name="entry"/> came after ended done: its <c>after</c> is cleared (the book saves it), and the next scan reads its other checks.</summary>
    private void Release(CommandEntry entry, string id)
    {
        entry.After = null;
        QueueVersion++;
        _log.Info(LogCategory, $"autopilot order: {entry.Label} ({entry.Id}): {id} ended done: it no longer waits for it");
    }

    /// <summary>
    /// A queued entry that is not held, behind the active order (<see cref="RefreshHolds"/>, and a group queued behind it): a desk entry while the desk cannot follow it reads <c>held:desk-closed</c>; else one whose
    /// <c>after</c> order is live reads <c>held:after:&lt;id&gt;</c> (M7 slice S4, the review), as the scan names it when nothing is active.
    /// </summary>
    private void MarkQueuedHold(CommandEntry entry)
    {
        if (entry.Source == DeskSource && DeskClosed is not null)
        {
            MarkHeld(entry, DeskClosedHold);
        }
        else if (entry.After is { } after && AfterOf(after) == AfterState.Live)
        {
            MarkHeld(entry, AfterPrefix + after);
        }
    }

    /// <summary>The words of <c>dependency-failed:&lt;id&gt;</c>: how the order ended, from the history, or that none is known.</summary>
    private string DependencyDetail(string id)
    {
        if (_history.FindLast(h => h.Id == id) is { } exact)
        {
            return $"{id} ended {exact.State.ToString().ToLowerInvariant()}:{exact.Name}, not done";
        }

        return _history.FindLast(h => h.Group == id && h.State != CommandEntryState.Done) is { } item
            ? $"{id}'s item {item.Id} ended {item.State.ToString().ToLowerInvariant()}:{item.Name}, not done"
            : $"{id}: no record of it (TODO(m7-history): it is older than the history's {InstructionLimits.HistoryCap} ends)";
    }

    /// <summary>Where an <c>after</c> id stands.</summary>
    private enum AfterState
    {
        Unknown,
        Live,
        Done,
        Failed,
    }

    private CommandEntry DryRun(CommandEntry entry) => Before(entry) switch
    {
        null => End(entry, CommandEntryState.Checked, "dry-run", "every check passed; nothing was done"),
        { Hold: true } hold => End(entry, CommandEntryState.Checked, "dry-run", "would be held: " + hold.Name),
        { } refused => Refuse(entry, refused.Name, BeforeDetail(entry, refused.Name)),
    };

    private static string? Ownership(CommandEntry entry, string by, bool owner) => entry.Person || (!owner && entry.By != by) ? NotYours : null;

    /// <summary>True when a model's clear by <paramref name="by"/> takes <paramref name="entry"/> off: never a person's; the owner's takes every model's, any other writer only its own.</summary>
    private static bool Clears(CommandEntry entry, string by, bool owner) => !entry.Person && (owner || entry.By == by) && !FusedAsked(entry);

    /// <summary>True when <paramref name="entry"/> is fused into a lead that is asked of the dial and not ended: its work is the lead's compiled quest, so a cancel, a clear or a move of it is too late.</summary>
    private static bool FusedAsked(CommandEntry entry) => entry.FuseLead is { Final: false, Order: not null };

    /// <summary>True when a move by <paramref name="by"/> may not pass <paramref name="other"/>: a person's entry always, and for a writer that is not the owner every other writer's.</summary>
    private static bool Fences(CommandEntry other, string by, bool owner) => other.Person || (!owner && other.By != by);

    // ---------------------------------------------------------------------------------------------- acts

    /// <summary>
    /// Takes the first queued entry whose checks pass (M7 slice S3: held, not drained). Scanning from the head, an entry held by its checks stays queued (its name set only when the reason changes), an item whose earlier item
    /// of its group is not final is skipped unmarked (a ladder or den item excepted while those earlier items are only held: it starts the run they wait for), and any other refusal ends the entry and the scan starts again.
    /// Only a ladder or a den run passes while a head is held for the mode (and a home, done at once while she is not running), so the order is FIFO whenever she runs.
    /// </summary>
    private void StartNext()
    {
        while (Active is null && _queue.Count > 0)
        {
            SettleOrphans();
            CommandEntry? take = null;
            var popped = false;
            for (var i = 0; i < _queue.Count; i++)
            {
                var entry = _queue[i];
                if (entry.FuseLead is not null || WaitsForGroup(entry, i))
                {
                    continue; // a fused item is never taken by itself: its lead's compiled quest carries it
                }

                if (Before(entry) is not { } verdict)
                {
                    take = entry;
                    break;
                }

                if (verdict.Hold)
                {
                    MarkHeld(entry, verdict.Name);
                    continue;
                }

                LeaveAt(i);
                Refuse(entry, verdict.Name, BeforeDetail(entry, verdict.Name));
                popped = true;
                break;
            }

            if (popped)
            {
                continue;
            }

            if (take is null)
            {
                return;
            }

            Leave(take);
            if (take.Resumed && EndsAtResumedTake(take))
            {
                continue; // read first and ended (already, cut again, uncertain): the scan goes on
            }

            Active = take;
            take.Since = _dial.Now;
            Act(take);
        }
    }

    /// <summary>
    /// M7 slice S4 (B11, decision E5): a resumed entry (from the book, or put back after a cut) reads the world first at its take: a goal already true ends <c>done:already</c> with its evidence; else past its one retry it fails
    /// <c>&lt;token&gt;:cut-again</c>; else a kind whose effect cannot be read back fails <c>resume-uncertain</c>; else it is asked again.
    /// </summary>
    /// <returns>True when it ended here.</returns>
    private bool EndsAtResumedTake(CommandEntry entry)
    {
        if (Already(entry) is { } evidence)
        {
            End(entry, CommandEntryState.Done, AlreadyName, "read first: " + evidence);
            return true;
        }

        if (entry.Cuts > InstructionLimits.CutRetries)
        {
            End(entry, CommandEntryState.Failed, KindTokenOf(entry) + CutAgainSuffix, string.Create(CultureInfo.InvariantCulture, $"cut {entry.Cuts} time(s) while taken (a restart counts one): past its {InstructionLimits.CutRetries} retry (TODO(m7-cut-retries)) it is not taken again"));
            return true;
        }

        if (entry.MayHaveBegun && InstructionKinds.ForCommand(entry.Spec!.Name) is { Resume: ResumeKind.Uncertain })
        {
            _log.Warn(LogCategory, $"autopilot order: {entry.Label} ({entry.Id}): TODO(m7-resume-uncertain): a {entry.Spec.Name} cannot be read back from the world: it is not asked again");
            End(entry, CommandEntryState.Failed, ResumeUncertain, $"TODO(m7-resume-uncertain): whether its {entry.Spec.Name} took effect before the restart cannot be read from the world; it is not asked again");
            return true;
        }

        if (entry.FuseMembers is { } members)
        {
            // a resumed lead's fused items are read with it; one whose effect cannot be read back and that may have begun ends as a lone one would, and the scenario's take reads every other item's Already first
            foreach (var member in members)
            {
                if (!member.Final && member.MayHaveBegun && InstructionKinds.ForCommand(member.Spec!.Name) is { Resume: ResumeKind.Uncertain })
                {
                    _log.Warn(LogCategory, $"autopilot order: {member.Label} ({member.Id}), fused into {entry.Id}: TODO(m7-resume-uncertain): a {member.Spec.Name} cannot be read back from the world: it is not asked again");
                    Leave(member);
                    End(member, CommandEntryState.Failed, ResumeUncertain, $"TODO(m7-resume-uncertain): whether its {member.Spec.Name} took effect before it was cut cannot be read from the world; it is not asked again");
                }
            }

            _log.Info(LogCategory, $"autopilot order: {entry.Label} ({entry.Id}): its fused items ({string.Join(", ", UnitOf(entry).Skip(1).Select(m => m.Id))}) are read first at the take: each item's Already in the scenario leaves the plan when the world already shows it");
        }

        entry.Resumed = false;
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {entry.Label} ({entry.Id}): read first at its take: its goal is not already true (cuts {entry.Cuts}, attempts {entry.Attempts}): asked again"));
        return false;
    }

    /// <summary>
    /// What a resumed entry's goal reads now (decision E5), or null when it is not already true: a quest recorded done once, or completed since it was accepted; a trip-class order on a run it was never asked of that has made a
    /// trip (the start audit's own supply trip counts); her own rebuff with no line due; a home while she is not running; the ladder while the job runs. Her bot's rebuff has no read (it runs again); the den run is a proof (it
    /// runs once more).
    /// </summary>
    private string? Already(CommandEntry entry)
    {
        var spec = entry.Spec!;
        var args = entry.Request!.Args;
        var mode = _dial.Mode;
        var scenario = _dial.Scenario;
        switch (spec.Action)
        {
            case CommandAction.Home when mode != AutopilotMode.Running:
                return $"the autopilot is {mode.ToString().ToLowerInvariant()}: nothing runs to recall";
            case CommandAction.Ladder when mode == AutopilotMode.Running && _dial.Task == AutopilotTask.Job:
                return "the autopilot already runs the ladder's job";
            case CommandAction.Quest when scenario is not null:
                var key = args[0];
                if (scenario.QuestOrderRefusal(key) == DoneOnceToken)
                {
                    return $"the quest {key} is recorded done, and it runs once";
                }

                return entry.AcceptedUtc is { } since && scenario.QuestCompletedSince(key, since)
                    ? string.Create(CultureInfo.InvariantCulture, $"the quest {key} was completed since it was accepted ({since.UtcDateTime:u}): its timers record it")
                    : null;
            case CommandAction.Trip when SchoolAskOf(args) is { } school:
                return scenario?.SchoolAlready(school); // a trip the start made says nothing of a school: the book does
            case CommandAction.Trip when scenario is not null && !ReferenceEquals(entry.AskedOf, scenario) && scenario.TripsMade > 0:
                return string.Create(CultureInfo.InvariantCulture, $"the run in hand made {scenario.TripsMade} trip(s), and it was never asked this one (its start checks' own supply trip counts): the trip is made");
            case CommandAction.Rebuff when args.Count == 1 && args[0].Equals("bot", StringComparison.OrdinalIgnoreCase):
                _log.Info(LogCategory, $"autopilot order: {entry.Label} ({entry.Id}): TODO(m7-already-rebuff-bot): no read says the bot's lines are not due: it runs again");
                return null;
            case CommandAction.Rebuff when scenario?.RebuffLinesDue() == 0:
                return "none of her buff lines is under the re-buff margin";
            case CommandAction.Hunt when HuntLineOf(args) is { } hunt:
                // kills and minutes from the saved progress (their only record), her level and her pack from the world; the scenario's take reads the same through the lease
                return new HuntLease(entry.Id, args[0], hunt.Until, _dial.Utc, entry.SavedLease, hunt.Tries).Met(_dial.Level, HeldOf, out var met, scenario?.TaperTripUnder) ? met : null;
            case CommandAction.Villa when scenario is not null && VillaAskOf(entry) is { } villa:
                return scenario.VillaVerdict(entry.Id, villa) is { Answer: VillaOrderAnswer.Done } done ? done.Detail : null;
            case CommandAction.Retrieve or CommandAction.Discard when StorageAskOf(spec.Action, args) is { } storage:
                return StorageAlready(storage);
            default:
                return null;
        }
    }

    /// <summary>
    /// A retrieve or discard already true: she holds every piece it names (and for a discard, each is on the discard list already); then its end pins them or lists them as at a take (<see cref="SettleStorage"/>). Null otherwise.
    /// </summary>
    private string? StorageAlready(StorageAsk ask)
    {
        var held = ask.Guids.Select(g => (Guid: g, Held: _dial.Held(g))).ToList();
        if (held.Exists(h => h.Held is null) || (ask.Discard && _dial.Policy is { } policy && ask.Guids.Any(g => policy.Discards.All(d => d.Guid != g))))
        {
            return null;
        }

        return $"she holds every piece it names already: {string.Join(", ", held.Select(h => string.Create(CultureInfo.InvariantCulture, $"'{h.Held!.Value.Name}' 0x{h.Guid:X8}")))}{(ask.Discard ? ", each on the discard list" : string.Empty)}";
    }

    /// <summary>The entry's kind in a <c>cut-again</c> name (decision E14): the scenario order's own token (<c>trip</c>, <c>rebuff</c>, <c>rebuff-bot</c>, <c>quest:&lt;key&gt;</c>), <c>den</c>, or the command's name.</summary>
    private static string KindTokenOf(CommandEntry entry) => entry.Spec!.Action switch
    {
        CommandAction.Errand => "errand:" + ErrandKeyOf(entry), // as its scenario order names it (ScenarioOrder.KindToken)
        CommandAction.DenRun => "den",
        CommandAction.Hunt => "hunt:" + entry.Request!.Args[0], // as its scenario order names it, whether its end reads or not
        _ => OrderOf(entry)?.KindToken ?? entry.Spec.Name,
    };

    /// <summary>
    /// True when an earlier item of <paramref name="entry"/>'s group is not final (the items of a group start in order). A ladder or den item is the exception while its group's earlier items are only held for the run: the first of
    /// them still queued is held <c>not-running</c> or <c>not-job</c> (the scan runs from the head, so every later one waits behind it), and none is active or asked of the dial. It is what starts the run they wait for, so
    /// <c>[trip, ladder]</c> from done holds the trip, starts the run with the ladder and then takes the trip; any other item never overtakes. M7 slice S4 (the review): an earlier item held <c>resume</c>, <c>after:&lt;id&gt;</c> or
    /// <c>desk-closed</c> waits for something no run start gives, so a ladder or den item waits behind it too.
    /// </summary>
    private bool WaitsForGroup(CommandEntry entry, int index)
    {
        if (entry.Group is not { } group)
        {
            return false;
        }

        if (Active is { } active && active.Group == group && active.Item < entry.Item)
        {
            return true;
        }

        var startsTheRun = entry.Spec!.Action is CommandAction.Ladder or CommandAction.DenRun;
        for (var j = 0; j < index; j++)
        {
            if (_queue[j].Group == group && _queue[j].Item < entry.Item)
            {
                return !startsTheRun || _queue[j].Name is not (HeldNotRunning or HeldNotJob); // the first earlier item still queued decides
            }
        }

        return false;
    }

    /// <summary>Marks <paramref name="entry"/> held for <paramref name="why"/>, only when that is not already its name (no change, no line, no version).</summary>
    private void MarkHeld(CommandEntry entry, string why)
    {
        var name = why switch
        {
            NotRunningToken => HeldNotRunning,
            NotJobToken => HeldNotJob,
            ResumeHold => HeldResume,
            _ => HeldPrefix + why,
        };
        if (why == ResumeHold)
        {
            var wait = ResumeWaitOf(entry, _dial.Mode); // M7 slice S4: a resumed hold says again what it waits for when that changes (her guid, the run, the task, the audit, a trip owed)
            if (entry.Name == name && entry.ResumeWait == wait)
            {
                return;
            }

            entry.ResumeWait = wait;
        }
        else if (entry.Name == name)
        {
            return;
        }

        Set(entry, CommandEntryState.Queued, name, BeforeDetail(entry, why));
    }

    /// <summary>
    /// While an entry is active, a held entry whose hold is over reads <c>queued</c> again, and one held for another reason says so (each only on a change). M7 slice S4: a desk entry queued behind it is held
    /// <c>desk-closed</c> while the desk cannot follow it (the active one is never touched), and (the review) one whose <c>after</c> order is live reads <c>held:after:&lt;id&gt;</c>.
    /// </summary>
    private void RefreshHolds()
    {
        for (var i = 0; i < _queue.Count; i++)
        {
            var entry = _queue[i];
            if (entry.FuseLead is not null)
            {
                continue; // its lead's checks and holds stand for it
            }

            if (!entry.IsHeld)
            {
                MarkQueuedHold(entry);
                continue;
            }

            switch (Before(entry))
            {
                case null:
                    Set(entry, CommandEntryState.Queued, "queued", $"the hold is over: queued behind {Active?.Label ?? "the active order"}");
                    break;
                case { Hold: true } hold:
                    MarkHeld(entry, hold.Name);
                    break;
            }
        }
    }

    private void Act(CommandEntry entry)
    {
        var spec = entry.Spec!;
        if (spec.Action == CommandAction.Errand && EndsGoAlone(entry))
        {
            return; // the lead's go had no act left: nothing is asked
        }

        entry.Attempts++; // M7 slice S4: the stamps the book saves
        entry.StartedUtc = _dial.Utc;
        switch (spec.Action)
        {
            case CommandAction.Trip or CommandAction.Rebuff or CommandAction.Quest:
                AskOrder(entry, OrderOf(entry)!);
                break;
            case CommandAction.Errand when Claim(UnitOf(entry)) is { } refused:
                Finish(entry, CommandEntryState.Refused, refused.Name, refused.Detail + "; nothing was asked");
                break;
            case CommandAction.Errand:
                SayClaimWarnings(UnitOf(entry));
                AskOrder(entry, ErrandOrder(entry));
                break;
            case CommandAction.Home when _dial.Mode is var mode && mode != AutopilotMode.Running:
                // M7 slice S3: never held for the mode (it would wait for the next start and stop it): with no run going there is nothing to recall, so it is done at once and the queue goes on.
                Finish(entry, CommandEntryState.Done, AlreadyToken, mode == AutopilotMode.Stopping ? $"the run already stops ({_dial.LastDecision}): nothing more to recall" : $"the autopilot is {mode.ToString().ToLowerInvariant()}: nothing runs to recall");
                break;
            case CommandAction.Home:
                _dial.StopHome("order-" + entry.Id);
                Set(entry, CommandEntryState.Running, "recalling", "the run stops at its next safe point, recalls home and holds");
                break;
            case CommandAction.Ladder:
                AskTask(entry, AutopilotTask.Job);
                break;
            case CommandAction.DenRun:
                AskTask(entry, AutopilotTask.DenRun);
                break;
            case CommandAction.Hunt when _dial.Leases is null:
                Finish(entry, CommandEntryState.Failed, "no-lease-holder", "the dial has no lease holder, so a hunt's lease could not be watched (a fault in the host); nothing was asked");
                break;
            case CommandAction.Hunt when OrderOf(entry) is { } hunt:
                AskOrder(entry, hunt);
                break;
            case CommandAction.Villa when OrderOf(entry) is { } villa:
                AskOrder(entry, villa);
                break;
            case CommandAction.Retrieve or CommandAction.Discard when OrderOf(entry) is { } storage:
                AskOrder(entry, storage);
                break;
            case CommandAction.Hunt:
                _ = HuntLine.Parse([.. entry.Request!.Args.Skip(1)], out var refusal); // the row's line check refuses it first: here only a line its check let through
                var at = refusal!.IndexOf(": ", StringComparison.Ordinal);
                Finish(entry, CommandEntryState.Refused, refusal[..at], refusal[(at + 2)..]);
                break;
            default:
                Finish(entry, CommandEntryState.Failed, "no-act", $"the runner has no act for {spec.Action} (a fault in the registry)");
                break;
        }
    }

    /// <summary>
    /// The scenario order an entry asks (a trip, a rebuff, a quest, a hunt with its saved progress), or null for a kind the dial acts on itself and for a hunt whose end does not read; after a cut it is marked a retry (a quest's
    /// <c>set-aside</c> is skipped once).
    /// </summary>
    private static ScenarioOrder? OrderOf(CommandEntry entry)
    {
        var args = entry.Request!.Args;
        var retry = entry.Cuts > 0;
        return entry.Spec!.Action switch
        {
            CommandAction.Trip => new ScenarioOrder(entry.Id, ScenarioOrderKind.Trip) { Retry = retry, Learn = SchoolAskOf(args) },
            CommandAction.Rebuff => new ScenarioOrder(entry.Id, args.Count == 1 && args[0].Equals("bot", StringComparison.OrdinalIgnoreCase) ? ScenarioOrderKind.RebuffBot : ScenarioOrderKind.Rebuff) { Retry = retry },
            CommandAction.Quest => QuestOrder(entry, retry),
            CommandAction.Hunt when HuntLineOf(args) is { } hunt => new ScenarioOrder(entry.Id, ScenarioOrderKind.Hunt, args[0]) { Hunt = new HuntAsk(args[0], hunt.Until, entry.SavedLease, hunt.Tries), Retry = retry },
            CommandAction.Villa when VillaAskOf(entry) is { } villa => new ScenarioOrder(entry.Id, ScenarioOrderKind.Villa) { Villa = villa, Retry = retry },
            CommandAction.Retrieve or CommandAction.Discard when StorageAskOf(entry.Spec.Action, args) is { } storage =>
                new ScenarioOrder(entry.Id, storage.Discard ? ScenarioOrderKind.Discard : ScenarioOrderKind.Retrieve) { Storage = storage, Retry = retry },
            _ => null,
        };
    }

    private static ScenarioOrder QuestOrder(CommandEntry entry, bool retry)
    {
        var args = entry.Request!.Args;
        if (entry.Spec!.Name != "quest-step")
        {
            return new ScenarioOrder(entry.Id, ScenarioOrderKind.Quest, args[0]) { Retry = retry };
        }

        var count = QuestCatalog.All.First(q => q.Key == args[0]).Steps.Count;
        var from = int.Parse(args[1], NumberStyles.None, CultureInfo.InvariantCulture) - 1;
        return new ScenarioOrder(entry.Id, ScenarioOrderKind.Quest, args[0], string.Create(CultureInfo.InvariantCulture, $"{from}-{count - 1}")) { Retry = retry };
    }

    /// <summary>
    /// The scenario order of an errand lead (docs/instructions.md section 3, "Compiled errands"): its own item and its fused items not yet ended, in item order, under one compiled key (<see cref="ErrandCompiler.KeyOf"/>: the
    /// group and the lead's item, or the lone entry's id and 1); after a cut it is marked a retry.
    /// </summary>
    private static ScenarioOrder ErrandOrder(CommandEntry lead)
    {
        var key = ErrandKeyOf(lead);
        var items = UnitOf(lead).Select(e => new ErrandItem(e.Id, e.Spec!.Name, e.Request!.Args, e.Text, e.Person)).ToList();
        return new ScenarioOrder(lead.Id, ScenarioOrderKind.Errand, key) { Errand = new ErrandAsk(key, items), Retry = lead.Cuts > 0 };
    }

    /// <summary>
    /// The go rule read again at an errand lead's ask (every walk has a named reason, <see cref="Instructions.Kinds.Go.GroupRefusal"/>): an item of its unit may have ended before the lead was asked (a cancel, a clear, its
    /// life, <c>resume-uncertain</c> at the take, a line the book no longer reads), so each go of the unit whose next live item no longer acts in its place ends <c>cancelled:go-alone:no-purpose</c>, naming the item that left.
    /// </summary>
    /// <returns>True when the lead was that go: it ended, and nothing is asked.</returns>
    private bool EndsGoAlone(CommandEntry lead)
    {
        while (true)
        {
            var unit = UnitOf(lead);
            if (Instructions.Kinds.Go.GroupRefusal([.. unit.Select(e => new InstructItem(e.Item, e.Spec!.Name, e.Text, default))]) is not { } alone)
            {
                return false;
            }

            var go = unit.Find(e => e.Item == alone.Item)!;
            var left = (lead.FuseMembers ?? []).FirstOrDefault(m => m.Item > go.Item) is { Final: true } gone
                ? $"; item {gone.Id} ({gone.Spec!.Name}) ended {StateWord(gone.State)}:{gone.Name} before the go was asked"
                : string.Empty;
            var detail = alone.Detail + left + ": nothing is asked for it";
            _log.Warn(LogCategory, $"autopilot order: {go.Label} ({go.Id}): {alone.Refusal}: {detail}");
            if (ReferenceEquals(go, lead))
            {
                Finish(lead, CommandEntryState.Cancelled, alone.Refusal, detail);
                return true;
            }

            Leave(go);
            End(go, CommandEntryState.Cancelled, alone.Refusal, detail);
        }
    }

    /// <summary>An errand lead's compiled key: <c>order.&lt;group&gt;.&lt;its item&gt;</c>, or <c>order.&lt;its id&gt;.1</c> for a lone entry.</summary>
    private static string ErrandKeyOf(CommandEntry lead) => lead.Group is { } group ? ErrandCompiler.KeyOf(group, lead.Item) : ErrandCompiler.KeyOf(lead.Id, 1);

    /// <summary>An errand lead and its fused items not yet ended, in item order.</summary>
    private static List<CommandEntry> UnitOf(CommandEntry lead)
    {
        var unit = new List<CommandEntry> { lead };
        foreach (var member in lead.FuseMembers ?? [])
        {
            if (!member.Final)
            {
                unit.Add(member);
            }
        }

        return unit;
    }

    /// <summary>
    /// Marks the fusion of a group's items over <paramref name="entries"/> in item order: under <c>stop-group</c>, each run of adjacent town errand items is one compiled quest, its first the lead (a compiled quest
    /// stops at its first failed step, which is the group's own rule); under <c>next</c>, a go and the act that follows it are one, and every other item is its own (a lone go has no purpose).
    /// </summary>
    private void Fuse(IReadOnlyList<CommandEntry> entries, string onFail)
    {
        var i = 0;
        while (i < entries.Count)
        {
            var lead = entries[i];
            (lead.FuseLead, lead.FuseMembers) = (null, null);
            var end = i + 1;
            if (IsErrand(lead))
            {
                while (end < entries.Count && IsErrand(entries[end]) && entries[end].Item == entries[end - 1].Item + 1 && (onFail != OnFailNext || (end == i + 1 && lead.Spec!.Name == GoCommand && entries[end].Spec!.Name != GoCommand)))
                {
                    end++;
                }
            }

            if (end > i + 1)
            {
                var members = new List<CommandEntry>(end - i - 1);
                for (var j = i + 1; j < end; j++)
                {
                    (entries[j].FuseLead, entries[j].FuseMembers) = (lead, null);
                    members.Add(entries[j]);
                }

                lead.FuseMembers = members;
                _log.Info(LogCategory, $"autopilot order: {lead.Label} ({lead.Id}): {members.Count + 1} town errand items fused into one compiled quest, {ErrandKeyOf(lead)} ({string.Join(", ", members.Prepend(lead).Select(e => e.Id))}; on_fail {onFail})");
            }

            i = end;
        }
    }

    private static bool IsErrand(CommandEntry entry) => entry.Spec?.Action == CommandAction.Errand && !entry.Final;

    /// <summary>The order book's live items come back unfused: each group's fusion is marked again over its live items in item order, as at its submission.</summary>
    private void FuseBook()
    {
        foreach (var (_, members) in _groups)
        {
            var live = members.Where(m => !m.Final && _queue.Contains(m)).OrderBy(m => m.Item).ToList();
            if (live.Count > 0)
            {
                Fuse(live, live[0].OnFail);
            }
        }
    }

    /// <summary>
    /// A fused item whose lead ended without settling it (the lead refused or expired before it was asked, cut again, ended by a stop): one its lead never asked of the dial goes on by itself (its own compiled quest); one whose lead
    /// was asked ends with it, <c>cancelled:group-failed:&lt;lead&gt;</c> (under <c>stop-group</c> the lead's own end has done so already).
    /// </summary>
    private void SettleOrphans()
    {
        while (_queue.Find(e => e.FuseLead is { Final: true }) is { } orphan)
        {
            var lead = orphan.FuseLead!;
            if (lead.Attempts == 0)
            {
                orphan.FuseLead = null;
                _log.Info(LogCategory, $"autopilot order: {orphan.Label} ({orphan.Id}): its lead {lead.Id} ended {StateWord(lead.State)}:{lead.Name} before it was asked: it goes on by itself");
                continue;
            }

            Leave(orphan);
            End(orphan, CommandEntryState.Cancelled, GroupFailedPrefix + lead.Id, $"it was fused into {lead.Label} ({lead.Id}), which ended {StateWord(lead.State)}:{lead.Name}: its compiled quest is over");
        }
    }

    private void AskOrder(CommandEntry entry, ScenarioOrder order)
    {
        if (_dial.Scenario is not { } scenario)
        {
            Finish(entry, CommandEntryState.Refused, "not-running", "no run is in hand");
            return;
        }

        if (scenario.AskOrder(order) is { } refusal)
        {
            Finish(entry, CommandEntryState.Refused, refusal, (VillaDetail(entry) ?? StorageDetail(entry) ?? SchoolDetail(entry, refusal)) is { } why ? $"the run refused the order ({refusal}): {why}" : $"the run refused the order ({refusal})");
            return;
        }

        (entry.Order, entry.AskedOf) = (order, scenario);
        Set(entry, CommandEntryState.Waiting, "waiting", "check before passed: it waits for the next safe point" + ClaimSaid(entry));
    }

    private void AskTask(CommandEntry entry, AutopilotTask task)
    {
        var mode = _dial.Mode;
        if (mode == AutopilotMode.Running)
        {
            if (_dial.Task == task)
            {
                Finish(entry, CommandEntryState.Done, AlreadyToken, $"the autopilot already runs {task.Name}");
                return;
            }

            if (_dial.AskSeat(task, "order " + entry.Id + ": " + task.Name) is { } refusal)
            {
                Finish(entry, CommandEntryState.Refused, refusal, $"the re-seat with {task.Name} was refused ({refusal})");
                return;
            }

            entry.SeatsAt = _dial.Seats;
            Set(entry, CommandEntryState.Waiting, "waiting", $"a re-seat with {task.Name} waits for the next safe point (its counts are carried)");
            return;
        }

        if (_dial.UseTask(task) is { } why)
        {
            Finish(entry, CommandEntryState.Refused, "task-refused", why);
            return;
        }

        var line = _dial.Start(entry.Person);
        Set(entry, CommandEntryState.Waiting, "starting", line);
    }

    private CommandEntry StopNow(CommandEntry entry)
    {
        if (entry.Person)
        {
            var line = StopByPerson("/" + entry.Text);
            return End(entry, CommandEntryState.Done, "stopped", line);
        }

        var stop = StopAll(entry.By, "order-" + entry.Id); // M7 slice S3: a model's stop takes off the models' entries and is done either way; a person's stay, and so does the run while their order runs
        return End(entry, CommandEntryState.Done, stop.WasRunning ? "stopping" : stop.PersonRuns ? PersonOrderRuns : "stopped", stop.Line);
    }

    private CommandEntry ResumeNow(CommandEntry entry)
    {
        if (Before(entry) is { } refused)
        {
            return Refuse(entry, refused.Name, BeforeDetail(entry, refused.Name));
        }

        var line = _dial.Start(entry.Person);
        return _dial.Mode == AutopilotMode.Running ? End(entry, CommandEntryState.Done, "running", line) : End(entry, CommandEntryState.Failed, "not-resumed", line);
    }

    private CommandEntry PauseAsk(CommandEntry entry)
    {
        if (Before(entry) is { } refused)
        {
            return Refuse(entry, refused.Name, BeforeDetail(entry, refused.Name));
        }

        if (_pause is not null)
        {
            return Refuse(entry, "busy", $"{_pause.Label} already waits for its safe point");
        }

        _pause = entry;
        Set(entry, CommandEntryState.Waiting, "waiting", "the pause waits for the next safe point");
        return entry;
    }

    private void TickPause()
    {
        if (_pause is not { } pause)
        {
            return;
        }

        if (_dial.Mode != AutopilotMode.Running)
        {
            _pause = null;
            Finish(pause, CommandEntryState.Failed, "not-running", $"the autopilot became {_dial.Mode.ToString().ToLowerInvariant()} before a safe point");
            return;
        }

        if (_dial.Scenario?.SafePointNow != true)
        {
            if (_dial.Now - pause.Since > MaxWaitSeconds)
            {
                _pause = null;
                Finish(pause, CommandEntryState.Failed, "no-safe-point", string.Create(CultureInfo.InvariantCulture, $"no safe point came in {MaxWaitSeconds:0} s"));
            }

            return;
        }

        _pause = null;
        var stage = _dial.Scenario.Stage;
        var paused = _dial.PauseByOrder("order-" + pause.Id);
        Finish(pause, paused ? CommandEntryState.Done : CommandEntryState.Failed, paused ? "paused" : "not-paused", paused ? $"check after: she stands where she was ({stage}); /resume gives it back" : "the dial did not stop");
    }

    /// <summary>The kill switch empties the queue once each time it is turned on (it reads as on while the dial is halted, so it drops again only after it is off and on again).</summary>
    private void TickKillSwitch()
    {
        var on = _dial.KillSwitch;
        if (on && !_killSeen)
        {
            var n = DropAll(KillSwitchToken, "the kill switch is on", sparePersons: false);
            SaveNow(); // M7 slice S4: the empty book at once
            _ladderOwed = false;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: the kill switch is on: {n} order(s) taken off"));
        }

        _killSeen = on;
    }

    /// <summary>
    /// An item still queued or held past its life ends <c>expired</c> (all of them first taken off, so none is named for another's end). A taken hunt past its life is not cut: its lease's end is asked once, <c>expired</c>, and
    /// it ends at the next lull.
    /// </summary>
    private void TickLife()
    {
        if (Active is { Lease: { Steers: true, EndAsked: null } lease, LifeUtc: { } end } hunting && _dial.Utc >= end)
        {
            lease.AskEnd(ExpiredName, string.Create(CultureInfo.InvariantCulture, $"its life ended at {end.UtcDateTime:u} while it hunted (TODO(m7-item-life))"));
            _log.Info(LogCategory, $"autopilot order: {hunting.Label} ({hunting.Id}): its life ended while it hunted: its lease ends at the next lull, expired");
            NoteLease(hunting, lease);
        }

        List<(CommandEntry Entry, string Was)>? expired = null;
        DateTimeOffset? utc = null;
        for (var i = _queue.Count - 1; i >= 0; i--)
        {
            var entry = _queue[i];
            if (entry.LifeUtc is not { } life || FusedAsked(entry))
            {
                continue; // a fused item lives while its asked lead's compiled quest carries it: it ends from its lead's results; one whose lead is not asked is judged by its own life
            }

            utc ??= _dial.Utc;
            if (utc.Value >= life)
            {
                (expired ??= []).Add((entry, entry.Name));
                LeaveAt(i);
            }
        }

        if (expired is null)
        {
            return;
        }

        for (var i = expired.Count - 1; i >= 0; i--)
        {
            var (entry, was) = expired[i];
            End(entry, CommandEntryState.Cancelled, "expired", string.Create(CultureInfo.InvariantCulture, $"its life ended at {entry.LifeUtc!.Value.UtcDateTime:u} while it was {was} (TODO(m7-item-life))"));
        }
    }

    // ---------------------------------------------------------------------------------------------- watch

    private void Watch(CommandEntry entry)
    {
        if (entry.Lease is { } lease)
        {
            WatchLease(entry, lease);
            return;
        }

        if (entry.Order is { } order)
        {
            WatchOrder(entry, order);
            return;
        }

        var spec = entry.Spec!;
        var mode = _dial.Mode;
        switch (spec.Action)
        {
            case CommandAction.Home:
                if (mode == AutopilotMode.Done)
                {
                    Finish(entry, CommandEntryState.Done, "home", "check after: the run ended at its safe point (" + _dial.LastDecision + ")");
                }
                else if (mode is AutopilotMode.Interrupted or AutopilotMode.Halted or AutopilotMode.Off)
                {
                    Finish(entry, CommandEntryState.Failed, mode.ToString().ToLowerInvariant(), "the dial left the stop before it ended (" + _dial.LastDecision + ")");
                }

                break;
            case CommandAction.Ladder or CommandAction.DenRun:
                WatchTask(entry, spec.Action == CommandAction.Ladder ? AutopilotTask.Job : AutopilotTask.DenRun);
                break;
            default:
                Finish(entry, CommandEntryState.Failed, "no-arm", $"the runner has no watch for {spec.Action} (a fault in the runner)");
                break;
        }
    }

    private void WatchTask(CommandEntry entry, AutopilotTask task)
    {
        var mode = _dial.Mode;
        var begun = entry.SeatsAt >= 0 ? _dial.Seats > entry.SeatsAt && _dial.Task == task : mode == AutopilotMode.Running && _dial.Task == task;
        if (!entry.TaskBegun && begun)
        {
            entry.TaskBegun = true;
            if (task.Kind == AutopilotTaskKind.Job)
            {
                Finish(entry, CommandEntryState.Done, "ladder", "check after: the dial runs the ladder's loop (" + _dial.LastDecision + ")");
                return;
            }

            Set(entry, CommandEntryState.Running, "running", $"check after: the dial runs {task.Name}");
            return;
        }

        if (entry.TaskBegun)
        {
            if (mode is AutopilotMode.Interrupted or AutopilotMode.Halted)
            {
                Finish(entry, CommandEntryState.Failed, "stopped", $"the autopilot was {mode.ToString().ToLowerInvariant()} during {task.Name}");
            }

            return; // the end is claimed (ClaimEnd)
        }

        if (entry.SeatsAt >= 0 && mode != AutopilotMode.Running)
        {
            Finish(entry, CommandEntryState.Failed, "not-seated", $"the autopilot became {mode.ToString().ToLowerInvariant()} before the re-seat");
        }
        else if (entry.SeatsAt < 0 && _dial.Now - entry.Since > MaxStartSeconds)
        {
            Finish(entry, CommandEntryState.Failed, "not-started", "the dial did not run within the start's wait (" + _dial.LastDecision + ")");
        }
        else if (entry.SeatsAt >= 0 && _dial.Now - entry.Since > MaxWaitSeconds)
        {
            Finish(entry, CommandEntryState.Failed, "no-safe-point", "the re-seat found no safe point (" + _dial.LastDecision + ")");
        }
    }

    private void WatchOrder(CommandEntry entry, ScenarioOrder order)
    {
        if (order.TakenAt is not null && !entry.Taken)
        {
            MarkTaken(entry);
        }

        if (order.Ended)
        {
            if (order.Again)
            {
                PutBack(entry, $"{order.Outcome}: {order.Detail}: it goes back to the head of the queue and is read again"); // a villa order with no step done now, or one step of owned
                return;
            }

            var ok = order.State == ScenarioOrderState.Done;
            if (!ok && order.Cut)
            {
                CutLead(entry, order, order.Outcome ?? "failed"); // M7 slice S4: a cut the scenario named (a death, a reconnect, a survival leave): taken again once
                return;
            }

            if (order.Kind == ScenarioOrderKind.Errand)
            {
                SettleErrand(entry, order);
                return;
            }

            if (ok && order.Kind == ScenarioOrderKind.Hunt && order.Outcome?.StartsWith(LeaseArmedPrefix, StringComparison.Ordinal) == true)
            {
                TakeLease(entry, order);
                return;
            }

            var detail = WithWarnings(entry, order.Detail, order.Warnings);
            if (ok && entry.Request!.Then == CommandThen.Idle && _dial.Mode == AutopilotMode.Running)
            {
                _dial.StopHome("order-" + entry.Id + "-then-idle");
                detail += "; then idle: she recalls home and holds (/auto or /ladder to go on)";
            }

            Finish(entry, ok ? CommandEntryState.Done : CommandEntryState.Failed, order.Outcome ?? (ok ? "done" : "failed"), detail);
            return;
        }

        var mode = _dial.Mode;
        if (!ReferenceEquals(_dial.Scenario, entry.AskedOf))
        {
            if (order.State == ScenarioOrderState.Waiting && mode == AutopilotMode.Running && _dial.Scenario is { } fresh)
            {
                var again = new ScenarioOrder(order.Id, order.Kind, order.Arg, order.Steps) { Retry = order.Retry, Errand = order.Errand, Hunt = order.Hunt, Villa = order.Villa, Storage = order.Storage, Learn = order.Learn };
                if (fresh.AskOrder(again) is { } refusal)
                {
                    var why = $"the run was replaced ({_dial.LastDecision}) and the fresh run refused the order";
                    Finish(entry, CommandEntryState.Failed, refusal, VillaDetail(entry) is { } villa ? why + ": " + villa : why); // a villa refusal names its reason (the purchase's TODO) as every other road to it does
                    return;
                }

                (entry.Order, entry.AskedOf) = (again, fresh);
                _log.Info(LogCategory, $"autopilot order: {entry.Label} ({entry.Id}): the run was replaced ({_dial.LastDecision}); the order is asked of the fresh run");
                return;
            }

            if (order.State == ScenarioOrderState.Taken)
            {
                CutLead(entry, order, $"the run was replaced or ended after the order was taken ({mode.ToString().ToLowerInvariant()}: {_dial.LastDecision})"); // M7 slice S4: a cut, taken again once
                return;
            }

            // M7 slice S4 (decision E8): never taken, so nothing was cut: back at the queue's head, held until she runs again
            entry.AskedOf?.CancelOrder("the run was replaced or ended before its safe point");
            PutBack(entry, $"the run was replaced or ended before its safe point ({mode.ToString().ToLowerInvariant()}: {_dial.LastDecision}): it was not taken, so it goes back to the head of the queue");
            return;
        }

        if (mode != AutopilotMode.Running)
        {
            entry.AskedOf?.CancelOrder("the dial is " + mode.ToString().ToLowerInvariant());
            if (order.State == ScenarioOrderState.Waiting)
            {
                // M7 slice S4 (decision E8): a stop file, a window close, stop_here, a move-on's wait: an order not yet taken stays queued (and saved), held or refused by its checks; a taken one keeps its end below
                PutBack(entry, $"the autopilot is {mode.ToString().ToLowerInvariant()} ({_dial.LastDecision}) before its safe point: it was not taken, so it goes back to the head of the queue");
                return;
            }

            Finish(entry, CommandEntryState.Failed, mode == AutopilotMode.Stopping ? "stopping" : "stopped", $"the autopilot is {mode.ToString().ToLowerInvariant()} ({_dial.LastDecision})");
            return;
        }

        if (order.State == ScenarioOrderState.Taken && entry.State == CommandEntryState.Waiting)
        {
            Set(entry, CommandEntryState.Running, "taken", $"taken at the {order.TakenAt}: {order.Detail}");
            foreach (var member in UnitOf(entry).Skip(1))
            {
                Set(member, CommandEntryState.Running, FusedPrefix + entry.Id, $"fused into {entry.Label} ({entry.Id}): its compiled quest {order.Arg} carries this item; taken at the {order.TakenAt}");
            }
        }
        else if (order.State == ScenarioOrderState.Waiting && entry.State == CommandEntryState.Running)
        {
            Set(entry, CommandEntryState.Waiting, "waiting", order.Detail); // the way home first, or a cut take: it is taken again
            MembersBack(entry, $"its lead {entry.Id}'s order waits again ({order.Detail})");
        }
        else if (order.State == ScenarioOrderState.Waiting && !order.WentHome && _dial.Now - entry.Since > MaxWaitSeconds)
        {
            entry.AskedOf?.CancelOrder("no safe point");
            Finish(entry, CommandEntryState.Failed, "no-safe-point", string.Create(CultureInfo.InvariantCulture, $"no safe point came in {MaxWaitSeconds:0} s"));
        }
    }

    // ---------------------------------------------------------------------------------------------- the hunt's lease

    /// <summary>
    /// A hunt order ended at its take, <c>lease-armed:&lt;ground&gt;</c>: the entry keeps the lease the take armed and drops the order, so a run the lease's own rung move replaces never cuts it; it stays active, running, until the
    /// lease ends (<see cref="WatchLease"/>). Its report names the take's warnings.
    /// </summary>
    private void TakeLease(CommandEntry entry, ScenarioOrder order)
    {
        var ground = order.Hunt?.Ground ?? order.Arg;
        if (_dial.Leases?.Current is not { Steers: true } lease || lease.Id != entry.Id)
        {
            Finish(entry, CommandEntryState.Failed, $"failed:hunt:{ground}:lease-unread", $"the take ended {order.Outcome}, and the lease holder holds no lease of {entry.Id} that steers (a fault in the take): nothing is watched");
            return;
        }

        (entry.Lease, entry.Order, entry.AskedOf, entry.LeaseRevision, entry.TakeWarnings, entry.Taken) = (lease, null, null, lease.Revision, [.. order.Warnings], true);
        ClaimLease(entry);
        (entry.LeaseSaidWarnings, entry.LeaseSaidStep) = (SaidWarnings(entry, lease), FightSteps(lease));
        Set(entry, CommandEntryState.Running, order.Outcome!, WithWarnings(entry, order.Detail, entry.TakeWarnings));
    }

    /// <summary>
    /// The active hunt's watch, each frame: the lease's end ends the entry by its outcome (then the holder forgets it). A run that is off or stopping, or done outside a move-on's wait for its kits, ends it
    /// <c>failed:hunt:&lt;ground&gt;:run-ended</c>, the dial's last decision in its detail. A person's pause (interrupted) and the kill switch's halt end nothing here: the lease holds and counts nothing while no fight runs, its life
    /// still runs, and the stops end it by their own names (<see cref="DropAll"/>). Otherwise each move of the lease (<see cref="HuntLease.Revision"/>) writes the entry's name and detail again, so the book saves its progress.
    /// </summary>
    private void WatchLease(CommandEntry entry, HuntLease lease)
    {
        if (lease.Phase != LeasePhase.Ended && !ReferenceEquals(_dial.Leases?.Current, lease))
        {
            lease.End($"failed:hunt:{lease.Ground}:lease-lost", "the lease holder no longer holds this lease (a fault in its owner)", _log);
        }

        var mode = _dial.Mode;
        if (lease.Phase != LeasePhase.Ended && (mode is AutopilotMode.Off or AutopilotMode.Stopping || (mode == AutopilotMode.Done && !_dial.MoveOnWaiting)))
        {
            _dial.Leases!.Drop($"failed:hunt:{lease.Ground}:run-ended", $"the run ended outside a move-on ({mode.ToString().ToLowerInvariant()}: {_dial.LastDecision})", _log);
        }

        if (lease.Phase == LeasePhase.Ended)
        {
            EndByLease(entry, lease);
            return;
        }

        NoteLease(entry, lease);
    }

    /// <summary>
    /// Writes the running hunt's name and detail again when its lease moved: <c>lease-armed:&lt;ground&gt;</c>, <c>lease-on:&lt;ground&gt;</c>, or <c>lease-ending:&lt;end&gt;</c> once an end is asked. Every move reaches the entry
    /// and the order book; a chat line goes out only at a new name (a phase change, an end asked), a new or changed warning, or a new step of <see cref="InstructionLimits.LeaseProgressStep"/> of fight time, so a kill alone is
    /// silent.
    /// </summary>
    private void NoteLease(CommandEntry entry, HuntLease lease)
    {
        if (lease.Revision == entry.LeaseRevision)
        {
            return;
        }

        entry.LeaseRevision = lease.Revision;
        var name = lease.EndAsked is { } asked
            ? "lease-ending:" + (asked.StartsWith(CancelledPrefix, StringComparison.Ordinal) ? asked[CancelledPrefix.Length..] : asked)
            : (lease.Phase == LeasePhase.On ? "lease-on:" : LeaseArmedPrefix) + lease.Ground;
        _ = lease.Met(_dial.Level, HeldOf, out var evidence, _dial.Scenario?.TaperTripUnder);
        var detail = string.Create(CultureInfo.InvariantCulture, $"{evidence}; kills {lease.Kills} and fight {Math.Floor(lease.FightSeconds):0} s on {lease.Ground}");
        if (lease.Tries > 1)
        {
            detail += string.Create(CultureInfo.InvariantCulture, $"; tries {lease.Tries}, {lease.FailedTries} failed");
        }

        if (lease.EndAsked is { } end)
        {
            detail += $"; its end is asked ({end}: {lease.EndAskedWhy}): it ends at the next lull";
        }

        var said = entry.TakeWarnings.Concat(lease.Warnings).Distinct(StringComparer.Ordinal).ToList();
        var (warnings, steps) = (SaidWarnings(entry, lease), FightSteps(lease));
        var speak = name != entry.Name || warnings != entry.LeaseSaidWarnings || steps > entry.LeaseSaidStep || lease.FailedTries > entry.LeaseSaidFailed;
        if (speak)
        {
            (entry.LeaseSaidWarnings, entry.LeaseSaidStep, entry.LeaseSaidFailed) = (warnings, steps, lease.FailedTries);
        }

        Set(entry, CommandEntryState.Running, name, said.Count == 0 ? detail : detail + "; " + string.Join("; ", said.Select(w => "warning " + w)), say: speak);
    }

    private static string SaidWarnings(CommandEntry entry, HuntLease lease) => string.Join("; ", entry.TakeWarnings.Concat(lease.Warnings).Distinct(StringComparer.Ordinal));

    private static long FightSteps(HuntLease lease) => (long)Math.Floor(lease.FightSeconds / InstructionLimits.LeaseProgressStep.TotalSeconds);

    /// <summary>The hunt ends by its lease's outcome (its warnings named; a new one logged once), <c>then idle</c> recalls home after a done one as for every order, and the holder forgets the lease.</summary>
    private void EndByLease(CommandEntry entry, HuntLease lease)
    {
        var (state, name) = LeaseEndOf(lease.Outcome);
        var said = entry.TakeWarnings.Count == 0 ? string.Empty : "; " + string.Join("; ", entry.TakeWarnings.Select(w => "warning " + w));
        var detail = WithWarnings(entry, (lease.OutcomeDetail ?? "the lease ended") + said, [.. lease.Warnings.Except(entry.TakeWarnings, StringComparer.Ordinal)]);
        if (state == CommandEntryState.Done && entry.Request!.Then == CommandThen.Idle && _dial.Mode == AutopilotMode.Running)
        {
            _dial.StopHome("order-" + entry.Id + "-then-idle");
            detail += "; then idle: she recalls home and holds (/auto or /ladder to go on)";
        }

        entry.Lease = null;
        Finish(entry, state, name, detail);
        if (ReferenceEquals(_dial.Leases?.Current, lease))
        {
            _dial.Leases.Clear();
        }
    }

    /// <summary>
    /// A lease's end as the entry's: <c>done:&lt;name&gt;</c> is done and <c>cancelled:&lt;name&gt;</c> cancelled, each named by what follows (as <c>already</c> and a stop's name are); <c>expired</c> is cancelled <c>expired</c>, as an item's
    /// life ends it; any other end fails by its whole name, as a scenario order's failure does (<c>failed:hunt:&lt;ground&gt;:death</c>).
    /// </summary>
    private static (CommandEntryState State, string Name) LeaseEndOf(string? outcome) => outcome switch
    {
        null => (CommandEntryState.Failed, "failed:hunt:unnamed"),
        ExpiredName => (CommandEntryState.Cancelled, ExpiredName),
        _ when outcome.StartsWith(DonePrefix, StringComparison.Ordinal) => (CommandEntryState.Done, outcome[DonePrefix.Length..]),
        _ when outcome.StartsWith(CancelledPrefix, StringComparison.Ordinal) => (CommandEntryState.Cancelled, outcome[CancelledPrefix.Length..]),
        _ => (CommandEntryState.Failed, outcome),
    };

    /// <summary>A stop took the hunt's entry off: its lease ends now by <paramref name="outcome"/> and the holder forgets it, so no rung ask carries it again.</summary>
    private void ForgetLease(CommandEntry entry, string outcome, string why)
    {
        if (entry.Lease is not { } lease)
        {
            return;
        }

        entry.Lease = null;
        if (ReferenceEquals(_dial.Leases?.Current, lease))
        {
            _dial.Leases.Drop(outcome, why, _log);
            _dial.Leases.Clear();
        }
    }

    /// <summary>How many of a weenie she holds, from the run in hand (0 with none).</summary>
    private int HeldOf(uint wcid) => _dial.Scenario?.HeldCountOf(wcid) ?? 0;

    // ---------------------------------------------------------------------------------------------- answers

    private IReadOnlyList<string> Answer(CommandSpec spec, CommandRequest request) => spec.Action switch
    {
        CommandAction.Help => request.Args.Count == 1 ? HelpFor(request.Args[0]) : HelpAll(),
        CommandAction.Status => [Prefix + StatusLine()],
        CommandAction.Queue => [Prefix + QueueLine()],
        CommandAction.Cancel => [Prefix + CancelBy(request.Args.Count == 1 ? request.Args[0] : null)],
        _ => [Prefix + ClearQueue()],
    };

    private List<string> HelpAll()
    {
        var lines = new List<string> { Prefix + "orders (type /help <command> for one; a trailing 'then idle' holds her at home after it):" };
        foreach (var group in _registry.All.GroupBy(s => s.Group))
        {
            var built = group.Where(s => s.Built).Select(s => s.Name).ToList();
            var stubs = group.Where(s => !s.Built).Select(s => s.Name).ToList();
            lines.Add(Prefix + group.Key + ": " + (built.Count > 0 ? string.Join(", ", built) : "none built") + (stubs.Count > 0 ? "; not built yet: " + string.Join(", ", stubs) : string.Empty));
        }

        return lines;
    }

    private IReadOnlyList<string> HelpFor(string name)
    {
        if (_registry.Find(name.TrimStart('/')) is not { } spec)
        {
            return [Prefix + $"'{name}' is no command; /help lists them."];
        }

        return
        [
            Prefix + spec.Usage + (spec.Aliases is { Count: > 0 } a ? " (also /" + string.Join(", /", a) + ")" : string.Empty) + (spec.Built ? string.Empty : " - not built yet: TODO(" + spec.Todo + ")"),
            Prefix + spec.Help,
            Prefix + "checks before: " + spec.Before,
            Prefix + "after: " + spec.After,
        ];
    }

    /// <summary>The <c>/status</c> line (without the prefix).</summary>
    public string StatusLine()
    {
        var mode = _dial.Mode;
        var held = mode == AutopilotMode.Interrupted ? (_dial.PersonHold ? " (a person stopped it)" : _dial.InterruptedByOrder ? " (paused by an order)" : string.Empty) : string.Empty;
        var scenario = _dial.Scenario;
        var stage = scenario is null || mode == AutopilotMode.Off ? "-" : scenario.Stage;
        var holds = _queue.Count(e => e.IsHeld);
        return string.Create(CultureInfo.InvariantCulture, $"autopilot {mode.ToString().ToLowerInvariant()}{held}; task {_dial.Task.Name}; stage {stage}; level {_dial.Level}; ground {scenario?.Ground.Key ?? "-"}; order {(Active is { } a ? a.Label + " (" + a.Name + ")" : "none")}{(_pause is { } p ? "; " + p.Label + " waits" : string.Empty)}; queued {_queue.Count}{(holds > 0 ? $" ({holds} held)" : string.Empty)}; last: {_dial.LastDecision}");
    }

    private string QueueLine()
    {
        var active = Active is { } a ? $"{a.Label} ({a.Name}: {a.Detail})" : "none";
        var queued = _queue.Count == 0 ? "nothing queued" : "queued: " + string.Join(", ", _queue.Select(e => e.IsHeld ? e.Label + " (" + e.Name + ")" : e.Label));
        return $"active: {active}; {queued}{(_pause is { } p ? "; " + p.Label + " waits for a safe point" : string.Empty)}";
    }

    private string CancelBy(string? which)
    {
        var target = which is null ? LastOf(static _ => true) : FindLive(which);
        if (target is null)
        {
            return which is null ? "nothing to cancel." : $"no order {which} is queued or waiting.";
        }

        return Cancel(target, "cancelled by /cancel") switch
        {
            null => $"{target.Label} is cancelled.",
            AtLull => $"{target.Label} ends at the next lull ({AtLull}): its hunt stops there, and its report follows.",
            var refusal => $"{target.Label} cannot be cancelled ({refusal}: it was already taken).",
        };
    }

    /// <summary>A person's <c>/clear</c>: every queued entry is taken off except the fused items of a lead already asked, whose compiled quest carries their work (a cancel of one is too late).</summary>
    private string ClearQueue()
    {
        var gone = TakeOff(static e => !FusedAsked(e));
        foreach (var entry in gone)
        {
            End(entry, CommandEntryState.Cancelled, "cancelled", "cleared by /clear");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{gone.Count} queued order(s) taken off{StayWithLead()}{(Active is { } a ? "; " + a.Label + " stays" : string.Empty)}.");
    }

    /// <summary>The clause naming the queued items that stay with their asked lead (<c>; 2 stay with g.1, whose compiled quest carries them</c>), or empty.</summary>
    private string StayWithLead()
    {
        var stay = _queue.Where(FusedAsked).GroupBy(e => e.FuseLead!.Id).Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Count()} stay with {g.Key}, whose compiled quest carries them")).ToList();
        return stay.Count == 0 ? string.Empty : "; " + string.Join("; ", stay);
    }

    /// <summary>
    /// A model's <c>cancel</c> or <c>clear</c> line (the desk's command kind; M7 slice S3): the queue edit's own rule by the line's writer (<see cref="CancelItem"/> and <see cref="ClearBy"/>; the owner's <c>by</c> may touch any model's
    /// entry), never a person's entry (decision 1: the override is the person's /cancel and /clear). A dry run says what it would take off and changes nothing. A refusal ends the line refused by its name.
    /// </summary>
    private CommandEntry ModelEdit(CommandEntry entry, bool dryRun)
    {
        var by = entry.By;
        var owner = by == OwnerBy;
        var whose = owner ? "every model's" : by + "'s own";
        if (entry.Spec!.Action == CommandAction.Clear)
        {
            if (dryRun)
            {
                var would = _queue.Where(e => Clears(e, by, owner)).Select(e => e.Id).ToList();
                return AnswerLine(entry, string.Create(CultureInfo.InvariantCulture, $"would take off {would.Count} queued order(s){(would.Count > 0 ? " (" + string.Join(", ", would) + ")" : string.Empty)}: {whose}; a person's stay, and the active order; nothing was done"), check: true);
            }

            var n = ClearBy(by, owner);
            return AnswerLine(entry, string.Create(CultureInfo.InvariantCulture, $"{n} queued order(s) taken off ({whose}; a person's stay, and the active order)."), check: false);
        }

        var which = entry.Request!.Args.Count == 1 ? entry.Request.Args[0] : null;
        var target = which is null ? LastOf(e => Ownership(e, by, owner) is null) : FindLive(which);
        if (target is null)
        {
            return which is null
                ? AnswerLine(entry, $"nothing to cancel: {(owner ? "no model's entry" : "none of " + by + "'s entries")} is queued or waiting{(dryRun ? "; nothing was done" : string.Empty)}.", check: dryRun)
                : Refuse(entry, Ended(which) ? TooLate : UnknownOrder, $"no order {which} is queued or waiting");
        }

        if (Ownership(target, by, owner) is { } notYours)
        {
            return Refuse(entry, notYours, $"{target.Label} ({target.Id}) is {(target.Person ? "a person's" : target.By + "'s")}: a model cancels only {(owner ? "a model's entries" : "its own")}; only a person's /cancel takes a person's off");
        }

        if (dryRun)
        {
            return WouldCancel(target)
                ? AnswerLine(entry, $"would cancel {target.Label} ({target.Id}); nothing was done", check: true)
                : EndsAtLull(target)
                    ? AnswerLine(entry, $"would end {target.Label} ({target.Id}) at the next lull ({AtLull}); nothing was done", check: true)
                    : Refuse(entry, TooLate, $"{target.Label} ({target.Id}) was already taken and would run on");
        }

        return CancelOwned(target, by, owner) switch
        {
            null => AnswerLine(entry, $"{target.Label} is cancelled.", check: false),
            AtLull => AnswerLine(entry, $"{target.Label} ends at the next lull ({AtLull}): its hunt stops there, and its report follows.", check: false),
            var refusal => Refuse(entry, refusal, $"{target.Label} ({target.Id}) cannot be cancelled ({refusal}: it was already taken{(target.Group is null ? string.Empty : "; the rest of its group is taken off")})"),
        };
    }

    /// <summary>A person's <c>cancel</c> or <c>clear</c> as a dry run (no chat line makes one; kept safe all the same): today's rule, said and not done.</summary>
    private CommandEntry PersonEditDryRun(CommandEntry entry)
    {
        if (entry.Spec!.Action == CommandAction.Clear)
        {
            return AnswerLine(entry, string.Create(CultureInfo.InvariantCulture, $"would take off {_queue.Count(e => !FusedAsked(e))} queued order(s){StayWithLead()}; nothing was done"), check: true);
        }

        var which = entry.Request!.Args.Count == 1 ? entry.Request.Args[0] : null;
        return (which is null ? LastOf(static _ => true) : FindLive(which)) is { } target
            ? WouldCancel(target) ? AnswerLine(entry, $"would cancel {target.Label}; nothing was done", check: true)
                : EndsAtLull(target) ? AnswerLine(entry, $"would end {target.Label} at the next lull ({AtLull}); nothing was done", check: true)
                : Refuse(entry, TooLate, $"{target.Label} was already taken")
            : AnswerLine(entry, which is null ? "nothing to cancel; nothing was done." : $"no order {which} is queued or waiting; nothing was done.", check: true);
    }

    /// <summary>An answered line's end: answered, or checked for a dry run (neither is kept in the history).</summary>
    private CommandEntry AnswerLine(CommandEntry entry, string text, bool check)
    {
        entry.Lines = [Prefix + text];
        return End(entry, check ? CommandEntryState.Checked : CommandEntryState.Answered, check ? "dry-run" : entry.Spec!.Name, entry.Lines[0], lines: entry.Lines);
    }

    /// <summary>True when <see cref="Cancel"/> would take <paramref name="entry"/> off (queued, held, a pause, or the active one still waiting for its safe point with no re-seat asked).</summary>
    private bool WouldCancel(CommandEntry entry) =>
        !entry.Final && !FusedAsked(entry) && (_queue.Contains(entry) ||ReferenceEquals(entry, _pause) || (ReferenceEquals(entry, Active) && entry.State == CommandEntryState.Waiting && entry.SeatsAt < 0));

    /// <summary>True when <see cref="Cancel"/> would answer <see cref="AtLull"/> for <paramref name="entry"/>: the active hunt, its lease still steering.</summary>
    private bool EndsAtLull(CommandEntry entry) => ReferenceEquals(entry, Active) && entry.Lease is { Steers: true };

    /// <summary>The newest live entry <paramref name="which"/> names: the last queued one, else the pause, else the active one; null when none.</summary>
    private CommandEntry? LastOf(Func<CommandEntry, bool> which)
    {
        for (var i = _queue.Count - 1; i >= 0; i--)
        {
            if (which(_queue[i]))
            {
                return _queue[i];
            }
        }

        return _pause is { } pause && which(pause) ? pause : Active is { } active && which(active) ? active : null;
    }

    /// <summary>The live entry (queued, active or paused) whose id is <paramref name="which"/>, or whose number is (with or without its <c>#</c>).</summary>
    private CommandEntry? FindLive(string which)
    {
        var number = which.TrimStart('#');
        return _queue.Concat(Active is null ? [] : [Active]).Concat(_pause is null ? [] : [_pause]).FirstOrDefault(e => e.Id == which || e.Number.ToString(CultureInfo.InvariantCulture) == number);
    }

    // ---------------------------------------------------------------------------------------------- bookkeeping

    private void Join(CommandEntry entry)
    {
        _queue.Add(entry);
        entry.Joined = true;
        entry.AcceptedUtc = _dial.Utc; // M7 slice S4: the stamp the book saves
        MembershipVersion++;
    }

    private bool Leave(CommandEntry entry)
    {
        if (!_queue.Remove(entry))
        {
            return false;
        }

        MembershipVersion++;
        return true;
    }

    private void LeaveAt(int index)
    {
        _queue.RemoveAt(index);
        MembershipVersion++;
    }

    /// <summary>Takes every queued entry <paramref name="which"/> names off the queue, in its order, before any is ended (so no end is named for another's).</summary>
    private List<CommandEntry> TakeOff(Func<CommandEntry, bool> which)
    {
        var gone = new List<CommandEntry>();
        for (var i = 0; i < _queue.Count;)
        {
            if (which(_queue[i]))
            {
                gone.Add(_queue[i]);
                LeaveAt(i);
            }
            else
            {
                i++;
            }
        }

        return gone;
    }

    /// <summary>The live entry (queued, held, active or paused) whose id is <paramref name="id"/>, or null.</summary>
    private CommandEntry? Live(string id)
    {
        foreach (var entry in _queue)
        {
            if (entry.Id == id)
            {
                return entry;
            }
        }

        if (Active is { } active && active.Id == id)
        {
            return active;
        }

        return _pause is { } pause && pause.Id == id ? pause : null;
    }

    private bool Ended(string id) => _history.Exists(h => h.Id == id);

    /// <summary>
    /// Ends every entry (or, with <paramref name="sparePersons"/>, every one that is not a person's): the queued and held ones and a pause are cancelled, the active one is taken back (cancelled, or failed when it was taken);
    /// each is named <paramref name="name"/>. A fused item of the taken active lead is part of the taken work: it fails with the lead when the compiled quest had reached its steps (<see cref="TakenMemberEnd"/>), and is
    /// cancelled when it had not.
    /// </summary>
    /// <returns>How many it ended.</returns>
    private int DropAll(string name, string why, bool sparePersons)
    {
        (CommandEntry Lead, ScenarioOrder Order)? takenLead = Active is { State: CommandEntryState.Running, Order: { } order } lead && !(sparePersons && lead.Person) ? (lead, order) : null;
        var gone = TakeOff(e => !(sparePersons && e.Person));
        foreach (var entry in gone)
        {
            if (takenLead is { } t && ReferenceEquals(entry.FuseLead, t.Lead))
            {
                var (state, detail) = TakenMemberEnd(entry, t.Order, why);
                End(entry, state, name, detail);
                continue;
            }

            End(entry, CommandEntryState.Cancelled, name, why);
        }

        var n = gone.Count;
        if (_pause is { } pause && !(sparePersons && pause.Person))
        {
            _pause = null;
            End(pause, CommandEntryState.Cancelled, name, why);
            n++;
        }

        if (Active is { } active && !(sparePersons && active.Person))
        {
            active.AskedOf?.CancelOrder(why);
            var taken = active.State == CommandEntryState.Running && active.Lease is null; // a lease has no station in flight: a stop takes nothing half done, so it is cancelled
            ForgetLease(active, CancelledPrefix + name, why);
            Active = null;
            End(active, taken ? CommandEntryState.Failed : CommandEntryState.Cancelled, name, why);
            n++;
        }

        return n;
    }

    /// <summary>
    /// How a fused item of a taken lead ends when a stop or the kill switch takes the work back: failed when the compiled quest had reached its steps (passed, or one under way: what it did is not read back), cancelled when it
    /// had not; the detail names its steps and the step the quest stood in.
    /// </summary>
    private static (CommandEntryState State, string Detail) TakenMemberEnd(CommandEntry member, ScenarioOrder order, string why)
    {
        var at = order.ShownStep is { } shown ? string.Create(CultureInfo.InvariantCulture, $"step {shown + 1} of {order.Plan?.Steps.Count.ToString(CultureInfo.InvariantCulture) ?? "?"}") : "no step yet";
        var span = order.Map?.FirstOrDefault(m => m.ItemId == member.Id) is { ItemId: not null } steps
            ? steps.First > steps.Last ? "it had no step (already true at the take)" : string.Create(CultureInfo.InvariantCulture, $"its steps {steps.First}-{steps.Last}")
            : "its steps (the order names no step map)";
        return Reached(order, member.Id) switch
        {
            StepsReached.Passed => (CommandEntryState.Failed, $"{why}: stopped mid-errand: {span} passed before the quest stood at {at}; its proof was not read"),
            StepsReached.UnderWay => (CommandEntryState.Failed, $"{why}: stopped mid-errand: {span} were under way at {at}"),
            StepsReached.Unknown => (CommandEntryState.Failed, $"{why}: stopped mid-errand at {at}: {span} cannot be told from the rest, so it may have begun"),
            _ => (CommandEntryState.Cancelled, $"{why}: {span} were not reached (the quest stood at {at}): nothing of it began"),
        };
    }

    /// <summary>Ends the items of <paramref name="entry"/>'s group still queued after it, named <paramref name="prefix"/> and its id.</summary>
    private void EndGroupRest(CommandEntry entry, string prefix, string why)
    {
        if (entry.Group is not { } group)
        {
            return;
        }

        var rest = TakeOff(e => e.Group == group && e.Item > entry.Item);
        foreach (var later in rest)
        {
            End(later, CommandEntryState.Cancelled, prefix + entry.Id, why);
        }
    }

    /// <summary>
    /// M7 slice S4 (B12, docs/instructions.md section 4, the one named recovery): the active entry's work was cut while taken. Past its <see cref="InstructionLimits.CutRetries"/> retry it fails <c>&lt;token&gt;:cut-again</c>; else
    /// it goes back to the queue's head, resumed: held <c>resume</c> until the run's start checks, then read first at its take (<c>done:already</c>) or asked again.
    /// </summary>
    private void CutOnce(CommandEntry entry, ScenarioOrder order, string why)
    {
        entry.Cuts++;
        if (entry.Cuts > InstructionLimits.CutRetries)
        {
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {entry.Label} ({entry.Id}): cut {entry.Cuts} ({why}): past its one retry (TODO(m7-cut-retries)): it fails {order.KindToken}{CutAgainSuffix}"));
            Finish(entry, CommandEntryState.Failed, order.KindToken + CutAgainSuffix, $"cut again ({why}) after its one retry (TODO(m7-cut-retries)): it is not taken again");
            return;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"autopilot order: {entry.Label} ({entry.Id}): cut {entry.Cuts} ({why}): back at the head of the queue, taken again once after the run's start checks with the world read first"));
        entry.Resumed = true;
        PutBack(entry, $"cut ({why}): taken again once, the world read first");
    }

    /// <summary>
    /// <see cref="CutOnce"/> for an order's entry, with its fused items: while the lead goes back for its one retry they go back to the queue with it, resumed (the scenario's take reads each item's Already first, and
    /// recompiles the rest); past its retry the lead's end takes them with it. Each item of the unit whose first step the quest had reached (<see cref="Reached"/>) may have begun: a fused one counts the cut too, so the book keeps it.
    /// </summary>
    private void CutLead(CommandEntry entry, ScenarioOrder order, string why)
    {
        entry.MayHaveBegun |= Reached(order, entry.Id) != StepsReached.No;
        CutOnce(entry, order, why);
        if (entry.Final)
        {
            return; // cut again: under stop-group its end cancelled its fused items; under next SettleOrphans does
        }

        foreach (var member in UnitOf(entry).Skip(1))
        {
            member.Resumed = true;
            if (Reached(order, member.Id) != StepsReached.No)
            {
                member.MayHaveBegun = true;
                member.Cuts++;
            }
        }

        MembersBack(entry, $"its lead {entry.Id} was cut ({why}): taken again with it once, the world read first");
    }

    /// <summary>How far a taken errand's compiled quest came through one item's steps.</summary>
    private enum StepsReached
    {
        /// <summary>The quest never stood in its steps (or it had none: already true at the take).</summary>
        No,

        /// <summary>The quest stood in one of its steps: its work may have begun.</summary>
        UnderWay,

        /// <summary>The quest stood past its last step: its steps passed.</summary>
        Passed,

        /// <summary>The order names no step map for it: it may have begun.</summary>
        Unknown,
    }

    /// <summary>
    /// How far <paramref name="order"/>'s compiled quest came through item <paramref name="id"/>'s steps: its step map (<see cref="ScenarioOrder.Map"/>) against the furthest step the scenario saw the quest run stand in
    /// (<see cref="ScenarioOrder.ShownStep"/>; null when it stood in none). An order with no map whose quest was seen in a step is <see cref="StepsReached.Unknown"/>.
    /// </summary>
    private static StepsReached Reached(ScenarioOrder order, string id)
    {
        if (order.ShownStep is not { } at)
        {
            return StepsReached.No;
        }

        if (order.Map?.FirstOrDefault(m => m.ItemId == id) is not { ItemId: not null } steps)
        {
            return StepsReached.Unknown;
        }

        return steps.First > steps.Last || at < steps.First ? StepsReached.No : at > steps.Last ? StepsReached.Passed : StepsReached.UnderWay;
    }

    /// <summary>The fused items of <paramref name="lead"/> read <c>queued</c> again (its order waits again, or it was put back), each saying why; their state is never set by their own checks.</summary>
    private void MembersBack(CommandEntry lead, string why)
    {
        foreach (var member in UnitOf(lead).Skip(1))
        {
            if (member.State != CommandEntryState.Queued || member.Name != "queued")
            {
                Set(member, CommandEntryState.Queued, "queued", why);
            }
        }
    }

    /// <summary>
    /// An errand lead's order ended: each item ends from its own result (<see cref="ScenarioOrder.Results"/>), the fused items in item order and then the lead. An item done (or already true) ends done
    /// by its result's name; the item that failed (the first result not done that is not <see cref="AutopilotScenario.NotReachedName"/>: a take's refusal names the items around the refused one not-reached) ends first, by its token
    /// (<c>refused</c> when the take refused it, else <c>failed</c>), and its end's group rule cancels what follows it (<c>cancelled:group-failed:&lt;id&gt;</c>); an item the quest never reached, the lead among them, or one with no
    /// result while the order failed, ends <c>cancelled:group-failed:&lt;the item that failed&gt;</c>. Each item's report names every warning its result carries, the lead's also the order's own (<see cref="WithWarnings"/>).
    /// </summary>
    private void SettleErrand(CommandEntry lead, ScenarioOrder order)
    {
        var ok = order.State == ScenarioOrderState.Done;
        var refused = order.Outcome?.StartsWith("refused:", StringComparison.Ordinal) == true;
        var results = order.Results;
        var unit = UnitOf(lead);
        var failed = (unit.Find(e => ResultOf(results, e.Id) is { Done: false } r && r.Name != AutopilotScenario.NotReachedName) ?? unit.Find(e => ResultOf(results, e.Id) is { Done: false }))?.Id ?? (ok ? null : lead.Id);
        var tail = $"the compiled errand {order.Arg}: {order.Outcome}";
        var failState = refused ? CommandEntryState.Refused : CommandEntryState.Failed;
        if (failed == lead.Id)
        {
            FinishLead(lead, order, ok, failState, tail); // its end's group rule cancels its fused items under stop-group, named by it
        }
        else if (unit.Find(e => e.Id == failed) is { } culprit && ResultOf(results, culprit.Id) is { } blamed)
        {
            Leave(culprit);
            End(culprit, failState, blamed.Name, WithWarnings(culprit, blamed.Detail + "; " + tail, blamed.Warnings)); // first, so its group rule and the items before it are named by it
        }

        foreach (var member in unit.Skip(1))
        {
            if (member.Final)
            {
                continue; // ended by an earlier item's group rule
            }

            Leave(member);
            var result = ResultOf(results, member.Id);
            if (result is { Done: true })
            {
                End(member, CommandEntryState.Done, result.Name, WithWarnings(member, result.Detail + "; " + tail, result.Warnings));
            }
            else if (result is null && ok)
            {
                _log.Warn(LogCategory, $"autopilot order: {member.Label} ({member.Id}): TODO(m7-s5-errand-results-unread): the compiled errand {order.Arg} ended done and named no result for it");
                End(member, CommandEntryState.Failed, ResultsUnread, $"TODO(m7-s5-errand-results-unread): the compiled errand ended done and named no result for this item; {tail}");
            }
            else
            {
                End(member, CommandEntryState.Cancelled, GroupFailedPrefix + (failed ?? lead.Id), WithWarnings(member, $"{(result is null ? "no result was named for it" : $"{result.Name}: {result.Detail}")}; item {failed ?? lead.Id} failed first; {tail}", result?.Warnings));
            }
        }

        if (lead.Final)
        {
            return;
        }

        if (failed is not null && ResultOf(results, lead.Id) is { Done: false } own)
        {
            Finish(lead, CommandEntryState.Cancelled, GroupFailedPrefix + failed, WithWarnings(lead, $"{own.Name}: {own.Detail}; item {failed} failed first; {tail}", (own.Warnings ?? []).Concat(order.Warnings).ToList())); // a later item failed first: the lead's own steps were never reached
            return;
        }

        FinishLead(lead, order, ok, failState, tail);
    }

    /// <summary>The errand lead's own end: by its own item's result when one was named, else by the order's outcome; then idle recalls home after a done lead, as for every order.</summary>
    private void FinishLead(CommandEntry lead, ScenarioOrder order, bool ok, CommandEntryState failState, string tail)
    {
        var own = ResultOf(order.Results, lead.Id);
        var done = own?.Done ?? ok;
        var name = own?.Name ?? order.Outcome ?? (ok ? "done" : "failed");
        var warnings = (own?.Warnings ?? []).Concat(order.Warnings).ToList();
        var detail = WithWarnings(lead, own is null ? order.Detail : own.Detail + "; " + tail, warnings);
        if (done && ok && lead.Request!.Then == CommandThen.Idle && _dial.Mode == AutopilotMode.Running)
        {
            _dial.StopHome("order-" + lead.Id + "-then-idle");
            detail += "; then idle: she recalls home and holds (/auto or /ladder to go on)";
        }

        Finish(lead, done ? CommandEntryState.Done : failState, name, detail);
    }

    private static ErrandItemResult? ResultOf(IReadOnlyList<ErrandItemResult>? results, string id) => results?.FirstOrDefault(r => r.Id == id);

    /// <summary>
    /// The owner's ruling 5: every risk an order ran past reaches its item's report, <paramref name="detail"/> followed by <c>warning &lt;token&gt;: &lt;detail&gt;</c> for each, in order; and one warning line each in the log, naming the
    /// item.
    /// </summary>
    private string WithWarnings(CommandEntry entry, string detail, IReadOnlyList<string>? warnings)
    {
        if (warnings is not { Count: > 0 })
        {
            return detail;
        }

        foreach (var warning in warnings)
        {
            _log.Warn(LogCategory, $"autopilot order: {entry.Label} ({entry.Id}): warning {warning}");
        }

        return detail + "; " + string.Join("; ", warnings.Select(w => "warning " + w));
    }

    /// <summary>M7 slice S4: puts the active entry back at the queue's head, its order dropped (a new one is asked at its next take), and says why; the scan then holds or takes it.</summary>
    private void PutBack(CommandEntry entry, string why)
    {
        Active = null;
        entry.Order = null;
        _queue.Insert(0, entry);
        MembershipVersion++;
        Set(entry, CommandEntryState.Queued, "queued", why);
    }

    private void Finish(CommandEntry entry, CommandEntryState state, string name, string detail)
    {
        if (ReferenceEquals(Active, entry))
        {
            Active = null;
        }

        End(entry, state, name, detail);
    }

    private CommandEntry Refuse(CommandEntry entry, string name, string detail) => End(entry, CommandEntryState.Refused, name, detail);

    private void Set(CommandEntry entry, CommandEntryState state, string name, string detail, bool say = true)
    {
        (entry.State, entry.Name, entry.Detail) = (state, name, detail);
        entry.Version++;
        QueueVersion++;
        if (say)
        {
            Say(entry, $"{name}: {detail}");
        }

        Changed?.Invoke(entry);
    }

    /// <summary>
    /// The one way to a final state: the line, the history (not for answers, nor for any dry run's end, nor with <paramref name="keep"/> false: another character's saved orders, M7 slice S4), <see cref="Changed"/>, and for an item
    /// of a <c>stop-group</c> group that did not end done, the rest of its group.
    /// </summary>
    private CommandEntry End(CommandEntry entry, CommandEntryState state, string name, string detail, IReadOnlyList<string>? lines = null, bool keep = true)
    {
        if (entry.Final)
        {
            _log.Warn(LogCategory, $"autopilot order: {entry.Label}: asked to end {state.ToString().ToLowerInvariant()}:{name} after it ended {entry.State.ToString().ToLowerInvariant()}:{entry.Name}; kept as it was (a fault in the runner)");
            return entry;
        }

        if (ClaimSaid(entry) is { Length: > 0 } said && !detail.Contains(said, StringComparison.Ordinal))
        {
            detail += said; // a risk its claims ran past is named at every end
        }

        detail += SettleStorage(entry, state); // a retrieve pins, and a discard lists, each piece it ends holding

        (entry.State, entry.Name, entry.Detail) = (state, name, detail);
        entry.Version++;
        QueueVersion++;
        WithdrawClaims(entry, state);
        if (lines is not null)
        {
            _log.Info(LogCategory, $"autopilot order: {entry.Label}: answered: {detail}");
            foreach (var line in lines)
            {
                RaiseLine(line, entry);
            }
        }
        else
        {
            var word = state.ToString().ToLowerInvariant();
            Say(entry, name == word ? $"{word}: {detail}" : $"{word}: {name}: {detail}", warn: state is CommandEntryState.Failed or CommandEntryState.Refused);
        }

        if (keep && state is not (CommandEntryState.Answered or CommandEntryState.Checked) && !entry.DryRun) // a dry run is never kept, refused or checked
        {
            _history.Add(new CommandHistoryEntry(entry.Id, entry.Spec?.Name, entry.Group, entry.By, state, name, _dial.Utc));
            if (_history.Count > InstructionLimits.HistoryCap)
            {
                _history.RemoveAt(0);
            }
        }

        Changed?.Invoke(entry);
        if (entry.Joined && state != CommandEntryState.Done && entry.OnFail == OnFailStopGroup)
        {
            EndGroupRest(entry, "group-failed:", string.Create(CultureInfo.InvariantCulture, $"item {entry.Item} ({entry.Id}) of the group ended {state.ToString().ToLowerInvariant()}:{name}, and the group stops on a failure"));
        }

        if (entry.Joined && !entry.DryRun)
        {
            ReleaseAfter(entry); // M7 slice S4 (the review): what came after it is released or refused at its end
        }

        return entry;
    }

    private void Say(CommandEntry entry, string text, bool warn = false)
    {
        var line = $"order {entry.Label}: {text}";
        if (warn)
        {
            _log.Warn(LogCategory, "autopilot " + line);
        }
        else
        {
            _log.Info(LogCategory, "autopilot " + line);
        }

        RaiseLine(Prefix + line, entry);
    }
}

using System.Collections.Concurrent;
using System.Text.Json;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>
/// The file work the host supplies (the client does no file I/O: <c>ArchitectureTests</c>). Relative paths use forward slashes. Called only on the spool's own thread. A failure is an <see cref="IOException"/> or an
/// <see cref="UnauthorizedAccessException"/>, which the spool retries and, if it lasts, names.
/// </summary>
public interface ISteerDisk
{
    /// <summary>The names of the inbox's finished files (<c>*.json</c>; a <c>.tmp</c> is still being written).</summary>
    IReadOnlyList<string> InboxNames();

    /// <summary>An inbox file's size in bytes.</summary>
    /// <param name="name">The file's name.</param>
    long InboxSize(string name);

    /// <summary>When an inbox file was last written.</summary>
    /// <param name="name">The file's name.</param>
    DateTimeOffset InboxWritten(string name);

    /// <summary>An inbox file's bytes.</summary>
    /// <param name="name">The file's name.</param>
    byte[] ReadInbox(string name);

    /// <summary>Moves an inbox file to <c>taken\</c>.</summary>
    /// <param name="name">The file's name.</param>
    void TakeInbox(string name);

    /// <summary>True when <c>outbox\&lt;id&gt;.json</c> exists.</summary>
    /// <param name="id">The order's id.</param>
    bool HasReport(string id);

    /// <summary>Replaces a file in one step, so a reader sees the old text or the new (a temporary file, then a move over the old one).</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="text">The new text.</param>
    void Replace(string path, string text);

    /// <summary>Adds to the end of a file.</summary>
    /// <param name="path">The relative path.</param>
    /// <param name="text">The text.</param>
    void Append(string path, string text);

    /// <summary>Renames a file aside and never deletes it; nothing happens when it is absent.</summary>
    /// <param name="path">The relative path.</param>
    void SetAside(string path);

    /// <summary>The reports in <c>outbox\</c>, each with when it was last written (from the directory listing, no file is opened).</summary>
    IReadOnlyList<SteerReportStamp> ReportStamps();

    /// <summary>Deletes <c>outbox\&lt;id&gt;.json</c>; nothing happens when it is absent.</summary>
    /// <param name="id">The order's id.</param>
    void DeleteReport(string id);

    /// <summary>A report's text.</summary>
    /// <param name="id">The order's id.</param>
    string ReadReport(string id);
}

/// <summary>One report in <c>outbox\</c> as the directory lists it.</summary>
/// <param name="Id">The order's id (the file's name without <c>.json</c>).</param>
/// <param name="Written">When the file was last written.</param>
public readonly record struct SteerReportStamp(string Id, DateTimeOffset Written);

/// <summary>One inbox file as the spool read it, handed to the game thread.</summary>
/// <param name="FileName">The inbox file's name.</param>
/// <param name="Id">The order's id from the file's name; null when the name is not of the form.</param>
/// <param name="Order">The order; null when refused or a duplicate.</param>
/// <param name="Refusal">The refusal's name; null when not refused.</param>
/// <param name="Detail">The refusal in words.</param>
/// <param name="Kind">The kind when it could be read.</param>
/// <param name="Duplicate">True when the id already has a report: the earlier report stands and nothing acts.</param>
public readonly record struct SteerInbound(string FileName, string? Id, SteerOrder? Order, string? Refusal, string Detail, string? Kind, bool Duplicate = false);

/// <summary>What the game thread asks the spool to write.</summary>
public enum SteerWriteKind
{
    /// <summary>Replace a file in one step.</summary>
    Replace,

    /// <summary>Add to the end of a file.</summary>
    Append,

    /// <summary>Move an answered inbox file to <c>taken\</c>.</summary>
    Take,

    /// <summary>Rename a file aside.</summary>
    SetAside,
}

/// <summary>
/// M7 slice S4 (the review): what a closed spool hands the reopen's spool (<see cref="SteerSpool.Unwritten"/>): the writes it never made, in order, whether its start sweep ran, and the keep list that sweep used.
/// </summary>
public sealed class SteerSpoolCarry
{
    private static readonly IReadOnlySet<string> NoIds = new HashSet<string>(StringComparer.Ordinal);

    internal SteerSpoolCarry(IReadOnlyList<SteerWrite> writes, bool swept, IReadOnlySet<string> keep)
    {
        (Writes, Swept, Keep) = (writes ?? throw new ArgumentNullException(nameof(writes)), swept, keep ?? throw new ArgumentNullException(nameof(keep)));
    }

    /// <summary>Nothing carried: no writes, the sweep made (a reopen's spool makes none), no keep list.</summary>
    public static SteerSpoolCarry None { get; } = new([], true, NoIds);

    /// <summary>The writes never made, the one under way first, in the order they were asked for.</summary>
    public IReadOnlyList<SteerWrite> Writes { get; }

    /// <summary>True when the closed spool's start sweep ran (or it had none to run).</summary>
    public bool Swept { get; }

    /// <summary>The keep list of the closed spool's sweep (used when <see cref="Swept"/> is false).</summary>
    public IReadOnlySet<string> Keep { get; }
}

/// <summary>One write, in the order it was asked for.</summary>
/// <param name="Kind">What to do.</param>
/// <param name="Target">The relative path, or for <see cref="SteerWriteKind.Take"/> the inbox file's name.</param>
/// <param name="Text">The text; empty for <see cref="SteerWriteKind.Take"/>.</param>
public readonly record struct SteerWrite(SteerWriteKind Kind, string Target, string Text = "");

/// <summary>
/// The file side of the steer desk (the steer contract, section 2): a pump on its own thread reads the inbox every <see cref="PollSeconds"/> and does every write in the order the game thread asked for, so the game thread never touches the disk. Pure over
/// <see cref="ISteerDisk"/>: the host owns the real files and the thread. An answered file stays in the inbox until its report is written, so a crash between the two leaves a file a restart refuses by name.
/// </summary>
/// <param name="disk">The files.</param>
/// <param name="clientStarted">When the client started: an inbox file older than this answers <c>restarted</c>, unread.</param>
/// <param name="keep">M7 slice S4: ids whose unfinished reports the start sweep leaves (the order book's desk ids; the desk posts their current report); null: none.</param>
/// <param name="seen">M7 slice S4: ids already answered in this process (a reopen): their inbox files are duplicates; null: none.</param>
/// <param name="recover">M7 slice S4: false for a reopen: no start sweep.</param>
/// <param name="carry">M7 slice S4 (the review): a closed spool's <see cref="Unwritten"/>, for a reopen's spool: its writes go first, and its sweep runs if the closed spool never made it; null: nothing carried.</param>
public sealed class SteerSpool(ISteerDisk disk, DateTimeOffset clientStarted, IReadOnlySet<string>? keep = null, IReadOnlySet<string>? seen = null, bool recover = true, SteerSpoolCarry? carry = null)
{
    /// <summary>
    /// How far back before the client's start the start sweep looks for an unfinished report: the longest take-by of an order is 86,400 s (the steer contract, section 4), so an order the previous client left running was
    /// written inside it. An older report is the tidy pass's, which reads it after the first picture is out.
    /// </summary>
    public static readonly TimeSpan SweepLookback = TimeSpan.FromHours(24);

    /// <summary>
    /// How long an ended report stays: the MCP server and the gear page read a report within minutes of its order (a doll render's, which finishes after its call answered, is the slowest), and every order is a fresh unique id,
    /// so an hour is far past any reader. The page's reads (a sheet a panel) make one report each, about 3,000 an hour, and without this they only piled up.
    /// </summary>
    public static readonly TimeSpan EndedRetention = TimeSpan.FromHours(1);

    /// <summary>The newest reports the tidy pass never deletes, whatever their age: the gear page reads her last drawn picture from the outbox's newest 50 (<c>GearApi.OutboxReportsRead</c>).</summary>
    public const int NewestReportsKept = 100;

    /// <summary>The most report files one turn of the start sweep opens, so the pump stays responsive and a test counts reads, not seconds.</summary>
    public const int SweepReadsPerStep = 1000;

    /// <summary>The most report files one turn of the tidy pass opens.</summary>
    public const int TidyReadsPerStep = 500;

    /// <summary>Seconds between two tidy passes.</summary>
    public const double TidySeconds = 600;

    private double? _firstStep;
    private Queue<SteerReportStamp>? _sweep;
    private HashSet<string>? _sweepStanding;
    private Queue<SteerReportStamp>? _tidy;
    private double _nextTidy = double.NegativeInfinity;

    /// <summary>The largest order read, in bytes; a bigger file is refused unread.</summary>
    public const long MaxOrderBytes = 64 * 1024;

    /// <summary>Seconds between two looks at the inbox.</summary>
    public const double PollSeconds = 1;

    /// <summary>How long the files may keep failing before the spool gives up and names why (a reader holding a file delays one write by a moment; a read-only folder never recovers).</summary>
    public const double GiveUpSeconds = 30;

    /// <summary>How many polls one unreadable inbox file gets before it is refused by name.</summary>
    public const int FileTries = 30;

    /// <summary>The live picture's file.</summary>
    public const string StatusFile = "status.json";

    /// <summary>
    /// The live picture as it last was while she was in the world (the same body as <see cref="StatusFile"/>): after a log off <see cref="StatusFile"/> shows character select with nothing of her, and this keeps her last
    /// real picture for a reader while the game is not running.
    /// </summary>
    public const string InWorldStatusFile = "status-in-world.json";

    /// <summary>The event stream's file.</summary>
    public const string EventsFile = "events.ndjson";

    private static readonly IReadOnlySet<string> NoIds = new HashSet<string>(StringComparer.Ordinal);

    private readonly ISteerDisk _disk = disk ?? throw new ArgumentNullException(nameof(disk));
    private readonly ConcurrentQueue<SteerInbound> _inbound = new();

    // M7 slice S4 (the review): a reopen's spool starts with its closed predecessor's unwritten writes, in their order, so they land before any write its own desk asks for (the newer reports land last and win), and the inbox
    // files their takes are for stay in flight until those takes land (a poll meanwhile must not read one again, nor call it a duplicate and take it twice).
    private readonly ConcurrentQueue<SteerWrite> _writes = new((carry ?? SteerSpoolCarry.None).Writes);
    private readonly HashSet<string> _inFlight = new((carry ?? SteerSpoolCarry.None).Writes.Where(static w => w.Kind == SteerWriteKind.Take).Select(static w => w.Target), StringComparer.Ordinal);
    private readonly HashSet<string> _seen = new(seen ?? NoIds, StringComparer.Ordinal); // M7 slice S4: a reopen's spool starts knowing the ids its closed desk answered
    private readonly Dictionary<string, int> _fileTries = new(StringComparer.Ordinal);
    private SteerWrite? _head;

    // M7 slice S4: a reopen makes no start sweep, unless (the review) its carry says the closed spool never made one: then it makes it, with the carried keep list.
    private bool _recovered = !recover && (carry ?? SteerSpoolCarry.None).Swept;
    private string? _status;
    private string? _inWorldStatus;
    private volatile string? _fault;
    private volatile bool _handedOver;
    private string _lastError = string.Empty;
    private double _nextPoll = double.NegativeInfinity;
    private double _failingSince = double.NaN;

    /// <summary>Why the spool gave up; null while it works. Safe to read from the game thread.</summary>
    public string? Fault => _fault;

    /// <summary>
    /// M7 slice S4: the ids its start sweep leaves (<c>keep</c>): their unfinished reports stand, and the desk posts each one's current report. The review: with them, a carry's keep list when the closed spool never swept.
    /// </summary>
    internal IReadOnlySet<string> KeepIds { get; } = (carry ?? SteerSpoolCarry.None).Swept ? keep ?? NoIds : new HashSet<string>([.. keep ?? NoIds, .. carry!.Keep], StringComparer.Ordinal);

    /// <summary>M7 slice S4: the ids answered before it in this process (<c>seen</c>): an inbox file with one of them is a duplicate, unread.</summary>
    internal IReadOnlySet<string> SeenIds { get; } = seen ?? NoIds;

    /// <summary>M7 slice S4: false for a reopen's spool, which makes no start sweep (<c>recover</c>) unless its carry says the closed spool never made it: the inbox is read from its first turn.</summary>
    internal bool RecoverAtStart { get; } = recover || !(carry ?? SteerSpoolCarry.None).Swept;

    /// <summary>M7 slice S4 (the review): what a closed spool handed this one (<c>carry</c>); <see cref="SteerSpoolCarry.None"/> when nothing was.</summary>
    internal SteerSpoolCarry Carried { get; } = carry ?? SteerSpoolCarry.None;

    /// <summary>
    /// M7 slice S4 (the review, desk-spool#6): the kept ids whose report the start sweep found already final on the disk (a group's item that ended before the restart): the desk posts nothing over such a report and tells its
    /// end no second time. Null until the sweep ran: a desk handed orders waits for it before it posts their reports (no write lands ahead of the sweep anyway). Empty for a spool that makes no sweep. Written once on the spool's
    /// thread, read on the game thread.
    /// </summary>
    internal IReadOnlySet<string>? Standing => _standing;

    private volatile IReadOnlySet<string>? _standing = !recover && (carry ?? SteerSpoolCarry.None).Swept ? NoIds : null;

    /// <summary>
    /// M7 slice S4 (the review): every write this spool was asked for and has not made (the one under way first, then the queue, in order), whether its start sweep ran, and its keep list: what a reopen's spool carries
    /// (<c>carry</c>) so no report or take is lost with a dead spool. Read it only once the spool's thread has stopped. From then on the spool is handed over: a later turn writes nothing (its writes are the reopen's to make,
    /// and an older report must never land over a newer one).
    /// </summary>
    public SteerSpoolCarry Unwritten()
    {
        _handedOver = true;
        var writes = new List<SteerWrite>();
        if (_head is { } head)
        {
            writes.Add(head);
        }

        writes.AddRange(_writes); // a snapshot, in the order asked
        return new SteerSpoolCarry(writes, _recovered, KeepIds);
    }

    /// <summary>Gives the spool up from outside, when its thread cannot go on; the desk reads it and closes.</summary>
    /// <param name="why">Why.</param>
    public void Fail(string why) => _fault ??= why;

    /// <summary>The next file the pump read (game thread).</summary>
    /// <param name="inbound">The file.</param>
    public bool TryTake(out SteerInbound inbound) => _inbound.TryDequeue(out inbound);

    /// <summary>Asks for a write (game thread). Writes happen in the order asked.</summary>
    /// <param name="write">The write.</param>
    public void Post(SteerWrite write) => _writes.Enqueue(write);

    /// <summary>Offers the live picture (game thread). Only the newest offer is written, so a slow disk never builds a queue of old pictures.</summary>
    /// <param name="json">The picture.</param>
    /// <param name="inWorld">True while she is in the world: the picture is also offered as <see cref="InWorldStatusFile"/>, newest only too.</param>
    public void PostStatus(string json, bool inWorld = false)
    {
        if (inWorld)
        {
            Interlocked.Exchange(ref _inWorldStatus, json);
        }

        Interlocked.Exchange(ref _status, json);
    }

    /// <summary>One turn of the pump (the spool's thread): the writes, the picture, and the inbox when a poll is due.</summary>
    /// <param name="now">Seconds on any steady clock.</param>
    public void Step(double now)
    {
        if (_fault is not null || _handedOver)
        {
            return;
        }

        _firstStep ??= now;

        var healthy = _recovered || RecoverUnfinished();
        var picture = Interlocked.Exchange(ref _status, null); // taken before the writes: the game thread posts a frame's events before its picture, so every event this picture counts is drained first
        var inWorld = Interlocked.Exchange(ref _inWorldStatus, null);

        // M7 slice S4: nothing is written ahead of the start sweep. The desk posts the order book's reports on its first frame, which may come before this turn; a report that landed while the sweep kept failing would
        // be rewritten restarted when the sweep ran.
        var drained = _recovered && DrainWrites();
        healthy &= drained;
        healthy &= drained ? WritePicture(StatusFile, ref _status, picture) : Keep(ref _status, picture);
        healthy &= drained ? WritePicture(InWorldStatusFile, ref _inWorldStatus, inWorld) : Keep(ref _inWorldStatus, inWorld);
        if (_recovered && now >= _nextPoll)
        {
            _nextPoll = now + PollSeconds;
            healthy &= Poll();
            Tidy(now);
        }

        if (healthy)
        {
            _failingSince = double.NaN;
        }
        else if (double.IsNaN(_failingSince))
        {
            _failingSince = now;
        }
        else if (now - _failingSince >= GiveUpSeconds)
        {
            _fault = $"the steer folder has failed for {GiveUpSeconds:0} s: {_lastError}";
        }
    }

    /// <summary>
    /// After a restart every unfinished order answers <c>restarted</c>, and the harness decides again from fresh status. M7 slice S4: except the kept ids (the order book's desk ids, <see cref="KeepIds"/>), whose orders resume from
    /// the book: their reports stand until the desk posts each one's current report.
    /// </summary>
    private bool RecoverUnfinished()
    {
        try
        {
            if (_sweep is null)
            {
                var from = clientStarted - SweepLookback;
                _sweepStanding = new HashSet<string>(StringComparer.Ordinal);
                _sweep = new Queue<SteerReportStamp>(_disk.ReportStamps().Where(s => s.Written >= from).OrderByDescending(s => s.Written));
            }

            for (var reads = 0; _sweep.Count > 0 && reads < SweepReadsPerStep; reads++)
            {
                var id = _sweep.Peek().Id; // dequeued only once handled, so a failed file is tried again
                if (KeepIds.Contains(id))
                {
                    if (EndedReport(id))
                    {
                        _sweepStanding!.Add(id); // M7 slice S4 (the review): its end is already on the disk, with its own detail and evidence
                    }
                }
                else if (ReadOrGone(id) is { } text && UnfinishedKind(text, out var kind))
                {
                    _disk.Replace($"outbox/{id}.json", Restarted(id, kind));
                }

                _sweep.Dequeue();
            }

            if (_sweep.Count > 0)
            {
                return true; // more next turn; the picture and the writes wait for the sweep (see Step)
            }

            _standing = _sweepStanding;
            _sweep = null;
            _recovered = true;
            _nextTidy = double.NegativeInfinity;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _lastError = "recovering the unfinished orders: " + e.GetType().Name;
            return false;
        }
    }

    private string Restarted(string id, string kind) => new SteerReport(id, kind, SteerState.Refused, "restarted", "the client restarted before this order ended: decide again from fresh status", clientStarted, 0, null, 0).ToJson();

    private string? ReadOrGone(string id)
    {
        try
        {
            return _disk.ReadReport(id);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null; // the file went between the listing and the read
        }
    }

    /// <summary>
    /// The tidy pass, best effort and off the start's way: every <see cref="TidySeconds"/> it looks at the reports older than <see cref="EndedRetention"/> (never the newest <see cref="NewestReportsKept"/>, never a kept id),
    /// <see cref="TidyReadsPerStep"/> files a turn. An ended one is deleted. One still running that was written before this client started is the start sweep's kind, past its lookback: it answers <c>restarted</c> as the
    /// sweep would have. A failed file is skipped and met again on the next pass.
    /// </summary>
    private void Tidy(double now)
    {
        try
        {
            if (_tidy is null)
            {
                if (now < _nextTidy)
                {
                    return;
                }

                var stamps = _disk.ReportStamps();
                var newest = new HashSet<string>(stamps.OrderByDescending(s => s.Written).Take(NewestReportsKept).Select(s => s.Id), StringComparer.Ordinal);
                var before = clientStarted + TimeSpan.FromSeconds(now - _firstStep!.Value) - EndedRetention; // the wall time read from the client start and the steady clock; a reopened spool reads it early, so it prunes less, never more
                _tidy = new Queue<SteerReportStamp>(stamps.Where(s => s.Written < before && !newest.Contains(s.Id) && !KeepIds.Contains(s.Id)).OrderBy(s => s.Written));
            }

            for (var reads = 0; _tidy.Count > 0 && reads < TidyReadsPerStep; reads++)
            {
                var stamp = _tidy.Dequeue();
                try
                {
                    if (ReadOrGone(stamp.Id) is not { } text)
                    {
                        continue;
                    }

                    if (UnfinishedKind(text, out var kind))
                    {
                        if (stamp.Written < clientStarted)
                        {
                            _disk.Replace($"outbox/{stamp.Id}.json", Restarted(stamp.Id, kind));
                        }
                    }
                    else
                    {
                        _disk.DeleteReport(stamp.Id);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    _lastError = "tidying the outbox: " + e.GetType().Name;
                }
            }

            if (_tidy.Count == 0)
            {
                _tidy = null;
                _nextTidy = now + TidySeconds;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _lastError = "listing the outbox: " + e.GetType().Name;
            _nextTidy = now + TidySeconds;
        }
    }

    /// <summary>
    /// M7 slice S4 (the review): true when a kept id's report reads as ended (a whole object whose <c>state</c> is a string other than <c>running</c>). A torn, malformed or unreadable one reads false, and the desk posts it again:
    /// it never stops the sweep.
    /// </summary>
    private bool EndedReport(string id)
    {
        try
        {
            using var document = JsonDocument.Parse(_disk.ReadReport(id));
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String && state.GetString() is { Length: > 0 } s && s != SteerState.Running;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>True when a report's text says its order had not ended. A torn or malformed report says nothing, and never stops the others being answered.</summary>
    private static bool UnfinishedKind(string text, out string kind)
    {
        kind = string.Empty;
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("state", out var state) || state.ValueKind != JsonValueKind.String || state.GetString() != SteerState.Running)
            {
                return false;
            }

            if (root.TryGetProperty("kind", out var k) && k.ValueKind == JsonValueKind.String)
            {
                kind = k.GetString() ?? string.Empty;
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private bool DrainWrites()
    {
        while (_head is not null || _writes.TryDequeue(out var next) && (_head = next) is not null)
        {
            var write = _head.Value;
            if (!Attempt(write))
            {
                return false; // kept at the head: a later write must never overtake it
            }

            _head = null;
            if (write.Kind == SteerWriteKind.Take)
            {
                _inFlight.Remove(write.Target);
            }
        }

        return true;
    }

    private bool Attempt(SteerWrite write)
    {
        try
        {
            switch (write.Kind)
            {
                case SteerWriteKind.Replace:
                    _disk.Replace(write.Target, write.Text);
                    break;
                case SteerWriteKind.Append:
                    _disk.Append(write.Target, write.Text);
                    break;
                case SteerWriteKind.SetAside:
                    _disk.SetAside(write.Target);
                    break;
                default:
                    _disk.TakeInbox(write.Target);
                    break;
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _lastError = $"{write.Kind} {write.Target}: {e.GetType().Name}";
            return false;
        }
    }

    private bool WritePicture(string path, ref string? slot, string? json)
    {
        if (json is null)
        {
            return true;
        }

        if (Attempt(new SteerWrite(SteerWriteKind.Replace, path, json)))
        {
            return true;
        }

        Keep(ref slot, json);
        return false;
    }

    /// <summary>Puts a picture back in its slot for the next turn, unless a newer one came first (M7 slice S2: a picture is never written ahead of the event lines it counts).</summary>
    private static bool Keep(ref string? slot, string? json)
    {
        if (json is not null)
        {
            Interlocked.CompareExchange(ref slot, json, null);
        }

        return json is null;
    }

    private bool Poll()
    {
        IReadOnlyList<string> names;
        try
        {
            names = _disk.InboxNames();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _lastError = "listing the inbox: " + e.GetType().Name;
            return false;
        }

        foreach (var name in names.OrderBy(Sequence).ThenBy(n => n, StringComparer.Ordinal))
        {
            if (!_inFlight.Contains(name) && Examine(name) is { } inbound)
            {
                _inFlight.Add(name);
                _inbound.Enqueue(inbound);
            }
        }

        return true;
    }

    private static long Sequence(string name) => SteerFileName.TryParse(name, out var sequence, out _) ? sequence : long.MaxValue;

    private SteerInbound? Examine(string name)
    {
        if (!SteerFileName.TryParse(name, out _, out var id))
        {
            return Refuse(name, null, "bad-file-name", "the name is not <seq>-<id>.json");
        }

        try
        {
            if (_seen.Contains(id) || _disk.HasReport(id))
            {
                return new SteerInbound(name, id, null, null, "the id already has a report", null, Duplicate: true);
            }

            var inbound = Read(name, id);
            _seen.Add(id);
            _fileTries.Remove(name);
            return inbound;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            var tries = _fileTries.GetValueOrDefault(name) + 1;
            _fileTries[name] = tries;
            if (tries < FileTries)
            {
                return null; // most often the harness still has it open: the next poll tries again
            }

            _fileTries.Remove(name);
            _seen.Add(id);
            return Refuse(name, id, "unreadable", $"{e.GetType().Name} on {tries} polls");
        }
    }

    private SteerInbound Read(string name, string id)
    {
        var size = _disk.InboxSize(name);
        if (size > MaxOrderBytes)
        {
            return Refuse(name, id, "too-large", $"{size} bytes, over the {MaxOrderBytes} limit; not read");
        }

        if (_disk.InboxWritten(name) < clientStarted)
        {
            return Refuse(name, id, "restarted", "the file is older than this client: decide again from fresh status");
        }

        var parsed = SteerOrder.Parse(_disk.ReadInbox(name));
        if (parsed.Order is not { } order)
        {
            return new SteerInbound(name, id, null, parsed.Refusal, parsed.Detail, parsed.Kind);
        }

        return order.Id == id ? new SteerInbound(name, id, order, null, string.Empty, order.Kind) : new SteerInbound(name, id, null, "id-mismatch", $"the file's name says '{id}', its id says '{order.Id}'", order.Kind);
    }

    private static SteerInbound Refuse(string name, string? id, string refusal, string detail) => new(name, id, null, refusal, detail, null);
}

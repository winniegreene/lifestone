using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Mcp.Run;

/// <summary>
/// One character's run folder, as the steer desk writes it (docs/autopilot-steer-contract.md section 2): <c>status.json</c>,
/// <c>events.ndjson</c>, <c>outbox/</c>, <c>sheets/</c>. The desk replaces its files by a move, so a read that meets the
/// replace in flight is tried again a few times. The server writes only <c>inbox/</c>. The orders that act go in only while it holds the
/// writer lock (<see cref="WriterLockFile"/>), which only an act tool takes (<see cref="InboxWriter"/>: a director or owner server, on its
/// first act call); the server that takes it holds it for its whole life and the operating system frees it if the server dies, so two
/// model clients never both write orders that act. A probe (<c>ping</c>, <c>sheet</c>) writes without it, from any server, so an observer
/// never takes the seat a director needs (M7 slice S3 review, mcp#1). Every id names this process (<see cref="NextId"/>), so the ids of
/// several servers on one folder never meet.
/// </summary>
public sealed class RunFolder : IDisposable
{
    /// <summary>The writer lock's file in the run folder.</summary>
    public const string WriterLockFile = "mcp-writer.lock";

    /// <summary>Tries at a file the desk is replacing.</summary>
    public const int ReadTries = 20;

    /// <summary>Milliseconds between two tries.</summary>
    public const int ReadRetryMilliseconds = 50;

    /// <summary>Seconds a probe order may wait to be taken (the envelope's <c>expires_s</c>; the desk's floor is <see cref="SteerOrder.MinExpiresSeconds"/>).</summary>
    public const int ProbeExpiresSeconds = 60;

    /// <summary>The desk's mirror of the queue (the <c>queue</c> sheet's body), written when the queue moves (M7 slice S3).</summary>
    public const string QueueFile = "queue.json";

    private readonly TimeProvider _clock;
    private readonly int _process;

    // Tool calls run at once (JsonRpcServer), so taking the writer lock and taking an id are each done under this lock: two first
    // probes must not both try to open the lock file (the second would fail against the first and answer not-writer), and two ids
    // must never be equal (the second order would name the first one's inbox file).
    private readonly Lock _gate = new();
    private FileStream? _lock;
    private long _lastSeq;
    private int _counter;
    private long _probesSent;

    /// <summary>Opens a run folder; nothing is written until a probe or an order is sent.</summary>
    /// <param name="directory">The folder.</param>
    /// <param name="clock">The clock (tests pass their own).</param>
    /// <param name="processId">The id every order id names; null: this process's (tests play a second server with their own).</param>
    public RunFolder(string directory, TimeProvider? clock = null, int? processId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentOutOfRangeException.ThrowIfNegative(processId ?? 0, nameof(processId));
        Directory = Path.GetFullPath(directory);
        _clock = clock ?? TimeProvider.System;
        _process = processId ?? Environment.ProcessId;
    }

    /// <summary>The folder.</summary>
    public string Directory { get; }

    /// <summary>The events file.</summary>
    public string EventsPath => Path.Combine(Directory, SteerSpool.EventsFile);

    /// <summary>True once this server holds the writer lock.</summary>
    public bool IsWriter
    {
        get
        {
            lock (_gate)
            {
                return _lock is not null;
            }
        }
    }

    /// <summary>
    /// Probe orders this server has put in the inbox. Each one the desk takes adds one <c>order</c> event to the stream
    /// (OrderDesk.Answer), so the digest discounts them from <c>cursors.events_seq</c>. The count rises before the order's file
    /// appears, so it never trails the desk's event, and it falls back if the file could not be written.
    /// </summary>
    public long ProbesSent => Interlocked.Read(ref _probesSent);

    /// <summary>Takes the writer lock if no other server holds it. Only the act orders' writer asks (<see cref="InboxWriter.SendAsync"/>); a probe never does.</summary>
    /// <returns>True when this server is (now) the writer.</returns>
    public bool TryTakeWriter()
    {
        lock (_gate)
        {
            if (_lock is not null)
            {
                return true;
            }

            if (!System.IO.Directory.Exists(Directory))
            {
                return false;
            }

            FileStream? held = null;
            try
            {
                held = new FileStream(Path.Combine(Directory, WriterLockFile), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                var stamp = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"writer since {_clock.GetUtcNow():O}\n"));
                held.SetLength(0);
                held.Write(stamp);
                held.Flush();
                (_lock, held) = (held, null);
                return true;
            }
            catch (IOException)
            {
                return false; // another server holds it
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            finally
            {
                held?.Dispose(); // opened but not stamped: let it go
            }
        }
    }

    /// <summary>The live picture, or null when the desk has not written one.</summary>
    public JsonObject? Status() => ReadJson(Path.Combine(Directory, SteerSpool.StatusFile)) as JsonObject;

    /// <summary>A report in the outbox, or null.</summary>
    /// <param name="id">The order's id.</param>
    public JsonObject? Report(string id) => ReadJson(Path.Combine(Directory, "outbox", id + ".json")) as JsonObject;

    /// <summary>A sheet's text as last written, or null.</summary>
    /// <param name="section">The section.</param>
    public string? SheetText(string section) => ReadText(Path.Combine(Directory, "sheets", section + ".json"));

    /// <summary>The file of her last picture in the world (docs/autopilot-steer-contract.md, the run folder's files): status.json's body, written while she is in the world.</summary>
    public const string InWorldStatusFile = SteerSpool.InWorldStatusFile;

    /// <summary>Her last picture in the world, or null when the desk keeps none (an older build).</summary>
    public JsonObject? StatusInWorld() => ReadJson(Path.Combine(Directory, InWorldStatusFile)) as JsonObject;

    /// <summary>When a sheet's file was last written, or null when there is none.</summary>
    /// <param name="section">The section.</param>
    public DateTimeOffset? SheetWrittenUtc(string section)
    {
        var path = Path.Combine(Directory, "sheets", section + ".json");
        return File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero) : null;
    }

    /// <summary>The queue's mirror as the desk last wrote it (<see cref="QueueFile"/>), or null when it has written none.</summary>
    public JsonObject? Queue() => ReadJson(Path.Combine(Directory, QueueFile)) as JsonObject;

    /// <summary>
    /// Sends a probe order (<c>ping</c>, <c>sheet</c>) to the desk and waits for its final report. A probe changes nothing she does, so any server
    /// sends one without the writer lock (an observer's sheet must never shut a director out); its id names this process, so it never meets
    /// another server's.
    /// </summary>
    /// <param name="kind">The kind; probes only.</param>
    /// <param name="args">The order's arguments, or null.</param>
    /// <param name="why">Why, for the desk's log.</param>
    /// <param name="by">The writer's token (the role).</param>
    /// <param name="timeout">How long to wait for the report.</param>
    /// <param name="cancel">Cancels the wait.</param>
    /// <returns>The final report, or a refusal token when it could not be sent or did not end in time.</returns>
    public async Task<(JsonObject? Report, string? Refusal)> ProbeAsync(string kind, JsonObject? args, string why, string by, TimeSpan timeout, CancellationToken cancel)
    {
        if (kind is not (SteerKinds.Ping or SteerKinds.Sheet))
        {
            return (null, "not-a-probe: this server sends probes only (slice S1)");
        }

        var status = Status();
        var guid = status?["character"]?["guid"]?.GetValue<string>();
        if (kind != SteerKinds.Ping && string.IsNullOrEmpty(guid))
        {
            return (null, "desk-stale: no status.json with the character's guid yet (is the desk open?)");
        }

        var (seq, id) = NextId();
        var order = new JsonObject
        {
            ["v"] = 1,
            ["id"] = id,
            ["kind"] = kind,
            ["by"] = by,
            ["why"] = why,
            ["issued_utc"] = _clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
            ["expires_s"] = ProbeExpiresSeconds,
        };
        if (args is not null)
        {
            order["args"] = args;
        }

        if (!string.IsNullOrEmpty(guid))
        {
            order["guard"] = new JsonObject { ["character_guid"] = guid };
        }

        Interlocked.Increment(ref _probesSent); // before the desk can see the file, so the count never trails its order event
        try
        {
            await WriteInboxAsync(seq, id, order.ToJsonString(), cancel).ConfigureAwait(false);
        }
        catch
        {
            Interlocked.Decrement(ref _probesSent); // the order never reached the inbox, so no event will come of it
            throw;
        }

        var until = _clock.GetUtcNow() + timeout;
        while (_clock.GetUtcNow() < until)
        {
            if (Report(id) is { } report && report["state"]?.GetValue<string>() is { } state && state != "running")
            {
                return (report, null);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(ReadRetryMilliseconds), _clock, cancel).ConfigureAwait(false);
        }

        return (Report(id), "timed-out: the desk did not answer in time (it polls its inbox about once a second)");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            _lock?.Dispose();
            _lock = null;
        }
    }

    /// <summary>
    /// The next inbox sequence and id. The sequence is epoch milliseconds times 1000 plus a counter (within the file name's 18 digits), so this
    /// server's ids are unique and its files sort by time. The id is <c>mcp-&lt;seq&gt;-&lt;process id&gt;</c>, so two servers on one folder that take a
    /// sequence in the same millisecond still name different orders and files: at most 4 + 18 + 1 + 10 characters, and an item's
    /// <c>.&lt;n&gt;</c> after it, inside <see cref="SteerOrder.IsId"/>'s 64.
    /// </summary>
    internal (long Seq, string Id) NextId()
    {
        long seq;
        lock (_gate)
        {
            seq = (_clock.GetUtcNow().ToUnixTimeMilliseconds() * 1000) + (_counter++ % 1000);
            seq = Math.Max(seq, _lastSeq + 1);
            _lastSeq = seq;
        }

        return (seq, string.Create(CultureInfo.InvariantCulture, $"mcp-{seq}-{_process}"));
    }

    /// <summary>
    /// Puts one order's text in the inbox as <c>&lt;seq&gt;-&lt;id&gt;.json</c>: written whole to a <c>.tmp</c> file, then moved into its name, so the desk (which
    /// reads only <c>*.json</c>) never sees half an order. A temp file left by a failed write is removed. An act order's caller holds the writer
    /// lock; a probe's needs none (its id names this process).
    /// </summary>
    /// <param name="seq">The sequence (<see cref="NextId"/>).</param>
    /// <param name="id">The order's id (<see cref="NextId"/>).</param>
    /// <param name="text">The order's text.</param>
    /// <param name="cancel">Cancels the write before the move.</param>
    internal async Task WriteInboxAsync(long seq, string id, string text, CancellationToken cancel)
    {
        var inbox = Path.Combine(Directory, "inbox");
        System.IO.Directory.CreateDirectory(inbox);
        var name = string.Create(CultureInfo.InvariantCulture, $"{seq}-{id}.json");
        var temp = Path.Combine(inbox, name + ".tmp");
        try
        {
            await File.WriteAllTextAsync(temp, text, new UTF8Encoding(false), cancel).ConfigureAwait(false);
            File.Move(temp, Path.Combine(inbox, name), overwrite: false);
        }
        catch
        {
            try
            {
                File.Delete(temp); // no half-written order stays beside the inbox
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }

            throw;
        }
    }

    /// <summary>A JSON file as the desk last replaced it, tried again while the replace is in flight; null when absent or torn (the bot's folder reads its files the same way: <see cref="BotFolder"/>).</summary>
    /// <param name="path">The file.</param>
    internal static JsonNode? ReadJson(string path)
    {
        var text = ReadText(path);
        if (text is null)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null; // torn: the next read sees the replaced file
        }
    }

    private static string? ReadText(string path)
    {
        for (var attempt = 0; attempt < ReadTries; attempt++)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, new UTF8Encoding(false));
                return reader.ReadToEnd();
            }
            catch (IOException) when (attempt < ReadTries - 1)
            {
                Thread.Sleep(ReadRetryMilliseconds);
            }
            catch (UnauthorizedAccessException) when (attempt < ReadTries - 1)
            {
                Thread.Sleep(ReadRetryMilliseconds);
            }
        }

        return null;
    }
}

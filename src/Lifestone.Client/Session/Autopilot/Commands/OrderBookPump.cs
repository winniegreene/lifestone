using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Hosting;

namespace Lifestone.Client.Session.Autopilot.Commands;

/// <summary>
/// The order book's file as the pump sees it (M7 slice S4, docs/instructions.md section 5): the host's real file (the game's <c>OrderBookFile</c>), a fake in the tests. The client does no file I/O
/// (<c>ArchitectureTests</c>), so everything that touches a disk is behind this.
/// </summary>
public interface IOrderBookDisk
{
    /// <summary>What the book is, for the log (its file name).</summary>
    string Describe { get; }

    /// <summary>The book's text, or null when there is none. Throws <see cref="IOException"/> (or <see cref="UnauthorizedAccessException"/>) when it cannot be read.</summary>
    string? Read();

    /// <summary>Replaces the book with <paramref name="text"/> in one step (a temporary file, then a move over the book): a reader sees the old one or the new one, never half. Throws when it cannot.</summary>
    /// <param name="text">The book's text.</param>
    void Replace(string text);

    /// <summary>Moves the book aside (never deletes it), so the next write starts a new one; returns where it went. Throws when it cannot.</summary>
    string SetAside();
}

/// <summary>
/// The order book's store (M7 slice S4, docs/instructions.md section 5; the checklist's B24, decision E1): the runner's <see cref="IAutopilotCheckpointStore"/> over the host's book file. The runner builds the book's text on the game
/// thread and <see cref="Write"/> only puts it in one slot (the latest wins; nothing touches a disk and nothing throws). The host's book thread calls <see cref="Step"/>, which takes the slot and writes it under one lock; a write
/// that fails is put back unless a newer text came meanwhile, and is tried again at the next step. <see cref="Flush()"/> is the same step on the caller's thread, for the ways out (the game's close, a host fault, the
/// unattended quit); it waits for a write under way only up to <see cref="FlushWaitMilliseconds"/> (M7 slice S4, the review). <see cref="Read"/> and <see cref="SetAside"/> run under the same lock, so they never meet half a write.
/// </summary>
/// <remarks>
/// <para>The contract change (docs/instructions.md section 16, slice S4): <see cref="IAutopilotCheckpointStore.Write"/> throws when it cannot write; this store's never does. A failure is the step's: it is kept in
/// <see cref="LastError"/> and named in its own log line, once for each run of failures, and once more when a write lands after it. <see cref="Read"/> and <see cref="SetAside"/> keep the checkpoint's contract (they throw), so
/// the runner's load sets an unreadable book aside as the checkpoint's guard does.</para>
/// <para>Pure: no clock, no file, no thread of its own. Any thread may call any member.</para>
/// </remarks>
public sealed class OrderBookPump : IAutopilotCheckpointStore
{
    /// <summary>The log category of the pump's lines (the runner's).</summary>
    public const string LogCategory = CommandRunner.LogCategory;

    /// <summary>
    /// M7 slice S4 (the review, host-threads#5): how long a flush on the caller's thread (the game's, at a way out) waits for a write the book's thread has under way, in milliseconds. A write that holds the book longer is a
    /// stalled disk, and the game must not freeze behind it: the flush says so and goes on, and the last state stays in the slot for the book's thread. The same second the host gives each of its threads at the close
    /// (the book's and the steer spool's joins).
    /// </summary>
    public const int FlushWaitMilliseconds = 1000;

    private readonly IOrderBookDisk _disk;
    private readonly ILogSink _log;
    private readonly Lock _gate = new();
    private string? _slot; // Interlocked: the newest text not yet written
    private volatile string? _lastError;
    private int _writes;
    private int _failures; // under _gate: the failed steps since the last write that landed

    /// <summary>A pump over <paramref name="disk"/>.</summary>
    /// <param name="disk">The book's file.</param>
    /// <param name="log">Where a failed write and the write that lands after it are named; null: nowhere.</param>
    public OrderBookPump(IOrderBookDisk disk, ILogSink? log = null)
    {
        _disk = disk ?? throw new ArgumentNullException(nameof(disk));
        _log = log ?? NullLogSink.Instance;
    }

    /// <inheritdoc/>
    public string Describe => _disk.Describe;

    /// <summary>The last write's failure (its type and message), or null since a write landed (and before any failed).</summary>
    public string? LastError => _lastError;

    /// <summary>The writes that landed.</summary>
    public int Writes => Volatile.Read(ref _writes);

    /// <summary>The book's text, or null when there is none, under the writes' lock. Throws as <see cref="IAutopilotCheckpointStore.Read"/> does.</summary>
    public string? Read()
    {
        lock (_gate)
        {
            return _disk.Read();
        }
    }

    /// <summary>Puts <paramref name="json"/> in the slot, over any text not yet written (the latest wins). Never throws for the disk: the write is the next <see cref="Step"/>'s.</summary>
    /// <param name="json">The book's text (null is the caller's fault: <see cref="ArgumentNullException"/>).</param>
    public void Write(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        Interlocked.Exchange(ref _slot, json);
    }

    /// <summary>Moves the book aside under the writes' lock (never deletes it); returns where it went. Throws as <see cref="IAutopilotCheckpointStore.SetAside"/> does. A text in the slot stays there: the next step starts a new book.</summary>
    public string SetAside()
    {
        lock (_gate)
        {
            return _disk.SetAside();
        }
    }

    /// <summary>
    /// One turn: takes the slot and writes it under the lock. True when a text was written; false when there was none or the write failed (then the text is back in the slot unless a newer one came, and
    /// <see cref="LastError"/> names the failure). Never throws but for running out of memory (<see cref="LegFaultGuard.Guards"/>).
    /// </summary>
    public bool Step()
    {
        lock (_gate)
        {
            return StepHeld();
        }
    }

    /// <summary>One turn's write, the lock held.</summary>
    private bool StepHeld()
    {
        var text = Interlocked.Exchange(ref _slot, null);
        if (text is null)
        {
            return false;
        }

        try
        {
            _disk.Replace(text);
        }
        catch (Exception e) when (LegFaultGuard.Guards(e))
        {
            Interlocked.CompareExchange(ref _slot, text, null); // kept, unless the game thread wrote a newer text meanwhile
            _lastError = e.GetType().Name + ": " + e.Message.ReplaceLineEndings(" ");
            if (_failures++ == 0)
            {
                Note(LogSeverity.Warning, $"order book: the write to {_disk.Describe} failed ({_lastError}); the text is kept and tried again at each turn of the book's thread, and this is not noted again until a write lands");
            }

            return false;
        }

        Interlocked.Increment(ref _writes);
        _lastError = null;
        if (_failures > 0)
        {
            var failures = _failures;
            _failures = 0;
            Note(LogSeverity.Info, string.Create(CultureInfo.InvariantCulture, $"order book: {_disk.Describe} written again after {failures} failed tries"));
        }

        return true;
    }

    /// <summary>One line of the pump's, dropped when the log itself cannot write (a full disk fails the book and the log alike): the book's write never fails for its note.</summary>
    private void Note(LogSeverity severity, string message)
    {
        try
        {
            if (_log.IsEnabled(severity))
            {
                _log.Write(severity, LogCategory, message, []);
            }
        }
        catch (Exception e) when (LegFaultGuard.Guards(e))
        {
            // nowhere left to say it: the failure stays readable in LastError
        }
    }

    /// <summary>
    /// Writes the slot now, on the caller's thread (the ways out: the game's close, a host fault, the unattended quit), waiting for a write under way at most <see cref="FlushWaitMilliseconds"/>. Nothing when it is empty.
    /// Never throws but for running out of memory. False when the bound passed (said in a warning; the last state stays in the slot for the book's thread).
    /// </summary>
    public bool Flush() => Flush(FlushWaitMilliseconds);

    /// <summary>
    /// <see cref="Flush()"/> with its own bound (0: only a free lock). False when a write under way held the book past <paramref name="waitMilliseconds"/>: a warning names it, and the slot keeps the last state for the
    /// book's thread, which writes it once its write returns (unless the process ends first). True otherwise, whatever the write did (a failed one is kept in the slot, as a step's).
    /// </summary>
    /// <param name="waitMilliseconds">How long to wait for a write under way, in milliseconds (0 or more).</param>
    public bool Flush(int waitMilliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(waitMilliseconds);
        if (!_gate.TryEnter(waitMilliseconds))
        {
            Note(LogSeverity.Warning, string.Create(CultureInfo.InvariantCulture, $"order book: a write to {_disk.Describe} under way held the book past the flush's {waitMilliseconds} ms; the flush goes on without it, and the last state waits for the book's thread (lost if the game ends first)"));
            return false;
        }

        try
        {
            StepHeld();
        }
        finally
        {
            _gate.Exit();
        }

        return true;
    }
}

/// <summary>
/// The order book's lines in the chat (M7 slice S4, decision E16; the review's host-threads#8 and end-to-end#7): each note is told once. The runner's notes (<see cref="CommandRunner.BookNote"/>, counted by
/// <see cref="CommandRunner.BookNotes"/>) are told once a game screen is wired, the newest when several came between two looks; the host's own note (its book held by another client) is told once too. The runner
/// also raises a new note through its <c>Line</c>: that copy is the same note, so the host's Line handler leaves it to <see cref="Due"/>. Pure: the host calls it on the game thread.
/// </summary>
public sealed class OrderBookChat
{
    private int _notesTold;
    private string? _hostNote;
    private bool _hostNoteTold;

    /// <summary>The host's own note, told once by the next <see cref="Due"/>. The host has one: a later note is dropped.</summary>
    /// <param name="note">The note's words, without the chat's prefix.</param>
    public void Note(string note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(note);
        _hostNote ??= note;
    }

    /// <summary>The lines to show now, each with <see cref="CommandRunner.Prefix"/>: the host's note once, then the runner's newest note when the runner's count rose since the last look.</summary>
    /// <param name="newest">The runner's newest note (<see cref="CommandRunner.BookNote"/>), or null.</param>
    /// <param name="notes">The runner's count of notes (<see cref="CommandRunner.BookNotes"/>).</param>
    public IReadOnlyList<string> Due(string? newest, int notes)
    {
        List<string> lines = [];
        if (_hostNote is { } own && !_hostNoteTold)
        {
            _hostNoteTold = true;
            lines.Add(CommandRunner.Prefix + own);
        }

        if (notes > _notesTold)
        {
            _notesTold = notes;
            if (newest is { } note)
            {
                lines.Add(CommandRunner.Prefix + note);
            }
        }

        return lines;
    }

    /// <summary>True when <paramref name="line"/>, a line the runner raised, is its newest note not yet told: <see cref="Due"/> tells it, so the Line path does not.</summary>
    /// <param name="line">The runner's line.</param>
    /// <param name="newest">The runner's newest note, or null.</param>
    /// <param name="notes">The runner's count of notes.</param>
    public bool IsUntoldNote(string line, string? newest, int notes) => notes > _notesTold && newest is { } note && string.Equals(line, CommandRunner.Prefix + note, StringComparison.Ordinal);
}

/// <summary>
/// One client per character's order book (M7 slice S4, the review's end-to-end#7): the host holds <c>&lt;book&gt;.lock</c> open with no sharing for the process's life (the MCP's writer lock's pattern), taken before the
/// runner reads the book. A second client of the same character cannot open it: it binds no book (it neither reads nor saves one) and says so once in the log and the chat. The holder's close releases it, and the OS
/// closes a crashed holder's handle. Pure: the host opens the file (the client does no file I/O); this names the file and what a failed open means.
/// </summary>
public static class OrderBookLock
{
    /// <summary>The lock file's suffix after the book's own name.</summary>
    public const string Suffix = ".lock";

    /// <summary>The note of a client whose book another client of the same character holds.</summary>
    public const string HeldElsewhere = "the order book is held by another client of this character: this client neither reads nor saves it";

    /// <summary>The Win32 error a second open of a file held with no sharing answers (<c>ERROR_SHARING_VIOLATION</c>).</summary>
    private const int SharingViolation = 32;

    /// <summary>The Win32 error of a locked region (<c>ERROR_LOCK_VIOLATION</c>), the same holder by another road.</summary>
    private const int LockViolation = 33;

    /// <summary>An HRESULT's low word, where a Win32 error's code is.</summary>
    private const int Win32CodeMask = 0xFFFF;

    /// <summary>The lock file of the book at <paramref name="bookPath"/>.</summary>
    /// <param name="bookPath">The book's file.</param>
    public static string PathOf(string bookPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bookPath);
        return bookPath + Suffix;
    }

    /// <summary>
    /// The note for a lock that could not be taken: <see cref="HeldElsewhere"/> for a sharing violation, else the failure by name. Either way the client binds no book: one that cannot lock its book must not race
    /// another for it.
    /// </summary>
    /// <param name="failure">What the open threw.</param>
    public static string Refusal(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        // A second FileShare.None open reports the native EWOULDBLOCK on Unix.
        // Use the full errno there. Masking other IO errors can mislabel them as contention.
        var held = OperatingSystem.IsMacOS() ? failure.HResult == 35
            : OperatingSystem.IsLinux() ? failure.HResult == 11
            : (failure.HResult & Win32CodeMask) is SharingViolation or LockViolation;
        return failure is IOException && held
            ? HeldElsewhere
            : $"the order book's lock could not be taken ({failure.GetType().Name}: {failure.Message.ReplaceLineEndings(" ")}): this client neither reads nor saves it";
    }
}

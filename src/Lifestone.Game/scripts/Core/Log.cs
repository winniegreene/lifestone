using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Godot;
using Lifestone.Client.Diagnostics;

namespace Lifestone.Game.Core;

/// <summary>Severity of a <see cref="Log"/> entry.</summary>
public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

/// <summary>
/// Structured logging for the game: one line per event with a level, a category and optional key=value fields,
/// written to Godot's output (errors and warnings through <c>GD.PushError</c>/<c>GD.PushWarning</c>) and to
/// <c>user://logs/lifestone.log</c>.
/// </summary>
/// <remarks>
/// <para>Line format: <c>2026-10-10T12:00:00.123Z INFO  [stream] attached 0xA9B4 ms=1.83 layers=1</c>. Fields are
/// appended as <c>key=value</c> (values with spaces are quoted), so the file can be grepped or parsed.</para>
/// <para>Thread-safe: any thread may log. The console copy of a line below an error is printed by one thread of its own (<see cref="ConsoleCopyQueue"/>,
/// docs/thinking-thread.md: a console that does not read never holds the game's frame), in the order the lines came, so no two threads print at once; an error is
/// pushed on the main thread (a worker's queued and flushed from there, <see cref="FlushToGodot"/>); the file is written immediately under a lock. The previous run's file is kept as <c>lifestone.1.log</c>. With
/// <c>tools\godot.ps1 -IsolateUserData</c> user:// lives under <c>cache\godot\</c>.</para>
/// </remarks>
public static class Log
{
    private static readonly ConcurrentQueue<(LogLevel Level, string Line)> PendingGodot = new();
    private static readonly Lock FileLock = new();
    private static StreamWriter? _file;
    private static LogRoller? _roller;
    private static readonly FileRollWriter RollWriter = new();
    private static int _mainThreadId = -1;
    private static int _logKeep = 1; // --log-keep: rolled files kept (1 = lifestone.1.log only, 0 = all; M5 7 F17)
    private const string ActionLinePrefix = "action #"; // the session's action log line (ActionApi), counted for the long-frame line
    private static long _linesWritten; // under FileLock
    private static long _actionLines; // under FileLock
    private static long _mainThreadWriteTicks; // the game thread only
    private static long _mainThreadPrintTicks; // the game thread only
    private static ConsoleCopyQueue? _console; // the console copy's own thread (null before Initialize, after Shutdown, and with --log-copies=file)

    /// <summary>Minimum level written (default Info; <c>--log-level=debug</c> lowers it).</summary>
    public static LogLevel MinimumLevel { get; set; } = LogLevel.Info;

    /// <summary>
    /// Where the lines are copied besides <c>lifestone.log</c> (<c>--log-copies</c>, M5 item 0 c3, <c>m5-log-triple</c>): the console (default), none, or
    /// the console and Godot's own <c>godot.log</c>. Errors always reach the console. Read from the command line by <see cref="Initialize"/>.
    /// </summary>
    public static Lifestone.Client.Diagnostics.LogCopies Copies { get; set; } = Lifestone.Client.Diagnostics.LogCopies.Console;

    /// <summary>Absolute path of the log file, or null before <see cref="Initialize"/>.</summary>
    public static string? FilePath { get; private set; }

    /// <summary>Opens the log file under user://logs. Call once from the main thread.</summary>
    public static void Initialize()
    {
        _mainThreadId = System.Environment.CurrentManagedThreadId;
        Copies = Lifestone.Client.Play.PlayOptions.Parse(OS.GetCmdlineUserArgs()).LogCopies; // --log-copies (a bad value is reported by GameOptions; the default stays)
        var logMaxMb = Lifestone.Client.Play.PlayOptions.Parse(OS.GetCmdlineUserArgs()).LogMaxMb; // --log-max-mb: the size cap, 0 = none (M5 item 7)
        _logKeep = Lifestone.Client.Play.PlayOptions.Parse(OS.GetCmdlineUserArgs()).LogKeep; // --log-keep: how many rolled files stay, 0 = all (M5 7 F17)
        if (Copies != Lifestone.Client.Diagnostics.LogCopies.File)
        {
            Volatile.Write(ref _console, new ConsoleCopyQueue(line => GD.Print(line))); // the console copy's own thread (docs/thinking-thread.md)
        }
        Lifestone.Game.Diagnostics.GodotErrorLogger.Install(); // Godot's own errors counted in process, from the start (the soak line's godot_errors)
        try
        {
            var directory = ProjectSettings.GlobalizePath("user://logs");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "lifestone.log");
            if (File.Exists(path))
            {
                File.Copy(path, Path.Combine(directory, "lifestone.1.log"), overwrite: true);
            }

            // M5 7 F17: the numbered files past .1 belong to an earlier run (the soak copies them into its run folder when it ends); a new run begins with at most .1.
            var folder = new DirectoryLogFolder(directory);
            foreach (var old in LogFileRotation.RolledFilesOldestFirst(folder.FileNames()))
            {
                if (LogFileRotation.IndexOf(old) > 1)
                {
                    try
                    {
                        folder.Delete(old);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        GD.PushWarning($"[log] cannot delete the old {old}: {ex.Message}");
                    }
                }
            }

            lock (FileLock)
            {
                _file = new StreamWriter(path, append: false, new UTF8Encoding(false)) { AutoFlush = false };
                FilePath = path;
                _roller = new LogRoller(
                    (long)logMaxMb * 1024 * 1024,
                    RollWriter,
                    rolls => Format(LogLevel.Info, "log", "log rolled", [("rolls", rolls), ("previous", "lifestone.1.log"), ("max_mb", logMaxMb), ("keep", _logKeep)]));
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[log] cannot open user://logs/lifestone.log: {ex.Message}");
        }
    }

    public static void Debug(string category, string message, params (string Key, object? Value)[] fields) => Write(LogLevel.Debug, category, message, fields);

    public static void Info(string category, string message, params (string Key, object? Value)[] fields) => Write(LogLevel.Info, category, message, fields);

    public static void Warn(string category, string message, params (string Key, object? Value)[] fields) => Write(LogLevel.Warning, category, message, fields);

    public static void Error(string category, string message, params (string Key, object? Value)[] fields) => Write(LogLevel.Error, category, message, fields);

    /// <summary>
    /// Logs an exception with its stack trace as an error. A requested cancellation (<see cref="IsCancellation"/>) is not
    /// a failure: work cancelled because the viewer moved on or the process is shutting down (WorkerPool.Dispose cancels
    /// every waiting item) logs one Debug line without a stack, so ERROR stays greppable for real failures.
    /// </summary>
    public static void Exception(string category, string message, Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (IsCancellation(exception))
        {
            Write(LogLevel.Debug, category, $"{message}: cancelled", []);
            return;
        }

        Write(LogLevel.Error, category, $"{message}: {exception}", []);
    }

    /// <summary>
    /// True for a requested cancellation, also when wrapped in <see cref="AggregateException"/>s: an
    /// <see cref="OperationCanceledException"/> whose token was cancelled (every cancellation in Lifestone comes from
    /// <c>ThrowIfCancellationRequested</c> or a task cancelled with its token). One thrown without a token, or with a
    /// token nobody cancelled, stays an ERROR with its stack.
    /// </summary>
    public static bool IsCancellation(Exception exception) => exception switch
    {
        OperationCanceledException cancelled => cancelled.CancellationToken.IsCancellationRequested,
        AggregateException aggregate => aggregate.InnerExceptions.Count > 0 && aggregate.InnerExceptions.All(IsCancellation),
        _ => false,
    };

    /// <summary>Writes one entry.</summary>
    public static void Write(LogLevel level, string category, string message, (string Key, object? Value)[] fields)
    {
        if (level < MinimumLevel)
        {
            return;
        }

        var onMain = System.Environment.CurrentManagedThreadId == _mainThreadId;
        var began = onMain ? System.Diagnostics.Stopwatch.GetTimestamp() : 0L; // M6 16 Eperf2: the game thread's time in here, for the long-frame line's log_ms
        var line = Format(level, category, message, fields);
        lock (FileLock)
        {
            WriteToFile(line);
            _linesWritten++;
            if (message.StartsWith(ActionLinePrefix, StringComparison.Ordinal))
            {
                _actionLines++;
            }

            if (level >= LogLevel.Warning)
            {
                _file?.Flush();
            }
        }

        if (onMain)
        {
            var printing = System.Diagnostics.Stopwatch.GetTimestamp();
            ToGodot(level, line);
            var done = System.Diagnostics.Stopwatch.GetTimestamp();
            _mainThreadWriteTicks += done - began;
            _mainThreadPrintTicks += done - printing;
        }
        else if (level == LogLevel.Error || Volatile.Read(ref _console) is null)
        {
            PendingGodot.Enqueue((level, line));
        }
        else
        {
            ToGodot(level, line); // the console copy's thread takes it (no Godot call here)
        }
    }

    /// <summary>M6 16 Eperf2: the lines written so far, every thread's (a running total; the long-frame line reads its difference over a frame).</summary>
    public static long LinesWritten => Volatile.Read(ref _linesWritten);

    /// <summary>M6 16 Eperf2: the action lines among them (the session's <c>action #</c> lines: one an action's outcome).</summary>
    public static long ActionLines => Volatile.Read(ref _actionLines);

    /// <summary>M6 16 Eperf2: the time the game thread has spent in <see cref="Write"/> so far (the format, the file write, the console print), in <see cref="System.Diagnostics.Stopwatch"/> ticks. Read on the game thread.</summary>
    public static long MainThreadWriteTicks => _mainThreadWriteTicks;

    /// <summary>
    /// M6 16 Eperf2: the part of <see cref="MainThreadWriteTicks"/> spent on the console copy: since the thinking thread's change (docs/thinking-thread.md) the hand-over to the console copy's own thread, and an error's push
    /// (Godot's output; a launcher may have pointed it at a file). The rest is the format and lifestone.log's write.
    /// </summary>
    public static long MainThreadPrintTicks => _mainThreadPrintTicks;

    /// <summary>Prints queued worker-thread entries to Godot's output and flushes the file. Main thread, once per frame.</summary>
    public static void FlushToGodot()
    {
        while (PendingGodot.TryDequeue(out var entry))
        {
            ToGodot(entry.Level, entry.Line);
        }
    }

    /// <summary>Flushes and closes the file.</summary>
    public static void Shutdown()
    {
        FlushToGodot();
        if (Interlocked.Exchange(ref _console, null) is { } console && !console.Close(TimeSpan.FromSeconds(2)))
        {
            GD.PushWarning("[log] the console copy was still printing at shutdown; the rest of its lines are in lifestone.log only");
        }

        Lifestone.Game.Diagnostics.GodotErrorLogger.Uninstall();
        lock (FileLock)
        {
            _file?.Flush();
            _file?.Dispose();
            _file = null;
            _roller = null;
        }
    }

    /// <summary>The length of <c>lifestone.log</c> in bytes (the buffer flushed first), or null when there is no file. For the soak line's <c>log_bytes</c>.</summary>
    public static long? FileLength()
    {
        FlushFile();
        try
        {
            return FilePath is { } path ? new FileInfo(path).Length : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Flushes the file buffer (cheap when nothing is pending).</summary>
    public static void FlushFile()
    {
        lock (FileLock)
        {
            _file?.Flush();
        }
    }

    // The one write path of the file, under FileLock: the roller counts the bytes and rolls the file at the cap (before Initialize or after Shutdown there is no file and the line is dropped).
    private static void WriteToFile(string line)
    {
        if (_roller is { } roller)
        {
            roller.WriteLine(line);
        }
        else
        {
            _file?.WriteLine(line);
        }
    }

    /// <summary>The roller's file: the current <c>lifestone.log</c> is closed, renamed to <c>lifestone.1.log</c> (replacing an older one) and a new one opened. Called under <c>FileLock</c>.</summary>
    private sealed class FileRollWriter : ILogRollWriter
    {
        private readonly LogReopenGate _reopen = new();

        public void WriteLine(string line)
        {
            if (_file is null)
            {
                TryReopen(); // 7-R4: a failed reopen after a roll must not drop the log for the rest of the run
            }

            _file?.WriteLine(line);
        }

        // Under FileLock. Opens lifestone.log for appending when there is no file (the reopen after a roll failed), at most once per the gate's interval; warns once.
        private void TryReopen()
        {
            if (FilePath is not { } path || !_reopen.MayTry(System.Environment.TickCount64))
            {
                return;
            }

            try
            {
                _file = new StreamWriter(path, append: true, new UTF8Encoding(false)) { AutoFlush = false };
                _reopen.Reopened();
                GD.PushWarning("[log] lifestone.log is open again after a failed reopen (lines written while it was closed were dropped)");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (_reopen.WarnOnce())
                {
                    GD.PushWarning($"[log] cannot reopen lifestone.log: {ex.Message}; trying again every few seconds"); // once, not per try
                }
            }
        }

        public bool Roll()
        {
            if (_file is null)
            {
                TryReopen();
                return false;
            }

            if (FilePath is not { } path)
            {
                return false;
            }

            _file.Flush();
            _file.Dispose();
            _file = null;
            var ok = false;
            try
            {
                LogFileRotation.Roll(new DirectoryLogFolder(Path.GetDirectoryName(path)!), _logKeep); // lifestone.log to .1, the older ones up one, those past --log-keep deleted
                ok = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                GD.PushWarning($"[log] cannot roll lifestone.log: {ex.Message}"); // the file is reopened below and keeps growing; the roller tries again after another cap's worth
            }

            try
            {
                _file = new StreamWriter(path, append: !ok, new UTF8Encoding(false)) { AutoFlush = false };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (_reopen.WarnOnce())
                {
                    GD.PushWarning($"[log] cannot reopen lifestone.log after a roll: {ex.Message}; the next write or roll tries again");
                }

                _reopen.MayTry(System.Environment.TickCount64); // this failure is the first try of the interval
                return false;
            }

            return ok;
        }
    }

    // The real log folder for LogFileRotation (Client does no file I/O).
    private sealed class DirectoryLogFolder(string directory) : ILogFolder
    {
        public IReadOnlyList<string> FileNames() => [.. Directory.EnumerateFiles(directory).Select(f => Path.GetFileName(f)!)];

        public void Move(string from, string to) => File.Move(Path.Combine(directory, from), Path.Combine(directory, to), overwrite: true);

        public void Delete(string name) => File.Delete(Path.Combine(directory, name));
    }

    internal static string Format(LogLevel level, string category, string message, (string Key, object? Value)[] fields)
    {
        var sb = new StringBuilder(96);
        sb.Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
        sb.Append(' ').Append(level switch
        {
            LogLevel.Debug => "DEBUG",
            LogLevel.Info => "INFO ",
            LogLevel.Warning => "WARN ",
            _ => "ERROR",
        });
        sb.Append(" [").Append(category).Append("] ").Append(message);
        foreach (var (key, value) in fields)
        {
            sb.Append(' ').Append(key).Append('=');
            var text = value switch
            {
                null => "null",
                float f => f.ToString("0.###", CultureInfo.InvariantCulture),
                double d => d.ToString("0.###", CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? string.Empty,
            };
            if (text.Contains(' ', StringComparison.Ordinal))
            {
                sb.Append('"').Append(text.Replace("\"", "'", StringComparison.Ordinal)).Append('"');
            }
            else
            {
                sb.Append(text);
            }
        }

        return sb.ToString();
    }

    private static void ToGodot(LogLevel level, string line)
    {
        // Errors also go to the editor's debugger panel (PushError prints to stderr itself); warnings and below are
        // plain lines so the console log stays one line per entry.
        if (level == LogLevel.Error)
        {
            // The echo is Lifestone's own line, not a Godot error: the tally skips it (M5 0 fix 0-R2; Godot calls the logger on this thread).
            using (GodotErrorTally.Echo())
            {
                GD.PushError(line);
            }
        }
        else if (Copies != Lifestone.Client.Diagnostics.LogCopies.File)
        {
            // --log-copies=file: lifestone.log only (Godot's godot.log gets this line only with --log-copies=all). The print is the console copy's thread's: it never holds the frame (docs/thinking-thread.md).
            if (Volatile.Read(ref _console) is { } console)
            {
                console.Offer(line);
            }
            else
            {
                GD.Print(line);
            }
        }
    }
}

/// <summary>
/// The game's <see cref="ILogSink"/>: Client code (the session layer, portal space and the other engine-free systems)
/// logs through it into <see cref="Log"/>, so its entries share the game's file, format and <see cref="Log.MinimumLevel"/>.
/// </summary>
/// <remarks>
/// The game keeps its own <see cref="LogLevel"/>; <see cref="LogSeverity"/> maps one to one. Thread-safe, as
/// <see cref="Log.Write"/> is.
/// </remarks>
public sealed class GodotLogSink : ILogSink
{
    /// <summary>The one instance.</summary>
    public static readonly GodotLogSink Instance = new();

    private GodotLogSink()
    {
    }

    /// <summary>The game's level for a Client severity.</summary>
    public static LogLevel ToLevel(LogSeverity severity) => severity switch
    {
        LogSeverity.Debug => LogLevel.Debug,
        LogSeverity.Info => LogLevel.Info,
        LogSeverity.Warning => LogLevel.Warning,
        _ => LogLevel.Error,
    };

    /// <inheritdoc/>
    public bool IsEnabled(LogSeverity severity) => ToLevel(severity) >= Log.MinimumLevel;

    /// <inheritdoc/>
    public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields)
    {
        var level = ToLevel(severity);
        if (level < Log.MinimumLevel)
        {
            return;
        }

        var converted = fields.IsEmpty ? [] : new (string Key, object? Value)[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            converted[i] = (fields[i].Key, fields[i].Value);
        }

        Log.Write(level, category, message, converted);
    }
}

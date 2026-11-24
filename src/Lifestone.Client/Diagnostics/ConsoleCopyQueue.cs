using System.Collections.Concurrent;
using System.Globalization;

namespace Lifestone.Client.Diagnostics;

/// <summary>
/// The console copy of the log's lines, printed on a thread of its own (the owner, 2026-11-22: the work in the background must never hold the game's frames; docs/thinking-thread.md): sprint 15's slowest fight frame
/// spent 218 ms of its 227 ms printing 12 lines to the console (<c>[play] long frame</c> 2026-11-22T06:33:39.035Z, <c>log_print_ms=218.3</c>), while lifestone.log's own write took a fraction of a millisecond. A line
/// is offered from any thread and never waits; the one printer thread prints them in the order offered, at <see cref="ThreadPriority.BelowNormal"/>.
/// </summary>
/// <remarks>
/// <para><b>Bounded.</b> A console that stops reading (a selection in its window, a full pipe) blocks the printer, never the game: past <see cref="BacklogLines"/> lines waiting, the copy leaves lines out, counts
/// them, and says how many once it has caught up (<see cref="DroppedNote"/>). The log file always has every line.</para>
/// <para><b>Shutdown.</b> <see cref="Close"/> prints what waits, up to its bound, then prints nothing more, so no line reaches the console after the engine's print is gone. Not retail: Lifestone's own.</para>
/// </remarks>
public sealed class ConsoleCopyQueue : IDisposable
{
    /// <summary>The default bound on the lines waiting (about 4 MB of lines at sprint 15's 200 bytes a line).</summary>
    public const int DefaultBacklogLines = 20_000;

    /// <summary>The printer thread's name.</summary>
    public const string ThreadName = "lifestone-console-copy";

    private readonly BlockingCollection<string> _lines;
    private readonly Action<string> _print;
    private readonly Thread _thread;
    private long _dropped;
    private long _droppedNoted;
    private long _printed;
    private long _failed;
    private long _pending; // offered and not yet printed (or skipped after the close)
    private volatile bool _closed;

    /// <summary>A queue whose printer thread starts at once.</summary>
    /// <param name="print">Prints one line (the engine's console print).</param>
    /// <param name="backlogLines">The most lines that wait; at least 1.</param>
    /// <param name="priority">The printer thread's priority.</param>
    public ConsoleCopyQueue(Action<string> print, int backlogLines = DefaultBacklogLines, ThreadPriority priority = ThreadPriority.BelowNormal)
    {
        ArgumentNullException.ThrowIfNull(print);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(backlogLines);
        _print = print;
        BacklogLines = backlogLines;
        _lines = new BlockingCollection<string>(new ConcurrentQueue<string>(), backlogLines);
        _thread = new Thread(Loop) { IsBackground = true, Name = ThreadName, Priority = priority };
        _thread.Start();
    }

    /// <summary>The bound on the lines waiting.</summary>
    public int BacklogLines { get; }

    /// <summary>Lines waiting now.</summary>
    public int Waiting => _lines.Count;

    /// <summary>Lines printed.</summary>
    public long Printed => Interlocked.Read(ref _printed);

    /// <summary>Lines left out of the console copy because the backlog was full (the log file has them).</summary>
    public long Dropped => Interlocked.Read(ref _dropped);

    /// <summary>Prints that threw (counted, never fatal).</summary>
    public long Failed => Interlocked.Read(ref _failed);

    /// <summary>The note printed once the printer caught up after <paramref name="dropped"/> lines were left out.</summary>
    public static string DroppedNote(long dropped) => string.Create(CultureInfo.InvariantCulture, $"[log] the console copy left out {dropped} lines while the console was not reading; lifestone.log has every line");

    /// <summary>Offers a line (any thread; never waits): false when it was left out (the backlog full, or the queue closed).</summary>
    public bool Offer(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (_closed)
        {
            return false;
        }

        try
        {
            Interlocked.Increment(ref _pending);
            if (_lines.TryAdd(line))
            {
                return true;
            }

            Interlocked.Decrement(ref _pending);
        }
        catch (InvalidOperationException)
        {
            Interlocked.Decrement(ref _pending);
            return false; // closed meanwhile
        }

        Interlocked.Increment(ref _dropped);
        return false;
    }

    /// <summary>Waits until every line offered so far is printed, up to <paramref name="within"/>; false when the bound came first.</summary>
    public bool Drain(TimeSpan within)
    {
        var until = DateTime.UtcNow + within;
        while (Interlocked.Read(ref _pending) > 0)
        {
            if (DateTime.UtcNow >= until)
            {
                return false;
            }

            Thread.Sleep(1);
        }

        return true;
    }

    /// <summary>Prints what waits, up to <paramref name="within"/>, then takes and prints nothing more. False when lines were still waiting at the bound.</summary>
    public bool Close(TimeSpan within)
    {
        var drained = Drain(within);
        _closed = true;
        _lines.CompleteAdding();
        return drained;
    }

    /// <inheritdoc/>
    public void Dispose() => Close(TimeSpan.FromSeconds(2));

    private void Loop()
    {
        foreach (var line in _lines.GetConsumingEnumerable())
        {
            if (!_closed) // closed: the engine's print may be gone
            {
                Print(line);
                var dropped = Interlocked.Read(ref _dropped);
                if (dropped != _droppedNoted && _lines.Count == 0)
                {
                    Print(DroppedNote(dropped - _droppedNoted));
                    _droppedNoted = dropped;
                }
            }

            Interlocked.Decrement(ref _pending);
        }
    }

    private void Print(string line)
    {
        try
        {
            _print(line);
            Interlocked.Increment(ref _printed);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Interlocked.Increment(ref _failed);
        }
    }
}

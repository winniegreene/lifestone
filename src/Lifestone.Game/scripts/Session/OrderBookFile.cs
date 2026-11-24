using System.Globalization;
using System.Threading;
using Godot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Hosting;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

/// <summary>
/// The character's order book on the disk (M7 slice S4, docs/instructions.md section 5; the checklist's B25): <c>user://autopilot/&lt;stem&gt;.orders.json</c> beside the checkpoint, as an absolute path the host made on the game
/// thread. It is the <see cref="IOrderBookDisk"/> of its <see cref="Pump"/> (the runner's store, which holds every rule: the latest write wins, a failed one is kept, the flush): a replace is a temporary file and then a move over
/// the book, as <see cref="UserDataCheckpointStore"/> writes the checkpoint; a set-aside renames it <c>.aside</c>, then <c>.aside2</c> and on, and never deletes it. One background thread, <c>autopilot-book</c>, steps the pump;
/// <see cref="Dispose"/> stops it (a bounded wait) and writes what is left on the calling thread. The client does no file I/O (<c>ArchitectureTests</c>), so this is the game's.
/// </summary>
/// <remarks>
/// M7 slice S4 (the review): <see cref="Hold"/> takes the book's lock file (<c>&lt;book&gt;.lock</c>, <see cref="OrderBookLock"/>) for the process's life, so two clients of one character never share one book; every flush on the
/// calling thread (<see cref="Flush"/>, the close's last write) waits for a write under way only up to <see cref="OrderBookPump.FlushWaitMilliseconds"/>.
/// </remarks>
internal sealed class OrderBookFile : IOrderBookDisk, IDisposable
{
    /// <summary>How long the book's thread waits between two turns, in milliseconds: a tenth of the runner's coalesce (<c>InstructionLimits.BookCoalesce</c>), so a change is on the disk within a turn of the runner's write.</summary>
    private const int BookTurnMilliseconds = 100;

    /// <summary>How long the game waits for the book's thread at its close, in milliseconds (the steer thread's bound): the text still waiting is then written on the game thread anyway, within the pump's flush bound.</summary>
    private const int BookCloseMilliseconds = 1000;

    private const string LogCategory = "autopilot";

    private Thread? _thread;
    private volatile bool _stop;
    private bool _loopFaultNoted;
    private System.IO.FileStream? _hold;

    /// <summary>The book at <paramref name="absolutePath"/>.</summary>
    /// <param name="absolutePath">The book's file, absolute (the host globalises <c>user://</c> on the game thread, so the book's thread never asks Godot).</param>
    public OrderBookFile(string absolutePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(absolutePath);
        if (!System.IO.Path.IsPathRooted(absolutePath))
        {
            throw new ArgumentException("the order book's path must be absolute (the host globalises user:// on the game thread)", nameof(absolutePath));
        }

        FilePath = absolutePath;
        Pump = new OrderBookPump(this, GodotLogSink.Instance);
    }

    /// <summary>The book's file.</summary>
    public string FilePath { get; }

    /// <summary>The runner's store over this file.</summary>
    public OrderBookPump Pump { get; }

    /// <summary>The book's lock file (M7 slice S4, the review): held open with no sharing while this process binds the book.</summary>
    public string LockPath => OrderBookLock.PathOf(FilePath);

    /// <inheritdoc/>
    public string Describe => System.IO.Path.GetFileName(FilePath);

    /// <summary>
    /// M7 slice S4 (the review, end-to-end#7): takes the book's lock for the process's life, on the game thread before the runner reads the book: the lock file is opened with no sharing and kept open (released at
    /// <see cref="Dispose"/>; the OS closes a crashed holder's handle). Null when this process holds it; otherwise why not (<see cref="OrderBookLock.Refusal"/>), and the host binds no book.
    /// </summary>
    public string? Hold()
    {
        if (_hold is not null)
        {
            return null;
        }

        try
        {
            if (System.IO.Path.GetDirectoryName(FilePath) is { Length: > 0 } folder)
            {
                System.IO.Directory.CreateDirectory(folder);
            }

            _hold = new System.IO.FileStream(LockPath, System.IO.FileMode.OpenOrCreate, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None);
            return null;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            return OrderBookLock.Refusal(e);
        }
    }

    /// <inheritdoc/>
    public string? Read() => System.IO.File.Exists(FilePath) ? System.IO.File.ReadAllText(FilePath) : null;

    /// <inheritdoc/>
    public void Replace(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            if (System.IO.Path.GetDirectoryName(FilePath) is { Length: > 0 } folder)
            {
                System.IO.Directory.CreateDirectory(folder);
            }

            var temporary = FilePath + ".tmp";
            System.IO.File.WriteAllText(temporary, text);
            System.IO.File.Move(temporary, FilePath, overwrite: true);
        }
        catch (UnauthorizedAccessException e)
        {
            throw new System.IO.IOException(e.Message, e); // the pump keeps the text and names the failure
        }
    }

    /// <inheritdoc/>
    public string SetAside()
    {
        var target = FilePath + ".aside";
        for (var n = 2; System.IO.File.Exists(target); n++)
        {
            target = FilePath + ".aside" + n.ToString(CultureInfo.InvariantCulture);
        }

        System.IO.File.Move(FilePath, target);
        return target;
    }

    /// <summary>Starts the book's thread (once; after the runner read the book).</summary>
    public void Start()
    {
        if (_thread is not null || _stop)
        {
            return;
        }

        _thread = new Thread(Loop) { IsBackground = true, Name = "autopilot-book" };
        _thread.Start();
    }

    /// <summary>
    /// Writes what waits now, on the calling thread (the ways out: the game's close, a host fault, the unattended quit), waiting for a write under way at most <see cref="OrderBookPump.FlushWaitMilliseconds"/> (the pump warns
    /// when it gives up). Never throws but for running out of memory.
    /// </summary>
    public void Flush() => Pump.Flush();

    /// <summary>
    /// Stops the book's thread (it is waited for <see cref="BookCloseMilliseconds"/> at most), then writes what is left on the calling thread within the pump's flush bound (a thread that did not stop is inside a stalled
    /// write: the flush does not wait for it), then releases the book's lock.
    /// </summary>
    public void Dispose()
    {
        _stop = true;
        if (_thread is { } thread)
        {
            if (!thread.Join(BookCloseMilliseconds))
            {
                Log.Warn(LogCategory, $"autopilot: the order book's thread did not stop within {BookCloseMilliseconds} ms; what is left is written on this thread, waiting at most {OrderBookPump.FlushWaitMilliseconds} ms for the write under way");
            }

            _thread = null;
        }

        Pump.Flush();
        _hold?.Dispose();
        _hold = null;
    }

    private void Loop()
    {
        while (!_stop)
        {
            try
            {
                Pump.Step();
            }
            catch (Exception e) when (LegFaultGuard.Guards(e))
            {
                NoteLoopFault(e); // an exception leaving a thread would end the process; the pump keeps its text, so the next turn tries again
            }

            Thread.Sleep(BookTurnMilliseconds);
        }
    }

    /// <summary>The book's thread caught what the pump did not (its own notes never throw): named once, and the thread goes on.</summary>
    private void NoteLoopFault(Exception e)
    {
        if (_loopFaultNoted)
        {
            return;
        }

        _loopFaultNoted = true;
        try
        {
            Log.Error(LogCategory, $"autopilot: the order book's thread caught {e.GetType().Name}: {e.Message}; it goes on, and this is not noted again");
        }
        catch (Exception again) when (LegFaultGuard.Guards(again))
        {
            GD.PushError($"[autopilot] the order book's thread caught {e.GetType().Name} and its note failed too ({again.GetType().Name})");
        }
    }
}

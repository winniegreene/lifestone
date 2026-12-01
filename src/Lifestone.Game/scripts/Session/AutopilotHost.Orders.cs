using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Hosting;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

/// <summary>
/// The command registry's host side (the owner's ruling of 2026-11-17: finer-grained commands for her, one job each): one <see cref="CommandRunner"/> over the dial, fed by the chat's orders (<c>/trip</c>, <c>/rebuff</c>,
/// <c>/quest &lt;key&gt;</c>, <c>/ladder</c>, <c>/help</c>, ...) and by the steer desk's command orders (<c>--autopilot-steer-orders=on</c>), ticked after the dial each frame. Its lines go to her chat window. A person's /stop goes
/// through it (the queue is emptied, then the stop). It claims the end of a task run an order started (the den run), so the game does not quit for it.
/// </summary>
/// <remarks>
/// M7 slice S4 (docs/instructions.md section 5): the runner reads the character's order book (<see cref="OrderBookFile"/>) at its construction, before the world, and writes it on change through the book's pump; the book's own
/// thread writes the file, and <see cref="FlushBook"/> writes the last state at every way out but a crash. The book's notes (read, set aside, another character's) reach the chat once a game screen is wired.
/// The review's fixes: the book is bound only while this process holds its lock (<see cref="HoldBook"/>: a second client of the character binds none and says so once), and each note reaches the chat once
/// (<see cref="OrderBookChat"/>: the runner's Line copy of a new note is left to <see cref="ShowBookNote"/>).
/// </remarks>
public sealed partial class AutopilotHost
{
    private OrderBookFile? _bookFile;
    private readonly OrderBookChat _bookChat = new();

    /// <summary>The command runner (the checks read it).</summary>
    internal CommandRunner? Orders => _orders;

    /// <summary>
    /// The runner over the dial. M7 slice S4: with <paramref name="book"/> (the character's order book) and <paramref name="character"/> (the name it must carry) the runner reads the book now and writes it on change, stamped
    /// with this process's boot; with none (the play checks), or a book another client holds (<see cref="HoldBook"/>), the queue starts empty and nothing is saved.
    /// </summary>
    private void SetupOrders(AutopilotHostLogic logic, OrderBookFile? book, string? character)
    {
        var dial = new DialCommandTarget(logic, () => _host?.Session, person => person ? Auto() : PressByOrder(), StopHereCore);
        var binding = book is not null && character is not null && HoldBook(book) ? new OrderBookBinding(book.Pump, character, _steerClientStarted.ToUnixTimeMilliseconds()) : null;
        _orders = new CommandRunner(CommandRegistry.Default, dial, GodotLogSink.Instance, binding); // with a book it reads it now: its items come back held, its note waits for the chat
        _bookFile = binding is null ? null : book;
        _bookFile?.Start(); // after the read: the book's thread writes only what the runner wrote since
        _orders.Line += ShowOrderLine;
        logic.AfterRun ??= _orders.ClaimEnd;
    }

    /// <summary>
    /// M7 slice S4 (the review, end-to-end#7): one client per character's book. The book's lock (<see cref="OrderBookFile.Hold"/>) is taken before the runner reads the book; a client that cannot take it binds no book
    /// (it neither reads nor saves one) and says so once in the log and, once a game screen is wired, once in the chat. True when this process holds the book.
    /// </summary>
    private bool HoldBook(OrderBookFile book)
    {
        if (book.Hold() is not { } refusal)
        {
            return true;
        }

        Log.Warn(LogCategory, "autopilot: " + refusal);
        _bookChat.Note(refusal);
        return false;
    }

    /// <summary>
    /// A runner's line to the chat. M7 slice S4 (the review, host-threads#8): the runner also raises a new book note through its Line (the foreign-guid set-aside); that copy is left to <see cref="ShowBookNote"/>, which
    /// tells each note once, so the note is never shown twice nor warned 'NOT shown' before its screen exists.
    /// </summary>
    private void ShowOrderLine(string line)
    {
        if (_orders is { } orders && _bookChat.IsUntoldNote(line, orders.BookNote, orders.BookNotes))
        {
            return;
        }

        ShowChat(_ui, line, answer: _orders?.LineAnswersPerson == true);
    }

    /// <summary>The chat's order: null when the name is no command (the line goes its usual way); else the runner takes it and its lines reach the chat through the runner.</summary>
    private IReadOnlyList<string>? ChatOrder(string name, string line)
    {
        if (_orders is not { } orders || !orders.Knows(name))
        {
            return null;
        }

        orders.Submit(line, "chat", person: true);
        return [];
    }

    /// <summary>An order's start (the ladder after the den run, a desk's /ladder from off or done): an unattended run stays unattended (the desk's press), a person's run is pressed as their /auto would be, with no person counted.</summary>
    private string PressByOrder()
    {
        var mode = _logic.Mode;
        _pressRefusal = null;
        if (_unattendedRun)
        {
            Press(OrderDesk.StartedBy);
        }
        else
        {
            Press(startedBy: null, reason: AutopilotHostLogic.ResumeReason);
        }

        return _logic.Mode == AutopilotMode.Running ? $"the autopilot runs ({mode.ToString().ToLowerInvariant()} before)"
            : _pressPending ? "the autopilot is reading its parts; it starts when they are read"
            : "the autopilot did not start (" + (_pressRefusal ?? _logic.Status.LastDecision) + ")";
    }

    /// <summary>
    /// M7 slice S4 (the checklist's B27): the order book's last state on the disk now, on the game thread: the runner's write with no coalesce, then the book file's synchronous write. Called at every way out but a crash (the
    /// game's close, a host fault, both unattended quits, the window close's quit). Each half is guarded, so a throw is logged and never skips what follows (the other half, the dial's disposal, the quit).
    /// </summary>
    private void FlushBook()
    {
        try
        {
            _orders?.SaveNow();
        }
        catch (Exception e) when (LegFaultGuard.Guards(e))
        {
            Log.Error(LogCategory, $"autopilot: the order book's last save failed ({e.GetType().Name}: {e.Message}); what the runner wrote before it is still flushed");
        }

        try
        {
            _bookFile?.Flush();
        }
        catch (Exception e) when (LegFaultGuard.Guards(e))
        {
            Log.Error(LogCategory, $"autopilot: the order book's flush failed ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary>M7 slice S4: the game's close: the book's thread stops (a bounded wait) and what is left is written on this thread. Guarded as <see cref="FlushBook"/> is.</summary>
    private void CloseBook()
    {
        try
        {
            _bookFile?.Dispose();
        }
        catch (Exception e) when (LegFaultGuard.Guards(e))
        {
            Log.Error(LogCategory, $"autopilot: closing the order book failed ({e.GetType().Name}: {e.Message})");
        }
    }

    /// <summary>
    /// M7 slice S4 (decision E16): once a game screen is wired, each new note of the order book (read, set aside, another character's) is one chat line; until then the log alone has it (the runner logged it at its load).
    /// A note is shown once, the newest: <see cref="CommandRunner.BookNotes"/> counts them. The review: the host's own note (the book held by another client) is shown once too, by the same rule (<see cref="OrderBookChat"/>).
    /// </summary>
    private void ShowBookNote()
    {
        if (_wiredScreen is null || _ui?.Screens?.Flow.CurrentScreen is not GamePlayScreen { Chat: not null })
        {
            return;
        }

        foreach (var line in _bookChat.Due(_orders?.BookNote, _orders?.BookNotes ?? 0))
        {
            ShowChat(_ui, line);
        }
    }
}

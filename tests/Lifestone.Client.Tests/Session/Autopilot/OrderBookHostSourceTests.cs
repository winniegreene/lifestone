namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S4 (checklist B25 to B30): the game's host of the order book. The Godot node cannot be built here, so its wiring is pinned in the source; the logic it wires is the pure pump's and the desk
/// reopen's, tested on their own (<c>OrderBookPumpTests</c>, <c>DeskReopenTests</c>).
/// </summary>
public sealed class OrderBookHostSourceTests
{
    private static string Host(string file) => File.ReadAllText(RepositoryFiles.PathOf("src", "Lifestone.Game", "scripts", "Session", file)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>The text of the member that starts with <paramref name="start"/>, up to the next member at the class's indent.</summary>
    private static string Member(string source, string start)
    {
        var at = source.IndexOf(start, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{start}' is in the source");
        var end = source.IndexOf("\n    }\n", at, StringComparison.Ordinal);
        Assert.True(end > at, $"'{start}' ends");
        return source[at..end];
    }

    private static void InOrder(string text, params string[] parts)
    {
        var at = -1;
        foreach (var part in parts)
        {
            var next = text.IndexOf(part, at + 1, StringComparison.Ordinal);
            Assert.True(next > at, $"'{part}' comes after the part before it");
            at = next;
        }
    }

    [Fact]
    public void The_host_flushes_the_book_at_every_way_out_but_a_crash()
    {
        var host = Host("AutopilotHost.cs");
        InOrder(Member(host, "public override void _ExitTree()"), "CloseSteer();", "FlushBook();", "CloseBook();", "_logic?.Dispose();"); // after the desk's last picture, before the dial is released

        var process = Member(host, "public override void _Process(double delta)");
        var fault = process[process.IndexOf("catch (Exception e) when (Lifestone.Client.Session.Hosting.LegFaultGuard.Guards(e))", StringComparison.Ordinal)..];
        InOrder(fault, "_guard.Catch(\"_Process\", e);", "FlushBook();", "_logic.Dispose();");
        InOrder(process, "if (_closeGate.Tick(delta))", "FlushBook();", "_host.QuitGame("); // the window's close quits the game too

        var unattended = Host("AutopilotHost.Unattended.cs");
        var quits = unattended.Split("GetTree().Quit(");
        Assert.Equal(3, quits.Length); // the unattended end and the fault end's own quit
        foreach (var before in quits[..^1])
        {
            var tail = before[before.LastIndexOf("_quitCalled = true;", StringComparison.Ordinal)..];
            InOrder(tail, "FlushBook();", "Log.FlushToGodot();"); // the book lands before the log's last flush and the quit
        }

        var flush = Member(Host("AutopilotHost.Orders.cs"), "private void FlushBook()");
        InOrder(flush, "_orders?.SaveNow();", "LegFaultGuard.Guards(e)", "_bookFile?.Flush();", "LegFaultGuard.Guards(e)"); // the runner's write, then the file's; each guarded, so nothing after it is skipped
        Assert.Contains("_bookFile?.Dispose();", Member(Host("AutopilotHost.Orders.cs"), "private void CloseBook()"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_host_builds_the_book_before_the_runner_and_the_boot_before_both()
    {
        var host = Host("AutopilotHost.cs");
        var install = Member(host, "public static AutopilotHost Install(");
        Assert.Contains("new OrderBookFile(ProjectSettings.GlobalizePath(\"user://autopilot/\" + AutopilotHostOptions.OrderBookFileName(plan.Character)))", install, StringComparison.Ordinal); // made absolute on the game thread
        Assert.Contains(", jobs, book, plan.Character);", install, StringComparison.Ordinal);
        Assert.Contains("(\"orders_book\", book.Describe)", install, StringComparison.Ordinal);
        var installWith = Member(host, "internal static AutopilotHost InstallWith(");
        Assert.DoesNotContain("book", installWith, StringComparison.OrdinalIgnoreCase); // the play checks run with no book

        var setup = Member(host, "private void Setup(");
        InOrder(setup, "_steerClientStarted = DateTimeOffset.UtcNow;", "SetupOrders(logic, book, bookCharacter);", "SetupSteer(hostOptions);"); // the boot first, with or without a desk
        Assert.DoesNotContain("_steerClientStarted =", Member(Host("AutopilotHost.Steer.cs"), "private void SetupSteer("), StringComparison.Ordinal);

        var orders = Member(Host("AutopilotHost.Orders.cs"), "private void SetupOrders(");
        InOrder(orders, "new OrderBookBinding(book.Pump, character, _steerClientStarted.ToUnixTimeMilliseconds())", "new CommandRunner(CommandRegistry.Default, dial, GodotLogSink.Instance, binding)", "_bookFile?.Start();", "_orders.Line +=");
    }

    [Fact]
    public void One_client_holds_the_characters_book_and_a_second_binds_none_and_says_so_once()
    {
        // M7 slice S4 (the review, end-to-end#7): the book's lock file is held open with no sharing for the process's life, taken before the runner reads the book; the OS frees a crashed holder's.
        var file = Host("OrderBookFile.cs");
        Assert.Contains("public string LockPath => OrderBookLock.PathOf(FilePath);", file, StringComparison.Ordinal);
        InOrder(Member(file, "public string? Hold()"), "if (_hold is not null)", "System.IO.Directory.CreateDirectory(folder);", "_hold = new System.IO.FileStream(LockPath, System.IO.FileMode.OpenOrCreate, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None);", "catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)", "return OrderBookLock.Refusal(e);");
        InOrder(Member(file, "public void Dispose()"), "Pump.Flush();", "_hold?.Dispose();", "_hold = null;"); // released at the close, after the last write

        var orders = Host("AutopilotHost.Orders.cs");
        InOrder(Member(orders, "private void SetupOrders("), "HoldBook(book)", "new OrderBookBinding(book.Pump, character,", ": null;", "new CommandRunner(CommandRegistry.Default, dial, GodotLogSink.Instance, binding)", "_bookFile = binding is null ? null : book;"); // not held: the runner gets no book
        InOrder(Member(orders, "private bool HoldBook("), "if (book.Hold() is not { } refusal)", "return true;", "Log.Warn(LogCategory, \"autopilot: \" + refusal);", "_bookChat.Note(refusal);", "return false;"); // once in the log; the chat tells it once (OrderBookChat)
    }

    [Fact]
    public void A_run_that_takes_no_command_orders_holds_the_desk_items_a_book_brought_back()
    {
        // M7 slice S4 (the review, desk-spool#2): with the orders switch off the desk neither follows a model's saved order nor takes its cancel, so the runner holds desk items held:desk-closed for their life.
        var steer = Host("AutopilotHost.Steer.cs");
        Assert.Contains("private const string NoCommandOrdersThisRun = \"this run takes no command orders", steer, StringComparison.Ordinal);
        InOrder(Member(steer, "private void SetupSteer("), "_steerOrders = hostOptions.SteerOrders;", "if (!_steerOrders)", "SetDeskClosed(NoCommandOrdersThisRun);");
        InOrder(Member(steer, "private void ReopenSteer("), "StartSteerThread(spool);", "SetDeskClosed(_steerOrders ? null : NoCommandOrdersThisRun);"); // the reopen keeps the hold of a run with no orders
        Assert.DoesNotContain("SetDeskClosed(null);", steer, StringComparison.Ordinal);
        Assert.Contains("(\"desk_closed\", node._orders?.DeskClosed ?? \"no\")", Member(Host("AutopilotHost.cs"), "public static AutopilotHost Install("), StringComparison.Ordinal); // the words reach the install log
    }

    [Fact]
    public void The_host_tells_the_runner_while_an_unattended_start_is_unresolved()
    {
        // M7 slice S4 (the review, runner-book#2): about to be pressed, or pressed and waiting for the kit; false once the dial runs, the press is refused or the kit's load gives up.
        var unattended = Host("AutopilotHost.Unattended.cs");
        Assert.Contains("public bool StartPending => _startByOption || (_pressPending && _pendingStartedBy == StartOption);", unattended, StringComparison.Ordinal);
        InOrder(Member(unattended, "private void TellStartPending()"), "if (_orders is { } orders)", "orders.StartPending = StartPending;");
        var host = Host("AutopilotHost.cs");
        InOrder(Member(host, "private void Setup("), "SetupOrders(logic, book, bookCharacter);", "TellStartPending();");
        InOrder(Member(host, "public override void _Process(double delta)"), "_pressPending = false;", "_loads = null;", "_logic.Toggle(session, _pendingStartedBy, _pendingReason);", "TickUnattendedStart(session);", "_logic.Tick(session, PortalSpaceSetup.Now());", "TellStartPending();", "_orders?.Tick();");
    }

    [Fact]
    public void The_books_flush_on_the_game_thread_waits_for_a_write_under_way_only_up_to_its_bound()
    {
        // M7 slice S4 (the review, host-threads#5): the ways out (a host fault, the quits, the close) and the close's last write use the pump's bounded flush (OrderBookPumpTests).
        var pump = File.ReadAllText(RepositoryFiles.PathOf("src", "Lifestone.Client", "Session", "Autopilot", "Commands", "OrderBookPump.cs")).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Contains("public const int FlushWaitMilliseconds = ", pump, StringComparison.Ordinal);
        Assert.Contains("public bool Flush() => Flush(FlushWaitMilliseconds);", pump, StringComparison.Ordinal);
        InOrder(Member(pump, "public bool Flush(int waitMilliseconds)"), "if (!_gate.TryEnter(waitMilliseconds))", "Note(LogSeverity.Warning,", "return false;", "_gate.Exit();");
        var file = Host("OrderBookFile.cs");
        Assert.Contains("public void Flush() => Pump.Flush();", file, StringComparison.Ordinal);
        Assert.Equal(2, file.Split("Pump.Flush(").Length - 1); // the way-out flush and the close's: both the bounded one
    }

    [Fact]
    public void The_book_file_writes_off_the_game_thread_moves_over_the_book_and_never_deletes()
    {
        var file = Host("OrderBookFile.cs");
        Assert.Contains("internal sealed class OrderBookFile : IOrderBookDisk, IDisposable", file, StringComparison.Ordinal);
        Assert.Contains("private const int BookTurnMilliseconds", file, StringComparison.Ordinal);
        Assert.Contains("private const int BookCloseMilliseconds", file, StringComparison.Ordinal);
        Assert.Contains("{ IsBackground = true, Name = \"autopilot-book\" }", file, StringComparison.Ordinal);
        InOrder(Member(file, "public void Replace(string text)"), "System.IO.Directory.CreateDirectory(folder);", "System.IO.File.WriteAllText(temporary, text);", "System.IO.File.Move(temporary, FilePath, overwrite: true);", "catch (UnauthorizedAccessException e)", "throw new System.IO.IOException(e.Message, e);");
        InOrder(Member(file, "public string SetAside()"), "FilePath + \".aside\"", "System.IO.File.Move(FilePath, target);");
        Assert.DoesNotContain("File.Delete", file, StringComparison.Ordinal);
        Assert.Contains("catch (Exception e) when (LegFaultGuard.Guards(e))", Member(file, "private void Loop()"), StringComparison.Ordinal);
        InOrder(Member(file, "public void Dispose()"), "_stop = true;", "thread.Join(BookCloseMilliseconds)", "Pump.Flush();"); // stopped, then what is left written on the calling thread
    }

    [Fact]
    public void The_first_desk_keeps_the_books_desk_ids_and_adopts_its_entries()
    {
        var open = Member(Host("AutopilotHost.Steer.cs"), "private void OpenSteer(");
        Assert.Contains("new SteerSpool(disk, _steerClientStarted, keep: _orders?.BookDeskIds)", open, StringComparison.Ordinal);
        Assert.Contains("DeskHandover.FromEntries(_orders?.BookDeskEntries ?? [])", open, StringComparison.Ordinal);
    }

    [Fact]
    public void A_desk_fault_holds_the_desk_items_reopens_once_and_the_steer_tick_never_flushes()
    {
        var steer = Host("AutopilotHost.Steer.cs");
        var tick = steer[steer.IndexOf("private void TickSteer(", StringComparison.Ordinal)..steer.IndexOf("private void NoteSteerFrame(", StringComparison.Ordinal)];
        Assert.DoesNotContain("Flush", tick, StringComparison.Ordinal); // LogFlushTests' rule: the game thread's tick never flushes
        Assert.True(tick.IndexOf("if (_steerFolder is null)", StringComparison.Ordinal) < tick.IndexOf("try", StringComparison.Ordinal)); // SteerDeskTests' rule
        InOrder(tick, "ReopenSteer(session);", "_desk?.Tick(session, _logic);", "_desk is { Open: false, ClosedByFault: true }", "NoteDeskFault(", "catch (Exception e) when (LegFaultGuard.Guards(e))", "NoteDeskFault(");
        Assert.DoesNotContain("_steerFolder = null;", tick, StringComparison.Ordinal); // the first fault waits for its reopen

        var fault = Member(steer, "private void NoteDeskFault(");
        InOrder(fault, "StopSteerThread(out var stopped);", "_steerReopen.Faulted(now, stopped);", "_steerReopen.ClosedForGood", "_steerFolder = null;", "SetDeskClosed(");
        Assert.Contains("TODO(m7-desk-reopen-s)", fault, StringComparison.Ordinal);
        Assert.Contains("TODO(m7-desk-reopens)", fault, StringComparison.Ordinal);
        Assert.Contains("private readonly DeskReopen _steerReopen = DeskReopen.FromLimits();", steer, StringComparison.Ordinal); // the named limits (DeskReopenTests)

        // M7 slice S4 (the review, host-threads#7): each branch holds the desk items, the first fault's (it waits for its reopen) above all, and so does every refusal of the open and the reopen.
        var split = fault.IndexOf("\n        else\n", StringComparison.Ordinal);
        Assert.True(split > 0, "NoteDeskFault has its two branches");
        var (forGood, waits) = (fault[..split], fault[split..]);
        InOrder(forGood, "_steerReopen.ClosedForGood", "_steerFolder = null;", "SetDeskClosed(stopped ? $\"the desk faulted ({why}) and is closed for this run\" : $\"the desk faulted ({why}) and {SteerThreadLeft}\");");
        Assert.Contains("SetDeskClosed($\"the desk faulted ({why}); it opens again {_steerReopen.DelaySeconds:0} s after the fault\");", waits, StringComparison.Ordinal);
        Assert.DoesNotContain("_steerFolder = null;", waits, StringComparison.Ordinal);
        foreach (var (member, refusals) in new[] { ("private void OpenSteer(", 2), ("private void ReopenSteer(", 1) })
        {
            var parts = Member(steer, member).Split("return;");
            Assert.Equal(refusals + 1, parts.Length);
            foreach (var before in parts[..^1])
            {
                InOrder(before[before.LastIndexOf("_steerFolder = null;", StringComparison.Ordinal)..], "_steerFolder = null;", "SetDeskClosed("); // closed for the process: the runner holds the desk items
            }
        }

        var reopen = Member(steer, "private void ReopenSteer(");
        InOrder(reopen, "_steerReopen.Reopened();", "_desk!.Handover()", "new SteerDiskFiles(folder)", "new SteerSpool(disk, _steerClientStarted, seen: handover.Answered, recover: false, carry: carry)", "NewDesk(spool, disk, folder, handover)", "StartSteerThread(spool);", "SetDeskClosed(_steerOrders ? null : NoCommandOrdersThisRun);");
        Assert.DoesNotContain("Flush", reopen, StringComparison.Ordinal);

        var start = Member(steer, "private void StartSteerThread(");
        InOrder(start, "var stop = new SteerLoopStop();", "_steerStop = stop;", "new Thread(() => SteerLoop(spool, stop))"); // each loop its own stop flag: a reopen's thread is never stopped by the last one's
        Assert.Contains("while (!stop.Requested)", Member(steer, "private void SteerLoop("), StringComparison.Ordinal);
        Assert.Contains("SetDeskClosed(NoDeskThisRun);", Member(steer, "private void SetupSteer("), StringComparison.Ordinal);
    }

    [Fact]
    public void A_reopen_carries_what_the_dead_spool_never_wrote_and_never_starts_beside_a_live_spool_thread()
    {
        // M7 slice S4 (the review, host-threads#1 and #6): the dead spool's unwritten writes are read once its thread has stopped; a thread that did not stop within its bound closes the desk for the process.
        var steer = Host("AutopilotHost.Steer.cs");
        var reopen = Member(steer, "private void ReopenSteer(");
        InOrder(reopen, "_steerReopen.Reopened();", "var carry = _spool!.Unwritten();", "new SteerSpool(disk, _steerClientStarted, seen: handover.Answered, recover: false, carry: carry)", "_spool = spool;");
        InOrder(Member(steer, "private void NoteDeskFault("), "StopSteerThread(out var stopped);", "_steerReopen.Faulted(now, stopped);"); // stopped first: the reopen's read of the dead spool comes only after it
        InOrder(Member(steer, "private void StopSteerThread(out bool stopped)"), "_steerStop?.Request();", "if (!thread.Join(SteerCloseMilliseconds))", "_steerThreadLeft = thread;", "_steerThread = null;", "stopped = _steerThreadLeft is not { IsAlive: true };");
        Assert.Contains("private void StopSteerThread() => StopSteerThread(out _);", steer, StringComparison.Ordinal);
        Assert.Contains("private const string SteerThreadLeft = \"", steer, StringComparison.Ordinal); // the named reason the runner's hold reads
    }

    [Fact]
    public void The_book_note_reaches_the_chat_once_the_screen_is_wired()
    {
        var host = Host("AutopilotHost.cs");
        InOrder(Member(host, "public override void _Process(double delta)"), "WireShell(_ui,", "ShowBookNote();", "TickSteer(session, delta);");
        var orders = Host("AutopilotHost.Orders.cs");
        Assert.Contains("private readonly OrderBookChat _bookChat = new();", orders, StringComparison.Ordinal);
        InOrder(Member(orders, "private void ShowBookNote()"), "_wiredScreen is null", "foreach (var line in _bookChat.Due(_orders?.BookNote, _orders?.BookNotes ?? 0))", "ShowChat(_ui, line);");

        // M7 slice S4 (the review, host-threads#8): the runner raises a new note through Line too; that copy is left to ShowBookNote, so the note is shown once (OrderBookPumpTests, the chat's rule).
        Assert.Contains("_orders.Line += ShowOrderLine;", Member(orders, "private void SetupOrders("), StringComparison.Ordinal);
        InOrder(Member(orders, "private void ShowOrderLine("), "_bookChat.IsUntoldNote(line, orders.BookNote, orders.BookNotes)", "return;", "ShowChat(_ui, line, answer: _orders?.LineAnswersPerson == true);"); // a line about an order the person typed shows as an answer
    }
}

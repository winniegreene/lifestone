using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;

namespace Lifestone.Client.Tests.Session.Autopilot.Commands;

/// <summary>
/// M7 slice S4 (docs/instructions.md section 5, checklist B24): the order book's pump, the pure half of the host's book file. The runner's write lands in one slot (the latest wins) and never
/// throws; the book's thread steps it to the disk under one lock, keeping a failed text unless a newer one came; the flush at a way out is the same step on the caller's thread.
/// </summary>
public sealed class OrderBookPumpTests
{
    [Fact]
    public void The_latest_write_wins_and_one_step_writes_it_once()
    {
        var disk = new FakeBookDisk();
        var pump = new OrderBookPump(disk);
        pump.Write("a");
        pump.Write("b");
        pump.Write("c");
        Assert.Empty(disk.Ops); // the runner's write touches no disk

        Assert.True(pump.Step());
        Assert.Equal(["replace c"], disk.Ops);
        Assert.Equal(("c", 1, null), (disk.Book, pump.Writes, pump.LastError));

        Assert.False(pump.Step()); // nothing new: nothing written
        Assert.Equal(["replace c"], disk.Ops);
        Assert.Equal("fake.orders.json", pump.Describe);
    }

    [Fact]
    public void A_failed_write_is_kept_and_lands_on_the_next_step()
    {
        var disk = new FakeBookDisk { Fail = new IOException("the disk is full") };
        var pump = new OrderBookPump(disk);
        pump.Write("a");
        Assert.False(pump.Step());
        Assert.Null(disk.Book);
        Assert.Contains("the disk is full", pump.LastError, StringComparison.Ordinal);
        Assert.Equal(0, pump.Writes);

        disk.Fail = null;
        Assert.True(pump.Step()); // the kept text lands
        Assert.Equal(("a", 1, null), (disk.Book, pump.Writes, pump.LastError));
    }

    [Fact]
    public void A_failed_write_gives_way_to_a_newer_one_that_came_while_it_was_written()
    {
        var disk = new FakeBookDisk { Fail = new IOException("busy") };
        var pump = new OrderBookPump(disk);
        disk.DuringReplace = () => pump.Write("newer"); // the game thread writes again while the book's thread is in the disk
        pump.Write("older");
        Assert.False(pump.Step());

        (disk.Fail, disk.DuringReplace) = (null, null);
        Assert.True(pump.Step());
        Assert.Equal("newer", disk.Book); // the failed older text never overwrites the newer one
        Assert.False(pump.Step());
        Assert.Equal(["replace older", "replace newer"], disk.Ops);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("access")]
    [InlineData("other")]
    public void Neither_the_write_nor_the_step_throws_whatever_the_disk_throws(string kind)
    {
        var disk = new FakeBookDisk
        {
            Fail = kind switch
            {
                "io" => new IOException("io"),
                "access" => new UnauthorizedAccessException("access"),
                _ => new InvalidOperationException("other"),
            },
        };
        var pump = new OrderBookPump(disk);
        pump.Write("a");
        Assert.False(pump.Step());
        pump.Flush();
        Assert.Contains(kind, pump.LastError, StringComparison.Ordinal);
        disk.Fail = null;
        pump.Flush();
        Assert.Equal("a", disk.Book);
    }

    [Fact]
    public void A_run_of_failures_is_noted_once_and_the_write_that_lands_after_it_once()
    {
        var log = new RecordingLogSink();
        var disk = new FakeBookDisk { Fail = new IOException("the disk is full") };
        var pump = new OrderBookPump(disk, log);
        pump.Write("a");
        Assert.False(pump.Step());
        Assert.False(pump.Step());
        pump.Write("b");
        Assert.False(pump.Step());
        var warning = Assert.Single(log.Entries, e => e.Severity == LogSeverity.Warning);
        Assert.Contains("fake.orders.json", warning.Message, StringComparison.Ordinal);
        Assert.Contains("IOException", warning.Message, StringComparison.Ordinal);

        disk.Fail = null;
        Assert.True(pump.Step());
        Assert.False(pump.Step());
        var landed = Assert.Single(log.Entries, e => e.Severity == LogSeverity.Info);
        Assert.Contains("3 failed", landed.Message, StringComparison.Ordinal);

        disk.Fail = new IOException("again");
        pump.Write("c");
        Assert.False(pump.Step());
        Assert.Equal(2, log.Entries.Count(e => e.Severity == LogSeverity.Warning)); // a new run of failures is a new note
    }

    [Fact]
    public void A_log_that_cannot_write_its_note_never_reaches_the_caller()
    {
        // A full disk fails the book and the log alike: the note is dropped, the text is still kept, and the flush at a way out still returns.
        var disk = new FakeBookDisk { Fail = new IOException("the disk is full") };
        var pump = new OrderBookPump(disk, new ThrowingLogSink());
        pump.Write("a");
        Assert.False(pump.Step());
        pump.Flush();
        disk.Fail = null;
        pump.Flush(); // the landing note throws too
        Assert.Equal(("a", 1), (disk.Book, pump.Writes));
    }

    [Fact]
    public void Flush_writes_the_slot_on_the_callers_thread_and_nothing_when_it_is_empty()
    {
        var disk = new FakeBookDisk();
        var pump = new OrderBookPump(disk);
        pump.Flush();
        Assert.Empty(disk.Ops);

        var thread = Environment.CurrentManagedThreadId;
        disk.DuringReplace = () => Assert.Equal(thread, Environment.CurrentManagedThreadId);
        pump.Write("last");
        pump.Flush();
        Assert.Equal(("last", 1), (disk.Book, pump.Writes));
    }

    [Fact]
    public void Read_and_set_aside_pass_to_the_disk_and_set_aside_never_deletes()
    {
        var disk = new FakeBookDisk { Book = "another character's book" };
        var pump = new OrderBookPump(disk);
        Assert.Equal("another character's book", pump.Read());
        Assert.Equal("another character's book", ((IAutopilotCheckpointStore)pump).ReadForTies());

        Assert.Equal("fake.orders.json.aside", pump.SetAside());
        Assert.Equal(["another character's book"], disk.Aside); // moved, never deleted
        Assert.Null(disk.Book);

        pump.Write("hers");
        Assert.True(pump.Step()); // the next write starts a new book beside the one set aside
        Assert.Equal(("hers", "another character's book"), (disk.Book, Assert.Single(disk.Aside)));
        Assert.Equal(["read", "read", "aside", "replace hers"], disk.Ops);
        Assert.DoesNotContain(disk.Ops, op => op.StartsWith("delete", StringComparison.Ordinal));
    }

    [Fact]
    public void A_read_that_fails_throws_as_the_checkpoint_stores_do()
    {
        // The runner's load sets an unreadable book aside on the IOException (the checkpoint's guard); only the write's contract changed.
        var pump = new OrderBookPump(new FakeBookDisk { ReadFail = new IOException("locked") });
        Assert.Throws<IOException>(() => pump.Read());
    }

    [Theory]
    [InlineData("read")]
    [InlineData("aside")]
    public void A_read_or_a_set_aside_waits_for_a_write_under_way(string call)
    {
        var disk = new FakeBookDisk { Book = "old" };
        var pump = new OrderBookPump(disk);
        using var inDisk = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        disk.DuringReplace = () =>
        {
            inDisk.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
        };
        pump.Write("new");
        var writer = new Thread(() => pump.Step()) { IsBackground = true, Name = "test-book-writer" };
        writer.Start();
        Assert.True(inDisk.Wait(TimeSpan.FromSeconds(10)));

        string? result = null;
        var other = new Thread(() => result = call == "read" ? pump.Read() : pump.SetAside()) { IsBackground = true, Name = "test-book-" + call };
        other.Start();
        Assert.False(other.Join(TimeSpan.FromMilliseconds(200))); // the write holds the lock: the other call waits, so it never meets half a replace
        release.Set();
        Assert.True(writer.Join(TimeSpan.FromSeconds(10)));
        Assert.True(other.Join(TimeSpan.FromSeconds(10)));
        Assert.Equal(["replace new", call], disk.Ops);
        if (call == "read")
        {
            Assert.Equal("new", result);
        }
        else
        {
            Assert.Equal(("fake.orders.json.aside", null, "new"), (result, disk.Book, Assert.Single(disk.Aside))); // the book just written is moved aside whole
        }
    }

    /// <summary>How much longer than the flush's own bound the test waits for it: a margin for a busy machine, far below the stalled write's release (set only after the wait).</summary>
    private const int FlushJoinSlackMilliseconds = 4000;

    [Fact]
    public void A_flush_waits_for_a_write_under_way_only_up_to_its_bound_then_says_so_and_leaves_the_last_state_to_the_books_thread()
    {
        // M7 slice S4 (the review, host-threads#5): the ways out flush on the game thread; a stalled write on the book's thread must not freeze the game behind it.
        var log = new RecordingLogSink();
        var disk = new FakeBookDisk();
        var pump = new OrderBookPump(disk, log);
        using var inDisk = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        disk.DuringReplace = () =>
        {
            if (!inDisk.IsSet)
            {
                inDisk.Set();
                release.Wait(TimeSpan.FromSeconds(30)); // the stalled disk
            }
        };
        pump.Write("a");
        var writer = new Thread(() => pump.Step()) { IsBackground = true, Name = "test-book-writer" };
        writer.Start();
        Assert.True(inDisk.Wait(TimeSpan.FromSeconds(10)));

        pump.Write("b"); // the game thread's last state, while the stalled write holds the book
        var flusher = new Thread(() => pump.Flush()) { IsBackground = true, Name = "test-book-flush" };
        flusher.Start();
        var returned = flusher.Join(TimeSpan.FromMilliseconds(OrderBookPump.FlushWaitMilliseconds + FlushJoinSlackMilliseconds));
        release.Set();
        Assert.True(writer.Join(TimeSpan.FromSeconds(10)));
        Assert.True(returned, "the flush returned within its bound instead of waiting for the stalled write");
        var warning = Assert.Single(log.Entries, e => e.Severity == LogSeverity.Warning);
        Assert.Contains("under way", warning.Message, StringComparison.Ordinal);
        Assert.Contains("fake.orders.json", warning.Message, StringComparison.Ordinal);

        Assert.True(pump.Step()); // the last state stayed in the slot for the book's thread
        Assert.Equal("b", disk.Book);
    }

    [Fact]
    public void A_flush_with_nothing_under_way_writes_at_once_and_says_nothing()
    {
        var log = new RecordingLogSink();
        var disk = new FakeBookDisk();
        var pump = new OrderBookPump(disk, log);
        pump.Write("last");
        Assert.True(pump.Flush());
        Assert.True(pump.Flush(0)); // a free lock is taken at once, whatever the bound
        Assert.Equal(("last", 1), (disk.Book, pump.Writes));
        Assert.Empty(log.Entries);
        Assert.Throws<ArgumentOutOfRangeException>(() => pump.Flush(-1));
    }

    [Fact]
    public void A_book_note_the_runner_also_raises_through_its_line_reaches_the_chat_once()
    {
        // M7 slice S4 (the review, host-threads#8): the host as it consumes both (its Line handler and ShowBookNote, once a screen is wired).
        const string Note = "order book: set aside: another character (guid 0x50000001 in the file, 0x50000002 now); moved aside; 1 saved order(s) refused guard-character";
        var chat = new OrderBookChat();
        var shown = new List<string>();
        void Line(string line)
        {
            if (!chat.IsUntoldNote(line, Note, 1))
            {
                shown.Add(line);
            }
        }

        Line(CommandRunner.Prefix + Note); // the runner counts the note, then raises it, in the same tick
        Line(CommandRunner.Prefix + "trip: queued"); // any other line goes its way
        shown.AddRange(chat.Due(Note, 1)); // the next frame's ShowBookNote
        shown.AddRange(chat.Due(Note, 1));
        Assert.Equal([CommandRunner.Prefix + "trip: queued", CommandRunner.Prefix + Note], shown);
        Assert.False(chat.IsUntoldNote(CommandRunner.Prefix + Note, Note, 1)); // told: the same words later are a line of their own
    }

    [Fact]
    public void The_chat_tells_the_newest_of_several_notes_once_and_the_hosts_own_note_once()
    {
        var chat = new OrderBookChat();
        Assert.Empty(chat.Due(null, 0));
        chat.Note(OrderBookLock.HeldElsewhere);
        chat.Note("a second note of the host's"); // the host has one: the first stands
        Assert.Equal([CommandRunner.Prefix + OrderBookLock.HeldElsewhere, CommandRunner.Prefix + "order book: read 2"], chat.Due("order book: read 2", 2));
        Assert.Empty(chat.Due("order book: read 2", 2));
        Assert.Equal([CommandRunner.Prefix + "order book: read 3"], chat.Due("order book: read 3", 3));
        Assert.Throws<ArgumentException>(() => chat.Note(" "));
    }

    [Fact]
    public void A_book_lock_another_handle_holds_reads_held_by_another_client_and_is_free_again_once_released()
    {
        // M7 slice S4 (the review, end-to-end#7): the host's lock file is opened with no sharing (OrderBookFile.Hold); this is the open a second client of the same character meets.
        var folder = Path.Combine(Path.GetTempPath(), "lifestone-book-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = OrderBookLock.PathOf(Path.Combine(folder, "bsd-mage.orders.json"));
            Assert.EndsWith("bsd-mage.orders.json.lock", path, StringComparison.Ordinal);
            var first = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var second = Assert.ThrowsAny<IOException>(() => new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None).Dispose());
            Assert.Equal(OrderBookLock.HeldElsewhere, OrderBookLock.Refusal(second));
            Assert.Contains("the order book is held by another client of this character", OrderBookLock.HeldElsewhere, StringComparison.Ordinal);

            first.Dispose(); // the holder's close (or its death: the OS closes the handle)
            using var next = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var other = OrderBookLock.Refusal(new UnauthorizedAccessException("denied"));
            Assert.StartsWith("the order book's lock could not be taken (UnauthorizedAccessException: denied)", other, StringComparison.Ordinal);
            Assert.NotEqual(OrderBookLock.HeldElsewhere, OrderBookLock.Refusal(new DirectoryNotFoundException("gone")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_null_disk_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() => new OrderBookPump(null!));
    }

    /// <summary>A log whose every write fails (the disk the log is on is full too).</summary>
    private sealed class ThrowingLogSink : ILogSink
    {
        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) => throw new IOException("the log's disk is full");
    }

    /// <summary>A book file in memory: the current text, the texts set aside, every call in order, and failures on demand.</summary>
    internal sealed class FakeBookDisk : IOrderBookDisk
    {
        public string? Book { get; set; }

        public List<string> Aside { get; } = [];

        public List<string> Ops { get; } = [];

        public Exception? Fail { get; set; }

        public Exception? ReadFail { get; set; }

        public Action? DuringReplace { get; set; }

        public string Describe => "fake.orders.json";

        public string? Read()
        {
            Ops.Add("read");
            return ReadFail is { } e ? throw e : Book;
        }

        public void Replace(string text)
        {
            Ops.Add("replace " + text);
            DuringReplace?.Invoke();
            if (Fail is { } e)
            {
                throw e;
            }

            Book = text;
        }

        public string SetAside()
        {
            Ops.Add("aside");
            if (Book is not { } text)
            {
                throw new FileNotFoundException("no book to set aside");
            }

            Aside.Add(text);
            Book = null;
            return "fake.orders.json.aside" + (Aside.Count == 1 ? string.Empty : Aside.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}

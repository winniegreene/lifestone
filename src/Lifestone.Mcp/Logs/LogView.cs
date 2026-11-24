using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Lifestone.Mcp.Logs;

/// <summary>
/// Line-numbered access to a file that keeps growing: the game's log, or the desk's events (docs/instructions.md section 6).
/// Only new bytes are scanned. Every <see cref="IndexStep"/> lines an offset is kept, so a read from any line seeks close by.
/// A line still being written is counted once it is whole. A file that shrank or whose head changed is a new generation (the
/// game started again and rotated the old file away), and line numbers start again at 0. The game never reads its own log;
/// only this server does.
/// <para>
/// One view is shared by tool calls that run at once, so its state (the lines counted, the kept offsets, the size scanned, the
/// head and the generation) is read and changed only under a private lock. <see cref="From"/> takes what it needs
/// under the lock and then reads the file with no lock held, so a caller that walks its lines slowly never holds up another call.
/// </para>
/// </summary>
public sealed partial class LogView
{
    /// <summary>Lines between two kept offsets.</summary>
    public const int IndexStep = 500;

    /// <summary>Bytes compared to notice a new file under the same name.</summary>
    public const int HeadBytes = 256;

    private readonly string? _path;
    private readonly Lock _gate = new();
    private readonly List<long> _offsets = [0];
    private byte[] _head = [];
    private long _size;
    private int _lines;
    private int _generation = 1;

    /// <summary>Creates a view of a file, which need not exist yet.</summary>
    /// <param name="path">The file, or null for none.</param>
    public LogView(string? path) => _path = path;

    /// <summary>Whole lines scanned so far in this generation.</summary>
    public int Lines
    {
        get
        {
            lock (_gate)
            {
                return _lines;
            }
        }
    }

    /// <summary>The file's generation: it rises each time the file is found replaced.</summary>
    public int Generation
    {
        get
        {
            lock (_gate)
            {
                return _generation;
            }
        }
    }

    /// <summary>True when a file is named and exists.</summary>
    public bool Exists => _path is not null && File.Exists(_path);

    /// <summary>Scans any new whole lines.</summary>
    /// <returns>The lines and the generation as this scan left them, read together, so a caller numbers and labels lines from one view.</returns>
    public (int Lines, int Generation) Scan()
    {
        lock (_gate)
        {
            ScanHeld();
            return (_lines, _generation);
        }
    }

    /// <summary>The whole lines from a zero-based line number, up to the last line scanned when this is called.</summary>
    /// <param name="start">The first line.</param>
    /// <param name="generation">When given, nothing is read unless the file is still this generation, so lines of a newer file are never numbered as an older one's.</param>
    public IEnumerable<(int Line, string Text)> From(int start, int? generation = null)
    {
        Seek? seek;
        lock (_gate)
        {
            ScanHeld();
            seek = generation is { } wanted && wanted != _generation ? null : SeekHeld(start);
        }

        return seek is { } s ? Read(s) : [];
    }

    /// <summary>The first line stamped at or after a time, by bisecting the kept offsets on the line stamp; <see cref="Lines"/> when none.</summary>
    /// <param name="utc">The time.</param>
    public int LineAt(DateTimeOffset utc)
    {
        // Held throughout: the bisection and the walk read the kept offsets, and the lines this reads are walked here, not by a caller.
        lock (_gate)
        {
            ScanHeld();
            if (_lines == 0)
            {
                return 0;
            }

            // Find the last block whose first stamped line is before the time, then walk forward inside it.
            int lo = 0, hi = _offsets.Count - 1, from = 0;
            while (lo <= hi)
            {
                var mid = (lo + hi) / 2;
                var when = FirstStampHeld(mid * IndexStep);
                if (when is { } w && w < utc)
                {
                    from = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            foreach (var (line, text) in ReadHeld(from * IndexStep))
            {
                if (Stamp(text) is { } w && w >= utc)
                {
                    return line;
                }
            }

            return _lines;
        }
    }

    /// <summary>The time on the newest stamped line, or null.</summary>
    public DateTimeOffset? Newest()
    {
        lock (_gate)
        {
            ScanHeld();
            for (var block = _offsets.Count - 1; block >= 0; block--)
            {
                DateTimeOffset? newest = null;
                foreach (var (_, text) in ReadHeld(block * IndexStep))
                {
                    newest = Stamp(text) ?? newest;
                }

                if (newest is not null)
                {
                    return newest;
                }
            }

            return null;
        }
    }

    /// <summary>The ISO-8601 UTC stamp a game log line starts with, or null.</summary>
    /// <param name="text">The line.</param>
    public static DateTimeOffset? Stamp(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var m = StampPattern().Match(text);
        return m.Success && DateTimeOffset.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var when) ? when : null;
    }

    /// <summary>The level and category of a game log line ("2026-11-21T10:00:00.000Z INFO  [autopilot] ..."), or nulls.</summary>
    /// <param name="text">The line.</param>
    public static (string? Level, string? Category) Parts(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var m = PartsPattern().Match(text);
        return m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : (null, null);
    }

    // Called with the lock held.
    private void ScanHeld()
    {
        if (!Exists)
        {
            return;
        }

        using var stream = Open();
        var size = stream.Length;
        var head = new byte[Math.Min(HeadBytes, size)];
        stream.ReadExactly(head);
        var common = Math.Min(head.Length, _head.Length);
        if (size < _size || !head.AsSpan(0, common).SequenceEqual(_head.AsSpan(0, common)))
        {
            Reset();
        }

        _head = head;
        if (size == _size)
        {
            return;
        }

        stream.Position = _size;
        var position = _size;
        var buffer = new byte[64 * 1024];
        var pending = 0L;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                pending++;
                if (buffer[i] != (byte)'\n')
                {
                    continue;
                }

                position += pending;
                pending = 0;
                _lines++;
                if (_lines % IndexStep == 0)
                {
                    _offsets.Add(position);
                }
            }
        }

        _size = position; // a torn last line is read again next scan
    }

    // Where a read from a line starts: the kept offset at or before it, that offset's line, and the lines known now. Null when there
    // is nothing to read. Called with the lock held.
    private Seek? SeekHeld(int start)
    {
        if (!Exists || start >= _lines)
        {
            return null;
        }

        start = Math.Max(0, start);
        var block = Math.Min(start / IndexStep, _offsets.Count - 1);
        return new Seek(_offsets[block], block * IndexStep, start, _lines);
    }

    // Reads the file from a seek; it touches none of the view's state, so it needs no lock.
    private IEnumerable<(int Line, string Text)> Read(Seek seek)
    {
        var number = seek.Number;
        using var stream = Open();
        stream.Position = seek.Offset;
        using var reader = new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: false);
        while (number < seek.Lines && reader.ReadLine() is { } text)
        {
            if (number >= seek.Start)
            {
                yield return (number, text);
            }

            number++;
        }
    }

    // A read from a line inside a method that holds the lock and walks the lines itself.
    private IEnumerable<(int Line, string Text)> ReadHeld(int start) => SeekHeld(start) is { } seek ? Read(seek) : [];

    private DateTimeOffset? FirstStampHeld(int line)
    {
        foreach (var (_, text) in ReadHeld(line))
        {
            if (Stamp(text) is { } when)
            {
                return when;
            }
        }

        return null;
    }

    private void Reset()
    {
        _size = 0;
        _lines = 0;
        _offsets.Clear();
        _offsets.Add(0);
        _head = [];
        _generation++;
    }

    private FileStream Open() => new(_path!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    [GeneratedRegex(@"^(?:ERROR: )?(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z)", RegexOptions.CultureInvariant)]
    private static partial Regex StampPattern();

    [GeneratedRegex(@"^(?:ERROR: )?\S+\s+(TRACE|DEBUG|INFO|WARN|WARNING|ERROR|FATAL)\s+\[([^\]]+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex PartsPattern();

    /// <summary>A read's start, taken under the lock: the byte offset, the line at that offset, the first line wanted and the lines known.</summary>
    private readonly record struct Seek(long Offset, int Number, int Start, int Lines);
}

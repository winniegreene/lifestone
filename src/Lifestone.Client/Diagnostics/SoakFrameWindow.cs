namespace Lifestone.Client.Diagnostics;

/// <summary>
/// The frame times of one <c>[soak]</c> interval (M5 item 0 c3): sampled every frame without allocating, read once per interval.
/// The maximum and the over-50 and over-75 ms counts are exact for the whole interval; the 99th percentile is read from the last
/// <see cref="Capacity"/> frames (16,384 by default: a minute at 240 fps with room to spare). M6 16 Eperf: the frames are counted
/// and their mean is exact for the whole interval too (<see cref="Frames"/>, <see cref="Mean"/>), so two runs can be compared by
/// what a frame took on average, not by the worst frame of a minute alone.
/// </summary>
public sealed class SoakFrameWindow
{
    /// <summary>The frame length that is a failure of the 50 ms frame rule (DoD 15).</summary>
    public const double Over50Milliseconds = 50.0;

    /// <summary>The frame length that fails a gate outright (the 75 ms rule).</summary>
    public const double Over75Milliseconds = 75.0;

    private readonly double[] _ring;
    private readonly double[] _scratch;
    private int _next;
    private int _filled;
    private double _total;

    /// <summary>Creates the window with its two buffers; nothing is allocated after this.</summary>
    /// <param name="capacity">Frames the percentile reads (at least 1).</param>
    public SoakFrameWindow(int capacity = 16384)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _ring = new double[capacity];
        _scratch = new double[capacity];
    }

    /// <summary>The frames the percentile reads.</summary>
    public int Capacity => _ring.Length;

    /// <summary>Frames sampled since the last <see cref="Reset"/>.</summary>
    public long Frames { get; private set; }

    /// <summary>The longest frame since the last <see cref="Reset"/>, in milliseconds (0 when none).</summary>
    public double Max { get; private set; }

    /// <summary>M6 16 Eperf: the mean frame since the last <see cref="Reset"/>, in milliseconds (0 when none): every frame's time over the frames, exact for the whole interval.</summary>
    public double Mean => Frames == 0 ? 0.0 : _total / Frames;

    /// <summary>Frames longer than 20 ms, allowing a little jitter around the normal 60 Hz cadence.</summary>
    public int Over20 { get; private set; }

    /// <summary>Frames taking longer than two 60 Hz refresh intervals.</summary>
    public int OverTwoRefreshes { get; private set; }

    /// <summary>Of the over-20 ms frames, those where drawing alone exceeded one 60 Hz interval.</summary>
    public int SlowDraws { get; private set; }

    /// <summary>Frames longer than 50 ms since the last <see cref="Reset"/>.</summary>
    public int Over50 { get; private set; }

    /// <summary>Frames longer than 75 ms since the last <see cref="Reset"/>.</summary>
    public int Over75 { get; private set; }

    /// <summary>Adds one frame time in milliseconds. Allocation free.</summary>
    /// <param name="milliseconds">The frame time.</param>
    /// <param name="drawMilliseconds">Wall time between pre-draw and post-draw, zero if unavailable.</param>
    public void Add(double milliseconds, double drawMilliseconds = 0.0)
    {
        _ring[_next] = milliseconds;
        _next = _next + 1 == _ring.Length ? 0 : _next + 1;
        if (_filled < _ring.Length)
        {
            _filled++;
        }

        Frames++;
        _total += milliseconds;
        if (milliseconds > Max)
        {
            Max = milliseconds;
        }

        if (milliseconds > 20.0)
        {
            Over20++;
            if (drawMilliseconds > 1000.0 / 60)
            {
                SlowDraws++;
            }

            if (milliseconds > 1000.0 / 30)
            {
                OverTwoRefreshes++;
            }
        }

        if (milliseconds > Over50Milliseconds)
        {
            Over50++;
        }

        if (milliseconds > Over75Milliseconds)
        {
            Over75++;
        }
    }

    /// <summary>
    /// The 99th percentile (nearest rank) of the last <see cref="Capacity"/> frames, in milliseconds; 0 when none. Sorts a copy in a
    /// buffer made at construction: it allocates nothing, but it is for the once-a-minute read, not for a frame.
    /// </summary>
    public double P99()
    {
        if (_filled == 0)
        {
            return 0.0;
        }

        Array.Copy(_ring, _scratch, _filled);
        Array.Sort(_scratch, 0, _filled);
        var rank = (int)Math.Ceiling(0.99 * _filled);
        return _scratch[Math.Clamp(rank, 1, _filled) - 1];
    }

    /// <summary>Starts a new interval.</summary>
    public void Reset()
    {
        _next = 0;
        _filled = 0;
        _total = 0.0;
        Frames = 0;
        Max = 0.0;
        Over20 = 0;
        OverTwoRefreshes = 0;
        SlowDraws = 0;
        Over50 = 0;
        Over75 = 0;
    }
}

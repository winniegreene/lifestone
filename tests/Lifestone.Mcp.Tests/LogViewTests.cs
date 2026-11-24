using System.Globalization;
using System.Text;
using Lifestone.Mcp.Logs;

namespace Lifestone.Mcp.Tests;

/// <summary>The log reader (docs/instructions.md section 6): whole lines only, a new generation when the game starts again, reads and time lookups across the kept offsets.</summary>
public sealed class LogViewTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 21, 10, 0, 0, TimeSpan.Zero);
    private readonly string _file = Path.Combine(Path.GetTempPath(), "lifestone-mcp-log-" + Guid.NewGuid().ToString("N") + ".log");

    public void Dispose() => File.Delete(_file);

    [Fact]
    public void A_line_still_being_written_is_counted_once_whole()
    {
        File.WriteAllText(_file, Line(0) + "\n" + "2026-11-21T10:00:01.000Z INFO  [autopilot] half");
        var view = new LogView(_file);
        view.Scan();
        Assert.Equal(1, view.Lines);
        File.AppendAllText(_file, " done\n");
        view.Scan();
        Assert.Equal(2, view.Lines);
        Assert.EndsWith("half done", view.From(1).Single().Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_from_any_line_across_the_kept_offsets()
    {
        Write(LogView.IndexStep * 2 + 37);
        var view = new LogView(_file);
        var lines = view.From(LogView.IndexStep + 3).Take(3).ToList();
        Assert.Equal([LogView.IndexStep + 3, LogView.IndexStep + 4, LogView.IndexStep + 5], lines.Select(l => l.Line));
        Assert.Contains("n=" + (LogView.IndexStep + 3).ToString(CultureInfo.InvariantCulture), lines[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_time_finds_its_first_line_by_bisection()
    {
        Write(LogView.IndexStep * 3 + 10);
        var view = new LogView(_file);
        Assert.Equal(1234, view.LineAt(Start.AddSeconds(1234)));
        Assert.Equal(0, view.LineAt(Start.AddDays(-1)));
        Assert.Equal(view.Lines, view.LineAt(Start.AddDays(1)));
        Assert.Equal(Start.AddSeconds(view.Lines - 1), view.Newest());
    }

    [Fact]
    public void A_file_that_shrank_or_changed_its_head_is_a_new_generation()
    {
        Write(20);
        var view = new LogView(_file);
        view.Scan();
        Assert.Equal((20, 1), (view.Lines, view.Generation));
        File.WriteAllText(_file, "2026-11-22T00:00:00.000Z INFO  [log] a new run\n");
        view.Scan();
        Assert.Equal((1, 2), (view.Lines, view.Generation));
    }

    [Theory]
    [InlineData("2026-11-21T10:00:00.000Z INFO  [autopilot] cycle n=3", "INFO", "autopilot")]
    [InlineData("2026-11-21T10:00:00.000Z WARN  [autopilot steer] refused", "WARN", "autopilot steer")]
    [InlineData("not a log line", null, null)]
    public void The_level_and_category_are_read(string line, string? level, string? category) => Assert.Equal((level, category), LogView.Parts(line));

    [Fact]
    public void A_missing_file_has_no_lines()
    {
        var view = new LogView(_file + ".none");
        Assert.False(view.Exists);
        Assert.Empty(view.From(0));
        Assert.Null(view.Newest());
    }

    private static string Line(int n) => Start.AddSeconds(n).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture) + " INFO  [autopilot] cycle n=" + n.ToString(CultureInfo.InvariantCulture);

    private void Write(int lines)
    {
        var b = new StringBuilder();
        for (var n = 0; n < lines; n++)
        {
            b.Append(Line(n)).Append('\n');
        }

        File.WriteAllText(_file, b.ToString());
    }
}

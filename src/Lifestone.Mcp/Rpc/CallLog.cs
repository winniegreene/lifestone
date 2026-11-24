using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Lifestone.Mcp.Rpc;

/// <summary>
/// Every request the server reads and every answer it writes, one JSON line each pair, cleaned by the <see cref="Redactor"/> as error text is
/// (docs/instructions.md section 7). Each server process writes its own file, so two clients on one run folder never share a writer.
/// </summary>
public sealed class CallLog : IDisposable
{
    private readonly TextWriter _writer;
    private readonly Redactor _redact;
    private readonly object _gate = new();

    /// <summary>Creates a log that writes to <paramref name="writer"/>.</summary>
    /// <param name="writer">Where the lines go; the log owns it.</param>
    /// <param name="redact">Cleans both texts.</param>
    public CallLog(TextWriter writer, Redactor redact)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _redact = redact ?? throw new ArgumentNullException(nameof(redact));
    }

    /// <summary>Opens <c>&lt;run&gt;/mcp-calls/&lt;UTC start&gt;-&lt;pid&gt;.ndjson</c> for appending.</summary>
    /// <param name="runDirectory">The run folder.</param>
    /// <param name="redact">Cleans both texts.</param>
    public static CallLog Open(string runDirectory, Redactor redact)
    {
        var folder = Path.Combine(runDirectory, "mcp-calls");
        Directory.CreateDirectory(folder);
        var name = string.Create(CultureInfo.InvariantCulture, $"{DateTime.UtcNow:yyyyMMdd'T'HHmmss'Z'}-{Environment.ProcessId}.ndjson");
        var stream = new FileStream(Path.Combine(folder, name), FileMode.Append, FileAccess.Write, FileShare.Read);
        return new CallLog(new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n" }, redact);
    }

    /// <summary>Writes one request and its answer (null for a notification) as one line, flushed.</summary>
    /// <param name="request">The line read.</param>
    /// <param name="answer">The line written, or null.</param>
    /// <param name="milliseconds">From the read to the answer.</param>
    public void Record(string request, string? answer, double milliseconds)
    {
        var entry = new JsonObject
        {
            ["at"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            ["ms"] = Math.Round(milliseconds, 1),
            ["request"] = _redact.Clean(request),
            ["response"] = answer is null ? null : _redact.Clean(answer),
        };
        var text = entry.ToJsonString();
        lock (_gate)
        {
            _writer.WriteLine(text);
            _writer.Flush();
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _writer.Dispose();
}

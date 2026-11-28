using System.Globalization;
using System.Text;

namespace Lifestone.Mcp.Web;

/// <summary>One request the gear page read: its method, path, query, headers and body (docs/gear-page.md, "The server").</summary>
/// <param name="Method">GET or POST.</param>
/// <param name="Path">The path, before any <c>?</c>, as sent.</param>
/// <param name="Query">The query's values, decoded; a name given twice keeps its first value.</param>
/// <param name="Headers">Each header's values by name, case-blind.</param>
/// <param name="Body">The body, empty for a GET.</param>
public sealed record PageRequest(string Method, string Path, IReadOnlyDictionary<string, string> Query, IReadOnlyDictionary<string, IReadOnlyList<string>> Headers, byte[] Body)
{
    /// <summary>The one value of a header, or null when it is absent or given more than once.</summary>
    /// <param name="name">The header's name.</param>
    public string? Header(string name) => Headers.TryGetValue(name, out var values) && values.Count == 1 ? values[0] : null;

    /// <summary>How many times a header was given.</summary>
    /// <param name="name">The header's name.</param>
    public int HeaderCount(string name) => Headers.TryGetValue(name, out var values) ? values.Count : 0;
}

/// <summary>What reading a request gave: the request, or the status and reason it is refused with.</summary>
/// <param name="Request">The request, or null.</param>
/// <param name="Status">The refusal's HTTP status (0 with a request).</param>
/// <param name="Problem">Why, in a few words, or null.</param>
public readonly record struct PageRead(PageRequest? Request, int Status, string? Problem)
{
    /// <summary>A refusal.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="problem">Why.</param>
    public static PageRead Refused(int status, string problem) => new(null, status, problem);
}

/// <summary>
/// A small HTTP/1.1 request reader for the gear page: GET and POST only, a body only by <c>Content-Length</c> (no chunked transfer),
/// a cap on the head and on the body. Anything else is refused by status and reason; it never throws on a bad request.
/// </summary>
public static class PageRequestReader
{
    /// <summary>The longest request line and headers together, in bytes.</summary>
    public const int MaxHeadBytes = 8 * 1024;

    /// <summary>The most headers one request carries.</summary>
    public const int MaxHeaders = 64;

    /// <summary>The longest body, in bytes: the page's largest order (a discard of 26 pieces) is well under it.</summary>
    public const int MaxBodyBytes = 16 * 1024;

    private static readonly byte[] HeadEnd = "\r\n\r\n"u8.ToArray();

    /// <summary>Reads one request from <paramref name="stream"/>.</summary>
    /// <param name="stream">The connection.</param>
    /// <param name="cancel">Ends the read (the connection's timeout).</param>
    public static async Task<PageRead> ReadAsync(Stream stream, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var buffer = new byte[MaxHeadBytes];
        var filled = 0;
        var headEnd = -1;
        while (headEnd < 0)
        {
            if (filled == buffer.Length)
            {
                return PageRead.Refused(431, "the request's head is over " + MaxHeadBytes.ToString(CultureInfo.InvariantCulture) + " bytes");
            }

            var read = await stream.ReadAsync(buffer.AsMemory(filled), cancel).ConfigureAwait(false);
            if (read == 0)
            {
                return PageRead.Refused(400, "the connection closed before the request's head ended");
            }

            filled += read;
            headEnd = buffer.AsSpan(0, filled).IndexOf(HeadEnd);
        }

        var parsed = ParseHead(Encoding.Latin1.GetString(buffer, 0, headEnd), out var method, out var target, out var headers);
        if (parsed is { } refused)
        {
            return refused;
        }

        var bodyStart = headEnd + HeadEnd.Length;
        var length = 0;
        if (headers.ContainsKey("Transfer-Encoding"))
        {
            return PageRead.Refused(501, "a chunked or encoded body is not read here: send Content-Length");
        }

        if (headers.TryGetValue("Content-Length", out var lengths))
        {
            if (lengths.Count != 1 || !int.TryParse(lengths[0], NumberStyles.None, CultureInfo.InvariantCulture, out length))
            {
                return PageRead.Refused(400, "Content-Length is one whole number");
            }

            if (length > MaxBodyBytes)
            {
                return PageRead.Refused(413, "the body is over " + MaxBodyBytes.ToString(CultureInfo.InvariantCulture) + " bytes");
            }
        }
        else if (method == "POST")
        {
            return PageRead.Refused(411, "a POST needs Content-Length");
        }

        var body = new byte[length];
        var have = Math.Min(length, filled - bodyStart);
        Array.Copy(buffer, bodyStart, body, 0, have);
        while (have < length)
        {
            var read = await stream.ReadAsync(body.AsMemory(have), cancel).ConfigureAwait(false);
            if (read == 0)
            {
                return PageRead.Refused(400, "the connection closed before the body ended");
            }

            have += read;
        }

        var question = target.IndexOf('?', StringComparison.Ordinal);
        var path = question < 0 ? target : target[..question];
        var query = question < 0 ? new Dictionary<string, string>(StringComparer.Ordinal) : ParseQuery(target[(question + 1)..]);
        if (query is null)
        {
            return PageRead.Refused(400, "the query is not well formed");
        }

        var frozen = headers.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value, StringComparer.OrdinalIgnoreCase);
        return new PageRead(new PageRequest(method, path, query, frozen, body), 0, null);
    }

    private static PageRead? ParseHead(string head, out string method, out string target, out Dictionary<string, List<string>> headers)
    {
        method = target = string.Empty;
        headers = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var lines = head.Split("\r\n");
        var start = lines[0].Split(' ');
        if (start.Length != 3 || start[2] is not ("HTTP/1.1" or "HTTP/1.0"))
        {
            return PageRead.Refused(400, "the request line is not METHOD /path HTTP/1.1");
        }

        method = start[0];
        target = start[1];
        if (method is not ("GET" or "POST"))
        {
            return PageRead.Refused(405, "only GET and POST are served");
        }

        if (!target.StartsWith('/') || target.Any(c => c <= ' ' || c > '~'))
        {
            return PageRead.Refused(400, "the target is not a plain path");
        }

        if (lines.Length - 1 > MaxHeaders)
        {
            return PageRead.Refused(431, "more than " + MaxHeaders.ToString(CultureInfo.InvariantCulture) + " headers");
        }

        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0 || line[0] is ' ' or '\t' || line[..colon].Any(c => c <= ' ' || c > '~'))
            {
                return PageRead.Refused(400, "a header line is not 'Name: value'");
            }

            var name = line[..colon];
            var value = line[(colon + 1)..].Trim(' ', '\t');
            if (!headers.TryGetValue(name, out var values))
            {
                headers[name] = values = [];
            }

            values.Add(value);
        }

        return null;
    }

    private static Dictionary<string, string>? ParseQuery(string query)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = query.IndexOf('%', StringComparison.Ordinal); i >= 0; i = query.IndexOf('%', i + 1))
        {
            if (i + 2 >= query.Length || !Uri.IsHexDigit(query[i + 1]) || !Uri.IsHexDigit(query[i + 2]))
            {
                return null; // a % not followed by two hex digits
            }
        }

        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            string name, value;
            try
            {
                name = Uri.UnescapeDataString((eq < 0 ? pair : pair[..eq]).Replace('+', ' '));
                value = eq < 0 ? string.Empty : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            }
            catch (UriFormatException)
            {
                return null;
            }

            values.TryAdd(name, value);
        }

        return values;
    }
}

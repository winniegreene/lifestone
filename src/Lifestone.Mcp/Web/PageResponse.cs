using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Lifestone.Mcp.Web;

/// <summary>An answer with no end of its own: the head is sent, then <paramref name="Pump"/> writes until it returns or the client goes.</summary>
/// <param name="Pump">Writes the body to the connection.</param>
/// <param name="Headers">Headers of the answer besides the standard ones.</param>
/// <param name="Owner">Released when the answer ends, however it ends; null: nothing to release.</param>
public sealed record PageStream(Func<Stream, CancellationToken, Task> Pump, IReadOnlyDictionary<string, string>? Headers = null, IAsyncDisposable? Owner = null);

/// <summary>
/// One answer of the gear page: always <c>Connection: close</c>, headers that keep it out of caches and frames, and a <c>Content-Length</c>, except for a
/// <see cref="PageStream"/>, whose body ends when the connection does.
/// </summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="ContentType">The body's media type.</param>
/// <param name="Body">The body.</param>
/// <param name="Policy">The page's Content-Security-Policy, or null for an answer that is not a page.</param>
/// <param name="Live">The stream that replaces the body, or null.</param>
public sealed record PageResponse(int Status, string ContentType, byte[] Body, string? Policy = null, PageStream? Live = null)
{
    /// <summary>A JSON answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The JSON.</param>
    public static PageResponse Json(int status, JsonNode body) => new(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(body.ToJsonString()));

    /// <summary>A plain-text answer: a refusal or an error.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="text">The words.</param>
    public static PageResponse Text(int status, string text) => new(status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text + "\n"));

    /// <summary>A 200 answer that streams.</summary>
    /// <param name="contentType">The body's media type.</param>
    /// <param name="stream">The stream.</param>
    public static PageResponse Streaming(string contentType, PageStream stream) => new(200, contentType, [], null, stream);

    /// <summary>Writes the answer.</summary>
    /// <param name="stream">The connection.</param>
    /// <param name="cancel">Ends the write.</param>
    public async Task WriteAsync(Stream stream, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            var head = new StringBuilder();
            head.Append(CultureInfo.InvariantCulture, $"HTTP/1.1 {Status} {Reason(Status)}\r\n");
            head.Append(CultureInfo.InvariantCulture, $"Content-Type: {ContentType}\r\n");
            if (Live is null)
            {
                head.Append(CultureInfo.InvariantCulture, $"Content-Length: {Body.Length}\r\n");
            }

            head.Append("Connection: close\r\n");
            head.Append("Cache-Control: no-store\r\n");
            head.Append("X-Content-Type-Options: nosniff\r\n");
            head.Append("X-Frame-Options: DENY\r\n");
            head.Append("Referrer-Policy: no-referrer\r\n");
            if (Policy is not null)
            {
                head.Append(CultureInfo.InvariantCulture, $"Content-Security-Policy: {Policy}\r\n");
            }

            foreach (var (name, value) in Live?.Headers ?? new Dictionary<string, string>())
            {
                head.Append(CultureInfo.InvariantCulture, $"{name}: {value}\r\n");
            }

            head.Append("\r\n");
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), cancel).ConfigureAwait(false);
            if (Live is null)
            {
                await stream.WriteAsync(Body, cancel).ConfigureAwait(false);
                await stream.FlushAsync(cancel).ConfigureAwait(false);
                return;
            }

            await stream.FlushAsync(cancel).ConfigureAwait(false);
            await Live.Pump(stream, cancel).ConfigureAwait(false);
        }
        finally
        {
            if (Live?.Owner is { } owner)
            {
                await owner.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static string Reason(int status) => status switch
    {
        200 => "OK",
        400 => "Bad Request",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        408 => "Request Timeout",
        411 => "Length Required",
        413 => "Content Too Large",
        431 => "Request Header Fields Too Large",
        500 => "Internal Server Error",
        501 => "Not Implemented",
        503 => "Service Unavailable",
        _ => "Status",
    };
}

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Lifestone.Mcp.Web;

/// <summary>One answer of the gear page: always <c>Connection: close</c>, a <c>Content-Length</c>, and headers that keep it out of caches and frames.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="ContentType">The body's media type.</param>
/// <param name="Body">The body.</param>
/// <param name="Policy">The page's Content-Security-Policy, or null for an answer that is not a page.</param>
public sealed record PageResponse(int Status, string ContentType, byte[] Body, string? Policy = null)
{
    /// <summary>A JSON answer.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The JSON.</param>
    public static PageResponse Json(int status, JsonNode body) => new(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(body.ToJsonString()));

    /// <summary>A plain-text answer: a refusal or an error.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="text">The words.</param>
    public static PageResponse Text(int status, string text) => new(status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text + "\n"));

    /// <summary>Writes the answer.</summary>
    /// <param name="stream">The connection.</param>
    /// <param name="cancel">Ends the write.</param>
    public async Task WriteAsync(Stream stream, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var head = new StringBuilder();
        head.Append(CultureInfo.InvariantCulture, $"HTTP/1.1 {Status} {Reason(Status)}\r\n");
        head.Append(CultureInfo.InvariantCulture, $"Content-Type: {ContentType}\r\n");
        head.Append(CultureInfo.InvariantCulture, $"Content-Length: {Body.Length}\r\n");
        head.Append("Connection: close\r\n");
        head.Append("Cache-Control: no-store\r\n");
        head.Append("X-Content-Type-Options: nosniff\r\n");
        head.Append("X-Frame-Options: DENY\r\n");
        head.Append("Referrer-Policy: no-referrer\r\n");
        if (Policy is not null)
        {
            head.Append(CultureInfo.InvariantCulture, $"Content-Security-Policy: {Policy}\r\n");
        }

        head.Append("\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), cancel).ConfigureAwait(false);
        await stream.WriteAsync(Body, cancel).ConfigureAwait(false);
        await stream.FlushAsync(cancel).ConfigureAwait(false);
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

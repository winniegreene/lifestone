using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>
/// The one builder of an order file's text (the steer contract's envelope v1, as <see cref="SteerOrder.Parse"/> reads it; docs/instructions.md section 3, Envelope). The MCP writes its orders with it and the desk's tests drop the same
/// bytes, so a writer and the reader never drift apart. <c>why</c> is cleaned here the way the reader cleans it (control characters to spaces, at most <see cref="SteerOrder.MaxWhyLength"/> characters, trimmed), so the file holds what the
/// desk's log will show. What the reader refuses by name (an unknown kind, a bad <c>by</c>) is left for the desk to refuse; what no order may carry is refused here.
/// </summary>
public static class SteerEnvelope
{
    /// <summary>An order file's text.</summary>
    /// <param name="id">The order's id (<see cref="SteerOrder.IsId"/>).</param>
    /// <param name="kind">Its kind (one of <see cref="SteerKinds.All"/>).</param>
    /// <param name="args">Its arguments (an object), or null for none.</param>
    /// <param name="by">Who wrote it (a short token: the role).</param>
    /// <param name="why">Why, for the desk's log.</param>
    /// <param name="issuedUtc">When it was written (kept to the millisecond).</param>
    /// <param name="expiresSeconds">Its take-by: how long after <paramref name="issuedUtc"/> the desk may still take it.</param>
    /// <param name="characterGuid">The character it is written for (<c>guard.character_guid</c>).</param>
    /// <param name="boot">The process it is written for (<c>guard.boot</c>), or null to write none.</param>
    /// <param name="dryRun">Every check, no act.</param>
    public static string Text(string id, string kind, JsonNode? args, string by, string why, DateTimeOffset issuedUtc, int expiresSeconds, uint characterGuid, long? boot, bool dryRun)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        if (!SteerOrder.IsId(id))
        {
            throw new ArgumentException($"'{id}' cannot name an order: 1 to 64 letters, digits, '.', '_' or '-', and not a device name", nameof(id));
        }

        if (args is not (null or JsonObject))
        {
            throw new ArgumentException("an order's args must be an object", nameof(args));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(expiresSeconds, SteerOrder.MinExpiresSeconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(expiresSeconds, SteerOrder.MaxExpiresSeconds);
        return SteerJson.Text(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("v", SteerOrder.Version);
            w.WriteString("id", id);
            w.WriteString("kind", kind);
            w.WriteString("by", by);
            w.WriteString("why", CleanWhy(why));
            w.WriteString("issued_utc", SteerJson.Utc(issuedUtc));
            w.WriteNumber("expires_s", expiresSeconds);
            w.WriteBoolean("dry_run", dryRun);
            w.WriteStartObject("guard");
            w.WriteString("character_guid", SteerJson.Guid(characterGuid));
            if (boot is { } b)
            {
                w.WriteNumber("boot", b);
            }

            w.WriteEndObject();
            if (args is not null)
            {
                w.WritePropertyName("args");
                args.WriteTo(w);
            }

            w.WriteEndObject();
        });
    }

    /// <summary><paramref name="why"/> as the reader keeps it: control characters to spaces, at most <see cref="SteerOrder.MaxWhyLength"/> characters, trimmed; empty for none.</summary>
    /// <param name="why">The text.</param>
    public static string CleanWhy(string? why)
    {
        if (string.IsNullOrWhiteSpace(why))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(Math.Min(why.Length, SteerOrder.MaxWhyLength));
        foreach (var c in why)
        {
            sb.Append(char.IsControl(c) ? ' ' : c);
            if (sb.Length == SteerOrder.MaxWhyLength)
            {
                break;
            }
        }

        return sb.ToString().Trim();
    }
}

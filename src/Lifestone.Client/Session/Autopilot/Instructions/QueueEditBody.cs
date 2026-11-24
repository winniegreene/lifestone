using System.Globalization;
using System.Text.Json;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>What <see cref="QueueEditBody.Read"/> made of a <c>queue_edit</c> order's arguments.</summary>
/// <param name="Op">The edit: one of <see cref="QueueEditBody.Ops"/>; empty when it could not be read.</param>
/// <param name="Ids">The item ids it names (cancel: one or more; move: exactly one; every other op: none).</param>
/// <param name="To">For a move: the queue place it goes to, from 0 (the head); null otherwise.</param>
/// <param name="ExpectVersion">The queue version the writer last read: the runner refuses the edit <c>stale-queue:&lt;v&gt;</c> when the queue moved since; -1 when refused.</param>
/// <param name="Refusal">The refusal's name; null when read.</param>
/// <param name="Detail">The reason in words, or what was read.</param>
public sealed record QueueEditRead(string Op, IReadOnlyList<string> Ids, int? To, long ExpectVersion, string? Refusal, string Detail);

/// <summary>
/// The <c>queue_edit</c> order's body (docs/instructions.md section 3, Kinds; section 4, Lanes): <c>{"op":"cancel","ids":["d1-7.2"],"expect_version":42}</c>. A control: answered at once and never queued. Read strictly; whether the edit
/// can act (the version, the ids, whose items they are) is the runner's, at the frame.
/// </summary>
public static class QueueEditBody
{
    /// <summary>The edits this build reads.</summary>
    public static IReadOnlyList<string> Ops { get; } = ["cancel", "clear", "move", "stop", "pause", "resume"];

    private static readonly string[] Fields = ["op", "ids", "to", "expect_version"];

    /// <summary>Reads a <c>queue_edit</c> order's arguments.</summary>
    /// <param name="args">The order's <c>args</c>.</param>
    public static QueueEditRead Read(JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object)
        {
            return Refused(string.Empty, "bad-args", "a queue_edit order's args must be an object");
        }

        var op = args.TryGetProperty("op", out var opElement) && opElement.ValueKind == JsonValueKind.String ? opElement.GetString()! : null;
        if (op is null || !Ops.Contains(op, StringComparer.Ordinal))
        {
            return Refused(string.Empty, "unknown-op", $"op must be one of {string.Join(", ", Ops)}");
        }

        foreach (var property in args.EnumerateObject())
        {
            if (!Fields.Contains(property.Name, StringComparer.Ordinal))
            {
                return Refused(op, "bad-args", $"'{property.Name}' is no field of a queue_edit; it takes {string.Join(", ", Fields)}");
            }
        }

        if (!args.TryGetProperty("expect_version", out var expect) || expect.ValueKind != JsonValueKind.Number || !expect.TryGetInt64(out var version) || version < 0)
        {
            return Refused(op, "bad-args", "expect_version is required: the queue version last read (a whole number from 0)");
        }

        var named = op is "cancel" or "move";
        var ids = new List<string>();
        if (args.TryGetProperty("ids", out var idsElement) && idsElement.ValueKind != JsonValueKind.Null)
        {
            if (!named)
            {
                return Refused(op, "bad-args", $"{op} takes no ids (it acts on the whole queue)");
            }

            if (idsElement.ValueKind != JsonValueKind.Array)
            {
                return Refused(op, "bad-args", "ids must be an array of item ids");
            }

            foreach (var id in idsElement.EnumerateArray())
            {
                if (id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
                {
                    return Refused(op, "bad-args", "every id must be a non-empty string");
                }

                ids.Add(id.GetString()!);
            }
        }

        if (named && ids.Count == 0)
        {
            return Refused(op, "bad-args", $"{op} needs ids: the item ids it acts on");
        }

        if (op == "move" && ids.Count != 1)
        {
            return Refused(op, "bad-args", "move takes exactly one id");
        }

        int? to = null;
        if (args.TryGetProperty("to", out var toElement) && toElement.ValueKind != JsonValueKind.Null)
        {
            if (op != "move")
            {
                return Refused(op, "bad-args", $"{op} takes no to (only move does)");
            }

            if (toElement.ValueKind != JsonValueKind.Number || !toElement.TryGetInt32(out var place) || place < 0)
            {
                return Refused(op, "bad-args", "to must be a queue place: a whole number from 0 (the head)");
            }

            to = place;
        }

        if (op == "move" && to is null)
        {
            return Refused(op, "bad-args", "move needs to: the queue place, from 0 (the head)");
        }

        var what = ids.Count == 0 ? op : $"{op} {string.Join(" ", ids)}{(to is { } t ? " to " + t.ToString(CultureInfo.InvariantCulture) : string.Empty)}";
        return new QueueEditRead(op, ids, to, version, null, $"{what} at queue version {version.ToString(CultureInfo.InvariantCulture)}");
    }

    private static QueueEditRead Refused(string op, string refusal, string detail) => new(op, [], null, -1, refusal, detail);
}

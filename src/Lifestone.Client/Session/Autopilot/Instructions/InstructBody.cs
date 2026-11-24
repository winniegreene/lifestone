using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>One item of an <c>instruct</c> order, as its row bound it.</summary>
/// <param name="N">Its place in the group, from 1 (its id is <c>&lt;envelope id&gt;.&lt;N&gt;</c>).</param>
/// <param name="Do">Its kind (<see cref="InstructionKind.Name"/>).</param>
/// <param name="Line">The chat line the runner takes for it.</param>
/// <param name="Args">The item's object as written (<c>do</c> and its arguments; cloned, so safe to keep).</param>
public sealed record InstructItem(int N, string Do, string Line, JsonElement Args);

/// <summary>What <see cref="InstructBody.Read"/> made of an <c>instruct</c> order's arguments: every item bound, or a refusal by name for the whole group.</summary>
/// <param name="Items">The items, in order; empty when refused.</param>
/// <param name="OnFail"><see cref="InstructBody.StopGroup"/> or <see cref="InstructBody.Next"/>: what a failed item does to the items after it.</param>
/// <param name="Front">True when the group goes to the front of the queue (owner only).</param>
/// <param name="Life">Each item's own life: queued or held past it, it ends <c>expired</c>.</param>
/// <param name="Refusal">The refusal's name; null when read.</param>
/// <param name="Detail">The reason in words, or what was read.</param>
/// <param name="FailedItem">The first item that failed, from 1; null when the body itself failed or nothing did.</param>
/// <param name="After">
/// M7 slice S4: the order id the group waits for (<c>after</c>: a lone order, an instruction or one of its items, until it ends done), or null when none is named. Read here as an id only; whether it exists is live state, which
/// the runner judges.
/// </param>
public sealed record InstructRead(IReadOnlyList<InstructItem> Items, string OnFail, bool Front, TimeSpan Life, string? Refusal, string Detail, int? FailedItem, string? After = null);

/// <summary>
/// The <c>instruct</c> order's body (docs/instructions.md section 3, Envelope): <c>{"iv":1,"items":[...],"on_fail":"stop-group","after":null,"life_s":86400,"position":"end"}</c>. Read strictly and all or none: the first item that
/// fails refuses the whole group with its index, so nothing of a refused group is queued. The reading checks the catalogs only (each row's <see cref="InstructionKind.Bind"/>), never live state, so the MCP runs it before it writes the
/// order and the desk runs it again when it reads one. The envelope carries <c>why</c> and <c>dry_run</c>; the body does not.
/// </summary>
public static class InstructBody
{
    /// <summary>The one body version this build reads (<c>iv</c>).</summary>
    public const int Version = 1;

    /// <summary>The default: a failed item cancels the items after it in its group.</summary>
    public const string StopGroup = "stop-group";

    /// <summary>A failed item leaves the items after it to run.</summary>
    public const string Next = "next";

    private static readonly string[] Fields = ["iv", "items", "on_fail", "after", "life_s", "position"];

    /// <summary>Reads an <c>instruct</c> order's arguments.</summary>
    /// <param name="args">The order's <c>args</c>.</param>
    /// <param name="by">Who wrote it (the envelope's <c>by</c>): only <c>owner</c> may put a group at the front.</param>
    public static InstructRead Read(JsonElement args, string by) => ReadOver(args, by, InstructionKinds.Find);

    /// <summary>
    /// <see cref="Read(JsonElement, string)"/> over the rows <paramref name="find"/> answers (a test's seam: rows other than the registry's).
    /// </summary>
    /// <param name="args">The order's <c>args</c>.</param>
    /// <param name="by">Who wrote it.</param>
    /// <param name="find">The registry's row of a kind's name, or null.</param>
    internal static InstructRead ReadOver(JsonElement args, string by, Func<string, InstructionKind?> find)
    {
        ArgumentNullException.ThrowIfNull(by);
        ArgumentNullException.ThrowIfNull(find);
        if (args.ValueKind != JsonValueKind.Object)
        {
            return Refused("bad-args", "an instruct order's args must be an object");
        }

        if (!args.TryGetProperty("iv", out var iv) || iv.ValueKind != JsonValueKind.Number || !iv.TryGetInt32(out var version) || version != Version)
        {
            return Refused("bad-iv", string.Create(CultureInfo.InvariantCulture, $"this build reads instruction body version {Version} (iv)"));
        }

        foreach (var property in args.EnumerateObject())
        {
            if (!Fields.Contains(property.Name, StringComparer.Ordinal))
            {
                return Refused("bad-args", $"'{property.Name}' is no field of an instruct body; it takes {string.Join(", ", Fields)} (why and dry_run are the envelope's)");
            }
        }

        if (!args.TryGetProperty("items", out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() is < 1 or > InstructionLimits.QueueCap)
        {
            return Refused("bad-items", string.Create(CultureInfo.InvariantCulture, $"items must be an array of 1 to {InstructionLimits.QueueCap} objects"));
        }

        var items = new List<InstructItem>(list.GetArrayLength());
        foreach (var item in list.EnumerateArray())
        {
            var n = items.Count + 1;
            if (item.ValueKind != JsonValueKind.Object)
            {
                return Refused("bad-items", $"item {N(n)} must be an object", n);
            }

            if (!item.TryGetProperty("do", out var doElement) || doElement.ValueKind != JsonValueKind.String || doElement.GetString() is not { Length: > 0 } name)
            {
                return Refused("bad-items", $"item {N(n)} must name its kind in do", n);
            }

            if (find(name) is not { } kind)
            {
                return Refused("unknown-kind:" + Token(name), $"item {N(n)}: '{name}' is no instruction kind (catalog kind=instructions lists them)", n);
            }

            if (!kind.Built)
            {
                return Refused("not-built", $"item {N(n)} ({kind.Name}): TODO({kind.Todo}): {kind.Help} This kind is listed and not built yet; nothing was done", n);
            }

            var bound = kind.Bind(item);
            if (bound.Refusal is { } refusal)
            {
                return Refused(refusal, $"item {N(n)} ({kind.Name}): {bound.Detail}", n);
            }

            if (string.IsNullOrWhiteSpace(bound.Line))
            {
                return Refused("no-line", $"item {N(n)} ({kind.Name}): its row bound no line and named no refusal (a fault in the registry)", n);
            }

            items.Add(new InstructItem(n, kind.Name, bound.Line, item.Clone()));
        }

        // M7 S5 B14 (decision E7): a go needs its group's next item to act in its place, all or none (the catalogs only: the stands' and the sources' places).
        if (Kinds.Go.GroupRefusal(items) is { } alone)
        {
            return Refused(alone.Refusal, alone.Detail, alone.Item);
        }

        var onFail = StopGroup;
        if (Present(args, "on_fail", out var onFailElement))
        {
            onFail = onFailElement.ValueKind == JsonValueKind.String ? onFailElement.GetString()! : string.Empty;
            if (onFail is not (StopGroup or Next))
            {
                return Refused("bad-args", $"on_fail must be {StopGroup} (the default) or {Next}");
            }
        }

        string? after = null;
        if (Present(args, "after", out var afterElement))
        {
            after = afterElement.ValueKind == JsonValueKind.String ? afterElement.GetString() : null;
            if (!SteerOrder.IsId(after))
            {
                return Refused("bad-args", "after must be an order id (1 to 64 letters, digits, '.', '_' or '-', and not a device name): the order, instruction or item the group waits for");
            }
        }

        var front = false;
        if (Present(args, "position", out var position))
        {
            var where = position.ValueKind == JsonValueKind.String ? position.GetString() : null;
            if (where is not ("end" or "front"))
            {
                return Refused("bad-args", "position must be end (the default) or front");
            }

            front = where == "front";
            if (front && by != "owner")
            {
                return Refused("owner-only", $"position front is owner-only (the role); this order is by {by}");
            }
        }

        var life = InstructionLimits.DefaultItemLife;
        if (Present(args, "life_s", out var lifeElement))
        {
            var most = (long)InstructionLimits.MaxItemLife.TotalSeconds;
            if (lifeElement.ValueKind != JsonValueKind.Number || !lifeElement.TryGetInt64(out var seconds) || seconds < 1 || seconds > most)
            {
                return Refused("bad-life", string.Create(CultureInfo.InvariantCulture, $"life_s must be 1 to {most} seconds (TODO(m7-item-life)); absent: {(long)InstructionLimits.DefaultItemLife.TotalSeconds}"));
            }

            life = TimeSpan.FromSeconds(seconds);
        }

        var detail = string.Create(CultureInfo.InvariantCulture, $"{items.Count} item{(items.Count == 1 ? string.Empty : "s")}: {string.Join(" | ", items.Select(i => i.Line))}; on_fail {onFail}; {(front ? "front" : "end")}; life {(long)life.TotalSeconds} s{(after is null ? string.Empty : "; after " + after)}");
        return new InstructRead(items, onFail, front, life, null, detail, null, after);
    }

    private static bool Present(JsonElement args, string name, out JsonElement value) => args.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null;

    private static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    /// <summary>The unknown <c>do</c> as a refusal's token: its letters, digits, <c>_</c> and <c>-</c>, at most 32; <c>?</c> when none is left.</summary>
    private static string Token(string text)
    {
        var kept = string.Concat(text.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-').Take(32));
        return kept.Length == 0 ? "?" : kept;
    }

    private static InstructRead Refused(string refusal, string detail, int? item = null) => new([], StopGroup, false, InstructionLimits.DefaultItemLife, refusal, detail, item);
}

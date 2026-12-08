using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Lifestone.Mcp.Web;

/// <summary>
/// What each piece held while her game still knew it (docs/gear-page.md, "What it remembers"). The game keeps only its newest appraisals
/// (<c>AppraisalCache.Capacity</c>) and lets a carried piece's go while she loots, so a row that comes back unread is filled from the last look
/// at it. Kept in memory for the life of the server.
/// </summary>
internal sealed partial class GearSeen
{
    // The facts of the item itself: they do not change with what she wears or what is cast on her.
    private static readonly string[] Own = ["spells", "spell_ids", "cantrips", "protections_base"];

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Look> _looks = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Remembers every examined row and fills every unread one seen before, in place. A filled row reads as examined and carries <c>seen_utc</c>,
    /// the time of the look it came from.
    /// </summary>
    /// <param name="armour">The armour sheet, or its <c>{missing}</c>.</param>
    /// <param name="stored">The storage list's pieces.</param>
    /// <param name="skills">The skills sheet, or null: a remembered requirement is then left as it was seen.</param>
    /// <param name="now">The time of this read.</param>
    public void Apply(JsonObject? armour, JsonArray? stored, JsonObject? skills, DateTimeOffset now)
    {
        var worn = (armour?["worn"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var wornNow = string.Join(',', worn.Select(p => Text(p["guid"])).OfType<string>().Order(StringComparer.OrdinalIgnoreCase));
        var hers = worn.Concat((armour?["carried"] as JsonArray ?? []).OfType<JsonObject>()).Select(p => (Row: p, Stored: false));
        var away = (stored ?? []).OfType<JsonObject>().Select(p => (Row: p, Stored: true));
        lock (_gate)
        {
            foreach (var (row, isStored) in hers.Concat(away))
            {
                if (Text(row["guid"]) is not { } guid || row["examined"] is not JsonValue flag || !flag.TryGetValue<bool>(out var examined))
                {
                    continue;
                }

                if (examined)
                {
                    // A stored row says less than the sheet's (no requirement, nothing about wearing it), so it never replaces a look.
                    if (!isStored || !_looks.ContainsKey(guid))
                    {
                        _looks[guid] = new Look(now, (JsonObject)row.DeepClone(), wornNow);
                    }
                }
                else if (_looks.TryGetValue(guid, out var look))
                {
                    Fill(row, look, wornNow, skills);
                }
            }
        }
    }

    private static void Fill(JsonObject row, Look look, string wornNow, JsonObject? skills)
    {
        foreach (var key in Own)
        {
            if (look.Row[key] is { } value)
            {
                row[key] = value.DeepClone();
            }
        }

        // Its own armour level only: what Impenetrability makes of it now is not known.
        if (look.Row["al"]?["base"] is { } level)
        {
            row["al"] = new JsonObject { ["base"] = level.DeepClone() };
        }

        row["wearable"] = look.Row["wearable"]?.DeepClone();
        row["activates"] = Activates(look.Row["activates"] as JsonObject, skills);

        // What wearing it would change holds only while she wears what she wore at that look.
        row["if_worn"] = look.Worn == wornNow ? look.Row["if_worn"]?.DeepClone() : null;
        row["examined"] = true;
        row["seen_utc"] = look.At.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }

    // A requirement seen unmet, judged against her skill now. The sheet names the first unmet one only, so once that one is met nothing is
    // claimed (null) until her game looks again.
    private static JsonNode? Activates(JsonObject? seen, JsonObject? skills)
    {
        if (seen is null || Text(seen["why"]) is not { } why || Unmet().Match(why) is not { Success: true } m)
        {
            return seen?.DeepClone();
        }

        var skill = (skills?["skills"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(s => Text(s["name"]) == m.Groups["what"].Value);
        if (skill?["current"] is not JsonValue value || value.GetValueKind() != JsonValueKind.Number)
        {
            return seen.DeepClone();
        }

        var current = double.Parse(value.ToJsonString(), CultureInfo.InvariantCulture);
        if (current >= int.Parse(m.Groups["need"].Value, CultureInfo.InvariantCulture))
        {
            return null;
        }

        var have = m.Groups["have"];
        return new JsonObject { ["ok"] = false, ["why"] = why[..have.Index] + current.ToString(CultureInfo.InvariantCulture) + why[(have.Index + have.Length)..] };
    }

    [GeneratedRegex("^activation: (?<what>[A-Za-z' ]+?) (?<have>[0-9]+) < (?<need>[0-9]+)")]
    private static partial Regex Unmet();

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private sealed record Look(DateTimeOffset At, JsonObject Row, string Worn);
}

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lifestone.Mcp.Stats;

/// <summary>One line of a character's <c>samples.ndjson</c>: her level and total experience at a time.</summary>
/// <param name="At">Its utc.</param>
/// <param name="Level">Her level.</param>
/// <param name="Xp">Her total experience, earned.</param>
public sealed record CareerSample(DateTimeOffset At, long Level, long Xp);

/// <summary>
/// The character's whole-life record worked out (docs/instructions.md section 7, "career"): the game's <c>summary.json</c> and
/// <c>samples.ndjson</c> in one stats folder go in, one JSON answer comes out. Pure but for the file reads; every number names its source,
/// and a field the summary does not hold is null with "not recorded" as its source, never filled.
/// </summary>
public static class Career
{
    /// <summary>The summary's format this reader reads.</summary>
    public const int Version = 1;

    /// <summary>The summary's file in a character's folder.</summary>
    public const string SummaryFile = "summary.json";

    /// <summary>The samples' file in a character's folder.</summary>
    public const string SamplesFile = "samples.ndjson";

    // An earlier checkout's finished record can accompany this one. A reset (new guid),
    // overlapping snapshots and a missing or mismatched XP handoff must never be added.
    internal static JsonObject? JoinPrevious(JsonObject previous, IReadOnlyList<CareerSample> earlier, JsonObject current, IReadOnlyList<CareerSample> later)
    {
        if (earlier.Count == 0 || later.Count == 0 ||
            Utc(previous["updated_utc"]) is not { } ended || Utc(current["since_utc"]) is not { } started ||
            Utc(current["updated_utc"]) is not { } saved || ended >= started ||
            earlier[^1].At > ended || later[0].At < started ||
            earlier[^1].Xp != Long(current["xp_first"]) || earlier[^1].Level != Long(current["level_first"]) ||
            !uint.TryParse(FolderName(Str(current["guid"])), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var guid))
        {
            return null;
        }

        var text = Lifestone.Client.Session.Autopilot.Steer.StatsRecord.JoinSummaries(guid, previous.ToJsonString(), current.ToJsonString(), saved);
        return text is null ? null : JsonNode.Parse(text) as JsonObject;
    }

    /// <summary>
    /// Seconds between two samples past which she was out of the world: no rate is drawn across such a gap. It is the writer's own
    /// rule for its 60 s samples (the shared stats format, "samples.ndjson").
    /// </summary>
    public const double GapSeconds = 300;

    /// <summary>The span of the best hour, in seconds.</summary>
    public const double HourSeconds = 3600;

    /// <summary>Points of the level series by default.</summary>
    public const int DefaultPoints = 300;

    /// <summary>The fewest points a call may ask for: a first and a last.</summary>
    public const int MinPoints = 2;

    /// <summary>The most points a call may ask for.</summary>
    public const int MaxPoints = 2000;

    /// <summary>Samples read at most: 60 s samples for 1000 hours in the world.</summary>
    public const int MaxSamples = 60_000;

    /// <summary>A character's folder under the stats root: the guid as eight upper hex digits.</summary>
    /// <param name="guid">The guid as status.json writes it (<c>0x50000A12</c>).</param>
    /// <returns>The folder's name, or null when the text is not a guid.</returns>
    public static string? FolderName(string? guid)
    {
        if (guid is null)
        {
            return null;
        }

        var hex = guid.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? guid[2..] : guid;
        return uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? value.ToString("X8", CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>Reads the samples file, oldest first; a torn or foreign line is skipped. The newest <see cref="MaxSamples"/> are kept.</summary>
    /// <param name="path">The file.</param>
    public static List<CareerSample> ReadSamples(string path)
    {
        var list = new List<CareerSample>();
        if (!File.Exists(path))
        {
            return list;
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream, new UTF8Encoding(false));
        while (reader.ReadLine() is { } line)
        {
            if (Sample(line) is { } sample)
            {
                list.Add(sample);
            }
        }

        var sorted = list.OrderBy(x => x.At).ToList();
        return sorted.Count > MaxSamples ? sorted[^MaxSamples..] : sorted;
    }

    /// <summary>One samples line; null when it is not a whole sample.</summary>
    /// <param name="line">The line.</param>
    public static CareerSample? Sample(string line)
    {
        try
        {
            if (JsonNode.Parse(line) is JsonObject o && Utc(o["utc"]) is { } at && Long(o["level"]) is { } level && Long(o["xp"]) is { } xp)
            {
                return new CareerSample(at, level, xp);
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    /// <summary>The reader's answer over one summary and its samples.</summary>
    /// <param name="summary">summary.json, of <see cref="Version"/>.</param>
    /// <param name="samples">The samples, oldest first.</param>
    /// <param name="points">The level series' cap, <see cref="MinPoints"/> to <see cref="MaxPoints"/>.</param>
    /// <param name="fallbackName">Her name from status.json, used when the summary names none.</param>
    public static JsonObject Compute(JsonObject summary, IReadOnlyList<CareerSample> samples, int points, string? fallbackName)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThan(points, MinPoints);
        var sources = new JsonObject();
        void Source(string key, bool present, string from, string field) => sources[key] = present ? from : "not recorded: summary.json has no " + field;

        var name = Str(summary["name"]) ?? fallbackName;
        var seconds = Num(summary["seconds_in_world"]);
        double? hours = seconds is { } s ? Math.Round(s / HourSeconds, 2) : null;
        Source("hours_in_world", hours is not null, "summary.json seconds_in_world / 3600: her time in the world, added up by the game", "seconds_in_world");
        Source("since_utc", summary["since_utc"] is not null, "summary.json since_utc: when this build first saw her", "since_utc");
        Source("updated_utc", summary["updated_utc"] is not null, "summary.json updated_utc: the game's last write of the record", "updated_utc");

        var kills = summary["kills"] as JsonObject;
        var killsTotal = Long(kills?["total"]);
        Source("kills", kills is not null, "summary.json kills: the game's count of the server's kill messages, by the creature's name as the message names it (unparsed: a message the game could not read, its raw text as the key)", "kills");

        var deaths = summary["deaths"] as JsonObject;
        Source("deaths", deaths is not null, "summary.json deaths: her deaths, by the killer the game read (unknown when it read none)", "deaths");

        var hits = summary["hits"] as JsonObject;
        var oneHitKills = hits?["one_hit_kills"] as JsonArray;
        var top = TopHits(hits?["top"] as JsonArray, oneHitKills);
        Source("hits", hits is not null, "summary.json hits: her own damage lines from the server (n, crits, damage) and the 10 biggest", "hits");
        sources["top_hits"] = hits?["top"] is null && oneHitKills is null
            ? "not recorded: summary.json has no hits.top or hits.one_hit_kills"
            : "summary.json hits.top (her damage lines, kind hit) and hits.one_hit_kills with a known health (kind one_hit_kill: ACE sends no damage line for a killing blow, SpellProjectile.DamageTarget, so the hit is the creature's health before it), biggest first, 10 rows; ties: the earlier first"
              + (oneHitKills is null ? "; one-hit kills not recorded" : string.Empty);
        sources["one_hit_kills_unknown"] = oneHitKills is null
            ? "not recorded: summary.json has no hits.one_hit_kills"
            : "summary.json hits.one_hit_kills whose health the game did not know exactly: counted, never ranked";

        var spells = SpellRows(summary["casts"]);
        Source("spells", spells is not null, "summary.json casts: sent is each cast she sent, fizzled each fizzle the server told her of; fizzle_pct = fizzled / sent * 100", "casts");

        var xp = Xp(summary, samples, seconds, sources);
        var series = new JsonObject
        {
            ["xp_per_hour"] = HourSeries(samples),
            ["level"] = LevelSeries(samples, points),
        };
        sources["series.xp_per_hour"] = "samples.ndjson: per clock hour (UTC), the XP risen between samples no more than 5 minutes apart in that hour, divided by the hours so sampled";
        sources["series.level"] = string.Create(CultureInfo.InvariantCulture, $"samples.ndjson level: every level change, the first and the last sample, at most {points} points");

        return new JsonObject
        {
            ["character"] = new JsonObject { ["guid"] = summary["guid"]?.DeepClone(), ["name"] = name },
            ["since_utc"] = summary["since_utc"]?.DeepClone(),
            ["updated_utc"] = summary["updated_utc"]?.DeepClone(),
            ["hours_in_world"] = hours,
            ["kills"] = kills is null ? null : new JsonObject { ["total"] = killsTotal, ["by_creature"] = Ranked(kills["by_creature"], n => Long(n is JsonObject o ? o["n"] : null), n => n is JsonObject o && o["unparsed"] is JsonValue u && u.TryGetValue<bool>(out var b) && b) },
            ["deaths"] = deaths is null ? null : new JsonObject { ["n"] = Long(deaths["n"]), ["by"] = Ranked(deaths["by"], Long) },
            ["biggest_hit"] = top.Count > 0 ? top[0].DeepClone() : null,
            ["top_hits"] = hits?["top"] is null && oneHitKills is null ? null : new JsonArray([.. top]),
            ["one_hit_kills_unknown"] = oneHitKills is null ? null : new JsonArray([.. oneHitKills.OfType<JsonObject>()
                .Where(g => Num(g["health"]) is null)
                .Select((g, i) => (Name: Str(g["creature"]), N: Long(g["n"]), Index: i))
                .OrderByDescending(g => g.N ?? -1)
                .ThenBy(g => g.Index)
                .Select(g => (JsonNode)new JsonObject { ["creature"] = g.Name, ["n"] = g.N })]),
            ["hits"] = hits is null ? null : new JsonObject { ["n"] = Long(hits["n"]), ["crits"] = Long(hits["crits"]), ["damage"] = Long(hits["damage"]) },
            ["spells"] = spells,
            ["xp"] = xp,
            ["series"] = series,
            ["sources"] = sources,
        };
    }

    /// <summary>
    /// The largest XP rise over 60 minutes of samples with no gap over <see cref="GapSeconds"/>: each window starts at a sample (XP never
    /// falls, so a window moved to its first sample loses nothing) and counts only when she was in the world for its whole hour.
    /// </summary>
    /// <param name="samples">The samples, oldest first.</param>
    /// <returns>The rise and its first and last sample, or null when no stretch in the world lasts an hour.</returns>
    public static (long Xp, DateTimeOffset From, DateTimeOffset To)? BestHour(IReadOnlyList<CareerSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        (long Xp, DateTimeOffset From, DateTimeOffset To)? best = null;
        foreach (var (start, end) in Stretches(samples))
        {
            var j = start;
            for (var i = start; i <= end; i++)
            {
                if ((samples[end].At - samples[i].At).TotalSeconds < HourSeconds)
                {
                    break; // the stretch ends inside this hour, and every later start's
                }

                j = Math.Max(j, i);
                while (j + 1 <= end && (samples[j + 1].At - samples[i].At).TotalSeconds <= HourSeconds)
                {
                    j++;
                }

                var rise = samples[j].Xp - samples[i].Xp;
                if (best is null || rise > best.Value.Xp)
                {
                    best = (rise, samples[i].At, samples[j].At);
                }
            }
        }

        return best;
    }

    /// <summary>
    /// One point per clock hour (UTC) she was in the world: the XP risen in that hour between samples no more than
    /// <see cref="GapSeconds"/> apart, divided by the hours so sampled. A pair that crosses the hour is split in proportion to its time.
    /// </summary>
    /// <param name="samples">The samples, oldest first.</param>
    public static JsonArray HourSeries(IReadOnlyList<CareerSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var hours = new SortedDictionary<DateTimeOffset, (double Seconds, double Xp)>();
        for (var k = 1; k < samples.Count; k++)
        {
            var (a, b) = (samples[k - 1], samples[k]);
            var span = (b.At - a.At).TotalSeconds;
            if (span <= 0 || span > GapSeconds)
            {
                continue;
            }

            var rate = (b.Xp - a.Xp) / span;
            var from = a.At;
            while (from < b.At)
            {
                var hour = new DateTimeOffset(from.Year, from.Month, from.Day, from.Hour, 0, 0, TimeSpan.Zero);
                var to = hour.AddHours(1) < b.At ? hour.AddHours(1) : b.At;
                var part = (to - from).TotalSeconds;
                hours.TryGetValue(hour, out var sum);
                hours[hour] = (sum.Seconds + part, sum.Xp + (rate * part));
                from = to;
            }
        }

        return new JsonArray([.. hours.Where(h => h.Value.Seconds > 0).Select(h => (JsonNode)new JsonObject
        {
            ["utc"] = UtcText(h.Key),
            ["v"] = Math.Round(h.Value.Xp / (h.Value.Seconds / HourSeconds)),
        })]);
    }

    /// <summary>
    /// Her level at each sample, thinned to at most <paramref name="points"/>: the first and the last sample and every change of level are
    /// kept (the line is a step, so nothing between them is lost); when those alone pass the cap, an even spread of them is.
    /// </summary>
    /// <param name="samples">The samples, oldest first.</param>
    /// <param name="points">The cap, at least <see cref="MinPoints"/>.</param>
    public static JsonArray LevelSeries(IReadOnlyList<CareerSample> samples, int points)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentOutOfRangeException.ThrowIfLessThan(points, MinPoints);
        List<int> keep;
        if (samples.Count <= points)
        {
            keep = [.. Enumerable.Range(0, samples.Count)];
        }
        else
        {
            keep = [];
            for (var i = 0; i < samples.Count; i++)
            {
                if (i == 0 || i == samples.Count - 1 || samples[i].Level != samples[i - 1].Level)
                {
                    keep.Add(i);
                }
            }

            if (keep.Count > points)
            {
                var spread = keep;
                keep = [.. Enumerable.Range(0, points).Select(n => spread[(int)Math.Round(n * (spread.Count - 1) / (double)(points - 1))]).Distinct()];
            }
        }

        return new JsonArray([.. keep.Select(i => (JsonNode)new JsonObject { ["utc"] = UtcText(samples[i].At), ["v"] = samples[i].Level })]);
    }

    // The stretches of samples in the world: index ranges with no gap over GapSeconds between neighbours.
    private static IEnumerable<(int Start, int End)> Stretches(IReadOnlyList<CareerSample> samples)
    {
        var start = 0;
        for (var k = 1; k <= samples.Count; k++)
        {
            if (k == samples.Count || (samples[k].At - samples[k - 1].At).TotalSeconds > GapSeconds)
            {
                if (samples.Count > 0)
                {
                    yield return (start, k - 1);
                }

                start = k;
            }
        }
    }

    private static JsonObject Xp(JsonObject summary, IReadOnlyList<CareerSample> samples, double? seconds, JsonObject sources)
    {
        var first = Long(summary["xp_first"]);
        long? gained = first is { } f && samples.Count > 0 ? samples[^1].Xp - f : null;
        sources["xp.gained"] = gained is not null
            ? "samples.ndjson last xp - summary.json xp_first"
            : first is null ? "not recorded: summary.json has no xp_first" : "not recorded: samples.ndjson holds no sample yet";
        double? perHour = gained is { } g && seconds is { } s && s > 0 ? Math.Round(g / (s / HourSeconds)) : null;
        sources["xp.per_hour_in_world"] = perHour is not null
            ? "xp.gained / (summary.json seconds_in_world / 3600)"
            : "not recorded: needs xp.gained and seconds_in_world over 0";
        var best = BestHour(samples);
        sources["xp.best_hour"] = best is not null
            ? "samples.ndjson: the largest xp rise from a sample to the last one within the next 60 minutes, she in the world the whole hour (no gap over 5 minutes)"
            : "none: no stretch of samples in the world lasts an hour yet";
        return new JsonObject
        {
            ["gained"] = gained,
            ["per_hour_in_world"] = perHour,
            ["best_hour"] = best is { } b ? new JsonObject { ["xp"] = b.Xp, ["from_utc"] = UtcText(b.From), ["to_utc"] = UtcText(b.To) } : null,
        };
    }

    private static JsonArray? SpellRows(JsonNode? casts)
    {
        if (casts is not JsonObject o)
        {
            return null;
        }

        var rows = o.Select(p => (Name: p.Key, Cast: p.Value as JsonObject))
            .Select(p => (p.Name, Id: Long(p.Cast?["id"]), Sent: Long(p.Cast?["sent"]), Fizzled: Long(p.Cast?["fizzled"])))
            .OrderByDescending(p => p.Sent ?? -1)
            .ThenBy(p => p.Name, StringComparer.Ordinal);
        return new JsonArray([.. rows.Select(p => (JsonNode)new JsonObject
        {
            ["name"] = p.Name,
            ["id"] = p.Id,
            ["sent"] = p.Sent,
            ["fizzled"] = p.Fizzled,
            ["fizzle_pct"] = p.Sent is > 0 && p.Fizzled is { } fz ? Math.Round(fz * 100.0 / p.Sent.Value, 1) : null,
        })]);
    }

    // A name-to-count object as rows, biggest first, ties by name; null when the field is not an object. A row the writer marks unparsed
    // (a kill message it could not read, its raw text as the key) carries unparsed: true.
    private static JsonArray? Ranked(JsonNode? node, Func<JsonNode?, long?> count, Func<JsonNode?, bool>? unparsed = null) => node is not JsonObject o
        ? null
        : new JsonArray([.. o.Select(p => (Name: p.Key, N: count(p.Value), Unparsed: unparsed?.Invoke(p.Value) == true))
            .OrderByDescending(p => p.N ?? -1)
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => (JsonNode)(p.Unparsed
                ? new JsonObject { ["name"] = p.Name, ["n"] = p.N, ["unparsed"] = true }
                : new JsonObject { ["name"] = p.Name, ["n"] = p.N }))]);

    /// <summary>
    /// Her 10 biggest hits: the damage lines (<c>kind</c> hit) and the one-hit-kill groups with a known health (<c>kind</c> one_hit_kill, the
    /// health before the blow as the hit), biggest first. Ties: the earlier time first, then a damage line before a group, then the file's order.
    /// </summary>
    /// <param name="lines">summary.json hits.top, or null.</param>
    /// <param name="oneHitKills">summary.json hits.one_hit_kills, or null.</param>
    public static List<JsonObject> TopHits(JsonArray? lines, JsonArray? oneHitKills)
    {
        var rows = new List<(double Amount, DateTimeOffset At, int Kind, int Index, JsonObject Row)>();
        foreach (var (h, i) in (lines ?? []).OfType<JsonObject>().Select((h, i) => (h, i)))
        {
            if (Num(h["amount"]) is { } amount)
            {
                rows.Add((amount, Utc(h["utc"]) ?? DateTimeOffset.MaxValue, 0, i, Hit(h)));
            }
        }

        foreach (var (g, i) in (oneHitKills ?? []).OfType<JsonObject>().Select((g, i) => (g, i)))
        {
            if (Num(g["health"]) is { } health)
            {
                rows.Add((health, Utc(g["last_utc"]) ?? DateTimeOffset.MaxValue, 1, i, new JsonObject
                {
                    ["kind"] = "one_hit_kill",
                    ["amount"] = Long(g["health"]),
                    ["target"] = g["creature"]?.DeepClone(),
                    ["n"] = Long(g["n"]),
                    ["spell"] = g["spell"]?.DeepClone(),
                    ["utc"] = g["last_utc"]?.DeepClone(),
                }));
            }
        }

        return [.. rows.OrderByDescending(r => r.Amount).ThenBy(r => r.At).ThenBy(r => r.Kind).ThenBy(r => r.Index).Take(10).Select(r => r.Row)];
    }

    private static JsonObject Hit(JsonObject h) => new()
    {
        ["kind"] = "hit",
        ["amount"] = Long(h["amount"]),
        ["spell"] = h["spell"]?.DeepClone(),
        ["target"] = h["target"]?.DeepClone(),
        ["crit"] = h["crit"] is JsonValue c && c.TryGetValue<bool>(out var crit) ? crit : null,
        ["utc"] = h["utc"]?.DeepClone(),
    };

    private static string UtcText(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static DateTimeOffset? Utc(JsonNode? node) =>
        Str(node) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at : null;

    private static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static long? Long(JsonNode? node) => node is JsonValue v && v.GetValueKind() == JsonValueKind.Number
        ? v.TryGetValue<long>(out var n) ? n : v.TryGetValue<int>(out var i) ? i : v.TryGetValue<double>(out var d) && d == Math.Floor(d) && Math.Abs(d) < 9e15 ? (long)d : null
        : null;

    // A parsed number converts to any numeric type; a value made in code converts only to its own, so each is tried.
    private static double? Num(JsonNode? node) => node is not JsonValue v || v.GetValueKind() != JsonValueKind.Number ? null
        : v.TryGetValue<double>(out var d) ? d : v.TryGetValue<long>(out var l) ? l : v.TryGetValue<int>(out var i) ? i : null;
}

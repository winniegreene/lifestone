using System.Globalization;
using System.Text.Json.Nodes;

namespace Lifestone.Mcp.Stats;

/// <summary>Which stretch of time the statistics cover.</summary>
/// <param name="Kind">boot (this game process), run (the desk's run tally, else boot), hours or since.</param>
/// <param name="Start">The window's start.</param>
/// <param name="Boot">For boot and run: the boot whose events count; null counts every event after <paramref name="Start"/>.</param>
/// <param name="Note">What the window was resolved from.</param>
public sealed record StatsWindow(string Kind, DateTimeOffset Start, long? Boot, string Note);

/// <summary>One event line, as the desk writes it (docs/autopilot-steer-contract.md, the event stream).</summary>
/// <param name="At">Its at_utc.</param>
/// <param name="Boot">Its boot, or null on an older line.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="Text">Its text.</param>
public sealed record StatsEvent(DateTimeOffset At, long? Boot, string Kind, string Text);

/// <summary>
/// The run's statistics worked out here, so a model reads numbers instead of subtracting timestamps (docs/instructions.md section 7,
/// "stats"). Pure: the events, the status and the clock go in, one JSON answer comes out, and every number names its source.
/// </summary>
public static class RunStats
{
    /// <summary>Seconds of window under which no rate is given: the desk's own floor for its 15-minute rates (SteerHistory.MinRateSeconds).</summary>
    public const double MinRateSeconds = 60;

    private const string CyclePrefix = "autopilot cycle n=";

    // The tally events that are counter rises written "was to is" (SteerEventStream.TickTallies): their rises sum over the window.
    private static readonly string[] RiseKinds = ["death", "retreat", "trip", "reconnect", "spend", "learn"];

    /// <summary>Parses one events.ndjson line; null when it is not an event with a time and a kind.</summary>
    /// <param name="node">The parsed line.</param>
    public static StatsEvent? Event(JsonObject? node)
    {
        if (node is null || Str(node["kind"]) is not { } kind || Str(node["at_utc"]) is not { } at
            || !DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var when))
        {
            return null;
        }

        return new StatsEvent(when, Long(node["boot"]), kind, Str(node["text"]) ?? string.Empty);
    }

    /// <summary>Resolves the window a call asked for against the status.</summary>
    /// <param name="kind">boot, run, hours or since.</param>
    /// <param name="status">The live picture.</param>
    /// <param name="now">This server's clock.</param>
    /// <param name="hours">For hours: how many.</param>
    /// <param name="since">For since: the start.</param>
    /// <returns>The window, or null and a refusal.</returns>
    public static (StatsWindow? Window, string? Refusal) Resolve(string kind, JsonObject status, DateTimeOffset now, double? hours, DateTimeOffset? since)
    {
        var boot = Long(status["boot"]);
        StatsWindow? BootWindow(string note) => boot is { } b ? new StatsWindow("boot", DateTimeOffset.FromUnixTimeMilliseconds(b), b, note) : null;
        switch (kind)
        {
            case "boot":
                return BootWindow("status.boot: this game process's start") is { } w ? (w, null) : (null, "no-boot: status.json carries no boot (an older build)");
            case "run":
                if (Str(F(status, "run_tally", "started_utc")) is { } started && DateTimeOffset.TryParse(started, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var s))
                {
                    return (new StatsWindow("run", s, boot, "status.run_tally.started_utc"), null);
                }

                return BootWindow("status.run_tally is not in this build: the game process's start (status.boot) instead") is { } bw ? (bw with { Kind = "run" }, null) : (null, "no-boot: status.json carries neither run nor boot");
            case "hours":
                return hours is > 0 and <= 24 * 30 ? (new StatsWindow("hours", now.AddHours(-hours.Value), null, string.Create(CultureInfo.InvariantCulture, $"the last {hours.Value:0.##} h, every boot")), null) : (null, "bad-args: hours is above 0 and at most 720");
            case "since":
                return since is { } at && at <= now ? (new StatsWindow("since", at, null, "since_utc, every boot"), null) : (null, "bad-args: since_utc is an ISO-8601 UTC time in the past");
            default:
                return (null, "bad-args: window is boot, run, hours or since");
        }
    }

    /// <summary>Works out the statistics.</summary>
    /// <param name="events">Every event of the file, oldest first.</param>
    /// <param name="status">The live picture.</param>
    /// <param name="window">The window.</param>
    /// <param name="now">This server's clock.</param>
    /// <param name="recent">The desk's recent sheet's <c>change</c> block (15-minute rates), or null.</param>
    /// <param name="recentWindowSeconds">The recent sheet's covered seconds, or null.</param>
    public static JsonObject Compute(IReadOnlyList<StatsEvent> events, JsonObject status, StatsWindow window, DateTimeOffset now, JsonObject? recent, double? recentWindowSeconds)
    {
        var sources = new JsonObject();
        var inWindow = events.Where(e => e.At >= window.Start && e.At <= now && (window.Boot is null || e.Boot is null || e.Boot == window.Boot)).ToList();
        var elapsed = Math.Max(0, (now - window.Start).TotalSeconds);

        // Kills and XP: the closed cycles' own tallies (AutopilotScenario's cycle line). The open cycle is not in them until it ends.
        long kills = 0, xp = 0, cycleSeconds = 0;
        var cycles = 0;
        foreach (var e in inWindow.Where(e => e.Kind == "cycle" && e.Text.StartsWith(CyclePrefix, StringComparison.Ordinal)))
        {
            cycles++;
            kills += Field(e.Text, "kills") ?? 0;
            xp += Field(e.Text, "xp") ?? 0;
            cycleSeconds += Field(e.Text, "s") ?? 0;
        }

        var lastCycle = inWindow.LastOrDefault(e => e.Kind == "cycle" && e.Text.StartsWith(CyclePrefix, StringComparison.Ordinal));
        var cycleNote = "sum of kills= and xp= on the window's cycle events (the open cycle is not counted until it ends" + (lastCycle is null ? ")" : string.Create(CultureInfo.InvariantCulture, $"; the last ended {Ago(now, lastCycle.At):0} s ago)"));
        sources["kills"] = cycleNote;
        sources["xp_gained"] = cycleNote;

        var rises = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var kind in RiseKinds)
        {
            rises[kind] = inWindow.Where(e => e.Kind == kind).Sum(e => Rise(e.Text));
        }

        sources["deaths"] = "rises on the window's death events";

        var run = F(status, "run_tally") as JsonObject;
        var runCounts = run is not null && window.Kind is "boot" or "run" && window.Boot is { } wb && Long(status["boot"]) == wb;
        long? pyreals = null;
        if (runCounts)
        {
            kills = Long(run!["kills"]) ?? kills;
            xp = Long(run["xp_gained"]) ?? xp;
            foreach (var (name, kind) in new[] { ("deaths", "death"), ("retreats", "retreat"), ("trips", "trip"), ("spent_xp", "spend") })
            {
                if (Long(run[name]) is { } n)
                {
                    rises[kind] = n;
                }
            }

            pyreals = Long(status["pyreals"]) is { } p && Long(run["pyreals_start"]) is { } p0 ? p - p0 : null;
            sources["kills"] = "status.run_tally.kills (every kill, the open fight's too)";
            sources["xp_gained"] = "status.xp.total less status.run_tally.xp_start";
            sources["deaths"] = "status.run_tally.deaths";
        }

        // Levels: the level events, each with the time since the one before it anywhere in the file.
        var levelRows = new JsonArray();
        StatsEvent? before = null;
        var levelsGained = 0L;
        foreach (var e in events.Where(e => e.Kind == "level"))
        {
            if (inWindow.Contains(e))
            {
                levelsGained += Rise(e.Text);
                levelRows.Add(new JsonObject
                {
                    ["level"] = To(e.Text),
                    ["at_utc"] = Utc(e.At),
                    ["ago_s"] = Round(Ago(now, e.At)),
                    ["minutes_since_previous_level"] = before is null ? null : Math.Round((e.At - before.At).TotalMinutes, 1),
                });
            }

            before = e;
        }

        sources["levels"] = "the level events (the minutes are from the level event before each, in any window)";

        var hours = elapsed / 3600;
        double? PerHour(double n) => elapsed >= MinRateSeconds ? Math.Round(n / hours, 1) : null;
        var xpPerHour = elapsed >= MinRateSeconds ? xp / hours : (double?)null;
        var recentXpPerHour = Dbl(recent?["xp_per_hour"]);

        var level = Long(status["level"]) is > 0 and var known ? known : (long?)null; // 0 while she is not in the world
        var toNext = Long(F(status, "xp", "to_next"));
        var target = Long(F(status, "goals", "target_level"));
        var toTarget = Long(F(status, "xp", "to_target")) ?? (target is { } t && level is { } l && t == l + 1 ? toNext : null);
        sources["xp_to_target"] = F(status, "xp", "to_target") is not null ? "status.xp.to_target"
            : level is not > 0 ? "her level is not known (status.level is 0 or missing: she is not in the world)"
            : toTarget is null ? "status.xp.to_target is null (no target, at or past it, or not in this build)" : "status.xp.to_next (the target is the next level)";

        var answer = new JsonObject
        {
            ["window"] = new JsonObject
            {
                ["kind"] = window.Kind,
                ["start_utc"] = Utc(window.Start),
                ["from"] = window.Note,
                ["elapsed_s"] = Round(elapsed),
                ["elapsed"] = Span(elapsed),
                ["events"] = inWindow.Count,
            },
            ["counts"] = new JsonObject
            {
                ["kills"] = kills,
                ["xp_gained"] = xp,
                ["xp_gained_text"] = Big(xp),
                ["deaths"] = rises["death"],
                ["retreats"] = rises["retreat"],
                ["trips"] = rises["trip"],
                ["reconnects"] = rises["reconnect"],
                ["spent_xp"] = rises["spend"],
                ["learned"] = rises["learn"],
                ["levels_gained"] = levelsGained,
                ["cycles_ended"] = cycles,
                ["cycle_seconds"] = cycleSeconds,
                ["pyreals_gained"] = pyreals,
                ["covers"] = runCounts ? "every kill and all XP of this game process (status.run_tally)" : "closed cycles only: kills and XP of the open cycle are not in these counts or their rates",
                ["open_cycle_s"] = runCounts ? null : Round(Ago(now, lastCycle?.At is { } lc && lc > window.Start ? lc : window.Start)),
            },
            ["rates_per_hour"] = new JsonObject
            {
                ["kills"] = PerHour(kills),
                ["xp"] = xpPerHour is { } xph ? Math.Round(xph) : null,
                ["xp_text"] = xpPerHour is { } x ? Big((long)x) : null,
                ["deaths"] = PerHour(rises["death"]),
                ["trips"] = PerHour(rises["trip"]),
                ["note"] = elapsed >= MinRateSeconds ? "the window's counts over its elapsed time" : string.Create(CultureInfo.InvariantCulture, $"null: under {MinRateSeconds:0} s of window"),
            },
            ["recent_15m"] = recent is null ? null : new JsonObject
            {
                ["covered_s"] = recentWindowSeconds,
                ["xp_per_hour"] = recent["xp_per_hour"]?.DeepClone(),
                ["kills_per_hour"] = recent["kills_per_hour"]?.DeepClone(),
                ["deaths_per_hour"] = recent["deaths_per_hour"]?.DeepClone(),
                ["xp"] = recent["xp"]?.DeepClone(),
                ["kills"] = recent["kills"]?.DeepClone(),
                ["source"] = "the desk's recent sheet: status samples every 10 s over 15 minutes (kills lag the open fight)",
            },
            ["level"] = new JsonObject
            {
                ["now"] = level,
                ["target"] = target,
                ["xp_to_next"] = toNext,
                ["xp_to_target"] = toTarget,
                ["seconds_at_this_level"] = before is null ? null : Round(Ago(now, before.At)),
                ["at_this_level"] = before is null ? null : Span(Ago(now, before.At)),
                ["eta_next"] = Eta(toNext, xpPerHour, recentXpPerHour, now),
                ["eta_target"] = Eta(toTarget, xpPerHour, recentXpPerHour, now),
                ["history"] = levelRows,
            },
            ["ages_s"] = new JsonObject
            {
                ["status"] = Str(status["at_utc"]) is { } su && DateTimeOffset.TryParse(su, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var sa) ? Round(Ago(now, sa)) : null,
                ["last_event"] = LastAgo(events, now, null),
                ["last_level"] = LastAgo(events, now, "level"),
                ["last_death"] = LastAgo(events, now, "death"),
                ["last_trip"] = LastAgo(events, now, "trip"),
                ["last_cycle_end"] = lastCycle is null ? null : Round(Ago(now, lastCycle.At)),
                ["last_kill"] = Str(F(status, "run_tally", "last_kill_utc")) is { } lk && DateTimeOffset.TryParse(lk, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var lka) ? Round(Ago(now, lka)) : null,
            },
            ["vitals_pct"] = new JsonObject
            {
                ["health"] = Pct(F(status, "vitals", "health")),
                ["stamina"] = Pct(F(status, "vitals", "stamina")),
                ["mana"] = Pct(F(status, "vitals", "mana")),
            },
            ["sources"] = sources,
        };
        sources["eta"] = "xp_to_next or xp_to_target over the window's XP/hour, and over the recent sheet's";
        return answer;
    }

    /// <summary>The digest's one-line form: the boot window, without the recent sheet.</summary>
    /// <param name="stats">An answer of <see cref="Compute"/>.</param>
    public static (string Key, string Value)[] Line(JsonObject stats) =>
    [
        ("elapsed", S(F(stats, "window", "elapsed"))),
        ("kills", S(F(stats, "counts", "kills"))),
        ("kph", S(F(stats, "rates_per_hour", "kills"))),
        ("xp", S(F(stats, "counts", "xp_gained_text"))),
        ("xph", S(F(stats, "rates_per_hour", "xp_text"))),
        ("next_eta_min", S(F(stats, "level", "eta_next", "minutes_at_window_rate"))),
        ("target_eta_min", S(F(stats, "level", "eta_target", "minutes_at_window_rate"))),
        ("deaths", S(F(stats, "counts", "deaths"))),
        ("at_level", S(F(stats, "level", "at_this_level"))),
        ("from", S(F(stats, "sources", "kills")).StartsWith("status.run_tally", StringComparison.Ordinal) ? "run" : "cycles"),
    ];

    private static JsonObject? Eta(long? xpLeft, double? windowRate, double? recentRate, DateTimeOffset now)
    {
        if (xpLeft is not { } left)
        {
            return null;
        }

        double? Minutes(double? rate) => rate is > 0 ? Math.Round(left / rate.Value * 60, 1) : null;
        var w = Minutes(windowRate);
        var r = Minutes(recentRate);
        return new JsonObject
        {
            ["xp_left"] = left,
            ["minutes_at_window_rate"] = w,
            ["utc_at_window_rate"] = w is { } wm ? Utc(now.AddMinutes(wm)) : null,
            ["minutes_at_recent_rate"] = r,
            ["utc_at_recent_rate"] = r is { } rm ? Utc(now.AddMinutes(rm)) : null,
        };
    }

    private static double? LastAgo(IReadOnlyList<StatsEvent> events, DateTimeOffset now, string? kind)
    {
        var last = kind is null ? events.LastOrDefault() : events.LastOrDefault(e => e.Kind == kind);
        return last is null ? null : Round(Ago(now, last.At));
    }

    private static double Ago(DateTimeOffset now, DateTimeOffset at) => Math.Max(0, (now - at).TotalSeconds);

    private static double Round(double seconds) => Math.Round(seconds, 1);

    private static double? Pct(JsonNode? pair) => pair is JsonArray { Count: 2 } a && Dbl(a[0]) is { } cur && Dbl(a[1]) is { } max && max > 0 ? Math.Round(cur / max * 100, 1) : null;

    /// <summary>A key=value field of a tally line, as a whole number; null when absent.</summary>
    /// <param name="text">The line.</param>
    /// <param name="key">The key.</param>
    public static long? Field(string text, string key)
    {
        var at = 0;
        while ((at = text.IndexOf(key + "=", at, StringComparison.Ordinal)) >= 0)
        {
            if (at == 0 || text[at - 1] == ' ')
            {
                var from = at + key.Length + 1;
                var end = from;
                while (end < text.Length && text[end] != ' ')
                {
                    end++;
                }

                return long.TryParse(text.AsSpan(from, end - from), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;
            }

            at++;
        }

        return null;
    }

    // "was to is": the rise, never negative (a tally reset by a rung move is no fall to count).
    private static long Rise(string text)
    {
        var parts = text.Split(" to ", 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 && long.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var a)
            && long.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var b) ? Math.Max(0, b - a) : 0;
    }

    private static long? To(string text)
    {
        var parts = text.Split(" to ", 2, StringSplitOptions.TrimEntries);
        return parts.Length == 2 && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var b) ? b : null;
    }

    /// <summary>A duration as text: 3h12m, 41m, 37s.</summary>
    /// <param name="seconds">The seconds.</param>
    public static string Span(double seconds)
    {
        var s = (long)Math.Round(seconds);
        return s >= 3600 ? string.Create(CultureInfo.InvariantCulture, $"{s / 3600}h{s % 3600 / 60:00}m") : s >= 60 ? string.Create(CultureInfo.InvariantCulture, $"{s / 60}m") : string.Create(CultureInfo.InvariantCulture, $"{s}s");
    }

    /// <summary>A large number as text: 14.2M, 812k, 950.</summary>
    /// <param name="n">The number.</param>
    public static string Big(long n) => Math.Abs(n) switch
    {
        >= 1_000_000_000 => string.Create(CultureInfo.InvariantCulture, $"{n / 1e9:0.##}B"),
        >= 1_000_000 => string.Create(CultureInfo.InvariantCulture, $"{n / 1e6:0.#}M"),
        >= 10_000 => string.Create(CultureInfo.InvariantCulture, $"{n / 1e3:0}k"),
        _ => n.ToString(CultureInfo.InvariantCulture),
    };

    private static string Utc(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static JsonNode? F(JsonNode? node, params ReadOnlySpan<string> path)
    {
        foreach (var key in path)
        {
            node = node is JsonObject o ? o[key] : null;
        }

        return node;
    }

    private static string S(JsonNode? node) => node switch
    {
        null => "null",
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        _ => node.ToJsonString(),
    };

    private static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    // A parsed number answers as a long or a double; a value made in code answers only as its own type (an int, a long or a double).
    private static long? Long(JsonNode? node) => node is not JsonValue v ? null
        : v.TryGetValue<long>(out var n) ? n : v.TryGetValue<int>(out var i) ? i : v.TryGetValue<double>(out var d) && d == Math.Floor(d) ? (long)d : null;

    private static double? Dbl(JsonNode? node) => node is not JsonValue v ? null
        : v.TryGetValue<double>(out var d) ? d : v.TryGetValue<long>(out var n) ? n : v.TryGetValue<int>(out var i) ? i : null;
}

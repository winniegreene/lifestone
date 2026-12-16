using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Mage;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Stats;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// The worked-out tools (docs/instructions.md section 7, "stats" and "storage"): <c>stats</c> does the run's arithmetic so a model reads
/// numbers, and <c>storage</c> lists her villa chests and the pieces Koji holds for her in one view, or what she carries. Both read only.
/// </summary>
public sealed partial class McpTools
{
    /// <summary>Items one storage page holds.</summary>
    public const int StoragePage = 100;

    private static readonly string[] StatsWindows = ["boot", "run", "hours", "since"];
    private static readonly string[] StorageWheres = ["all", "villa", "koji", "carried"];

    private ToolSpec StatsTool() => new(
        "stats",
        "Her run worked out, so you never subtract timestamps or divide: elapsed time; kills, XP gained, deaths, trips, retreats, XP spent and levels gained; the same per hour; the desk's last-15-minute rates; her level, XP to the next and to the target level, and the ETA to each in minutes and as a UTC time; the time at this level and each level-up with the minutes it took; how many seconds ago the last level, death, trip, cycle end, kill and event were; vitals as percentages. sources names where each number comes from. window: boot (default, this game process), run (the desk's run tally when the build has one, else boot), hours (with hours) or since (with since_utc). recent=false skips the 15-minute rates (a probe of the desk, about 1 s).",
        Schema(("window", Enum(StatsWindows), false), ("hours", Integer("For window=hours: how many hours back, 1 to 720."), false), ("since_utc", Text("For window=since: the start, ISO-8601 UTC."), false), ("recent", Boolean("Add the desk's 15-minute rates (default true)."), false)),
        true,
        StatsAnswer);

    private ToolSpec StorageTool() => new(
        "storage",
        string.Create(CultureInfo.InvariantCulture, $"What she has put away, in one list: each villa chest's items as her game last saw that chest open (a probe of the house sheet; a chest not seen says so), and each piece Koji the Enchanter holds for her in his bank (his inventory.json, when the server has --mcp-bot-dir). Each row: where (villa or koji), the chest or Koji's bank number, guid (the id an order names), name, wcid, count, the quest that uses it, pinned (her standing pins), and how many seconds ago it was seen or given. where filters villa, koji or all (both stores); where=carried lists instead what she carries now (a probe of her inventory and equipped sheets), each row with where carried, place (worn, main pack or side pack n), guid, name, wcid, count and pinned: storage_order op=discard drops such a piece where she stands. query is part of a name, case-blind; {StoragePage} rows a page."),
        Schema(("where", Enum(StorageWheres), false), ("query", Text("Part of an item's name, case-blind."), false), ("page", Integer("Page, from 1."), false)),
        true,
        StorageAnswer);

    private async Task<ToolAnswer> StatsAnswer(JsonObject args, CancellationToken cancel)
    {
        if (Picture() is not ({ } status, var offline))
        {
            return ToolAnswer.Refused("desk-stale: no status.json yet (the desk opens 5 s after she is in the world, with --autopilot-steer-dir)");
        }

        var window = Arg(args, "window") ?? "boot";
        DateTimeOffset? since = null;
        if (Arg(args, "since_utc") is { } sinceText)
        {
            if (!TryUtc(sinceText, out var at))
            {
                return ToolAnswer.Refused("bad-time: since_utc must be ISO-8601 UTC, for example 2026-11-24T13:00:00Z");
            }

            since = at;
        }

        if (!TryBool(args, "recent", out var noRecentGiven))
        {
            return ToolAnswer.Refused("bad-args: recent is true or false");
        }

        var wantRecent = args["recent"] is null || noRecentGiven;
        var now = _clock.GetUtcNow();
        var (resolved, refusal) = RunStats.Resolve(window, status, now, IntArg(args, "hours"), since);
        if (resolved is null)
        {
            return ToolAnswer.Refused(refusal!);
        }

        JsonObject? change = null;
        double? covered = null;
        string? recentNote = null;
        if (wantRecent)
        {
            var (recent, why) = await SheetNodeAsync("recent", cancel).ConfigureAwait(false);
            change = recent?["change"] as JsonObject;
            covered = recent?["covered_s"] is JsonValue c && c.TryGetValue<double>(out var cs) ? cs : null;
            recentNote = recent is null ? why : null;
        }

        // Offline, the window ends at her last status: the time the game was not running is not her run's.
        var end = offline is not null && TryUtc(S(status["at_utc"]), out var last) ? last : now;
        var answer = RunStats.Compute(ReadStatsEvents(), status, resolved, end, change, covered);
        answer["offline"] = offline;
        if (recentNote is not null)
        {
            answer["recent_15m"] = new JsonObject { ["unavailable"] = recentNote };
        }

        return new ToolAnswer(CleanTree(answer));
    }

    // Every event of the file, oldest first, within the scan cap (the newest MaxLogScan lines).
    private List<StatsEvent> ReadStatsEvents()
    {
        var (lines, generation) = _events.Scan();
        var list = new List<StatsEvent>();
        foreach (var (_, text) in _events.From(Math.Max(0, lines - MaxLogScan), generation))
        {
            try
            {
                if (RunStats.Event(JsonNode.Parse(text) as JsonObject) is { } e)
                {
                    list.Add(e);
                }
            }
            catch (JsonException)
            {
            }
        }

        return list;
    }

    // The digest's stats line: the boot window from the events and the status alone, no probe.
    private (string Key, string Value)[] StatsFields(JsonObject status)
    {
        var now = OfflineOf(status) is not null && TryUtc(S(status["at_utc"]), out var last) ? last : _clock.GetUtcNow();
        var (window, _) = RunStats.Resolve("boot", status, now, null, null);
        return window is null ? [("window", "null")] : RunStats.Line(RunStats.Compute(ReadStatsEvents(), status, window, now, null, null));
    }

    private async Task<ToolAnswer> StorageAnswer(JsonObject args, CancellationToken cancel)
    {
        var where = Arg(args, "where") ?? "all";
        if (!StorageWheres.Contains(where, StringComparer.Ordinal))
        {
            return ToolAnswer.Refused($"bad-args: where is one of {string.Join(", ", StorageWheres)}");
        }

        var page = IntArg(args, "page") ?? 1;
        if (page < 1)
        {
            return ToolAnswer.Refused("bad-args: page counts from 1");
        }

        var query = Arg(args, "query");
        var (rows, notes) = await StorageRowsAsync(where, cancel).ConfigureAwait(false);
        var matching = query is null ? rows : [.. rows.Where(r => S(r["name"]).Contains(query, StringComparison.OrdinalIgnoreCase))];
        var pages = Math.Max(1, (matching.Count + StoragePage - 1) / StoragePage);
        return new ToolAnswer(CleanTree(new JsonObject
        {
            ["where"] = where,
            ["notes"] = notes,
            ["total"] = rows.Count,
            ["matching"] = matching.Count,
            ["page"] = Math.Min(page, pages),
            ["pages"] = pages,
            ["items"] = new JsonArray([.. matching.Skip((Math.Min(page, pages) - 1) * StoragePage).Take(StoragePage)]),
        }));
    }

    // The storage rows of villa, koji or all, and a note on each store (why it is empty or what was read).
    private async Task<(List<JsonObject> Rows, JsonObject Notes)> StorageRowsAsync(string where, CancellationToken cancel)
    {
        var now = _clock.GetUtcNow();
        var (status, _) = Picture();
        var pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (F(status, "queue", "policy", "pins") is JsonArray pins)
        {
            foreach (var pin in pins)
            {
                if (Str(F(pin, "guid")) is { } g)
                {
                    pinned.Add(g);
                }
            }
        }

        var rows = new List<JsonObject>();
        var notes = new JsonObject();
        if (where == "carried")
        {
            await CarriedRowsAsync(rows, notes, pinned, cancel).ConfigureAwait(false);
            return (rows, notes);
        }

        if (where is "all" or "villa")
        {
            var (house, why) = await SheetNodeAsync("house", cancel).ConfigureAwait(false);
            if (house is null)
            {
                notes["villa"] = why;
            }
            else if (house["chests"] is not JsonArray chests)
            {
                notes["villa"] = "no villa: the house sheet names no owned house this game knows";
            }
            else
            {
                var n = 0;
                var unseen = 0;
                foreach (var chest in chests.OfType<JsonObject>())
                {
                    n++;
                    var seenAgo = AgoOf(Str(chest["last_seen_utc"]), now);
                    if (chest["items"] is not JsonArray items)
                    {
                        unseen++;
                        continue;
                    }

                    foreach (var item in items.OfType<JsonObject>())
                    {
                        rows.Add(WithPiece(item["piece"] as JsonObject, new JsonObject
                        {
                            ["where"] = "villa",
                            ["place"] = string.Create(CultureInfo.InvariantCulture, $"chest {n}"),
                            ["chest"] = chest["guid"]?.DeepClone(),
                            ["guid"] = item["guid"]?.DeepClone(),
                            ["name"] = item["name"]?.DeepClone(),
                            ["wcid"] = item["wcid"]?.DeepClone(),
                            ["count"] = item["count"]?.DeepClone(),
                            ["quest"] = item["quest"]?.DeepClone(),
                            ["pinned"] = Str(item["guid"]) is { } ig && pinned.Contains(ig),
                            ["seen_ago_s"] = seenAgo,
                            ["seen_this_session"] = chest["seen"]?.DeepClone(),
                        }));
                    }
                }

                notes["villa"] = string.Create(CultureInfo.InvariantCulture, $"{n} chests, {unseen} not seen by her game yet (a storage trip opens them)") + (why is null ? string.Empty : "; " + why);
            }
        }

        if (where is "all" or "koji")
        {
            var her = Str(F(status, "character", "guid"));
            if (_bot is null)
            {
                notes["koji"] = "not read: the server was started without --mcp-bot-dir";
            }
            else if (_bot.Inventory() is not { } inventory)
            {
                notes["koji"] = "bot-stale: his desk has written no inventory.json yet";
            }
            else if (her is null)
            {
                notes["koji"] = "her guid is not known yet (no status.json with the character)";
            }
            else
            {
                var mine = BankedFor(inventory, her);
                foreach (var item in mine)
                {
                    rows.Add(WithBotStats(item, new JsonObject
                    {
                        ["where"] = "koji",
                        ["place"] = "Koji's bank #" + S(F(item, "banked", "number")),
                        ["number"] = F(item, "banked", "number")?.DeepClone(),
                        ["guid"] = item["guid"]?.DeepClone(),
                        ["name"] = item["name"]?.DeepClone(),
                        ["wcid"] = item["wcid"]?.DeepClone(),
                        ["count"] = item["stack"]?.DeepClone(),
                        ["pinned"] = Str(item["guid"]) is { } ig && pinned.Contains(ig),
                        ["given_ago_s"] = AgoOf(Str(F(item, "banked", "given_utc")), now),
                    }));
                }

                var age = _bot.Status() is { } bs ? _bot.AgeSeconds(bs) : null;
                notes["koji"] = string.Create(CultureInfo.InvariantCulture, $"{mine.Count} pieces held for her; his picture is {(age is { } a ? Math.Round(a) + " s old" : "of unknown age")}{(age is not { } fresh || fresh > BotFolder.StaleSeconds ? " (stale: his client may be down)" : string.Empty)}");
            }
        }

        return (rows, notes);
    }

    /// <summary>The armour facts the page's cards read, copied onto a villa row from her house sheet's <c>piece</c>: null when her game has not looked at it closely.</summary>
    internal static JsonObject WithPiece(JsonObject? piece, JsonObject row)
    {
        row["examined"] = piece?["examined"]?.DeepClone() ?? false;
        foreach (var key in PieceFacts)
        {
            row[key] = piece?[key]?.DeepClone();
        }

        return row;
    }

    /// <summary>
    /// The same facts for a piece Koji holds, from his inventory: its icon, slot and coverage from what the server described it with, and from his <c>stats</c>
    /// (his own appraisal) the armour level as the base (no spell of hers is on it), the protections under the armour sheet's names, the spells by name and id,
    /// and <c>lore_needed</c>, the Arcane Lore the spells need (PropertyInt 109, ItemDifficulty). Nether is left out, as the armour sheet leaves it out.
    /// </summary>
    internal static JsonObject WithBotStats(JsonObject item, JsonObject row)
    {
        var stats = item["stats"] as JsonObject;
        var examined = item["appraised"] is JsonValue ap && ap.TryGetValue<bool>(out var seen) && seen && stats is not null;
        row["examined"] = examined;
        row["icon"] = item["icon"]?.DeepClone();
        if (Whole(item, "valid_locations") is { } valid && valid != 0)
        {
            row["slot"] = string.Join('|', SteerPicture.SlotsOf(valid));
            row["coverage"] = new JsonArray([.. ArmourSheet.PartsOf(GearCoverage.OfWorn(Whole(item, "priority") ?? 0, valid) & GearCoverage.Body).Select(p => (JsonNode?)JsonValue.Create(p))]);
        }

        row["al"] = examined && stats!["armor_level"] is JsonValue al && al.TryGetValue<double>(out var level) ? new JsonObject { ["base"] = level } : null;
        JsonObject? protections = null;
        if (row["al"] is not null && stats!["protections"] is JsonObject from)
        {
            protections = [];
            foreach (var (bot, sheet) in BotProtectionNames)
            {
                if (from[bot] is JsonValue v && v.TryGetValue<double>(out var mod))
                {
                    protections[sheet] = mod;
                }
            }
        }

        row["protections"] = protections;
        row["lore_needed"] = examined && stats!["arcane_lore"] is JsonValue lore && lore.TryGetValue<double>(out var needed) ? needed : null;
        row["spells"] = examined && stats!["spells"] is JsonArray spells
            ? new JsonArray([.. spells.OfType<JsonObject>().Select(sp => (JsonNode?)JsonValue.Create(Str(sp["name"]) ?? "Spell " + S(sp["id"])))])
            : null;
        row["spell_ids"] = examined && stats!["spells"] is JsonArray known
            ? new JsonArray([.. known.OfType<JsonObject>().Select(sp => sp["id"]?.DeepClone())])
            : null;
        return row;
    }

    // A whole number from 0 an inventory row holds, or null.
    private static uint? Whole(JsonObject item, string key) => item[key] is JsonValue v && v.GetValueKind() == JsonValueKind.Number && uint.TryParse(v.ToJsonString(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static readonly string[] PieceFacts = ["coverage", "slot", "icon", "al", "protections", "spells", "spell_ids"];

    // His items banked for her: the ones his bank holds under her guid.
    private static List<JsonObject> BankedFor(JsonObject inventory, string her) =>
        [.. (inventory["items"] as JsonArray ?? []).OfType<JsonObject>().Where(i => Str(i["kind"]) == "banked" && string.Equals(Str(F(i, "banked", "giver_guid")), her, StringComparison.OrdinalIgnoreCase))];

    // His names (the bot's appraisal) to the armour sheet's (ArmourSheet.DamageTypes).
    private static readonly (string Bot, string Sheet)[] BotProtectionNames =
        [("slashing", "slash"), ("piercing", "pierce"), ("bludgeoning", "bludgeon"), ("fire", "fire"), ("cold", "cold"), ("acid", "acid"), ("lightning", "electric")];

    // What she carries, from her equipped and inventory sheets: each worn piece, then each item of the main pack, then each side pack's items; a piece is listed once.
    private async Task CarriedRowsAsync(List<JsonObject> rows, JsonObject notes, HashSet<string> pinned, CancellationToken cancel)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(JsonNode? item, string place, JsonNode? pack)
        {
            if (item is not JsonObject o || Str(o["guid"]) is not { } guid || !seen.Add(guid))
            {
                return;
            }

            rows.Add(new JsonObject
            {
                ["where"] = "carried",
                ["place"] = place,
                ["pack"] = pack?.DeepClone(),
                ["guid"] = guid,
                ["name"] = o["name"]?.DeepClone(),
                ["wcid"] = o["wcid"]?.DeepClone(),
                ["count"] = (o["stack"] ?? o["stack_size"])?.DeepClone(),
                ["pinned"] = pinned.Contains(guid),
            });
        }

        var (equipped, wornWhy) = await SheetNodeAsync("equipped", cancel).ConfigureAwait(false);
        foreach (var item in equipped?["equipped"] as JsonArray ?? [])
        {
            Add(item, "worn", null);
        }

        var (inventory, packWhy) = await SheetNodeAsync("inventory", cancel).ConfigureAwait(false);
        foreach (var item in inventory?["pack"] as JsonArray ?? [])
        {
            Add(item, "main pack", null);
        }

        var n = 0;
        foreach (var side in (inventory?["side_packs"] as JsonArray ?? []).OfType<JsonObject>())
        {
            n++;
            foreach (var item in side["items"] as JsonArray ?? [])
            {
                Add(item, string.Create(CultureInfo.InvariantCulture, $"side pack {n}"), side["guid"]);
            }
        }

        var complete = inventory?["lists_complete"]?.GetValue<bool>() == true;
        notes["carried"] = string.Create(CultureInfo.InvariantCulture, $"{rows.Count} pieces: {rows.Count(r => S(r["place"]) == "worn")} worn, {n} side packs")
            + (equipped is null ? "; equipped not read: " + wornWhy : wornWhy is null ? string.Empty : "; equipped: " + wornWhy)
            + (inventory is null ? "; inventory not read: " + packWhy : (packWhy is null ? string.Empty : "; inventory: " + packWhy) + (complete ? string.Empty : "; her pack lists are not complete yet"));
    }

    private static double? AgoOf(string? utc, DateTimeOffset now) =>
        utc is not null && TryUtc(utc, out var at) ? Math.Round(Math.Max(0, (now - at).TotalSeconds)) : null;

    // A sheet read whole as JSON, through the same gate as the sheet tool (one call a section at a time): the node, or null and why.
    private async Task<(JsonObject? Node, string? Why)> SheetNodeAsync(string section, CancellationToken cancel)
    {
        if (OfflineOf(_run.Status()) is { } offline)
        {
            if (section == "recent" || _run.SheetText(section) is not { } saved)
            {
                return (null, "offline: " + S(offline["note"]) + (section == "recent" ? string.Empty : "; no saved copy of the " + section + " sheet"));
            }

            try
            {
                var written = _run.SheetWrittenUtc(section);
                return (JsonNode.Parse(saved) as JsonObject, "offline: her saved copy, written " + (written is { } w ? Lifestone.Mcp.Stats.RunStats.Span((_clock.GetUtcNow() - w).TotalSeconds) + " ago" : "at an unknown time"));
            }
            catch (JsonException)
            {
                return (null, "torn-sheet: the saved copy was not whole JSON");
            }
        }

        var gate = _sheetGates[section];
        await gate.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            var (report, refusal) = await _run.ProbeAsync(SteerKinds.Sheet, new JsonObject { ["section"] = section }, "the model asked for " + section + " (worked out here)", _by, SheetWait, cancel).ConfigureAwait(false);
            if (report is not null && S(report["state"]) != "done")
            {
                return (null, $"{S(report["state"])}:{S(report["name"])}: {S(report["detail"])}");
            }

            if (refusal is not null)
            {
                return (null, refusal);
            }

            var text = _run.SheetText(section);
            try
            {
                return text is null ? (null, "no-sheet: the desk wrote no sheet") : (JsonNode.Parse(text) as JsonObject, null);
            }
            catch (JsonException)
            {
                return (null, "torn-sheet: the sheet was not whole JSON");
            }
        }
        finally
        {
            gate.Release();
        }
    }
}

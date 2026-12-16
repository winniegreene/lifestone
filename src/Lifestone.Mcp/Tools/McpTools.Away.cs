using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// <c>sheet section=away</c>: what each piece Koji holds for her would be on her (docs/gear-page.md, "Koji's pieces"). Her game holds none of them, so the
/// order carries his record of each, and her game judges it as it judges a piece she carries.
/// </summary>
public sealed partial class McpTools
{
    /// <summary>The most characters of pieces one order carries: under the desk's order limit (<c>SteerSpool.MaxOrderBytes</c>, 64 KiB) with room for the rest of the order.</summary>
    internal const int AwayOrderChars = 48 * 1024;

    private async Task<ToolAnswer> AwaySheetAsync(JsonObject args, bool whole, CancellationToken cancel)
    {
        const string section = SteerPicture.AwaySection;
        if (_bot is null)
        {
            return ToolAnswer.Refused("no-bot: the server was started without --mcp-bot-dir, so it knows no piece held for her");
        }

        if (_bot.Inventory() is not { } inventory)
        {
            return ToolAnswer.Refused("bot-stale: his desk has written no inventory.json yet");
        }

        var (status, _) = Picture();
        if (Str(F(status, "character", "guid")) is not { } her)
        {
            return ToolAnswer.Refused("desk-stale: her guid is not known yet (no status.json with the character)");
        }

        var batches = AwayBatches(BankedFor(inventory, her));
        var judged = new JsonArray();
        if (batches.Count > 0)
        {
            if (OfflineOf(_run.Status()) is { } offline)
            {
                return ToolAnswer.Refused($"offline: {S(offline["note"])}; the pieces held for her cannot be judged while her game is not running");
            }

            // One call at a time, as for every section: the desk writes sheets/away.json for each order.
            var gate = _sheetGates[section];
            await gate.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                foreach (var batch in batches)
                {
                    var probe = new JsonObject { ["section"] = section, [SteerPicture.AwayPiecesArg] = batch };
                    var (report, refusal) = await _run.ProbeAsync(SteerKinds.Sheet, probe, "the model asked for the " + section + " sheet", _by, SheetWait, cancel).ConfigureAwait(false);
                    if (report is not null && S(report["state"]) != "done")
                    {
                        return ToolAnswer.Refused($"{S(report["state"])}:{S(report["name"])}: {_redact.Clean(S(report["detail"]))}");
                    }

                    // A timed-out order leaves an earlier one's sheet on file, which is not this batch's.
                    if (refusal is not null || _run.SheetText(section) is not { } text || CleanSheet(text).Node is not JsonObject sheet || sheet["pieces"] is not JsonArray pieces)
                    {
                        return ToolAnswer.Refused(refusal ?? "no-sheet: the desk wrote no sheet");
                    }

                    foreach (var piece in pieces)
                    {
                        judged.Add(piece?.DeepClone());
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        }

        return SheetAnswer(section, new JsonObject { ["v"] = SteerOrder.Version, ["section"] = section, ["pieces"] = judged }.ToJsonString(), args, null, null, whole);
    }

    /// <summary>The order lists for <paramref name="items"/> of his inventory, each under <see cref="AwayOrderChars"/>.</summary>
    /// <param name="items">His items banked for her.</param>
    internal static List<JsonArray> AwayBatches(IEnumerable<JsonObject> items)
    {
        var batches = new List<JsonArray>();
        var size = 0;
        foreach (var item in items)
        {
            var piece = AwayPiece(item);
            var length = piece.ToJsonString().Length + 1;
            if (batches.Count == 0 || size + length > AwayOrderChars)
            {
                batches.Add([]);
                size = 0;
            }

            batches[^1].Add(piece);
            size += length;
        }

        return batches;
    }

    // One item as the order carries it: what places it, and the tables of his appraisal that her judgement reads. The texts are left out to keep the order small.
    private static JsonObject AwayPiece(JsonObject item)
    {
        var piece = new JsonObject();
        foreach (var key in new[] { "guid", "name", "item_type", "valid_locations", "priority" })
        {
            piece[key] = item[key]?.DeepClone();
        }

        if (item["appraised"] is JsonValue seen && seen.TryGetValue<bool>(out var appraised) && appraised && item["stats"] is JsonObject stats && stats["raw"] is JsonObject raw)
        {
            var tables = new JsonObject();
            foreach (var key in new[] { "ints", "bools", "floats", "spell_book" })
            {
                tables[key] = raw[key]?.DeepClone();
            }

            piece["stats"] = new JsonObject { ["success"] = stats["success"]?.DeepClone(), ["protections"] = stats["protections"]?.DeepClone(), ["raw"] = tables };
        }

        return piece;
    }
}

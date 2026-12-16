using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Grounds;

/// <summary>
/// The reply to "send her to this place": the route, her odds at levels 60, 80 and 100, what is not proved yet and what is not known yet, and the order's tries. It reads the files of one generated ground and sends nothing
/// (docs/session.md section 217.9). A route fails only when she cannot get through it, so the odds are lines in the reply and never a reason to refuse it.
/// </summary>
public static class RouteReply
{
    /// <summary>The texts of one generated ground's files; the client library reads no file itself.</summary>
    /// <param name="Key">The ground's key.</param>
    /// <param name="Profile">The profile's text.</param>
    /// <param name="Travel">The travel overlay's text, or null.</param>
    /// <param name="Proof">The proof's text, or null.</param>
    /// <param name="Odds">The odds file's text (<c>AutoGroundOdds</c>), or null.</param>
    public sealed record GroundTexts(string Key, string Profile, string? Travel, string? Proof, string? Odds);

    /// <summary>The line the odds file and the reply say for a way out no judge rates.</summary>
    public const string WayOutNotKnown = "not known yet: TODO(route-exit-odds): no judge rates the walk from the spot to the exit portal or to a place she can recall from, so the way out has no figure";

    /// <summary>Composes the reply for one ground.</summary>
    /// <param name="ground">The ground's files.</param>
    /// <param name="tries">The order's tries when it passes none (<see cref="HuntLease.DefaultTries"/>).</param>
    public static JsonObject Compose(GroundTexts ground, int tries = HuntLease.DefaultTries)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var profile = Parse(ground.Profile) ?? throw new FormatException($"the profile of '{ground.Key}' does not read as a JSON object");
        var travel = Parse(ground.Travel);
        var proof = Parse(ground.Proof);
        var odds = Parse(ground.Odds);

        var cannot = new JsonArray();   // she cannot get through it: the reason the place stays out
        var notProved = new JsonArray();
        var notKnown = new JsonArray();
        var needs = new JsonArray();

        // A refusal that is not a walk proof's names a fact the generator could not get past; a walk proof's is "not proved yet".
        foreach (var refusal in Strings(proof?["refusals"]))
        {
            if (refusal.StartsWith("TODO(auto-ground-body-run)", StringComparison.Ordinal) || refusal.StartsWith("TODO(auto-ground-way-in-walk)", StringComparison.Ordinal))
            {
                notProved.Add(refusal);
            }
            else
            {
                cannot.Add(refusal);
            }
        }

        if (proof is null)
        {
            notProved.Add("the ground has no proof file: no walk of it was run");
        }

        try
        {
            if (GroundSwitches.Defaults.Refusal(GroundCatalog.Parse(ground.Key + ".json", ground.Profile)) is { } switchOff)
            {
                needs.Add(switchOff);
            }
        }
        catch (GroundProfileException e)
        {
            cannot.Add($"the profile does not load: {e.Message}");
        }

        var reply = new JsonObject
        {
            ["ground"] = ground.Key,
            ["name"] = profile["name"]?.DeepClone(),
            ["gets_through"] = cannot.Count == 0,
            ["cannot_get_through"] = cannot,
            ["levels"] = LevelsOf(profile),
            ["route"] = RouteOf(ground.Key, travel),
            ["odds"] = OddsOf(odds, notKnown),
            ["not_proved_yet"] = notProved,
            ["not_known_yet"] = notKnown,
            ["needs_a_switch_that_is_off"] = needs,
            ["tries"] = string.Create(CultureInfo.InvariantCulture, $"Tries {tries}: a death uses one of the order's tries and {(tries == 1 ? "ends this order; add tries N (1 to 10) to go on after a death" : "the order sends her back while tries are left")}."),
            ["go"] = $"Say go and the hunt order is sent: hunt {ground.Key} until <minutes | kills | level | item> <n> [tries <n>]. Nothing has been sent.",
        };
        reply["text"] = Render(reply);
        return reply;
    }

    private static JsonObject? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IEnumerable<string> Strings(JsonNode? array) => array is JsonArray a ? a.Select(n => n?.GetValue<string>()).OfType<string>() : [];

    private static string LevelsOf(JsonObject profile)
    {
        var entry = profile["entry"] as JsonObject;
        var band = profile["level_band"] as JsonObject;
        var (min, max) = (entry?["min_level"]?.ToString(), entry?["max_level"]?.ToString());
        return string.Create(CultureInfo.InvariantCulture, $"the entry portal admits levels {min ?? "-"} to {max ?? "-"}; the ground's creatures are levels {band?["min"] ?? "-"} to {band?["max"] ?? "-"}");
    }

    private static JsonObject RouteOf(string key, JsonObject? travel)
    {
        var steps = new JsonArray();
        var route = ((travel?["grounds"] as JsonObject)?[key]?["routes"] as JsonArray)?.FirstOrDefault() as JsonObject;
        if (route is null)
        {
            return new JsonObject { ["steps"] = steps, ["note"] = "the ground has no travel overlay: its way in is not written" };
        }

        var overlay = (travel!["edges"] as JsonArray)?.OfType<JsonObject>().ToDictionary(e => e["key"]!.GetValue<string>(), e => e["name"]!.GetValue<string>(), StringComparer.Ordinal) ?? [];
        var known = TravelRoutes.Default.Edges.ToDictionary(e => e.Key, e => e.Name, StringComparer.Ordinal);
        var n = 0;
        foreach (var step in (route["steps"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            var edge = step["edge"]!.GetValue<string>();
            var name = overlay.TryGetValue(edge, out var o) ? o : known.TryGetValue(edge, out var k) ? k : edge;
            steps.Add(string.Create(CultureInfo.InvariantCulture, $"{++n}. walk {step["walk_m"]?.GetValue<double>() ?? 0:0.#} m, then take '{name}'"));
        }

        if (route["run"] is JsonObject run)
        {
            steps.Add(string.Create(CultureInfo.InvariantCulture, $"{++n}. walk {run["metres"]?.GetValue<double>() ?? 0:0.#} m to '{run["to"]?["name"]}' and take it: that is the dungeon's entry"));
        }

        return new JsonObject { ["from"] = route["start"]?.DeepClone(), ["steps"] = steps, ["note"] = route["note"]?.DeepClone() };
    }

    private static JsonObject OddsOf(JsonObject? odds, JsonArray notKnown)
    {
        if (odds is null)
        {
            notKnown.Add(new JsonObject
            {
                ["what"] = "her odds at levels 60, 80 and 100: this ground has no odds file (it was generated before the file existed)",
                ["command"] = "pwsh -File tools\\grounds-ready.ps1 -Her <her> -Rebuild -Odds -Only <ground key>",
            });
            return new JsonObject { ["levels"] = new JsonObject(), ["way_out"] = WayOutNotKnown };
        }

        var levels = new JsonObject();
        foreach (var (level, node) in odds["levels"] as JsonObject ?? [])
        {
            if (node is JsonObject l && l["not_known"] is { } why)
            {
                notKnown.Add(new JsonObject { ["what"] = $"her odds at level {level}: {why}", ["command"] = l["command"]?.DeepClone() });
            }

            levels[level] = node?.DeepClone();
        }

        if (odds["way_out"] is { } wayOut)
        {
            notKnown.Add(new JsonObject { ["what"] = $"her odds on the way out: {wayOut}" });
        }

        return new JsonObject { ["meaning"] = odds["meaning"]?.DeepClone(), ["levels"] = levels, ["as_generated"] = odds["as_generated"]?.DeepClone(), ["way_out"] = odds["way_out"]?.DeepClone() };
    }

    /// <summary>The reply in plain lines, for a reader that wants no JSON.</summary>
    /// <param name="reply">A reply made by <see cref="Compose"/>.</param>
    public static string Render(JsonObject reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Route to {reply["name"]} ({reply["ground"]}): {reply["levels"]}");
        if (reply["cannot_get_through"] is JsonArray { Count: > 0 } cannot)
        {
            text.AppendLine("She cannot get through it, so it is out of the folder:");
            foreach (var c in cannot)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"  - {c}");
            }
        }

        foreach (var step in (reply["route"]?["steps"] as JsonArray) ?? [])
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {step}");
        }

        if (reply["route"]?["note"] is { } note)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  ({note})");
        }

        var odds = reply["odds"] as JsonObject;
        if (odds?["meaning"] is { } meaning)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Her odds of dying (shown, never a gate): {meaning}");
        }

        foreach (var (level, node) in odds?["levels"] as JsonObject ?? [])
        {
            if (node is not JsonObject l || l["not_known"] is not null)
            {
                continue;
            }

            text.AppendLine(CultureInfo.InvariantCulture, $"  Level {level}, on {l["sheet"]?["run"]} (sheet level {l["sheet"]?["sheet_level"]}, run of {l["sheet"]?["finished_utc"]?.ToString()[..Math.Min(10, l["sheet"]?["finished_utc"]?.ToString().Length ?? 0)]}):");
            var walks = (l["way_in"] as JsonArray)?.OfType<JsonObject>().ToArray() ?? [];
            foreach (var w in walks.Where(w => w["danger"]?.GetValue<bool>() == true))
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"    way in, {w["walk"]}: {w["line"]}");
            }

            text.AppendLine(CultureInfo.InvariantCulture, $"    way in: {walks.Count(w => w["danger"]?.GetValue<bool>() != true)} of {walks.Length} walk(s) meet nothing she is judged to lose to");
            text.AppendLine(CultureInfo.InvariantCulture, $"    spot: hold spot {l["spot"]?["hold_spot"]}; {l["spot"]?["tour_cells_cut"]} of {l["spot"]?["tour_cells"]} tour cell(s) are cut for packs she is not judged to survive");
        }

        foreach (var item in (reply["not_proved_yet"] as JsonArray) ?? [])
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Not proved yet: {item}");
        }

        foreach (var item in (reply["not_known_yet"] as JsonArray)?.OfType<JsonObject>() ?? [])
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Not known yet: {item["what"]}{(item["command"] is { } command ? $". The command that answers it: {command}" : string.Empty)}");
        }

        foreach (var item in (reply["needs_a_switch_that_is_off"] as JsonArray) ?? [])
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Needs a switch that is off: {item}");
        }

        text.AppendLine(reply["tries"]!.ToString());
        text.AppendLine(reply["go"]!.ToString());
        return text.ToString();
    }
}

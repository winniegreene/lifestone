using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lifestone.Mcp.Web;

/// <summary>
/// What a piece in Koji's bank needs before its spells work for her (docs/gear-page.md, "Koji's pieces"): the Arcane Lore his appraisal names, judged
/// against her skill now and written as the sheet writes it for a piece she carries, <c>activates</c>.
/// </summary>
internal static class GearKoji
{
    private const string Skill = "Arcane Lore";

    /// <summary>
    /// Sets <c>activates</c> on each of Koji's pieces that names a <c>lore_needed</c>: <c>{ok:false, why}</c> while her Arcane Lore is short of it, else
    /// null, so nothing is claimed beyond it. Without her skills sheet the rows are left as they are.
    /// </summary>
    /// <param name="stored">The storage list's pieces.</param>
    /// <param name="skills">Her skills sheet, or null.</param>
    public static void Judge(JsonArray? stored, JsonObject? skills)
    {
        var current = (skills?["skills"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(s => Text(s["name"]) == Skill)?["current"];
        if (current is not JsonValue have || have.GetValueKind() != JsonValueKind.Number)
        {
            return;
        }

        var lore = (int)double.Parse(have.ToJsonString(), CultureInfo.InvariantCulture);
        foreach (var row in (stored ?? []).OfType<JsonObject>())
        {
            if (Text(row["where"]) != "koji" || row["lore_needed"] is not JsonValue need || need.GetValueKind() != JsonValueKind.Number)
            {
                continue;
            }

            var wanted = (int)double.Parse(need.ToJsonString(), CultureInfo.InvariantCulture);
            row["activates"] = lore < wanted
                ? new JsonObject { ["ok"] = false, ["why"] = string.Create(CultureInfo.InvariantCulture, $"activation: {Skill} {lore} < {wanted}") }
                : null;
        }
    }

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}

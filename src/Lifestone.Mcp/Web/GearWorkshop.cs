using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Mcp.Web;

/// <summary>For older games, report physical bags only. A bag cannot tell us the number of items salvaged or whether Wren is paired.</summary>
internal static class GearWorkshop
{
    private static readonly Dictionary<uint, string> Materials = SalvageMaterials.All.ToDictionary(m => m.BagWcid, m => m.Name);

    internal static JsonObject FromBags(JsonObject? inventory, JsonObject storage)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bags = new List<(string Name, int Units, bool Stored)>();
        var complete = inventory?["lists_complete"] is JsonValue flag && flag.TryGetValue<bool>(out var known) && known && inventory["pack"] is JsonArray;
        if (complete)
        {
            Read(inventory!["pack"], false);
            foreach (var side in (inventory["side_packs"] as JsonArray ?? []).OfType<JsonObject>())
                Read(side["items"], false);
        }

        Read(storage["items"], true);
        var rows = new JsonArray();
        foreach (var group in bags.GroupBy(b => b.Name).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            rows.Add(new JsonObject
            {
                ["name"] = group.Key,
                ["held"] = complete ? group.Count(b => !b.Stored && b.Units == SalvageMaterials.BagUnits) : null,
                ["partial"] = complete ? group.Where(b => !b.Stored && b.Units < SalvageMaterials.BagUnits).Sum(b => b.Units) : null,
                ["stored"] = storage["missing"] is null ? group.Count(b => b.Stored && b.Units == SalvageMaterials.BagUnits) : null,
            });
        }
        return new JsonObject { ["inventory_only"] = true, ["materials"] = rows };

        void Read(JsonNode? items, bool stored)
        {
            foreach (var item in (items as JsonArray ?? []).OfType<JsonObject>())
            {
                if (!uint.TryParse(item["wcid"]?.ToString(), CultureInfo.InvariantCulture, out var wcid) ||
                    !Materials.TryGetValue(wcid, out var material) || item["guid"]?.ToString() is not { Length: > 0 } guid ||
                    item["name"]?.ToString() is not { } name)
                    continue;
                var start = name.LastIndexOf('(');
                if (start < 0 || !name.EndsWith(')') || !int.TryParse(name.AsSpan(start + 1, name.Length - start - 2), NumberStyles.None,
                        CultureInfo.InvariantCulture, out var units) || units is <= 0 or > SalvageMaterials.BagUnits || !seen.Add(guid))
                    continue;
                bags.Add((material, units, stored));
            }
        }
    }
}

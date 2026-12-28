using System.Text.Json;
using System.Text.Json.Nodes;

namespace Lifestone.Client.Session.Travel;

/// <summary>
/// A quest's own places and portals (its file's <c>travel</c>, docs/session.md section 217.8), merged into the travel file's text for the roles that are given the quest (<see cref="TravelRoutes.For"/>).
/// </summary>
internal static class QuestPlaces
{
    /// <summary>
    /// Merges <paramref name="overlayJson"/> into <paramref name="travelJson"/>. A place of the quest whose first landblock belongs to a place already there is that place (the first that lists it, as <see cref="TravelRoutes.PlaceAt"/>
    /// answers): it gains the landblocks it lacks and keeps its key and name. A portal already there (the same guid) is not added again.
    /// </summary>
    /// <param name="travelJson">The travel file's text, with whatever was merged into it before.</param>
    /// <param name="quest">The quest's key, for the messages.</param>
    /// <param name="overlayJson">The quest's places and portals.</param>
    /// <exception cref="TravelRoutesException">The overlay holds something else than places and portals.</exception>
    public static string Merge(string travelJson, string quest, string overlayJson)
    {
        var root = JsonNode.Parse(travelJson)!.AsObject();
        var overlay = JsonNode.Parse(overlayJson)!.AsObject();
        if (overlay.Select(p => p.Key).FirstOrDefault(k => k is not ("places" or "edges")) is { } unknown)
        {
            throw new TravelRoutesException(quest, "$.travel." + unknown, "is no field of a quest's travel (places, edges)");
        }

        var places = root["places"]!.AsArray();
        var edges = root["edges"]!.AsArray();
        var called = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var place in overlay["places"]?.AsArray() ?? [])
        {
            var key = Text(place, "key");
            var blocks = Blocks(place!);
            if (places.FirstOrDefault(p => Blocks(p!).Contains(blocks[0], StringComparer.OrdinalIgnoreCase)) is not { } there)
            {
                places.Add(place!.DeepClone());
                called[key] = key;
                continue;
            }

            called[key] = Text(there, "key");
            foreach (var block in blocks.Except(Blocks(there), StringComparer.OrdinalIgnoreCase))
            {
                there["landblocks"]!.AsArray().Add(block);
            }
        }

        var portals = edges.Select(e => e!["guid"]?.GetValue<string>()).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var edge in overlay["edges"]?.AsArray() ?? [])
        {
            if (edge!["guid"]?.GetValue<string>() is { } guid && !portals.Add(guid))
            {
                continue;
            }

            var added = edge.DeepClone();
            foreach (var end in new[] { "from", "to" })
            {
                added[end] = called.GetValueOrDefault(Text(edge, end), Text(edge, end));
            }

            edges.Add(added);
        }

        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    private static string Text(JsonNode? node, string field) => node![field]!.GetValue<string>();

    private static List<string> Blocks(JsonNode place) => [.. place["landblocks"]!.AsArray().Select(b => b!.GetValue<string>())];
}

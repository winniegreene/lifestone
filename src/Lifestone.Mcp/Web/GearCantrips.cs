using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;

namespace Lifestone.Mcp.Web;

/// <summary>
/// Every cantrip she holds, sorted by what it boosts, for the page's first table (docs/gear-page.md, "What it shows"): which are on her, which
/// she could put on, and what stands in the way. Read from the sheets of one state only.
/// </summary>
internal static partial class GearCantrips
{
    /// <summary>The states a held cantrip can be in, in the order the page lists equal tiers.</summary>
    private static readonly string[] States = ["on", "ready", "stored", "blocked", "off", "unwearable", "covered", "worn"];

    private static readonly Lazy<Dictionary<string, CantripStatMod>> ByName = new(() =>
        AceCantripStatMods.ById.Values.OrderBy(r => r.Id).GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// <c>{judged, unread, families:[{family, boosts, class, tier, on, holds:[...]}]}</c>. <c>judged</c> says what told whether a worn cantrip works:
    /// <c>registry</c> (the armour sheet's <c>cantrips_in_effect</c>), <c>buffs</c> (an older game's buffs sheet) or null. <c>unread</c> counts the pieces
    /// not inspected, whose spells are not known. The families come in the page's order: Major and up first, and in each, those she can better now.
    /// </summary>
    /// <param name="armour">The armour sheet, or its <c>{missing}</c>.</param>
    /// <param name="stored">The storage list's pieces.</param>
    /// <param name="buffs">The buffs sheet, or null.</param>
    /// <param name="skills">The skills sheet, or null.</param>
    public static JsonObject Of(JsonObject? armour, JsonArray? stored, JsonObject? buffs, JsonObject? skills)
    {
        var registry = armour?["cantrips_in_effect"] as JsonArray;
        HashSet<uint>? active = registry is null && buffs?["buffs"] is JsonArray list
            ? [.. list.OfType<JsonObject>().Select(b => Number(b["spell"])).OfType<double>().Select(n => (uint)n)]
            : null;
        var worn = Pieces(armour?["worn"] as JsonArray);
        var carried = Pieces(armour?["carried"] as JsonArray);
        var away = Pieces(stored);
        var holds = new List<Hold>();

        foreach (var piece in worn)
        {
            foreach (var spell in Cantrips(piece))
            {
                holds.Add(new Hold(spell, piece, "worn", WornState(spell, piece, registry, active)));
            }
        }

        // One of a family counts: where the older game's buffs name two, the higher tier is the one on her.
        if (registry is null)
        {
            foreach (var family in holds.Where(h => h.State == "on").GroupBy(h => h.Spell.Family, StringComparer.OrdinalIgnoreCase))
            {
                foreach (var covered in family.OrderByDescending(h => h.Spell.Tier).Skip(1))
                {
                    covered.State = "covered";
                }
            }
        }

        foreach (var piece in carried)
        {
            var wearable = piece["wearable"] as JsonObject;
            var activates = piece["activates"] as JsonObject;
            var (state, why) = Flag(wearable?["ok"]) == false ? ("unwearable", Text(wearable?["why"]))
                : Flag(activates?["ok"]) == false ? ("blocked", Text(activates?["why"]))
                : ("ready", null);
            foreach (var spell in Cantrips(piece))
            {
                holds.Add(new Hold(spell, piece, Text(piece["where"]) ?? "main", state) { Why = why });
            }
        }

        foreach (var piece in away)
        {
            foreach (var spell in Cantrips(piece))
            {
                holds.Add(new Hold(spell, piece, Text(piece["where"]) ?? "villa", "stored") { Why = Flag(piece["activates"]?["ok"]) == false ? Text(piece["activates"]?["why"]) : null });
            }
        }

        var families = holds.GroupBy(h => h.Spell.Family, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var on = g.Where(h => h.State == "on").Select(h => h.Spell.Tier).DefaultIfEmpty(0).Max();
            var ordered = g.OrderByDescending(h => h.Spell.Tier).ThenBy(h => Array.IndexOf(States, h.State)).ThenBy(h => h.Name, StringComparer.Ordinal).ToList();
            return (Name: g.Key, On: on, Tier: g.Max(h => h.Spell.Tier), Holds: ordered);
        }).ToList();

        var rows = families
            .OrderBy(f => f.Tier >= CantripGrade.MajorTier ? 0 : 1)
            .ThenBy(f => Rank(f.Holds, f.On, Math.Min(f.Tier, CantripGrade.MajorTier)))
            .ThenBy(f => f.Holds.Where(h => h.State == "blocked" && h.Spell.Tier > f.On).Select(h => Shortfall(h.Why)).DefaultIfEmpty(0).Min())
            .ThenByDescending(f => f.Tier)
            .ThenBy(f => f.Name, StringComparer.Ordinal)
            .Select(f => (JsonNode)new JsonObject
            {
                ["family"] = f.Name,
                ["boosts"] = Boosts(f.Holds[0].Spell.Row),
                ["class"] = Class(f.Holds[0].Spell.Row, skills),
                ["tier"] = f.Tier,
                ["on"] = f.On,
                ["holds"] = new JsonArray([.. f.Holds.Select(h => (JsonNode)Written(h, f.On, worn, holds))]),
            });

        return new JsonObject
        {
            ["judged"] = registry is not null ? "registry" : active is not null ? "buffs" : null,
            ["unread"] = worn.Concat(carried).Concat(away).Count(p => Flag(p["examined"]) == false),
            ["families"] = new JsonArray([.. rows]),
        };
    }

    // 0: a better one she can put on now; 1: a better one behind a requirement; 2: a better one put away; 3: nothing better than what is on her.
    // floor: in a family she holds a Major or higher of, a better Minor does not count.
    private static int Rank(List<Hold> holds, int on, int floor)
    {
        var better = holds.Where(h => h.Spell.Tier > on && h.Spell.Tier >= floor).Select(h => h.State).ToHashSet(StringComparer.Ordinal);
        return better.Contains("ready") ? 0 : better.Contains("blocked") ? 1 : better.Contains("stored") ? 2 : 3;
    }

    private static string WornState(Spell spell, JsonObject piece, JsonArray? registry, HashSet<uint>? active)
    {
        if (registry is not null)
        {
            var entry = registry.OfType<JsonObject>().FirstOrDefault(c => Number(c["id"]) == spell.Id && string.Equals(Text(c["from"]?["guid"]), Text(piece["guid"]), StringComparison.OrdinalIgnoreCase));
            return entry is null ? "off" : Flag(entry["in_effect"]) == false ? "covered" : "on";
        }

        return active is null || spell.Id is null ? "worn" : active.Contains(spell.Id.Value) ? "on" : "off";
    }

    private static JsonObject Written(Hold hold, int on, List<JsonObject> worn, List<Hold> all)
    {
        var piece = hold.Piece;
        var row = new JsonObject
        {
            ["spell"] = hold.Spell.Name,
            ["tier"] = hold.Spell.Tier,
            ["bonus"] = Bonus(hold.Spell.Row),
            ["guid"] = Text(piece["guid"]),
            ["piece"] = hold.Name,
            ["icon"] = piece["icon"]?.DeepClone(),
            ["where"] = hold.Where,
            ["place"] = Text(piece["place"]),
            ["state"] = hold.State,
            ["better"] = hold.Spell.Tier > on,
            ["why"] = hold.Why ?? (hold.State == "off" ? Text(piece["activates"]?["why"]) : null),
            ["seen_utc"] = Text(piece["seen_utc"]),
        };
        if (Needed().Match(Text(row["why"]) ?? string.Empty) is { Success: true } m)
        {
            row["need"] = new JsonObject
            {
                ["what"] = m.Groups["what"].Value,
                ["have"] = int.Parse(m.Groups["have"].Value, CultureInfo.InvariantCulture),
                ["need"] = int.Parse(m.Groups["need"].Value, CultureInfo.InvariantCulture),
            };
        }

        if (piece["if_worn"] is JsonObject ifWorn)
        {
            var off = Strings(ifWorn["takes_off"]);
            row["takes_off"] = new JsonArray([.. off.Select(g => (JsonNode)new JsonObject { ["guid"] = g, ["name"] = Text(Find(worn, g)?["name"]) })]);
            row["loses"] = new JsonArray([.. Lost(hold, off, all).Select(s => (JsonNode)s)]);
            row["pinned_in_way"] = Strings(ifWorn["pinned_in_way"]).Count > 0;
            var parts = (ifWorn["parts"] as JsonObject ?? []).Select(p => (p.Key, Changes: (p.Value as JsonObject ?? []).Select(t => Number(t.Value)).OfType<double>().ToList())).ToList();
            row["less_armour"] = new JsonArray([.. parts.Where(p => p.Changes.Sum() < 0).Select(p => (JsonNode)p.Key)]);
            row["more_armour"] = new JsonArray([.. parts.Where(p => p.Changes.Sum() > 0).Select(p => (JsonNode)p.Key)]);
        }

        return row;
    }

    // The cantrips on her that a swap would end: those of a piece taken off that neither the new piece nor one staying on carries as high.
    private static IEnumerable<string> Lost(Hold hold, List<string> takesOff, List<Hold> all)
    {
        bool Off(Hold h) => takesOff.Contains(Text(h.Piece["guid"]) ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        return all
            .Where(h => h.State == "on" && Off(h))
            .Where(lost => !all.Any(h => (ReferenceEquals(h.Piece, hold.Piece) || (h.State == "covered" && !Off(h)))
                && string.Equals(h.Spell.Family, lost.Spell.Family, StringComparison.OrdinalIgnoreCase) && h.Spell.Tier >= lost.Spell.Tier))
            .Select(h => h.Spell.Name);
    }

    private static string? Boosts(CantripStatMod? row) => row is not { } r ? null
        : r.IsAttribute ? CantripJudge.AttributeName(r.Key)
        : r.IsSkill ? GameExaminePanel.SkillName((int)r.Key)
        : null;

    // "attribute", or how she holds the skill it raises; null for a ward or an item's bonus, and while her skills are not read.
    private static string? Class(CantripStatMod? row, JsonObject? skills)
    {
        if (row is not { } r || (!r.IsAttribute && !r.IsSkill))
        {
            return null;
        }

        if (r.IsAttribute)
        {
            return "attribute";
        }

        if (skills?["skills"] is not JsonArray list)
        {
            return null;
        }

        var held = Number(list.OfType<JsonObject>().FirstOrDefault(s => Number(s["id"]) == r.Key)?["class"]) ?? 0;
        return held >= SkillRules.SpecializedClass ? "specialised" : held == SkillRules.TrainedClass ? "trained" : "untrained";
    }

    // The points an additive row adds to an attribute, a skill or an item's whole-number property; a ward's factor is left unsaid.
    private static double? Bonus(CantripStatMod? row) =>
        row is { } r && (r.IsAttribute || r.IsSkill || (r.Type & CantripStatMod.IntFlag) != 0) ? r.Value : null;

    private static double Shortfall(string? why) => Needed().Match(why ?? string.Empty) is { Success: true } m
        ? int.Parse(m.Groups["need"].Value, CultureInfo.InvariantCulture) - int.Parse(m.Groups["have"].Value, CultureInfo.InvariantCulture)
        : int.MaxValue;

    // A piece's cantrips, each once, with their rows: by the sheet's spell ids where it gives them, else by name (a stored piece).
    private static List<Spell> Cantrips(JsonObject piece)
    {
        var names = piece["spells"] as JsonArray;
        var ids = piece["spell_ids"] as JsonArray;
        var found = new List<Spell>();
        for (var i = 0; i < (names?.Count ?? 0); i++)
        {
            var name = Text(names![i]);
            var tier = CantripGrade.TierOf(name);
            if (tier == 0 || found.Exists(s => s.Name == name))
            {
                continue;
            }

            uint? id = ids is not null && i < ids.Count && Number(ids[i]) is { } n ? (uint)n : null;
            var row = id is { } known ? AceCantripStatMods.Of(known) : ByName.Value.TryGetValue(name!, out var named) ? named : null;
            found.Add(new Spell(name!, id ?? row?.Id, tier, name![(name!.IndexOf(' ', StringComparison.Ordinal) + 1)..], row));
        }

        return found;
    }

    [GeneratedRegex("^activation: (?<what>[A-Za-z' ]+?) (?<have>[0-9]+) < (?<need>[0-9]+)")]
    private static partial Regex Needed();

    private static List<JsonObject> Pieces(JsonArray? list) => [.. (list ?? []).OfType<JsonObject>()];

    private static JsonObject? Find(List<JsonObject> pieces, string guid) => pieces.Find(p => string.Equals(Text(p["guid"]), guid, StringComparison.OrdinalIgnoreCase));

    private static List<string> Strings(JsonNode? node) => [.. (node as JsonArray ?? []).Select(Text).OfType<string>()];

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static bool? Flag(JsonNode? node) => node is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    // A sheet's number as parsed from its text, or as a test wrote it.
    private static double? Number(JsonNode? node) => node is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number
        ? double.Parse(v.ToJsonString(), CultureInfo.InvariantCulture)
        : null;

    private sealed record Spell(string Name, uint? Id, int Tier, string Family, CantripStatMod? Row);

    private sealed class Hold(Spell spell, JsonObject piece, string where, string state)
    {
        public Spell Spell { get; } = spell;

        public JsonObject Piece { get; } = piece;

        public string Where { get; } = where;

        public string State { get; set; } = state;

        public string? Why { get; init; }

        public string Name => Text(Piece["name"]) ?? "A piece not seen yet";
    }
}

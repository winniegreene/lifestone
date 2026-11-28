using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;
using ErrandGo = Lifestone.Client.Session.Autopilot.Instructions.Kinds.Go;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// The game's own catalogs, read from the client's embedded data (docs/instructions.md section 7), so a model's choice of
/// a quest, ground, place, rung, command or instruction kind is checked against what the game will accept, never against a
/// second list kept here. A list answers a page of short rows; a key answers one card. M7 S5: the items, vendors and targets
/// a town errand names (the client's own <see cref="ItemSources"/> and <see cref="PlaceStands"/>), and each place's arrivals.
/// A card's lists stay within <see cref="PageRows"/>: a vendor's long shop is paged by <c>page</c> and filtered by <c>query</c>.
/// </summary>
public static class Catalog
{
    /// <summary>The kinds the catalog answers.</summary>
    public static IReadOnlyList<string> Kinds { get; } = ["quests", "grounds", "places", "rungs", "commands", "instructions", "sections", "items", "vendors", "targets"];

    /// <summary>Rows a list page holds.</summary>
    public const int PageRows = 40;

    /// <summary>Answers a catalog request.</summary>
    /// <param name="kind">One of <see cref="Kinds"/>.</param>
    /// <param name="key">One entry's key, or null for a list.</param>
    /// <param name="query">A case-blind text filter on key and name, or null (on a vendor's card: on his wares' names).</param>
    /// <param name="page">The list page, from 1 (on a vendor's card: the page of his wares).</param>
    /// <returns>The answer, or null and a refusal.</returns>
    public static (JsonObject? Answer, string? Refusal) Answer(string kind, string? key, string? query, int page)
    {
        var rows = kind switch
        {
            "quests" => QuestCatalog.All.Select(Quest),
            "grounds" => GroundCatalog.All.Select(Ground),
            "places" => TravelRoutes.Default.Places.Select(Place),
            "rungs" => LadderLoader.WarMage.Rungs.Select(Rung),
            "commands" => CommandRegistry.Default.All.Select(Command),
            "instructions" => InstructionKinds.All.Select(Instruction),
            "sections" => McpTools.SheetSections.Select(s => new JsonObject { ["key"] = s, ["name"] = s }),
            "items" => ItemSources.Items.Select(i => new JsonObject { ["key"] = Wcid(i.Wcid), ["name"] = i.Name, ["wcid"] = i.Wcid }),
            "vendors" => PlaceStands.Vendors.Select(v => new JsonObject { ["key"] = v.Key, ["name"] = v.Name, ["place"] = v.PlaceKey }),
            "targets" => PlaceStands.Targets.Select(t => new JsonObject { ["key"] = t.Key, ["name"] = t.Name, ["wcid"] = t.Wcid, ["place"] = t.PlaceKey }),
            _ => null,
        };
        if (rows is null)
        {
            return (null, $"unknown-kind: the catalog kinds are {string.Join(", ", Kinds)}");
        }

        if (key is not null && kind is "items" or "vendors" or "targets")
        {
            // M7 S5: these kinds build their one card by key (a vendor's shop is long), never every card for a list.
            var found = kind switch
            {
                "items" => uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var wcid) && ItemSources.Items.FirstOrDefault(i => i.Wcid == wcid) is { } item ? ItemCard(item) : null,
                "vendors" => PlaceStands.Vendors.FirstOrDefault(v => string.Equals(v.Key, key, StringComparison.OrdinalIgnoreCase)) is { } vendor ? VendorCard(vendor, query, page) : null,
                _ => PlaceStands.Targets.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase)) is { } target ? TargetCard(target) : null,
            };
            return found is null ? (null, $"unknown-key: no {kind} entry has the key '{key}'") : (new JsonObject { ["kind"] = kind, ["card"] = found }, null);
        }

        var all = rows.ToList();
        if (key is not null)
        {
            var card = all.FirstOrDefault(r => string.Equals(r["key"]?.GetValue<string>(), key, StringComparison.OrdinalIgnoreCase));
            return card is null ? (null, $"unknown-key: no {kind} entry has the key '{key}'") : (new JsonObject { ["kind"] = kind, ["card"] = card }, null);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            all = [.. all.Where(r => Matches(r, query))];
        }

        var pages = Math.Max(1, (all.Count + PageRows - 1) / PageRows);
        page = Math.Clamp(page, 1, pages);
        var shown = new JsonArray([.. all.Skip((page - 1) * PageRows).Take(PageRows).Select(Summary)]);
        return (new JsonObject { ["kind"] = kind, ["count"] = all.Count, ["page"] = page, ["pages"] = pages, ["rows"] = shown }, null);
    }

    private static bool Matches(JsonObject row, string query) =>
        (row["key"]?.GetValue<string>() ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase)
        || (row["name"]?.GetValue<string>() ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase);

    // A list row keeps the short fields; the card has them all.
    private static JsonNode Summary(JsonObject row)
    {
        var summary = new JsonObject();
        foreach (var name in new[] { "key", "name", "levels", "creature_levels", "entry_levels", "kind", "group", "built", "ground", "wcid", "place" })
        {
            if (row[name] is { } value)
            {
                summary[name] = value.DeepClone();
            }
        }

        return summary;
    }

    private static JsonObject Quest(Quest q) => new()
    {
        ["key"] = q.Key,
        ["name"] = q.Name,
        ["levels"] = q.Level is { } l ? Range(l.Min, l.Max) : null,
        ["timer_s"] = q.TimerSeconds,
        ["steps"] = q.Steps.Count,
    };

    private static JsonObject Ground(HuntingGround g) => new()
    {
        ["key"] = g.Key,
        ["name"] = g.Name,
        ["kind"] = g.Kind.ToString(),
        ["creature_levels"] = Range(g.LevelBand.Min, g.LevelBand.Max), // the creatures its loop fights, not hers
        ["entry_levels"] = g.Entry is { } e ? Range(e.MinLevel ?? 1, e.MaxLevel) : null, // the entry portal's own limits: the server refuses her outside them
        ["landblocks"] = new JsonArray([.. g.Landblocks.Select(b => (JsonNode)Hex(b))]),
    };

    // M7 S5: a place's arrivals (every edge of the travel file into it, in the file's order; an order's go lands by the last hop of the trip the town network plans at the take) and whether a go may name it (the go row's own check).
    private static JsonObject Place(TravelPlace p)
    {
        var refused = ErrandGo.LineRefusal([p.Key]);
        return new JsonObject
        {
            ["key"] = p.Key,
            ["name"] = p.Name,
            ["landblocks"] = new JsonArray([.. p.Landblocks.Select(b => (JsonNode)Hex(b))]),
            ["arrivals"] = new JsonArray([.. TravelRoutes.Default.Edges.Where(e => e.To == p.Key).Take(PageRows).Select(e => (JsonNode)new JsonObject
            {
                ["edge"] = e.Key,
                ["from"] = e.From,
                ["cell"] = Cell(e.DestCell),
                ["levels"] = e.MinLevel is null && e.MaxLevel is null ? null : Range(e.MinLevel ?? 1, e.MaxLevel),
            })]),
            ["go"] = refused is null,
            ["go_refusal"] = refused?.Refusal,
        };
    }

    private static JsonObject Rung(LadderRung r) => new()
    {
        ["key"] = r.Key,
        ["name"] = r.Name,
        ["kind"] = r.Kind.ToString(),
        ["levels"] = Range(r.Band.From, r.Band.To),
        ["ground"] = r.GroundKey,
        ["quests"] = new JsonArray([.. r.QuestKeys.Select(k => (JsonNode)k)]),
        ["alternates"] = new JsonArray([.. r.Alternates.Select(a => (JsonNode)new JsonObject { ["ground"] = a.GroundKey, ["pending"] = a.Pending })]),
    };

    private static JsonObject Command(CommandSpec c) => new()
    {
        ["key"] = c.Name,
        ["name"] = c.Name,
        ["group"] = c.Group,
        ["built"] = c.Built,
        ["usage"] = c.Usage,
        ["help"] = c.Help,
        ["todo"] = c.Todo is null ? null : "TODO(" + c.Todo + ")",
    };

    // An instruction kind, as its registry row declares it (M7 slice S3): an instruct item's do names it.
    private static JsonObject Instruction(InstructionKind k) => new()
    {
        ["key"] = k.Name,
        ["name"] = k.Name,
        ["lane"] = k.Lane.ToString().ToLowerInvariant(),
        ["group"] = k.Group,
        ["built"] = k.Built,
        ["todo"] = k.Todo is null ? null : "TODO(" + k.Todo + ")",
        ["args"] = new JsonArray([.. k.Args.Select(a => (JsonNode)new JsonObject
        {
            ["name"] = a.Name,
            ["type"] = a.Type.ToString().ToLowerInvariant(),
            ["required"] = a.Required,
            ["help"] = a.Help,
            ["choices"] = a.Choices is null ? null : new JsonArray([.. a.Choices.Select(c => (JsonNode)c)]),
        })]),
        ["help"] = k.Help,
        ["resume"] = k.Resume.ToString().ToLowerInvariant(),
    };

    // M7 S5: an item the catalogs name: its sellers (vendor keys, the first page) and the quests that buy it in a step or yield it.
    private static JsonObject ItemCard(ItemListing i) => new()
    {
        ["key"] = Wcid(i.Wcid),
        ["wcid"] = i.Wcid,
        ["name"] = i.Name,
        ["sold_by"] = new JsonArray([.. i.SoldBy.Take(PageRows).Select(v => (JsonNode)v)]),
        ["sold_by_count"] = i.SoldBy.Count,
        ["quests"] = new JsonArray([.. i.Quests.Take(PageRows).Select(q => (JsonNode)q)]),
    };

    // M7 S5: a vendor: his place (null: no route reaches him), his town, his stand's source and what he sells by wcid and name, a page at a time; never a price (the counter reads the wire's).
    private static JsonObject VendorCard(VendorListing v, string? query, int page)
    {
        IReadOnlyList<VendorWare> wares = string.IsNullOrWhiteSpace(query) ? v.Sells : [.. v.Sells.Where(w => w.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || Wcid(w.Wcid) == query)];
        var pages = Math.Max(1, (wares.Count + PageRows - 1) / PageRows);
        page = Math.Clamp(page, 1, pages);
        return new JsonObject
        {
            ["key"] = v.Key,
            ["name"] = v.Name,
            ["wcid"] = v.Wcid,
            ["place"] = v.PlaceKey,
            ["routed"] = v.PlaceKey is not null,
            ["town"] = v.Town,
            ["source"] = v.Source,
            ["sells_count"] = wares.Count,
            ["sells_page"] = page,
            ["sells_pages"] = pages,
            ["sells"] = new JsonArray([.. wares.Skip((page - 1) * PageRows).Take(PageRows).Select(w => (JsonNode)new JsonObject { ["wcid"] = w.Wcid, ["name"] = w.Name })]),
        };
    }

    // M7 S5: a target a catalog quest step names, for use, give and go npc: its place (null: no route reaches it).
    private static JsonObject TargetCard(TargetListing t) => new()
    {
        ["key"] = t.Key,
        ["name"] = t.Name,
        ["wcid"] = t.Wcid,
        ["place"] = t.PlaceKey,
        ["routed"] = t.PlaceKey is not null,
        ["cell"] = t.Cell == 0 ? null : Cell(t.Cell),
        ["source"] = t.Source,
    };

    private static string Range(int min, int? max) => max is { } m ? string.Create(CultureInfo.InvariantCulture, $"{min}-{m}") : string.Create(CultureInfo.InvariantCulture, $"{min}+");

    private static string Hex(ushort landblock) => string.Create(CultureInfo.InvariantCulture, $"0x{landblock:X4}");

    private static string Wcid(uint wcid) => wcid.ToString(CultureInfo.InvariantCulture);

    private static string Cell(uint cell) => string.Create(CultureInfo.InvariantCulture, $"0x{cell:X8}");
}

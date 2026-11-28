using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// <c>storage_order</c>, the owner's one act tool over both stores and what she carries (docs/instructions.md section 7, "storage_order"). It finds each piece in the
/// <c>storage</c> views and routes it: a retrieve of villa pieces is one <c>instruct</c> item of the kind <c>retrieve</c> (a piece Koji holds is not routed: <c>TODO(m7-retrieve-koji)</c>); a discard of pieces she carries is
/// one <c>instruct</c> item of the kind <c>discard</c> (dropped where she stands), of villa pieces another, and of Koji's pieces his own <c>bot_order drop force=true</c>, one a piece; a release is a
/// <c>policy unpin</c> a piece. Each route is the tool it names, with that tool's checks, budget and answer; nothing here acts on its own.
/// </summary>
public sealed partial class McpTools
{
    /// <summary>The ops <c>storage_order</c> takes.</summary>
    public static IReadOnlyList<string> StorageOps { get; } = ["retrieve", "discard", "release"];

    /// <summary>Pieces one <c>storage_order</c> names at most: a villa chest's slots (VillaFacts).</summary>
    public const int StorageOrderMax = 26;

    private static readonly string[] StorageOrderArgs = ["op", "items", "why", "dry_run"];

    private ToolSpec StorageOrderTool() => new(
        "storage_order",
        string.Create(CultureInfo.InvariantCulture, $"Acts on what storage lists (the owner's role only). op=retrieve: she takes the pieces out of her villa chests at her next stop at home and holds them pinned until released (a piece Koji holds is refused not-built for now: TODO(m7-retrieve-koji)). op=discard: a piece she carries (storage where=carried: worn, main pack or side pack) she drops where she stands at her next safe point, never mid-fight, a worn one taken off first (a pinned one is refused pinned: release it first); villa pieces she takes out and drops at home on her next town run, where they decay; a piece Koji holds he drops himself, at once. A retrieve of a piece she carries is not routed (carried). op=release: ends the pin of each piece (policy unpin; unpin all, carried or worn is the policy tool's). items: 1 to {StorageOrderMax} guids from storage. why is required. dry_run: every check, no act. Each piece's route is the tool it names (instruct, bot_order or policy), with that tool's own checks, budget and answer; follow an instruct's id with wait. Answers {{op, routes[{{route, guids, answer}}]}}."),
        Schema(("op", Enum(StorageOps), true), ("items", Array("The pieces' guids, as storage lists them (0x8000A1B2)."), true), ("why", Text("Why, for her log and his (required)."), true), ("dry_run", Boolean("Every check, no act."), false)),
        false,
        StorageOrder);

    private async Task<ToolAnswer> StorageOrder(JsonObject args, CancellationToken cancel)
    {
        if (_role != McpRole.Owner)
        {
            return ToolAnswer.Refused($"not-allowed: storage_order is the owner's alone; this server's role is {_by}");
        }

        if (UnknownArg(args, "storage_order", StorageOrderArgs) is { } unknown)
        {
            return unknown;
        }

        var op = Arg(args, "op");
        if (op is null || !StorageOps.Contains(op, StringComparer.Ordinal))
        {
            return ToolAnswer.Refused($"bad-args: op is one of {string.Join(", ", StorageOps)}");
        }

        if (Lifestone.Client.Session.Autopilot.Instructions.SteerEnvelope.CleanWhy(Arg(args, "why")).Length == 0)
        {
            return ToolAnswer.Refused("bad-args: why is required: a few words for her log");
        }

        if (!TryBool(args, "dry_run", out var dryRun))
        {
            return ToolAnswer.Refused("bad-args: dry_run is true or false");
        }

        var guids = new List<string>();
        foreach (var node in args["items"] as JsonArray ?? [])
        {
            if (Str(node) is not { } text || !BotOrders.TryGuid(text, out var guid))
            {
                return ToolAnswer.Refused("bad-args: items are guids in hex, as storage lists them (0x8000A1B2)");
            }

            var canonical = string.Create(CultureInfo.InvariantCulture, $"0x{guid:X8}");
            if (!guids.Contains(canonical, StringComparer.Ordinal))
            {
                guids.Add(canonical);
            }
        }

        if (guids.Count is 0 or > StorageOrderMax)
        {
            return ToolAnswer.Refused(string.Create(CultureInfo.InvariantCulture, $"bad-args: items names 1 to {StorageOrderMax} guids"));
        }

        var why = Arg(args, "why")!;
        var routes = new JsonArray();
        if (op == "release")
        {
            foreach (var guid in guids)
            {
                var answer = await PolicyOrder(new JsonObject { ["set"] = "unpin", ["value"] = guid, ["why"] = why }, cancel).ConfigureAwait(false);
                routes.Add(Route("policy unpin", [guid], answer));
            }

            return new ToolAnswer(new JsonObject { ["op"] = op, ["routes"] = routes });
        }

        // Where each piece is, from the storage views as they stand: both stores, then what she carries for a guid in neither; a guid in none is refused by name before anything is sent. A piece a chest's view still
        // lists after she took it out is routed to the villa, and the game's own check finds it in her packs and drops it where she stands.
        var (rows, notes) = await StorageRowsAsync("all", cancel).ConfigureAwait(false);
        if (guids.Any(g => !rows.Exists(r => string.Equals(Str(r["guid"]), g, StringComparison.OrdinalIgnoreCase))))
        {
            var (carriedRows, carriedNotes) = await StorageRowsAsync("carried", cancel).ConfigureAwait(false);
            rows.AddRange(carriedRows);
            notes["carried"] = carriedNotes["carried"]?.DeepClone();
        }

        string? WhereOf(string guid) => rows.FirstOrDefault(r => string.Equals(Str(r["guid"]), guid, StringComparison.OrdinalIgnoreCase)) is { } row ? Str(row["where"]) : null;
        var missing = guids.Where(g => WhereOf(g) is null).ToList();
        if (missing.Count > 0)
        {
            return ToolAnswer.Refused($"not-in-storage: {string.Join(", ", missing)} is not in her packs, in no chest her game has seen and not in Koji's bank for her ({S(notes)})");
        }

        var carried = guids.Where(g => WhereOf(g) == "carried").ToList();
        var villa = guids.Where(g => WhereOf(g) == "villa").ToList();
        var koji = guids.Where(g => WhereOf(g) == "koji").ToList();
        if (op == "retrieve" && carried.Count > 0)
        {
            routes.Add(Route("not routed", carried, ToolAnswer.Refused("carried: she holds it already; to keep it on her, pin it (policy pin)")));
        }

        if (op == "discard" && carried.Count > 0)
        {
            var item = new JsonObject { ["do"] = "discard", ["items"] = string.Join(',', carried) };
            var answer = await Instruct(new JsonObject { ["items"] = new JsonArray(item), ["why"] = why, ["dry_run"] = dryRun }, cancel).ConfigureAwait(false);
            routes.Add(Route("instruct discard carried", carried, answer));
        }

        if (op == "retrieve" && koji.Count > 0)
        {
            // The game refuses it by the same name: a piece he gives back comes under a new guid, and nothing maps it to his bank number yet.
            routes.Add(Route("not routed", koji, ToolAnswer.Refused("not-built: TODO(m7-retrieve-koji): she cannot yet be ordered to ask Koji for a piece back (she asks back by her own rules at a stop with him); his bot_order give works while she stands in his view")));
        }

        if (villa.Count > 0)
        {
            var kind = op == "retrieve" ? "retrieve" : "discard";
            var pieces = villa;
            var item = new JsonObject { ["do"] = kind, ["items"] = string.Join(',', pieces) };
            var answer = await Instruct(new JsonObject { ["items"] = new JsonArray(item), ["why"] = why, ["dry_run"] = dryRun }, cancel).ConfigureAwait(false);
            routes.Add(Route("instruct " + kind, pieces, answer));
        }

        if (op == "discard")
        {
            foreach (var guid in koji)
            {
                if (_bot is null)
                {
                    routes.Add(Route("bot_order drop", [guid], ToolAnswer.Refused("no-bot: the server was started without --mcp-bot-dir")));
                    continue;
                }

                var answer = await BotOrder(new JsonObject { ["kind"] = BotOrderKinds.Drop, ["item"] = guid, ["force"] = true, ["why"] = why, ["dry_run"] = dryRun }, cancel).ConfigureAwait(false);
                routes.Add(Route("bot_order drop", [guid], answer));
            }
        }

        return new ToolAnswer(new JsonObject { ["op"] = op, ["routes"] = routes });
    }

    private static JsonObject Route(string route, IEnumerable<string> guids, ToolAnswer answer) => new()
    {
        ["route"] = route,
        ["guids"] = new JsonArray([.. guids.Select(g => (JsonNode)g)]),
        ["answer"] = answer.Refusal is { } refused ? new JsonObject { ["refused"] = refused } : answer.Body?.DeepClone(),
    };
}

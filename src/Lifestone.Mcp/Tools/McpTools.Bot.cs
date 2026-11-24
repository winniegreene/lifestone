using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Mcp.Run;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// M7: the buff bot's tools (docs/bot-orders.md section 5), listed only when the server is started with <c>--mcp-bot-dir</c>: <c>bot_status</c>, <c>bot_inventory</c> and <c>bot_report</c> for every role, and
/// <c>bot_order</c> for the owner's role alone (his desk obeys no other writer token). An order is read here with his desk's own reader first (a refusal writes nothing), then his desk judges it against his live pack.
/// </summary>
public sealed partial class McpTools
{
    /// <summary>Items one inventory page holds.</summary>
    public const int BotInventoryPage = 100;

    /// <summary>Items one inventory page holds when each carries its full stats.</summary>
    public const int BotStatsPage = 10;

    /// <summary>The default take-by of an order: how long it may wait for him to finish a round or a bank give before it starts.</summary>
    public const int BotTakeBySeconds = 120;

    /// <summary>The longest a <c>bot_order</c> call waits for its report (the <c>wait</c> tool's cap).</summary>
    public const int BotWaitMaxSeconds = 100;

    /// <summary>The default wait for a <c>bot_order</c> call's report.</summary>
    public const int BotWaitDefaultSeconds = 20;

    /// <summary>Orders to him in any <see cref="BotOrderWindow"/>: a slip in a loop stops here (each order is in his log and in his ledger or pack).</summary>
    public const int BotOrdersPerWindow = 30;

    /// <summary>The window of <see cref="BotOrdersPerWindow"/>.</summary>
    public static readonly TimeSpan BotOrderWindow = TimeSpan.FromMinutes(10);

    private static readonly string[] BotKinds = ["worn", "pack", "banked", "material", "other"];

    private readonly Lock _botGate = new();
    private readonly Queue<DateTimeOffset> _botOrders = new();

    private IEnumerable<ToolSpec> BotTools()
    {
        yield return new(
            "bot_status",
            "Koji the Enchanter, the buff bot, as his own client last wrote him (status.json, every 2 s while his desk is open): doing (idle at his post, buffing whom and which line, walking back, an order), his stage, the round in hand, his place and vitals, his ledger (tapers, scarabs, pyreals, his restock lines, every payer's credits), his bank (the pieces held, by giver), his packs' free slots, and his desk (open, orders waiting, the order in hand). age_s is the picture's age on this server's clock; stale is true past "
                + string.Create(CultureInfo.InvariantCulture, $"{BotFolder.StaleSeconds:0} s (his client stopped, or a build without the desk); online is a fresh picture of an open desk."),
            Schema(),
            true,
            (_, _) => Task.FromResult(BotStatus()));
        yield return new(
            "bot_inventory",
            string.Create(CultureInfo.InvariantCulture, $"Everything Koji carries (inventory.json, rewritten when it changes; its version is status.pack.inventory_version): his packs' items, capacity and free slots, the totals (items, burden, tapers, scarabs, pyreals, banked and appraised pieces), and each item's guid (the id an order names), name, wcid, stack, where (main, side, worn), container, kind (worn, pack, banked, material, other), burden, value, for a banked piece its number, giver, when and inscription (the words its giver wrote on it, empty for none), and appraised. Full stats come from his own examine of each item (done one at a time while he is free, again every 30 minutes): item=<guid> answers that item with them, stats=true adds them to every item listed. They name the main stats (workmanship, material, armor level and the eight protections, damage, speed, mana, spellcraft, arcane lore, wield requirements, the spells and enchantments by name, the descriptions) and carry every property the server sent by id under raw. kind and query (part of a name or of a banked piece's inscription, case-blind) filter it; {BotInventoryPage} items a page, {BotStatsPage} with stats."),
            Schema(("item", Text("One item's guid: that item with its full stats."), false), ("stats", Boolean("Add each listed item's full stats."), false), ("kind", Enum(BotKinds), false), ("query", Text("Part of an item's name or of a banked piece's inscription, case-blind."), false), ("page", Integer("Page, from 1."), false)),
            true,
            (a, _) => Task.FromResult(BotInventory(a)));
        yield return new(
            "bot_report",
            "One order's report from Koji's outbox, by the id bot_order answered: state (running, done, failed, refused, expired), name, detail and evidence (what his check read).",
            Schema(("id", Text("The order's id."), true)),
            true,
            (a, _) => Task.FromResult(BotReport(a)));
        if (_role == McpRole.Owner)
        {
            yield return new(
                "bot_order",
                string.Create(CultureInfo.InvariantCulture, $"Orders Koji (the owner's role only). kind=credit: adds count credits (1 to {BotOrders.MaxCredits}) to character's count in his ledger, as a Platinum Scarab given would; the character is found in his view, then among the people heard this run, then in his ledger, then in his bank; guid picks one of two of a name. kind=drop: drops any one item (a guid from bot_inventory) where he stands; count drops part of a stack; a worn item or a banked piece needs force=true (a banked piece is then struck from his notebook; ACE takes a worn item off first and refuses an attuned one); a side pack goes only empty. kind=give: gives item to character, who must be in his view; never a worn item; a banked piece goes only to its giver. kind=ping: his desk answers. A drop or give waits for him to finish a cast, round or bank give (take_by_s, {BotOrders.MinExpiresSeconds} to {BotOrders.MaxExpiresSeconds}, default {BotTakeBySeconds}). why is required (his log keeps it). dry_run: every check, no act. Answers within wait_s (0 to {BotWaitMaxSeconds}, default {BotWaitDefaultSeconds}): {{id, final, report}}; a running report is followed with bot_report. Budget: {BotOrdersPerWindow} orders in {BotOrderWindow.TotalMinutes:0} minutes (this server process)."),
                Schema(
                    ("kind", Enum(BotOrderKinds.All), true),
                    ("item", Text("drop, give: the item's guid from bot_inventory, 0x8000A1B2."), false),
                    ("character", Text("credit, give: the character's name."), false),
                    ("guid", Text("credit, give: the character's guid, to pick one of two characters of a name."), false),
                    ("count", Integer("credit: the credits to add. drop, give: how many of a stack (default the whole stack)."), false),
                    ("force", Boolean("drop: may take a worn item or a banked piece."), false),
                    ("why", Text("Why, for his log (required but for ping)."), false),
                    ("dry_run", Boolean("Every check, no act: his desk answers done:checked."), false),
                    ("take_by_s", Integer("Seconds the order may wait for him to be free."), false),
                    ("wait_s", Integer("Seconds this call waits for the report."), false)),
                false,
                BotOrder);
        }
    }

    // The help's bot line: where his desk is and which of the bot tools this role lists.
    private string BotHelp()
    {
        if (_bot is null)
        {
            return "no bot tools: the server was started without --mcp-bot-dir";
        }

        var orders = _role == McpRole.Owner ? "bot_order too (credit, drop, give, ping)" : "no bot_order (it is listed for the owner role alone)";
        return $"the buff bot's desk (--mcp-bot-dir): bot_status, bot_inventory and bot_report, and {orders}; docs/bot-orders.md";
    }

    private ToolAnswer BotStatus()
    {
        if (_bot!.Status() is not { } status)
        {
            return ToolAnswer.Refused("bot-stale: his desk has written no status.json yet (his client writes it once he is at his post, from a build with the order desk; docs/bot-orders.md)");
        }

        var age = _bot.AgeSeconds(status);
        var stale = age is not { } fresh || fresh > BotFolder.StaleSeconds;
        var open = status["desk"] is JsonObject desk && desk["open"] is JsonValue o && o.GetValueKind() == System.Text.Json.JsonValueKind.True;
        var body = (JsonObject)CleanTree(status)!;
        body["age_s"] = age is { } a ? Math.Round(a, 1) : null;
        body["stale"] = stale;
        body["online"] = open && !stale; // his client writes the picture only while he is in the world: a fresh, open one is him online now
        return new ToolAnswer(body);
    }

    private ToolAnswer BotInventory(JsonObject args)
    {
        if (_bot!.Inventory() is not { } inventory)
        {
            return ToolAnswer.Refused("bot-stale: his desk has written no inventory.json yet (docs/bot-orders.md)");
        }

        var all = inventory["items"] as JsonArray ?? [];
        if (Arg(args, "item") is { } wanted)
        {
            if (!BotOrders.TryGuid(wanted, out var guid))
            {
                return ToolAnswer.Refused("bad-args: item is an item's guid in hex, as the inventory names it (0x8000A1B2)");
            }

            var one = all.OfType<JsonObject>().FirstOrDefault(i => BotOrders.TryGuid(S(i["guid"]), out var g) && g == guid);
            return one is null
                ? ToolAnswer.Refused(string.Create(CultureInfo.InvariantCulture, $"not-carried: his inventory (version {S(inventory["version"])}) holds nothing with the id 0x{guid:X8}"))
                : new ToolAnswer(CleanTree(new JsonObject { ["at_utc"] = inventory["at_utc"]?.DeepClone(), ["version"] = inventory["version"]?.DeepClone(), ["item"] = one.DeepClone() }));
        }

        var kind = Arg(args, "kind");
        if (kind is not null && !BotKinds.Contains(kind, StringComparer.Ordinal))
        {
            return ToolAnswer.Refused($"bad-args: kind is one of {string.Join(", ", BotKinds)}, not '{kind}'");
        }

        var query = Arg(args, "query");
        var page = IntArg(args, "page") ?? 1;
        if (page < 1)
        {
            return ToolAnswer.Refused("bad-args: page counts from 1");
        }

        var withStats = args["stats"] is JsonValue sv && sv.TryGetValue<bool>(out var st) && st;
        var size = withStats ? BotStatsPage : BotInventoryPage;
        var matching = all.OfType<JsonObject>()
            .Where(i => kind is null || S(i["kind"]) == kind)
            .Where(i => query is null || S(i["name"]).Contains(query, StringComparison.OrdinalIgnoreCase) || (i["banked"]?["inscription"] is JsonValue ins && ins.TryGetValue<string>(out var words) && words.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var pages = Math.Max(1, (matching.Count + size - 1) / size);
        var body = new JsonObject
        {
            ["at_utc"] = inventory["at_utc"]?.DeepClone(),
            ["version"] = inventory["version"]?.DeepClone(),
            ["character"] = inventory["character"]?.DeepClone(),
            ["packs"] = inventory["packs"]?.DeepClone(),
            ["totals"] = inventory["totals"]?.DeepClone(),
            ["items_total"] = all.Count,
            ["matching"] = matching.Count,
            ["page"] = page,
            ["pages"] = pages,
            ["stats"] = withStats,
            ["items"] = new JsonArray([.. matching.Skip((page - 1) * size).Take(size).Select(i => WithoutStats(i, withStats))]),
        };
        return new ToolAnswer(CleanTree(body));
    }

    // A listed item: whole with its stats, or without them (its appraised flag says whether they are there to ask for).
    private static JsonNode WithoutStats(JsonObject item, bool keep)
    {
        var copy = (JsonObject)item.DeepClone();
        if (!keep)
        {
            copy.Remove("stats");
        }

        return copy;
    }

    private ToolAnswer BotReport(JsonObject args)
    {
        if (Arg(args, "id") is not { } id)
        {
            return ToolAnswer.Refused("bad-args: id is required: the id bot_order answered");
        }

        return _bot!.Report(id) is { } report ? new ToolAnswer(CleanTree(report)) : ToolAnswer.Refused($"no-report: his outbox holds no report for '{id}' yet (his desk reads its inbox once a second)");
    }

    private async Task<ToolAnswer> BotOrder(JsonObject args, CancellationToken cancel)
    {
        var kind = Arg(args, "kind");
        if (kind is null || !BotOrderKinds.All.Contains(kind, StringComparer.Ordinal))
        {
            return ToolAnswer.Refused($"bad-args: kind is one of {string.Join(", ", BotOrderKinds.All)}");
        }

        var why = Lifestone.Client.Session.Autopilot.Instructions.SteerEnvelope.CleanWhy(Arg(args, "why"));
        if (why.Length == 0 && kind != BotOrderKinds.Ping)
        {
            return ToolAnswer.Refused("bad-args: why is required: a few words for his log");
        }

        var takeBy = IntArg(args, "take_by_s") ?? BotTakeBySeconds;
        if (takeBy is < BotOrders.MinExpiresSeconds or > BotOrders.MaxExpiresSeconds)
        {
            return ToolAnswer.Refused(string.Create(CultureInfo.InvariantCulture, $"bad-args: take_by_s is {BotOrders.MinExpiresSeconds} to {BotOrders.MaxExpiresSeconds}"));
        }

        var wait = IntArg(args, "wait_s") ?? BotWaitDefaultSeconds;
        if (wait is < 0 or > BotWaitMaxSeconds)
        {
            return ToolAnswer.Refused(string.Create(CultureInfo.InvariantCulture, $"bad-args: wait_s is 0 to {BotWaitMaxSeconds}"));
        }

        var dryRun = args["dry_run"] is JsonValue d && d.TryGetValue<bool>(out var dry) && dry;
        var body = new JsonObject();
        foreach (var name in BotOrders.ArgsOf(kind))
        {
            if (args[name] is { } value)
            {
                body[name] = value.DeepClone();
            }
        }

        foreach (var name in new[] { "item", "character", "guid", "count", "force" })
        {
            if (args[name] is not null && !BotOrders.ArgsOf(kind).Contains(name, StringComparer.Ordinal))
            {
                return ToolAnswer.Refused($"bad-args: {kind} takes {(BotOrders.ArgsOf(kind).Count == 0 ? "no arguments" : string.Join(", ", BotOrders.ArgsOf(kind)))}, not {name}");
            }
        }

        if (TakeBotBudget() is { } over)
        {
            return ToolAnswer.Refused(over);
        }

        InboxSend sent;
        try
        {
            sent = await _bot!.SendAsync(kind, body, why, _by, dryRun, takeBy, cancel).ConfigureAwait(false);
        }
        catch
        {
            ReleaseBotBudget();
            throw;
        }

        if (sent.Refusal is { } refused)
        {
            ReleaseBotBudget(); // nothing was written, so nothing is spent
            return ToolAnswer.Refused(refused);
        }

        var (report, final) = await _bot.WaitAsync(sent.Id!, TimeSpan.FromSeconds(wait), TimeSpan.FromMilliseconds(250), cancel).ConfigureAwait(false);
        return new ToolAnswer(CleanTree(new JsonObject
        {
            ["id"] = sent.Id,
            ["final"] = final,
            ["report"] = report?.DeepClone(),
        }));
    }

    private string? TakeBotBudget()
    {
        lock (_botGate)
        {
            var now = _clock.GetUtcNow();
            while (_botOrders.Count > 0 && _botOrders.Peek() <= now - BotOrderWindow)
            {
                _botOrders.Dequeue();
            }

            if (_botOrders.Count >= BotOrdersPerWindow)
            {
                var free = _botOrders.Peek() + BotOrderWindow;
                return string.Create(CultureInfo.InvariantCulture, $"budget: bot orders: at most {BotOrdersPerWindow} in {BotOrderWindow.TotalMinutes:0} minutes; the next is free at {free.UtcDateTime:HH:mm:ss}Z");
            }

            _botOrders.Enqueue(now);
            return null;
        }
    }

    private void ReleaseBotBudget()
    {
        lock (_botGate)
        {
            // One entry goes back: the budget is the count in the window, so whichever call's stamp is removed, the count is right (the newest is taken, which frees the least).
            var kept = _botOrders.ToArray();
            _botOrders.Clear();
            foreach (var t in kept.Take(kept.Length - 1))
            {
                _botOrders.Enqueue(t);
            }
        }
    }
}

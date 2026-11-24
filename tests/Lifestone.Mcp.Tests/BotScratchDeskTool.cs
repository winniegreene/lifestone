using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.ServerTools;
using Xunit.Abstractions;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// M7 (docs/bot-orders.md section 6): a lead-run tool, not a check (<c>[Trait("Tier", "Tool")]</c>, so no default run picks it up). It writes Koji's picture into <c>&lt;scratch&gt;/desk/</c> with his own writer
/// (<see cref="BotOrderDesk.Picture"/>) from scratch copies of his files, so the MCP can be run over stdio against it while his running client is a build without the desk. Set <see cref="Variable"/> to a folder
/// outside the repository holding:
/// <list type="bullet">
/// <item><c>koji-ledger.json</c> and <c>buffbot-bank.json</c>: copies of his ledger and his bank's notebook (<c>server/runtime/buffbot/</c>);</item>
/// <item><c>items.tsv</c>: his items as last saved, the tab-separated output of a read-only SELECT with the columns guid, wcid, name, stack, burden, value, items_capacity, holder, worn (holder is the container or wielder);</item>
/// <item><c>self.tsv</c>: his level, items_capacity and cell as last saved (a read-only SELECT).</item>
/// </list>
/// His vitals, stage and round are not in those files: the picture says so (vitals null, stage <c>scratch</c>).
/// </summary>
public sealed class BotScratchDeskTool(ITestOutputHelper output)
{
    /// <summary>The scratch folder's variable.</summary>
    public const string Variable = "LIFESTONE_BOT_SCRATCH";

    private sealed class Disk(string root) : IBotDeskFiles
    {
        public IReadOnlyList<string> InboxNames() => [];

        public long InboxSize(string name) => 0;

        public DateTimeOffset InboxWritten(string name) => DateTimeOffset.MinValue;

        public byte[] ReadInbox(string name) => [];

        public void TakeInbox(string name)
        {
        }

        public IReadOnlyList<string> ReportIds() => [];

        public string ReadReport(string id) => string.Empty;

        public void Replace(string path, string text)
        {
            var target = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target + ".tmp", text);
            File.Move(target + ".tmp", target, overwrite: true);
        }
    }

    [BotScratchFact]
    [Trait("Tier", "Tool")]
    public void Write_his_picture_from_scratch_copies_of_his_files()
    {
        var scratch = Environment.GetEnvironmentVariable(Variable)!;
        var ledger = BuffBotLedger.FromJson(File.ReadAllText(Path.Combine(scratch, "koji-ledger.json")));
        var bank = BotBank.FromJson(File.ReadAllText(Path.Combine(scratch, "buffbot-bank.json")));
        var self = Rows(Path.Combine(scratch, "self.tsv")).Single();
        const uint Koji = 0x5000010C;
        var rows = Rows(Path.Combine(scratch, "items.tsv"));
        var packs = rows.Where(r => Guid(r["holder"]) == Koji && r["items_capacity"] != "NULL" && r["worn"] == "0").ToDictionary(r => Guid(r["guid"]));
        var items = rows.Select(r =>
        {
            var guid = Guid(r["guid"]);
            var holder = Guid(r["holder"]);
            var where = r["worn"] == "1" ? BotCarriedWhere.Worn : holder == Koji ? BotCarriedWhere.Main : BotCarriedWhere.Side;
            return new BotCarried(guid, uint.Parse(r["wcid"], CultureInfo.InvariantCulture), r["name"] == "NULL" ? null : r["name"], Int(r["stack"]) ?? 1, where, where == BotCarriedWhere.Side ? holder : 0, packs.ContainsKey(guid), Int(r["burden"]), Int(r["value"]));
        }).ToList();

        // His counts come from his pack, as his brain's Sync does once a second.
        ledger.Tapers = items.Where(i => i.Wcid == BuffBotWire.TaperWcid).Sum(i => i.Stack);
        ledger.Scarabs = items.Where(i => i.Wcid == BuffBotWire.FeeWcid).Sum(i => i.Stack);
        ledger.Pyreals = items.Where(i => i.Wcid == BotKit.PyrealWcid).Sum(i => (long)i.Stack);
        var capacity = Int(self["items_capacity"]) ?? 0;
        var mainItems = items.Count(i => i.Where == BotCarriedWhere.Main);
        var views = new List<BotPackView> { new(0, "main pack", mainItems, capacity) };
        views.AddRange(packs.Values.Select(p => new BotPackView(Guid(p["guid"]), p["name"], items.Count(i => i.Container == Guid(p["guid"])), Int(p["items_capacity"]))));
        var now = DateTimeOffset.UtcNow;
        var snapshot = new BotSnapshot(Koji, "Koji the Enchanter", Int(self["level"]) ?? 0, now, now, "scratch", "Idle", 0, Guid(self["cell"]), double.NaN, false, null, null, null, null, ledger, bank, Math.Max(0, capacity - mainItems), capacity, items, 0, null, "not known: a scratch picture from his saved files, not his live state", views);
        var desk = Path.Combine(scratch, "desk");
        new BotOrderDesk(new Disk(desk), now, w => output.WriteLine("[warn] " + w)).Picture(snapshot);
        output.WriteLine($"[tool] {items.Count} items, {bank.Count} banked, {ledger.Payers.Count} payers: {desk}");
        Assert.True(File.Exists(Path.Combine(desk, BotPicture.StatusFile)));
    }

    private static List<Dictionary<string, string>> Rows(string path)
    {
        var lines = File.ReadAllLines(path).Where(l => l.Length > 0).ToList();
        var head = lines[0].Split('\t');
        return [.. lines.Skip(1).Select(l => head.Zip(l.Split('\t')).ToDictionary(p => p.First, p => p.Second, StringComparer.Ordinal))];
    }

    private static uint Guid(string text) => BotOrders.TryGuid(text, out var g) ? g : 0;

    private static int? Int(string text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;
}

/// <summary>Skips <see cref="BotScratchDeskTool"/> unless its folder is named.</summary>
internal sealed class BotScratchFactAttribute : FactAttribute
{
    public BotScratchFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(BotScratchDeskTool.Variable)))
        {
            Skip = $"the scratch desk tool: set {BotScratchDeskTool.Variable} to a folder of copies of his files (a lead-run tool, Tier=Tool)";
        }
    }
}

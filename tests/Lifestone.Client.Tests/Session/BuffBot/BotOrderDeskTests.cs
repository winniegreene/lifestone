using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M7 (docs/bot-orders.md section 2): Koji's desk over files held in memory. Every file gets a report: refused by name (a bad name is set aside unread), taken now (ping, credit), or waiting for him to be free (drop, give) until its
/// take-by. A duplicate id acts once; a restart answers what was running; a file the disk will not give up is tried on later polls and then refused by name. The inventory file is written only when what he carries changes.
/// </summary>
public sealed class BotOrderDeskTests
{
    private const uint Koji = 0x5000010C;
    private static readonly DateTimeOffset Start = new(2026, 11, 22, 13, 0, 0, TimeSpan.Zero);

    private sealed class Files : IBotDeskFiles
    {
        public Dictionary<string, (byte[] Bytes, DateTimeOffset Written)> Inbox { get; } = new(StringComparer.Ordinal);

        public List<string> Taken { get; } = [];

        public Dictionary<string, string> Written { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Locked { get; } = new(StringComparer.Ordinal);

        public int Replaces { get; private set; }

        public void Drop(string name, string text, DateTimeOffset? written = null) => Inbox[name] = (Encoding.UTF8.GetBytes(text), written ?? Start.AddSeconds(1));

        public JsonNode Report(string id) => JsonNode.Parse(Written["outbox/" + id + ".json"])!;

        public IReadOnlyList<string> InboxNames() => [.. Inbox.Keys];

        public long InboxSize(string name) => Inbox[name].Bytes.Length;

        public DateTimeOffset InboxWritten(string name) => Inbox[name].Written;

        public byte[] ReadInbox(string name) => Locked.Contains(name) ? throw new IOException("in use") : Inbox[name].Bytes;

        public void TakeInbox(string name)
        {
            Inbox.Remove(name);
            Taken.Add(name);
        }

        public IReadOnlyList<string> ReportIds() => [.. Written.Keys.Where(k => k.StartsWith("outbox/", StringComparison.Ordinal)).Select(k => k["outbox/".Length..^".json".Length])];

        public string ReadReport(string id) => Written["outbox/" + id + ".json"];

        public void Replace(string path, string text)
        {
            Replaces++;
            Written[path] = text;
        }
    }

    private static string Order(string kind, string? args, string id, int expires = 120, string guard = "0x5000010C") =>
        BotOrdersTests.Order(kind, args, id: id, expires: expires, guard: guard, why: kind == "ping" ? string.Empty : "a test");

    [Fact]
    public void A_ping_and_a_credit_are_handed_over_now_a_drop_waits_and_each_report_is_written_before_its_file_is_taken()
    {
        var files = new Files();
        var desk = new BotOrderDesk(files, Start, _ => { });
        files.Drop("2-mcp-2-9.json", Order("credit", """{"character":"Qwinnie","count":2}""", "mcp-2-9"));
        files.Drop("1-mcp-1-9.json", Order("ping", null, "mcp-1-9", guard: string.Empty));
        files.Drop("3-mcp-3-9.json", Order("drop", """{"item":"0x80001001"}""", "mcp-3-9"));

        var now = desk.Poll(Start.AddSeconds(2), Koji);
        Assert.Equal(["mcp-1-9", "mcp-2-9"], now.Select(o => o.Id)); // in the sequence's order, not the listing's
        Assert.Equal(1, desk.Waiting);
        Assert.Equal(("running", "waiting"), (files.Report("mcp-3-9")["state"]!.GetValue<string>(), files.Report("mcp-3-9")["name"]!.GetValue<string>()));
        Assert.Empty(files.Taken); // nothing is taken before it ends
        Assert.Empty(desk.Poll(Start.AddSeconds(3), Koji)); // read once

        desk.End(now[0], BotOrderStates.Done, "pong", "open", Start.AddSeconds(2));
        Assert.Equal(["1-mcp-1-9.json"], files.Taken);
        var drop = desk.Next(Start.AddSeconds(4))!;
        Assert.Equal(("mcp-3-9", "mcp-3-9"), (drop.Id, desk.InHand!.Id));
        desk.End(drop, BotOrderStates.Done, "dropped", "it left his pack", Start.AddSeconds(5), [new("stack_after", 0)]);
        Assert.Null(desk.InHand);
        Assert.Equal(0, files.Report("mcp-3-9")["evidence"]!["stack_after"]!.GetValue<int>());
        Assert.Contains("3-mcp-3-9.json", files.Taken);
    }

    [Fact]
    public void Each_bad_file_is_refused_by_name_and_taken()
    {
        var files = new Files();
        var desk = new BotOrderDesk(files, Start, _ => { });
        files.Drop("4-mcp-4-9.json", Order("credit", """{"character":"Q","count":1}""", "mcp-4-9", guard: "0x50000A12"));
        files.Drop("5-mcp-5-9.json", Order("ping", null, "mcp-5-9", guard: string.Empty), Start.AddSeconds(-1));
        files.Drop("6-mcp-6-9.json", Order("ping", null, "mcp-6-0", guard: string.Empty));
        files.Drop("7-mcp-7-9.json", Order("credit", """{"character":"Q","count":1}""", "mcp-7-9", expires: 5));
        files.Drop("8-mcp-8-9.json", new string(' ', (int)BotOrderDesk.MaxOrderBytes + 1));
        files.Drop("9-mcp-9-9.json", Order("destroy", null, "mcp-9-9"));
        files.Drop("notes.json", "{}");

        Assert.Empty(desk.Poll(Start.AddSeconds(30), Koji));
        Assert.Equal("wrong-character", files.Report("mcp-4-9")["name"]!.GetValue<string>());
        Assert.Equal("restarted", files.Report("mcp-5-9")["name"]!.GetValue<string>());
        Assert.Equal("id-mismatch", files.Report("mcp-6-9")["name"]!.GetValue<string>());
        Assert.Equal(("expired", "expired"), (files.Report("mcp-7-9")["state"]!.GetValue<string>(), files.Report("mcp-7-9")["name"]!.GetValue<string>()));
        Assert.Equal("too-large", files.Report("mcp-8-9")["name"]!.GetValue<string>());
        Assert.Equal("unknown-kind", files.Report("mcp-9-9")["name"]!.GetValue<string>());
        Assert.Empty(files.Inbox); // every one taken, the badly named one unread
        Assert.Contains("notes.json", files.Taken);
    }

    [Fact]
    public void A_duplicate_id_acts_once_and_more_than_the_waiting_cap_is_refused_queue_full()
    {
        var files = new Files();
        var desk = new BotOrderDesk(files, Start, _ => { });
        files.Drop("1-mcp-1-9.json", Order("ping", null, "mcp-1-9", guard: string.Empty));
        var first = desk.Poll(Start.AddSeconds(2), Koji).Single();
        desk.End(first, BotOrderStates.Done, "pong", "open", Start.AddSeconds(2));
        files.Drop("2-mcp-1-9.json", Order("ping", null, "mcp-1-9", guard: string.Empty));
        Assert.Empty(desk.Poll(Start.AddSeconds(3), Koji));
        Assert.Contains("2-mcp-1-9.json", files.Taken);

        for (var i = 0; i <= BotOrderDesk.MaxWaiting; i++)
        {
            files.Drop($"{10 + i}-mcp-d{i}-9.json", Order("drop", """{"item":"0x80001001"}""", $"mcp-d{i}-9"));
        }

        desk.Poll(Start.AddSeconds(4), Koji);
        Assert.Equal(BotOrderDesk.MaxWaiting, desk.Waiting);
        Assert.Equal("queue-full", files.Report($"mcp-d{BotOrderDesk.MaxWaiting}-9")["name"]!.GetValue<string>());
    }

    [Fact]
    public void A_waiting_order_past_its_take_by_ends_expired_and_the_close_ends_the_rest_and_a_restart_answers_what_was_running()
    {
        var files = new Files();
        var desk = new BotOrderDesk(files, Start, _ => { });
        files.Drop("1-mcp-1-9.json", Order("drop", """{"item":"0x80001001"}""", "mcp-1-9", expires: 10));
        files.Drop("2-mcp-2-9.json", Order("give", """{"item":"0x80001001","character":"Q"}""", "mcp-2-9", expires: 600));
        desk.Poll(Start.AddSeconds(2), Koji);

        var next = desk.Next(Start.AddSeconds(20))!; // the first is past its take-by
        Assert.Equal("mcp-2-9", next.Id);
        Assert.Equal(("expired", "expired"), (files.Report("mcp-1-9")["state"]!.GetValue<string>(), files.Report("mcp-1-9")["name"]!.GetValue<string>()));

        desk.Close("the brain stopped", Start.AddSeconds(21));
        Assert.Equal(("failed", "closed"), (files.Report("mcp-2-9")["state"]!.GetValue<string>(), files.Report("mcp-2-9")["name"]!.GetValue<string>()));
        Assert.True(desk.Closed);

        files.Written["outbox/mcp-9-9.json"] = new BotOrderReport("mcp-9-9", "drop", BotOrderStates.Running, "acting", "x", Start).ToJson();
        var after = new BotOrderDesk(files, Start.AddMinutes(5), _ => { });
        Assert.Equal(1, after.Recover(Start.AddMinutes(5)));
        Assert.Equal(("refused", "restarted"), (files.Report("mcp-9-9")["state"]!.GetValue<string>(), files.Report("mcp-9-9")["name"]!.GetValue<string>()));
    }

    [Fact]
    public void A_file_the_disk_holds_is_read_on_a_later_poll_and_after_its_tries_is_refused_unreadable()
    {
        var files = new Files();
        var warned = new List<string>();
        var desk = new BotOrderDesk(files, Start, warned.Add);
        files.Drop("1-mcp-1-9.json", Order("ping", null, "mcp-1-9", guard: string.Empty));
        files.Locked.Add("1-mcp-1-9.json");
        Assert.Empty(desk.Poll(Start.AddSeconds(2), Koji));
        Assert.Single(warned); // named once, not once a poll
        files.Locked.Clear();
        Assert.Equal("mcp-1-9", desk.Poll(Start.AddSeconds(3), Koji).Single().Id); // not a duplicate of itself

        files.Drop("2-mcp-2-9.json", Order("ping", null, "mcp-2-9", guard: string.Empty));
        files.Locked.Add("2-mcp-2-9.json");
        for (var i = 0; i < BotOrderDesk.FileTries; i++)
        {
            desk.Poll(Start.AddSeconds(4 + i), Koji);
        }

        Assert.Equal("unreadable", files.Report("mcp-2-9")["name"]!.GetValue<string>());
    }

    [Fact]
    public void The_inventory_is_written_when_what_he_carries_changes_and_the_status_names_its_version()
    {
        var files = new Files();
        var desk = new BotOrderDesk(files, Start, _ => { });
        var ledger = new BuffBotLedger { Tapers = 300, Scarabs = 2, Pyreals = 1000 };
        ledger.AddCredit(0x50000A12, "Qwinnie");
        var bank = new BotBank();
        bank.Deposit(0x50000A12, "Qwinnie", 0x80002002, 1234, "Reed Shark Hide Shoes", new DateTime(2026, 11, 22, 6, 51, 0, DateTimeKind.Utc));
        IReadOnlyList<BotCarried> items = [new(0x80002002, 1234, "Reed Shark Hide Shoes", 1, BotCarriedWhere.Main, 0, false, 200, 5000)];
        var snapshot = new BotSnapshot(Koji, "Koji the Enchanter", 196, Start, Start, "idle", "Idle", 3, 0xA9B40031, double.NaN, new BotVital(400, 400), null, new BotVital(10, 900), null, ledger, bank, 90, 102, items, 0, null);

        desk.Picture(snapshot);
        desk.Picture(snapshot with { AtUtc = Start.AddSeconds(2), Stage = "round" });
        Assert.Equal(1, desk.InventoryVersion);
        Assert.Equal(3, files.Replaces); // the inventory once, the status twice
        desk.Picture(snapshot with { Items = [] });
        Assert.Equal(2, desk.InventoryVersion);

        var status = JsonNode.Parse(files.Written[BotPicture.StatusFile])!;
        Assert.Equal(Environment.ProcessId, status["process_id"]!.GetValue<int>());
        Assert.Equal(0, status["ledger"]!["opening_tapers"]!.GetValue<int>()); // the saved ledger's 300 is stale
        Assert.Equal(BotKit.NoteCount, status["ledger"]!["kit_notes_target"]!.GetValue<int>());
        Assert.Equal(0, status["ledger"]!["kit_notes"]!.GetValue<int>());
        var stocked = snapshot with { Items = [new BotCarried(1, BotKit.NoteWcid, "Note", BotKit.NoteCount, BotCarriedWhere.Main, 0, false, 0, 0)] };
        var picture = JsonNode.Parse(BotPicture.Status(stocked, true, null, 3))!;
        Assert.Equal(BotKit.NoteCount, picture["ledger"]!["kit_notes"]!.GetValue<int>());
        var newDesk = new BotOrderDesk(files, Start, _ => { });
        var tapers = new BotCarried(2, BuffBotWire.TaperWcid, "Taper", BuffBotWire.RestockTo, BotCarriedWhere.Main, 0, false, 0, 0);
        newDesk.Picture(stocked with { Items = [tapers] });
        newDesk.Picture(stocked with { Items = [tapers with { Stack = tapers.Stack - 1 }] });
        var afterCast = JsonNode.Parse(files.Written[BotPicture.StatusFile])!;
        Assert.Equal(BuffBotWire.RestockTo, afterCast["ledger"]!["opening_tapers"]!.GetValue<int>());
        Assert.True(status["desk"]!["open"]!.GetValue<bool>());
        Assert.Equal(2, status["pack"]!["inventory_version"]!.GetValue<long>());
        Assert.Null(status["place"]!["metres_off_post"]); // no position read: null, never NaN
        Assert.Null(status["vitals"]!["stamina"]);
        Assert.Equal(("Qwinnie", 1), (status["ledger"]!["payers"]![0]!["name"]!.GetValue<string>(), status["ledger"]!["payers"]![0]!["credits"]!.GetValue<int>()));
        Assert.Equal(1, status["bank"]!["by_giver"]![0]!["pieces"]!.GetValue<int>());

        desk.Picture(snapshot);
        var inventory = JsonNode.Parse(files.Written[BotPicture.InventoryFile])!;
        var shoes = inventory["items"]![0]!;
        Assert.Equal(("0x80002002", "banked", 1, "Qwinnie"), (shoes["guid"]!.GetValue<string>(), shoes["kind"]!.GetValue<string>(), shoes["banked"]!["number"]!.GetValue<int>(), shoes["banked"]!["giver"]!.GetValue<string>()));

        desk.Close("the run's time is up", Start.AddSeconds(9));
        desk.Picture(snapshot, "the run's time is up");
        var closed = JsonNode.Parse(files.Written[BotPicture.StatusFile])!;
        Assert.Equal((false, "the run's time is up"), (closed["desk"]!["open"]!.GetValue<bool>(), closed["desk"]!["closed_why"]!.GetValue<string>()));
        Assert.Empty(desk.Poll(Start.AddSeconds(10), Koji)); // a closed desk reads nothing
    }
}

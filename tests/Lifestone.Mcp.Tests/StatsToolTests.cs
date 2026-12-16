using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Stats;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The worked-out tools: <c>stats</c> sums the event stream and the status into counts, rates, ETAs and ages, and <c>storage</c> lists the
/// villa chests (a house sheet the test answers as the desk) and Koji's banked pieces for her. The events are hand-written in the desk's shape.
/// </summary>
public sealed class StatsToolTests : IDisposable
{
    private const long Boot = 1_795_520_000_000; // 2026-11-24T11:33:20Z
    private const long EarlierBoot = 1_795_500_000_000;
    private static readonly DateTimeOffset BootAt = DateTimeOffset.FromUnixTimeMilliseconds(Boot);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-stats-" + Guid.NewGuid().ToString("N"));
    private readonly List<IDisposable> _owned = [];

    public StatsToolTests() => Directory.CreateDirectory(Path.Combine(_dir, "run"));

    public void Dispose()
    {
        _owned.ForEach(d => d.Dispose());
        Directory.Delete(_dir, recursive: true);
    }

    private string RunDir => Path.Combine(_dir, "run");

    [Fact]
    public void Two_hours_of_one_boot_sum_the_closed_cycles_the_rises_and_the_levels_and_leave_the_earlier_boot_out()
    {
        var now = BootAt.AddHours(2);
        var stats = Compute(Status(level: 79, toNext: 6_000_000, target: 80), "boot", now);

        Assert.Equal(7200, stats["window"]!["elapsed_s"]!.GetValue<double>());
        Assert.Equal("2h00m", stats["window"]!["elapsed"]!.GetValue<string>());
        var counts = stats["counts"]!;
        Assert.Equal(300, counts["kills"]!.GetValue<long>()); // 120 + 180; the earlier boot's 999 is out
        Assert.Equal(12_000_000, counts["xp_gained"]!.GetValue<long>());
        Assert.Equal(1, counts["deaths"]!.GetValue<long>());
        Assert.Equal(3, counts["trips"]!.GetValue<long>()); // 0 to 1, then a rung move's reset (1 to 0 is no fall), then 0 to 2
        Assert.Equal(1, counts["levels_gained"]!.GetValue<long>());
        Assert.StartsWith("closed cycles only", counts["covers"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(1800, counts["open_cycle_s"]!.GetValue<double>()); // the last cycle ended at 1:30

        var rates = stats["rates_per_hour"]!;
        Assert.Equal(150, rates["kills"]!.GetValue<double>());
        Assert.Equal(6_000_000, rates["xp"]!.GetValue<double>());

        // 6M XP left at 6M an hour is 60 minutes; the level-up came at 1:00, an hour after the one before it (in the earlier boot's events).
        var level = stats["level"]!;
        Assert.Equal(60, level["eta_next"]!["minutes_at_window_rate"]!.GetValue<double>());
        Assert.Equal(3600, level["seconds_at_this_level"]!.GetValue<double>());
        var row = level["history"]!.AsArray().Single()!;
        Assert.Equal(79, row["level"]!.GetValue<long>());
        Assert.Equal(60, row["minutes_since_previous_level"]!.GetValue<double>());
        Assert.Equal(1800, stats["ages_s"]!["last_cycle_end"]!.GetValue<double>());
        Assert.Equal(50, stats["vitals_pct"]!["health"]!.GetValue<double>());
    }

    [Fact]
    public void Under_a_minute_of_window_gives_no_rate_and_no_eta()
    {
        var stats = Compute(Status(level: 79, toNext: 6_000_000, target: 80), "boot", BootAt.AddSeconds(30));
        Assert.Null(stats["rates_per_hour"]!["xp"]);
        Assert.Null(stats["level"]!["eta_next"]!["minutes_at_window_rate"]);
    }

    [Fact]
    public void The_run_block_when_present_replaces_the_cycle_sums_and_the_target_takes_xp_to_target()
    {
        var status = Status(level: 78, toNext: 6_000_000, target: 80);
        status["xp"]!["to_target"] = 18_000_000;
        status["pyreals"] = 15_000;
        status["run_tally"] = new JsonObject { ["started_utc"] = "2026-11-24T11:33:20Z", ["kills"] = 333, ["xp_gained"] = 18_000_000, ["deaths"] = 2, ["pyreals_start"] = 10_000, ["last_kill_utc"] = "2026-11-24T13:33:10Z" };
        var stats = Compute(status, "run", BootAt.AddHours(2));

        Assert.Equal(333, stats["counts"]!["kills"]!.GetValue<long>());
        Assert.Equal(18_000_000, stats["counts"]!["xp_gained"]!.GetValue<long>());
        Assert.Equal(2, stats["counts"]!["deaths"]!.GetValue<long>());
        Assert.Equal(5_000, stats["counts"]!["pyreals_gained"]!.GetValue<long>());
        Assert.Null(stats["counts"]!["open_cycle_s"]);
        Assert.Equal(120, stats["level"]!["eta_target"]!["minutes_at_window_rate"]!.GetValue<double>()); // 18M at 9M an hour
        Assert.Equal(10, stats["ages_s"]!["last_kill"]!.GetValue<double>());
        Assert.StartsWith("status.run_tally", stats["sources"]!["kills"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("hours", 3d, null, 3, 999 + 300)] // every boot in the last 3 h
    [InlineData("since", null, "2026-11-24T12:33:20Z", 1, 180)] // from 1:00 after the boot: only the second cycle
    public void Hours_and_since_windows_cross_boots(string window, double? hours, string? since, int cycles, long kills)
    {
        var now = BootAt.AddHours(2);
        var (w, refusal) = RunStats.Resolve(window, Status(79, 1, 80), now, hours, since is null ? null : DateTimeOffset.Parse(since, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Null(refusal);
        var stats = RunStats.Compute(Events(), Status(79, 1, 80), w!, now, null, null);
        Assert.Equal(cycles, stats["counts"]!["cycles_ended"]!.GetValue<int>());
        Assert.Equal(kills, stats["counts"]!["kills"]!.GetValue<long>());
    }

    [Theory]
    [InlineData(37, "37s")]
    [InlineData(2460, "41m")]
    [InlineData(11_520, "3h12m")]
    public void A_span_reads_as_hours_and_minutes(double seconds, string text) => Assert.Equal(text, RunStats.Span(seconds));

    [Theory]
    [InlineData(950, "950")]
    [InlineData(812_345, "812k")]
    [InlineData(14_200_000, "14.2M")]
    public void A_big_number_reads_short(long n, string text) => Assert.Equal(text, RunStats.Big(n));

    [Fact]
    public async Task The_digest_carries_a_stats_line_and_the_tool_answers_without_the_recent_probe()
    {
        WriteRun(Status(79, 6_000_000, 80));
        var clock = new TestClock(BootAt.AddHours(2));
        var tools = Tools(clock);

        var digest = (await tools.All.Single(t => t.Name == "digest").Run(new JsonObject(), CancellationToken.None)).Body!.GetValue<string>();
        Assert.Contains("stats elapsed=2h00m kills=300 kph=150 xp=12M xph=6M next_eta_min=60", digest, StringComparison.Ordinal);

        var answer = await tools.All.Single(t => t.Name == "stats").Run(new JsonObject { ["recent"] = false }, CancellationToken.None);
        Assert.Null(answer.Refusal);
        Assert.Null(answer.Body!["recent_15m"]);
        Assert.False(Directory.Exists(Path.Combine(RunDir, "inbox"))); // no probe was sent
    }

    [Theory]
    [InlineData("""{"window":"week"}""", "bad-args")]
    [InlineData("""{"window":"hours"}""", "bad-args")]
    [InlineData("""{"window":"since","since_utc":"yesterday"}""", "bad-time")]
    [InlineData("""{"recent":"no"}""", "bad-args")]
    public async Task A_bad_window_is_refused_by_name(string json, string token)
    {
        WriteRun(Status(79, 1, 80));
        var answer = await Tools(new TestClock(BootAt.AddHours(2))).All.Single(t => t.Name == "stats").Run(JsonNode.Parse(json)!.AsObject(), CancellationToken.None);
        Assert.StartsWith(token, answer.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Storage_lists_the_seen_chests_items_and_kojis_pieces_for_her_alone_with_the_pins_marked()
    {
        var status = Status(79, 1, 80);
        status["queue"] = new JsonObject { ["policy"] = new JsonObject { ["pins"] = new JsonArray(new JsonObject { ["guid"] = "0x80000002" }) } };
        WriteRun(status);
        var bot = Path.Combine(_dir, "bot");
        Directory.CreateDirectory(bot);
        File.WriteAllText(Path.Combine(bot, "inventory.json"), """
            {"v":1,"at_utc":"2026-11-24T13:33:00Z","version":3,"items":[
              {"guid":"0x80000010","name":"Acid Sceptre","wcid":29259,"stack":1,"kind":"banked","banked":{"number":55,"giver":"Test Mage","giver_guid":"0x50000A12","given_utc":"2026-11-24T13:23:20Z"}},
              {"guid":"0x80000011","name":"Ring","wcid":624,"stack":1,"kind":"banked","banked":{"number":3,"giver":"Someone Else","giver_guid":"0x50000B00","given_utc":"2026-11-24T12:00:00Z"}},
              {"guid":"0x80000012","name":"Prismatic Taper","wcid":20631,"stack":100,"kind":"material"}]}
            """);
        var clock = new TestClock(BootAt.AddHours(2));
        var run = new RunFolder(RunDir); // the real clock: the probe waits for the test's answer (a test clock would run its 10 s out at once)
        var botFolder = new BotFolder(bot, clock);
        _owned.Add(run);
        _owned.Add(botFolder);
        var tools = new McpTools(run, null, new Redactor(), McpRole.Observer, clock, botFolder);

        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var call = tools.All.Single(t => t.Name == "storage").Run(new JsonObject(), cancel.Token);
        await AnswerOneSheet("house", """
            {"section":"house","status":"owned","house_id":1423,"chests":[
              {"guid":"0x7A000001","seen":true,"last_seen_utc":"2026-11-24T13:13:20Z","note":null,"items":[
                {"guid":"0x80000001","name":"Gold Ring","wcid":621,"count":1,"quest":null},
                {"guid":"0x80000002","name":"Amuli Coat","wcid":6046,"count":1,"quest":null,"piece":{"guid":"0x80000002","name":"Amuli Coat","coverage":["chest"],"icon":null,"examined":true,"al":{"base":244,"now":null},"protections":{"slash":1},"spells":["Frost Bane VI"]}}]},
              {"guid":"0x7A000002","seen":false,"last_seen_utc":null,"note":"not seen","items":null}]}
            """, cancel.Token);
        var answer = await call;

        Assert.Null(answer.Refusal);
        var items = answer.Body!["items"]!.AsArray().Select(i => i!.AsObject()).ToList();
        Assert.Equal(["Gold Ring", "Amuli Coat", "Acid Sceptre"], items.Select(i => i["name"]!.GetValue<string>()));
        Assert.Equal(["villa", "villa", "koji"], items.Select(i => i["where"]!.GetValue<string>()));
        Assert.Equal([false, true, false], items.Select(i => i["pinned"]!.GetValue<bool>()));
        Assert.Equal(1200, items[0]["seen_ago_s"]!.GetValue<double>());
        Assert.Equal(600, items[2]["given_ago_s"]!.GetValue<double>());
        Assert.Equal(55, items[2]["number"]!.GetValue<int>());
        Assert.Contains("1 not seen", answer.Body!["notes"]!["villa"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal([false, true, false], items.Select(i => i["examined"]!.GetValue<bool>())); // the ring's house row has no piece; the sceptre was not appraised
        Assert.Equal(244, items[1]["al"]!["base"]!.GetValue<int>());
        Assert.Equal(["chest"], items[1]["coverage"]!.AsArray().Select(c => c!.GetValue<string>()));
    }

    [Fact]
    public void A_piece_koji_appraised_reads_as_the_pages_card_with_its_protections_under_the_armour_sheets_names()
    {
        var item = JsonNode.Parse("""
            {"guid":"0x80000778","name":"Amuli Coat","appraised":true,"stats":{"armor_level":244,"spells":[{"id":1528,"name":"Frost Bane VI"},{"id":2542,"name":null}],
              "protections":{"slashing":1,"piercing":1.1,"bludgeoning":1,"cold":0.4,"fire":0.4,"acid":0.6,"nether":1,"lightning":0.4}}}
            """)!.AsObject();
        var row = McpTools.WithBotStats(item, []);
        Assert.True(row["examined"]!.GetValue<bool>());
        Assert.Equal(244, row["al"]!["base"]!.GetValue<double>());
        Assert.Equal(["slash", "pierce", "bludgeon", "fire", "cold", "acid", "electric"], row["protections"]!.AsObject().Select(p => p.Key)); // nether left out, as the armour sheet leaves it
        Assert.Equal(0.4, row["protections"]!["electric"]!.GetValue<double>());
        Assert.Equal(["Frost Bane VI", "Spell 2542"], row["spells"]!.AsArray().Select(n => n!.GetValue<string>()));

        var ring = McpTools.WithBotStats(JsonNode.Parse("""{"appraised":true,"stats":{"armor_level":null,"spells":[],"protections":{"slashing":1}}}""")!.AsObject(), []);
        Assert.Equal((true, null, null), (ring["examined"]!.GetValue<bool>(), ring["al"], ring["protections"])); // no armour level: no protections either
        var unread = McpTools.WithBotStats(JsonNode.Parse("""{"appraised":false}""")!.AsObject(), []);
        Assert.Equal((false, null, null), (unread["examined"]!.GetValue<bool>(), unread["al"], unread["spells"]));

        Assert.Equal((null, null), (row["lore_needed"], unread["lore_needed"]));
        var lore = McpTools.WithBotStats(JsonNode.Parse("""{"appraised":true,"stats":{"arcane_lore":269,"spells":[]}}""")!.AsObject(), []);
        Assert.Equal(269, lore["lore_needed"]!.GetValue<double>());

        // His record of the object itself places the piece and gives its icon, appraised or not.
        var placed = McpTools.WithBotStats(JsonNode.Parse("""{"valid_locations":1,"priority":16384,"icon":{"id":100663297},"appraised":true,"stats":{"spells":[{"id":1311,"name":"Armor Self V"}]}}""")!.AsObject(), []);
        Assert.Equal(("HeadWear", """{"id":100663297}""", "[1311]"), (placed["slot"]!.GetValue<string>(), placed["icon"]!.ToJsonString(), placed["spell_ids"]!.ToJsonString()));
        Assert.Equal(["head"], placed["coverage"]!.AsArray().Select(c => c!.GetValue<string>()));
        var ringUnread = McpTools.WithBotStats(JsonNode.Parse("""{"valid_locations":786432,"priority":0,"appraised":false}""")!.AsObject(), []);
        Assert.Equal(("FingerWearLeft|FingerWearRight", "[]"), (ringUnread["slot"]!.GetValue<string>(), ringUnread["coverage"]!.ToJsonString()));
        Assert.Equal((false, false), (unread.ContainsKey("slot"), unread.ContainsKey("coverage"))); // an older picture of his names no slot: none is claimed
    }

    [Fact]
    public async Task The_away_sheet_sends_her_game_kojis_record_of_each_piece_held_for_her_and_answers_what_it_judged()
    {
        WriteRun(Status(79, 1, 80));
        var bot = Path.Combine(_dir, "bot");
        Directory.CreateDirectory(bot);
        var inventory = Path.Combine(bot, "inventory.json");
        var clock = new TestClock(BootAt.AddHours(2));
        var run = new RunFolder(RunDir); // the real clock: the probe waits for the test's answer
        var folder = new BotFolder(bot, clock);
        _owned.Add(run);
        _owned.Add(folder);
        var sheet = new McpTools(run, null, new Redactor(), McpRole.Observer, clock, folder).All.Single(t => t.Name == "sheet");
        var away = new JsonObject { ["section"] = "away" };

        // Nothing held for her: an empty sheet, and her game is not asked.
        File.WriteAllText(inventory, """{"v":1,"items":[{"guid":"0x80000011","name":"Ring","kind":"banked","banked":{"number":3,"giver_guid":"0x50000B00"}}]}""");
        var none = await sheet.Run(away.DeepClone().AsObject(), CancellationToken.None);
        Assert.Equal((null, "[]"), (none.Refusal, none.Body!["pieces"]!.ToJsonString()));
        Assert.False(Directory.Exists(Path.Combine(RunDir, "inbox")));

        File.WriteAllText(inventory, """
            {"v":1,"items":[
              {"guid":"0x80004B92","name":"Beret","kind":"banked","item_type":2,"valid_locations":1,"priority":16384,"banked":{"number":22,"giver_guid":"0x50000A12"},"appraised":true,
               "stats":{"success":true,"appraisal_seq":3,"armor_level":220,"spells":[{"id":1311,"name":"Armor Self V"}],
                 "protections":{"slashing":1.2,"piercing":0.8,"bludgeoning":1,"cold":0.5,"fire":0.5,"acid":0.3,"nether":1,"lightning":0.8},
                 "raw":{"ints":{"28":220,"109":269},"int64s":{},"bools":{},"floats":{},"strings":{"16":"Beret of Armor"},"data_ids":{},"spell_book":[1311]}}},
              {"guid":"0x80000011","name":"Ring","kind":"banked","banked":{"number":3,"giver_guid":"0x50000B00"}}]}
            """);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var call = sheet.Run(away.DeepClone().AsObject(), cancel.Token);
        var sent = await AnswerOneSheet("away", """{"v":1,"section":"away","pieces":[{"guid":"0x80004B92","examined":true,"slot":"HeadWear","wearable":{"ok":true}}]}""", cancel.Token);
        var answer = await call;

        Assert.Null(answer.Refusal);
        Assert.True(answer.Body!["pieces"]![0]!["wearable"]!["ok"]!.GetValue<bool>());

        var piece = Assert.Single(sent["pieces"]!.AsArray())!.AsObject(); // hers alone
        Assert.Equal(("0x80004B92", "Beret", 2, 1, 16384), (piece["guid"]!.GetValue<string>(), piece["name"]!.GetValue<string>(), piece["item_type"]!.GetValue<int>(), piece["valid_locations"]!.GetValue<int>(), piece["priority"]!.GetValue<int>()));
        Assert.Equal(["ints", "bools", "floats", "spell_book"], piece["stats"]!["raw"]!.AsObject().Select(t => t.Key)); // the texts stay behind
        var read = BotItemStats.Read(piece["stats"]!.AsObject(), 0x80004B92)!;
        Assert.Equal((220, 269, 1311u), (read.ArmorLevel, read.Ints[109], Assert.Single(read.SpellBook)));

        // Her game not running: refused by name before any order.
        var later = new McpTools(run, null, new Redactor(), McpRole.Observer, new TestClock(BootAt.AddHours(5)), folder).All.Single(t => t.Name == "sheet");
        Assert.StartsWith("offline:", (await later.Run(away.DeepClone().AsObject(), CancellationToken.None)).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void Many_pieces_go_to_her_game_in_orders_each_under_the_size_her_desk_takes()
    {
        var spells = new JsonArray([.. Enumerable.Range(1000, 400).Select(i => (JsonNode?)JsonValue.Create(i))]);
        var items = Enumerable.Range(0, 60).Select(i => new JsonObject
        {
            ["guid"] = $"0x8000{i:X4}",
            ["appraised"] = true,
            ["stats"] = new JsonObject { ["success"] = true, ["raw"] = new JsonObject { ["ints"] = new JsonObject(), ["spell_book"] = spells.DeepClone() } },
        }).ToList();

        var batches = McpTools.AwayBatches(items);

        Assert.True(batches.Count > 1);
        Assert.All(batches, b => Assert.InRange(b.ToJsonString().Length, 1, McpTools.AwayOrderChars + 1));
        Assert.Equal(items.Select(i => i["guid"]!.GetValue<string>()), batches.SelectMany(b => b).Select(p => p!["guid"]!.GetValue<string>()));
    }

    [Fact]
    public async Task The_examine_sheet_of_a_piece_koji_holds_for_her_is_the_item_windows_lines_from_his_appraisal_and_sends_no_probe()
    {
        var (tools, bot) = OwnerWithKoji();
        File.WriteAllText(Path.Combine(bot, "inventory.json"), """
            {"v":1,"version":1,"items":[
              {"guid":"0x80004B92","name":"Beret","wcid":28605,"stack":1,"kind":"banked","banked":{"number":22,"giver_guid":"0x50000A12","given_utc":"2026-12-08T06:00:00Z"},"appraised":true,
               "stats":{"success":true,"appraisal_seq":3,"armor_level":220,"arcane_lore":269,"spells":[{"id":1311,"name":"Armor Self V"}],
                 "protections":{"slashing":1.2,"piercing":0.8,"bludgeoning":1,"cold":0.5,"fire":0.5,"acid":0.3,"nether":1,"lightning":0.8},
                 "raw":{"ints":{"5":23,"19":6918,"28":220,"105":5,"106":256,"107":694,"108":694,"109":269},"int64s":{},"bools":{},"floats":{},"strings":{"16":"Beret of Armor"},"data_ids":{},"spell_book":[1311]}}},
              {"guid":"0x80004B93","name":"Ring","wcid":624,"stack":1,"kind":"banked","banked":{"number":25,"giver_guid":"0x50000A12","given_utc":"2026-12-08T06:00:00Z"},"appraised":false}]}
            """);
        var examine = tools.All.Single(t => t.Name == "sheet");

        var worn = await examine.Run(new JsonObject { ["section"] = "examine", ["guid"] = "0x80004B92" }, CancellationToken.None);
        Assert.Null(worn.Refusal);
        var sheet = worn.Body!.AsObject();
        Assert.Equal(("koji", "Beret", true, "Koji's bank #22"), (sheet["held_by"]!.GetValue<string>(), sheet["name"]!.GetValue<string>(), sheet["appraised"]!.GetValue<bool>(), sheet["place"]!.GetValue<string>()));
        var lines = sheet["lines"]!.AsArray().Select(l => l!["text"]!.GetValue<string>()).ToList();
        Assert.Equal(["Value: 6,918", "Burden: 23"], lines.Take(2));
        Assert.Contains(lines, l => l.Contains("220", StringComparison.Ordinal)); // the armour level
        Assert.Contains(lines, l => l.Contains("269", StringComparison.Ordinal)); // the Arcane Lore the spells need
        Assert.False(Directory.Exists(Path.Combine(RunDir, "inbox"))); // her game was not asked

        var unread = await examine.Run(new JsonObject { ["section"] = "examine", ["guid"] = "0x80004B93" }, CancellationToken.None);
        Assert.StartsWith("not-appraised:", unread.Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(RunDir, "inbox")));
    }

    [Fact]
    public async Task Storage_of_koji_alone_without_a_bot_folder_says_so_and_sends_no_probe()
    {
        WriteRun(Status(79, 1, 80));
        var answer = await Tools(new TestClock(BootAt)).All.Single(t => t.Name == "storage").Run(new JsonObject { ["where"] = "koji" }, CancellationToken.None);
        Assert.Null(answer.Refusal);
        Assert.Contains("--mcp-bot-dir", answer.Body!["notes"]!["koji"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(RunDir, "inbox")));
    }

    [Fact]
    public async Task A_discard_of_kojis_piece_is_his_own_forced_drop_and_a_piece_in_neither_store_is_refused_before_any_order()
    {
        var (tools, bot) = OwnerWithKoji();
        var call = tools.All.Single(t => t.Name == "storage_order").Run(new JsonObject { ["op"] = "discard", ["items"] = new JsonArray("0x80000010"), ["why"] = "test discard", ["dry_run"] = true }, CancellationToken.None);
        var answer = await call;

        Assert.Null(answer.Refusal);
        var route = answer.Body!["routes"]!.AsArray().Single()!;
        Assert.Equal("bot_order drop", route["route"]!.GetValue<string>());
        var order = JsonNode.Parse(File.ReadAllText(Directory.GetFiles(Path.Combine(bot, "inbox"), "*.json").Single()))!;
        Assert.Equal("drop", order["kind"]!.GetValue<string>());
        Assert.Equal("0x80000010", order["args"]!["item"]!.GetValue<string>());
        Assert.True(order["args"]!["force"]!.GetValue<bool>());
        Assert.True(order["dry_run"]!.GetValue<bool>());

        var missing = await tools.All.Single(t => t.Name == "storage_order").Run(new JsonObject { ["op"] = "retrieve", ["items"] = new JsonArray("0x80000099"), ["why"] = "test" }, CancellationToken.None);
        Assert.StartsWith("not-in-storage: 0x80000099", missing.Refusal, StringComparison.Ordinal);
        var inbox = Path.Combine(RunDir, "inbox");
        Assert.DoesNotContain(Directory.Exists(inbox) ? Directory.GetFiles(inbox, "*.json") : [], f => File.ReadAllText(f).Contains("\"kind\":\"instruct\"", StringComparison.Ordinal)); // only the house sheet's probe
    }

    [Fact]
    public async Task A_retrieve_of_kojis_piece_is_not_routed_and_names_its_todo()
    {
        var (tools, bot) = OwnerWithKoji();
        var answer = await tools.All.Single(t => t.Name == "storage_order").Run(new JsonObject { ["op"] = "retrieve", ["items"] = new JsonArray("0x80000010"), ["why"] = "test" }, CancellationToken.None);
        Assert.Null(answer.Refusal);
        var route = answer.Body!["routes"]!.AsArray().Single()!;
        Assert.Equal("not routed", route["route"]!.GetValue<string>());
        Assert.Contains("TODO(m7-retrieve-koji)", route["answer"]!["refused"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(bot, "inbox")));
    }

    [Theory]
    [InlineData("""{"op":"sell","items":["0x80000010"],"why":"x"}""", "bad-args: op")]
    [InlineData("""{"op":"discard","items":["0x80000010"]}""", "bad-args: why")]
    [InlineData("""{"op":"discard","items":["ring"],"why":"x"}""", "bad-args: items are guids")]
    [InlineData("""{"op":"discard","items":[],"why":"x"}""", "bad-args: items names 1 to 26")]
    [InlineData("""{"op":"discard","items":["0x80000010"],"why":"x","count":2}""", "bad-args")]
    public async Task A_storage_order_that_does_not_read_is_refused_by_name(string json, string token)
    {
        var (tools, _) = OwnerWithKoji();
        var answer = await tools.All.Single(t => t.Name == "storage_order").Run(JsonNode.Parse(json)!.AsObject(), CancellationToken.None);
        Assert.StartsWith(token, answer.Refusal, StringComparison.Ordinal);
    }

    private const string EquippedSheet = """
        {"section":"equipped","equipped":[{"guid":"0x80000021","location":262144,"priority":0,"name":"Iron Ring","wcid":621}]}
        """;

    private const string InventorySheet = """
        {"section":"inventory","lists_complete":true,"pack":[
          {"guid":"0x80000022","container":"0x50000A12","name":"Gnarled Staff","wcid":2547,"stack_size":null,"max_stack":null},
          {"guid":"0x80000021","container":"0x50000A12","name":"Iron Ring","wcid":621,"stack_size":null,"max_stack":null}],
         "side_packs":[{"guid":"0x80000030","name":"Sack","items":[{"guid":"0x80000023","container":"0x80000030","name":"Prismatic Taper","wcid":20631,"stack_size":50,"max_stack":100,"stack":50,"value":500}]}]}
        """;

    [Fact]
    public async Task Storage_where_carried_lists_each_piece_she_carries_once_worn_first_with_its_pack_and_pin()
    {
        var status = Status(79, 1, 80);
        status["queue"] = new JsonObject { ["policy"] = new JsonObject { ["pins"] = new JsonArray(new JsonObject { ["guid"] = "0x80000022" }) } };
        WriteRun(status);
        var run = new RunFolder(RunDir); // the real clock: the probes wait for the test's answers
        _owned.Add(run);
        var tools = new McpTools(run, null, new Redactor(), McpRole.Observer, new TestClock(BootAt.AddHours(2)));

        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var call = tools.All.Single(t => t.Name == "storage").Run(new JsonObject { ["where"] = "carried" }, cancel.Token);
        var desk = PlayDesk(new Dictionary<string, string> { ["equipped"] = EquippedSheet, ["inventory"] = InventorySheet }, null, cancel.Token);
        var answer = await call;
        await cancel.CancelAsync();
        await desk;

        Assert.Null(answer.Refusal);
        var items = answer.Body!["items"]!.AsArray().Select(i => i!.AsObject()).ToList();
        Assert.Equal(
            [("carried", "worn", "0x80000021", "Iron Ring", false), ("carried", "main pack", "0x80000022", "Gnarled Staff", true), ("carried", "side pack 1", "0x80000023", "Prismatic Taper", false)],
            items.Select(i => (i["where"]!.GetValue<string>(), i["place"]!.GetValue<string>(), i["guid"]!.GetValue<string>(), i["name"]!.GetValue<string>(), i["pinned"]!.GetValue<bool>())));
        Assert.Equal("0x80000030", items[2]["pack"]!.GetValue<string>());
        Assert.Equal(50, items[2]["count"]!.GetValue<int>());
        Assert.StartsWith("3 pieces: 1 worn, 1 side packs", answer.Body!["notes"]!["carried"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_discard_of_a_piece_she_carries_is_its_own_instruct_discard_and_a_retrieve_of_one_is_not_routed()
    {
        var status = Status(79, 1, 80);
        status["at_utc"] = SteerJson.Utc(TimeProvider.System.GetUtcNow());
        status["desk"] = new JsonObject { ["open"] = true, ["waiting"] = new JsonArray() };
        status["queue"] = new JsonObject { ["version"] = 3, ["edit_version"] = 2, ["queued_n"] = 0 };
        WriteRun(status);
        var run = new RunFolder(RunDir);
        _owned.Add(run);
        var tools = new McpTools(run, null, new Redactor(), McpRole.Owner);

        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var instructed = new List<JsonElement>();
        var desk = PlayDesk(new Dictionary<string, string> { ["house"] = """{"section":"house","status":"none"}""", ["equipped"] = EquippedSheet, ["inventory"] = InventorySheet }, instructed.Add, cancel.Token);
        var answer = await tools.All.Single(t => t.Name == "storage_order").Run(new JsonObject { ["op"] = "discard", ["items"] = new JsonArray("0x80000022", "0x80000021"), ["why"] = "junk" }, cancel.Token);
        var retrieve = await tools.All.Single(t => t.Name == "storage_order").Run(new JsonObject { ["op"] = "retrieve", ["items"] = new JsonArray("0x80000022"), ["why"] = "back" }, cancel.Token);
        await cancel.CancelAsync();
        await desk;

        Assert.Null(answer.Refusal);
        var route = answer.Body!["routes"]!.AsArray().Single()!; // every piece is carried: no villa route
        Assert.Equal("instruct discard carried", route["route"]!.GetValue<string>());
        Assert.Equal(["0x80000022", "0x80000021"], route["guids"]!.AsArray().Select(g => g!.GetValue<string>()));
        Assert.Equal("accepted", route["answer"]!["name"]!.GetValue<string>());
        var item = Assert.Single(Assert.Single(instructed).GetProperty("items").EnumerateArray());
        Assert.Equal(("discard", "0x80000022,0x80000021"), (item.GetProperty("do").GetString(), item.GetProperty("items").GetString()));

        Assert.Null(retrieve.Refusal);
        var held = retrieve.Body!["routes"]!.AsArray().Single()!;
        Assert.Equal("not routed", held["route"]!.GetValue<string>());
        Assert.StartsWith("carried: she holds it already", held["answer"]!["refused"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Single(instructed); // the retrieve sent nothing
    }

    // Plays the desk for every order until cancelled: a sheet order gets its sheet and a done report; an instruct order is handed to onInstruct (its args) and accepted.
    private async Task PlayDesk(IReadOnlyDictionary<string, string> sheets, Action<JsonElement>? onInstruct, CancellationToken cancel)
    {
        var inbox = Path.Combine(RunDir, "inbox");
        var answered = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            while (true)
            {
                foreach (var file in Directory.Exists(inbox) ? Directory.GetFiles(inbox, "*.json") : [])
                {
                    if (!answered.Add(file))
                    {
                        continue;
                    }

                    var order = SteerOrder.Parse(await DeskFiles.ReadAsync(file, cancel)).Order!;
                    Directory.CreateDirectory(Path.Combine(RunDir, "outbox"));
                    if (order.Kind == SteerKinds.Sheet)
                    {
                        var section = order.Args.GetProperty("section").GetString()!;
                        Directory.CreateDirectory(Path.Combine(RunDir, "sheets"));
                        await File.WriteAllTextAsync(Path.Combine(RunDir, "sheets", section + ".json"), sheets[section], new UTF8Encoding(false), cancel);
                        await File.WriteAllTextAsync(Path.Combine(RunDir, "outbox", order.Id + ".json"), $$"""{"v":1,"id":"{{order.Id}}","kind":"sheet","state":"done","name":"sheet:{{section}}","detail":"sheets/{{section}}.json"}""", new UTF8Encoding(false), cancel);
                    }
                    else
                    {
                        onInstruct?.Invoke(order.Args.Clone());
                        var evidence = new JsonObject { ["items"] = new JsonArray(new JsonObject { ["id"] = order.Id + ".1", ["do"] = "discard", ["state"] = "queued", ["name"] = "queued" }), ["queue_version"] = 4, ["edit_version"] = 2 }.ToJsonString();
                        await File.WriteAllTextAsync(Path.Combine(RunDir, "outbox", order.Id + ".json"), new SteerReport(order.Id, order.Kind, "running", "accepted", string.Empty, BootAt, 1, null, 1, evidence).ToJson(), new UTF8Encoding(false), cancel);
                    }
                }

                await Task.Delay(20, cancel);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    // The owner's tools over a run folder and Koji's desk: he is fresh and holds one piece for her (0x80000010).
    private (McpTools Tools, string Bot) OwnerWithKoji()
    {
        var clock = new TestClock(BootAt.AddHours(2));
        WriteRun(Status(79, 1, 80));
        var bot = Path.Combine(_dir, "bot");
        Directory.CreateDirectory(bot);
        File.WriteAllText(Path.Combine(bot, "status.json"), new JsonObject { ["v"] = 1, ["at_utc"] = SteerJson.Utc(clock.GetUtcNow()), ["desk"] = new JsonObject { ["open"] = true }, ["character"] = new JsonObject { ["guid"] = "0x5000010C", ["name"] = "Koji the Enchanter" }, ["stage"] = "idle" }.ToJsonString());
        File.WriteAllText(Path.Combine(bot, "inventory.json"), """{"v":1,"version":1,"items":[{"guid":"0x80000010","name":"Acid Sceptre","wcid":29259,"stack":1,"kind":"banked","banked":{"number":55,"giver":"Test Mage","giver_guid":"0x50000A12","given_utc":"2026-11-24T13:23:20Z"}}]}""");
        var run = new RunFolder(RunDir, clock);
        var folder = new BotFolder(bot, clock);
        _owned.Add(run);
        _owned.Add(folder);
        return (new McpTools(run, null, new Redactor(), McpRole.Owner, clock, folder), bot);
    }

    private static JsonObject Compute(JsonObject status, string window, DateTimeOffset now)
    {
        var (w, refusal) = RunStats.Resolve(window, status, now, null, null);
        Assert.Null(refusal);
        return RunStats.Compute(Events(), status, w!, now, null, null);
    }

    // The earlier boot: a level-up to 78 an hour before this boot's level-up and a cycle of 999 kills. This boot: a trip, a cycle of
    // 120 kills and 5M XP at 0:45, a death, a level-up at 1:00, a rung move's trip reset, and a cycle of 180 kills and 7M XP at 1:30.
    private static List<StatsEvent> Events() =>
    [
        new(BootAt.AddHours(-1).AddMinutes(30), EarlierBoot, "cycle", "autopilot cycle n=9 state=trip why=none kills=999 xp=1 deaths=0 s=100"),
        new(BootAt, EarlierBoot, "level", "77 to 78"),
        new(BootAt.AddMinutes(10), Boot, "trip", "0 to 1"),
        new(BootAt.AddMinutes(45), Boot, "cycle", "autopilot cycle n=1 state=trip why=none kills=120 xp=5000000 deaths=0 trips=1 s=2700"),
        new(BootAt.AddMinutes(50), Boot, "death", "0 to 1"),
        new(BootAt.AddMinutes(60), Boot, "level", "78 to 79"),
        new(BootAt.AddMinutes(61), Boot, "trip", "1 to 0"),
        new(BootAt.AddMinutes(70), Boot, "trip", "0 to 2"),
        new(BootAt.AddMinutes(90), Boot, "cycle", "autopilot cycle n=2 state=trip why=none kills=180 xp=7000000 deaths=1 s=2700"),
        new(BootAt.AddMinutes(91), Boot, "cycle", "autopilot done ok=yes cycles=2 stop=rung-moved:x kills=300 xp=12000000 s=5460"),
    ];

    private static JsonObject Status(int level, long toNext, int target) => new()
    {
        ["v"] = 1,
        ["at_utc"] = SteerJson.Utc(BootAt.AddHours(2)),
        ["boot"] = Boot,
        ["character"] = new JsonObject { ["name"] = "Test Mage", ["guid"] = "0x50000A12" },
        ["level"] = level,
        ["xp"] = new JsonObject { ["total"] = 100, ["unassigned"] = 0, ["to_next"] = toNext },
        ["goals"] = new JsonObject { ["target_level"] = target },
        ["vitals"] = new JsonObject { ["health"] = new JsonArray(135, 270), ["stamina"] = new JsonArray(10, 10), ["mana"] = new JsonArray(0, 100) },
    };

    private void WriteRun(JsonObject status)
    {
        File.WriteAllText(Path.Combine(RunDir, SteerSpool.StatusFile), status.ToJsonString());
        var lines = Events().Select(e => new JsonObject { ["seq"] = 1, ["boot"] = e.Boot, ["at_utc"] = SteerJson.Utc(e.At), ["kind"] = e.Kind, ["text"] = e.Text }.ToJsonString());
        File.WriteAllText(Path.Combine(RunDir, SteerSpool.EventsFile), string.Join('\n', lines) + "\n");
    }

    private McpTools Tools(TestClock clock)
    {
        var run = new RunFolder(RunDir, clock);
        _owned.Add(run);
        return new McpTools(run, null, new Redactor(), McpRole.Observer, clock);
    }

    // Plays the desk for one sheet order: waits for it, writes the sheet, then the final report. Answers the order's arguments.
    private async Task<JsonObject> AnswerOneSheet(string section, string sheet, CancellationToken cancel)
    {
        var inbox = Path.Combine(RunDir, "inbox");
        while (!(Directory.Exists(inbox) && Directory.GetFiles(inbox, "*.json").Length == 1))
        {
            await Task.Delay(20, cancel);
        }

        var bytes = await DeskFiles.ReadAsync(Directory.GetFiles(inbox, "*.json")[0], cancel);
        var parsed = SteerOrder.Parse(bytes);
        Assert.Null(parsed.Refusal);
        var id = parsed.Order!.Id;
        Directory.CreateDirectory(Path.Combine(RunDir, "sheets"));
        await File.WriteAllTextAsync(Path.Combine(RunDir, "sheets", section + ".json"), sheet, new UTF8Encoding(false), cancel);
        Directory.CreateDirectory(Path.Combine(RunDir, "outbox"));
        await File.WriteAllTextAsync(Path.Combine(RunDir, "outbox", id + ".json"), $$"""{"v":1,"id":"{{id}}","kind":"sheet","state":"done","name":"sheet:{{section}}","detail":"sheets/{{section}}.json"}""", new UTF8Encoding(false), cancel);
        return JsonNode.Parse(bytes)!["args"]!.AsObject();
    }
}

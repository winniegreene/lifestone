using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The digest over the S2 status fields (docs/instructions.md sections 6 and 7): the place, queue, threat, audit and cursor lines,
/// since_last against the previous call of this server, an older status.json without the fields, and the cap. Hand-made run folders only.
/// </summary>
public sealed class DigestS2Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-digest-" + Guid.NewGuid().ToString("N"));
    private readonly RunFolder _run;
    private readonly McpTools _tools;

    public DigestS2Tests()
    {
        Directory.CreateDirectory(_dir);
        _run = new RunFolder(_dir);
        _tools = new McpTools(_run, Path.Combine(_dir, "lifestone.log"), new Redactor(), McpRole.Observer);
    }

    public void Dispose()
    {
        _run.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task The_digest_reads_every_S2_field_in_its_own_line()
    {
        Write(FullStatus());
        File.WriteAllText(_run.EventsPath, Events(1, 1, "a short event"));
        var digest = await Digest();

        // The S1 lines keep their heads and shapes.
        Assert.Contains("who name=\"Test Mage\" level=24", digest, StringComparison.Ordinal);
        Assert.Contains("vitals health=90/120 stamina=100/100 mana=40/200", digest, StringComparison.Ordinal);
        Assert.Contains("low_stock n=1 lines=\"Taper 2/5\"", digest, StringComparison.Ordinal);

        // The S2 lines.
        Assert.Contains("\nplace class=ground cell=0xA9B40021 rung=cave ground=tusker-cave name=Holtburg key=holtburg ground_key=tusker-cave landblock=0xA9B4 indoors=false\n", digest, StringComparison.Ordinal);
        Assert.Contains("\ndesk open=true running=null waiting=1\n", digest, StringComparison.Ordinal);
        Assert.Contains("\nqueue version=4 active=\"trip:a trip to town\" queued_n=2 next=quest,hunt paused=none\n", digest, StringComparison.Ordinal);
        Assert.Contains("\nthreat in_reach=3 attackers=1 recent_hits=2 last_hit_s=4.5 last_hit_by=\"Tusker Guard\"\n", digest, StringComparison.Ordinal);
        Assert.Contains("\naudit audit_done=true boot=1764000000000\n", digest, StringComparison.Ordinal);
        Assert.Contains("\ncursors events=g1:1 log_line=no-log queue=4 chat=17 actions=9 sec=1:2:3:4:5:6:7\n", digest, StringComparison.Ordinal);
        Assert.Contains("\nsince_last changed=null boot_changed=null truncated=false\n", digest, StringComparison.Ordinal);
        Assert.Contains("\nevent seq=1 kind=state text=\"a short event\"\n", digest, StringComparison.Ordinal);
    }

    // A stock entry with the trip trigger's call is low by that call alone; one without (an older status.json) is low under its trip line.
    [Theory]
    [InlineData("due", 9, 3, true)]
    [InlineData("held-back", 9, 3, true)]
    [InlineData("none", 1, 10, false)]
    [InlineData("waits-for-trip", 1, 10, false)]
    [InlineData("at-floor", 0, 0, false)]
    [InlineData(null, 2, 5, true)]
    [InlineData(null, 5, 5, false)]
    public async Task The_low_stock_line_reads_the_trip_triggers_call(string? call, int held, int tripUnder, bool low)
    {
        var s = FullStatus();
        var entry = new JsonObject { ["name"] = "Mana Potion", ["held"] = held, ["trip_under"] = tripUnder, ["stop_under"] = 0 };
        if (call is not null)
        {
            entry["call"] = call;
        }

        s["stock"] = new JsonArray(entry);
        Write(s);
        var digest = await Digest();

        Assert.Contains(low ? $"low_stock n=1 lines=\"Mana Potion {held}/{tripUnder}\"" : "low_stock n=0 ", digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_paused_entry_and_an_empty_queue_read_as_kind_name_and_none()
    {
        var s = FullStatus();
        s["queue"] = JsonNode.Parse("""{"version":9,"active":null,"queued_n":0,"next":[],"paused":{"id":"q-7","kind":"hunt","name":"the cave"},"held":{},"default":null,"lease":null}""");
        Write(s);
        Assert.Contains("\nqueue version=9 active=none queued_n=0 next=none paused=\"hunt:the cave\"\n", await Digest(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sec.inv", "true")]
    [InlineData("sec.eq", "true")]
    [InlineData("sec.spells", "true")]
    [InlineData("sec.bars", "true")]
    [InlineData("sec.buffs", "true")]
    [InlineData("sec.skills", "true")]
    [InlineData("sec.quests", "true")]
    [InlineData("cursors.queue_version", "true")]
    [InlineData("cursors.events_seq", "true")]
    [InlineData("cursors.chat_total", "true")]
    [InlineData("cursors.actions_total", "true")]
    [InlineData("cursors.state_version", "false")] // it rises with every position update, so it never counts
    [InlineData("seq", "false")]
    public async Task Changed_is_null_first_false_when_nothing_moved_and_true_when_a_counter_moved(string field, string expected)
    {
        var s = FullStatus();
        Write(s);
        Assert.Contains("since_last changed=null boot_changed=null ", await Digest(), StringComparison.Ordinal);
        Assert.Contains("since_last changed=false boot_changed=false ", await Digest(), StringComparison.Ordinal);

        Bump(s, field);
        Write(s);
        Assert.Contains($"since_last changed={expected} boot_changed=false ", await Digest(), StringComparison.Ordinal);
        Assert.Contains("since_last changed=false boot_changed=false ", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Boot_changed_is_true_once_after_the_game_started_again()
    {
        var s = FullStatus();
        Write(s);
        Assert.Contains("boot_changed=null", await Digest(), StringComparison.Ordinal);
        Bump(s, "boot");
        Write(s);
        Assert.Contains("boot_changed=true", await Digest(), StringComparison.Ordinal);
        Assert.Contains("boot_changed=false", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_older_status_without_any_S2_field_digests_and_prints_null()
    {
        File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), """
            {"v":1,"at_utc":"2026-11-21T10:00:00.000Z","seq":7,"character":{"name":"Test Mage","guid":"0x50000A12"},"session":{"phase":"InWorld"},
             "dial":{"mode":"running","state":"fight:den-fight","decision":"hunt the cave","next_trigger":"trip at 3 free slots","cycle":3,"job":"level up","person_hold":false,"kill_switch":false},
             "place":{"class":"ground","cell":"0x5C4300F1"},"level":24,"xp":{"total":1,"unassigned":2,"to_next":3},"vitae":1.0,
             "vitals":{"health":[90,120],"stamina":[100,100],"mana":[40,200]},"rung":{"key":"cave","ground":"tusker-cave"},
             "burden":0.5,"pyreals":3456,"buffs":{"up":10,"due":1},"desk":{"open":true,"running":null}}
            """);
        var answer = await Call("digest");
        Assert.Null(answer.Refusal);
        var digest = answer.Body!.GetValue<string>();
        Assert.Contains("\nplace class=ground cell=0x5C4300F1 rung=cave ground=tusker-cave name=null key=null ground_key=null landblock=null indoors=null\n", digest, StringComparison.Ordinal);
        Assert.Contains("\npack burden=0.5 free_slots=null pyreals=3456\n", digest, StringComparison.Ordinal);
        Assert.Contains("\ndesk open=true running=null waiting=null\n", digest, StringComparison.Ordinal);
        Assert.Contains("\nqueue version=null active=null queued_n=null next=null paused=null\n", digest, StringComparison.Ordinal);
        Assert.Contains("\nthreat in_reach=null attackers=null recent_hits=null last_hit_s=null last_hit_by=null\n", digest, StringComparison.Ordinal);
        Assert.Contains("\naudit audit_done=null boot=null\n", digest, StringComparison.Ordinal);
        Assert.Contains("\ncursors events=g1:0 log_line=no-log queue=null chat=null actions=null sec=null\n", digest, StringComparison.Ordinal);
        Assert.Contains("\nsince_last changed=null boot_changed=null truncated=false\n", digest, StringComparison.Ordinal);

        // No mark and no boot to compare: the second call cannot say either moved, so both stay null.
        Assert.Contains("since_last changed=null boot_changed=null", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changed_is_null_while_every_mark_is_absent_and_boot_changed_while_the_boot_is()
    {
        var s = FullStatus();
        s.Remove("boot");
        Write(s);
        Assert.Contains("since_last changed=null boot_changed=null ", await Digest(), StringComparison.Ordinal);
        Assert.Contains("since_last changed=false boot_changed=null ", await Digest(), StringComparison.Ordinal);

        s.Remove("sec");
        s.Remove("cursors");
        Write(s);
        Assert.Contains("since_last changed=null boot_changed=null ", await Digest(), StringComparison.Ordinal);
        Assert.Contains("since_last changed=null boot_changed=null ", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task This_servers_own_sheet_probe_is_not_a_change_and_a_foreign_event_is()
    {
        var s = FullStatus();
        s["at_utc"] = SteerJson.Utc(DateTimeOffset.UtcNow); // a live desk: an offline one sends no probe
        Write(s);
        File.WriteAllText(_run.EventsPath, Events(1, 12, "earlier"));
        Assert.Contains("since_last changed=null ", await Digest(), StringComparison.Ordinal);
        Assert.Contains("since_last changed=false ", await Digest(), StringComparison.Ordinal);

        // The desk answers the probe and puts its one order event in the stream, so events_seq rises by one.
        await SheetAnswered(id =>
        {
            File.AppendAllText(_run.EventsPath, OrderEvent(13, id));
            Bump(s, "cursors.events_seq");
            Write(s);
        });
        Assert.Contains("since_last changed=false ", await Digest(), StringComparison.Ordinal);

        File.AppendAllText(_run.EventsPath, Events(14, 1, "a foreign event"));
        Bump(s, "cursors.events_seq");
        Write(s);
        Assert.Contains("since_last changed=true ", await Digest(), StringComparison.Ordinal);
        Assert.Contains("since_last changed=false ", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_probes_event_that_lands_after_the_next_digest_is_still_not_a_change()
    {
        var s = FullStatus();
        s["at_utc"] = SteerJson.Utc(DateTimeOffset.UtcNow); // a live desk: an offline one sends no probe
        Write(s);
        Assert.Contains("since_last changed=null ", await Digest(), StringComparison.Ordinal);

        string? probe = null;
        await SheetAnswered(id => probe = id); // answered, but the desk has not written status.json since
        Assert.Contains("since_last changed=false ", await Digest(), StringComparison.Ordinal);

        File.AppendAllText(_run.EventsPath, OrderEvent(13, probe!));
        Bump(s, "cursors.events_seq");
        Write(s);
        Assert.Contains("since_last changed=false ", await Digest(), StringComparison.Ordinal);

        Bump(s, "cursors.events_seq");
        Write(s);
        Assert.Contains("since_last changed=true ", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_free_text_value_is_cut_at_its_limit_and_the_digest_says_truncated()
    {
        var s = FullStatus();
        s["character"]!["name"] = new string('n', 500);
        s["dial"]!["decision"] = new string('d', 1000);
        s["dial"]!["next_trigger"] = new string('t', 1000);
        s["place"]!["place_name"] = new string('p', 500);
        s["threat"]!["last_hit_by"] = new string('b', 500);
        s["queue"]!["active"]!["name"] = new string('a', 500);
        s["stock"] = new JsonArray([.. Enumerable.Range(0, 10).Select(n => (JsonNode)new JsonObject { ["name"] = new string((char)('k' + n), 500), ["held"] = 1, ["trip_under"] = 5 })]);
        Write(s);
        File.WriteAllText(_run.EventsPath, string.Empty);

        var digest = await Digest();
        Assert.Contains("truncated=true", digest, StringComparison.Ordinal);
        Assert.Contains("who name=" + Cut('n') + " level=24", digest, StringComparison.Ordinal);
        Assert.Contains("\ndoing decision=" + Cut('d') + " next=" + Cut('t') + "\n", digest, StringComparison.Ordinal);
        Assert.Contains(" name=" + Cut('p') + " key=holtburg", digest, StringComparison.Ordinal);
        Assert.Contains(" last_hit_by=" + Cut('b') + "\n", digest, StringComparison.Ordinal);
        Assert.Contains(" active=trip:" + new string('a', McpTools.DigestValueChars - "trip:".Length) + "... ", digest, StringComparison.Ordinal);
        foreach (var n in Enumerable.Range(0, 10))
        {
            Assert.Contains(Cut((char)('k' + n)) + " 1/5", digest, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(new string('d', McpTools.DigestValueChars + 1), digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fixed_lines_over_the_cap_with_no_event_left_to_drop_say_truncated()
    {
        // Every value is under its limit, so nothing is cut, but together the fixed lines pass the cap.
        var s = FullStatus();
        s["dial"]!["decision"] = new string('d', 150);
        s["dial"]!["next_trigger"] = new string('t', 150);
        s["place"]!["place_name"] = new string('p', 150);
        s["threat"]!["last_hit_by"] = new string('b', 150);
        s["stock"] = new JsonArray([.. Enumerable.Range(0, 10).Select(n => (JsonNode)new JsonObject { ["name"] = new string((char)('k' + n), 150), ["held"] = 1, ["trip_under"] = 5 })]);
        Write(s);
        File.WriteAllText(_run.EventsPath, string.Empty);

        var digest = await Digest();
        Assert.True(digest.Length > McpTools.DigestMaxChars, $"{digest.Length} characters");
        Assert.Contains("truncated=true", digest, StringComparison.Ordinal);
        Assert.Contains("decision=" + new string('d', 150) + " ", digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_value_is_redacted_before_it_is_cut_so_no_part_of_a_hidden_name_is_shown()
    {
        var tools = new McpTools(_run, null, new Redactor(["Hidden Person"]), McpRole.Observer);
        var s = FullStatus();
        s["dial"]!["decision"] = new string('d', McpTools.DigestValueChars - 4) + " Hidden Person waved";
        Write(s);
        var digest = (await tools.All.Single(t => t.Name == "digest").Run([], CancellationToken.None)).Body!.GetValue<string>();
        Assert.DoesNotContain("Hid", digest, StringComparison.Ordinal);
        Assert.Contains("decision=\"" + new string('d', McpTools.DigestValueChars - 4) + " [hi...\"", digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task S2_fields_of_another_shape_print_null_and_never_throw()
    {
        File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), """
            {"v":1,"seq":1,"character":"Test Mage","dial":[1,2],"place":"outside","queue":[1,2],"threat":5,"sec":"x","cursors":null,
             "desk":"open","vitals":{"health":"full"},"buffs":[],"xp":7,"rung":"cave","stock":{"name":"Taper"}}
            """);
        var answer = await Call("digest");
        Assert.Null(answer.Refusal);
        var digest = answer.Body!.GetValue<string>();
        Assert.Contains("\nwho name=null level=null ", digest, StringComparison.Ordinal);
        Assert.Contains("\nqueue version=null active=null queued_n=null next=null paused=null\n", digest, StringComparison.Ordinal);
        Assert.Contains("\nthreat in_reach=null ", digest, StringComparison.Ordinal);
        Assert.Contains("\ndesk open=null running=null waiting=null\n", digest, StringComparison.Ordinal);
        Assert.Contains(" sec=null\n", digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Eight_short_events_fit_whole_and_nothing_is_truncated()
    {
        Write(FullStatus());
        File.WriteAllText(_run.EventsPath, Events(1, 8, "a short event"));
        var digest = await Digest();
        Assert.True(digest.Length <= McpTools.DigestMaxChars, $"{digest.Length} characters");
        Assert.Equal(Enumerable.Range(1, 8), EventSeqs(digest));
        Assert.Contains("truncated=false", digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_cap_holds_on_worst_case_content_by_dropping_the_oldest_events()
    {
        var s = FullStatus();
        s["build"] = Long("build", 30);
        s["character"]!["name"] = Long("Name", 60);
        s["dial"]!["state"] = Long("state", 40);
        s["dial"]!["job"] = Long("job", 40);
        s["dial"]!["decision"] = Long("decision", 150);
        s["dial"]!["next_trigger"] = Long("trigger", 100);
        s["place"]!["place_name"] = Long("Place", 60);
        s["place"]!["place_key"] = Long("place-key", 30);
        s["place"]!["ground_key"] = Long("ground-key", 30);
        s["rung"]!["key"] = Long("rung-key", 30);
        s["rung"]!["ground"] = Long("ground-key", 30);
        s["stock"] = new JsonArray([.. Enumerable.Range(1, 10).Select(n => (JsonNode)new JsonObject { ["name"] = Long("Item" + n, 40), ["held"] = 1, ["trip_under"] = 5, ["stop_under"] = 0 })]);
        s["desk"]!["running"] = Long("steer-id", 30);
        s["queue"]!["active"]!["name"] = Long("Active", 60);
        s["queue"]!["next"] = new JsonArray([.. new[] { "trip", "quest", "ladder", "hunt", "go" }.Select(k => (JsonNode)new JsonObject { ["id"] = "q", ["kind"] = k, ["name"] = Long("Next", 60) })]);
        s["queue"]!["paused"] = new JsonObject { ["id"] = "q-9", ["kind"] = "quest", ["name"] = Long("Paused", 60) };
        s["threat"]!["last_hit_by"] = Long("Creature", 60);
        Write(s);
        File.WriteAllText(_run.EventsPath, Events(1, 8, Long("event", 400)));

        var digest = await Digest();
        Assert.True(digest.Length <= McpTools.DigestMaxChars, $"{digest.Length} characters");
        Assert.Contains("truncated=true", digest, StringComparison.Ordinal);

        // No line but an event is cut: every head is there once, and the long values are whole.
        foreach (var head in new[] { "at", "who", "dial", "doing", "queue", "place", "vitals", "pack", "buffs", "low_stock", "desk", "threat", "cursors", "since_last", "audit" })
        {
            Assert.Single(digest.Split('\n'), l => l.StartsWith(head + " ", StringComparison.Ordinal));
        }

        Assert.Contains("who name=\"" + Long("Name", 60) + "\"", digest, StringComparison.Ordinal);
        Assert.Contains("low_stock n=10 ", digest, StringComparison.Ordinal);
        Assert.Contains("last_hit_by=\"" + Long("Creature", 60) + "\"", digest, StringComparison.Ordinal);

        // The oldest events went first: what is left is the newest, in order.
        var seqs = EventSeqs(digest);
        Assert.NotEmpty(seqs);
        Assert.True(seqs.Count < 8);
        Assert.Equal(Enumerable.Range(9 - seqs.Count, seqs.Count), seqs);
    }

    [Fact]
    public async Task When_one_event_does_not_fit_its_text_is_shortened_and_no_other_line_is_cut()
    {
        // Measure the lines with no events and one-letter values, then grow the values, each under its own limit, until about 100
        // characters are left for the events.
        var s = FullStatus();
        var fields = new List<(JsonObject Parent, string Key, bool Stock)>
        {
            (s["dial"]!.AsObject(), "decision", false), (s["dial"]!.AsObject(), "next_trigger", false), (s["place"]!.AsObject(), "place_name", false),
            (s["threat"]!.AsObject(), "last_hit_by", false), (s["character"]!.AsObject(), "name", false),
        };
        s["stock"] = new JsonArray([.. Enumerable.Range(0, 10).Select(_ => (JsonNode)new JsonObject { ["name"] = "x", ["held"] = 1, ["trip_under"] = 5 })]);
        fields.AddRange(s["stock"]!.AsArray().Select(x => (x!.AsObject(), "name", true)));
        fields.ForEach(f => f.Parent[f.Key] = "x");
        Write(s);
        File.WriteAllText(_run.EventsPath, string.Empty);
        var left = McpTools.DigestMaxChars - 100 - (await Digest()).Length;
        foreach (var (parent, key, _) in fields)
        {
            var grow = Math.Min(left, McpTools.DigestValueChars - 1);
            parent[key] = "x" + new string('v', grow);
            left -= grow;
        }

        Assert.Equal(0, left);
        Write(s);
        File.WriteAllText(_run.EventsPath, Events(1, 8, Long("event", 300)));

        var digest = await Digest();
        Assert.True(digest.Length <= McpTools.DigestMaxChars, $"{digest.Length} characters");
        Assert.Contains("truncated=true", digest, StringComparison.Ordinal);
        foreach (var (parent, key, stock) in fields)
        {
            // Each value whole: a stock name is followed by its counts, any other value by the next key or the line's end.
            var value = parent[key]!.GetValue<string>();
            Assert.True(stock ? digest.Contains(value + " 1/5", StringComparison.Ordinal) : digest.Contains("=" + value + " ", StringComparison.Ordinal) || digest.Contains("=" + value + "\n", StringComparison.Ordinal), key + " is cut");
        }

        var only = Assert.Single(digest.Split('\n'), l => l.StartsWith("event ", StringComparison.Ordinal));
        Assert.StartsWith("event seq=8 kind=state text=\"event", only, StringComparison.Ordinal);
        Assert.EndsWith("...\"", only, StringComparison.Ordinal);
    }

    // Changed on purpose in slice S3: the help no longer says the instructions arrive in S3; it says what S3 built, from the registry, and names
    // what is still to come by its TODO, from the registry and the readers' own refusals.
    [Fact]
    public async Task Help_says_the_S2_fields_are_built_what_S3_built_and_names_what_is_not_built_by_its_todo()
    {
        var notBuilt = (await Call("help")).Body!["not_built"]!.GetValue<string>();
        Assert.Contains("S2 status fields", notBuilt, StringComparison.Ordinal);
        Assert.Contains("S2 sheets", notBuilt, StringComparison.Ordinal);
        Assert.Contains("Slice S3 built the instructions: instruct with the kinds trip, sell, restock, learn, rebuff, quest, home, ladder, den;", notBuilt, StringComparison.Ordinal);
        Assert.Contains("Slice S5 built the town errands, the kinds go, get, buy, equip, use, give:", notBuilt, StringComparison.Ordinal); // M7 S5: named built, from the registry
        Assert.Contains("Slice S6 built the kind hunt:", notBuilt, StringComparison.Ordinal); // its own sentence: a hunt is no errand and no S3 kind
        Assert.Contains("Slice S8 built the kind villa:", notBuilt, StringComparison.Ordinal); // its own sentence, after S7's
        Assert.Contains("a model's order never buys the villa: at the purchase it ends refused:not-built with TODO(m7-villa-purchase-decision)", notBuilt, StringComparison.Ordinal);
        Assert.Contains("held:villa-pace:<token>", notBuilt, StringComparison.Ordinal);
        Assert.Contains("The kinds retrieve and discard take named pieces", notBuilt, StringComparison.Ordinal); // their own sentence, from the registry, not S3's list
        Assert.Contains("the owner role's alone (a director's is refused owner-only)", notBuilt, StringComparison.Ordinal);
        Assert.Contains("TODO(m7-retrieve-koji)", notBuilt, StringComparison.Ordinal);
        Assert.True(notBuilt.IndexOf("Slice S6 built", StringComparison.Ordinal) < notBuilt.IndexOf("Slice S7 built", StringComparison.Ordinal) && notBuilt.IndexOf("Slice S7 built", StringComparison.Ordinal) < notBuilt.IndexOf("Slice S8 built", StringComparison.Ordinal)); // the slices in order
        Assert.DoesNotContain("villa TODO(", notBuilt, StringComparison.Ordinal); // no longer a stub kind
        Assert.DoesNotContain("the kinds ;", notBuilt, StringComparison.Ordinal); // the stub clause is left out when no kind is a stub
        Assert.DoesNotContain("villa,", notBuilt[..notBuilt.IndexOf("Slice S4 built", StringComparison.Ordinal)], StringComparison.Ordinal); // not among S3's kinds
        Assert.Contains("a shut safety gate or a level outside the ground's band comes back as a warning", notBuilt, StringComparison.Ordinal); // the owner's ruling 5
        Assert.Contains("come back as warnings in the item's report, never refusals", notBuilt, StringComparison.Ordinal); // the owner's ruling 5
        Assert.All(InstructionKinds.All.Where(k => !k.Built), k => Assert.Contains($"{k.Name} TODO({k.Todo})", notBuilt, StringComparison.Ordinal));
        foreach (var todo in new[] { "TODO(m7-instr-hold-home)", "TODO(m7-mcp-capture)" })
        {
            Assert.Contains(todo, notBuilt, StringComparison.Ordinal);
        }

        Assert.Contains("Slice S7 built pins and keeps: policy pin and unpin (a held piece's guid) and keep and unkeep (a weenie class id, with have), the owner's alone", notBuilt, StringComparison.Ordinal);
        Assert.Contains("equip with pin=yes pins its piece (a guid only), the owner's or a person's alone: a director's is refused owner-only", notBuilt, StringComparison.Ordinal);
        Assert.Contains("refused slot-pinned; a person's own wear wins, warned", notBuilt, StringComparison.Ordinal);
        foreach (var built in new[] { "TODO(m7-instr-pin)", "TODO(m7-instr-keep)", "policy pin and unpin: ", "policy keep and unkeep: " })
        {
            Assert.DoesNotContain(built, notBuilt, StringComparison.Ordinal); // built, so the help names no stub for them
        }

        Assert.DoesNotContain("TODO(m7-instr-after)", notBuilt, StringComparison.Ordinal); // slice S4: the body reads after, so the help names no stub for it
        Assert.DoesNotContain("after: ", notBuilt, StringComparison.Ordinal);

        Assert.DoesNotContain("arrive in slice S3", notBuilt, StringComparison.Ordinal);
    }

    // The help names the slices built (S1 to S8), says what S4 built with the names a model meets, and says the desk reads guard.boot (no longer
    // "from slice S4").
    [Fact]
    public async Task Help_names_slices_S1_to_S8_says_what_S4_built_and_that_the_desk_reads_guard_boot()
    {
        var help = (JsonObject)(await Call("help")).Body!;
        Assert.Contains("M7 slices S1 to S8", help["server"]!.GetValue<string>(), StringComparison.Ordinal);
        var notBuilt = help["not_built"]!.GetValue<string>();
        foreach (var words in new[] { "Slice S4 built the saved queue", "held:resume", "done:already", "held:after:<id>", "dependency-failed:<id>", "dependency-unknown:<id>", ":cut-again", "guard.boot, read by the desk", "refused:guard-boot" })
        {
            Assert.Contains(words, notBuilt, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("from slice S4", notBuilt, StringComparison.Ordinal);
    }

    private static JsonObject FullStatus() => JsonNode.Parse("""
        {"v":1,"at_utc":"2026-11-21T10:00:00.000Z","seq":7,"run":"test-run","build":"test-build","observe_only":false,"boot":1764000000000,"audit_done":true,
         "character":{"name":"Test Mage","guid":"0x50000A12"},"session":{"phase":"InWorld"},
         "dial":{"mode":"running","state":"fight:den-fight","decision":"hunt the cave","next_trigger":"trip at 3 free slots","cycle":3,"job":"level up","person_hold":false,"kill_switch":false},
         "place":{"class":"ground","cell":"0xA9B40021","landblock":"0xA9B4","xyz":[84.5,12.25,94.0],"indoors":false,"place_key":"holtburg","place_name":"Holtburg","ground_key":"tusker-cave"},
         "level":24,"xp":{"total":1,"unassigned":2,"to_next":3},"vitae":1.0,
         "vitals":{"health":[90,120],"stamina":[100,100],"mana":[40,200]},"rung":{"key":"cave","ground":"tusker-cave","reason":null,"held":false},
         "stock":[{"name":"Taper","held":2,"trip_under":5,"stop_under":1},{"name":"Scarab","held":9,"trip_under":3,"stop_under":1}],
         "burden":0.5,"free_slots":12,"pyreals":3456,"buffs":{"up":10,"due":1},"overlay":{"version":1},
         "desk":{"open":true,"running":null,"waiting":[{"id":"mcp-1","kind":"trip","line":"trip","name":"a trip"}]},
         "queue":{"version":4,"active":{"id":"q-1","kind":"trip","name":"a trip to town"},"queued_n":2,"next":[{"id":"q-2","kind":"quest","name":"a quest"},{"id":"q-3","kind":"hunt","name":"a hunt"}],"paused":null,"held":{},"default":null,"lease":null},
         "threat":{"reach_m":20,"in_reach":3,"attack_reach_m":40,"attackers":1,"window_s":30,"recent_hits":2,"last_hit_s":4.5,"last_hit_by":"Tusker Guard"},
         "sec":{"inv":1,"eq":2,"spells":3,"bars":4,"buffs":5,"skills":6,"quests":7},
         "cursors":{"boot":1764000000000,"events_seq":12,"chat_total":17,"actions_total":9,"state_version":250,"queue_version":4},
         "registry":{"version":null,"built":["trip"]}}
        """)!.AsObject();

    private void Write(JsonObject status) => File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), status.ToJsonString());

    // Raises a whole-number field named by a dotted path.
    private static void Bump(JsonObject status, string path)
    {
        var parts = path.Split('.');
        var parent = parts[..^1].Aggregate(status, (node, key) => node[key]!.AsObject());
        parent[parts[^1]] = parent[parts[^1]]!.GetValue<long>() + 1;
    }

    // Words of a stem with spaces, cut to exactly the length asked.
    private static string Long(string stem, int length) => string.Join(' ', Enumerable.Repeat(stem, (length / (stem.Length + 1)) + 1))[..length];

    private static List<int> EventSeqs(string digest) =>
        [.. digest.Split('\n').Where(l => l.StartsWith("event seq=", StringComparison.Ordinal)).Select(l => int.Parse(l["event seq=".Length..l.IndexOf(' ', "event seq=".Length)], CultureInfo.InvariantCulture))];

    private async Task<string> Digest()
    {
        var answer = await Call("digest");
        Assert.Null(answer.Refusal);
        return answer.Body!.GetValue<string>();
    }

    private Task<ToolAnswer> Call(string name, JsonObject? args = null) => _tools.All.Single(t => t.Name == name).Run(args ?? [], CancellationToken.None);

    // A run of one letter as long as a value may be, then the ellipsis that marks the cut.
    private static string Cut(char letter) => new string(letter, McpTools.DigestValueChars) + "...";

    // The desk's one order event for an answered probe (OrderDesk.Answer: "<id> <kind>: <state>:<name>").
    private static string OrderEvent(long seq, string id) =>
        new JsonObject { ["seq"] = seq, ["boot"] = 1764000000000, ["kind"] = "order", ["text"] = $"{id} sheet: done:sheet:chat" }.ToJsonString() + "\n";

    // One chat sheet call, with the test playing the desk: it takes the order, writes the sheet and the report, then runs what the
    // test gives it (with the order's id) before the call is awaited.
    private async Task SheetAnswered(Action<string> afterAnswer)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var call = _tools.All.Single(t => t.Name == "sheet").Run(new JsonObject { ["section"] = "chat" }, cancel.Token);
        var inbox = Path.Combine(_dir, "inbox");
        while (!(Directory.Exists(inbox) && Directory.GetFiles(inbox, "*.json").Length == 1))
        {
            await Task.Delay(20, cancel.Token);
        }

        var file = Directory.GetFiles(inbox, "*.json")[0];
        var id = JsonNode.Parse(await DeskFiles.ReadAsync(file, cancel.Token))!["id"]!.GetValue<string>();
        Directory.CreateDirectory(Path.Combine(_dir, "sheets"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "sheets", "chat.json"), """{"section":"chat","next":0,"lines":[]}""", cancel.Token);
        Directory.CreateDirectory(Path.Combine(_dir, "outbox"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "outbox", id + ".json"), $$"""{"v":1,"id":"{{id}}","kind":"sheet","state":"done","name":"sheet:chat","detail":""}""", cancel.Token);
        await DeskFiles.DeleteAsync(file, cancel.Token);
        afterAnswer(id);
        Assert.Null((await call).Refusal);
    }

    private static string Events(int from, int count, string text)
    {
        var b = new StringBuilder();
        foreach (var n in Enumerable.Range(from, count))
        {
            b.Append(new JsonObject { ["seq"] = n, ["boot"] = 1764000000000, ["kind"] = "state", ["text"] = text }.ToJsonString()).Append('\n');
        }

        return b.ToString();
    }
}

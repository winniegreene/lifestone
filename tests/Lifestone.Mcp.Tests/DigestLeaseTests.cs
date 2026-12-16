using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Quests;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The digest's <c>lease</c> line (docs/instructions.md section 7): one line after <c>queue</c> for the ordered hunt in <c>status.queue.lease</c>, none without one, and <c>due</c> the trophy job the rung read displaced. The
/// <c>queue</c> and <c>place</c> lines keep their whole shape, and the cap holds with the line present. Hand-made run folders only; the values are placeholders.
/// </summary>
public sealed class DigestLeaseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-digest-lease-" + Guid.NewGuid().ToString("N"));
    private readonly RunFolder _run;
    private readonly McpTools _tools;

    public DigestLeaseTests()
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

    private const string Lease = """{"id":"g7.1","ground":"tusker-barracks","until":{"kind":"kills","n":200,"wcid":null},"phase":"on","kills":37,"fight_s":1260,"first_kill_utc":"2026-11-22T18:00:00.000Z","end_asked":null,"warnings":["gate-shut:abode"],"due":null}""";

    [Fact]
    public async Task A_lease_has_its_own_line_after_the_queue_and_the_queue_and_place_lines_keep_their_shape()
    {
        Write(Status(Lease));
        var digest = await Digest();

        Assert.Contains("\nqueue version=4 active=hunt:lease-on:tusker-barracks queued_n=0 next=none paused=none\nlease id=g7.1 ground=tusker-barracks until=\"kills 200\" phase=on kills=37 fight_s=1260 due=none\n", digest, StringComparison.Ordinal);
        Assert.Contains("\nplace class=ground cell=0xA9B40021 rung=barracks ground=tusker-barracks name=Holtburg key=holtburg ground_key=tusker-barracks landblock=0xA9B4 indoors=false\n", digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_lease_of_an_order_with_several_tries_names_them_before_due_and_one_try_names_none()
    {
        var withTries = Lease.Replace("\"phase\":\"on\"", "\"tries\":3,\"tries_failed\":1,\"phase\":\"on\"", StringComparison.Ordinal);
        Write(Status(withTries));
        Assert.Contains("\nlease id=g7.1 ground=tusker-barracks until=\"kills 200\" phase=on kills=37 fight_s=1260 tries=3 tries_failed=1 due=none\n", await Digest(), StringComparison.Ordinal);

        Write(Status(Lease));
        Assert.DoesNotContain(" tries=", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_lease_writes_no_line()
    {
        Write(Status(null));
        Assert.DoesNotContain("\nlease ", await Digest(), StringComparison.Ordinal);

        var old = Status(null);
        old["queue"]!.AsObject().Remove("lease"); // a status of a build before the lease
        Write(old);
        Assert.DoesNotContain("\nlease ", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Due_names_the_trophy_job_the_rung_read_displaced()
    {
        var s = Status(Lease);
        s["rung"]!["displaced"] = "job:tusk-female";
        Write(s);
        Assert.Contains(" due=job:tusk-female\n", await Digest(), StringComparison.Ordinal);

        s["rung"]!["displaced"] = "band"; // a steer displaced no job
        Write(s);
        Assert.Contains(" due=none\n", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Due_reads_the_rung_reads_displaced_job_else_the_leases_own_due_else_none()
    {
        // the catalog's first trophy quest (a hunt until an item arrives): the job a due trophy names, as the live picture writes it into rung.displaced and queue.lease.due
        var quest = QuestCatalog.All.First(q => q.Steps.Any(s => s.Kind == QuestStepKind.HuntUntil && s.Item?.Wcid is not null));
        var job = RungOwner.JobPrefix + quest.Key;
        foreach (var (displaced, leaseDue, expected) in new (string?, string?, string)[]
        {
            (job, job, job), // the picture's shape for a due job: both fields
            (null, job, job), // no rung read written: the lease's own due
            ("band", job, job), // a steer that displaced no job: the lease's own due
            ("band", null, "none"),
            (null, null, "none"),
        })
        {
            var s = Status(Lease.Replace("\"due\":null", leaseDue is null ? "\"due\":null" : $"\"due\":\"{leaseDue}\"", StringComparison.Ordinal));
            s["rung"]!["displaced"] = displaced;
            Write(s);
            Assert.Contains($" due={expected}\n", await Digest(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_item_end_names_its_weenie_and_a_tapers_end_has_no_count()
    {
        Write(Status(Lease.Replace("\"kind\":\"kills\",\"n\":200,\"wcid\":null", "\"kind\":\"item\",\"n\":5,\"wcid\":1234", StringComparison.Ordinal)));
        Assert.Contains(" until=\"item 5 1234\" ", await Digest(), StringComparison.Ordinal);

        Write(Status(Lease.Replace("\"kind\":\"kills\",\"n\":200,\"wcid\":null", "\"kind\":\"tapers\",\"n\":null,\"wcid\":null", StringComparison.Ordinal)));
        Assert.Contains(" until=tapers ", await Digest(), StringComparison.Ordinal); // tapers takes no n
    }

    [Fact]
    public async Task Eight_short_events_fit_whole_with_the_lease_line()
    {
        Write(Status(Lease));
        File.WriteAllText(_run.EventsPath, Events(8, "a short event"));
        var digest = await Digest();

        Assert.Contains("\nlease id=g7.1 ", digest, StringComparison.Ordinal);
        Assert.True(digest.Length <= McpTools.DigestMaxChars, $"{digest.Length} characters");
        Assert.Equal(8, digest.Split('\n').Count(l => l.StartsWith("event seq=", StringComparison.Ordinal)));
        Assert.Contains("truncated=false", digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_cap_holds_with_the_lease_line_by_dropping_the_oldest_events()
    {
        Write(Status(Lease));
        File.WriteAllText(_run.EventsPath, Events(40, new string('e', 200)));
        var digest = await Digest();

        Assert.Contains("\nlease id=g7.1 ", digest, StringComparison.Ordinal);
        Assert.True(digest.Length <= McpTools.DigestMaxChars, $"{digest.Length} characters");
        Assert.Contains("truncated=true", digest, StringComparison.Ordinal);
    }

    private static JsonObject Status(string? lease) => JsonNode.Parse($$$"""
        {"v":1,"at_utc":"2026-11-22T18:30:00.000Z","seq":7,"run":"test-run","build":"test-build","observe_only":false,"boot":1764000000000,"audit_done":true,
         "character":{"name":"Test Mage","guid":"0x50000A12"},"session":{"phase":"InWorld"},
         "dial":{"mode":"running","state":"fight:ladder-fight","decision":"hunt the barracks","next_trigger":"trip at 3 free slots","cycle":3,"job":"level up","person_hold":false,"kill_switch":false},
         "place":{"class":"ground","cell":"0xA9B40021","landblock":"0xA9B4","xyz":[84.5,12.25,94.0],"indoors":false,"place_key":"holtburg","place_name":"Holtburg","ground_key":"tusker-barracks"},
         "level":55,"xp":{"total":1,"unassigned":2,"to_next":3},"vitae":1.0,
         "vitals":{"health":[90,120],"stamina":[100,100],"mana":[40,200]},"rung":{"key":"barracks","ground":"tusker-barracks","reason":"order-hunt:g7.1","held":false,"displaced":"stands-on:tusker-armory"},
         "stock":[],"burden":0.5,"free_slots":12,"pyreals":3456,"buffs":{"up":10,"due":1},"overlay":{"version":1},
         "desk":{"open":true,"running":null,"waiting":[]},
         "queue":{"version":4,"active":{"id":"g7.1","kind":"hunt","name":"lease-on:tusker-barracks"},"queued_n":0,"next":[],"paused":null,"held":{},"default":null,"lease":{{{lease ?? "null"}}}},
         "threat":{"reach_m":20,"in_reach":0,"attack_reach_m":40,"attackers":0,"window_s":30,"recent_hits":0,"last_hit_s":null,"last_hit_by":null},
         "sec":{"inv":1,"eq":2,"spells":3,"bars":4,"buffs":5,"skills":6,"quests":7},
         "cursors":{"boot":1764000000000,"events_seq":12,"chat_total":17,"actions_total":9,"state_version":250,"queue_version":4},
         "registry":{"version":null,"built":["trip"]}}
        """)!.AsObject();

    private void Write(JsonObject status) => File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), status.ToJsonString());

    private async Task<string> Digest()
    {
        var answer = await _tools.All.Single(t => t.Name == "digest").Run([], CancellationToken.None);
        Assert.Null(answer.Refusal);
        return answer.Body!.GetValue<string>();
    }

    private static string Events(int count, string text)
    {
        var b = new StringBuilder();
        foreach (var n in Enumerable.Range(1, count))
        {
            b.Append(new JsonObject { ["seq"] = n, ["boot"] = 1764000000000, ["kind"] = "state", ["text"] = text }.ToJsonString()).Append('\n');
        }

        return b.ToString();
    }
}

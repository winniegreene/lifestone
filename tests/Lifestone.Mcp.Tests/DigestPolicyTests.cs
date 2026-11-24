using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The digest's <c>policy</c> line (docs/instructions.md section 4, "Pins and keeps"): one line after <c>queue</c> and before <c>lease</c> while a pin or keep stands (<c>status.queue.policy</c>), none without, and
/// <c>in_force</c> yes once the run's last safe point read the policy's revision. The cap holds with the line present. Hand-made run folders only; the values are placeholders.
/// </summary>
public sealed class DigestPolicyTests : IDisposable
{
    private const string Policy = """{"revision":7,"read_revision":7,"pins":[{"guid":"0x80000101","name":"Test Ring","worn":true,"by":"o1"}],"keeps":[{"wcid":2434,"have":5,"held":3,"by":["g.1","o2"]},{"wcid":2435,"have":1,"held":0,"by":["chat-4"]}]}""";

    private const string Lease = """{"id":"g7.1","ground":"tusker-barracks","until":{"kind":"kills","n":200,"wcid":null},"phase":"on","kills":37,"fight_s":1260,"first_kill_utc":"2026-11-22T18:00:00.000Z","end_asked":null,"warnings":[],"due":null}""";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-digest-policy-" + Guid.NewGuid().ToString("N"));
    private readonly RunFolder _run;
    private readonly McpTools _tools;

    public DigestPolicyTests()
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
    public async Task Standing_pins_and_keeps_have_their_own_line_after_the_queue_and_before_the_lease()
    {
        Write(Status(Policy, Lease));
        var digest = await Digest();
        Assert.Contains("\nqueue version=4 active=none queued_n=0 next=none paused=none\npolicy pins=1 keeps=2 in_force=yes\nlease id=g7.1 ", digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_standing_discard_list_adds_its_count_to_the_policy_line()
    {
        var discards = Policy.Replace("\"keeps\":", "\"discards\":[{\"guid\":\"0x80003001\",\"name\":\"Rusted Sword\",\"by\":[\"o5.1\"],\"utc\":\"2026-11-24T10:00:00.000Z\"}],\"keeps\":", StringComparison.Ordinal);
        Write(Status(discards, null));
        Assert.Contains("\npolicy pins=1 keeps=2 in_force=yes discards=1\n", await Digest(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(6L, "no")] // stored since the run's last read
    [InlineData(null, "no")] // no run: nothing read it
    [InlineData(8L, "yes")]
    public async Task In_force_is_yes_once_the_runs_read_is_at_the_policys_revision(long? read, string expected)
    {
        Write(Status(Policy.Replace("\"read_revision\":7", "\"read_revision\":" + (read?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"), StringComparison.Ordinal), null));
        Assert.Contains($"\npolicy pins=1 keeps=2 in_force={expected}\n", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_policy_writes_no_line()
    {
        Write(Status(null, null));
        Assert.DoesNotContain("\npolicy ", await Digest(), StringComparison.Ordinal);

        var old = Status(null, null);
        old["queue"]!.AsObject().Remove("policy"); // a status of a build before pins and keeps
        Write(old);
        Assert.DoesNotContain("\npolicy ", await Digest(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_cap_holds_with_the_policy_line_by_dropping_the_oldest_events()
    {
        Write(Status(Policy, Lease));
        File.WriteAllText(_run.EventsPath, Events(40, new string('e', 200)));
        var digest = await Digest();

        Assert.Contains("\npolicy pins=1 keeps=2 in_force=yes\n", digest, StringComparison.Ordinal);
        Assert.True(digest.Length <= McpTools.DigestMaxChars, $"{digest.Length} characters");
        Assert.Contains("truncated=true", digest, StringComparison.Ordinal);
    }

    private static JsonObject Status(string? policy, string? lease) => JsonNode.Parse($$$"""
        {"v":1,"at_utc":"2026-11-22T18:30:00.000Z","seq":7,"run":"test-run","build":"test-build","observe_only":false,"boot":1764000000000,"audit_done":true,
         "character":{"name":"Test Mage","guid":"0x50000A12"},"session":{"phase":"InWorld"},
         "dial":{"mode":"running","state":"fight:ladder-fight","decision":"hunt the barracks","next_trigger":"trip at 3 free slots","cycle":3,"job":"level up","person_hold":false,"kill_switch":false},
         "place":{"class":"ground","cell":"0xA9B40021","landblock":"0xA9B4","xyz":[84.5,12.25,94.0],"indoors":false,"place_key":"holtburg","place_name":"Holtburg","ground_key":"tusker-barracks"},
         "level":55,"xp":{"total":1,"unassigned":2,"to_next":3},"vitae":1.0,
         "vitals":{"health":[90,120],"stamina":[100,100],"mana":[40,200]},"rung":{"key":"barracks","ground":"tusker-barracks","reason":"order-hunt:g7.1","held":false,"displaced":"stands-on:tusker-armory"},
         "stock":[],"burden":0.5,"free_slots":12,"pyreals":3456,"buffs":{"up":10,"due":1},"overlay":{"version":1},
         "desk":{"open":true,"running":null,"waiting":[]},
         "queue":{"version":4,"active":null,"queued_n":0,"next":[],"paused":null,"held":{},"default":null,"lease":{{{lease ?? "null"}}},"policy":{{{policy ?? "null"}}}},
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

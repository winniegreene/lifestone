using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// When the game is not writing (status.json older than the writer's staleness), every read says so and answers her last saved values: the
/// digest opens with an offline line, a sheet answers its saved copy with that copy's age and sends no probe, a section with no copy is
/// refused by name, and the stats' window ends at her last status.
/// </summary>
public sealed class OfflineTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 18, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-offline-" + Guid.NewGuid().ToString("N"));
    private readonly TestClock _clock = new(Now);
    private readonly RunFolder _run;
    private readonly McpTools _tools;

    public OfflineTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "sheets"));
        var lastStatus = Now.AddMinutes(-20);
        File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), new JsonObject
        {
            ["v"] = 1,
            ["run"] = "sprint20",
            ["at_utc"] = SteerJson.Utc(lastStatus),
            ["boot"] = lastStatus.AddHours(-2).ToUnixTimeMilliseconds(),
            ["character"] = new JsonObject { ["name"] = "Test Mage", ["guid"] = "0x50000A12" },
            ["level"] = 80,
        }.ToJsonString());
        File.WriteAllText(Path.Combine(_dir, SteerSpool.EventsFile), new JsonObject { ["seq"] = 1, ["boot"] = lastStatus.AddHours(-2).ToUnixTimeMilliseconds(), ["at_utc"] = SteerJson.Utc(lastStatus.AddHours(-1)), ["kind"] = "cycle", ["text"] = "autopilot cycle n=1 state=trip why=none kills=200 xp=4000000 s=3600" }.ToJsonString() + "\n");
        var equipped = Path.Combine(_dir, "sheets", "equipped.json");
        File.WriteAllText(equipped, """{"section":"equipped","items":[{"guid":"0x80000001","name":"Amuli Coat"}]}""");
        File.SetLastWriteTimeUtc(equipped, lastStatus.AddMinutes(-5).UtcDateTime);
        _run = new RunFolder(_dir, _clock);
        _tools = new McpTools(_run, null, new Redactor(), McpRole.Observer, _clock);
    }

    public void Dispose()
    {
        _run.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task The_digest_opens_by_saying_the_game_is_not_writing_and_since_when()
    {
        var digest = (await Call("digest")).Body!.GetValue<string>();
        Assert.StartsWith("offline since_utc=2026-11-24T17:40:00Z ago=20m ", digest, StringComparison.Ordinal);
        Assert.Contains("at run=sprint20 ", digest, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sheet_answers_its_saved_copy_with_the_copys_age_and_sends_no_probe()
    {
        var answer = await Call("sheet", new JsonObject { ["section"] = "equipped" });
        Assert.Null(answer.Refusal);
        Assert.Equal("Amuli Coat", answer.Body!["items"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(1500, answer.Body!["offline"]!["copy_age_s"]!.GetValue<double>()); // written 25 minutes before now
        Assert.Equal(1200, answer.Body!["offline"]!["ago_s"]!.GetValue<double>());
        Assert.False(Directory.Exists(Path.Combine(_dir, "inbox")));
    }

    [Fact]
    public async Task A_section_with_no_saved_copy_is_refused_offline_by_name()
    {
        var answer = await Call("sheet", new JsonObject { ["section"] = "spells" });
        Assert.StartsWith("offline: the game is not running", answer.Refusal, StringComparison.Ordinal);
        Assert.Contains("no saved copy of the spells sheet", answer.Refusal, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_dir, "inbox")));
    }

    [Fact]
    public async Task The_stats_window_ends_at_her_last_status_so_the_time_offline_is_not_her_runs()
    {
        var stats = (await Call("stats", new JsonObject { ["recent"] = false })).Body!;
        Assert.Equal(7200, stats["window"]!["elapsed_s"]!.GetValue<double>()); // boot to her last status, not to now
        Assert.Equal(100, stats["rates_per_hour"]!["kills"]!.GetValue<double>());
        Assert.Equal(1200, stats["offline"]!["ago_s"]!.GetValue<double>());
    }

    [Fact]
    public async Task The_status_tool_carries_the_offline_block()
    {
        var status = (await Call("status")).Body!;
        Assert.Equal("20m", status["offline"]!["ago"]!.GetValue<string>());
    }

    [Fact]
    public async Task Offline_the_reads_take_her_last_picture_in_the_world_and_the_offline_line_keeps_the_last_status_time()
    {
        File.WriteAllText(Path.Combine(_dir, RunFolder.InWorldStatusFile), new JsonObject
        {
            ["v"] = 1,
            ["run"] = "sprint20",
            ["at_utc"] = SteerJson.Utc(Now.AddMinutes(-21)),
            ["character"] = new JsonObject { ["name"] = "Test Mage", ["guid"] = "0x50000A12" },
            ["level"] = 80,
            ["session"] = new JsonObject { ["phase"] = "InWorld" },
        }.ToJsonString());

        var digest = (await Call("digest")).Body!.GetValue<string>();
        Assert.StartsWith("offline since_utc=2026-11-24T17:40:00Z ago=20m ", digest, StringComparison.Ordinal);
        Assert.Contains("who name=\"Test Mage\" level=80 ", digest, StringComparison.Ordinal);
        Assert.Contains("phase=InWorld", digest, StringComparison.Ordinal);
        var status = (await Call("status")).Body!;
        Assert.StartsWith("her last picture in the world", status["offline"]!["values_from"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    private Task<ToolAnswer> Call(string name, JsonObject? args = null) => _tools.All.Single(t => t.Name == name).Run(args ?? new JsonObject(), CancellationToken.None);
}

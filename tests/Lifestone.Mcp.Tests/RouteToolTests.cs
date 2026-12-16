using System.Text.Json.Nodes;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary><c>route</c> (McpTools.Route.cs): read only, one generated ground's files from the checkout's grounds folder, refused by name for what it cannot read.</summary>
public sealed class RouteToolTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-route-tool-" + Guid.NewGuid().ToString("n"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private RunFolder Run()
    {
        var dir = Path.Combine(_dir, "cache", "avatar", "run");
        Directory.CreateDirectory(dir);
        return new RunFolder(dir);
    }

    private static ToolSpec Tool(RunFolder run) => new McpTools(run, null, new Redactor(), McpRole.Observer).All.Single(t => t.Name == "route");

    private static async Task<ToolAnswer> Call(ToolSpec tool, string json) => await tool.Run((JsonObject)JsonNode.Parse(json)!, CancellationToken.None);

    [Fact]
    public async Task It_is_read_only_and_refuses_a_bad_key_a_missing_folder_and_an_unknown_ground_by_name()
    {
        using var run = Run();
        var tool = Tool(run);
        Assert.True(tool.ReadOnly);
        Assert.StartsWith("bad-args:", (await Call(tool, """{"ground":"../x"}""")).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("no-grounds:", (await Call(tool, """{"ground":"auto-a-cave-018b"}""")).Refusal, StringComparison.Ordinal);

        Directory.CreateDirectory(Path.Combine(_dir, "cache", "auto-ground", "ready", "Her"));
        Assert.StartsWith("unknown-ground:", (await Call(tool, """{"ground":"auto-a-cave-018b"}""")).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_answers_a_grounds_files_as_the_route_reply_and_reads_no_file_it_was_not_named()
    {
        const string key = "auto-a-cave-018b";
        var folder = Path.Combine(_dir, "cache", "auto-ground", "ready", "Her", key);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, key + ".json"), """{ "key": "auto-a-cave-018b", "name": "A Cave" }""");
        File.WriteAllText(Path.Combine(folder, key + ".proof.json"), """{ "refusals": [] }""");

        using var run = Run();
        var answer = await Call(Tool(run), """{"ground":"auto-a-cave-018b"}""");

        Assert.Null(answer.Refusal);
        var body = (JsonObject)answer.Body!;
        Assert.Equal(key, body["ground"]!.GetValue<string>());
        Assert.Contains("Nothing has been sent.", body["text"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_dir, "cache", "avatar", "run", "inbox")));
    }
}

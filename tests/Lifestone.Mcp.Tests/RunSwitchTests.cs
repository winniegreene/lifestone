using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// A server started with <c>--mcp-runs-root</c>: each call reads the run whose status.json was written last, the runs tool lists them, and the
/// digest names the run it read. The test writes run folders and sets their status files' times on the test clock.
/// </summary>
public sealed class RunSwitchTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 17, 0, 0, TimeSpan.Zero);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lifestone-mcp-runs-" + Guid.NewGuid().ToString("N"));
    private readonly TestClock _clock = new(Now);

    public RunSwitchTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void The_picker_lists_the_runs_with_a_status_the_newest_first_and_reads_the_newest()
    {
        WriteRun("sprint19", "Qwinnie", -3600);
        WriteRun("sprint20", "Qwinnie", -5);
        Directory.CreateDirectory(Path.Combine(_root, "empty"));

        var picker = new RunPicker(_root, _clock);
        Assert.Equal(["sprint20", "sprint19"], picker.List().Select(r => r.Name));
        Assert.Equal([true, false], picker.List().Select(r => r.Live));
        var (run, why) = picker.Current();
        Assert.Equal("sprint20", run!.Name);
        Assert.Equal("the newest status.json under the root", why);
    }

    [Fact]
    public void An_empty_root_is_refused_by_name()
    {
        var (run, why) = new RunPicker(_root, _clock).Current();
        Assert.Null(run);
        Assert.StartsWith("no-run:", why, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_call_reads_the_run_written_last_and_the_digest_names_it()
    {
        WriteRun("sprint19", "Older Mage", -60);
        WriteRun("sprint20", "Newer Mage", -2);
        using var runs = Switch();

        Assert.Contains("at run=sprint20", await Digest(runs), StringComparison.Ordinal);
        Assert.Contains("name=\"Newer Mage\"", await Digest(runs), StringComparison.Ordinal);

        // sprint19's desk writes again, after the scan has stood its time: the next call reads it.
        _clock.Advance(RunPicker.Rescan + TimeSpan.FromSeconds(1));
        WriteRun("sprint19", "Older Mage", 0);
        Assert.Contains("at run=sprint19", await Digest(runs), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_gear_page_prefers_live_Qwinnie_in_a_linked_worktree_and_keeps_same_named_runs_separate()
    {
        var otherRoot = Path.Combine(_root, "linked worktree", "cache", "avatar");
        var dora = WriteRun("daily", "Dora", -1);
        var qwinnie = WriteRun("daily", "Qwinnie", -2, otherRoot);
        var picker = new RunPicker(_root, [otherRoot, otherRoot], _clock);
        using var runs = Switch(picker);

        Assert.Equal([dora, qwinnie], picker.List().Select(r => r.Directory));
        Assert.Equal(qwinnie, runs.CurrentDirectory);
        Assert.Contains("who name=Qwinnie ", await Digest(runs), StringComparison.Ordinal);
        Assert.Equal(dora, new RunPicker(_root, _clock).Current().Run?.Directory);

        _clock.Advance(TimeSpan.FromSeconds(RunPicker.LiveSeconds + 1));
        WriteRun("daily", "Dora", 0);
        Assert.Equal(dora, runs.CurrentDirectory);
        Assert.Contains("who name=Dora ", await Digest(runs), StringComparison.Ordinal);

        _clock.Advance(RunPicker.Rescan);
        WriteRun("daily", "Qwinnie", -1, otherRoot);
        WriteRun("daily", "Dora", 0);
        Assert.Equal(qwinnie, runs.CurrentDirectory);
        Assert.Contains("who name=Qwinnie ", await Digest(runs), StringComparison.Ordinal);
    }

    [Fact]
    public void The_gear_page_discovers_a_run_that_starts_later_in_a_registered_root()
    {
        var otherRoot = Path.Combine(_root, "linked", "cache", "avatar");
        var picker = new RunPicker(_root, [otherRoot], _clock);
        Assert.Null(picker.Current().Run);

        _clock.Advance(RunPicker.Rescan);
        var run = WriteRun("daily", "Dora", 0, otherRoot);
        Assert.Equal(run, picker.Current().Run?.Directory);
    }

    [Fact]
    public async Task The_runs_tool_is_listed_before_help_and_help_names_the_run_read()
    {
        WriteRun("sprint20", "Qwinnie", -1);
        using var runs = Switch();
        var names = runs.All.Select(t => t.Name).ToList();
        Assert.Equal(names.IndexOf("help") - 1, names.IndexOf("runs"));

        var listed = (await runs.All.Single(t => t.Name == "runs").Run(new JsonObject(), CancellationToken.None)).Body!;
        Assert.Equal("sprint20", listed["current"]!["name"]!.GetValue<string>());
        Assert.True(listed["current"]!["live"]!.GetValue<bool>());

        var help = (await runs.All.Single(t => t.Name == "help").Run(new JsonObject(), CancellationToken.None)).Body!;
        Assert.Equal("sprint20", help["run"]!["name"]!.GetValue<string>());
        Assert.Contains(help["tools"]!.AsArray(), t => t!["name"]!.GetValue<string>() == "runs");
    }

    [Theory]
    [InlineData(new[] { "--mcp-runs-root=cache/avatar" }, null)]
    [InlineData(new[] { "--mcp-runs-root=cache/avatar", "--mcp-run-dir=cache/avatar/sprint20" }, "two-run-options")]
    [InlineData(new string[0], "no-run-dir")]
    public void The_runs_root_stands_in_place_of_the_run_folder(string[] args, string? refusal)
    {
        var why = McpOptions.TryParse(args, out var options);
        if (refusal is null)
        {
            Assert.Null(why);
            Assert.Equal(("cache/avatar", (string?)null), (options!.RunsRoot, options.RunDirectory));
        }
        else
        {
            Assert.StartsWith(refusal, why, StringComparison.Ordinal);
        }
    }

    private RunSwitch Switch(RunPicker? picker = null)
    {
        return new RunSwitch(picker ?? new RunPicker(_root, _clock), folder => new McpTools(folder, null, new Redactor(), McpRole.Observer, _clock));
    }

    private static async Task<string> Digest(RunSwitch runs) =>
        (await runs.All.Single(t => t.Name == "digest").Run(new JsonObject(), CancellationToken.None)).Body!.GetValue<string>();

    // A run folder whose desk last wrote status.json the given seconds before the test clock's now.
    private string WriteRun(string name, string character, double secondsAgo, string? root = null)
    {
        var dir = Path.Combine(root ?? _root, name);
        Directory.CreateDirectory(dir);
        var at = _clock.GetUtcNow().AddSeconds(secondsAgo);
        var path = Path.Combine(dir, SteerSpool.StatusFile);
        File.WriteAllText(path, new JsonObject { ["v"] = 1, ["run"] = name, ["at_utc"] = SteerJson.Utc(at), ["character"] = new JsonObject { ["name"] = character, ["guid"] = "0x50000A12" } }.ToJsonString());
        File.SetLastWriteTimeUtc(path, at.UtcDateTime);
        return dir;
    }
}

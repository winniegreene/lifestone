using System.ComponentModel;
using System.Diagnostics;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// tools/grounds-ready.ps1's gathering, run with -GatherOnly on a written output folder (nothing is built, proved or generated), and tools/climb.ps1's <c>-GroundsDir ready</c> with -PlanOnly.
/// </summary>
public sealed class GroundsReadyScriptTests : IDisposable
{
    private const string Walk = "TODO(auto-ground-way-in-walk): the way in's walk proof did not arrive on every leg";
    private const string Body = "TODO(auto-ground-body-run): the dungeon's walk proof did not arrive on every leg";
    private const string Plates = "TODO(auto-ground-plates): 3 pressure plates";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lifestone-ready-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void The_newest_result_of_each_dungeon_is_gathered_unless_a_refusal_no_walk_clears_stands()
    {
        Ground("old", "auto-twice-0001", 2, "older");
        Ground("new", "auto-twice-0001", 1, "newer");
        Ground("old", "auto-passed-before-0002", 2, "stood");
        Ground("new", "auto-passed-before-0002", 1, "stands no more", Plates);
        Ground("new", "auto-walks-0003", 1, "walks", Walk, Body);
        Ground("new", "auto-mixed-0004", 1, "mixed", Walk, Plates);

        var first = Gather();

        Assert.Contains("4 dungeon(s) have a result; 2 gathered (0 as they were, 2 copied), 0 removed, 2 left out", first, StringComparison.Ordinal);
        Assert.Equal(["auto-twice-0001", "auto-walks-0003"], Ready());
        Assert.Equal("newer", File.ReadAllText(ReadyFile("auto-twice-0001", ".json")));
    }

    [Fact]
    public void A_gathered_ground_is_left_as_it_is_until_its_source_changes_and_removed_when_it_no_longer_qualifies()
    {
        Ground("new", "auto-kept-0001", 2, "kept");
        Ground("new", "auto-gone-0002", 2, "gone");
        Gather();

        // A re-prove writes the ready folder's proof: the gathering leaves it while the source is the same.
        File.WriteAllText(ReadyFile("auto-kept-0001", ".proof.json"), "{\"refusals\":[],\"walk_code\":\"proved here\"}");
        Ground("newer", "auto-gone-0002", 1, "gone, made again", Plates);
        Directory.CreateDirectory(Path.Combine(_root, "ready", "Someone", "auto-not-mine-0003"));

        var second = Gather();

        Assert.Contains("1 gathered (1 as they were, 0 copied), 1 removed", second, StringComparison.Ordinal);
        Assert.Contains("proved here", File.ReadAllText(ReadyFile("auto-kept-0001", ".proof.json")), StringComparison.Ordinal);
        Assert.Equal(["auto-kept-0001", "auto-not-mine-0003"], Ready()); // a folder without the script's mark is not removed

        Ground("newest", "auto-kept-0001", 0, "made again");
        Assert.Contains("1 gathered (0 as they were, 1 copied)", Gather(), StringComparison.Ordinal);
        Assert.Equal("made again", File.ReadAllText(ReadyFile("auto-kept-0001", ".json")));
    }

    [Fact]
    public void Climb_takes_the_word_ready_for_the_gathered_grounds_and_refreshes_them_before_the_run()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-Climber", "Qwinnie", "-GroundsDir", "ready");

        Assert.True(plan.ExitCode == 0, plan.Output);
        Assert.Contains("tools\\grounds-ready.ps1 -Her Qwinnie", plan.Output, StringComparison.Ordinal);
        Assert.Contains("--autopilot-grounds-dir=", plan.Output, StringComparison.Ordinal);
        Assert.Contains(Path.Combine("cache", "auto-ground", "ready", "Qwinnie"), plan.Output, StringComparison.Ordinal);
        Assert.Contains("-PlanOnly: nothing was started", plan.Output, StringComparison.Ordinal);
    }

    /// <summary>Writes one result: its profile (the text given, written <paramref name="daysAgo"/> days ago) and a proof with the refusals.</summary>
    private void Ground(string cacheKey, string key, int daysAgo, string profile, params string[] refusals)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "Someone", cacheKey, key)).FullName;
        var path = Path.Combine(folder, key + ".json");
        File.WriteAllText(path, profile);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-daysAgo));
        File.WriteAllText(Path.Combine(folder, key + ".proof.json"), "{\"refusals\":[" + string.Join(",", refusals.Select(r => "\"" + r + "\"")) + "]}");
    }

    private string Gather()
    {
        var run = Pwsh("-File", RepositoryFiles.PathOf("tools", "grounds-ready.ps1"), "-Her", "Someone", "-OutDir", _root, "-GatherOnly");
        Assert.True(run.ExitCode == 0, run.Output);
        return run.Output;
    }

    private string ReadyFile(string key, string extension) => Path.Combine(_root, "ready", "Someone", key, key + extension);

    private string[] Ready() => [.. Directory.EnumerateDirectories(Path.Combine(_root, "ready", "Someone")).Select(d => Path.GetFileName(d)).Order(StringComparer.Ordinal)];

    private static (int ExitCode, string Output) Pwsh(params string[] arguments)
    {
        var info = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add("-NoProfile");
        info.ArgumentList.Add("-NonInteractive");
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(info)!;
            var errors = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            Assert.True(process.WaitForExit(120_000), "PowerShell did not finish");
            return (process.ExitCode, output + errors.Result);
        }
        catch (Win32Exception e)
        {
            throw new InvalidOperationException("pwsh (PowerShell 7) is not installed", e);
        }
    }
}

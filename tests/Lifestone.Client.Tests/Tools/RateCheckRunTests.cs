using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// <c>tools\fight-sim.ps1 rate-check</c> on a pinned dungeon-fit run (docs/rating.md, "Accuracy"): the tool is run, and every case the rating calls safe and the simulator does not must be named in the file it writes. The cases are
/// worked out here again from the run's own files, so a case the tool left out fails the test. <c>Tier=Tool</c>: it runs the simulator's process and reads a run under the main checkout's <c>cache\</c>, so it is a lead's
/// check and no part of the default run. Another run: set <c>LIFESTONE_RATE_CHECK_RUN</c> to its folder.
/// </summary>
public sealed class RateCheckRunTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>The run the accuracy table of docs/rating.md was filled from.</summary>
    private const string PinnedRun = @"cache\dungeon-fit\runs\Qwinnie\8541812c42f7";

    /// <summary>The longest the tool is waited for: a few kinds through ACE and no grounds take under a minute beside other work.</summary>
    private static readonly TimeSpan ToolWait = TimeSpan.FromMinutes(10);

    [RequiresDatsFact]
    [Trait("Tier", "Tool")]
    public void Every_case_the_rating_calls_safe_and_the_simulator_does_not_is_named()
    {
        var run = Environment.GetEnvironmentVariable("LIFESTONE_RATE_CHECK_RUN") is { Length: > 0 } set ? set : Path.Combine(RepositoryFiles.MainCheckout, PinnedRun);
        var (sheet, kills, packs) = (Path.Combine(run, "sheet.json"), Path.Combine(run, "kills.json"), Path.Combine(run, "packs.json"));
        Assert.True(File.Exists(sheet) && File.Exists(kills) && File.Exists(packs), $"no dungeon-fit run with its sheet.json, kills.json and packs.json at {run}: set LIFESTONE_RATE_CHECK_RUN to one");

        // ---- the tool, on a few sampled kinds and without the grounds
        var report = Path.Combine(Path.GetTempPath(), "lifestone-rate-check-" + Guid.NewGuid().ToString("n"), "check.md");
        var start = new ProcessStartInfo("pwsh")
        {
            WorkingDirectory = RepositoryFiles.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in new[] { "-NoProfile", "-File", RepositoryFiles.PathOf("tools", "fight-sim.ps1"), "rate-check", "--run-dir", run, "--ace-kinds", "2", "--noise-kinds", "1", "--no-grounds", "--report", report })
        {
            start.ArgumentList.Add(argument);
        }

        using var tool = Process.Start(start)!;
        try
        {
            tool.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (InvalidOperationException)
        {
            // it has ended already
        }

        var errors = tool.StandardError.ReadToEndAsync();
        var printed = tool.StandardOutput.ReadToEndAsync();
        Assert.True(tool.WaitForExit(ToolWait), $"rate-check did not end in {ToolWait.TotalMinutes:0} minutes");
        output.WriteLine(printed.Result);
        Assert.True(tool.ExitCode == 0, $"rate-check ended with {tool.ExitCode}: {errors.Result}");
        var unsafeFile = Path.ChangeExtension(report, null) + "-unsafe.tsv";
        Assert.True(File.Exists(report) && File.Exists(unsafeFile), "rate-check wrote its report and the unsafe cases beside it");
        var named = File.ReadLines(unsafeFile).Skip(1).Select(l => l.Split('\t')).ToList();
        var namedKinds = named.Where(r => r[0] == "L2-kind").Select(r => uint.Parse(r[2], CultureInfo.InvariantCulture)).ToHashSet();
        var namedPacks = named.Where(r => r[0] == "L2-pack").Select(r => r[2]).ToHashSet(StringComparer.Ordinal);

        // ---- the same cases, worked out here from the run's files
        var killsText = File.ReadAllText(kills);
        var sim = SpotHer.FromJson(killsText) with { PackDeaths = SpotHer.PacksFromJson(File.ReadAllText(packs)) };
        var attackable = new Dictionary<uint, bool>();
        using (var doc = JsonDocument.Parse(killsText))
        {
            foreach (var c in doc.RootElement.GetProperty("creatures").EnumerateArray())
            {
                if (!c.TryGetProperty("error", out _))
                {
                    attackable[c.GetProperty("wcid").GetUInt32()] = !(c.TryGetProperty("attackable", out var a) && a.ValueKind == JsonValueKind.False);
                }
            }
        }

        var sheetText = File.ReadAllText(sheet);
        using var sheetDoc = JsonDocument.Parse(sheetText);
        var tables = HerTables.FromDats(fixture.Dats, sheetDoc.RootElement.GetProperty("save").GetProperty("account_name").GetString() ?? string.Empty);
        var rated = RatedSpotHer.Of(
            HerSheetFile.FromJson(sheetText, tables),
            RatedBody.FromSheetJson(sheetText),
            attackable.Keys,
            CreatureAttackTimes.For(fixture.Dats),
            CreaturePaces.For(fixture.Dats),
            tables,
            sim.DeathBar);

        var unnamed = new List<string>();
        var (kinds, packsUnsafe) = (0, 0);
        foreach (var (wcid, simKill) in sim.Kills.Where(k => k.Value.Attackable))
        {
            if (rated.Kills.TryGetValue(wcid, out var ratedKill) && ratedKill.SecondsPerKill is not null && SpotRanking.MostAtOnce(ratedKill, sim.DeathBar) > SpotRanking.MostAtOnce(simKill, sim.DeathBar))
            {
                kinds++;
                if (!namedKinds.Contains(wcid))
                {
                    unnamed.Add($"kind {simKill.Name} ({wcid})");
                }
            }
        }

        foreach (var (key, death) in sim.PackDeaths)
        {
            if (death > sim.DeathBar && rated.PackDeaths.TryGetValue(key, out var ratedDeath) && ratedDeath <= sim.DeathBar)
            {
                packsUnsafe++;
                if (!namedPacks.Contains(key))
                {
                    unnamed.Add("pack " + key);
                }
            }
        }

        output.WriteLine($"unsafe by this test's own count: {kinds} kinds, {packsUnsafe} packs; the tool named {namedKinds.Count} kinds and {namedPacks.Count} packs in {unsafeFile}");
        Assert.True(unnamed.Count == 0, $"{unnamed.Count} cases the rating calls safe and the simulator does not are not named by rate-check; the first: {string.Join("; ", unnamed.Take(10))}");
        Assert.Equal((kinds, packsUnsafe), (namedKinds.Count, namedPacks.Count));
        Assert.Contains($"rate-check: L2 unsafe: kinds {kinds}, packs {packsUnsafe}, named {kinds + packsUnsafe} in ", printed.Result, StringComparison.Ordinal);
        Directory.Delete(Path.GetDirectoryName(report)!, recursive: true); // kept when an assertion above fails, to be read
    }
}

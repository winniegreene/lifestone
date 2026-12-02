using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// tools/dora-lists.ps1 and tools/dora-join.ps1, with their pure parts in tools/lib/DoraLists.psm1 and tools/lib/DoraJoin.psm1 (docs/session.md section 221, "The lists" and "The join"), and the portable paths of
/// tools/fight-sim.ps1. The PC's lists are tried on a synthetic ranking and grounds folder, the Mac's on the committed ladder and profiles, the join on small CSVs. No backend, no game, no simulator.
/// </summary>
public sealed class DoraListsScriptTests : IDisposable
{
    private const string Overrides = "gates=ignore restock=grant leave_after_retreats=3 loot=on pick=file";
    private static readonly string ListsScript = RepositoryFiles.PathOf("tools", "dora-lists.ps1");
    private static readonly string JoinScript = RepositoryFiles.PathOf("tools", "dora-join.ps1");
    private static readonly string ListsModule = RepositoryFiles.PathOf("tools", "lib", "DoraLists.psm1").Replace('\\', '/');
    private static readonly string ClientProject = RepositoryFiles.PathOf("src", "Lifestone.Client", "Lifestone.Client.csproj").Replace('\\', '/');
    private readonly string _folder = Directory.CreateTempSubdirectory("lifestone-dora-lists-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Write(string name, string text)
    {
        var path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n"));
        return path;
    }

    private static string Sha256(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>A generated ground's folder: its profile and a proof for that text, with the refusals and walk code given.</summary>
    private void Ground(string cacheKey, string key, string landblock, int level, string walkCode, string refusals = "", bool otherText = false)
    {
        var profile = $"{{ \"key\": \"{key}\", \"landblocks\": [\"0x{landblock}\"] }}\n";
        var proofFor = otherText ? profile + " " : profile;
        Write($"grounds/{cacheKey}/{key}/{key}.json", profile);
        Write($"grounds/{cacheKey}/{key}/{key}.proof.json",
            $"{{ \"key\": \"{key}\", \"profile_sha256\": \"{Sha256(proofFor)}\", \"refusals\": [{refusals}], \"walk_code\": \"{walkCode}\", \"cache_key\": {{ \"level\": \"{level}\", \"run_key\": \"aaaabbbbcccc{level:D4}ffff\" }} }}\n");
    }

    /// <summary>The PowerShell walk code is the build's own, so a proof the game refuses as stale is refused by the list too.</summary>
    [Fact]
    public void The_scripts_walk_code_is_the_builds()
    {
        var run = Pwsh("-Command", $"Import-Module '{ListsModule}' -Force; 'CODE ' + (Get-DoraWalkCode -ClientProject '{ClientProject}')");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("CODE " + GeneratedGrounds.WalkCode, run.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The PC's list: the newest ranking of the level, its dungeons in order mapped by landblock to the grounds folder made from that ranking, the first 15 whose proof stands. A dungeon with no ground, a
    /// refusal, a stale walk code and a proof for another text are passed over by name; a level with no ranking is named and skipped.
    /// </summary>
    [Fact]
    public void The_pc_list_takes_the_rankings_first_15_dungeons_whose_proof_stands()
    {
        var code = GeneratedGrounds.WalkCode;
        var table = new StringBuilder("# Where Dora can hunt (level 60)\n\n## The 20 best of the 200 dungeons she can run\n\n| # | Dungeon | XP an hour at its best spot |\n|---|---|---|\n");
        for (var n = 1; n <= 20; n++)
        {
            var landblock = $"{0x1000 + n:X4}";
            table.Append($"| {n} | Dungeon {n} ({"0x" + landblock}) | {n} M |\n");
            var key = n == 7 ? $"auto-another-name-{landblock.ToLowerInvariant()}" : $"auto-dungeon-{n}-{landblock.ToLowerInvariant()}";
            switch (n)
            {
                case 2: break; // no ground made
                case 3: Ground("c60", key, landblock, 60, code, "\"TODO(auto-ground-body-run): the dungeon's walk proof has not run\""); break;
                case 4: Ground("c60", key, landblock, 60, "0000000000000000000000000000000000000000000000000000000000000000"); break;
                case 5: Ground("c60", key, landblock, 60, code, otherText: true); break;
                default: Ground("c60", key, landblock, 60, code); break;
            }
        }

        table.Append("\n## Shut to her, best first\n\n| Dungeon | XP |\n|---|---|\n| Shut One (0x2001) | 9 M |\n");
        Write("runs/aaaabbbbcccc/level-60/fit.md", "# old\n\n## The 1 best of the 1 dungeons she can run\n\n| # | Dungeon |\n|---|---|\n| 1 | Old (0x1002) |\n");
        File.SetLastWriteTimeUtc(Path.Combine(_folder, "runs", "aaaabbbbcccc", "level-60", "fit.md"), DateTime.UtcNow.AddDays(-1));
        Write("runs/aaaabbbbcccc0060/level-60/fit.md", table.ToString());
        Ground("c80", "auto-dungeon-1-1001", "1001", 80, code); // another level's folder: not read for 60

        var run = Pwsh("-File", ListsScript, "-Machine", "pc", "-Levels", "40,60", "-Out", Path.Combine(_folder, "out"), "-RankingRoot", Path.Combine(_folder, "runs"), "-GroundsDir", Path.Combine(_folder, "grounds"));

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("level 40: no ranking under", run.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_folder, "out", "pc-level-40.txt")));
        var list = File.ReadAllText(Path.Combine(_folder, "out", "pc-level-60.txt"));
        var lines = list.Split('\n').Where(l => l.Length > 0 && l[0] != '#').ToArray();
        string[] taken = [.. new[] { 1, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19 }.Select(n => n == 7 ? "auto-another-name-1007" : $"auto-dungeon-{n}-{0x1000 + n:x4}")];
        Assert.Equal(taken.Select(k => $"level-60 | {k} | 20 | {Overrides}"), lines);
        Assert.Contains("# grounds: " + Path.Combine(_folder, "grounds", "c60"), list, StringComparison.Ordinal);
        Assert.Contains("# passed over: #2 Dungeon 2 (0x1002): no generated ground auto-*-1002 in the folder", list, StringComparison.Ordinal);
        Assert.Contains("# passed over: #3 Dungeon 3 (0x1003): auto-dungeon-3-1003 may not be hunted: TODO(auto-ground-body-run)", list, StringComparison.Ordinal);
        Assert.Contains("# passed over: #4 Dungeon 4 (0x1004): auto-dungeon-4-1004 may not be hunted: stale-walk-proof: the proof was made by walk code 000000000000", list, StringComparison.Ordinal);
        Assert.Contains("# passed over: #5 Dungeon 5 (0x1005): auto-dungeon-5-1005 may not be hunted: the profile's text is not the one its proof was made for", list, StringComparison.Ordinal);
        Assert.DoesNotContain("auto-dungeon-20-1014", list, StringComparison.Ordinal);
    }

    /// <summary>The Mac's lists: every hand ground of a rung whose band holds the level, ground and alternates, from the committed ladder and profiles.</summary>
    [Fact]
    public void The_mac_lists_hold_the_hand_grounds_whose_ladder_range_covers_each_level()
    {
        var run = Pwsh("-File", ListsScript, "-Machine", "mac", "-Levels", "40,60,80,100,120", "-Out", Path.Combine(_folder, "mac"));

        Assert.Equal(0, run.ExitCode);
        string[] barracks = ["tusker-barracks", "tusker-quarters", "tusker-temple-fort-tethana"];
        string[] armory = ["tusker-armory", "tusker-holding", "tusker-quarters", "tusker-temple-fort-tethana", "black-spawn-den-aluvian"];
        foreach (var (level, grounds) in new[] { (40, barracks), (60, armory), (80, armory), (100, armory), (120, armory) })
        {
            var lines = File.ReadAllLines(Path.Combine(_folder, "mac", $"mac-level-{level}.txt")).Where(l => l.Length > 0 && l[0] != '#');
            Assert.Equal(grounds.Select(g => $"level-{level} | {g} | 20 | {Overrides}"), lines);
        }
    }

    private const string KindsHeader = "ground,kind,kills,live_casts_a_kill,sim_casts_a_kill,sim_s_a_kill,sim_xp_h_1,sim_death_1_pct,on_her_max,source";
    private const string RetreatsHeader = "ground,time_utc,what,health_at,attackers,incoming_s,heal_s,sim_pack_death_pct,sim_pack_fight_s,source";

    /// <summary>
    /// The join: two batches' rows under their one header; the misses of kinds with 20 kills or more against the bar (10 % on seconds a kill, 15 % on damage taken a second, of live), one at a time apart
    /// from packs; the retreats from packs the simulator gives under 5 % deaths; a header that differs refused by name; and the measure's kinds.csv, which lacks the bar's live columns, named as a TODO.
    /// The figures are the test's own, not the game's.
    /// </summary>
    [Fact]
    public void The_join_merges_the_batches_and_names_the_misses()
    {
        const string bar = KindsHeader + ",live_s_a_kill,live_dmg_s,sim_dmg_s_1";
        Write("a/kinds.csv", bar + "\n" +
            "g1,Golem (1),25,2,2,10.0,1,0,1,x,9.0,1.00,1.10\n" +     // seconds +11.1 %: a miss, one at a time
            "g1,Wisp (2),30,2,2,10.0,1,0,3,\"a, b\",10.5,2.00,2.0\n" + // -4.8 %, 0 %: within, packs
            "g1,Ghoul (4),20,2,2,10.0,1,0,2,x,10.0,1.00,1.20\n");     // damage +20 %: a miss, packs
        Write("b/kinds.csv", bar + "\n" + "g2,Rat (3),5,2,2,99.0,1,0,1,x,1.0,1.0,1.0\n"); // 5 kills: not judged
        Write("a/retreats.csv", RetreatsHeader + "\n" +
            "g1,2026-12-01T18:37:06Z,retreat (losing-race),180/273,2 on her,17.8,5.3,1.5,20.3,x\n" +
            "g1,2026-12-01T18:40:06Z,retreat,180/273,3 on her,17.8,5.3,12.0,20.3,x\n" +
            "g1,2026-12-01T18:45:06Z,death,,1 on her,,,,,not simulated\n");
        Write("b/retreats.csv", RetreatsHeader + "\n");
        Write("a/grounds.csv", "ground,kills\ng1,75\n");
        Write("b/grounds.csv", "ground,kills\ng2,5\n");

        var run = Pwsh("-File", JoinScript, "-In", Path.Combine(_folder, "a") + "," + Path.Combine(_folder, "b"), "-Out", Path.Combine(_folder, "joined"));

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(["ground,kills", "g1,75", "g2,5"], File.ReadAllLines(Path.Combine(_folder, "joined", "grounds.csv")));
        Assert.Equal(5, File.ReadAllLines(Path.Combine(_folder, "joined", "kinds.csv")).Length);
        var misses = File.ReadAllText(Path.Combine(_folder, "joined", "misses.md")).ReplaceLineEndings("\n");
        var one = misses[misses.IndexOf("## Misses, one at a time", StringComparison.Ordinal)..misses.IndexOf("## Misses, packs", StringComparison.Ordinal)];
        var packs = misses[misses.IndexOf("## Misses, packs", StringComparison.Ordinal)..misses.IndexOf("## Retreats", StringComparison.Ordinal)];
        Assert.Contains("| a | g1 | Golem (1) | 25 | seconds a kill: live 9.00, simulator 10.00, +11.1 % |", one, StringComparison.Ordinal);
        Assert.Contains("| a | g1 | Ghoul (4) | 20 | damage taken a second: live 1.00, simulator 1.20, +20.0 % |", packs, StringComparison.Ordinal);
        Assert.Contains("Within the bar: 1 kind(s): Wisp (2) on g1 (a, 30 kills).", packs, StringComparison.Ordinal);
        Assert.DoesNotContain("Rat (3)", misses, StringComparison.Ordinal);
        Assert.Contains("| a | g1 | 2026-12-01T18:37:06Z | retreat (losing-race) | 180/273 | 2 on her | 1.5 %, 20.3 s |", misses, StringComparison.Ordinal);
        Assert.DoesNotContain("18:40:06", misses, StringComparison.Ordinal);
        Assert.Contains("Retreats with no simulated pack: 1", misses, StringComparison.Ordinal);
        Assert.DoesNotContain("TODO(dora-measure-kind-bar)", misses, StringComparison.Ordinal);

        // The measure's own kinds.csv holds sim_s_a_kill only: the bar's live columns are named as missing, and the kind waits on them.
        Write("c/kinds.csv", KindsHeader + "\ng1,Golem (1),25,2,2,10.0,1,0,1,x\n");
        var measured = Pwsh("-File", JoinScript, "-In", Path.Combine(_folder, "c"), "-Out", Path.Combine(_folder, "joined-c"));
        Assert.Equal(0, measured.ExitCode);
        var waits = File.ReadAllText(Path.Combine(_folder, "joined-c", "misses.md"));
        Assert.Contains("TODO(dora-measure-kind-bar): kinds.csv holds no live_s_a_kill, live_dmg_s, sim_dmg_s_1", waits, StringComparison.Ordinal);
        Assert.Contains("Not judged in full: Golem (1) on g1 (c, 25 kills): seconds a kill (no live_s_a_kill), damage taken a second (no live_dmg_s)", waits, StringComparison.Ordinal);

        // Batches measured by different tools are refused by name.
        var refused = Pwsh("-File", JoinScript, "-In", Path.Combine(_folder, "a") + "," + Path.Combine(_folder, "c"), "-Out", Path.Combine(_folder, "joined-ac"));
        Assert.Equal(1, refused.ExitCode);
        Assert.Contains("[join] REFUSED: join: " + Path.Combine(_folder, "c", "kinds.csv") + " starts with the header", refused.Output, StringComparison.Ordinal);
    }

    /// <summary>tools/fight-sim.ps1 builds its paths so that macOS runs it: forward slashes, the platform's dotnet name and PATH separator. Its runs are the lead's Tool-tier tests (BestiaryParityRunTests and the others).</summary>
    [Fact]
    public void The_fight_simulators_launcher_builds_portable_paths()
    {
        // The code after the help block, without its comment lines and the one pattern that matches either separator.
        var text = File.ReadAllText(RepositoryFiles.PathOf("tools", "fight-sim.ps1")).ReplaceLineEndings("\n");
        var code = string.Join('\n', text[text.IndexOf("Set-StrictMode", StringComparison.Ordinal)..].Split('\n')
            .Where(l => !l.TrimStart().StartsWith('#') && !l.Contains("-notmatch", StringComparison.Ordinal)));

        Assert.DoesNotContain("dotnet.exe", code, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"Join-Path[^\n]*'[^'\n]*\\[^'\n]*'", code);
        Assert.DoesNotMatch(@"Join-Path[^\n]*""[^""\n]*\\[^""\n]*""", code);
        Assert.Contains("[IO.Path]::PathSeparator", code, StringComparison.Ordinal);
        Assert.Contains("Get-LifestoneExe", code, StringComparison.Ordinal);
    }

    private static (int ExitCode, string Output) Pwsh(params string[] arguments)
    {
        foreach (var shell in new[] { "pwsh", "powershell" })
        {
            var info = new ProcessStartInfo(shell) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add("-NoProfile");
            info.ArgumentList.Add("-NonInteractive");
            foreach (var argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            try
            {
                using var process = Process.Start(info)!;
                var errorTask = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEnd();
                Assert.True(process.WaitForExit(120_000), "PowerShell did not finish within 120 s");
                return (process.ExitCode, output + errorTask.Result);
            }
            catch (Win32Exception)
            {
                // that shell is not installed: try the next
            }
        }

        throw new InvalidOperationException("neither pwsh nor powershell is installed");
    }
}

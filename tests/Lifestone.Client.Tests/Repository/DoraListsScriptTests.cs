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

    private const string KindsHeader = "ground,kind,crowd,kills,live_casts_a_kill,live_bolts_a_kill,sim_casts_a_kill,sim_s_a_kill,sim_xp_h_1,sim_death_1_pct,on_her_max,timed_kills,live_s_a_kill,live_s_a_kill_strat,live_open_m,live_hands_wait_s,live_send_wait_s,live_cast_overhead_s,her_spell,sim_spell,sim_s_a_kill_her_spell,sim_s_a_kill_all_in,live_dmg_s,sim_dmg_s_1,live_dmg_spans,live_dmg_left_out,live_dmg_s_alone,sim_dmg_s_1_alone,live_dmg_spans_alone,sim_s_a_kill_healed,sim_casts_a_kill_healed,source";
    private const string OlderKindsHeader = "ground,kind,kills,live_casts_a_kill,sim_casts_a_kill,sim_s_a_kill,sim_xp_h_1,sim_death_1_pct,on_her_max,source";
    private const string RetreatsHeader = "ground,time_utc,what,health_at,attackers,incoming_s,heal_s,sim_pack_death_pct,sim_pack_fight_s,source";
    private const string PacksHeader = "ground,composition,pack,engagements,cleared,retreats,deaths,timed_clears,live_clear_s_mean,live_clear_s_median,live_dmg_a_pack,live_open_m,live_hands_wait_s,live_send_wait_s,live_cast_overhead_s,live_switch_s,live_switch_degrees,live_start_health,live_start_stamina,live_start_mana,sim_clear_s,sim_death_pct,source";

    /// <summary>
    /// The join: two batches' rows under their one header; the misses of kinds with 20 kills or more on a ground, alone or in packs, judged on their one-at-a-time row against the bar (10 % on seconds a kill, 15 % on damage taken a second, of live), the
    /// per-kill pack rows left unjudged; each pack composition with 10 engagements or more judged on its clear seconds, report-only; the retreats from packs the simulator gives under 5 % deaths; a
    /// header that differs refused by name; and a kinds.csv of the older measure, which lacks the bar's columns, named. Damage a second is weighted by the spans each row rests on, and its line names
    /// them. The figures are the test's own, not the game's.
    /// </summary>
    [Fact]
    public void The_join_merges_the_batches_and_names_the_misses()
    {
        Write("a/kinds.csv", KindsHeader + "\n" +
            "g1,Golem (1),one at a time,25,2,2,2,10.0,1,0,1,25,10.0,9.0,4.0,0.1,0.2,0.1,Bolt,Bolt,10.0,14.0,1.00,1.10,30,0,1.00,1.10,25,,,x\n" +   // stratified seconds +11.1 % (sim_s_a_kill_her_spell, not the all-in 14.0; not the raw 10.0): a miss, one at a time
            // A second run's row of the Golem: its damage weighs by its 2 spans, not its 5 kills ((30 x 1.00 + 2 x 3.00) / 32 = 1.125 against 1.10, -2.2 %; by the kills it would be 1.33, -17.5 %).
            "g1,Golem (1),one at a time,5,2,2,2,10.0,1,0,1,5,10.0,9.0,4.0,0.1,0.2,0.1,Bolt,Bolt,10.0,14.0,3.00,1.10,2,0,3.00,1.10,2,,,x\n" +
            "g1,Wisp (2),packs,30,2,2,2,10.0,1,0,3,30,10.5,,4.0,0.1,0.2,0.1,Bolt,Bolt,10.0,14.0,2.00,2.0,,,,,,,,\"a, b\"\n" +     // -4.8 %, 0 %: within, packs
            "g1,Ghoul (4),packs,20,2,2,2,10.0,1,0,0,20,10.0,,4.0,0.1,0.2,0.1,Bolt,Bolt,10.0,14.0,1.00,1.20,,,,,,,,x\n" +          // damage +20 %: a miss, in packs by its crowd column though on_her_max is 0
            "g1,Bat (5),one at a time,8,2,2,2,6.0,1,0,1,8,6.0,6.2,4.0,0.1,0.2,0.1,Bolt,Bolt,6.0,8.0,1.00,1.00,18,2,1.40,1.20,8,,,x\n" +     // 8 alone, 20 in all with its packs below: judged, within (-3.2 %); damage over 18 spans
            "g1,Bat (5),packs,12,2,2,2,6.0,1,0,2,12,9.0,,4.0,0.1,0.2,0.1,Bolt,Bolt,6.0,8.0,,1.20,,,,,,,,x\n");
        Write("b/kinds.csv", KindsHeader + "\n" + "g2,Rat (3),one at a time,5,2,2,2,99.0,1,0,1,5,1.0,1.0,4.0,0.1,0.2,0.1,Bolt,Bolt,99.0,99.0,1.0,1.0,1,0,1.0,1.0,1,,,x\n"); // 5 kills: not judged
        Write("a/retreats.csv", RetreatsHeader + "\n" +
            "g1,2026-12-01T18:37:06Z,retreat (losing-race),180/273,2 on her,17.8,5.3,1.5,20.3,x\n" +
            "g1,2026-12-01T18:40:06Z,retreat,180/273,3 on her,17.8,5.3,12.0,20.3,x\n" +
            "g1,2026-12-01T18:45:06Z,death,,1 on her,,,,,not simulated\n");
        Write("b/retreats.csv", RetreatsHeader + "\n");
        Write("a/packs.csv", PacksHeader + "\n" +
            "g1,2x Golem,1x2,12,12,0,0,12,20.0,19.5,30.0,,,,,,,,,,22.5,1.0,x\n" +                          // clear seconds +12.5 %: a miss
            "g1,\"1x Golem, 1x Wisp\",\"1x1,2x1\",11,10,1,0,10,20.0,20.0,10.0,,,,,,,,,,21.0,2.0,x\n" +     // +5.0 %: within
            "g1,3x Wisp,2x3,4,4,0,0,4,30.0,30.0,10.0,,,,,,,,,,25.0,0.5,x\n" +                              // 4 timed: under the floor
            "g1,4x Rat,,10,10,0,0,10,30.0,30.0,10.0,,,,,,,,,,,,\"tag t; not simulated: Rat: no weenie\"\n"); // no simulator: named
        Write("a/grounds.csv", "ground,kills\ng1,75\n");
        Write("b/grounds.csv", "ground,kills\ng2,5\n");

        var run = Pwsh("-File", JoinScript, "-In", Path.Combine(_folder, "a") + "," + Path.Combine(_folder, "b"), "-Out", Path.Combine(_folder, "joined"));

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(["ground,kills", "g1,75", "g2,5"], File.ReadAllLines(Path.Combine(_folder, "joined", "grounds.csv")));
        Assert.Equal(8, File.ReadAllLines(Path.Combine(_folder, "joined", "kinds.csv")).Length);
        var misses = File.ReadAllText(Path.Combine(_folder, "joined", "misses.md")).ReplaceLineEndings("\n");
        var one = misses[misses.IndexOf("## Misses, one at a time", StringComparison.Ordinal)..misses.IndexOf("## Packs, by the time to clear (report-only)", StringComparison.Ordinal)];
        var packs = misses[misses.IndexOf("## Packs, by the time to clear (report-only)", StringComparison.Ordinal)..misses.IndexOf("## Retreats", StringComparison.Ordinal)];
        Assert.Contains("| a | g1 | Golem (1) | 30 (30 alone) | seconds a kill: live 9.00, simulator 10.00, +11.1 % |", one, StringComparison.Ordinal);
        Assert.DoesNotContain("damage taken a second: live 1.1", one, StringComparison.Ordinal);
        Assert.Contains("Within the bar: 1 kind(s): Bat (5) on g1 (a, 20 kills, 8 alone; damage on 18 spans, 8 alone, 2 kill(s) in packs left out).", one, StringComparison.Ordinal);
        // The per-kill pack rows (Wisp and Ghoul) are kept in kinds.csv and not judged: the packs are judged on their clear seconds, report-only.
        Assert.DoesNotContain("Ghoul (4)", misses, StringComparison.Ordinal);
        Assert.DoesNotContain("Wisp (2)", misses, StringComparison.Ordinal);
        Assert.Contains("The per-kill pack rows of kinds.csv (2 group(s) of 20 kills or more) are not judged: a kill in a pack is timed from her first cast at it", packs, StringComparison.Ordinal);
        Assert.Contains("| a | g1 | 2x Golem | 12 (12) | clear seconds: live 20.0, simulator 22.5, +12.5 % |", packs, StringComparison.Ordinal);
        Assert.Contains("Within: 1 composition(s): 1x Golem, 1x Wisp on g1 (a, 10 timed: clear seconds: live 20.0, simulator 21.0, +5.0 %).", packs, StringComparison.Ordinal);
        Assert.Contains("Not judged: 4x Rat on g1 (a, 10 timed): no sim_clear_s: not simulated: Rat: no weenie.", packs, StringComparison.Ordinal);
        Assert.Contains("Under 10 engagements timed and cleared: 1 composition(s).", packs, StringComparison.Ordinal);
        Assert.Equal(5, File.ReadAllLines(Path.Combine(_folder, "joined", "packs.csv")).Length);
        Assert.Contains("no packs.csv in " + Path.Combine(_folder, "b"), misses, StringComparison.Ordinal);
        Assert.DoesNotContain("Rat (3)", misses, StringComparison.Ordinal);
        Assert.Contains("| a | g1 | 2026-12-01T18:37:06Z | retreat (losing-race) | 180/273 | 2 on her | 1.5 %, 20.3 s |", misses, StringComparison.Ordinal);
        Assert.DoesNotContain("18:40:06", misses, StringComparison.Ordinal);
        Assert.Contains("Retreats with no simulated pack: 1", misses, StringComparison.Ordinal);
        Assert.DoesNotContain("older tools/dora-measure.ps1", misses, StringComparison.Ordinal);

        // A kinds.csv of the older measure has none of the bar's columns: they are named as missing, and the kind waits on them.
        Write("c/kinds.csv", OlderKindsHeader + "\ng1,Golem (1),25,2,2,10.0,1,0,1,x\n");
        var measured = Pwsh("-File", JoinScript, "-In", Path.Combine(_folder, "c"), "-Out", Path.Combine(_folder, "joined-c"));
        Assert.Equal(0, measured.ExitCode);
        var waits = File.ReadAllText(Path.Combine(_folder, "joined-c", "misses.md"));
        Assert.Contains("kinds.csv holds no live_s_a_kill_strat, sim_s_a_kill_her_spell, live_dmg_s, sim_dmg_s_1: it was measured by an older tools/dora-measure.ps1", waits, StringComparison.Ordinal);
        Assert.Contains("Not judged in full: Golem (1) on g1 (c, 25 kills, 25 alone): seconds a kill (no live_s_a_kill_strat), damage taken a second (no live_dmg_s)", waits, StringComparison.Ordinal);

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

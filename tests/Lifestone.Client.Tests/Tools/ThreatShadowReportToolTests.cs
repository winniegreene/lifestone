using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// <c>tools\threat-shadow-report.ps1</c> (docs/automation-engine.md, E2, <c>TODO(engine-threat-flip)</c>): the reader of the threat board's shadow lines. Run on a made-up log in the shapes the shadow writes
/// (<c>ThreatShadowLane</c>, <c>ThreatDetectorShadow</c>, <c>ThreatShadowShare.Line</c>, the cycle line), one episode of each class and the counter lines of a fight, a quest leg and the cycle. <c>Tier=Tool</c>: it starts
/// PowerShell, so it is a lead's check and no part of the default run.
/// </summary>
[Trait("Tier", "Tool")]
public sealed class ThreatShadowReportToolTests : IDisposable
{
    // Invented creatures. fight-defence: class a, b, d, e (the e episode has a class d line later in it); vitals-guard: class c; fight-pull-rest: one open class e;
    // quest-steps: one class e; fight-attackers: one class c (the list counts two, the board one). Counters: two fight lines (per instance, summed), one quest-leg line, two cycle lines.
    // The heard clause and the none line are in both wordings: "the creature was heard" and "was heard attacking her" are the board's now, "its name heard" and "of a name heard attacking her" are the older logs'.
    private const string Fixture = """
        2026-01-01T10:00:00.000Z INFO  [fight] threat-shadow: fight-defence: none (its watch hears since 0.1 s), the board says Mossy Grub 0x80000001 at 12.3 m (3 within any distance), its name heard attacking 4 s ago, 3.9 s before the detector began
        2026-01-01T10:00:02.000Z INFO  [fight] threat-shadow: fight-defence: agrees again after 2 s (12 ask(s) differed)
        2026-01-01T10:01:00.000Z INFO  [fight] unrelated chatter that mentions neither the token nor a cycle
        2026-01-01T10:01:10.000Z INFO  [fight] threat-shadow: fight-defence: none (its watch hears since 60 s), the board says Pale Wisp 0x80000002 at 30749.7 m (2 within any distance), the creature was heard attacking 2 s ago
        2026-01-01T10:01:13.000Z INFO  [fight] threat-shadow: fight-defence: agrees again after 3 s (18 ask(s) differed) (+1 change(s) inside 1 s not written)
        2026-01-01T10:02:00.000Z INFO  [autopilot] threat-shadow: vitals-guard: one or more (3 counted), the board says Mossy Grub 0x80000003 at 5.5 m (1 within 40 m), the creature was heard attacking 1.2 s ago
        2026-01-01T10:02:04.000Z INFO  [autopilot] threat-shadow: vitals-guard: agrees again after 4 s (24 ask(s) differed)
        2026-01-01T10:03:00.000Z INFO  [fight] threat-shadow: fight-defence: one or more, the board says none (no creature that may be attacked and was heard attacking her within 20 s stands alive within any distance; the last attack heard: Mossy Grub 26.7 s ago)
        2026-01-01T10:03:00.200Z INFO  [fight] threat-shadow: fight-defence: agrees again after 0.2 s (2 ask(s) differed)
        2026-01-01T10:04:00.000Z INFO  [fight] threat-shadow: fight-defence: none (its watch hears since 200 s), the board says Mossy Grub 0x80000004 at 12 m (4 within any distance), its name heard attacking 3.5 s ago
        2026-01-01T10:04:05.000Z INFO  [fight] threat-shadow: fight-defence: one or more, the board says none (no creature that may be attacked, of a name heard attacking her within 20 s, stands alive within any distance; the last attack heard: Mossy Grub 26.7 s ago)
        2026-01-01T10:04:06.000Z INFO  [fight] threat-shadow: fight-defence: agrees again after 6 s (30 ask(s) differed)
        2026-01-01T10:04:30.000Z INFO  [fight] threat-shadow: fight-pull-rest: none, the board says Mossy Grub 0x80000005 at 6.2 m (4 within 25 m)
        2026-01-01T10:05:00.000Z INFO  [station] [live quest-made-up t=1.0] threat-shadow: quest-steps: Mossy Grub 0x80000009, the board says Pale Wisp 0x8000000A at 4 m (2 within 40 m), the creature was heard attacking 1 s ago
        2026-01-01T10:05:05.000Z INFO  [station] [live quest-made-up t=6.0] threat-shadow: quest-steps: agrees again after 5 s (7 ask(s) differed)
        2026-01-01T10:05:10.000Z INFO  [station] [live quest-made-up t=11.0] threat-shadow: quest-leg: its asks: threat_shadow_agree=2 threat_shadow_differ=1 (agreed/differed by detector: quest-steps 2/1)
        2026-01-01T10:06:00.000Z INFO  [fight] threat-shadow: fight: its asks: threat_shadow_agree=905 threat_shadow_differ=101 (agreed/differed by detector: fight-defence 900/100, fight-pull-rest 5/1)
        2026-01-01T10:07:00.000Z INFO  [fight] threat-shadow: fight: its asks: threat_shadow_agree=100 threat_shadow_differ=20 (agreed/differed by detector: fight-defence 100/20)
        2026-01-01T10:08:00.000Z INFO  [autopilot] autopilot cycle n=1 state=stopped why=none kills=0 s=10 threat_shadow_agree=60 threat_shadow_differ=40
        2026-01-01T10:09:00.000Z INFO  [autopilot] autopilot cycle n=2 state=stopped why=none kills=0 s=10 threat_shadow_agree=140 threat_shadow_differ=10
        2026-01-01T10:09:10.000Z INFO  [fight] threat-shadow: fight-attackers: one or more (2 counted), the board says Mossy Grub 0x80000006 at 5 m (1 within any distance), the creature was heard attacking 1.5 s ago
        2026-01-01T10:09:11.200Z INFO  [fight] threat-shadow: fight-attackers: agrees again after 1.2 s (6 ask(s) differed)
        2026-01-01T10:09:20.000Z INFO  [fight] threat-shadow: fight: its asks: threat_shadow_agree=60 threat_shadow_differ=2 (agreed/differed by detector: fight-attackers 60/2)
        2026-01-01T10:09:30.000Z INFO  [autopilot] threat-shadow: a line of no known shape
        """;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "lifestone-threat-shadow-report-" + Guid.NewGuid().ToString("n"));

    public ThreatShadowReportToolTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Each_lane_is_counted_from_its_own_counter_lines_and_each_episode_is_classed_by_its_start_line()
    {
        var log = Path.Combine(_folder, "one.log");
        File.WriteAllText(log, Fixture);

        using var json = Run("-Log", log, "-Json");
        var root = json.RootElement;
        Assert.Equal(["d", "a", "b", "c", "e"], root.GetProperty("classRules").EnumerateArray().Select(r => r.GetProperty("id").GetString()!).ToArray());
        Assert.Empty(root.GetProperty("notes").EnumerateArray());
        Assert.Equal(["one.log:24 a line of no known shape"], root.GetProperty("unparsed").EnumerateArray().Select(u => u.GetString()!).ToArray());

        var lanes = root.GetProperty("lanes").EnumerateArray().ToDictionary(l => l.GetProperty("lane").GetString()!);
        Assert.Equal(["fight-defence", "fight-attackers", "fight-pull-rest", "vitals-guard", "quest-steps"], lanes.Keys.ToArray());

        var defence = lanes["fight-defence"]; // the two fight lines are two instances: summed, never taken as one running total
        Assert.Equal((1000, 120), (defence.GetProperty("agree").GetInt64(), defence.GetProperty("differ").GetInt64()));
        Assert.Equal(10.7, defence.GetProperty("differPercent").GetDouble());
        Assert.Equal((4, 4, 0), (defence.GetProperty("episodes").GetInt32(), defence.GetProperty("closed").GetInt32(), defence.GetProperty("open").GetInt32()));
        Assert.Equal(11.2, defence.GetProperty("seconds").GetDouble());
        Assert.Equal(62, defence.GetProperty("asksInClosedEpisodes").GetInt64());
        Assert.Equal(1, defence.GetProperty("unwrittenChanges").GetInt64());
        Assert.Equal((1, 1, 0, 1, 1), Classes(defence));
        Assert.Equal(1, defence.GetProperty("classDLaterInEpisode").GetInt32());
        Assert.Equal("fight owner lines: 2", defence.GetProperty("totalsFrom").GetString());
        Assert.Equal(1, defence.GetProperty("classEShapes").GetProperty("detector none; the board names a creature heard attacking").GetInt32()); // the older wording's class e line
        var danger = Assert.Single(defence.GetProperty("samples").GetProperty("d").EnumerateArray());
        Assert.Contains("the last attack heard: Mossy Grub 26.7 s ago", danger.GetString(), StringComparison.Ordinal);
        Assert.StartsWith("one.log:8 ", danger.GetString(), StringComparison.Ordinal);
        Assert.Equal(
            "differing share 10.7% (120 of 1120 asks); 4 episode(s) (4 closed, 0 open at the log's end): class a 1, class b 1, class c 0, class d 1, class e 1; 1 danger-class episode(s); 1 more episode(s) carry a class-d line after their start",
            defence.GetProperty("verdict").GetString());

        var attackers = lanes["fight-attackers"]; // the fight's list count: the list counts two where the board counts one
        Assert.Equal((60, 2), (attackers.GetProperty("agree").GetInt64(), attackers.GetProperty("differ").GetInt64()));
        Assert.Equal((1, 1, 0), (attackers.GetProperty("episodes").GetInt32(), attackers.GetProperty("closed").GetInt32(), attackers.GetProperty("open").GetInt32()));
        Assert.Equal((0, 0, 1, 0, 0), Classes(attackers));
        Assert.Equal("fight owner lines: 1", attackers.GetProperty("totalsFrom").GetString());

        var guard = lanes["vitals-guard"]; // no owner line: the cycle lines' fields, per cycle, summed
        Assert.Equal((200, 50), (guard.GetProperty("agree").GetInt64(), guard.GetProperty("differ").GetInt64()));
        Assert.Equal(20.0, guard.GetProperty("differPercent").GetDouble());
        Assert.Equal("autopilot cycle lines: 2", guard.GetProperty("totalsFrom").GetString());
        Assert.Equal((0, 0, 1, 0, 0), Classes(guard));
        Assert.Contains("no danger-class episode", guard.GetProperty("verdict").GetString(), StringComparison.Ordinal);

        var rest = lanes["fight-pull-rest"]; // an episode with no closing line stays open
        Assert.Equal((5, 1), (rest.GetProperty("agree").GetInt64(), rest.GetProperty("differ").GetInt64()));
        Assert.Equal((1, 0, 1), (rest.GetProperty("episodes").GetInt32(), rest.GetProperty("closed").GetInt32(), rest.GetProperty("open").GetInt32()));
        Assert.Equal((0, 0, 0, 0, 1), Classes(rest));
        Assert.Equal(1, rest.GetProperty("classEShapes").GetProperty("detector none; the board names a creature of the ground in reach").GetInt32());

        var steps = lanes["quest-steps"];
        Assert.Equal((2, 1), (steps.GetProperty("agree").GetInt64(), steps.GetProperty("differ").GetInt64()));
        Assert.Equal("quest-leg owner lines: 1", steps.GetProperty("totalsFrom").GetString());
        Assert.Equal((0, 0, 0, 0, 1), Classes(steps));
        Assert.Equal(1, steps.GetProperty("classEShapes").GetProperty("both name a creature, not the same one").GetInt32());
    }

    [Fact]
    public void The_text_report_prints_the_table_and_the_verdict_of_each_lane_and_the_class_rules()
    {
        var log = Path.Combine(_folder, "one.log");
        File.WriteAllText(log, Fixture);

        var text = RunText("-Log", log);
        Assert.Matches(@"(?m)^lane\s+agree\s+differ\s+share\s+episodes\s+open\s+seconds\s+ep asks\s+a\s+b\s+c\s+d\s+e\s+unwritten\s+totals from$", text);
        Assert.Matches(@"(?m)^fight-defence\s+1000\s+120\s+10\.7%\s+4\s+0\s+11\.2\s+62\s+1\s+1\s+0\s+1\s+1\s+1\s+fight owner lines: 2$", text);
        Assert.Contains("  vitals-guard: differing share 20.0% (50 of 250 asks); 1 episode(s) (1 closed, 0 open at the log's end): class a 0, class b 0, class c 1, class d 0, class e 0; no danger-class episode", text, StringComparison.Ordinal);
        Assert.Contains("  d: the board says none, the detector says one or more. Engine doc: none:", text, StringComparison.Ordinal);
        Assert.Contains("    one.log:8 2026-01-01T10:03:00.000Z fight-defence: one or more, the board says none", text, StringComparison.Ordinal);
        Assert.Contains("Shadow lines of no known shape (1):", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Several_logs_by_a_wildcard_are_summed_and_an_open_episode_does_not_run_into_the_next_file()
    {
        File.WriteAllText(Path.Combine(_folder, "a.log"), Fixture);
        File.WriteAllText(Path.Combine(_folder, "b.log"), Fixture);

        using var json = Run("-Log", Path.Combine(_folder, "*.log"), "-Json");
        Assert.Equal(2, json.RootElement.GetProperty("logs").GetArrayLength());
        var lanes = json.RootElement.GetProperty("lanes").EnumerateArray().ToDictionary(l => l.GetProperty("lane").GetString()!);
        Assert.Equal((2000, 240, 8), (lanes["fight-defence"].GetProperty("agree").GetInt64(), lanes["fight-defence"].GetProperty("differ").GetInt64(), lanes["fight-defence"].GetProperty("episodes").GetInt32()));
        Assert.Equal((2, 2), (lanes["fight-pull-rest"].GetProperty("episodes").GetInt32(), lanes["fight-pull-rest"].GetProperty("open").GetInt32()));
    }

    [Fact]
    public void The_heard_clause_is_read_in_the_creature_wording_and_in_the_older_name_wording()
    {
        var log = Path.Combine(_folder, "words.log");
        File.WriteAllText(log, """
            2026-01-01T10:00:00.000Z INFO  [fight] threat-shadow: fight-defence: none, the board says Mossy Grub 0x80000001 at 12 m (4 within any distance), its name heard attacking 3.5 s ago
            2026-01-01T10:00:05.000Z INFO  [fight] threat-shadow: fight-defence: agrees again after 5 s (3 ask(s) differed)
            2026-01-01T10:01:00.000Z INFO  [fight] threat-shadow: fight-defence: none, the board says Mossy Grub 0x80000002 at 12 m (4 within any distance), the creature was heard attacking 3.5 s ago
            2026-01-01T10:01:05.000Z INFO  [fight] threat-shadow: fight-defence: agrees again after 5 s (3 ask(s) differed)
            2026-01-01T10:02:00.000Z INFO  [fight] threat-shadow: fight-defence: one or more, the board says none (no creature that may be attacked and was heard attacking her within 20 s stands alive within any distance; the last attack heard: Mossy Grub 26.7 s ago)
            2026-01-01T10:02:05.000Z INFO  [fight] threat-shadow: fight-defence: agrees again after 5 s (3 ask(s) differed)
            2026-01-01T10:03:00.000Z INFO  [fight] threat-shadow: fight-defence: one or more, the board says none (no creature that may be attacked, of a name heard attacking her within 20 s, stands alive within any distance; the last attack heard: Mossy Grub 26.7 s ago)
            2026-01-01T10:03:05.000Z INFO  [fight] threat-shadow: fight-defence: agrees again after 5 s (3 ask(s) differed)
            """);

        using var json = Run("-Log", log, "-Json");
        var root = json.RootElement;
        Assert.Empty(root.GetProperty("unparsed").EnumerateArray());
        var defence = Assert.Single(root.GetProperty("lanes").EnumerateArray());
        Assert.Equal((0, 0, 0, 2, 2), Classes(defence));
        Assert.Equal(2, defence.GetProperty("classEShapes").GetProperty("detector none; the board names a creature heard attacking").GetInt32());
    }

    [Fact]
    public void A_log_that_does_not_exist_is_refused()
    {
        var (exit, output) = Pwsh("-Log", Path.Combine(_folder, "none.log"));
        Assert.NotEqual(0, exit);
        Assert.Contains("no log file matches", output, StringComparison.Ordinal);
    }

    private static (int A, int B, int C, int D, int E) Classes(JsonElement lane)
    {
        var c = lane.GetProperty("classes");
        return (c.GetProperty("a").GetInt32(), c.GetProperty("b").GetInt32(), c.GetProperty("c").GetInt32(), c.GetProperty("d").GetInt32(), c.GetProperty("e").GetInt32());
    }

    private static JsonDocument Run(params string[] arguments)
    {
        var (exit, output) = Pwsh(arguments);
        Assert.True(exit == 0, output);
        return JsonDocument.Parse(output);
    }

    private static string RunText(params string[] arguments)
    {
        var (exit, output) = Pwsh(arguments);
        Assert.True(exit == 0, output);
        return output.Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    private static (int ExitCode, string Output) Pwsh(params string[] arguments)
    {
        foreach (var shell in new[] { "pwsh", "powershell" })
        {
            var info = new ProcessStartInfo(shell) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = RepositoryFiles.Root };
            info.ArgumentList.Add("-NoProfile");
            info.ArgumentList.Add("-NonInteractive");
            info.ArgumentList.Add("-File");
            info.ArgumentList.Add(RepositoryFiles.PathOf("tools", "threat-shadow-report.ps1"));
            foreach (var argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            try
            {
                using var process = Process.Start(info)!;
                var errors = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEnd();
                Assert.True(process.WaitForExit(60_000), "PowerShell did not finish in 60 seconds");
                return (process.ExitCode, output + errors.Result);
            }
            catch (Win32Exception)
            {
                // that shell is not installed: try the next
            }
        }

        throw new InvalidOperationException("neither pwsh nor powershell is installed");
    }
}

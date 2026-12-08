using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// tools/dora-batch.ps1 and tools/dora-measure.ps1, with their pure parts in tools/lib/DoraBatch.psm1 and tools/lib/DoraMeasure.psm1 (docs/session.md section 221). Tried with -Plan and by calling the modules
/// on synthetic files in a temporary folder; the launcher, the server, the simulator and the database are stand-ins given as scriptblocks. No backend, no game, no login.
/// </summary>
public sealed class DoraBatchScriptTests : IDisposable
{
    private static readonly string BatchScript = RepositoryFiles.PathOf("tools", "dora-batch.ps1");
    private static readonly string BatchModule = RepositoryFiles.PathOf("tools", "lib", "DoraBatch.psm1").Replace('\\', '/');
    private static readonly string MeasureModule = RepositoryFiles.PathOf("tools", "lib", "DoraMeasure.psm1").Replace('\\', '/');
    private static readonly string Ladder = RepositoryFiles.PathOf("src", "Lifestone.Client", "Session", "Grounds", "ladder", "war-mage.json");
    private readonly string _folder = Directory.CreateTempSubdirectory("lifestone-dora-batch-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Slash(string path) => path.Replace('\\', '/');

    private string Write(string name, string text)
    {
        var path = Path.Combine(_folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ReplaceLineEndings("\n"));
        return path;
    }

    private string Template(string name = "t89", int level = 89) => Write(name + ".json", $"{{ \"name\": \"{name}\", \"level\": {level} }}");

    /// <summary>The band of the ladder's rung that holds <paramref name="level"/>, read from the committed ladder.</summary>
    private static string RungRange(int level)
    {
        using var ladder = JsonDocument.Parse(File.ReadAllText(Ladder));
        foreach (var rung in ladder.RootElement.GetProperty("rungs").EnumerateArray())
        {
            var band = rung.GetProperty("band");
            if (level >= band.GetProperty("from").GetInt32() && level <= band.GetProperty("to").GetInt32())
            {
                return $"{band.GetProperty("from").GetInt32()}-{band.GetProperty("to").GetInt32()}";
            }
        }

        throw new InvalidOperationException("no rung holds " + level);
    }

    [Fact]
    public void The_list_parses_into_tests_and_names_each_bad_line()
    {
        Template();
        var list = Write("batch.txt", """
            # a comment
            t89 | crater-caves | 20 | gates=ignore restock=grant leave_after_retreats=3 loot=on pick=file
            t89.json | tusker-holding | 15
            t89 | tusker-armory | 0 |
            t89 | tusker-armory | 10 | colour=blue
            t89 | tusker-armory | 10 | gates=maybe
            t89 | tusker-armory | 10 | stop_after_minutes=5
            absent | tusker-armory | 10 |
            t89 | Not A Key | 10 |
            t89 | tusker-armory
            """);
        var run = Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; $r = Read-DoraBatchList -Path '{Slash(list)}' -TemplatesFolder '{Slash(_folder)}/none'; " +
            "$r.Tests | ForEach-Object { 'TEST ' + $_.Id + ' ' + $_.Ground + ' ' + $_.Minutes + ' ' + (($_.Overrides.Settings.GetEnumerator() | ForEach-Object { $_.Key + '=' + $_.Value }) -join ',') }; $r.Problems | ForEach-Object { 'PROBLEM ' + $_ }");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("TEST 01-crater-caves crater-caves 20 gates=ignore,restock=grant,leave_after_retreats=3,loot=on,pick=file", run.Output, StringComparison.Ordinal);
        Assert.Contains("TEST 02-tusker-holding tusker-holding 15 ", run.Output, StringComparison.Ordinal);
        Assert.Contains("PROBLEM line 4: minutes '0' is not a whole number 1 to 1440", run.Output, StringComparison.Ordinal);
        Assert.Contains("PROBLEM line 5: override 'colour' is no [Settings] or [Display] key of the settings file", run.Output, StringComparison.Ordinal);
        Assert.Contains("PROBLEM line 6: override gates=maybe is not a word gates takes", run.Output, StringComparison.Ordinal);
        Assert.Contains("PROBLEM line 7: stop_after_minutes is the minutes column, not an override", run.Output, StringComparison.Ordinal);
        Assert.Contains("PROBLEM line 8: template 'absent' is no file beside the list", run.Output, StringComparison.Ordinal);
        Assert.Contains("PROBLEM line 9: ground 'Not A Key' is not a ground's key", run.Output, StringComparison.Ordinal);
        Assert.Contains("PROBLEM line 10: not 'template | ground | minutes | overrides' (2 fields)", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_template_names_her_level_and_a_start_must_name_the_six_attributes()
    {
        var good = Template();
        var partial = Write("partial.json", "{ \"level\": 40, \"start\": { \"Strength\": 10, \"Endurance\": 100 } }");
        var noLevel = Write("nolevel.json", "{ \"name\": \"x\" }");
        string Read(string path) => Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; try {{ $t = Read-DoraTemplate -Path '{Slash(path)}' -TopLevel 126; 'LEVEL ' + $t.Level + ' START ' + $t.HasStart }} catch {{ 'ERROR ' + $_.Exception.Message }}").Output;

        Assert.Contains("LEVEL 89 START False", Read(good), StringComparison.Ordinal); // no start: DoraBuild.Default, so the launcher gets no -Build
        Assert.Contains("start lacks Coordination, Quickness, Focus, Self", Read(partial), StringComparison.Ordinal);
        Assert.Contains("names no \"level\"", Read(noLevel), StringComparison.Ordinal);
        Assert.Contains("ERROR", Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; try {{ Read-DoraTemplate -Path '{Slash(Template("high", 200))}' -TopLevel 126 }} catch {{ 'ERROR ' + $_.Exception.Message }}").Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A trial's settings file: the test's ground at the range of the rung that holds her level, every other ground command, stop_after_minutes at the safety cap over the hunt's minutes (minutes x 3 + 30), the overrides over the base file's
    /// words, and every other line of the base file kept; a key or a section the base lacks is added.
    /// </summary>
    [Fact]
    public void Each_tests_settings_file_ranges_its_ground_over_her_level_and_commands_the_rest()
    {
        var baseFile = Write("Autopilot-Dora.ini", """
            ; her file
            [Settings]
            gates = check            ; check | ignore
            stop_after_minutes = none
            loot = off

            [Grounds]                ; never | command | auto | from-to
            tusker-armory = 50-126
            tusker-holding = 50-126  ; an alternate
            crater-caves = command

            [Items]
            Some Junk = DROP
            """);
        var text = Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; $range = Get-DoraLadderRange -LadderPath '{Slash(Ladder)}' -Level 89; " +
            $"$o = [ordered]@{{ Settings = [ordered]@{{ gates = 'ignore'; restock = 'grant' }}; Display = [ordered]@{{ graphics = 'high' }} }}; " +
            $"New-DoraTrialSettingsText -BaseText (Get-Content -LiteralPath '{Slash(baseFile)}' -Raw) -Ground crater-caves -Range $range -Minutes 20 -Overrides $o").Output.ReplaceLineEndings("\n");

        var range = RungRange(89);
        Assert.Contains($"""
            ; her file
            [Settings]
            gates = ignore
            stop_after_minutes = 90
            loot = off
            restock = grant

            [Grounds]                ; never | command | auto | from-to
            tusker-armory = command
            tusker-holding = command
            crater-caves = {range}

            [Items]
            Some Junk = DROP

            [Display]
            graphics = high
            """.ReplaceLineEndings("\n"), text, StringComparison.Ordinal);

        // A ground the base file does not list is added to [Grounds]; a level's range is the band of the rung that holds it.
        var added = Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; New-DoraTrialSettingsText -BaseText \"[Grounds]`ntusker-armory = 50-126`n\" -Ground tusker-cave -Range (Get-DoraLadderRange -LadderPath '{Slash(Ladder)}' -Level 22) -Minutes 5 -Overrides $null").Output.ReplaceLineEndings("\n");
        Assert.Contains($"[Grounds]\ntusker-armory = command\ntusker-cave = {RungRange(22)}\n\n[Settings]\nstop_after_minutes = 45\n", added, StringComparison.Ordinal);
    }

    /// <summary>The session stop is a safety cap over the hunt's minutes, minutes x 3 + 30: the hunt order ends the test, and the session clock also counts her build, walk in and rests.</summary>
    [Fact]
    public void The_session_stop_is_a_cap_well_above_the_hunts_minutes()
    {
        var run = Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; foreach ($m in 1, 20, 1440) {{ 'CAP ' + $m + ' ' + (Get-DoraStopAfterMinutes $m) }}");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("CAP 1 33", run.Output, StringComparison.Ordinal);
        Assert.Contains("CAP 20 90", run.Output, StringComparison.Ordinal);
        Assert.Contains("CAP 1440 4350", run.Output, StringComparison.Ordinal); // the list's longest hunt stays under the settings file's highest, 10080
    }

    private const string Tests = "@(@{ Id = '01-a'; Line = 'l1' }, @{ Id = '02-b'; Line = 'l2' }, @{ Id = '03-c'; Line = 'l3' })";

    private static string Row(string id, string line, string status, int interruptions, int starts) =>
        $"[ordered]@{{ id = '{id}'; line = '{line}'; ground = 'g'; minutes = 1; template = 't'; status = '{status}'; interruptions = {interruptions}; starts = {starts}; started_utc = '2026-12-02T10:00:00Z'; ended_utc = ''; tag = 'b-{id}-{starts}'; tags = @('b-{id}-{starts}'); why = '' }}";

    private string Progress(params string[] rows) =>
        $"$p = [ordered]@{{ list = 'x'; created_utc = ''; batch = '2612021000'; tests = @({string.Join(", ", rows)}) }}; $path = '{Slash(Path.Combine(_folder, "progress.json"))}'; Save-DoraBatchProgress -Progress $p -Path $path; ";

    private const string Report = "Get-Content -LiteralPath $path -Raw | ConvertFrom-Json | ForEach-Object { $_.tests } | ForEach-Object { 'ROW ' + $_.id + ' ' + $_.status + ' i=' + $_.interruptions + ' s=' + $_.starts + ' why=' + $_.why }";

    /// <summary>A test left running (a reboot, a closed lid) runs again once from its start; the tests done before it are not run again.</summary>
    [Fact]
    public void A_test_left_running_runs_again_from_its_start_and_the_done_ones_are_skipped()
    {
        var run = Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; " + Progress(Row("01-a", "l1", "done", 0, 1), Row("02-b", "l2", "running", 0, 1), Row("03-c", "l3", "pending", 0, 0)) +
            $"$s = Sync-DoraBatchProgress -Progress (Read-DoraBatchProgress -Path $path) -Tests {Tests} -ListPath x; $s.Notes | ForEach-Object {{ 'NOTE ' + $_ }}; " +
            "$ran = @(); $stop = Invoke-DoraBatch -Progress $s.Progress -ProgressPath $path -Tests " + Tests + " -RunTest { param($t, $r) $script:ran += $t.Id; @{ Outcome = 'done'; Why = ''; Folder = '' } } -ServerDown { '' } -CancelAsked { $false } -Say { param($l) }; " +
            "'RAN ' + ($ran -join ','); 'STOP ' + $stop.Stop; " + Report);

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("NOTE test 02-b: interrupted once: it was running (started 2026-12-02T10:00:00Z, run b-02-b-1) when the batch stopped with no end; it runs again from its start", run.Output, StringComparison.Ordinal);
        Assert.Contains("RAN 02-b,03-c", run.Output, StringComparison.Ordinal);
        Assert.Contains("STOP finished", run.Output, StringComparison.Ordinal);
        Assert.Contains("ROW 01-a done i=0 s=1", run.Output, StringComparison.Ordinal);
        Assert.Contains("ROW 02-b done i=1 s=2", run.Output, StringComparison.Ordinal); // its second start, never counted half-done
        Assert.Contains("ROW 03-c done i=0 s=1", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_interruption_fails_the_test_by_name_and_the_batch_goes_on()
    {
        var run = Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; " + Progress(Row("01-a", "l1", "running", 1, 2), Row("02-b", "l2", "pending", 0, 0), Row("03-c", "l3", "failed", 0, 1)) +
            $"$s = Sync-DoraBatchProgress -Progress (Read-DoraBatchProgress -Path $path) -Tests {Tests} -ListPath x; " +
            "$ran = @(); $null = Invoke-DoraBatch -Progress $s.Progress -ProgressPath $path -Tests " + Tests + " -RunTest { param($t, $r) $script:ran += $t.Id; @{ Outcome = 'done'; Why = ''; Folder = '' } } -ServerDown { '' } -CancelAsked { $false } -Say { param($l) }; " +
            "'RAN ' + ($ran -join ','); " + Report);

        Assert.Contains("ROW 01-a failed i=1 s=2 why=interrupted twice: it was running (started 2026-12-02T10:00:00Z, run b-01-a-2) when the batch stopped with no end, for the second time; it is not run again", run.Output, StringComparison.Ordinal);
        Assert.Contains("RAN 02-b", run.Output, StringComparison.Ordinal); // a failed test is finished: 03-c is not run again either
        Assert.DoesNotContain("RAN 02-b,03-c", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_changed_under_a_test_that_ran_is_refused_by_name()
    {
        var run = Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; " + Progress(Row("01-a", "old line", "done", 0, 1), Row("09-z", "gone", "pending", 0, 0)) +
            $"$s = Sync-DoraBatchProgress -Progress (Read-DoraBatchProgress -Path $path) -Tests {Tests} -ListPath x; $s.Problems | ForEach-Object {{ 'PROBLEM ' + $_ }}");

        Assert.Contains("PROBLEM test 01-a was 'old line' when it ran (done) and the list now says 'l1': give a new -Out for a changed batch", run.Output, StringComparison.Ordinal);
        Assert.Contains("PROBLEM test 09-z ('gone') is in the progress file but not in the list", run.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The cancel file, dropped while a test runs: the runner writes Dora's stop file, the stand-in launcher (which exits when it sees the stop file, as her game goes home and logs off) returns,
    /// the test is cancelled, the batch stops, and the next test stays pending; all saved. The stand-in's own wait is bounded at 60 s.
    /// </summary>
    [Fact]
    public void A_cancel_file_writes_her_stop_file_cancels_the_test_and_stops_the_batch_cleanly()
    {
        var cancel = Slash(Path.Combine(_folder, "out", "cancel"));
        var stop = Slash(Path.Combine(_folder, "desk", "stop"));
        Directory.CreateDirectory(Path.Combine(_folder, "out"));
        var standIn = Write("stand-in.ps1", """
            param([string] $Cancel, [string] $Stop)
            Set-Content -LiteralPath $Cancel -Value 'cancel'
            $clock = [Diagnostics.Stopwatch]::StartNew()
            while (-not (Test-Path -LiteralPath $Stop)) { if ($clock.Elapsed.TotalSeconds -gt 60) { exit 9 }; Start-Sleep -Milliseconds 100 }
            exit 0
            """);
        var run = Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; " + Progress(Row("01-a", "l1", "pending", 0, 0), Row("02-b", "l2", "pending", 0, 0), Row("03-c", "l3", "pending", 0, 0)) +
            "$runTest = { param($t, $r) $p = Start-Process -FilePath (Get-Process -Id $PID).Path -ArgumentList @('-NoProfile', '-File', '" + Slash(standIn) + "', '" + cancel + "', '" + stop + "') -PassThru -NoNewWindow; " +
            "$w = Wait-DoraBatchChild -Process $p -CancelFile '" + cancel + "' -StopFile '" + stop + "' -PollMilliseconds 100; 'EXIT ' + $w.ExitCode | Write-Host; " +
            "if ($w.Cancelled) { @{ Outcome = 'cancelled'; Why = $w.Why; Folder = '' } } else { @{ Outcome = 'done'; Why = ''; Folder = '' } } }; " +
            "$stopped = Invoke-DoraBatch -Progress (Read-DoraBatchProgress -Path $path) -ProgressPath $path -Tests " + Tests + " -RunTest $runTest -ServerDown { '' } -CancelAsked { Test-Path -LiteralPath '" + cancel + "' } -Say { param($l) Write-Host $l }; " +
            "'STOP ' + $stopped.Stop; 'STOPFILE ' + (Get-Content -LiteralPath '" + stop + "' -Raw); " + Report);

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("EXIT 0", run.Output, StringComparison.Ordinal); // the launcher returned by itself: not killed
        Assert.Contains("STOP cancelled", run.Output, StringComparison.Ordinal);
        Assert.Contains("STOPFILE the batch was cancelled: cancelled by the cancel file", run.Output, StringComparison.Ordinal);
        Assert.Contains("ROW 01-a cancelled i=0 s=1 why=cancelled by the cancel file", run.Output, StringComparison.Ordinal);
        Assert.Contains("ROW 02-b pending i=0 s=0", run.Output, StringComparison.Ordinal);
        Assert.Contains("ROW 03-c pending i=0 s=0", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_server_down_stops_the_batch_by_name_before_the_test_starts()
    {
        var run = Pwsh("-Command", $"Import-Module '{BatchModule}' -Force; " + Progress(Row("01-a", "l1", "done", 0, 1), Row("02-b", "l2", "pending", 0, 0), Row("03-c", "l3", "pending", 0, 0)) +
            "$stopped = Invoke-DoraBatch -Progress (Read-DoraBatchProgress -Path $path) -ProgressPath $path -Tests " + Tests + " -RunTest { throw 'no test may start' } -ServerDown { 'ACE is not running' } -CancelAsked { $false } -Say { param($l) Write-Host $l }; " +
            "'STOP ' + $stopped.Stop + ' ' + $stopped.Why; " + Report);

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("[batch] the server is down: ACE is not running. The batch stops; 02-b and the tests after it stay as they are", run.Output, StringComparison.Ordinal);
        Assert.Contains("STOP server-down ACE is not running", run.Output, StringComparison.Ordinal);
        Assert.Contains("ROW 02-b pending i=0 s=0", run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_prints_each_tests_settings_and_launcher_line_and_a_bad_list_is_refused()
    {
        Template();
        var list = Write("plan.txt", "t89 | crater-caves | 20 | gates=ignore loot=on\n");
        var plan = Pwsh("-File", BatchScript, "-List", list, "-Out", Path.Combine(_folder, "out"), "-Base", Write("base.ini", "[Settings]\nloot = off\n[Grounds]\ntusker-armory = 50-126\n"), "-Plan");

        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("[batch] 01-crater-caves pending: level 89 (t89), crater-caves = " + RungRange(89) + ", 20 min", plan.Output, StringComparison.Ordinal);
        Assert.Contains("    stop_after_minutes = 90", plan.Output, StringComparison.Ordinal);
        Assert.Contains("    loot = on", plan.Output, StringComparison.Ordinal);
        Assert.Contains("-Level 89 -Hunt crater-caves -HuntMinutes 20 -Hop -Settings Dora-01-crater-caves -Tag <run>", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("-Build", plan.Output, StringComparison.Ordinal); // no start in the template: DoraBuild.Default
        Assert.Contains("-Plan: nothing was started", plan.Output, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_folder, "out", "progress.json")));

        var bad = Pwsh("-File", BatchScript, "-List", Write("bad.txt", "t89 | crater-caves | twenty\n"), "-Plan");
        Assert.Equal(1, bad.ExitCode);
        Assert.Contains("[batch] list: line 1: minutes 'twenty' is not a whole number 1 to 1440", bad.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The measure tool on a small synthetic run: the ground's row from the order's last line and the game log's lines in the hunt (a kill after the lease's end is not counted), the kinds one at a
    /// time apart from packs with their casts a kill, the most attackers on her, seconds a kill and damage a second (a kill's pair of lines counted once), a name that fits two weenies resolved by the
    /// placed SELECT's rows, a generated ground's landblock read from its name, her sheet passed to the simulator, a retreat with its pack simulated, and the pack kills grouped into engagements with
    /// their clear seconds against the simulator's pack. The simulator's text is a stand-in of its tables' shape; the figures in it are the stand-in's, not a claim about the game.
    /// </summary>
    [Fact]
    public void The_measure_tool_reads_a_synthetic_run_into_its_rows()
    {
        Write("run/dora.log", "2026-12-01T18:30:00Z [dora] start tag=run level=89 build=default test=hunt crater-caves minutes 20 hop=True commit=abc\n");
        Write("run/order-console.txt", """
            [order] o-1 'hunt crater-caves minutes 20' for Dora (0x50000001) dropped at 18:34:00 UTC
            [order] 2026-12-01T18:34:21Z running:lease-armed:crater-caves level=89 ground=crater-caves: the lease is armed
            [order] 2026-12-01T18:55:20Z running:lease-on:crater-caves level=89 ground=crater-caves: fight 1191 s of 1200 s from the first kill; kills 6 and fight 1191 s on crater-caves
            [order] 2026-12-01T18:55:29Z done:hunt:crater-caves:minutes level=89 ground=crater-caves: fight 1200 s of 1200 s from the first kill
            """);
        // The slot's rotated log holds the run before this one: none of its lines is this run's.
        Write("run/game-logs/lifestone.1.log", """
            2026-12-01T18:10:00.000Z INFO  [autopilot] order o-0: lease-armed:crater-caves
            2026-12-01T18:12:00.000Z INFO  [fight] kill 1: casts=9 (Electricity tears Stone Golem apart!)
            2026-12-01T18:29:00.000Z INFO  [autopilot] autopilot fight: station den-fight ended done ok=yes: kills=1 xp_gained=999999 damage_taken=999
            2026-12-01T18:29:00.000Z INFO  [autopilot] order o-0: lease end: done:hunt:crater-caves:minutes: fight 1140 s (kills=1, fight_s=1140)
            """);
        Write("run/game-logs/lifestone.log", """
            2026-12-01T18:34:00.000Z INFO  [rating] rating-pick: ground=crater-caves xp_h=5000000 open=yes generated=no why=x
            2026-12-01T18:34:10.000Z INFO  [autopilot] the hunt order o-1 was taken on crater-caves where she stood, and she stands in its landblock 0x019A
            2026-12-01T18:34:21.000Z INFO  [autopilot] order o-1: lease-armed:crater-caves
            2026-12-01T18:34:30.000Z INFO  [fight] element: the fight starts on Lightning Bolt, the ground's plan for level 89 (Lightning Bolt VI); each target then takes the line that hits it hardest
            2026-12-01T18:34:55.000Z INFO  [cast] fight opener: try 1 Lightning Vulnerability Other VI (1) at 0x80000011, level 6 of 8, mana 300 of up to 60 (Opener(3), Automation)
            2026-12-01T18:35:00.000Z INFO  [fight] one target: keep 'Stone Golem' 0x80000011 (100%)
            2026-12-01T18:35:00.100Z INFO  [cast] fight bolt: try 1 Her Pick (2) at 0x80000011, level 6 of 7, mana 290 of up to 30 (Bolt, Automation)
            2026-12-01T18:35:00.200Z INFO  [fight] hit: Stone Golem hit the player for 6 (type 0x4, body 1); health 267/273 before the update; hits 1, damage taken 6, biggest 6
            2026-12-01T18:35:03.000Z INFO  [fight] hit: Stone Golem hit the player for 4 (critical) (type 0x4, body 8); health 263/273 before the update; hits 2, damage taken 10, biggest 6
            2026-12-01T18:35:04.000Z INFO  [chat] chat line kind=System type=7 text="Stone Golem shocks you for 20 points with Lightning Bolt IV."
            2026-12-01T18:35:05.000Z INFO  [fight] kill 1: casts=2 (Electricity tears Stone Golem apart!)
            2026-12-01T18:35:05.002Z INFO  [fight] loot: the kill of 'Stone Golem' 0x80000011 waits for the loot step (1 waiting)
            2026-12-01T18:35:05.004Z INFO  [fight] kill 1: Electricity tears Stone Golem apart!
            2026-12-01T18:35:20.000Z INFO  [fight] hit: Stone Golem hit the player for 100 (type 0x4, body 1); health 263/273 before the update; hits 3, damage taken 110, biggest 100
            2026-12-01T18:35:30.000Z INFO  [fight] hit: Grey Wisp hit the player for 50 (type 0x10, body 1); health 263/273 before the update; hits 4, damage taken 160, biggest 100
            2026-12-01T18:35:40.000Z INFO  [fight] one target: keep 'Grey Wisp' 0x80000021 (100%)
            2026-12-01T18:35:45.000Z INFO  [fight] kill 2: casts=3 (You obliterate Grey Wisp!)
            2026-12-01T18:35:50.000Z INFO  [cast] fight bolt: try 1 Her Pick (2) at 0x80000014, level 6 of 7, mana 290 of up to 30 (Bolt, Automation)
            2026-12-01T18:35:52.000Z INFO  [fight] one target: keep 'Stone Golem' 0x80000014 (100%) over the attacker 'Stone Golem' 0x80000015 (1.9 m)
            2026-12-01T18:35:55.000Z INFO  [fight] kill 3: casts=3 (You obliterate Grey Wisp!)
            2026-12-01T18:35:58.000Z INFO  [fight] hit: Stone Golem hit the player for 5 (type 0x4, body 1); health 213/273 before the update; hits 5, damage taken 165, biggest 100
            2026-12-01T18:36:00.000Z INFO  [fight] kill 4: casts=2 (Electricity tears Stone Golem apart!)
            2026-12-01T18:36:00.003Z INFO  [fight] loot: the kill of 'Stone Golem' 0x80000014 waits for the loot step (1 waiting)
            2026-12-01T18:36:30.000Z INFO  [fight] kill 5: You obliterate Grey Wisp!
            2026-12-01T18:37:00.000Z INFO  [autopilot] guard: fight: race at health 200/273: lost: her health 200 falls 1.4/s; 2 attacker(s) with 400 health left
            2026-12-01T18:37:01.000Z INFO  [fight] one target: keep 'Stone Golem' 0x80000012 (90%)
            2026-12-01T18:37:02.000Z INFO  [fight] one target: keep 'Stone Golem' 0x80000013 (90%)
            2026-12-01T18:37:05.000Z INFO  [fight] kill 6: casts=4 (Electricity tears Stone Golem apart!)
            2026-12-01T18:37:06.000Z WARN  [autopilot] retreat: taken from crater-caves in the fight state, cycle 1 (retreat 1 of 2 this cycle on this ground; losing-race: lost: her health 180 falls 1.4/s; the heal she can sustain, 5.3/s, is under the incoming 17.8/s; 2 attacker(s) with 300 health left): the way home
            2026-12-01T18:37:07.000Z INFO  [autopilot] autopilot fight: station den-fight ended done ok=yes: kills=5 xp_gained=150000 damage_taken=90
            2026-12-01T18:40:00.000Z INFO  [autopilot] autopilot trip: station buy starts
            2026-12-01T18:42:00.000Z INFO  [autopilot] autopilot fight: station den-fight starts
            2026-12-01T18:43:01.000Z INFO  [autopilot] autopilot fight: station den-fight ended done ok=yes: kills=1 xp_gained=30000 damage_taken=10
            2026-12-01T18:44:00.000Z INFO  [fight] walking: purpose=seen (a living Rock Golem 0x80000031 in 0x019A0100, 20 m on the room graph); no creature of the ground has a clear line
            2026-12-01T18:44:09.000Z INFO  [fight] element: Rock Golem (444): Lightning Bolt VI -> Force Bolt VI (91), the line that hits it hardest from her book: Force Bolt VI (91, pierce x1: 150.0 a hit); range 30 m, mana up to 30
            2026-12-01T18:44:10.000Z INFO  [cast] fight bolt: try 1 Her Pick (2) at 0x80000031, level 6 of 7, mana 290 of up to 30 (Bolt, Automation)
            2026-12-01T18:44:11.000Z INFO  [fight] one target: keep 'Rock Golem' 0x80000031 (100%) over the attacker 'Rock Golem' 0x80000032 (1.9 m)
            2026-12-01T18:44:12.000Z INFO  [autopilot] guard: fight: race at health 250/273: won: 2 attacker(s) with 300 health left
            2026-12-01T18:44:13.000Z INFO  [fight] hit: Rock Golem hit the player for 7 (type 0x4, body 1); health 250/273 before the update; hits 6, damage taken 172, biggest 100
            2026-12-01T18:44:16.000Z INFO  [fight] hit: Rock Golem hit the player for 5 (type 0x4, body 1); health 243/273 before the update; hits 7, damage taken 177, biggest 100
            2026-12-01T18:44:20.000Z INFO  [fight] kill 7: casts=2 (Electricity tears Rock Golem apart!)
            2026-12-01T18:44:20.002Z INFO  [fight] loot: the kill of 'Rock Golem' 0x80000031 waits for the loot step (1 waiting)
            2026-12-01T18:44:20.020Z INFO  [cast] fight bolt: try 1 Her Pick (2) at 0x80000032, level 6 of 7, mana 260 of up to 30 (Bolt, Automation)
            2026-12-01T18:44:25.000Z INFO  [fight] hit: Rock Golem hit the player for 8 (type 0x4, body 1); health 238/273 before the update; hits 8, damage taken 185, biggest 100
            2026-12-01T18:44:32.000Z INFO  [fight] kill 8: casts=2 (Electricity tears Rock Golem apart!)
            2026-12-01T18:44:32.002Z INFO  [fight] loot: the kill of 'Rock Golem' 0x80000032 waits for the loot step (1 waiting)
            2026-12-01T18:44:40.000Z INFO  [fight] loot: 0x80000041 holds 2 item(s)
            2026-12-01T18:55:29.000Z INFO  [autopilot] autopilot order: o-1 hunt crater-caves: lease end: done:hunt:crater-caves:minutes: fight 1200 s of 1200 s from the first kill (kills=6, fight_s=1200)
            2026-12-01T18:55:29.009Z INFO  [autopilot] autopilot fight: station den-fight ended Succeeded ok=yes: kills=0 xp_gained=20000 damage_taken=6
            2026-12-01T18:55:29.015Z INFO  [autopilot] autopilot state fight -> known-state (cycle 2): the ordered hunt's lease ended at the lull or its bound
            2026-12-01T18:56:00.000Z INFO  [fight] kill 9: casts=1 (Electricity tears Stone Golem apart!)
            """);
        Write("sim-golem.txt", """
            DORA (level 89) AGAINST STONE GOLEM (weenie 111, level 80)
              spell                   casts  lands plain hit: least mean most  critical: share mean  a cast  casts a kill  s a kill  mana a kill  damage/s
              Fast Spell              100 % 99.7 %         48    69.6      92        4.9 %    113.4    71.6   4.38 (90% <= 5)      6.7        78.3      46.9
              Her Pick                100 % 99.7 %        131   169.3     208        5.2 %    267.5   173.9   2.01 (90% <= 2)      6.8        18.0      51.6
              her bolt here: Her Pick, the client's war pick (WarSpellPicker: the least seconds a kill): 7.5 s a kill all in; the race above uses the fastest
            ITS ATTACKS ON HER   her health 273
              all together: 1.20 health a second from one of them over a 60 s fight (1000 attacks in 1000 fights, each begun with the creature fresh)
            ALL IN WITH HER HEALS   the fight
              at once     fight s  health lost  heal s  mana spent  mana s  M xp/h  she dies  out of mana
              1 on her        6.8          4.5     0.1        15.1     0.3   15.64     0.5 %        0.0 %
            """);
        Write("sim-wisp-ambiguous.txt", "'Grey Wisp' fits 2 creature weenies; name one by its id:\n    222  level  80  Grey Wisp\n    333  level  80  Grey Wisp\n");
        // The pick under the cap with --element: a faster spell above the cap ('^') heads the table and is not her pick, nor is one under it that the fight does not cast at the creature ('~').
        Write("sim-wisp.txt", "DORA (level 89) AGAINST GREY WISP (weenie 333, level 80)\n" +
            "  Fast Streak VI ^         93 % 99.7 %         48    69.6      92        4.9 %    113.4    71.6   2.00 (90% <= 3)      5.0        78.3      46.9\n" +
            "  Fast Arc VI ~           100 % 99.7 %         48    69.6      92        4.9 %    113.4    71.6   2.50 (90% <= 3)      6.0        78.3      46.9        6.0\n" +
            "  Only Spell              100 % 99.7 %         48    69.6      92        4.9 %    113.4    71.6   3.10 (90% <= 4)      9.0        78.3      46.9\n" +
            "  her bolt here: Only Spell, the highest level of the fire line under the client's cap (--element: the fight casts the ground's one line): 3.10 casts and 9.0 s of casting a kill, 11.2 s a kill all in\n");
        Write("sim-elements.txt", WarCap.Vocabulary()); // the client's own bolt lines, as 'fight-sim elements' prints them
        Write("sim-rock.txt", "DORA (level 89) AGAINST ROCK GOLEM (weenie 444, level 70)\n");
        Write("sim-pack.txt", "  at once         dies  out of mana  stalled  lowest health: mean  10th pct  heals cast  mana spent  s to clear  bolts only: dies\n  2 at once      1.5 %        0.0 %    0.0 %                246.5       228         0.0        53.1        20.3             0.0 %\n");
        Write("auto/dora.log", "2026-12-01T18:30:00Z [dora] start tag=auto level=60 build=default test=hunt auto-tusker-armory-5948 minutes 20 hop=True commit=abc\n");
        Write("auto/game-logs/lifestone.log", "2026-12-01T18:34:21.000Z INFO  [autopilot] order o-1: lease-armed:auto-tusker-armory-5948\n");
        var folder = Slash(_folder);
        var run = Pwsh("-Command", $"Import-Module '{MeasureModule}' -Force; $r = Read-DoraRun -Run '{folder}/run'; " +
            $"$sim = {{ param([string[]] $a) $f = if ($a[0] -eq 'elements') {{ 'sim-elements' }} elseif ($a[1] -eq '--pack') {{ 'sim-pack' }} elseif ($a[1] -eq 'Grey Wisp') {{ 'sim-wisp-ambiguous' }} elseif ($a[1] -eq '333') {{ 'sim-wisp' }} elseif ($a[1] -eq 'Rock Golem') {{ 'sim-rock' }} else {{ 'sim-golem' }}; Write-Host ('SIM ' + ($a -join ' ')); Get-Content -Raw ('{folder}/' + $f + '.txt') }}; " +
            "$placed = { param($lb, $ids) Write-Host ('SELECT ' + $lb + ' ' + ($ids -join ',')); @('333 4') }; " +
            "'GROUND ' + (ConvertTo-DoraCsvLine (Get-DoraGroundRow $r)); Get-DoraKindRows -Run $r -Sim $sim -PlacedOf $placed | ForEach-Object { 'KIND ' + (ConvertTo-DoraCsvLine $_) }; " +
            "Get-DoraRetreatRows -Run $r -Sim $sim -PlacedOf $placed | ForEach-Object { 'RETREAT ' + (ConvertTo-DoraCsvLine $_) }; " +
            "Get-DoraPackRows -Run $r -Sim $sim -PlacedOf $placed | ForEach-Object { 'PACK ' + (ConvertTo-DoraCsvLine $_) }; 'PACKS HEADER ' + (Get-DoraMeasureHeaders).Packs; " +
            "'NOCLEAR ' + (Read-FightSimPack '  2 at once    100.0 %    0.0 %    0.0 %    0.0    0    0.0    0.0    -    100.0 %' 2).Why; " +
            $"Add-DoraCsvRows -Path '{folder}/kinds.csv' -Header (Get-DoraMeasureHeaders).Kinds -Rows @(Get-DoraKindRows -Run $r -Sim $sim -PlacedOf $placed); (Get-Content -LiteralPath '{folder}/kinds.csv' -TotalCount 1); " +
            "$null = Get-DoraKindRows -Run $r -Sim $sim -PlacedOf $placed -Her @('--her-sheet', 'level-89.json'); " +
            $"$a = Read-DoraRun -Run '{folder}/auto'; 'LANDBLOCK ' + $a.Landblock; 'NOPICK ' + (Read-FightSimMatchup (Get-Content -Raw '{folder}/sim-pack.txt')).NoPick; " +
            "'MEASURED ' + (Read-FightSimMatchup \"  all together: 1.20 health a second from one of them`n  as the live measure reads it: 0.90 health a second, from the first damage line\").DmgS1; " +
            $"'NOHAND ' + ($null -eq (Get-DoraInHand -Changes (Get-DoraLineChanges -Run $r -Elements (Read-FightSimElements (Get-Content -Raw '{folder}/sim-elements.txt'))) -Times @([datetime]::new(2026, 12, 1, 18, 34, 0, [DateTimeKind]::Utc))) -and $null -eq (Get-DoraInHand -Changes $null -Times @([datetime]::UtcNow)))");

        Assert.Equal(0, run.ExitCode);
        // kills 6 and fight_s 1200 from the game log's lease-end line (live 2026-12-02 18:38:12 UTC: the order's lines say "kills 50" with no '='); xp and damage the three fights' sums, the last
        // closing 9 ms after the lease's end (150000 + 30000 + 20000, 90 + 10 + 6); the rotated log's run (xp 999999) is not this run's; wall 18:34:21 to 18:55:29; one retreat, one trip, no death.
        Assert.Contains("GROUND crater-caves,5000000,5000000,6,200000,1200,1268,600000,567823,106,0.09,0,1,1,done,minutes,\"tag run;", run.Output, StringComparison.Ordinal);
        // Stone Golem one at a time: kill 1 alone (its second line is the same kill), 10 s from her first cast at its guid; in contact its hits 6, 4 and the spell's 20 from 18:35:00.2 to the kill at
        // 18:35:05, the damage after the first (24) over 4.8 s; the 100 after it is not counted. Her bolt is the war pick, so both rows of the simulator are its row; the all-in seconds and its damage on her.
        // Casts a kill are her two try lines at 0x80000011 and the one at 0x80000014 (kill 4, in packs), over the kind's two timed kills: 1.50, not the kill lines' casts=; bolts a kill 1.00, kill 1's
        // opener not among them. Stratified on her bolts: both timed kills took one, so kill 1's 10 s stands for both (on all her casts its opener would have put it in a stratum of its own).
        Assert.Contains("KIND crater-caves,Stone Golem (111),one at a time,1,1.50,1.00,2.01,6.8,15.64,0.5,0,1,10.0,10.0,,0.000,,,Her Pick,Her Pick,6.8,7.5,5.00,1.20,1,1,5.00,1.20,1,", run.Output, StringComparison.Ordinal);
        // Over all its kills: kill 4 in packs is never read attacking her (no span), and kill 6 has no guid (left out); so the figure rests on kill 1's span alone, and the simulator is not asked again.
        Assert.Contains("2 kills in packs: 0 with a span, 1 never on her or with no hit of its name, 1 left out (no guid (no loot line names the kill) x1)", run.Output, StringComparison.Ordinal);
        // Stone Golem in packs: kill 4, where a second golem (0x80000015) is quoted while she fights it, and kill 6, with two attackers read before it and no loot line naming its guid (not timed).
        // The packs row carries no damage a second of its own: the kind's is in the one-at-a-time row. Kill 9 is after the lease's end.
        Assert.Contains("KIND crater-caves,Stone Golem (111),packs,2,1.00,1.00,2.01,6.8,15.64,0.5,2,1,10.0,,,0.000,,,Her Pick,Her Pick,6.8,7.5,,1.20,,,,,,", run.Output, StringComparison.Ordinal);
        // Grey Wisp: three kills, none timed (no loot line), so none proved one at a time and none has casts at its guid counted; the name fits 222 and 333, and the SELECT places 333 in 0x019A.
        Assert.Contains("SELECT 019A 222,333", run.Output, StringComparison.Ordinal);
        Assert.Contains("KIND crater-caves,Grey Wisp (333),packs,3,,,3.10,9.0,,,0,0,,,,,,,,Only Spell,,11.2,,,,,,,,", run.Output, StringComparison.Ordinal);
        Assert.Contains("RETREAT crater-caves,2026-12-01T18:37:06Z,retreat (losing-race),180/273,2 on her; named in the 30 s before: Stone Golem x2,17.8,5.3,1.5,20.3,", run.Output, StringComparison.Ordinal);
        Assert.Contains("SIM matchup --pack 111x2 --her Dora --in-hand electric", run.Output, StringComparison.Ordinal); // the line in hand at the retreat: the fight's start line, Lightning Bolt
        // The line in hand when she began each kind's kills, read from the log's '[fight] element:' lines through the simulator's own table of the lines: the start line's Lightning Bolt for the golems
        // and the wisps; the change line's Force Bolt VI (91) at the Rock Golems' engagement. Before any element line, or with no element line at all, there is none, and nothing is passed.
        Assert.Contains("SIM elements", run.Output, StringComparison.Ordinal);
        Assert.Contains("SIM matchup Stone Golem --her Dora --in-hand electric", run.Output, StringComparison.Ordinal);
        // The simulator reads the golem's attacks over the span of live_dmg_s (kill 1's 4.8 s), and its damage on her is that reading when it prints one, else 'all together'.
        Assert.Contains("--contact-spans 4.80", run.Output, StringComparison.Ordinal);
        Assert.Contains("MEASURED 0.90", run.Output, StringComparison.Ordinal);
        Assert.Contains("SIM matchup Grey Wisp --her Dora --in-hand electric", run.Output, StringComparison.Ordinal);
        Assert.Contains("--in-hand electric: Lightning Bolt, the line in hand at 3 of 3 of its 3 kills", run.Output, StringComparison.Ordinal);
        Assert.Contains("NOHAND True", run.Output, StringComparison.Ordinal);
        Assert.Contains("ground,kind,crowd,kills,live_casts_a_kill,live_bolts_a_kill,sim_casts_a_kill,sim_s_a_kill,sim_xp_h_1,sim_death_1_pct,on_her_max,timed_kills,live_s_a_kill,live_s_a_kill_strat,live_open_m,live_hands_wait_s,live_send_wait_s,live_cast_overhead_s,her_spell,sim_spell,sim_s_a_kill_her_spell,sim_s_a_kill_all_in,live_dmg_s,sim_dmg_s_1,live_dmg_spans,live_dmg_left_out,live_dmg_s_alone,sim_dmg_s_1_alone,live_dmg_spans_alone,sim_s_a_kill_healed,sim_casts_a_kill_healed,source", run.Output, StringComparison.Ordinal);
        Assert.Contains("SIM matchup Stone Golem --her-sheet level-89.json", run.Output, StringComparison.Ordinal);
        // Packs by engagement. Two Rock Golems after the walk to a seen one: from her first cast at 18:44:10 to the second's death at 18:44:32, 22 s; the hits on her in it 7 + 5 + 8; the loot step's
        // opened corpse after it closes it cleared. The simulator's '2 at once' row of 444x2.
        Assert.Contains("SIM matchup --pack 444x2 --her Dora --in-hand pierce", run.Output, StringComparison.Ordinal);
        Assert.Contains("--in-hand pierce: Force Bolt, the line in hand at 1 of 1 of its 1 engagements' starts", run.Output, StringComparison.Ordinal);
        Assert.Contains("PACK crater-caves,2x Rock Golem,444x2,1,1,0,0,1,22.0,22.0,20.0,,0.000,,,,,,,,20.3,1.5,\"tag run;", run.Output, StringComparison.Ordinal);
        // Kills 2 to 6 chain with no lull between them: one engagement, ended by the retreat; the wisps have no guid, so it is not timed. The stand-in has no '5 at once' row: named, not filled.
        Assert.Contains("PACK crater-caves,\"3x Grey Wisp, 2x Stone Golem\",\"333x3,111x2\",1,0,1,0,0,,,,,,,,,,,,,,,\"tag run;", run.Output, StringComparison.Ordinal);
        Assert.Contains("WITH HER HEALS row 5 at once (dies, s to clear): it printed no '5 at once' row", run.Output, StringComparison.Ordinal);
        Assert.Contains("PACKS HEADER ground,composition,pack,engagements,cleared,retreats,deaths,timed_clears,live_clear_s_mean,live_clear_s_median,live_dmg_a_pack,live_open_m,live_hands_wait_s,live_send_wait_s,live_cast_overhead_s,live_switch_s,live_switch_degrees,live_start_health,live_start_stamina,live_start_mana,sim_clear_s,sim_death_pct,source", run.Output, StringComparison.Ordinal);
        Assert.Contains("NOCLEAR its '2 at once' row has no s to clear (no fight won)", run.Output, StringComparison.Ordinal);
        Assert.Contains("LANDBLOCK 5948", run.Output, StringComparison.Ordinal); // auto-tusker-armory-5948: no 'stands in its landblock' line
        Assert.Contains("NOPICK it printed no 'her bolt here' line", run.Output, StringComparison.Ordinal); // no pick read: no table row stands in for it
    }

    /// <summary>
    /// The measure's one-at-a-time set and what it is compared on, on a synthetic run of six Cave Bats: a second bat named without quotes (a movement line) drops the kill it is named in; a bat already
    /// dead and the renderer's view line do not; casts a kill are her try lines at the kill's guid, not the kill line's casts=; seconds a kill are stratified on her bolts among them over every timed kill, a
    /// count no one-at-a-time kill has filled from the nearest; the opening distance is her first cast's in-flight line's, else its decide line's, and her vitals the decide line's; a fight station's start with no start line after it puts
    /// fire in hand; her first casts' distance and waits are passed as their means; and a simulator that refuses those options is asked again without each. The figures are the test's own, not the game's.
    /// </summary>
    [Fact]
    public void The_measure_keeps_a_kill_alone_only_with_no_other_living_creature_and_stratifies_its_seconds_by_casts()
    {
        Write("bats/dora.log", "2026-12-01T19:00:00Z [dora] start tag=bats level=60 build=default test=hunt bat-cave minutes 20 hop=True commit=abc\n");
        Write("bats/order-console.txt", "[order] 2026-12-01T19:00:05Z running:lease-armed:bat-cave level=60 ground=bat-cave: the lease is armed\n" +
            "[order] 2026-12-01T19:10:00Z done:hunt:bat-cave:minutes level=60 ground=bat-cave: fight 1200 s of 1200 s from the first kill\n");
        static string Decide(string at, string guid, string metres, string vitals) =>
            $"{at} INFO  [fight] decide: Her Pick on Cave Bat 0x{guid} (health 100 % unknown, {metres} m; drain not allowed: the health is unknown) | scores (all-in s): Her Pick=5.0; | chosen Bolt Her Pick 5.0 s vs bolt 5.0 s | why nothing beats the bolt | mage health {vitals} | incoming 0.0 a second\n";
        static string Cast(string at, string guid) => $"{at} INFO  [cast] fight bolt: try 1 Her Pick (2) at 0x{guid}, level 6 of 7, mana 290 of up to 30 (Bolt, Automation)\n";
        static string Release(string at, string guid) => $"{at} INFO  [session] action #1 CastSpell (Automation) Confirmed: Cast spell=2 target=0x{guid}: projectile 0x80000F01 created\n";
        static string Turn(string at, string guid) => $"{at} INFO  [fight] m6-live-position: order: the server turns the mage to Cave Bat 0x{guid}: heading 0.0 deg (report-only)\n";
        static string Kill(string at, int n, string guid, int casts) =>
            $"{at}.000Z INFO  [fight] kill {n}: casts={casts} (You obliterate Cave Bat!)\n{at}.002Z INFO  [fight] loot: the kill of 'Cave Bat' 0x{guid} waits for the loot step (1 waiting)\n";
        Write("bats/game-logs/lifestone.log",
            "2026-12-01T19:00:05.000Z INFO  [autopilot] order o-1: lease-armed:bat-cave\n" +
            "2026-12-01T19:00:10.000Z INFO  [fight] element: the fight starts on Lightning Bolt, the ground's plan for level 60 (Lightning Bolt VI); each target then takes the line that hits it hardest\n" +
            // A new fight: its FightScenario starts on fire, and no start line follows.
            "2026-12-01T19:00:20.000Z INFO  [autopilot] autopilot fight: station den-fight starts\n" +
            // A: one cast, 4 s; decided at 12 m, released at 11 m by its in-flight line; her hands wait 0.2 s and the turn order comes 0.5 s after the try. The renderer's line about a bat coming into
            // view at 49.8 m is not a creature in the fight. Its kill line's casts=5 counts casts since the kill before.
            Decide("2026-12-01T19:01:00.000Z", "800000A1", "12.0", "200/250, mana 300/400, stamina 150/180") + Cast("2026-12-01T19:01:00.001Z", "800000A1") +
            "2026-12-01T19:01:00.010Z INFO  [session] Cast spell=2 target=0x800000A1: waits 0.200 s for her hands to come back to Ready\n" +
            "2026-12-01T19:01:00.501Z INFO  [fight] m6-live-position: order: the server turns the mage to Cave Bat 0x800000A1: heading 0.0 deg (report-only)\n" +
            "2026-12-01T19:01:03.000Z INFO  [fight] in flight: Her Pick at 0x800000A1, mean hit 117, counted until 0.61 s from now (bolt, 11.0 m at 15 m/s)\n" +
            "2026-12-01T19:01:01.000Z INFO  [objects] object created name=\"Cave Bat\" guid=0x800000A9 dist_m=49.8\n" + Kill("2026-12-01T19:01:04", 1, "800000A1", 5) +
            // B: two casts at 8 m, 7 s; no hands wait, the turn order 0.4 s after the try.
            Decide("2026-12-01T19:02:00.000Z", "800000A2", "8.0", "200/250, mana 300/400, stamina 150/180") + Cast("2026-12-01T19:02:00.001Z", "800000A2") +
            "2026-12-01T19:02:00.401Z INFO  [fight] m6-live-position: order: the server turns the mage to Cave Bat 0x800000A2: heading 0.0 deg (report-only)\n" +
            Release("2026-12-01T19:02:02.500Z", "800000A2") + Cast("2026-12-01T19:02:03.000Z", "800000A2") +
            Release("2026-12-01T19:02:06.000Z", "800000A2") + Kill("2026-12-01T19:02:07", 2, "800000A2", 2) +
            // C: two casts at 20 m, 6 s, while a second bat moves on her, named without quotes: not one at a time.
            Decide("2026-12-01T19:03:00.000Z", "800000A3", "20.0", "200/250, mana 300/400, stamina 150/180") + Cast("2026-12-01T19:03:00.001Z", "800000A3") +
            "2026-12-01T19:03:01.000Z INFO  [fight] m6-live-position: wire: Cave Bat 0x800000A4: a movement order: type=MoveToObject to=0x50000001 (the mage); report-only\n" +
            Cast("2026-12-01T19:03:03.000Z", "800000A3") + Kill("2026-12-01T19:03:06", 3, "800000A3", 2) +
            // D: one cast, no decide line, 3.5 s; the line about C, dead before D's first cast, does not make D a pack.
            Cast("2026-12-01T19:03:06.500Z", "800000A4") + "2026-12-01T19:03:07.000Z INFO  [fight] self-defence: Cave Bat 0x800000A3 is dead or gone; the targets resume\n" + Kill("2026-12-01T19:03:10", 4, "800000A4", 1) +
            // E and F together: E three casts from 15 m, her vitals 180/250, 260/400, 120/180 at the decision, her hands wait 0.5 s and the turn order 0.9 s after the try; F two. One
            // engagement, from E's first cast to F's death: 12 s.
            Decide("2026-12-01T19:05:00.000Z", "800000A5", "15.0", "180/250, mana 260/400, stamina 120/180") + Cast("2026-12-01T19:05:00.001Z", "800000A5") +
            "2026-12-01T19:05:00.010Z INFO  [session] Cast spell=2 target=0x800000A5: waits 0.500 s for her hands to come back to Ready\n" +
            "2026-12-01T19:05:00.901Z INFO  [fight] m6-live-position: order: the server turns the mage to Cave Bat 0x800000A5: heading 0.0 deg (report-only)\n" +
            // Turn order to release: 1.6 s and 0.9 s at a creature other than the last cast's, 0.5 s at the same; the two releases at E 1.6 s apart.
            Cast("2026-12-01T19:05:02.000Z", "800000A6") + Turn("2026-12-01T19:05:02.100Z", "800000A6") + Release("2026-12-01T19:05:03.700Z", "800000A6") +
            Cast("2026-12-01T19:05:04.000Z", "800000A5") + Turn("2026-12-01T19:05:04.100Z", "800000A5") + Release("2026-12-01T19:05:05.000Z", "800000A5") +
            Cast("2026-12-01T19:05:06.000Z", "800000A5") + Turn("2026-12-01T19:05:06.100Z", "800000A5") + Release("2026-12-01T19:05:06.600Z", "800000A5") + Kill("2026-12-01T19:05:08", 5, "800000A5", 4) +
            Cast("2026-12-01T19:05:09.000Z", "800000A6") + Kill("2026-12-01T19:05:12", 6, "800000A6", 1) +
            "2026-12-01T19:10:00.000Z INFO  [autopilot] autopilot order: o-1 hunt bat-cave: lease end: done:hunt:bat-cave:minutes: fight 1200 s of 1200 s from the first kill (kills=6, fight_s=1200)\n");
        Write("sim-bat.txt", """
            DORA (level 60) AGAINST CAVE BAT (weenie 555, level 40)
              Her Pick                100 % 99.7 %        131   169.3     208        5.2 %    267.5   173.9   2.01 (90% <= 2)      6.8        18.0      51.6
              her bolt here: Her Pick, the client's war pick (WarSpellPicker: the least seconds a kill): 7.5 s a kill all in
            """);
        Write("sim-elements.txt", WarCap.Vocabulary());
        Write("sim-pack.txt", "  at once         dies  out of mana  stalled  lowest health: mean  10th pct  heals cast  mana spent  s to clear  bolts only: dies\n  2 at once      1.5 %        0.0 %    0.0 %                246.5       228         0.0        53.1        13.0             0.0 %\n");
        var folder = Slash(_folder);
        var run = Pwsh("-Command", $"Import-Module '{MeasureModule}' -Force; $r = Read-DoraRun -Run '{folder}/bats'; $refuse = $false; " +
            $"$sim = {{ param([string[]] $a) Write-Host ('SIM ' + ($a -join ' ')); $known = '--distance', '--hands-wait', '--send-wait', '--cast-overhead'; if ($a[0] -eq 'elements') {{ Get-Content -Raw '{folder}/sim-elements.txt' }} elseif ($a[0] -eq 'cast') {{ 'one cast: 1.50 s' }} elseif ($a -contains '--turn-degrees') {{ 'ACE''s turn 0.50 s' }} elseif ($refuse -and @($a | Where-Object {{ $_ -in $known }}).Count) {{ 'unknown option ' + @($a | Where-Object {{ $_ -in $known }})[0] }} elseif ($a[1] -eq '--pack') {{ Get-Content -Raw '{folder}/sim-pack.txt' }} else {{ Get-Content -Raw '{folder}/sim-bat.txt' }} }}; " +
            "$kills = @(Get-DoraCrowdKills $r); $kills | Sort-Object { $_.N } | ForEach-Object { 'BAT ' + $_.N + ' solo=' + $_.Solo + ' casts=' + $_.CastsAt + ' open=' + $_.OpenM }; " +
            "$res = @{}; Get-DoraKindRows -Run $r -Sim $sim -PlacedOf { @() } -Kills $kills -Resolved $res | ForEach-Object { 'KIND ' + (ConvertTo-DoraCsvLine $_) }; " +
            "Get-DoraPackRows -Run $r -Sim $sim -PlacedOf { @() } -Kills $kills -Resolved $res | ForEach-Object { 'PACK ' + (ConvertTo-DoraCsvLine $_) }; " +
            "$refuse = $true; Get-DoraKindRows -Run $r -Sim $sim -PlacedOf { @() } -Kills $kills | ForEach-Object { 'REFUSED ' + $_.sim_s_a_kill + ' ' + $_.source }");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("BAT 1 solo=True casts=1 open=11", run.Output, StringComparison.Ordinal);
        Assert.Contains("BAT 2 solo=True casts=2 open=8", run.Output, StringComparison.Ordinal);
        Assert.Contains("BAT 3 solo=False casts=2 open=20", run.Output, StringComparison.Ordinal);
        Assert.Contains("BAT 4 solo=True casts=1 open=", run.Output, StringComparison.Ordinal);
        Assert.Contains("BAT 5 solo=False casts=3 open=15", run.Output, StringComparison.Ordinal);
        Assert.Contains("BAT 6 solo=False casts=2 open=", run.Output, StringComparison.Ordinal);
        // One at a time: A, B and D, raw (4 + 7 + 3.5) / 3 = 4.8 s. Stratified over the six timed kills: 2 of 6 took one cast (A and D, 3.75 s), 3 of 6 two (B alone, 7 s), 1 of 6 three (none alone:
        // B's 3.5 s a cast x 3 = 10.5 s): 6.5 s. Casts a kill over the six: 11 / 6. The opening distance: the mean of A's in-flight 11 m and the decisions' 8, 20 and 15 m; the hands wait the mean of
        // 0.2, 0.5 and four zeros; the send wait the mean of A's 0.3, B's 0.4, E's 0.4 and F's 0.1. The overhead: B's releases 3.5 s apart and E's 1.6 s, each less the stand-in's one cast of
        // 1.5 s.
        Assert.Contains("KIND bat-cave,Cave Bat (555),one at a time,3,1.83,1.83,2.01,6.8,,,0,3,4.8,6.5,13.5,0.117,0.300,1.050,Her Pick,Her Pick,6.8,7.5,", run.Output, StringComparison.Ordinal);
        Assert.Contains("(1 from its 'in flight: <spell> at 0x<guid>, ... (<shape>, <m> m at' line, 3 with no projectile", run.Output, StringComparison.Ordinal);
        Assert.Contains("1: 2/6, 2 one at a time, 3.75 s; 2: 3/6, 1 one at a time, 7.00 s; 3: 1/6, none one at a time, filled 10.50 s (count 2's 3.50 s a bolt x 3)", run.Output, StringComparison.Ordinal);
        Assert.Contains("KIND bat-cave,Cave Bat (555),packs,3,2.33,2.33,2.01,6.8,,,0,3,", run.Output, StringComparison.Ordinal);
        // A fight station's start after the electric start line, with none after it: fire in hand at every kill.
        Assert.Contains("SIM matchup Cave Bat --her Dora --in-hand fire --distance 13.5 --hands-wait 0.117 --send-wait 0.300 --cast-overhead 1.050", run.Output, StringComparison.Ordinal);
        Assert.Contains($"--in-hand fire: {Lifestone.Client.Session.Mage.SpellPlan.BoltLineNames["fire"]}, the line in hand at 6 of 6 of its 6 kills", run.Output, StringComparison.Ordinal);
        Assert.Contains("at 6 of them a fight station's start with no start line after it, so fire", run.Output, StringComparison.Ordinal);
        Assert.Contains("the simulator was given --distance 13.5, --hands-wait 0.117, --send-wait 0.300, --cast-overhead 1.050; no --turn-degrees", run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("with the client's cast overhead", run.Output, StringComparison.Ordinal);
        // E and F: cleared in 12 s from E's first cast; the decide line at it gives 15 m and her 180 health, 120 stamina and 260 mana.
        // The switch, once a run: 1.25 s at a new creature less 0.5 s at the same, 0.75 s, at the stand-in's 0.5 s a 90-degree turn, 135 degrees.
        Assert.Contains("PACK bat-cave,2x Cave Bat,555x2,1,1,0,0,1,12.0,12.0,0.0,15.0,0.500,0.400,0.100,0.750,135,180,120,260,13.0,1.5,", run.Output, StringComparison.Ordinal);
        Assert.Contains("SIM matchup --pack 555x2 --her Dora --in-hand fire --distance 15.0 --hands-wait 0.500 --send-wait 0.400 --cast-overhead 0.100 --start-health 180 --start-stamina 120 --start-mana 260 --switch-degrees 135", run.Output, StringComparison.Ordinal);
        Assert.Contains("no --turn-degrees: her heading before the cast is not in the logs", run.Output, StringComparison.Ordinal);
        Assert.Contains("(health of 250, stamina of 180, mana of 400)", run.Output, StringComparison.Ordinal);
        // A simulator that knows none of the three: asked again without each it refuses, and the source names them.
        Assert.Contains("REFUSED 6.8 ", run.Output, StringComparison.Ordinal);
        Assert.Contains("this fight-sim refused --distance, --hands-wait, --send-wait, --cast-overhead ('unknown option <name>'), so they were not passed", run.Output, StringComparison.Ordinal);
        Assert.Contains("the simulator was given no --distance (refused), no --hands-wait (refused), no --send-wait (refused), no --cast-overhead (refused)", run.Output, StringComparison.Ordinal);
        Assert.Contains("SIM matchup Cave Bat --her Dora --in-hand fire\n", run.Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    /// <summary>
    /// A kill's stratum is her bolts at it, not her drains or opener there; a count with no bolt is filled with the nearest count's seconds as they are; her lone kills are played again with her heals
    /// from each one's vitals at its first cast (--starts, in the kills' order, a kill with no vitals left out), and a simulator that refuses --starts leaves the two columns unread by name. The
    /// figures are the test's own, not the game's.
    /// </summary>
    [Fact]
    public void The_measure_stratifies_on_bolts_and_plays_her_lone_kills_from_their_starts()
    {
        Write("healed.txt", """
            WITH HER HEALS   the fight with every cast of hers chosen by the client's own rules (2,000 fights each, each from the next of her 2 starts in turn (--starts)):
              at once         dies  out of mana  stalled  lowest health: mean  10th pct  heals cast  mana spent  s to clear  bolts only: dies
              1 on her       0.0 %        0.0 %    0.0 %                145.0       118         0.5        25.3        11.2             0.0 %
              her casts a fight (with her heals): 1 on her: 2.97 bolts, 0.50 heals (26 % of them the emergency's), 0.10 presses, 0.14 stamina drains, 0.05 openers; of the bolts 0.45 war shapes, of the heals 0.44 health drains; 2 on her: 5.80 bolts
            ALL IN WITH HER HEALS   the fight as WITH HER HEALS plays it
              1 on her        99.0         31.6     0.5         4.6     0.2    9.40     0.0 %        0.0 %
            """);
        var folder = Slash(_folder);
        var run = Pwsh("-Command", $"Import-Module '{MeasureModule}' -Force; $t0 = [datetime]'2026-12-01T19:00:00'; " +
            "function K([int] $b, [int] $c, [double] $s, $start) { @{ Began = $t0; At = $t0.AddSeconds($s); BoltsAt = $b; CastsAt = $c; Start = $start } }; " +
            "function V([int] $h, [int] $st, [int] $m) { @{ Health = @{ Now = $h; Max = 250 }; Stamina = @{ Now = $st; Max = 180 }; Mana = @{ Now = $m; Max = 400 } } }; " +
            "$s1 = K 2 2 7 (V 200 150 300); $s2 = K 3 3 10 $null; $s3 = K 2 2 7 (V 120 170 90); $p1 = K 2 3 9 $null; $p2 = K 0 2 5 $null; " +
            "$r = Get-DoraStratified -All @($s1, $s2, $p1, $p2) -Solo @($s1, $s2); 'STRAT ' + $r.Seconds.ToString('0.00', [Globalization.CultureInfo]::InvariantCulture) + ' | ' + $r.Words; " +
            "$h = Read-FightSimHealed (Get-Content -Raw '" + folder + "/healed.txt'); 'HEALED ' + $h.S + ' ' + $h.Casts + ' ' + $h.Parts; " +
            "$sim = { param([string[]] $a) Write-Host ('SIM ' + ($a -join ' ')); if ($refuse -and $a -contains '--starts') { 'unknown option --starts' } else { Get-Content -Raw '" + folder + "/healed.txt' } }; $refuse = $false; " +
            "$k = Get-DoraHealedKill -Kills @($s1, $s2, $s3) -Wcid 555 -Sim $sim -Her @('--her', 'Dora') -InHand fire -Options ([ordered]@{ '--distance' = '2.5' }); 'KILL ' + $k.S + ' ' + $k.Casts + ' | ' + $k.Words; " +
            "$refuse = $true; $k = Get-DoraHealedKill -Kills @($s1) -Wcid 555 -Sim $sim -Her @('--her', 'Dora'); 'REFUSED [' + $k.S + '] ' + $k.Words; " +
            "'NONE ' + ($null -eq (Get-DoraHealedKill -Kills @($s2) -Wcid 555 -Sim $sim -Her @('--her', 'Dora')))");

        Assert.Equal(0, run.ExitCode);
        // On her bolts: 2 of 4 kills took two bolts (the alone one's 7 s), one three (10 s), one none (her drains alone: count 2's 7 s as they are): 0.25 x 7 + 0.5 x 7 + 0.25 x 10. On her casts the
        // pack kill's drain would have put it with the three-bolt kill.
        Assert.Contains("STRAT 7.75 | 0: 1/4, none one at a time, filled 7.00 s (count 2's seconds); 2: 2/4, 1 one at a time, 7.00 s; 3: 1/4, 1 one at a time, 10.00 s", run.Output, StringComparison.Ordinal);
        // Her casts at it: bolts, health drains, stamina drains and openers (her Heal Self and presses are at herself), not the ALL IN table's row.
        Assert.Contains("HEALED 11.2 3.60 bolts 2.97, health drains 0.44, stamina drains 0.14, openers 0.05", run.Output, StringComparison.Ordinal);
        Assert.Contains("SIM matchup 555 --her Dora --in-hand fire --distance 2.5 --starts 200/150/300,120/170/90", run.Output, StringComparison.Ordinal);
        Assert.Contains("KILL 11.2 3.60 | sim_s_a_kill_healed, sim_casts_a_kill_healed: fight-sim matchup 555 --her Dora --in-hand fire --distance 2.5 --starts 200/150/300,120/170/90, its 'WITH HER HEALS' row '1 on her'", run.Output, StringComparison.Ordinal);
        Assert.Contains("of the 2 of 3 one-at-a-time kills that give them (2 from the decide line that picked it", run.Output, StringComparison.Ordinal);
        Assert.Contains("REFUSED [] sim_s_a_kill_healed, sim_casts_a_kill_healed: not read; this fight-sim refused --starts", run.Output, StringComparison.Ordinal);
        Assert.Contains("NONE True", run.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A kind's damage on her over all its kills: a lone kill keeps its span; two rats on her together are each pinned by their own guid's swing order and the wire trace's swings stuck to her, and
    /// their hits pooled over the sum of their spans; a kill with no guid is left out, and so is a kill beside a rat on her that has no span, or one whose span starts only after (a rat killed
    /// one at a time later); a kill never attacked by its rat has none. The simulator is
    /// asked again over the same spans. A name that fits two weenies placed on the ground is refused over all its kills, and the lone figure stays. The figures are the test's own, not the game's.
    /// </summary>
    [Fact]
    public void The_measure_reads_a_kinds_damage_over_all_its_kills_pinned_by_guid()
    {
        Write("rats/dora.log", "2026-12-01T19:00:00Z [dora] start tag=rats level=60 build=default test=hunt auto-rat-den-0123 minutes 20 hop=True commit=abc\n");
        Write("rats/order-console.txt", "[order] o-1 'hunt auto-rat-den-0123 minutes 20' for Dora (0x50000001) dropped at 19:00:01 UTC\n" +
            "[order] 2026-12-01T19:00:05Z running:lease-armed:auto-rat-den-0123 level=60 ground=auto-rat-den-0123: the lease is armed\n" +
            "[order] 2026-12-01T19:10:00Z done:hunt:auto-rat-den-0123:minutes level=60 ground=auto-rat-den-0123: fight 1200 s of 1200 s from the first kill\n");
        static string Cast(string at, string guid) => $"2026-12-01T{at}Z INFO  [cast] fight bolt: try 1 Her Pick (2) at 0x{guid}, level 6 of 7, mana 290 of up to 30 (Bolt, Automation)\n";
        static string Hit(string at, int damage) => $"2026-12-01T{at}Z INFO  [fight] hit: Cave Rat hit the player for {damage} (type 0x4, body 1); health 200/250 before the update\n";
        static string Swing(string at, string guid) => $"2026-12-01T{at}Z INFO  [fight] self-defence: Cave Rat 0x{guid} swings at the mage (the server's swing order names her as the object it is stuck to; Monster_Melee.cs DoSwingMotion): it is an attacker by its own guid, at her; fighting it before the targets (m6-swing-order)\n";
        static string Stuck(string at, string guid) => $"2026-12-01T{at}Z INFO  [fight] m6-live-position: wire: Cave Rat 0x{guid}: a movement order: type=Interpreted sticky=0x50000001 forward=0x0062 stance=0x003C; report-only\n";
        static string Kill(string at, int n, string guid) => $"2026-12-01T{at}.000Z INFO  [fight] kill {n}: casts=1 (You obliterate Cave Rat!)\n" +
            (guid.Length > 0 ? $"2026-12-01T{at}.002Z INFO  [fight] loot: the kill of 'Cave Rat' 0x{guid} waits for the loot step (1 waiting)\n" : "");
        Write("rats/game-logs/lifestone.log",
            "2026-12-01T19:00:05.000Z INFO  [autopilot] order o-1: lease-armed:auto-rat-den-0123\n" +
            // A, alone: hits 2 and 4 after her first cast; its span 4 s from the first hit, the damage after it 4.
            Cast("19:01:00.000", "800000A1") + Hit("19:01:01.000", 2) + Hit("19:01:03.000", 4) + Kill("19:01:05", 1, "800000A1") +
            // B and C together. B swings first (its hit 3 starts its span, 5.3 s to its kill), C second (its hit 5 starts its 8.8 s); the hits 1, 2 and 6 inside them are pooled: 9 over 14.1 s.
            Cast("19:02:00.000", "800000A2") + Swing("19:02:00.500", "800000A2") + Hit("19:02:00.700", 3) + Swing("19:02:01.000", "800000A3") + Hit("19:02:01.200", 5) +
            Cast("19:02:01.500", "800000A3") + Hit("19:02:02.000", 1) + Stuck("19:02:03.000", "800000A3") + Hit("19:02:04.000", 2) + Stuck("19:02:05.000", "800000A3") +
            Kill("19:02:06", 2, "800000A2") + Hit("19:02:07.000", 6) + Kill("19:02:10", 3, "800000A3") +
            // D has no loot line: left out. E's span meets D's rat on her (0x800000A4, no span: its episode reaches 20 s past its last swing): left out too, and the hits 7 and 8 are in no span.
            Swing("19:03:02.000", "800000A4") + Hit("19:03:03.000", 7) + Cast("19:03:05.000", "800000A5") + Swing("19:03:06.000", "800000A5") + Hit("19:03:07.000", 8) +
            Stuck("19:03:08.000", "800000A4") + Kill("19:03:10", 4, "") + Kill("19:03:12", 5, "800000A5") +
            // F dies at range, beside another rat she targets: never read attacking her, so no span.
            Cast("19:04:00.000", "800000A6") + "2026-12-01T19:04:01.000Z INFO  [fight] target 0x800000A7 (Cave Rat), was 0x00000000: the first pick\n" + Kill("19:04:04", 6, "800000A6") +
            // H swings at her, and G joins it before she turns to G; G dies alone after H (its span 4 s from its hit 2, the damage after it 4). G's hit 9 in H's span is no hit of H's, and G's
            // span does not cover it, so H is left out beside it.
            Cast("19:05:00.000", "800000A8") + Swing("19:05:00.500", "800000A8") + Hit("19:05:00.700", 3) + Swing("19:05:01.000", "800000A9") + Hit("19:05:01.200", 9) +
            Kill("19:05:04", 7, "800000A8") + Cast("19:05:05.000", "800000A9") + Hit("19:05:06.000", 2) + Hit("19:05:08.000", 4) + Kill("19:05:10", 8, "800000A9") +
            "2026-12-01T19:09:59.000Z INFO  [autopilot] autopilot order: o-1 hunt auto-rat-den-0123: lease end: done:hunt:auto-rat-den-0123:minutes: fight 1200 s of 1200 s from the first kill (kills=8, fight_s=1200)\n");
        Write("sim-elements.txt", WarCap.Vocabulary());
        var folder = Slash(_folder);
        // The stand-in prints, as its damage on her over the spans, the count of spans it was given.
        var run = Pwsh("-Command", $"Import-Module '{MeasureModule}' -Force; $r = Read-DoraRun -Run '{folder}/rats'; 'SELF ' + $r.Self; $shared = $false; " +
            "$sim = { param([string[]] $a) if ($a[0] -eq 'elements') { Get-Content -Raw '" + folder + "/sim-elements.txt'; return }; Write-Host ('SIM ' + ($a -join ' ')); if ($shared -and $a[1] -eq 'Cave Rat') { \"'Cave Rat' fits 2 creature weenies; name one by its id:`n    777  level  10  Cave Rat`n    778  level  10  Cave Rat`n\"; return }; " +
            "$i = [array]::IndexOf($a, '--contact-spans'); $n = if ($i -ge 0) { @($a[$i + 1] -split ',').Count } else { 0 }; \"DORA (level 60) AGAINST CAVE RAT (weenie 777, level 10)`n  as the live measure reads it: $n.00 health a second, from the first damage line`n\" }; " +
            "$placed = { param($lb, $ids) @('777 3', '778 2') }; " +
            "Get-DoraKindRows -Run $r -Sim $sim -PlacedOf $placed | ForEach-Object { 'KIND ' + (ConvertTo-DoraCsvLine $_) }; " +
            "$shared = $true; Get-DoraKindRows -Run $r -Sim $sim -PlacedOf $placed | ForEach-Object { 'SHARED ' + (ConvertTo-DoraCsvLine $_) }");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("SELF 50000001", run.Output, StringComparison.Ordinal);
        // live_dmg_s (4 + 4 + 9) / (4 + 4 + 14.1) = 0.77 over 4 spans, 3 kills left out; the lone figure (4 + 4) / (4 + 4) = 1.00 over 2 spans. The simulator: 4 spans, then the lone 2.
        Assert.Contains(",0.77,4.00,4,3,1.00,2.00,2,", run.Output, StringComparison.Ordinal);
        Assert.Contains("SIM matchup 777 --her Dora --hands-wait 0.000 --contact-spans 4.00,4.00,5.30,8.80", run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("PropertyNotFound", run.Output, StringComparison.Ordinal);
        Assert.Contains("6 kills in packs: 2 with a span, 1 never on her or with no hit of its name, 3 left out (no guid (no loot line names the kill) x1, beside a creature of its name on her with no span x2)", run.Output, StringComparison.Ordinal);
        // The packs row carries no damage of its own.
        Assert.Matches(@"KIND auto-rat-den-0123,Cave Rat \(777\),packs,6,[^\n]*,2\.00,,,,,,", run.Output);
        // Shared by 777 and 778 placed in 0x0123: the lone figure stays, on its two spans, and the simulator is not asked again.
        Assert.Contains(",1.00,2.00,2,,1.00,2.00,2,", run.Output, StringComparison.Ordinal);
        // Two calls of the weenie: the second over all the kills' spans, then the shared name's own read over the lone span; none over all its kills for the shared name.
        Assert.Equal(2, run.Output.Split('\n').Count(l => l.StartsWith("SIM matchup 777", StringComparison.Ordinal)));
        Assert.Contains("live_dmg_s: live_dmg_s_alone; over all its kills refused: Cave Rat names 777 x3, 778 x2 placed in 0x0123, and a hit line names the kind, not the weenie", run.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Her vitals at a kill's first cast: the decide line's; at the emergency's first cast, which has none, the potion check's health and mana with the latest vitals policy line's stamina, the
    /// potion line read before the try line written after it with one stamp; none when the potion check is over 2 s before the cast or the policy line over 30 s. The figures are the test's own.
    /// </summary>
    [Fact]
    public void The_measure_reads_her_start_from_the_decide_line_or_the_emergencys_potion_check()
    {
        Write("rats/dora.log", "2026-12-01T19:00:00Z [dora] start tag=rats level=40 build=default test=hunt rat-hole minutes 20 hop=True commit=abc\n");
        Write("rats/order-console.txt", "[order] 2026-12-01T19:00:05Z running:lease-armed:rat-hole level=40 ground=rat-hole: the lease is armed\n");
        static string Policy(string at, string vitals) => $"{at} INFO  [fight] vitals policy: bolt (no fill is due; gives 0 at 0 s a point): {vitals}; a kill 25 s 3.01 bolts\n";
        static string Potion(string at, string health, int mana) => $"{at} INFO  [fight] emergency: potion: none drunk at health {health} (50 missing), mana {mana}, 3 health drink(s) held: the heal goes first\n";
        static string Cast(string at, string guid) => $"{at} INFO  [cast] fight drain: try 1 Drain Health Other III (1239) at 0x{guid}, level 3 of 7, mana 200 of up to 30 (Utility(3), Automation)\n";
        static string Kill(string at, int n, string guid) =>
            $"{at}.000Z INFO  [fight] kill {n}: casts=2 (You obliterate Sewer Rat!)\n{at}.002Z INFO  [fight] loot: the kill of 'Sewer Rat' 0x{guid} waits for the loot step (1 waiting)\n";
        // Lines of one stamp that the read must keep in the file's order.
        var crowd = string.Concat(Enumerable.Range(0, 40).Select(i => $"2026-12-01T19:01:05.000Z INFO  [fight] emergency: note {i}\n"));
        Write("rats/game-logs/lifestone.log",
            "2026-12-01T19:00:05.000Z INFO  [autopilot] order o-1: lease-armed:rat-hole\n" +
            Policy("2026-12-01T19:01:00.000Z", "health 180/250 stamina 120/180 mana 260/400") +
            // A: the emergency's drain first, its potion check written just before it with the same stamp.
            crowd + Potion("2026-12-01T19:01:05.000Z", "130 of 250", 210) + crowd + Cast("2026-12-01T19:01:05.000Z", "800000B1") + Kill("2026-12-01T19:01:09", 1, "800000B1") +
            // B: the potion check 3 s before the cast is not its.
            Policy("2026-12-01T19:02:00.000Z", "health 170/250 stamina 110/180 mana 250/400") + Potion("2026-12-01T19:02:00.000Z", "120 of 250", 200) + Cast("2026-12-01T19:02:03.000Z", "800000B2") + Kill("2026-12-01T19:02:07", 2, "800000B2") +
            // C: a decide line gives her vitals.
            "2026-12-01T19:03:00.000Z INFO  [fight] decide: Flame Bolt V on Sewer Rat 0x800000B3 (health 100 % unknown, 4.0 m) | scores (all-in s): Flame Bolt V=5.0; | mage health 190/250, mana 240/400, stamina 100/180 | incoming 0.0 a second\n" +
            "2026-12-01T19:03:00.001Z INFO  [cast] fight bolt: try 1 Flame Bolt V (84) at 0x800000B3, level 5 of 7, mana 240 of up to 25 (Bolt, Automation)\n" + Kill("2026-12-01T19:03:04", 3, "800000B3") +
            // D: the policy line over 30 s before the emergency's cast.
            Potion("2026-12-01T19:04:00.000Z", "110 of 250", 190) + Cast("2026-12-01T19:04:00.001Z", "800000B4") + Kill("2026-12-01T19:04:04", 4, "800000B4"));
        var run = Pwsh("-Command", $"Import-Module '{MeasureModule}' -Force; $r = Read-DoraRun -Run '{Slash(_folder)}/rats'; " +
            "Get-DoraKills $r | ForEach-Object { 'RAT ' + $_.N + ' ' + $(if ($_.Start) { '' + $_.Start.From + ' ' + $_.Start.Health.Now + '/' + $_.Start.Health.Max + ' ' + $_.Start.Stamina.Now + '/' + $_.Start.Stamina.Max + ' ' + $_.Start.Mana.Now + '/' + $_.Start.Mana.Max } else { 'none' }) }");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("RAT 1 emergency 130/250 120/180 210/400", run.Output, StringComparison.Ordinal);
        Assert.Contains("RAT 2 none", run.Output, StringComparison.Ordinal);
        Assert.Contains("RAT 3 decide 190/250 100/180 240/400", run.Output, StringComparison.Ordinal);
        Assert.Contains("RAT 4 none", run.Output, StringComparison.Ordinal);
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

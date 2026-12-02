using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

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
    /// The measure tool on a small synthetic run: the ground's row from the order's last line and the game log's lines in the hunt (a kill after the lease's end is not counted), the kinds with their
    /// casts a kill and the most attackers on her, a name that fits two weenies resolved by the placed SELECT's rows, and a retreat with its pack simulated. The simulator's text is a stand-in of its
    /// tables' shape; the figures in it are the stand-in's, not a claim about the game.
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
            2026-12-01T18:35:00.000Z INFO  [fight] one target: keep 'Stone Golem' 0x80000011 (100%)
            2026-12-01T18:35:05.000Z INFO  [fight] kill 1: casts=2 (Electricity tears Stone Golem apart!)
            2026-12-01T18:35:40.000Z INFO  [fight] one target: keep 'Grey Wisp' 0x80000021 (100%)
            2026-12-01T18:35:45.000Z INFO  [fight] kill 2: casts=3 (You obliterate Grey Wisp!)
            2026-12-01T18:35:55.000Z INFO  [fight] kill 3: casts=3 (You obliterate Grey Wisp!)
            2026-12-01T18:36:00.000Z INFO  [fight] kill 4: casts=2 (Electricity tears Stone Golem apart!)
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
              her bolt here: Her Pick, the client's war pick (WarSpellPicker)
            ALL IN WITH HER HEALS   the fight
              at once     fight s  health lost  heal s  mana spent  mana s  M xp/h  she dies  out of mana
              1 on her        6.8          4.5     0.1        15.1     0.3   15.64     0.5 %        0.0 %
            """);
        Write("sim-wisp-ambiguous.txt", "'Grey Wisp' fits 2 creature weenies; name one by its id:\n    222  level  80  Grey Wisp\n    333  level  80  Grey Wisp\n");
        Write("sim-wisp.txt", "DORA (level 89) AGAINST GREY WISP (weenie 333, level 80)\n  Only Spell              100 % 99.7 %         48    69.6      92        4.9 %    113.4    71.6   3.10 (90% <= 4)      9.0        78.3      46.9\n");
        Write("sim-pack.txt", "  at once         dies  out of mana  stalled  lowest health: mean  10th pct  heals cast  mana spent  s to clear  bolts only: dies\n  2 at once      1.5 %        0.0 %    0.0 %                246.5       228         0.0        53.1        20.3             0.0 %\n");
        var folder = Slash(_folder);
        var run = Pwsh("-Command", $"Import-Module '{MeasureModule}' -Force; $r = Read-DoraRun -Run '{folder}/run'; " +
            $"$sim = {{ param([string[]] $a) $f = if ($a[1] -eq '--pack') {{ 'sim-pack' }} elseif ($a[1] -eq 'Grey Wisp') {{ 'sim-wisp-ambiguous' }} elseif ($a[1] -eq '333') {{ 'sim-wisp' }} else {{ 'sim-golem' }}; Write-Host ('SIM ' + ($a -join ' ')); Get-Content -Raw ('{folder}/' + $f + '.txt') }}; " +
            "$placed = { param($lb, $ids) Write-Host ('SELECT ' + $lb + ' ' + ($ids -join ',')); @('333 4') }; " +
            "'GROUND ' + (ConvertTo-DoraCsvLine (Get-DoraGroundRow $r)); Get-DoraKindRows -Run $r -Sim $sim -PlacedOf $placed | ForEach-Object { 'KIND ' + (ConvertTo-DoraCsvLine $_) }; " +
            "Get-DoraRetreatRows -Run $r -Sim $sim -PlacedOf $placed | ForEach-Object { 'RETREAT ' + (ConvertTo-DoraCsvLine $_) }; " +
            $"Add-DoraCsvRows -Path '{folder}/kinds.csv' -Header (Get-DoraMeasureHeaders).Kinds -Rows @(Get-DoraKindRows -Run $r -Sim $sim -PlacedOf $placed); (Get-Content -LiteralPath '{folder}/kinds.csv' -TotalCount 1)");

        Assert.Equal(0, run.ExitCode);
        // kills 6 and fight_s 1200 from the game log's lease-end line (live 2026-12-02 18:38:12 UTC: the order's lines say "kills 50" with no '='); xp and damage the three fights' sums, the last
        // closing 9 ms after the lease's end (150000 + 30000 + 20000, 90 + 10 + 6); the rotated log's run (xp 999999) is not this run's; wall 18:34:21 to 18:55:29; one retreat, one trip, no death.
        Assert.Contains("GROUND crater-caves,5000000,5000000,6,200000,1200,1268,600000,567823,106,0.09,0,1,1,done,minutes,\"tag run;", run.Output, StringComparison.Ordinal);
        // Stone Golem: kills 1, 4, 6 (kill 9 is after the lease's end), casts (2 + 2 + 4) / 3; two attackers read before kill 6; the war pick's row, not the first.
        Assert.Contains("KIND crater-caves,Stone Golem (111),3,2.67,2.01,6.8,15.64,0.5,2,", run.Output, StringComparison.Ordinal);
        // Grey Wisp: three kills, the one with no casts= counted as a kill only; the name fits 222 and 333, and the SELECT places 333 in 0x019A.
        Assert.Contains("SELECT 019A 222,333", run.Output, StringComparison.Ordinal);
        Assert.Contains("KIND crater-caves,Grey Wisp (333),3,3.00,3.10,9.0,,,0,", run.Output, StringComparison.Ordinal);
        Assert.Contains("RETREAT crater-caves,2026-12-01T18:37:06Z,retreat (losing-race),180/273,2 on her; named in the 30 s before: Stone Golem x2,17.8,5.3,1.5,20.3,", run.Output, StringComparison.Ordinal);
        Assert.Contains("SIM matchup --pack 111x2 --her Dora", run.Output, StringComparison.Ordinal);
        Assert.Contains("ground,kind,kills,live_casts_a_kill,sim_casts_a_kill,sim_s_a_kill,sim_xp_h_1,sim_death_1_pct,on_her_max,source", run.Output, StringComparison.Ordinal);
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

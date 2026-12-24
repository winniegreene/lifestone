using System.ComponentModel;
using System.Diagnostics;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// tools/sprint.ps1, the one-command sprint for a machine of your own, and its pure parts in tools/lib/Sprint.psm1. Tried with -PlanOnly and by calling the
/// module; no backend, no game, no login. What it cannot prove (a run on a Mac) is in docs/macos.md.
/// </summary>
public sealed class SprintScriptTests
{
    private static readonly string Module = RepositoryFiles.PathOf("tools", "lib", "Sprint.psm1");

    [Fact]
    public void First_run_checks_downloads_and_routes_only_to_the_chosen_local_scripts()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS()) return;
        var fixture = Directory.CreateTempSubdirectory("lifestone-start-");
        try
        {
            var check = Pwsh("-File", RepositoryFiles.PathOf("tests", "Lifestone.Client.Tests", "Repository", "FirstRun.Tests.ps1"), "-Fixture", fixture.FullName);
            Assert.True(check.ExitCode == 0, check.Output);
            Assert.Contains("Offline launcher checks passed", check.Output, StringComparison.Ordinal);
        }
        finally
        {
            fixture.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_plan_for_a_mac_lists_the_eight_steps_in_order_with_the_climb_under_caffeinate_and_starts_nothing()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lifestone-sprint-plan-" + Guid.NewGuid().ToString("N"));
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "sprint.ps1"), "-PlanOnly", "-Platform", "macos", "-OutDir", folder);

        Assert.Equal(0, plan.ExitCode);
        var order = new[] { "1/8 check", "2/8 server setup", "3/8 accounts", "4/8 build", "5/8 server", "6/8 koji kit", "7/8 koji run", "8/8 climb" };
        var at = -1;
        foreach (var step in order)
        {
            var next = plan.Output.IndexOf(step, StringComparison.Ordinal);
            Assert.True(next > at, $"{step} is missing or out of order");
            at = next;
        }

        foreach (var wanted in new[]
        {
            "setup-server.ps1 -AddAccount qwinnie", "setup-server.ps1 -AddAccount buffbot", "setup-server.ps1 -AddAccount wren", "dotnet build Lifestone.slnx --disable-build-servers",
            "--scenario=bot-create --account=buffbot", "--scenario=bot-run --account=buffbot", "caffeinate -dimsu pwsh", "-Climber Qwinnie -OneWindow -NoBuild",
            "-TargetLevel 126 -Finish wand,villa -SteerRun fresh", "clock freezes at level 80", "-NoDisplayHold", "-PlanOnly: nothing was started",
        })
        {
            Assert.Contains(wanted, plan.Output, StringComparison.Ordinal);
        }

        // The settings file decides how she plays, and the recording is Windows-only: no game option, no hold, no grounds folder, no video.
        foreach (var absent in new[] { "-GameOption", "-HoldGrounds", "-GroundsDir", "-Record", "-SkipCreate", "REFUSED" })
        {
            Assert.DoesNotContain(absent, plan.Output, StringComparison.Ordinal);
        }

        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void The_default_sprint_keeps_the_m6_clock_and_runs_on_to_126_unless_overridden()
    {
        var template = File.ReadAllLines(RepositoryFiles.PathOf("tools", "templates", "Autopilot-Qwinnie.ini"));
        Assert.Contains("timer_to_level = 80", template);
        var plan = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; (Get-SprintPlan windows -OutDir test)[-1].Commands; Get-SprintClimbArguments windows -OutDir test | Join-String -Separator ' '");
        Assert.Equal(0, plan.ExitCode);
        Assert.Equal(2, plan.Output.Split("-TargetLevel 126", StringSplitOptions.None).Length - 1);
        var shortRun = Pwsh("-File", RepositoryFiles.PathOf("tools", "sprint.ps1"), "-PlanOnly", "-TargetLevel", "80");
        Assert.Equal(0, shortRun.ExitCode);
        Assert.Contains("-TargetLevel 80 -Finish wand,villa", shortRun.Output, StringComparison.Ordinal);
        Assert.Contains("-NoOrders -RequireM6", shortRun.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("while she continues", shortRun.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_plan_for_windows_holds_the_display_itself_and_does_not_use_caffeinate()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "sprint.ps1"), "-PlanOnly", "-Platform", "windows", "-TargetLevel", "40");

        Assert.Equal(0, plan.ExitCode);
        Assert.DoesNotContain("caffeinate", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("-NoDisplayHold", plan.Output, StringComparison.Ordinal);
        Assert.Contains("-TargetLevel 40 -Finish wand,villa", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("MariaDB", plan.Output, StringComparison.Ordinal); // Windows unpacks its own
    }

    [Fact]
    public void The_arguments_the_sprint_gives_the_climb_are_ones_climb_accepts()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lifestone-sprint-climb-" + Guid.NewGuid().ToString("N"));
        foreach (var platform in new[] { "macos", "windows" })
        {
            var arguments = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Get-SprintClimbArguments -Platform {platform} -TargetLevel 126 -OutDir '{folder}' | ForEach-Object {{ $_ }}")
                .Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.Equal(new[] { "-NoProfile", "-File", "tools/climb.ps1" }, arguments.Take(3));

            Assert.Contains("-RequireM6", arguments);
            Assert.Contains("-NoOrders", arguments);
            Assert.Contains("126", arguments);
            var climb = Pwsh(new[] { "-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly" }.Concat(arguments.Skip(3)).ToArray());
            Assert.Equal(0, climb.ExitCode);
            Assert.DoesNotContain("REFUSED", climb.Output, StringComparison.Ordinal);
            Assert.Contains("one window", climb.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_check_names_each_missing_dat_with_how_to_get_it_and_passes_when_they_are_there()
    {
        var empty = Directory.CreateTempSubdirectory("lifestone-sprint-empty-").FullName;
        var full = Directory.CreateTempSubdirectory("lifestone-sprint-full-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(full, "Lifestone.slnx"), "<Solution />");
            Directory.CreateDirectory(Path.Combine(full, "client"));
            foreach (var dat in new[] { "client_portal.dat", "client_cell_1.dat", "client_local_English.dat", "client_highres.dat" })
            {
                File.WriteAllBytes(Path.Combine(full, "client", dat), []);
            }

            string Read(string root) => Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Get-SprintPreflight -RepoRoot '{root}' -Platform windows | Where-Object {{ $_.Name -like 'client_*' }} | ForEach-Object {{ '{{0}}|{{1}}|{{2}}' -f $_.Name, $_.Ok, $_.Fix }}").Output;

            var missing = Read(empty);
            Assert.Contains("client_portal.dat|False|Copy client_portal.dat from your own Asheron's Call folder", missing, StringComparison.Ordinal);
            Assert.Contains("client_cell_1.dat|False|", missing, StringComparison.Ordinal);
            Assert.Contains("client_local_English.dat|False|", missing, StringComparison.Ordinal);
            Assert.Contains("client_highres.dat (recommended)|True|Copy client_highres.dat", missing, StringComparison.Ordinal); // advice, not a stop

            var present = Read(full);
            Assert.DoesNotContain("False", present, StringComparison.Ordinal);
            Assert.Equal(3, present.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length); // the three required dats, each with no advice
        }
        finally
        {
            Directory.Delete(empty, true);
            Directory.Delete(full, true);
        }
    }

    [Fact]
    public void Daily_maps_use_the_configured_server_and_the_pinned_world_even_with_an_old_download()
    {
        var result = Pwsh("-Command", $"$lib = Split-Path '{Module}'; " + """
            $ErrorActionPreference = 'Stop'
            Import-Module "$lib/Toolchain.psm1" -DisableNameChecking
            Import-Module "$lib/Sprint.psm1" -DisableNameChecking
            $tmp = [IO.Directory]::CreateTempSubdirectory('daily world ').FullName
            try {
                $client = Join-Path $tmp 'candidate'
                $server = Join-Path $tmp 'backend/server'
                $runtime = Join-Path $server 'runtime'
                $cache = Join-Path $runtime 'downloads/ace-world-v2'
                $map = Join-Path $tmp 'daily'
                New-Item -ItemType Directory -Path $cache,$map,(Join-Path $client 'server/runtime/downloads') -Force | Out-Null
                $env:LIFESTONE_SERVER_RUNTIME = $runtime
                $zip = Join-Path $cache 'v2.sql.zip'
                Set-Content $zip 'world'
                Set-Content (Join-Path $cache 'old.sql.zip') 'old'
                @{ world = @{ tag = 'v2'; assetName = 'v2.sql.zip'; sha256 = (Get-FileHash $zip).Hash } } |
                    ConvertTo-Json | Set-Content (Join-Path $client 'server/versions.json')
                if ((Get-LifestoneServerRoot $client) -ne $server -or (Find-LifestoneWorldArchive $client) -ne $zip) { throw 'wrong world' }
                Set-Content $zip 'broken'
                try { Find-LifestoneWorldArchive $client; throw 'bad archive accepted' }
                catch { if ($_.Exception.Message -notlike '*does not match*') { throw } }
                try { Assert-SprintDailyGround $tmp daily current; throw 'missing map accepted' }
                catch { if ($_.Exception.Message -notlike 'Missing daily map*') { throw } }
                foreach ($suffix in 'json','travel.json') { Set-Content (Join-Path $map "daily.$suffix") '{}' }
                foreach ($case in @(@{walk_code='old';refusals=@()}, @{walk_code='current';refusals=@('blocked')}, @{walk_code='current';refusals=@()})) {
                    $case | ConvertTo-Json | Set-Content (Join-Path $map 'daily.proof.json')
                    $ok = $true
                    try { Assert-SprintDailyGround $tmp daily current } catch { $ok = $false }
                    if ($ok -ne ($case.walk_code -eq 'current' -and !$case.refusals.Count)) { throw 'daily proof verdict' }
                }
            } finally { [IO.Directory]::Delete($tmp, $true) }
            """);
        Assert.True(result.ExitCode == 0, result.Output);
    }

    [Fact]
    public void Linked_sprints_use_one_main_backend_from_initial_setup_through_reuse()
    {
        var result = Pwsh("-Command", $"$lib = Split-Path '{Module}'; " + """
            $ErrorActionPreference = 'Stop'
            Import-Module "$lib/Toolchain.psm1" -DisableNameChecking
            Import-Module "$lib/Sprint.psm1" -DisableNameChecking
            $tmp = [IO.Directory]::CreateTempSubdirectory('linked sprint ').FullName
            try {
                $main = Join-Path $tmp 'main'
                $client = Join-Path $tmp 'candidate'
                $git = Join-Path $main '.git/worktrees/candidate'
                $server = Join-Path $main 'server'
                New-Item -ItemType Directory -Path $client,$git,$server -Force | Out-Null
                "gitdir: $git" | Set-Content (Join-Path $client '.git')
                '../..' | Set-Content (Join-Path $git 'commondir')
                if ((Get-LifestoneServerRoot $client) -ne $server) { throw 'setup outside main' }
                $runtime = Join-Path $server 'runtime'
                New-Item -ItemType Directory -Path $runtime,(Join-Path $client 'server/runtime') -Force | Out-Null
                if ((Get-LifestoneServerRoot $client) -ne $server -or (Find-LifestoneServerRuntime $client) -ne $runtime) { throw 'runtime split' }
                $commands = (Get-SprintPlan macos 80 $tmp $server).Commands -join ' '
                foreach ($verb in 'setup-server.ps1','setup-server.ps1 -AddAccount qwinnie','start-server.ps1') {
                    if (!$commands.Contains("$server/$verb")) { throw $verb }
                }
                $state = @{ Ace=$false; ModReady=$false; MariaDb=$false; Stray=@() }
                if ((Get-SprintBackendAction $state) -ne 'setup') { throw 'cold start' }
                $state.MariaDb = $true
                $refused = $false
                try { Get-SprintBackendAction $state } catch { $refused = $true }
                if (!$refused) { throw 'partial backend accepted' }
                $state.Ace = $state.ModReady = $true
                if ((Get-SprintBackendAction $state) -ne 'reuse') { throw 'setup on live backend' }
            } finally { [IO.Directory]::Delete($tmp, $true) }
            """);
        Assert.True(result.ExitCode == 0, result.Output);
    }

    [Fact]
    public void The_new_desk_must_prove_the_bank_and_kit_on_the_expected_process()
    {
        var result = Pwsh("-Command", $"$lib = Split-Path '{Module}'; " + """
            $ErrorActionPreference = 'Stop'
            Import-Module "$lib/KojiDesk.psm1"
            $tmp = [IO.Directory]::CreateTempSubdirectory('sprint desk ').FullName
            try {
                $now = [datetime]::UtcNow
                $character = @{name='Koji the Enchanter'; guid='bot'}
                $s = @{ at_utc=$now; boot_utc=$now.AddSeconds(-10); process_id=22; character=$character
                    desk=@{open=$true;waiting=0;in_hand=$null}; phase='Idle'; round=$null; pack=@{inventory_version=2}
                    bank=@{by_giver=@()}; ledger=@{opening_tapers=9;tapers_restock_to=9;kit_notes=5;kit_notes_target=5} }
                $i = @{ at_utc=$now; character=$character;version=2;items=@() }
                function Read-Picture {
                    $s | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $tmp 'status.json')
                    $i | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $tmp 'inventory.json')
                    Get-KojiSnapshot $tmp
                }
                if (!(Test-KojiSprintReady (Read-Picture) 22)) { throw 'clean handoff refused' }
                if (Test-KojiSprintReady (Read-Picture) 21) { throw 'old PID accepted' }
                $s.ledger.opening_tapers = 8
                if (Test-KojiSprintReady (Read-Picture) 22) { throw 'low tapers' }
                $s.ledger.opening_tapers = 9
                $s.ledger.kit_notes = 4
                if (Test-KojiSprintReady (Read-Picture) 22) { throw 'low notes' }
                $s.ledger.kit_notes = 5
                $i.version = 1
                if (Read-Picture) { throw 'stale inventory' }
                $i.version = 2
                $i.items = @(@{kind='banked';guid='A';banked=@{giver='Qwinnie'}},@{kind='banked';guid='B';banked=@{giver='Dora'}})
                $s.bank.by_giver = @(@{name='Qwinnie';held=@(@{item='A'})},@{name='Dora';held=@(@{item='B'})})
                $pic = Read-Picture
                if ($pic.Pieces.Count -ne 1 -or $pic.Pieces[0].guid -ne 'A' -or (Test-KojiSprintReady $pic 22)) { throw 'bank isolation' }
                $s.at_utc = $now.AddMinutes(-1)
                if (Read-Picture) { throw 'stale desk' }
            } finally { [IO.Directory]::Delete($tmp, $true) }
            """);
        Assert.True(result.ExitCode == 0, result.Output);
    }

    [Fact]
    public void Fresh_sprint_replaces_online_Koji_and_checks_for_banked_items_after_a_cold_login()
    {
        var result = Pwsh("-Command", $"$lib = Split-Path '{Module}'; " + """
            $ErrorActionPreference = 'Stop'
            $module = Import-Module "$lib/SprintKoji.psm1" -PassThru
            $root = [IO.Path]::GetFullPath('example checkout')
            $hostLine = "dotnet exec $root/src/Lifestone.Headless/bin/Debug/net10.0/Lifestone.Headless.dll --scenario=bot-run --account=buffbot"
            if ((Get-KojiHostRoot $hostLine) -ne $root) { throw 'existing bot not recognized' }
            if ((Get-KojiHostRoot ($hostLine.Replace('bot-run','bot-create'))) -or
                (Get-KojiHostRoot ($hostLine.Replace('buffbot','other'))) -or
                (Get-KojiHostRoot 'dotnet run --project src/Lifestone.Headless -- --scenario=bot-run --account=buffbot')) { throw 'unrelated host matched' }
            & $module {
                # All live boundaries are replaced inside this module invocation.
                function Find-SprintKojiProcess { if ($online) { 'old' } }
                function Test-KojiDeskOnline { return $false }
                function Start-SprintKoji { $calls.Add('start'); 'candidate' }
                function Reset-SprintKojiBank { $calls.Add('reset') }
                function Wait-SprintKoji {
                    param($Desk,$Process,[switch]$New,[switch]$Ready)
                    if (!$New -or $Process -ne 'candidate') { throw 'invalid handoff' }
                    if ($Ready) { $calls.Add('verify') } else { $calls.Add('inspect') }
                    @{ Pieces = @($pieces) }
                }
                foreach ($case in @(
                    @{online=$true; pieces=@('old'); expected='reset start verify'},
                    @{online=$false; pieces=@(); expected='start inspect verify'},
                    @{online=$false; pieces=@('old'); expected='start inspect reset start verify'})) {
                    $calls = [Collections.Generic.List[string]]::new()
                    $online = $case.online
                    $pieces = $case.pieces
                    $bot = Invoke-SprintKoji 'fixture' 'fixture' 'fixture'
                    if ($bot -ne 'candidate' -or ($calls -join ' ') -ne $case.expected) { throw "unexpected sequence $calls" }
                }
            }
            """);
        Assert.True(result.ExitCode == 0, result.Output);
    }

    [Fact]
    public void Koji_s_desk_is_read_in_one_place_for_the_reset_and_the_sprint()
    {
        var desk = File.ReadAllText(RepositoryFiles.PathOf("tools", "lib", "KojiDesk.psm1"));
        Assert.Contains("desk.open", desk, StringComparison.Ordinal);
        foreach (var script in new[] { "koji-reset.ps1", "sprint.ps1" })
        {
            var text = File.ReadAllText(RepositoryFiles.PathOf("tools", script));
            Assert.DoesNotContain("desk.open", text, StringComparison.Ordinal);
            Assert.Contains("KojiDesk.psm1", text, StringComparison.Ordinal);
        }
    }

    private static (int ExitCode, string Output) Pwsh(params string[] arguments)
    {
        foreach (var shell in new[] { "pwsh", "powershell" })
        {
            var info = new ProcessStartInfo(shell) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            info.Environment.Remove("LIFESTONE_DAT_DIR");
            info.Environment.Remove("LIFESTONE_SERVER_RUNTIME");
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
                Assert.True(process.WaitForExit(120_000), "PowerShell did not finish");
                return (process.ExitCode, output + errorTask.Result);
            }
            catch (Win32Exception)
            {
                continue;
            }
        }

        throw new InvalidOperationException("Neither pwsh nor powershell is on PATH.");
    }
}
